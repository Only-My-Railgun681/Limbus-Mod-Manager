using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
namespace Lmm {
public sealed class Organize {
 public Dictionary<string,string> Groups=new Dictionary<string,string>(),Names=new Dictionary<string,string>();
 public Dictionary<string,List<string>> Tags=new Dictionary<string,List<string>>();
 public List<string> Folders=new List<string>(),Labels=new List<string>(),Hidden=new List<string>();
 public string Name(Mod x){string s;return Names.TryGetValue(x.Id,out s)?s:x.Name;}
 public string Group(Mod x){string s;return Groups.TryGetValue(x.Id,out s)?s:x.Group;}
 public IEnumerable<string> LabelsOf(Mod x){
  List<string> a;return x.Tags.Where(s=>!Hidden.Contains(s)).Concat(Tags.TryGetValue(x.Id,out a)?a:new List<string>()).Distinct(Fs.Eq);
 }
 public static string Folder(string name){
  var s=Fs.Rel(name);Fs.Need(s.Length<=90&&s.Split('/').Length<=3,"分组最多三级，路径最多 90 个字符");return s;
 }
 public void Move(string old,string target){
  Folder(old);if(target!="")Folder(target);
  Fs.Need(target==""||!target.StartsWith(old+"/",StringComparison.OrdinalIgnoreCase),"不能移到自己的子分组");
  Func<string,string> remap=g=>g==old?target:g.StartsWith(old+"/",StringComparison.Ordinal)?Folder((target+"/"+g.Substring(old.Length+1)).TrimStart('/')):g;
  var files=Folders.Where(g=>g!=old||!Folders.Contains(target)).Select(remap).Where(g=>g!="").ToList();
  Fs.Need(files.Count==files.Distinct(Fs.Eq).Count(),"目标中有重名分组");
  Groups=Groups.ToDictionary(x=>x.Key,x=>remap(x.Value));Folders=files;
 }
}
public class Revision {
 public Profile Profile;
 public Organize Layout;
 public Revision Clone(){return Fs.Json().Deserialize<Revision>(Fs.Encode(this));}
}
public partial class Manager {
 public static void Include(Profile p,string id){
  if(!p.Members.Contains(id))p.Members.Add(id);
  if(!p.Order.Contains(id))p.Order.Add(id);
 }
 public static void ValidateLabel(string s){Fs.Need(!String.IsNullOrWhiteSpace(s)&&s.Length<=48&&!s.Any(Char.IsControl),"请输入有效的名称，最多 48 个字符");}
 public void SaveDraft(Revision r){
  using(Lock()){
   Fs.Need(!File.Exists(FileAt("pending.json")) && Db.Selected==r.Profile.Name,"事务待恢复或方案已改变");
   var draft=new Store{Game=Db.Game,Cache=Db.Cache,Selected=Db.Selected,Items=Db.Items,Libraries=Db.Libraries,Layout=r.Layout,Profiles=Db.Profiles.Select(p=>p.Name==r.Profile.Name?r.Profile:p).ToList()};
   Fs.Save(FileAt("library.json"),draft);revision=Fs.Actual(FileAt("library.json"));
  }
 }
 public Revision Snapshot(){return new Revision{Profile=Db.Current,Layout=Db.Layout}.Clone();}
 public static void SetFeature(Profile p,Mod x,string id,bool on){
  var off=new List<string>(p.Off);
  try{
   if(on)SwitchLei(p,x,id);
   SetLinkedFeature(p,x,id,on,new HashSet<string>());
   CheckOptions(x,p);
  }catch{p.Off=off;throw;}
 }
 static void SetLinkedFeature(Profile p,Mod x,string id,bool on,HashSet<string> visited){
  if(!visited.Add(id))return;
  var o=x.Options.Single(z=>z.Id==id);
  if(on){
   foreach(var required in o.Linked)SetLinkedFeature(p,x,required,true,visited);
  }else{
   foreach(var dependent in x.Options.Where(t=>t.Linked.Contains(id)&&On(p,x,t.Id)))SetLinkedFeature(p,x,dependent.Id,false,visited);
  }
  if(o.Single){
   Fs.Need(on,"单选组必须保留一项");
   foreach(var sibling in x.Options.Where(z=>z.Group==o.Group)){string k=x.Id+":"+sibling.Id;p.Off.Remove(k);if(o!=sibling)p.Off.Add(k);}
  }else{
   string k=x.Id+":"+id;p.Off.Remove(k);if(on==o.DefaultOff)p.Off.Add(k);
  }
 }
 public void Revise(Revision r){
  using(Lock()){
   var p=r.Profile;
   Fs.Need(p.Name==Db.Selected&&!p.On.Except(p.Members).Any()&&p.On.Count==p.On.Distinct().Count(),"方案已变化，请重新选择");
   foreach(var id in p.On){
    var item=Db.Items.Single(x=>x.Id==id);
    Fs.Need(!item.Locked&&!item.Blocked,"受限项目不能启用");CheckOptions(item,p);
   }
   var prior=Db.Current;var layout=Db.Layout;
   Db.Profiles[Db.Profiles.IndexOf(prior)]=p;Db.Layout=r.Layout;
   try{Persist();Sync();}catch{Db.Profiles[Db.Profiles.IndexOf(p)]=prior;Db.Layout=layout;throw;}
  }
 }
 static void RemoveId(Profile p,string id){
  p.On.Remove(id);p.Order.Remove(id);p.Members.Remove(id);p.Off.RemoveAll(k=>k.StartsWith(id+":",StringComparison.Ordinal));
  foreach(var k in p.Picks.Where(z=>z.Value==id).Select(z=>z.Key).ToArray())p.Picks.Remove(k);
 }
 void DropIndex(Mod x){
  Db.Items.Remove(x);foreach(var p in Db.Profiles)RemoveId(p,x.Id);
  Db.Layout.Tags.Remove(x.Id);Db.Layout.Names.Remove(x.Id);Db.Layout.Groups.Remove(x.Id);
 }
 public static string TreeStamp(string folder){
  Fs.Safe(folder);
  string root=Fs.Plain(folder);
  var entries=Fs.Walk(folder).Select(f=>Fs.Rel(Fs.Plain(f).Substring(root.Length+1))+"|"+Fs.Sha(f)).ToList();
  // A manually added empty subfolder is also external content.
  entries.AddRange(Fs.WalkDirs(folder).Select(d=>Fs.Rel(Fs.Plain(d).Substring(root.Length+1))+"/"));
  entries.Sort(StringComparer.Ordinal);
  return Fs.Hash(Fs.Utf.GetBytes(string.Join("\n",entries)));
 }
 internal static Action<int> TrashFault=delegate(int n){};
 internal Action<string,bool> Recycle=(path,isDir)=>{
  if(isDir)Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path,Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin,Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);
  else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path,Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin,Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);
 };
 static void WriteAtomic(string file,byte[] data){
  Fs.Safe(file);Directory.CreateDirectory(Path.GetDirectoryName(file));
  string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{Fs.Write(tmp,data);if(Fs.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);}
  finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 static void CleanupKnownEmptyDirs(string root,List<string> knownRels){
  if(!Directory.Exists(root))return;
  Fs.Safe(root);
  var sorted=(knownRels??new List<string>()).Distinct(Fs.Eq).OrderByDescending(r=>r.Count(c=>c=='/')).ThenByDescending(r=>r.Length).ToList();
  foreach(var rel in sorted){
   try{
    string p=String.IsNullOrEmpty(rel)?root:Fs.At(root,rel);
    if(Directory.Exists(p)&&!Directory.EnumerateFileSystemEntries(p).Any())Directory.Delete(p,false);
   }catch(IOException){}catch(UnauthorizedAccessException){}
  }
  try{if(Directory.Exists(root)&&!Directory.EnumerateFileSystemEntries(root).Any())Directory.Delete(root,false);}
  catch(IOException){}catch(UnauthorizedAccessException){}
 }
 public void Trash(string id){
  using(Lock()){
   Closed();
   string txFile=FileAt("trash-pending.json");
   Fs.Need(!File.Exists(FileAt("pending.json"))&&!File.Exists(txFile),"存在未完成事务，请先恢复");
   var x=Db.Items.Single(y=>y.Id==id);
   Fs.Need(!x.Locked&&Fs.Digest(x.Inventory)&&!Installed.Files.Any(r=>r.Id==id)&&!Installed.Snapshot.On.Contains(id)&&!Db.Profiles.Any(p=>p.On.Contains(id)),"仅能删除所有方案均已停用、未部署的管理器目录");
   var dir=Fs.Full(x.Location);var lib=Path.GetDirectoryName(dir);
   Fs.Need(Db.Libraries.Contains(lib,Fs.Eq),"不属于当前模组库");LibrarySafe(lib,Game,Cache);
   Fs.Need(!Db.Items.Any(y=>y!=x&&(Fs.Eq.Equals(dir,y.Location)||Fs.Under(dir,y.Location)||Fs.Under(y.Location,dir))),"其他模组引用此目录");
   Fs.Need(x.Inventory==TreeStamp(dir),"目录有变动，拒绝删除");
   string evidenceRel="",evidencePath="",pluginDir="";
   var knownDirs=new List<string>();
   if(x.Adopted){
    Fs.Need(Fs.Eq.Equals(Game,x.AdoptGame)&&Fs.Eq.Equals(Cache,x.AdoptCache),"接管回执路径不符");
    foreach(var part in x.Parts){
     if(part.Target.StartsWith("cache/",StringComparison.OrdinalIgnoreCase))
      Fs.Need(part.Original==null||Fs.Actual(Target(part.Target))==part.Original,"请先取消部署并还原原版缓存 · "+part.Target);
     else Fs.Need(!Fs.Exists(Target(part.Target)),"游戏目录仍有该模组文件，请先取消部署 · "+part.Target);
     if(part.Target.StartsWith(Plugins+x.Folder+"/",StringComparison.OrdinalIgnoreCase)){
      string sub=part.Target.Substring((Plugins+x.Folder+"/").Length);
      int cut=sub.LastIndexOf('/');
      while(cut>0){sub=sub.Substring(0,cut);if(!knownDirs.Contains(sub,Fs.Eq))knownDirs.Add(sub);cut=sub.LastIndexOf('/');}
     }
    }
    // Re-derive allowed evidence path canonically from folder identity instead of blindly trusting DB field.
    evidenceRel=Evidence(x.Folder);
    Fs.Need(Fs.Eq.Equals(evidenceRel,x.Evidence),"接管收据路径异常，拒绝删除");
    evidencePath=GP(evidenceRel);
    if(File.Exists(evidencePath))Fs.Need(Fs.Actual(evidencePath)==x.EvidenceHash&&Fs.Actual(Blob(x.EvidenceHash))==x.EvidenceHash,"外部收据已变动，拒绝删除");
    pluginDir=GP(Plugins+x.Folder);
    if(Directory.Exists(pluginDir)){
     Fs.Safe(pluginDir);
     Fs.Need(RealFiles(pluginDir).All(f=>Fs.Eq.Equals(f,evidencePath)),"游戏插件目录内含未登记的外部文件，拒绝删除");
    }
   }
   string libPath=FileAt("library.json"),recPath=FileAt("receipt.json");
   string txId=Guid.NewGuid().ToString("N");
   var dest=Fs.At(lib,".lmm-trash/"+txId+"/payload");
   var tx=new TrashTx{
    Tx=txId,Id=x.Id,Folder=x.Folder,Adopted=x.Adopted,SourceDir=dir,StagedDir=dest,TreeStamp=x.Inventory,
    EvidenceRel=evidenceRel,EvidenceHash=x.EvidenceHash,
    PriorLibraryExisted=File.Exists(libPath),PriorLibraryJson=File.Exists(libPath)?File.ReadAllText(libPath,Fs.Utf):"",
    PriorReceiptExisted=File.Exists(recPath),PriorReceiptJson=File.Exists(recPath)?File.ReadAllText(recPath,Fs.Utf):"",
    Committed=false,KnownDirs=knownDirs
   };
   // Stage 2: persist transaction journal before any mutation.
   Fs.Save(txFile,tx);
   bool moved=false,libSaved=false,recSaved=false;
   var priorStoreJson=tx.PriorLibraryJson;
   var priorReceiptJson=tx.PriorReceiptJson;
   try{
    // Stage 3: reversible move into same-volume staging directory & re-verify TreeStamp.
    Directory.CreateDirectory(Path.GetDirectoryName(dest));Directory.Move(dir,dest);moved=true;
    Fs.Need(x.Inventory==TreeStamp(dest),"目录有变动，已取消删除");
    TrashFault(1);
    // Stage 4: commit updated library.json and receipt.json with readback check.
    DropIndex(x);
    Fs.Save(libPath,Db);libSaved=true;
    Fs.Need(Fs.Actual(libPath)!=null,"保存模组库失败");
    TrashFault(2);
    if(x.Adopted&&Installed.Accepted.Remove(x.Id)){
     Fs.Save(recPath,Installed);recSaved=true;
     Fs.Need(Fs.Actual(recPath)!=null,"保存接管回执失败");
     TrashFault(3);
    }
    // Stage 5: mark transaction committed before irreversible recycling.
    tx.Committed=true;Fs.Save(txFile,tx);
    revision=Fs.Actual(libPath);receiptRevision=Fs.Actual(recPath);
    TrashFault(4);
   }catch{
    if(!tx.Committed){
     if(libSaved&&tx.PriorLibraryExisted)WriteAtomic(libPath,Fs.Utf.GetBytes(priorStoreJson));
     if(recSaved&&tx.PriorReceiptExisted)WriteAtomic(recPath,Fs.Utf.GetBytes(priorReceiptJson));
     else if(recSaved&&!tx.PriorReceiptExisted&&File.Exists(recPath))File.Delete(recPath);
     if(moved&&Directory.Exists(dest)&&!Directory.Exists(dir))Directory.Move(dest,dir);
     Db=Fs.Load<Store>(libPath);Installed=Fs.Load<Receipt>(recPath);
     revision=Fs.Actual(libPath);receiptRevision=Fs.Actual(recPath);
     if(File.Exists(txFile))File.Delete(txFile);
     try{string wrap=Path.GetDirectoryName(dest);if(Directory.Exists(wrap)&&!Directory.EnumerateFileSystemEntries(wrap).Any())Directory.Delete(wrap,false);}catch{}
    }
    throw;
   }
   // Stage 6: post-commit recycling (never roll back already-committed DB/receipt state on recycle error).
   Recycle(dest,true);
   try{string wrap=Path.GetDirectoryName(dest);if(Directory.Exists(wrap)&&!Directory.EnumerateFileSystemEntries(wrap).Any())Directory.Delete(wrap,false);}catch{}
   if(x.Adopted){
    if(File.Exists(evidencePath)){
     Fs.Need(Fs.Actual(evidencePath)==x.EvidenceHash,"外部收据在回收前发生变化，已跳过回收");
     Recycle(evidencePath,false);
    }
    if(Directory.Exists(pluginDir))CleanupKnownEmptyDirs(pluginDir,knownDirs);
   }
   if(File.Exists(txFile))File.Delete(txFile);
  }
 }
 void RecoverTrash(){
  string txFile=FileAt("trash-pending.json");
  var tx=Fs.Load<TrashTx>(txFile);
  string libPath=FileAt("library.json"),recPath=FileAt("receipt.json");
  if(!tx.Committed){
   if(!String.IsNullOrEmpty(tx.StagedDir)&&Directory.Exists(tx.StagedDir)&&!String.IsNullOrEmpty(tx.SourceDir)&&!Directory.Exists(tx.SourceDir)){
    Fs.Need(TreeStamp(tx.StagedDir)==tx.TreeStamp,"暂存目录内容变化，已停止恢复");
    Directory.Move(tx.StagedDir,tx.SourceDir);
   }
   if(tx.PriorLibraryExisted)WriteAtomic(libPath,Fs.Utf.GetBytes(tx.PriorLibraryJson));
   if(tx.PriorReceiptExisted)WriteAtomic(recPath,Fs.Utf.GetBytes(tx.PriorReceiptJson));
   else if(File.Exists(recPath))File.Delete(recPath);
   try{string wrap=Path.GetDirectoryName(tx.StagedDir);if(!String.IsNullOrEmpty(wrap)&&Directory.Exists(wrap)&&!Directory.EnumerateFileSystemEntries(wrap).Any())Directory.Delete(wrap,false);}catch{}
   File.Delete(txFile);
   Db=Fs.Load<Store>(libPath);Installed=Fs.Load<Receipt>(recPath);
   revision=Fs.Actual(libPath);receiptRevision=Fs.Actual(recPath);
   ReadAdoptions();
   return;
  }
  if(!String.IsNullOrEmpty(tx.StagedDir)&&Directory.Exists(tx.StagedDir)){
   Fs.Need(TreeStamp(tx.StagedDir)==tx.TreeStamp,"暂存目录已变化，请手动检查");
   Recycle(tx.StagedDir,true);
  }
  if(tx.Adopted&&!String.IsNullOrEmpty(tx.EvidenceRel)){
   string evidencePath=GP(tx.EvidenceRel);
   if(File.Exists(evidencePath)&&Fs.Actual(evidencePath)==tx.EvidenceHash)Recycle(evidencePath,false);
   string pluginDir=GP(Plugins+tx.Folder);
   if(Directory.Exists(pluginDir))CleanupKnownEmptyDirs(pluginDir,tx.KnownDirs);
  }
  try{string wrap=Path.GetDirectoryName(tx.StagedDir);if(!String.IsNullOrEmpty(wrap)&&Directory.Exists(wrap)&&!Directory.EnumerateFileSystemEntries(wrap).Any())Directory.Delete(wrap,false);}catch{}
  File.Delete(txFile);
 }
}
}
