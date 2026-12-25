using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;

namespace Lmm {
public partial class Manager {
    const string PlatformState="LimbusVisualHost.Backup/state.json";
    static bool IsHostSlot(string k){return k==Entry||k==Alt;}
    public sealed class PlatformRegistry {
        public string kind{get;set;} public int host_abi{get;set;} public string host_sha256{get;set;}
        public string[] host_capabilities{get;set;} public ModuleSpec[] plugins{get;set;}
    }
    // This file is owned by the original installer. Never repair it or put it in a mod receipt.
    void ScanRegistry(Audit a,string path){
        Fs.Need(new FileInfo(Fs.Io(path)).Length<=1048576,"登记文件过大");
        var state=Fs.Load<PlatformRegistry>(path);
        Fs.Need(state!=null&&state.kind=="LimbusVisualHost.State.v1"&&state.host_abi==1&&
            state.plugins!=null&&state.plugins.Length<=18,"登记格式或 ABI 无效");
        if(state.plugins.Length==0){Fs.Need(state.host_sha256==null,"空登记仍含宿主");return;}
        Names(state.host_capabilities,256);
        var caps=state.host_capabilities??NoNames;
        var ids=new HashSet<string>(Fs.Eq);var targets=new HashSet<string>(Fs.Eq);
        var claims=new HashSet<string>();var files=new List<Part>();
        string slot=a.RuntimeSlot==Alt?Alt:Entry;
        Fs.Need(!a.ManagedHost&&Fs.Digest(state.host_sha256)&&Fs.Actual(GP(slot))==state.host_sha256&&
            ValidHost(GP(slot),state.host_sha256),"原安装器的宿主已变化");
        foreach(var b in state.plugins){
            CheckModule(b);
            Fs.Need(ids.Add(b.id)&&(b.claims??NoNames).All(claims.Add)&&!(b.require_host??NoNames).Except(caps).Any(),"登记的功能、插件 ID 或宿主能力不符");
            foreach(var f in b.files){
                var k=Fs.Rel(f.target);
                Fs.Need(ModuleTarget(b.id,k)&&targets.Add(k)&&Fs.Digest(f.sha256)&&Fs.Actual(GP(k))==f.sha256&&
                    !Installed.Files.Any(r=>EqName(r.Target,k)),"原安装器文件有变化或归属不明 · "+k);
                files.Add(new Part{Target=k,Hash=f.sha256});
            }
            if(b.id!="frame"){
                var dll=Visual+(b.id=="form"?"SkillFormSwitch":b.id)+".dll";
                var def=Visual+b.id+".plugin";
                Fs.Need(targets.Contains(dll)&&targets.Contains(def)&&Abi(GP(def),b.id)==files.Single(f=>f.Target==dll).Hash,"外部插件描述与 DLL 不一致");
            }
        }
        Fs.Need(ids.Count(k=>k!="frame"&&k!="form")<=16&&ExternalVisual().All(f=>targets.Contains(f.Target)),"存在未登记的原生文件");
        files.Add(new Part{Target=slot,Hash=state.host_sha256});
        a.ExternalState=true;a.HostDigest=state.host_sha256;a.RuntimeSlot=slot;a.HostAvailable=true;
        a.LiveCapabilities=caps;a.OriginalFiles=files;a.ExternalModules=state.plugins;
    }
    void ScanHost(Audit a){
        try{
            if(a.ParkedMode=="none")return;
            var owned=Installed.Files.SingleOrDefault(r=>IsHostSlot(r.Target));
            if(owned!=null){
                a.ManagedHost=true;
                if(owned.Target==Entry)a.RuntimeSlot=Entry;
                a.HostDigest=Fs.Actual(GP(owned.Target))??"";
                if(owned.Target==Entry&&a.HostDigest!=owned.Hash)a.Issues.Add("独立 LVH 入口已变化，请核对原件");
            }else if(a.RuntimeSlot!=""){
                var host=a.OriginalFiles.FirstOrDefault(f=>f.Target==a.RuntimeSlot);
                a.HostDigest=host==null?Fs.Actual(GP(a.RuntimeSlot))??"":host.Hash;
                if(host==null&&Fs.Digest(a.HostDigest))a.OriginalFiles.Add(new Part{Target=a.RuntimeSlot,Hash=a.HostDigest});
            }
            var path=GP(PlatformState);
            if(Fs.Exists(path))ScanRegistry(a,path);
        }catch(Exception e){a.Issues.Add("请核对原版 LVH 登记 · "+e.Message);}
    }
    // Cache one local file per process. A concurrent update invalidates the scan.
    static readonly object buildLock=new object();
    static string lastBuildKey="",lastBuildHash="";
    string AssemblyDigest(){
        string path=GP("GameAssembly.dll");
        if(!Fs.Exists(path))return "";
        Func<string> key=()=>{var f=new FileInfo(Fs.Io(path));return path+"|"+f.Length+"|"+f.LastWriteTimeUtc.Ticks+"|"+f.CreationTimeUtc.Ticks;};
        lock(buildLock){
            string k=key();
            if(lastBuildKey==k)return lastBuildHash;
            string h=Fs.Sha(path);
            if(k!=key())return "";
            lastBuildKey=k;lastBuildHash=h;return h;
        }
    }
    void CheckHostBuild(Audit a){
        if(!Db.Items.Any(m=>m.Package!=null)&&!a.ExternalState)return;
        try{a.AssemblyHash=AssemblyDigest();}catch(IOException){}catch(UnauthorizedAccessException){}
        HostHealth(a,Db.Current);
    }
    public List<Finding> HostHealth(Audit a,Profile p){
        var list=new List<Finding>();
        var plan=ResolveHost(Db.Items,p,a);
        a.LvhStatus="";a.LvhNote="";a.LvhProvider="";
        if(plan.Host!=null)a.LvhProvider=plan.Host.Name;
        else if(a.ExternalState)a.LvhProvider="原安装器";
        if(plan.Requested.Count==0)return list;
        var hostGame=plan.Host==null?"":BuildOf(plan.Host);
        bool unknownHost=plan.Fixed&&a.LiveCapabilities==null&&plan.Host==null;
        bool red=false,unknown=false;
        foreach(var x in plan.Requested){
            var m=x.Owner;
            var part=m.Parts.FirstOrDefault(f=>ModuleTarget(x.Id,f.Target)&&(f.Target.EndsWith(".dll")||f.Target==Visual+"frame.flag"));
            if(part==null)continue;
            Candidate actual;
            if(!plan.Winners.TryGetValue(x.Id,out actual))actual=x;
            string expected=BuildOf(actual.Owner);
            bool logError=a.OriginalFailed&&(a.FailedModules.Count==0||a.FailedModules.Contains(x.Id))&&Installed.Snapshot.On.Contains(m.Id)&&a.NativeStates.ContainsKey(x.Id)&&
                Installed.Files.Any(r=>r.Target==part.Target&&actual.Owner.Parts.Any(q=>q.Target==r.Target&&q.Hash==r.Hash));
            bool need=x.Required.Intersect(plan.Missing).Any();
            bool conflict=plan.Conflicts.Contains(x.Id);
            bool mismatch=(expected!=""&&expected!=a.AssemblyHash)||(hostGame!=""&&hostGame!=a.AssemblyHash);
            bool blocked=need||logError||conflict;
            red|=blocked;
            unknown|=unknownHost||expected==""||(!plan.Fixed&&plan.Host==null);
            if(!blocked&&!mismatch)continue;
            var reason=need?"宿主缺少 "+x.Required.Intersect(plan.Missing).First():logError?"最近一次 LVH 加载失败":conflict?"原生插件声明冲突":
                a.AssemblyHash==""?"暂时无法核对游戏版本":"更新后待验证";
            var finding=FindingFor(m,part.Target,reason);
            finding.Source="原版 LVH";
            finding.Component=(actual.Id=="form"?"SkillFormSwitch":actual.Id=="frame"?"技能边框":actual.Id)+" "+actual.Spec.version;
            finding.Evidence="游戏 "+a.AssemblyHash+"\n插件目标 "+expected+"\n宿主目标 "+hostGame;
            if(a.AssemblyHash==""&&!blocked)finding.Actionable=false;
            list.Add(finding);
        }
        a.LvhStatus=red?"不兼容":list.Count>0?"更新后待验证":unknown?"待核对":"版本匹配";
        a.LvhNote=red?"请检查插件需求和本次启动日志。":list.Count>0?
            (a.AssemblyHash==""?"暂时无法读取游戏文件，请在更新结束后刷新。":"游戏文件与作者声明的版本不同，效果尚待验证。可先暂停这些插件，保留皮肤与语音。"):
            unknown?"缺少可核对的版本或宿主信息。":"游戏版本和宿主能力符合插件声明。";
        return list;
    }
}
}
