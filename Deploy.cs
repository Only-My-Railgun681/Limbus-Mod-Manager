using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
namespace Lmm {
public partial class Manager {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateHardLink(string newName,string existing,IntPtr reserved);
    public static bool Immutable(string target){
        return !NativeTarget(target)&&!target.StartsWith("cache/")&&Regex.IsMatch(target,@"\.(dll|png|jpg|wav|ogg|mp3|flac|bundle|webp)$",RegexOptions.IgnoreCase);
    }
    public string LinkRoot {
        get{
            string drive=Path.GetPathRoot(Game);
            if(!standardHome||String.IsNullOrEmpty(drive)||Fs.Eq.Equals(drive,Path.GetPathRoot(Home)))return FileAt("links");
            return Fs.At(drive,".lmm/"+Fs.Hash(Fs.Utf.GetBytes(Home)).Substring(0,16)+"/links");
        }
    }
    bool CanLink(string target){
        if(target==Entry||!Immutable(target))return false;
        try{
            var root=Path.GetPathRoot(Game);return Fs.Eq.Equals(root,Path.GetPathRoot(LinkRoot))&&new DriveInfo(root).DriveFormat=="NTFS";
        }catch{return false;}
    }
    public string Target(string key){
        if(key==Entry)return GP(Entry);
        ValidateTarget(key,true);
        return key.StartsWith("cache/")?Fs.At(Cache,key.Substring(6)):GP(key);
    }
    void ValidReceipt(Receipt rec){
        if(rec.Files.Count==0){Fs.Need(rec.Dirs.Count==0,"孤立的目录回执");return;}
        foreach(string d in rec.Dirs){
            Fs.Need((d.StartsWith(Plugins)||d.StartsWith(Config)||d.StartsWith(GuestBase)||IsVisual(d+"/"))&&rec.Files.Any(f=>f.Target.StartsWith(Fs.Rel(d)+"/",StringComparison.OrdinalIgnoreCase)),"非法的目录回执");
        }
        Fs.Need(Fs.Eq.Equals(rec.Game,Game)&&Fs.Eq.Equals(rec.Cache,Cache),"回执目录不一致");
        var seen=new HashSet<string>(Fs.Eq);
        foreach(var item in rec.Files){
            if(item.Target==Entry){
                Fs.Need(seen.Add(Entry)&&!rec.Files.Any(q=>q.Target==Alt)&&item.Original==null&&item.PackageOriginal==null&&
                    item.Inputs==null&&!item.Link&&Fs.Digest(item.Hash)&&Db.Items.Any(m=>m.Id==item.Id&&m.IsDirect&&
                    m.Parts.Concat(m.Previous).Any(q=>q.Target==Alt&&q.Hash==item.Hash))&&ValidHost(Blob(item.Hash),item.Hash),"无效的独立宿主回执");
                continue;
            }
            ValidateTarget(item.Target,true);
            Fs.Need(seen.Add(item.Target)&&Fs.Digest(item.Hash)&&(item.Original==null||Fs.Digest(item.Original)),"无效或重复的回执");
            if(item.PackageOriginal!=null)Fs.Need(item.Target.StartsWith("cache/")&&Fs.Digest(item.PackageOriginal)&&Fs.Digest(item.Original),"现场备份回执不符");
            if(item.Inputs!=null){CheckComposition(item,rec);continue;}
            if(item.Target==Approv){Fs.Need(item.Id=="@guest","信任清单回执无效");continue;}
            var mod=Db.Items.SingleOrDefault(m=>m.Id==item.Id);
            if(TextTarget(item.Target)){Fs.Need(IsK15Text(item.Target),"缺少文字合并回执");CheckK15TextReceipt(mod,item);continue;}
            var part=mod==null?null:mod.Parts.Concat(mod.Previous).FirstOrDefault(q=>q.Target==item.Target&&q.Hash==item.Hash&&q.Original==(item.PackageOriginal??item.Original));
            Fs.Need(part!=null,"回执与库不符 "+item.Target);
            if(item.Target.StartsWith("cache/")||item.Target.StartsWith(Desktop)){
                Fs.Need(ValidAsset(part),"未知的资源回执");
            }else Fs.Need(item.Original==null&&(!NativeTarget(item.Target)||mod.IsDirect&&(item.Target!=Alt||ValidHost(Blob(item.Hash),item.Hash))),"不允许接管外部文件");
        }
    }
    public Plan Preview(bool restore=false){return Compute(Scan(),restore,null);}
    public Plan Preview(Audit a,bool restore){return Compute(a,restore,null);}
    Plan Compute(Audit a,bool restore,Dictionary<string,byte[]> generated,Dictionary<string,string> releases=null){
        var p=new Plan{UnknownCache=a.UnknownCache,Restore=restore,Registered=a.External.Count(x=>x.Owner==Registered),Unknown=a.External.Count(x=>x.Owner==Unknown)};
        p.Next=new Receipt{Game=Game,Cache=Cache,Tx=Guid.NewGuid().ToString("N")};
        p.Next.Snapshot=restore?new Profile{Name=Db.Selected}:Db.Current.Copy();
        p.Next.Accepted.AddRange(Installed.Accepted);
        p.Next.NativeSince=Installed.NativeSince;
        if(!restore){
            p.Decisions=Decisions(a);
            p.Conflicts.AddRange(p.Decisions.Where(d=>d.Blocks).Select(d=>d.Reason+" · "+d.Slot));
        }
        p.Conflicts.AddRange(a.Issues);
        if(a.Running)p.Conflicts.Add("游戏运行中，部署已锁定");
        if(!a.GameReady)return p;
        if(!restore&&Db.Current.On.Count>0&&a.External.Any(x=>x.Guids.Any(g=>a.External.Any(y=>x!=y&&y.Guids.Contains(g,Fs.Eq)))))p.Conflicts.Add("已有外部插件 GUID 重复");
        try{
            ValidReceipt(Installed);
            var old=Installed.Files.ToDictionary(x=>x.Target,Fs.Eq);
            var desired=new Dictionary<string,Record>(Fs.Eq);
            var guids=new Dictionary<string,string>(Fs.Eq);
            var held=new HashSet<string>(Fs.Eq);
            foreach(var m in a.External){
                foreach(string g in m.Guids)guids[g]=m.Name;
                foreach(string target in m.Claims)held.Add(target);
            }
            var mods=restore?new List<Mod>():Db.Current.On.Select(id=>Db.Items.Single(x=>x.Id==id)).ToList();
            var shared=ResolveHost(Db.Items,p.Next.Snapshot,a);
            if(a.ParkedMode=="none"&&Installed.Files.Any(f=>IsHostSlot(f.Target)))p.Conflicts.Add("请先在加载器页恢复已暂停的入口，再调整托管文件");
            var native=mods.Where(m=>m.IsGuest).OrderBy(m=>m.NativeId,StringComparer.Ordinal).ToList();
            if(mods.Any(m=>(m.Kind=="BepInEx"||m.Parts.Any(ManagedDll))&&NeedsManaged(m,Db.Current)||m.Kind=="语音"||m.IsGuest)&&!(a.Doorstop&&a.Bep))
                p.Conflicts.Add("加载器 · 需要已启用的 Doorstop 与 BepInEx IL2CPP");
            if(native.Count>0 && !a.Guest)p.Conflicts.Add("LVH · 缺少 Lvb.Guest 联合宿主");
            if(native.Count>0&&native.Count+a.External.Count(m=>m.Kind=="LVH"&&m.Active)>16)p.Conflicts.Add("LVH · 超过 16 个原生模块上限");
            if(native.Count>0&&native.Count+a.External.SelectMany(x=>x.Claims).Count(t=>t.StartsWith(GuestBase)&&t.EndsWith(".plugin",StringComparison.OrdinalIgnoreCase))>32)p.Conflicts.Add("LVH · 超过 32 份描述文件上限");
            var composed=new HashSet<string>(Fs.Eq);
            foreach(var m in mods){
                if(m.Blocked)p.Conflicts.Add("不兼容 · "+m.Name);
                foreach(var g in ActiveGuids(m,Db.Current)){
                    string other;
                    if(guids.TryGetValue(g,out other))p.Conflicts.Add("GUID 重复 · "+g+" · "+other+" 与 "+m.Name);
                    else guids.Add(g,m.Name);
                }
                if(m.IsGuest){
                    if(!m.Approved||!m.Parts.Any(f=>f.Target==GuestBase+m.NativeId+".dll"&&f.Hash==m.Fingerprint))
                        p.Conflicts.Add("LVH · 尚未审核此版本 "+m.Name);
                    if(a.External.Any(x=>Fs.Eq.Equals(x.NativeId,m.NativeId)))p.Conflicts.Add("LVH ID 已占用 · "+m.NativeId);
                }
                CheckOptions(m,Db.Current);
                VerifySources(m,Enabled(m,Db.Current));
                foreach(var part in Enabled(m,Db.Current)){
                    if(shared.Skip(m,part))continue;
                    string k=part.Target;ValidateTarget(k,m.IsDirect||k.StartsWith(Desktop)||TextTarget(k));
                    bool asset=k.StartsWith("cache/")||k.StartsWith(Desktop);
                    if((TextTarget(k)||k.StartsWith(Desktop))&&p.Decisions.Any(d=>(d.Blocks||d.State=="待选择")&&(d.Slot==k||d.Parent==k)))continue;
                    if(k.StartsWith(Desktop)&&(!ValidAsset(part)||Fs.Actual(Blob(part.Hash))!=part.Hash)){
                        p.Conflicts.Add("语音库源文件已变化 · "+m.Name+" / "+Path.GetFileName(k));continue;
                    }
                    var choice=p.Decisions.FirstOrDefault(d=>d.Resolved&&!d.History&&(d.State=="共用"||d.State=="整库共用"||d.State=="合并"||d.State=="可选择")&&Fs.Eq.Equals(d.Slot,k));
                    if(TextTarget(k)||VoiceBank(part)&&choice!=null&&choice.State=="合并"){
                        if(held.Contains(k))p.Conflicts.Add("外部项目占用 · "+k);
                        if(composed.Add(k)){
                            try{PlanComposition(k,mods,old,desired,generated,p.TextDifferences);}
                            catch(Exception e){p.Conflicts.Add(Path.GetFileName(k)+" · "+e.Message+"。可关闭对应组件后重试");}
                        }
                        continue;
                    }
                    if(choice!=null&&choice.Next!=m.Id)continue;
                    if(desired.ContainsKey(k)){p.Conflicts.Add((asset?"相同缓存":"目标文件重复")+" · "+k);continue;}
                    if(held.Contains(k))p.Conflicts.Add("外部项目占用 · "+k);
                    if(asset){
                        CheckCommunityCache(part,p.Conflicts);
                        if(!ValidAsset(part))p.Conflicts.Add("未登记原版缓存 · "+k);
                    }else if(k.StartsWith(Plugins)){
                        var folder=k.Substring(Plugins.Length).Split('/')[0];
                        bool owned=m.Adopted&&Fs.Eq.Equals(m.Folder,folder);
                        if(!String.IsNullOrEmpty(m.AudioOwner)&&AudioTarget(part))
                            owned=mods.Any(x=>x.Id==m.AudioOwner&&x.Adopted&&Fs.Eq.Equals(x.Folder,folder)&&Enabled(x,Db.Current).Any(f=>AudioTarget(f)&&Fs.Eq.Equals(f.Target,k)));
                        if((Fs.Exists(GP(folder+".Backup/installed.json"))||Fs.Exists(GP(Plugins+folder+"/.pt10415-manifest.json")))&&!owned||a.External.Any(x=>Fs.Eq.Equals(x.Folder,folder)))p.Conflicts.Add("外部目录受保护 · "+folder);
                    }
                    if(!k.StartsWith(Desktop)&&Fs.Actual(Blob(part.Hash))!=part.Hash)p.Conflicts.Add("仓库文件缺失或已变更 · "+k);
                    desired[k]=new Record{Id=m.Id,Target=k,Hash=part.Hash,Original=part.Original,Link=CanLink(k)};
                }
            }
            if(desired.Keys.Concat(a.OriginalFiles.Select(f=>f.Target)).Distinct(Fs.Eq).Count(k=>IsVisual(k)&&k.EndsWith(".plugin")&&k!=Visual+"form.plugin")>16)
                p.Conflicts.Add("原版 LVH 超过 16 个 ABI-1 插件上限");
            if(desired.Keys.Any(IsVisual)&&!shared.Fixed){
                var owner=shared.Host;
                if(owner!=null){
                    var host=owner.Parts.Single(f=>f.Target==Alt);
                    Fs.Need(Db.Libraries.Contains(Path.GetDirectoryName(owner.Location),Fs.Eq)&&
                        Fs.Actual(Fs.At(owner.Location,host.Source))==host.Hash&&Fs.Actual(Blob(host.Hash))==host.Hash,"共享宿主缺失或已修改，请重新导入原包");
                    string slot=a.Doorstop?Alt:Entry;
                    desired[slot]=new Record{Id=owner.Id,Target=slot,Hash=host.Hash};
                }else p.Conflicts.Add("缺少已信任的原版 LVH 宿主");
            }
            if(native.Count>0){
                Record prev;
                string baseHash=old.TryGetValue(Approv,out prev)?prev.Original:Fs.Actual(GP(Approv));
                string orig=baseHash==null?"":Fs.Small(prev==null?GP(Approv):Blob(baseHash));
                var existing=Approval(orig);
                var b=new StringBuilder(orig);
                if(orig.Length>0&&!orig.EndsWith("\n"))b.Append('\n');
                foreach(var m in native){
                    if(existing.ContainsKey(m.NativeId)){p.Conflicts.Add("外部信任记录已占用 · "+m.NativeId);continue;}
                    b.Append(m.NativeId+" "+m.Fingerprint+"\n");existing.Add(m.NativeId,m.Fingerprint);
                }
                var data=Fs.Utf.GetBytes(b.ToString());string digest=Fs.Hash(data);
                Fs.Need(data.Length<=16384,"Guest 信任记录过大");
                if(generated!=null)generated[digest]=data;
                desired[Approv]=new Record{Id="@guest",Target=Approv,Hash=digest,Original=baseHash};
            }
            foreach(string k in old.Keys.Union(desired.Keys,Fs.Eq).OrderBy(k=>IsHostSlot(k)?(desired.ContainsKey(k)?2:-1):k==Approv?1:0).ThenBy(k=>k,StringComparer.Ordinal)){
                Record was,next;old.TryGetValue(k,out was);desired.TryGetValue(k,out next);
                if(!restore&&p.Decisions.Any(d=>(d.Blocks||d.State=="待选择")&&(d.Slot==k||d.Parent==k))&&(TextTarget(k)||k.StartsWith(Desktop)))continue;
                if(was!=null&&k.StartsWith(Plugins)){
                    string dir=k.Substring(Plugins.Length).Split('/')[0];
                    if(!OwnFolder(dir)&&(Fs.Exists(GP(dir+".Backup/installed.json"))||Fs.Exists(GP(Plugins+dir+"/.pt10415-manifest.json"))))
                        p.Conflicts.Add("外部安装记录与回执重叠 · "+dir);
                }
                var cur=Fs.Actual(Target(k));string expected=was!=null?was.Hash:next.Original;
                string observed;
                if(releases!=null&&was!=null&&next==null&&releases.TryGetValue(k,out observed)){
                    Fs.Need(cur==observed&&cur!=was.Hash&&(cur==null||ResourceKey(k)),"现场记录已变化，请重新体检");
                    Fs.Need(was.Original==null||Fs.Actual(Blob(was.Original))==was.Original,"原件备份缺失 · "+k);
                    continue;
                }
                TextDifference textDiff=null;
                if(TextTarget(k)&&was!=null&&cur!=null&&cur!=was.Hash){
                    textDiff=p.TextDifferences.FirstOrDefault(d=>Fs.Eq.Equals(d.Target,k));
                    if(next!=null&&textDiff!=null&&textDiff.Actual==cur&&textDiff.Mode=="remerge"){
                        expected=cur;
                    }else if(next==null){
                        bool validLive=false;
                        try{new TextTable(Target(k),cur);validLive=true;}catch{}
                        if(validLive){
                            if(textDiff==null)p.TextDifferences.Add(new TextDifference{Target=k,PreviousOriginal=was.Original,PreviousDeployed=was.Hash,Actual=cur,Restored=cur==was.Original,Mode="release"});
                            continue;
                        }
                    }
                }
                if(k.StartsWith("cache/")&&next!=null){
                    string known;
                    var owner=mods.Single(x=>x.Id==next.Id);
                    var part=owner.Parts.Single(f=>f.Target==k);
                    bool unregistered=!Baseline(k,out known)&&!ReviewedAsset(part);
                    if(part.LocalCache){
                        Fs.Need(LooseCacheTarget(Blob(part.Hash),part.ExactCache?k.Substring(6):"")==k,"独立皮肤的缓存位置已变化");
                        Fs.Need(was!=null||cur!=next.Hash,"已有相同的非托管皮肤，缺少可还原的原件");
                    }
                    bool confirm=part.LocalCache?(was==null||was.Hash!=next.Hash):
                        was==null&&(cur!=expected||unregistered);
                    if(confirm){
                        Fs.Need(cur!=null,"缓存缺失，请先在游戏中下载此资源 · "+k);
                        Fs.Need(!held.Contains(k)&&UnityContainer(Target(k)),"无法确认本机缓存备份，请检查文件是否完整 · "+k);
                        var opt=owner.Options.FirstOrDefault(o=>o.Targets.Contains(k,Fs.Eq));
                        p.CacheDifferences.Add(new CacheDifference{Target=k,Component=owner.Name+(opt==null?"":" / "+opt.Name),
                            Expected=next.Original,Actual=cur,Install=next.Hash,Unregistered=unregistered,LocalCache=part.LocalCache,
                            AlreadyBacked=was!=null,Bytes=new FileInfo(Fs.Io(Target(k))).Length});
                        if(was==null)expected=cur;
                    }
                    if(confirm||was!=null&&(was.PackageOriginal!=null||part.LocalCache)){
                        // Always carry the first backup through updates and profile switches.
                        next.PackageOriginal=next.Original;
                        next.Original=was==null?cur:was.Original;
                    }
                }
                if(cur!=expected){
                    string label="";
                    if(was==null){
                        var owner=mods.FirstOrDefault(m=>m.Id==next.Id);
                        var opt=owner==null?null:owner.Options.FirstOrDefault(o=>o.Targets.Contains(k,Fs.Eq));
                        if(opt!=null)label=owner.Name+" / "+opt.Name+" · ";
                    }
                    p.Conflicts.Add(label+(was!=null?"已托管文件漂移":k.StartsWith("cache/")?"缓存缺失或原版已更新":k.StartsWith(Desktop)?"语音库缺失或与原版不符":"未托管文件受保护")+" · "+k);continue;
                }
                if(was!=null && was.Original!=null && Fs.Actual(Blob(was.Original))!=was.Original){
                    p.Conflicts.Add("原件备份缺失 · "+k);continue;
                }
                string dst=next==null?was.Original:next.Hash;
                if(next!=null){
                    if(was!=null)Fs.Need(was.Original==next.Original||(textDiff!=null&&textDiff.Mode=="remerge"&&next.Original==cur),"原始归属不符");
                    if(cur==dst && was!=null)next.Link=was.Link;
                    p.Next.Files.Add(next);
                }
                if(cur==dst){p.Kept++;continue;}
                p.Changes.Add(new Step{Id=(next??was).Id,Target=k,Before=cur,After=dst,Link=next!=null&&next.Link});
            }
            foreach(var rec in p.Next.Files.Where(f=>f.Target.StartsWith(Plugins)||f.Target.StartsWith(Config)||f.Target.StartsWith(GuestBase)||IsVisual(f.Target))){
                var dir=rec.Target;int root=rec.Target.StartsWith(Plugins)?Plugins.Length:rec.Target.StartsWith(Config)?Config.Length:IsVisual(rec.Target)?0:GuestBase.Length;
                while(dir.LastIndexOf('/')>=root){
                    dir=dir.Substring(0,dir.LastIndexOf('/'));
                    if(!p.Next.Dirs.Contains(dir,Fs.Eq)&&(Installed.Dirs.Contains(dir,Fs.Eq)||!Fs.Exists(GP(dir))))p.Next.Dirs.Add(dir);
                }
            }
            ValidReceipt(p.Next);
        }catch(Exception e){p.Conflicts.Add("预检停止 · "+e.Message);}
        p.Conflicts=p.Conflicts.Distinct().ToList();return p;
    }
    void Closed(){
        Fs.Need(!IsRunning(),"游戏运行中，请退出后部署。当前方案已保存在仓库。");
    }
    static bool Same(Receipt a,Receipt b){return Fs.Encode(a.Files)==Fs.Encode(b.Files);}
    void WriteReceipt(Receipt rec){
        Fs.Save(FileAt("receipt.json"),rec);Installed=rec;receiptRevision=Fs.Actual(FileAt("receipt.json"));
    }
    void VerifyChanges(Journal j){
        Fs.Need(j.Game==Game&&j.Cache==Cache&&j.Tx==j.Next.Tx&&Regex.IsMatch(j.Tx,@"\A[a-f0-9]{32}\z"),"事务不属于当前目录");
        ValidReceipt(j.Next);ValidReceipt(j.Prior);
        Fs.Need(Same(Installed,j.Next)||Same(Installed,j.Prior),"回执与事务不一致");
        var set=new HashSet<string>(Fs.Eq);
        foreach(var s in j.Changes){
            var old=j.Prior.Files.SingleOrDefault(x=>x.Target==s.Target);
            var next=j.Next.Files.SingleOrDefault(x=>x.Target==s.Target);
            bool textRefresh=TextTarget(s.Target)&&old!=null&&next!=null&&next.Original!=old.Hash&&s.Before==next.Original&&s.After==next.Hash&&Fs.Digest(s.Before);
            Fs.Need(set.Add(s.Target)&&(old!=null||next!=null)&&(textRefresh||s.Before==(old==null?next.Original:old.Hash)&&s.After==(next==null?old.Original:next.Hash)),"非法的事务操作");
            if(s.Before!=null)Fs.Need(Fs.Actual(Blob(s.Before))==s.Before,"缺少回滚原件 "+s.Target);
        }
    }
    string Temp(Step step,string tx){return Target(step.Target)+".lmm-"+tx+".tmp";}
    void Replace(Step step,Journal j,bool undo){
        string target=Target(step.Target);
        string before=undo?step.After:step.Before,after=undo?step.Before:step.After;
        string actual=Fs.Actual(target);
        if(undo&&actual==after&&before!=after)return;
        Fs.Need(actual==before,"写入前检测到外部改动 "+step.Target);
        if(after==null){
            Fs.Need(before!=null&&Fs.Actual(target)==before,"拒绝删除外部文件");
            File.Delete(target);
        }else{
            string src=Blob(after),tmp=Temp(step,j.Tx);
            Directory.CreateDirectory(Path.GetDirectoryName(target));Fs.Safe(tmp);
            Fs.Need(!Fs.Exists(tmp)&&Fs.Actual(src)==after,"暂存文件冲突或仓库损坏");
            bool linked=false;
            if(!undo&&step.Link&&Immutable(step.Target)){
                // A writable target must never alias the canonical object or a rollback backup.
                try{
                string mirror=Fs.At(LinkRoot,after);
                if(Fs.Actual(mirror)!=after){
                    Directory.CreateDirectory(Path.GetDirectoryName(mirror));
                    if(File.Exists(mirror))File.Delete(mirror);
                    File.Copy(src,mirror);
                }
                if(Fs.Sha(mirror)==after)linked=CreateHardLink(tmp,mirror,IntPtr.Zero);
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            if(!linked){
                using(var input=File.OpenRead(src))using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    input.CopyTo(output);output.Flush(true);
                }
            }
            if(!undo){var next=j.Next.Files.SingleOrDefault(x=>x.Target==step.Target);if(next!=null)next.Link=linked;}
            Fs.Need(Fs.Sha(tmp)==after&&Fs.Actual(target)==before,"写入前复核失败 "+step.Target);
            if(!undo&&step.Target.StartsWith("cache/")&&Db.Items.Any(x=>x.Id==step.Id&&x.Parts.Any(p=>p.LocalCache&&!p.ExactCache&&p.Target==step.Target&&p.Hash==after))){
                string rel=step.Target.Substring(6);
                var matches=CacheVersions(rel);
                Fs.Need(matches.Length==1&&Fs.Eq.Equals(matches[0],rel),"写入前缓存版本已变化，请重新预检");
            }
            if(before==null)File.Move(tmp,target);else File.Replace(tmp,target,null);
        }
        Fs.Need(Fs.Actual(target)==after,"写入后复核失败 "+step.Target);
    }
    void Prune(Receipt from,Receipt to){
        foreach(var d in from.Dirs.Except(to.Dirs,Fs.Eq).OrderByDescending(x=>x.Length)){
            string path=GP(d);
            try{if(Directory.Exists(path)&&!Directory.EnumerateFileSystemEntries(path).Any())Directory.Delete(path,false);}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    void RollBack(Journal j){
        VerifyChanges(j);
        foreach(var s in j.Changes){
            string cur=Fs.Actual(Target(s.Target));
            Fs.Need(cur==s.Before||cur==s.After,"外部改动，暂停回滚 "+s.Target);
        }
        foreach(var s in j.Changes.AsEnumerable().Reverse()){
            var tmp=Temp(s,j.Tx);Fs.Safe(tmp);
            if(File.Exists(tmp)){string h=Fs.Sha(tmp);Fs.Need(h==s.Before||h==s.After,"暂存文件异常，保留以供检查");File.Delete(tmp);}
            Closed();Replace(s,j,true);
        }
        Prune(j.Next,j.Prior);WriteReceipt(j.Prior);
        File.Delete(FileAt("pending.json"));
    }
    public void Recover(){
        using(Lock()){
            Closed();
            if(Fs.Exists(FileAt(RuntimeTx))){using(RuntimeLock())UndoRuntime(Fs.Load<RuntimeJournal>(FileAt(RuntimeTx)));return;}
            string path=FileAt("pending.json"),trashTx=FileAt("trash-pending.json");
            Fs.Need(File.Exists(path)||File.Exists(trashTx),"没有未完成的事务");
            if(File.Exists(trashTx)){RecoverTrash();if(!File.Exists(path))return;}
            using(var exclusive=new FileStream(GP(".lmm-deploy.lock"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1024,FileOptions.DeleteOnClose))
                RollBack(Fs.Load<Journal>(path));
        }
    }
    public bool LinkReady { get{return !String.IsNullOrEmpty(Game)&&CanLink(Plugins+"x.dll");} }
    public int Convertible {get{return Installed.Files.Count(x=>!x.Link&&CanLink(x.Target));}}
    public Plan Relink(){return Apply(false,true,"","");}
    public Plan Apply(bool restore,string cacheApproval="",string textApproval=""){return Apply(restore,false,cacheApproval,textApproval);}
    Plan Apply(bool restore,bool relink,string cacheApproval,string textApproval){
        using(Lock()){
            Closed();
            var generated=new Dictionary<string,byte[]>();
            var p=Compute(Scan(),restore,generated);
            Fs.Need(p.Conflicts.Count==0,String.Join("\n",p.Conflicts.Take(8)));
            Fs.Need(p.CacheApproval==(cacheApproval??""),"缓存版本差异未确认或现场已变化，请重新预览并确认备份");
            Fs.Need(p.TextApproval==(textApproval??""),"汉化基线差异未确认或现场已变化，请重新预览并确认重新合并");
            return CommitPlan(p,relink,generated,null);
        }
    }
    Plan CommitPlan(Plan p,bool relink,Dictionary<string,byte[]> generated,Dictionary<string,string> releases){
            if(relink){
                Fs.Need(p.Changes.Count==0&&Same(Installed,p.Next),"请先部署当前方案");
                foreach(var f in p.Next.Files.Where(r=>!r.Link&&CanLink(r.Target)))
                    p.Changes.Add(new Step{Id=f.Id,Target=f.Target,Before=f.Hash,After=f.Hash,Link=true});
            }
            if(p.Changes.Count==0&&Same(Installed,p.Next)&&Fs.Encode(Installed.Snapshot)==Fs.Encode(p.Next.Snapshot))return p;
            foreach(var kv in generated){
                string path=Blob(kv.Key);
                if(!File.Exists(path))Fs.Write(path,kv.Value);
                Fs.Need(Fs.Sha(path)==kv.Key,"生成文件的缓存校验失败");
            }
            foreach(var s in p.Changes)if(s.Before!=null)Keep(Target(s.Target),s.Before);
            // An unchanged main bank also needs a rollback object for an assets-only pair.
            foreach(var r in p.Next.Files.Where(x=>BankTarget(x.Target)&&x.Original==x.Hash))
                if(Fs.Actual(Blob(r.Original))!=r.Original)Keep(Target(r.Target),r.Original);
            foreach(var diff in p.CacheDifferences){
                Fs.Need(Fs.Actual(Target(diff.Target))==diff.Actual,"确认后缓存文件已变化，请重新预览");
                if(diff.Actual==diff.Install)Keep(Target(diff.Target),diff.Actual);
                Fs.Need(Fs.Actual(Blob(diff.Actual))==diff.Actual,"现场缓存备份校验失败");
            }
            foreach(var diff in p.TextDifferences){
                Fs.Need(Fs.Actual(Target(diff.Target))==diff.Actual,"确认后汉化文件已变化，请重新预览");
                if(diff.Mode=="remerge"){
                    Keep(Target(diff.Target),diff.Actual);
                    Fs.Need(Fs.Actual(Blob(diff.Actual))==diff.Actual,"现场汉化备份校验失败");
                }
            }
            var j=new Journal{Game=Game,Cache=Cache,Tx=p.Next.Tx,Changes=p.Changes,Prior=Installed,Next=p.Next};
            VerifyChanges(j);Closed();
            string pending=FileAt("pending.json");Fs.Need(!Fs.Exists(pending),"事务冲突");
            var lockDir=GP(".lmm-deploy.lock");Fs.Safe(lockDir);
            using(var exclusive=new FileStream(lockDir,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1024,FileOptions.DeleteOnClose)){
                Fs.Save(pending,j);
                try{
                    int i=0;
                    foreach(var s in p.Changes){
                        Closed();Replace(s,j,false);if(relink)Fs.Need(j.Next.Files.Single(r=>r.Target==s.Target).Link,"此卷无法创建硬链接");
                        Fault(++i);
                    }
                    Closed();
                    foreach(var rec in j.Next.Files)Fs.Need(Fs.Actual(Target(rec.Target))==rec.Hash,"复核失败 "+rec.Target);
                    if(j.Changes.Any(s=>s.Target==Entry||NativeTarget(s.Target)))j.Next.NativeSince=DateTime.UtcNow.Ticks;
                    if(releases!=null)foreach(var pair in releases)
                        Fs.Need(Fs.Actual(Target(pair.Key))==pair.Value,"体检期间文件已变化，停止调整回执");
                    foreach(var diff in p.TextDifferences.Where(d=>d.Mode=="release"))
                        Fs.Need(Fs.Actual(Target(diff.Target))==diff.Actual,"确认后汉化文件已变化，停止调整回执");
                    WriteReceipt(j.Next);Fault(-1);File.Delete(pending);
                }catch{
                    if(!IsRunning())RollBack(j);
                    throw;
                }
                Prune(j.Prior,j.Next);
            }
            return p;
    }
    internal static Action<int> Fault=delegate(int n){};
}
}

