using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Lmm {
public class Part {
    public string Target, Hash, Original, Source, SourceHash;
    [ScriptIgnore] public byte[] FieldPatch;
    public string Variant="";
    public bool Paired,Generated,LocalCache,ExactCache;
    public long Size;
}
public class Mod {
    public Manager.NativePack Package;
    public int PluginSchema,RestoredEffects;
    [ScriptIgnore] public bool WarnHook{get{return Warnings.Any(w=>w.Contains("原生挂钩"));}}
    public bool BorrowedMain,VoiceIndexed,DeclaredKey;
    public string AudioOwner="";
    [ScriptIgnore] public string CoverPreview="",CoverThumb="",CoverSource="";
    [ScriptIgnore] public bool CustomCover;
    [ScriptIgnore] public List<IdentityLink> Identities=new List<IdentityLink>();
    public List<PluginInfo> Managed=new List<PluginInfo>();
    [ScriptIgnore] public List<NativeModuleInfo> NativeModules=new List<NativeModuleInfo>();
    public string Description="",Origin="",SoundOrigin="",Inventory=""; public List<string> Tags=new List<string>();
    public string Id="", Name="", Version="", Kind="", Owner="", Note="", Sinner="", Folder="", NativeId="", Fingerprint="", Art="";
    public List<string> Guids=new List<string>(), Claims=new List<string>(), Warnings=new List<string>();
    public List<Part> Parts=new List<Part>();
    public string AdoptGame="",AdoptCache="",Location="",Group="",Key="",Author="",Cover="",Evidence="",EvidenceHash="",Digest="";
    public List<string> Requires=new List<string>(), Mutex=new List<string>(), Hooks=new List<string>();
    public List<Option> Options=new List<Option>();
    public List<Part> Previous=new List<Part>();
    public bool Blocked, Approved, Active;
    public bool Adopted {get{return Evidence!="";}}
    public bool Loader {get{return Kind=="LVB"||Kind=="加载器"||IsGuest&&NativeId=="example"||Note.StartsWith("已委派");}}
    public int Count;
    public long Bytes;
    public bool IsDirect {get{return Kind=="原版 LVH";}}
    public bool IsGuest {get{return Kind=="LVH";}}
    public bool Locked {get{return Owner.StartsWith("external");}}
    public string Label {get{return Owner=="external-registered"?"外部登记":Owner=="external-unknown"?"未知来源":Owner=="managed"?"已托管":"模组库";}}
}
public class Profile {
    public string Name="默认方案";
    public List<string> Members=new List<string>(),Order=new List<string>();
    public List<string> On=new List<string>(),Off=new List<string>();
    public Dictionary<string,string> Picks=new Dictionary<string,string>();
    public Profile Copy(){return Fs.Json().Deserialize<Profile>(Fs.Encode(this));}
}
public class Store {
    public string Game="", Cache="", Selected="默认方案";
    public List<string> Libraries=new List<string>();
    public Organize Layout=new Organize();
    public List<Mod> Items=new List<Mod>();
    public List<Profile> Profiles=new List<Profile>{new Profile()};
    [ScriptIgnore] public Profile Current {get{return Profiles.Single(x=>x.Name==Selected);}}
}
public class Record {
    public string Id,Target,Hash,Original,PackageOriginal;
    public bool Link;
    public Dictionary<string,string> Inputs;
    public bool Includes(string id){return Inputs==null?Id==id:Inputs.ContainsKey(id);}
    public bool Matches(Mod m){
        if(m==null||!Includes(m.Id))return false;
        string hash=Inputs==null?Hash:Inputs[m.Id];
        return m.Parts.Any(p=>(p.Target==Target||Target=="winhttp.dll"&&p.Target=="winhttp_alt.dll")&&p.Hash==hash);
    }
}
public class Receipt {
    public long NativeSince;
    public string Game="",Cache="",Tx="";
    public Profile Snapshot=new Profile();
    public List<string> Accepted=new List<string>();
    public List<Record> Files=new List<Record>();
    public List<string> Dirs=new List<string>();
}
public class Step {
    public string Target,Before,After,Id;
    public bool Link;
    public string Mode {get{return After==null?"移除":Before==null?"新增":"替换";}}
}
public class CacheDifference {
    public string Target,Component,Expected,Actual,Install;
    public bool Unregistered,LocalCache,AlreadyBacked;
    public long Bytes;
}
public class TextDifference {
    public string Target,PreviousOriginal,PreviousDeployed,Actual,Mode;
    public bool Restored;
}
public class Plan {
    public List<CacheDifference> CacheDifferences=new List<CacheDifference>();
    public string CacheApproval {get{
        if(CacheDifferences.Count==0)return "";
        return Fs.Hash(Fs.Utf.GetBytes(Fs.Encode(new{Next.Game,Next.Cache,CacheDifferences})));
    }}
    public List<TextDifference> TextDifferences=new List<TextDifference>();
    public string TextApproval {get{
        if(TextDifferences.Count==0)return "";
        return Fs.Hash(Fs.Utf.GetBytes(Fs.Encode(new{Next.Game,Next.Cache,TextDifferences})));
    }}
    public List<Decision> Decisions=new List<Decision>();
    public List<string> Conflicts=new List<string>();
    public List<Step> Changes=new List<Step>();
    public int Kept,Registered,Unknown,UnknownCache;
    public bool Restore;
    public Receipt Next=new Receipt();
    public string Summary {get{return String.Format("变更 {0} 项   ·   保留 {1} 项   ·   冲突 {2} 项",Changes.Count,Kept,Conflicts.Count);}}
}
public class Journal {
    public string Game,Cache,Tx;
    public List<Step> Changes;
    public Receipt Prior,Next;
}
public class TrashTx {
    public string Tx="",Id="",Folder="",SourceDir="",StagedDir="",TreeStamp="",EvidenceRel="",EvidenceHash="",PriorLibraryJson="",PriorReceiptJson="";
    public bool Adopted,PriorLibraryExisted,PriorReceiptExisted,Committed;
    public List<string> KnownDirs=new List<string>();
}
public class Audit {
    public List<Finding> Failures=new List<Finding>();
    internal readonly Dictionary<string,MergeSource> MergeData=new Dictionary<string,MergeSource>();
    public List<Mod> External=new List<Mod>();
    public List<string> Issues=new List<string>(),Alerts=new List<string>();
    public bool GameReady,Running,Doorstop,Bep,Guest,Shared,Rodion,Pending;
    public string RuntimeBuild="",RuntimeSlot="",BepVer="",DoorVer="",ParkedMode="";
    public HashSet<string> FailedModules=new HashSet<string>();
    public bool ManagedHost,ExternalState;
    public string HostDigest="",AssemblyHash="",LvhStatus="",LvhNote="",LvhProvider="";
    public string[] LiveCapabilities;
    public Manager.ModuleSpec[] ExternalModules=new Manager.ModuleSpec[0];
    public bool RuntimeMigrated,ParkedBep,ParkedLvh;
    public List<Part> OriginalFiles=new List<Part>();
    public bool HostAvailable,DualProxy,LegacyBridge,AltPresent,ExternalNative,OriginalLoaded,OriginalFailed,OriginalPartial;
    public string OriginalNote="",OriginalTime="";
    public Dictionary<string,string> NativeStates=new Dictionary<string,string>(Fs.Eq);
    public bool GuestSafeMode,BepLoaded,SharedLoaded,RodionLoaded,GuestLoaded,JointIncomplete;
    internal DateTime GameStamp;
    public bool BepLogStale;
    public string BepState="absent",BepNote="",BepEvidence="",BepLogTime="";
    public bool BepIncompatible {get{return BepState=="incompatible";}}
    public bool IgnoreBepLog {get{return BepLogStale||BepState!="pending"&&BepState!="ready";}}
    public int CacheEntries,UnknownCache,Errors,Warnings,Exceptions,LoaderCount;
    public List<string> Logs=new List<string>(),Seen=new List<string>();
    public Dictionary<string,string> ModuleStates=new Dictionary<string,string>(Fs.Eq);
    public Dictionary<string,string> ModuleEvidence=new Dictionary<string,string>(Fs.Eq);
}
public static class Fs {
    static Fs(){
        AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling",false);
        AppContext.SetSwitch("Switch.System.IO.BlockLongPaths",false);
    }
    public static readonly Encoding Utf=new UTF8Encoding(false,true);
    public static readonly StringComparer Eq=StringComparer.OrdinalIgnoreCase;
    public static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=16777216,RecursionLimit=40};}
    public static string Encode(object obj){return Json().Serialize(obj);}
    public static void Need(bool ok,string err){if(!ok)throw new InvalidDataException(err);}
    public static string Plain(string p){return p!=null&&p.StartsWith(@"\\?\")?p.Substring(4):p;}
    public static string Io(string p){
        if(String.IsNullOrEmpty(p)||p.StartsWith(@"\\?\"))return p;
        string f=Full(p);
        if(f.Length>=240&&f.Length>=3&&f[1]==':'&&f[2]=='\\')return @"\\?\"+f;
        return f;
    }
    public static void DeleteTree(string dir){
        Safe(dir);
        if(!Directory.Exists(Io(dir)))return;
        foreach(var raw in Directory.GetFileSystemEntries(Io(dir))){
            string path=Plain(raw);
            Safe(path);
            if(Directory.Exists(Io(path)))DeleteTree(path);
            else File.Delete(Io(path));
        }
        Directory.Delete(Io(dir),false);
    }
    public static IEnumerable<string> WalkDirs(string d){
        Safe(d);
        foreach(var raw in Directory.GetDirectories(Io(d))){
            string path=Plain(raw);
            Safe(path);
            yield return path;
            foreach(var sub in WalkDirs(path))yield return sub;
        }
    }
    public static string Full(string f){return Plain(Path.GetFullPath(Plain(f))).TrimEnd(Path.DirectorySeparatorChar);}
    public static string Rel(string f){
        Need(!String.IsNullOrWhiteSpace(f)&&!Path.IsPathRooted(f)&&f.Length<380,"不安全的相对路径");
        f=f.Replace('\\','/');
        foreach(string seg in f.Split('/')){
            Need(seg.Length>0 && seg.Trim()==seg&&!seg.EndsWith(".")&&!seg.Any(c=>c<' '||"<>:\"|?*".Contains(c))&&
                !Regex.IsMatch(seg,@"^(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|$)",RegexOptions.IgnoreCase),"非法文件名 "+seg);
        }
        return f;
    }
    public static bool Under(string child,string dir){return Full(child).StartsWith(Full(dir)+"\\",StringComparison.OrdinalIgnoreCase);}
    public static bool Exists(string p){
        try{File.GetAttributes(Io(p));return true;}catch(FileNotFoundException){return false;}catch(DirectoryNotFoundException){return false;}
    }
    public static void Safe(string p){
        for(string t=Full(p);!String.IsNullOrEmpty(t);t=Path.GetDirectoryName(t))
            if(Exists(t))Need((File.GetAttributes(Io(t))&FileAttributes.ReparsePoint)==0,"拒绝重解析路径 "+Path.GetFileName(t));
    }
    public static string At(string dir,string rel){
        Need(!String.IsNullOrWhiteSpace(dir)&&Path.IsPathRooted(dir),"尚未指定目录");
        var p=Full(Path.Combine(dir,Rel(rel)));Need(Under(p,dir),"目录越界");Safe(p);return p;
    }
    public static IEnumerable<string> Walk(string d){
        Safe(d);
        foreach(var raw in Directory.GetFileSystemEntries(Io(d))){
            string path=Plain(raw);
            Safe(path);
            if(Directory.Exists(Io(path))){foreach(var p in Walk(path))yield return p;}
            else yield return path;
        }
    }
    public static string Hex(byte[] b){return BitConverter.ToString(b).Replace("-","").ToLowerInvariant();}
    public static string Hash(byte[] b){using(var h=SHA256.Create())return Hex(h.ComputeHash(b));}
    public static string Sha(string f){
        Safe(f);
        using(var h=SHA256.Create())using(var s=new FileStream(Io(f),FileMode.Open,FileAccess.Read,FileShare.Read))return Hex(h.ComputeHash(s));
    }
    public static string Actual(string f){Safe(f);if(!Exists(f))return null;Need(File.Exists(Io(f)),"目标并非文件");return Sha(f);}
    public static bool Digest(string h){return h!=null && Regex.IsMatch(h,@"\A[0-9a-f]{64}\z");}
    public static string Small(string f){Safe(f);Need(new FileInfo(Io(f)).Length<16777216,"配置过大");return File.ReadAllText(Io(f),Utf);}
    public static T Load<T>(string path) where T:new(){Safe(path);return Exists(path)?Json().Deserialize<T>(Small(path)):new T();}
    public static void Save(string file,object obj){
        Safe(file); Directory.CreateDirectory(Io(Path.GetDirectoryName(file)));
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{Write(tmp,Utf.GetBytes(Encode(obj)));if(Exists(file))File.Replace(Io(tmp),Io(file),null);else File.Move(Io(tmp),Io(file));}
        finally{if(File.Exists(Io(tmp)))File.Delete(Io(tmp));}
    }
    public static void Write(string f,byte[] data){
        Safe(f);Directory.CreateDirectory(Io(Path.GetDirectoryName(f)));
        using(var s=new FileStream(Io(f),FileMode.CreateNew,FileAccess.Write,FileShare.None)){s.Write(data,0,data.Length);s.Flush(true);}
    }
    public static string Size(long n){return n>=1048576?(n/1048576.0).ToString("0.0")+" MB":n>=1024?(n/1024.0).ToString("0.0")+" KB":n+" B";}
    public static string Tail(string p,int limit=262144,bool localPlayer=false){
        if(!File.Exists(Io(p)))return "";
        if(!localPlayer)Safe(p);
        else if((File.GetAttributes(Io(p))&FileAttributes.ReparsePoint)!=0)return "";
        using(var s=new FileStream(Io(p),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            s.Position=Math.Max(0,s.Length-limit);using(var r=new StreamReader(s,Encoding.UTF8))return r.ReadToEnd();
        }
    }
}
public partial class Manager {
    public readonly string Home;
    readonly bool standardHome;
    public Store Db;public Receipt Installed;
    public string Game {get{return gameRoot;}} public string Cache {get{return cacheRoot;}}
    public string FileAt(string p){return Fs.At(Home,p);}
    public string GP(string p){return Fs.At(Game,p);}
    public static string FindGame(){
        var steam=(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string)??"";
        var roots=new List<string>{steam,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam")};
        foreach(string dir in roots.ToArray()){
            try{string v=Path.Combine(dir,@"steamapps\libraryfolders.vdf");
                if(File.Exists(v))foreach(Match m in Regex.Matches(Fs.Small(v),"\"path\"\\s+\"([^\"]+)\""))
                    roots.Add(m.Groups[1].Value.Replace(@"\\",@"\"));}catch(IOException){}
        }
        foreach(var dir in roots.Where(x=>!String.IsNullOrWhiteSpace(x))){
            var g=Path.Combine(dir,@"steamapps\common\Limbus Company");
            if(File.Exists(Path.Combine(g,"LimbusCompany.exe")))return Fs.Full(g);
        }
        return "";
    }
    public Manager(string home=null,string game=null,string cache=null):this(home,game,cache,null){}
    Manager(string home,string game,string cache,StorageDraft draft){
        standardHome=home==null&&Environment.GetEnvironmentVariable("LMM_HOME")==null;
        Home=StorageRoot.Resolve(ConfiguredHome(home),"管理器数据目录",storeLinks);
        revision=Fs.Actual(FileAt("library.json"));
        receiptRevision=Fs.Actual(FileAt("receipt.json"));
        Db=Fs.Load<Store>(FileAt("library.json"));Installed=Fs.Load<Receipt>(FileAt("receipt.json"));
        if(game!=null)Db.Game=game;
        if(cache!=null)Db.Cache=cache;
        Defaults(Db,Home,standardHome);
        BindRoots(draft);
        if(!File.Exists(FileAt("trash-pending.json")))ReadAdoptions();
        foreach(var p in Db.Profiles){foreach(var id in p.On)Include(p,id);if(p.Order.Count==0) p.Order.AddRange(Db.Items.Select(x=>x.Id));}
        foreach(var m in Db.Items){
            if(m.Warnings.Remove("LCJE 文本须单独处理，LMM 不修改汉化表"))
                m.Note="旧库 LCJE 仅供对照。再次拖入原包，选择「原位更新」可取得已核对版本的汉化开关。"+m.Note;
            UpgradeComponents(m);PopulateNativeModules(m,p=>ResolvePart(m,p));
            if(m.Kind=="FMOD"&&!m.VoiceIndexed&&String.IsNullOrEmpty(m.Sinner)){
                m.Sinner=VoiceSinners(m,p=>ResolvePart(m,p));m.VoiceIndexed=true;
            }else if(m.Kind!="FMOD"&&String.IsNullOrEmpty(m.Sinner))m.Sinner=DetectSinners(m,p=>ResolvePart(m,p));
            if(String.IsNullOrEmpty(m.Cover)&&!String.IsNullOrEmpty(m.Location)&&Directory.Exists(Fs.Io(m.Location))){
                try{m.Cover=DetectCover(m.Location,Fs.Walk(m.Location).Select(f=>Fs.Rel(f.Substring(m.Location.Length+1))));}catch{}
            }
            ReadCover(m);
            m.Owner=Installed.Files.Any(a=>a.Includes(m.Id))?"managed":"";m.Active=Db.Current.On.Contains(m.Id);}
    }
    string ResolvePart(Mod m,Part p){
        if(m!=null&&p!=null&&!String.IsNullOrEmpty(m.Location)&&!String.IsNullOrEmpty(p.Source)){
            try{var fp=Fs.At(m.Location,p.Source);if(File.Exists(Fs.Io(fp)))return fp;}catch{}
        }
        if(p!=null&&Fs.Digest(p.Hash)){
            try{var bp=Blob(p.Hash);if(File.Exists(bp))return bp;}catch{}
        }
        return null;
    }
    string revision,receiptRevision;
    void CheckRoots(string g,string c,List<string> libs,List<string> links){
        CheckEntrances(g,c,libs,links);
        for(int i=0;i<libs.Count;i++){
            string root=libs[i];LibrarySafe(root,g,c);
            Fs.Need(!libs.Take(i).Any(x=>Fs.Eq.Equals(x,root)||Fs.Under(x,root)||Fs.Under(root,x)),"模组库不能重复或互相嵌套");
        }
        foreach(string dir in new[]{g,c}.Where(x=>!String.IsNullOrEmpty(x))){
            Fs.Need(!Fs.Under(Home,dir)&&!Fs.Under(dir,Home)&&!Fs.Eq.Equals(dir,Home),"仓库必须与游戏和缓存分开");}
        if(!String.IsNullOrEmpty(g))Fs.Need(!Fs.Eq.Equals(g,c)&&!Fs.Under(c,g)&&!Fs.Under(g,c),"缓存与游戏目录不能重叠");
    }
    IDisposable Lock(){
        Fs.Need((Game==""||Fs.Eq.Equals(Game,StorageRoot.Resolve(Db.Game,"游戏目录")))&&
            Fs.Eq.Equals(Cache,StorageRoot.Resolve(Db.Cache,"Unity 缓存")),"存储位置已更改，请刷新后重试。");
        foreach(var lib in Db.Libraries)Fs.Safe(lib);
        Fs.Safe(Home);Directory.CreateDirectory(Home);
        var p=FileAt("manager.lock");
        var f=File.Open(p,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        try{Fs.Need(Fs.Actual(FileAt("library.json"))==revision&&Fs.Actual(FileAt("receipt.json"))==receiptRevision,"其他窗口已修改仓库，请刷新");return f;}
        catch{f.Dispose();throw;}
    }
    void Persist(){
        Fs.Need(!File.Exists(FileAt(RuntimeTx))&&!File.Exists(FileAt("pending.json")),"有未完成事务，请先恢复");
        Fs.Save(FileAt("library.json"),Db);revision=Fs.Actual(FileAt("library.json"));
    }
    public void Paths(string g,string c){
        using(Lock()){
            string selectedGame=g,selectedCache=c;
            var links=new List<string>();
            g=StorageRoot.Resolve(g,"游戏目录",links);c=StorageRoot.Resolve(c,"Unity 缓存",links);
            var libs=new List<string>(Db.Libraries);
            if(standardHome&&Db.Items.Count==0&&libs.Count==1&&Fs.Eq.Equals(libs[0],DefaultLibrary(Game)))
                libs[0]=StorageRoot.Resolve(DefaultLibrary(g),"模组库",links);
            CheckRoots(g,c,libs,links);
            Fs.Need(Fs.Eq.Equals(Game,g)||LoadRuntime().Files.Count==0,"请先卸载托管前置再切换游戏目录");
            Fs.Need(!Db.Items.Any(x=>x.Adopted)||(Fs.Eq.Equals(Game,g)&&Fs.Eq.Equals(Cache,c)),"接管已绑定安装目录");
            Fs.Need(File.Exists(Fs.At(g,"LimbusCompany.exe"))&&Directory.Exists(c),"请选择有效的游戏和缓存目录");
            Fs.Need(Installed.Files.Count==0||(Fs.Eq.Equals(Installed.Game,g)&&Fs.Eq.Equals(Installed.Cache,c)),"请先恢复已托管的文件");
            Db.Libraries=libs;gameLinks=links;
            Db.Game=Fs.Full(selectedGame); Db.Cache=Fs.Full(selectedCache);gameRoot=g;cacheRoot=c;Persist();
        }
    }
    public void ProfileOp(string op,string name){
        using(Lock()){
            name=name.Trim();Fs.Need(name.Length>0&&name.Length<=32&&!name.Any(Char.IsControl),"方案名称须为 1–32 个字符");
            var item=Db.Profiles.FirstOrDefault(p=>Fs.Eq.Equals(p.Name,name));
            if(op=="new"||op=="clone"){
                Fs.Need(item==null,"已有同名方案");
                item=op=="clone"?Db.Current.Copy():new Profile();item.Name=name;
                Db.Profiles.Add(item);
            }
            Fs.Need(item!=null,"找不到方案");
            if(op=="delete"){Fs.Need(Db.Profiles.Count>1,"至少保留一个方案");Db.Profiles.Remove(item);item=Db.Profiles.First();}
            else Fs.Need(new[]{"new","clone","use"}.Contains(op),"未知命令");
            Db.Selected=item.Name;Sync();Persist();
        }
    }
    public void Toggle(string id,bool on){
        using(Lock()){
            Mod m=Db.Items.SingleOrDefault(x=>x.Id==id);
            Fs.Need(m!=null&&!m.Locked,"外部项目受保护");
            Fs.Need(!on||!m.Blocked,"此包只可查看，无法启用");
            Include(Db.Current,id);Db.Current.On.Remove(id);if(on)Db.Current.On.Add(id);m.Active=on;Persist();
        }
    }
    public void Trust(string id,string hash){
        using(Lock()){
            Mod m=Db.Items.Single(x=>x.Id==id);
            Fs.Need((m.IsGuest||m.IsDirect&&m.Fingerprint==NativeDigest(m))&&!m.Blocked&&Fs.Digest(hash)&&m.Fingerprint==hash,"原生模块摘要不匹配或不受支持");m.Approved=true;Persist();
        }
    }
    public void Forget(string id){
        using(Lock()){
            Fs.Need(!Installed.Files.Any(x=>x.Includes(id)),"请先停用并部署");var m=Db.Items.Single(x=>x.Id==id);
            Fs.Need(!m.Adopted&&!Installed.Snapshot.On.Contains(id),"尚有接管或部署记录");DropIndex(m);Persist();
        }
    }
}
}

