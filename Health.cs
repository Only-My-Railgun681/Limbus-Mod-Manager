using System;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace Lmm {
public class Finding {
    public string Id="",Name="",Option="",Component="",Target="",Reason="",Source="",Evidence="";
    public bool Actionable,Release;
    internal string Observed;
    public string Key {get{return Fs.Hash(Fs.Utf.GetBytes(Id+"|"+Option+"|"+Target+"|"+Source)).Substring(0,20);}}
}
public class SafetyReview {
    public List<string> Disable=new List<string>(),Preserve=new List<string>(),Changes=new List<string>(),Blocks=new List<string>();
    public string Token="";
    internal Profile After;
    internal Plan Pending;
    internal Dictionary<string,byte[]> Generated=new Dictionary<string,byte[]>();
    internal Dictionary<string,string> Release=new Dictionary<string,string>(Fs.Eq);
    public bool Deploy,Separate;
}
public partial class Manager {
    static bool ResourceKey(string key){return key.StartsWith("cache/")||key.StartsWith(Desktop);}
    static bool RuntimePart(Part p){return IsVisual(p.Target)||p.Target.StartsWith(Plugins)||p.Target.StartsWith(GuestBase);}
    Finding FindingFor(Mod m,string key,string reason){
        var option=ForFile(m,key);
        return new Finding{Id=m.Id,Name=Db.Layout.Name(m),Target=key,Option=option==null?"":option.Id,
            Component=option==null?(m.Options.Count==0?"整个模组":"共享文件 · 需核对"):option.Name,Reason=reason,
            Actionable=Db.Current.On.Contains(m.Id)&&!m.Locked&&!m.Blocked&&
                Enabled(m,Db.Current).Any(p=>Fs.Eq.Equals(p.Target,key))&&(option==null?m.Options.Count==0:!option.Single)};
    }
    // Only compare paths claimed by an active component or a deployment receipt.
    public List<Finding> Shield(Audit a,ISet<string> drift=null){
        var list=new List<Finding>();if(!a.GameReady)return list;
        // A runtime compatibility notice never authorizes disabling a mod or releasing a backup.
        if(a.BepNote!="")list.Add(new Finding{Target="GameAssembly.dll",Name="BepInEx",Component="加载器兼容性",
            Source="加载器",Reason=a.BepNote,Evidence=a.BepEvidence});
        list.AddRange(HostHealth(a,Db.Current));
        var receipts=Installed.Files.ToDictionary(r=>r.Target,Fs.Eq);
        var active=Db.Items.Where(m=>Db.Current.On.Contains(m.Id)).ToList();
        var parts=active.ToDictionary(x=>x.Id,x=>Enabled(x,Db.Current).ToArray());
        var failed=new HashSet<string>(Fs.Eq);
        Action<Finding> add=f=>{
            if(!list.Any(t=>t.Id==f.Id&&t.Target==f.Target&&t.Reason==f.Reason))list.Add(f);
        };
        foreach(var r in Installed.Files){
            if(IsHostSlot(r.Target)&&a.ParkedMode=="none")continue;
            if(drift!=null&&!drift.Contains(r.Target))continue;
            string cur;
            try{cur=Fs.Actual(Target(r.Target));}
            catch{cur="unreadable";}
            if(cur==r.Hash)continue;
            failed.Add(r.Target);
            bool safe=cur==null||cur!="unreadable"&&ResourceKey(r.Target);
            bool textDrift=cur!=null&&cur!="unreadable"&&TextTarget(r.Target);
            string why=cur==null?"已部署文件缺失":cur=="unreadable"?"无法读取已部署文件":textDrift?"汉化表已被外部更新或还原，可在部署时按当前汉化重新合并":"已部署内容发生变化";
            var owners=Db.Items.Where(x=>r.Includes(x.Id)||parts.ContainsKey(x.Id)&&parts[x.Id].Any(p=>Fs.Eq.Equals(p.Target,r.Target))).ToArray();
            if(r.Target==Alt)owners=active.Where(x=>DirectOn(x,Db.Current)).ToArray();
            if(owners.Length==0)add(new Finding{Target=r.Target,Name="加载器",Reason=why});
            foreach(var x in owners){
                if(r.Target==Alt)continue;
                var f=FindingFor(x,r.Target,why);
                f.Observed=cur;f.Release=safe;
                if(!safe){if(!textDrift)f.Reason+="，请先核对外部修改";f.Actionable=false;}
                if(f.Release&&!f.Actionable&&!Db.Current.On.Contains(x.Id))f.Component="已关闭 · 仅保留现场文件";
                add(f);
            }
        }
        var loader=!a.Bep||!a.Doorstop;
        bool host=active.Any(x=>DirectOn(x,Db.Current))&&(!CanUseHost(a)||a.LegacyBridge||a.ExternalNative||
            failed.Any(IsHostSlot)||a.RuntimeSlot==""&&HostSource(Db.Items)==null);
        foreach(var x in active){
            foreach(var p in parts[x.Id]){
                var k=p.Target;string why="";
                if(ResourceKey(k)&&!receipts.ContainsKey(k)){
                    try{
                        string path=Target(k),cur=Fs.Actual(path);
                        if(cur==null)why="本机缺少目标资源";
                        else if(k.StartsWith(Desktop)&&cur!=p.Original)why="语音库版本不匹配";
                        else if(k.StartsWith("cache/")&&cur!=p.Original&&!p.LocalCache){
                            if(UnityContainer(path)){
                                var info=FindingFor(x,k,"缓存版本不同，可在部署时确认备份");info.Actionable=false;add(info);continue;
                            }
                            why="本机缓存格式异常";
                        }
                    }catch{why="本机资源不可读";}
                }
                if(p.LocalCache&&why==""&&!failed.Contains(k)){
                    try{var versions=CacheVersions(k.Substring(6));
                        if(versions.Length!=1||!Fs.Eq.Equals(versions[0],k.Substring(6)))why="缓存版本无法唯一定位";
                    }catch{why="缓存目录不可读";}
                }
                if(RuntimePart(p)){
                    if(IsVisual(k)&&host&&a.ParkedMode!="none")why="原版 LVH 入口或共享宿主不可用";
                    else if(loader&&!IsVisual(k))why="Doorstop 或 BepInEx 不可用";
                    else if(x.IsGuest&&!a.Guest)why="缺少 Guest 加载器";
                    // Attribute a loader problem to its DLL, not every sidecar/audio file.
                    if(why!=""&&!k.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)&&
                        parts[x.Id].Any(q=>q.Target.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)))continue;
                }
                if(why!="")add(FindingFor(x,k,why));
            }
        }
        if(failed.Contains(Alt)){
            var r=receipts[Alt];
            bool missing=!Fs.Exists(Target(Alt));
            add(new Finding{Target=Alt,Id=r.Id,Name="原版 LVH 共享宿主",Component="加载器",
                Reason=missing?"宿主缺失":"宿主被外部修改，请人工核对",Release=missing});
        }
        return list;
    }

    static void TurnOff(Profile p,Mod m,string id,HashSet<string> visited){
        if(!p.On.Contains(m.Id))return;
        if(id==""){p.On.Remove(m.Id);return;}
        if(!On(p,m,id)||!visited.Add(m.Id+":"+id))return;
        var option=m.Options.Single(o=>o.Id==id);
        Fs.Need(!option.Single,"此组必须保留一个选项，请手动选择 · "+option.Name);
        foreach(var other in m.Options.Where(o=>o.Requires.Contains(id)||o.Linked.Contains(id)))
            TurnOff(p,m,other.Id,visited);
        string key=m.Id+":"+id;p.Off.Remove(key);if(!option.DefaultOff)p.Off.Add(key);
    }
    // Passing a log key selects exactly one evidenced component. A missing key
    // always means the update check only, never every possible runtime error.
    SafetyReview ReviewSafety(string errorKey){
        var a=Scan();var result=new SafetyReview();
        Fs.Need(a.GameReady&&!a.Pending&&!a.Running,"请先退出游戏，确认游戏路径和未完成事务");
        var before=Db.Current;var after=result.After=before.Copy();
        var findings=errorKey=="lvh"?HostHealth(a,before):String.IsNullOrEmpty(errorKey)?Shield(a):a.Failures.Where(f=>f.Key==errorKey&&f.Actionable).ToList();
        Fs.Need(findings.Count>0,"当前没有需要处理的项目，请刷新");
        var seen=new HashSet<string>();
        foreach(var f in findings.Where(t=>t.Actionable))
            TurnOff(after,Db.Items.Single(x=>x.Id==f.Id),f.Option,seen);
        foreach(var x in Db.Items.Where(x=>after.On.Contains(x.Id)&&!String.IsNullOrEmpty(x.AudioOwner))){
            var owner=Db.Items.FirstOrDefault(y=>y.Id==x.AudioOwner&&after.On.Contains(y.Id));
            if(owner==null||!Enabled(owner,after).Any(p=>Fs.Eq.Equals(p.Target,x.Parts[0].Target)))
                if(seen.Any(s=>s.StartsWith(x.AudioOwner+":"))||before.On.Contains(x.AudioOwner)&&!after.On.Contains(x.AudioOwner))after.On.Remove(x.Id);
        }
        foreach(var x in Db.Items.Where(x=>before.On.Contains(x.Id))){
            if(!after.On.Contains(x.Id)){result.Disable.Add(Db.Layout.Name(x)+" · 整个模组");continue;}
            CheckOptions(x,after);
            foreach(var o in x.Options.Where(o=>On(before,x,o.Id)&&!On(after,x,o.Id)))
                result.Disable.Add(Db.Layout.Name(x)+" · "+o.Name);
        }
        foreach(var f in findings.Where(t=>t.Release)){
            if(Db.Items.Any(x=>after.On.Contains(x.Id)&&Enabled(x,after).Any(p=>Fs.Eq.Equals(p.Target,f.Target))))continue;
            if(!result.Release.ContainsKey(f.Target)){
                result.Release[f.Target]=f.Observed;result.Preserve.Add(f.Target+(f.Observed==null?" · 保持缺失":" · 保留现场内容"));
            }
        }
        Fs.Need(result.Disable.Count+result.Release.Count>0,"没有可自动停用的项目。请核对版本或手动处理。");
        bool dirty=LogicalChangeCount(before,Installed,Db.Items)>0;
        int index=Db.Profiles.IndexOf(before);
        var deployment=after;
        // A separate user draft must not be applied implicitly. If a deployed
        // resource drifted, withdraw only its components from the installed snapshot.
        if(dirty&&(result.Release.Count>0||errorKey=="lvh")&&LogicalChangeCount(Installed.Snapshot,Installed,Db.Items)==0){
            deployment=Installed.Snapshot.Copy();deployment.Name=before.Name;
            var priorSeen=new HashSet<string>();
            foreach(var f in findings.Where(t=>t.Actionable||t.Release&&t.Target!=Alt)){
                var item=Db.Items.FirstOrDefault(x=>x.Id==f.Id);
                if(item!=null&&(item.Options.Count==0||f.Option!="")&&Enabled(item,deployment).Any(p=>Fs.Eq.Equals(p.Target,f.Target)))
                    TurnOff(deployment,item,f.Option,priorSeen);
            }
            foreach(var x in Db.Items.Where(x=>deployment.On.Contains(x.Id)&&!String.IsNullOrEmpty(x.AudioOwner))){
                var owner=Db.Items.FirstOrDefault(y=>y.Id==x.AudioOwner&&deployment.On.Contains(y.Id));
                if(owner==null||!Enabled(owner,deployment).Any(p=>Fs.Eq.Equals(p.Target,x.Parts[0].Target)))
                    deployment.On.Remove(x.Id);
            }
            result.Separate=true;
        }
        Db.Profiles[index]=deployment;
        try{
            result.Pending=Compute(a,false,result.Generated,result.Release);
            result.Blocks.AddRange(result.Pending.Conflicts);
            if(result.Pending.CacheDifferences.Any())result.Blocks.Add("其他皮肤需要先确认备份");
            if(dirty&&!result.Separate)result.Blocks.Add("当前有未部署的改动，先保存开关，避免一并部署其他改动");
            result.Deploy=result.Blocks.Count==0;
            if(result.Deploy)result.Changes.AddRange(result.Pending.Changes.Select(s=>s.Mode+" · "+s.Target));
            else result.Preserve.Clear();
            result.Token=Fs.Hash(Fs.Utf.GetBytes(Fs.Encode(new{revision,receiptRevision,errorKey,after,deployment,result.Release,result.Deploy,result.Blocks,
                result.Pending.Changes,Files=result.Pending.Next.Files,Findings=findings.Select(f=>new{f.Key,f.Reason,f.Evidence})})));
        }finally{Db.Profiles[index]=before;}
        return result;
    }
    public SafetyReview Safety(string errorKey=null,string token=null){
        using(Lock()){
            var r=ReviewSafety(errorKey);
            if(token==null)return r;
            Fs.Need(token==r.Token,"检查结果发生变化，请重新预览");
            Fs.Need(r.Disable.Count!=0||r.Deploy,"仍有未处理的改动，未调整回执");
            Closed();
            string backup=FileAt("safety/"+Guid.NewGuid().ToString("N")+".json");
            Fs.Save(backup,new{Profile=Db.Current,Receipt=Installed,Retain=r.Release});
            var prior=Db.Current;int i=Db.Profiles.IndexOf(prior);
            Db.Profiles[i]=r.After;
            try{
                Persist();Sync();
                if(r.Deploy)CommitPlan(r.Pending,false,r.Generated,r.Release);
            }catch{
                Db.Profiles[i]=prior;Sync();
                if(!Fs.Exists(FileAt("pending.json")))Persist();
                throw;
            }
            return r;
        }
    }
}
}
