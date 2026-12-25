using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lmm {
public partial class Manager {
    static readonly string[] NoNames=new string[0];
    static void Names(string[] values,int limit,bool claim=false){
        if(values==null)return;
        Fs.Need(values.Length<=limit&&values.Distinct().Count()==values.Length&&values.All(s=>s!=null&&
            Regex.IsMatch(s,claim?@"\A[a-z0-9_./-]{1,128}\z":@"\A[a-zA-Z0-9_.-]{1,128}\z")),"LVH 能力或功能声明无效");
    }
    static void CheckModule(ModuleSpec b){
        Fs.Need(b!=null&&ModuleId(b.id)&&b.host_abi==1&&b.version!=null&&
            Regex.IsMatch(b.version,@"\A[0-9]{1,8}(?:\.[0-9]{1,8}){0,3}\z")&&
            b.files!=null&&b.files.Length>0&&b.files.Length<=128&&b.files.All(f=>f!=null),"LVH 组件 ID、版本或 ABI 无效");
        Names(b.require_host,256);Names(b.claims,64,true);
    }
    static void ValidateManifest(NativePack p){
        Names(p.host_capabilities,256);
        Fs.Need(p.prior_registered_hosts==null||p.prior_registered_hosts.Length<=512&&p.prior_registered_hosts.All(Fs.Digest),"旧宿主摘要无效");
        var g=p.game_assembly;
        Fs.Need(g==null||Fs.Digest(g.sha256)&&g.size>=0&&g.image_size>=0&&g.timestamp>=0,"游戏版本摘要无效");
        foreach(var b in p.bundled_plugins)CheckModule(b);
        Fs.Need(p.bundled_plugins.Count(b=>b.id!="frame"&&b.id!="form")<=16,"通用插件数量超限");
    }
    static Version Number(string s){
        Version n;
        return Version.TryParse(s!=null&&!s.Contains(".")?s+".0":s,out n)?n:new Version(0,0);
    }
    static string[] Caps(Mod m){return m.Package==null?NoNames:m.Package.host_capabilities??NoNames;}
    static string BuildOf(Mod m){return m.Package==null||m.Package.game_assembly==null?"":m.Package.game_assembly.sha256;}
    static string HostOf(Mod m){return m.Parts.First(f=>f.Target==Alt).Hash;}
    static bool Supersedes(Mod m,Mod other){
        return m.Package!=null&&(m.Package.prior_registered_hosts??NoNames).Contains(HostOf(other))&&!Caps(other).Except(Caps(m)).Any();
    }
    // All decisions (preview, rule list, deployment and switching) use the same
    // trusted candidates. A mod's version is only a tie-breaker, not a host ABI.
    static Mod HostSource(IEnumerable<Mod> items,IEnumerable<string> requirements=null,string gameHash="",Profile profile=null){
        var need=(requirements??NoNames).Distinct().ToArray();
        var hosts=items.Where(m=>ApprovedNative(m)&&m.Parts.Any(f=>f.Target==Alt)&&!need.Except(Caps(m)).Any()).ToList();
        return hosts.OrderByDescending(m=>gameHash!=""&&BuildOf(m)==gameHash)
            .ThenByDescending(m=>hosts.Count(h=>Supersedes(m,h)))
            .ThenByDescending(m=>hosts.Count(h=>Caps(m).Except(Caps(h)).Any()&&!Caps(h).Except(Caps(m)).Any()))
            .ThenByDescending(m=>profile!=null&&profile.On.Contains(m.Id))
            .ThenByDescending(m=>Caps(m).Length)
            .ThenByDescending(m=>Number(m.Version)).ThenBy(m=>m.Id,StringComparer.Ordinal).FirstOrDefault();
    }
    sealed class Candidate {
        public Mod Owner;
        public ModuleSpec Spec;
        public string Id {get{return Spec.id;}}
        public string[] Required {get{return Spec.require_host??NoNames;}}
        public string[] Claims {get{return Spec.claims??NoNames;}}
        public bool Includes(Candidate other){
            return other.Owner.Parts.Where(f=>ModuleTarget(Id,f.Target)).All(f=>Owner.Parts.Any(p=>p.Target==f.Target&&p.Hash==f.Hash));
        }
    }
    sealed class HostPlan {
        public List<Candidate> Requested=new List<Candidate>();
        public HashSet<string> Conflicts=new HashSet<string>();
        public Dictionary<string,Candidate> Winners=new Dictionary<string,Candidate>();
        public List<Decision> Issues=new List<Decision>();
        public Mod Host;
        public string[] Missing=NoNames;
        public bool Fixed;
        public void Conflict(string why,IEnumerable<string> ids){
            Issues.Add(new Decision{State="硬冲突",Slot="原版 LVH",Reason=why,Ids=ids.Distinct().ToArray()});
        }
        public bool Skip(Mod m,Part f){
            if(m.Package==null||!IsVisual(f.Target))return false;
            return Requested.Any(x=>x.Owner==m&&ModuleTarget(x.Id,f.Target)&&Winners.ContainsKey(x.Id)&&Winners[x.Id]!=x);
        }
    }
    static HostPlan ResolveHost(IEnumerable<Mod> items,Profile profile,Audit a){
        var plan=new HostPlan();
        var active=items.Where(m=>profile.On.Contains(m.Id)&&DirectOn(m,profile)).ToList();
        foreach(var m in active.Where(x=>x.Package!=null))
            foreach(var b in m.Package.bundled_plugins.Where(t=>Selected(m,profile,t.files[0].target)))
                plan.Requested.Add(new Candidate{Owner=m,Spec=b});
        var claims=new Dictionary<string,string>();
        foreach(var b in a.ExternalModules)foreach(var key in b.claims??NoNames)claims[key]=b.id;
        foreach(var set in plan.Requested.GroupBy(x=>x.Id)){
            var winner=set.OrderByDescending(x=>Number(x.Spec.version)).ThenByDescending(x=>x.Owner.Package.plugin.id==x.Id)
                .ThenBy(x=>x.Owner.Id,StringComparer.Ordinal).First();
            var ids=set.Select(x=>x.Owner.Id).ToArray();
            // Legacy releases sometimes changed the major version only to add
            // an optional flag. Require all earlier bytes to survive that jump.
            if(set.Any(x=>!winner.Includes(x)&&(Number(x.Spec.version).Major!=Number(winner.Spec.version).Major||
                Number(x.Spec.version)==Number(winner.Spec.version)))){
                plan.Conflicts.Add(set.Key);
                plan.Conflict((set.Key=="form"?"SkillFormSwitch":set.Key)+" 版本互斥，请保留一个版本",ids);
            }else if(ids.Length>1)plan.Winners[set.Key]=winner;
            if(a.ExternalModules.Any(b=>b.id==set.Key)){
                plan.Conflicts.Add(set.Key);
                plan.Conflict("原安装器已管理 "+set.Key+"，请勿重复启用",ids);
            }
            foreach(var claim in winner.Claims){
                string other;
                if(claims.TryGetValue(claim,out other)&&other!=set.Key){
                    plan.Conflicts.Add(other);plan.Conflicts.Add(set.Key);
                    plan.Conflict(other+" 与 "+set.Key+" 声明了同一功能 · "+claim,ids.Concat(plan.Requested.Where(c=>c.Id==other).Select(c=>c.Owner.Id)));
                }
                claims[claim]=set.Key;
            }
        }
        var required=plan.Requested.SelectMany(x=>x.Required).Distinct().ToArray();
        plan.Fixed=a.RuntimeSlot!=""&&!a.ManagedHost;
        if(plan.Fixed){
            plan.Host=items.FirstOrDefault(m=>ApprovedNative(m)&&m.Parts.Any(f=>f.Target==Alt&&f.Hash==a.HostDigest));
            var caps=a.LiveCapabilities??(plan.Host==null?null:Caps(plan.Host));
            if(caps!=null)plan.Missing=required.Except(caps).ToArray();
            else if(required.Length>0)plan.Conflict("无法核实独立宿主能力，请先核对并信任配套宿主",active.Select(t=>t.Id));
        }else{
            plan.Host=HostSource(items,required,a.AssemblyHash,profile);
            if(plan.Host==null&&required.Length!=0){
                var best=items.Where(m=>ApprovedNative(m)&&m.Parts.Any(f=>f.Target==Alt)).OrderByDescending(m=>required.Intersect(Caps(m)).Count()).FirstOrDefault();
                if(best!=null)plan.Missing=required.Except(Caps(best)).ToArray();
            }
        }
        if(plan.Missing.Any())plan.Conflict("宿主不兼容，缺少 "+String.Join("、",plan.Missing.Take(3)),
            plan.Requested.Where(c=>c.Required.Intersect(plan.Missing).Any()).Select(c=>c.Owner.Id));
        return plan;
    }
    static void ResolveModules(HostPlan plan,List<Decision> list,Dictionary<string,string> current){
        foreach(var x in plan.Winners.Values){
            var ids=plan.Requested.Where(t=>t.Id==x.Id).Select(t=>t.Owner.Id).ToArray();
            foreach(var part in x.Owner.Parts.Where(t=>ModuleTarget(x.Id,t.Target))){
                var d=list.FirstOrDefault(v=>v.Slot==part.Target);
                if(d!=null&&d.Ids.Except(ids).Any())continue;
                string prior;
                current.TryGetValue(part.Target,out prior);
                if(d!=null)list.Remove(d);
                d=new Decision{Slot=part.Target};list.Add(d);
                d.Ids=ids;d.Current=prior??"";d.Next=x.Owner.Id;d.State="共用";d.Resolved=true;
                d.Reason="共用 "+x.Id+" "+x.Spec.version+" · "+x.Owner.Name;
            }
        }
        list.AddRange(plan.Issues);
    }
}
}
