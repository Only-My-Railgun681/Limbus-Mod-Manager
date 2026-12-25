using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace Lmm {
public class Decision {
    public string State,Slot,Reason,Current="",Next="",Parent="",Field="";
    public Dictionary<string,string> Values=new Dictionary<string,string>();
    public int AudioIndex=-1;
    public string[] Ids=new string[0];
    public bool Resolved,History;
    public bool Blocks {get{return !Resolved&&(State=="可选择"||State=="硬冲突"||State=="待信任");}}
}
class Loader:ILoaderAdapter {
    public string Name {get;private set;}
    Func<Audit,bool> fn;
    public Loader(string name,Func<Audit,bool> check){Name=name;fn=check;}
    public bool Ready(Audit scan){return fn(scan);}
}
public partial class Manager {
    public static readonly ILoaderAdapter[] Loaders={
        new Loader("Doorstop",a=>a.Doorstop),new Loader("BepInEx",a=>a.Bep),new Loader("Lvb.Shared",a=>a.Shared),
        new Loader("Lvb.Rodion",a=>a.Rodion),new Loader("Lvb.Guest",a=>a.Guest)
    };
    static bool Selectable(string target){
        return target.StartsWith("cache/")||target.StartsWith(Plugins)&&Regex.IsMatch(target,@"\.(png|jpg|ogg|wav|mp3|flac|webp|txt|bundle)$",RegexOptions.IgnoreCase);
    }
    public static IEnumerable<string> Dependencies(Mod m,Profile p=null,Audit audit=null){
        if(DirectOn(m,p))yield return "原版 LVH";
        if((m.IsGuest||m.Kind=="语音"||m.Kind=="BepInEx"||m.Parts.Any(ManagedDll))&&NeedsManaged(m,p)){yield return "Doorstop";yield return "BepInEx";}
        if(m.IsGuest)yield return "Lvb.Guest";
        foreach(string dep in m.Requires.Concat(PluginPrerequisites(m,p)))yield return dep;
    }
    public static bool Infrastructure(Mod m){return m.Loader;}
    static bool CanUseHost(Audit a){
        return a.ParkedMode!="none"&&(a.RuntimeSlot==Entry||(!a.Doorstop&&!a.AltPresent&&a.RuntimeSlot=="")||a.DualProxy&&a.Doorstop&&a.Bep);
    }
    public static bool Meets(string dep,Audit a,IEnumerable<Mod> all,Profile profile=null){
        if(dep=="原版 LVH")return a.HostAvailable&&CanUseHost(a)&&!a.LegacyBridge&&!a.ExternalNative;
        var loader=Loaders.FirstOrDefault(x=>Fs.Eq.Equals(x.Name,dep));
        if(loader!=null)return loader.Ready(a);
        return all.Any(x=>ActiveGuids(x,profile).Contains(dep,Fs.Eq)||Fs.Eq.Equals(dep,x.Key)&&!x.Guids.Contains(dep,Fs.Eq));
    }
    public List<Decision> Decisions(Audit a){return Analyze(a,Db.Current,Db.Items,Installed);}
    // A new index is created per scan. Component/profile changes only invalidate touched targets.
    public sealed class SlotIndex {
        internal class Offer {public Mod m;public Part p;}
        internal Dictionary<string,List<Offer>> byPath=new Dictionary<string,List<Offer>>(Fs.Eq);
        internal Dictionary<string,Decision> prior=new Dictionary<string,Decision>(Fs.Eq);
        internal Dictionary<string,string> states=new Dictionary<string,string>();
        internal Dictionary<string,string> winners=new Dictionary<string,string>();
        public int Examined {get;internal set;}
        internal IEnumerable<string> Changes(List<Mod> mods,Profile profile,HashSet<string> active){
            var dirty=new HashSet<string>(Fs.Eq);
            foreach(var mod in mods.Where(x=>!x.Blocked)){
                string old;string key=active.Contains(mod.Id)+"|"+String.Join(",",mod.Options.Where(o=>!On(profile,mod,o.Id)).Select(o=>o.Id));
                if(states.TryGetValue(mod.Id,out old)&&key==old)continue;
                states[mod.Id]=key;
                foreach(var part in mod.Parts){
                    List<Offer> bucket;
                    if(!byPath.TryGetValue(part.Target,out bucket))byPath.Add(part.Target,bucket=new List<Offer>());
                    bucket.RemoveAll(e=>e.m.Id==mod.Id);dirty.Add(part.Target);
                }
                foreach(var part in Enabled(mod,profile))byPath[part.Target].Add(new Offer{m=mod,p=part});
            }
            foreach(var pair in profile.Picks)if(!winners.ContainsKey(pair.Key)||winners[pair.Key]!=pair.Value)dirty.Add(pair.Key);
            dirty.UnionWith(winners.Keys.Except(profile.Picks.Keys));
            winners=new Dictionary<string,string>(profile.Picks);Examined=dirty.Count;
            return dirty;
        }
    }
    // No file reads. A background job only sees the last scan, receipt and selected profile snapshot.
    public static List<Decision> Analyze(Audit a,Profile profile,IEnumerable<Mod> items,Receipt receipt,SlotIndex index=null){
        var result=new List<Decision>();
        var all=items.ToList();
        var enabled=new HashSet<string>(profile.On);
        var active=all.Where(m=>enabled.Contains(m.Id)).ToList();
        var outside=a.External.Where(m=>m.Active).ToList();
        var participants=active.Concat(outside).ToList();
        var current=receipt.Files.ToDictionary(x=>x.Target,x=>x.Id,Fs.Eq);
        var held=outside.SelectMany(m=>m.Claims.Select(k=>new{key=k,item=m})).ToLookup(x=>x.key,x=>x.item,Fs.Eq);
        if(index==null)index=new SlotIndex();
        lock(index){
        foreach(string key in index.Changes(all,profile,enabled)){
            index.prior.Remove(key);
            if(key.StartsWith(Desktop)||TextTarget(key))continue;
            List<SlotIndex.Offer> slot;
            if(!index.byPath.TryGetValue(key,out slot)||slot.Count==0)continue;
            var offers=slot.Where(x=>enabled.Contains(x.m.Id)).OrderBy(x=>x.m.Id,StringComparer.Ordinal).ToArray();
            var others=held[slot[0].p.Target].ToArray();
            if(offers.Length+others.Length<2&&(slot.Count()+others.Length<2||offers.Length==0&&others.Length==0))continue;
            string now,pick;
            current.TryGetValue(slot[0].p.Target,out now);profile.Picks.TryGetValue(slot[0].p.Target.ToLowerInvariant(),out pick);
            var d=new Decision{Slot=slot[0].p.Target,Current=now??others.Select(x=>x.Id).FirstOrDefault()??"",Ids=offers.Select(x=>x.m.Id).Concat(others.Select(m=>m.Id)).ToArray()};
            if(offers.Length+others.Length<2){
                d.History=d.Resolved=true;d.State="可选择";d.Next=d.Ids.FirstOrDefault()??"";d.Reason="已解决 · 仅一方启用";
            }else if(others.Length>0){
                d.State="硬冲突";d.Reason="外部项目占用 · 接管前禁止覆盖";
            }else if((IsVisual(key)||Selectable(key))&&offers.Select(x=>x.p.Hash).Distinct().Count()==1){
                d.State="共用";d.Resolved=true;d.Next=d.Ids.Contains(now)?now:d.Ids[0];d.Reason="SHA-256 一致 · 仅部署一份";
            }else if(IsVisual(key)){
                d.State="硬冲突";d.Reason=(key.EndsWith("/form.plugin")||key.EndsWith("/SkillFormSwitch.dll")?"SkillFormSwitch":key.StartsWith(Visual+"sinclair_ring.")?"黎明辛克莱与小指父辈的 sinclair_ring":"原版 LVH 组件")+" 版本互斥，请只启用一份";
            }else if((key.StartsWith("cache/18032581")||key.StartsWith("cache/5bc5c89a"))&&offers.Any(x=>x.p.Paired||!x.p.LocalCache&&x.m.Options.Any(o=>o.Group=="Unity 皮肤"))){
                d.State="硬冲突";d.Reason=(key.StartsWith("cache/18032581")?"11015 未来辛克莱":"金笠着影挥刀与非映射版")+"皮肤互斥，请关闭其中一组皮肤";
            }else if(!Selectable(slot[0].p.Target)){
                d.State="硬冲突";d.Reason="目标文件重复 · 程序或配置不能按顺序覆盖";
            }else{
                d.State="可选择";d.Resolved=d.Ids.Contains(pick);d.Next=d.Resolved?pick:"";
                d.Reason=slot[0].p.Target.StartsWith("cache/")?"相同缓存 · 整包选择，无法拆分":"独立资源 · 仅覆盖此路径";
                if(!d.Resolved&&offers.Length==2&&Voice(key)){
                    var audio=offers.FirstOrDefault(x=>d.Ids.Contains(x.m.AudioOwner));
                    if(audio!=null){d.Resolved=true;d.Next=audio.m.Id;d.Reason="使用所选音频，关闭替换可恢复模组原声";}
                }
            }
            index.prior[key]=d;
        }
        result.AddRange(index.prior.Values);
        }
        AnalyzeContent(a,profile,active,current,held,result);
        foreach(var decision in result.Where(d=>d.Parent!="")){
            string saved;
            if(receipt.Snapshot.Picks.TryGetValue(decision.Slot.ToLowerInvariant(),out saved)&&decision.Ids.Contains(saved))decision.Current=saved;
        }
        if(a.ExternalNative&&a.AltPresent&&active.Any(x=>x.IsGuest))
            result.Add(new Decision{State="硬冲突",Slot="原版 LVH",Reason="外部宿主与 Guest 不可同时启用",Ids=active.Where(m=>m.IsGuest).Select(m=>m.Id).ToArray()});
        var direct=active.Where(x=>DirectOn(x,profile)).ToList();
        var shared=ResolveHost(all,profile,a);
        if(direct.Count>0){
            ResolveModules(shared,result,current);
            Action<string> block=message=>result.Add(new Decision{State="硬冲突",Slot="原版 LVH",Reason=message,Ids=direct.Select(x=>x.Id).ToArray()});
            if(!CanUseHost(a))block("请在加载器页启用独立 LVH 或支持备用入口的 Doorstop（如 Doorstop 4.6.0）");
            if(!shared.Fixed&&shared.Host==null&&!shared.Missing.Any())block("缺少原版 LVH 宿主 · 拖入原版 winhttp.dll，或信任任一自带宿主的模组包");
            if(a.Shared||a.Rodion||a.Guest||a.LegacyBridge||active.Any(m=>m.IsGuest))
                block("请先停用旧桥 LvbShared / LvbRodion / LvbGuest 及 Guest 插件，避免重复挂载");
            if(a.ExternalNative)block("外部 winhttp_alt.dll 或 VisualPlugins 文件受保护，请先核对归属");
            foreach(var m in direct.Where(x=>!ApprovedNative(x)))result.Add(new Decision{State="待信任",Slot=m.Name,Reason="原版 LVH · 尚未审核此版本，需先信任后再部署",Ids=new[]{m.Id}});
        }
        var resources=active.SelectMany(m=>Enabled(m,profile).Where(p=>!shared.Skip(m,p)).Select(p=>new{Mod=m,File=p})).ToList();
        Action<string,string,string,bool> moduleConflict=(source,other,reason,blocking)=>{
            var owner=resources.FirstOrDefault(x=>x.File.Hash==source||x.File.Target==Visual+source+".plugin");
            var rival=resources.FirstOrDefault(x=>x.File.Target==Visual+other+".plugin");
            if(owner!=null&&rival!=null)result.Add(new Decision{State=blocking?"硬冲突":"潜在冲突",Slot=other,
                Reason=reason,Ids=new[]{owner.Mod.Id,rival.Mod.Id}});
        };
        moduleConflict(IndexActor,"index_ring","单望外观内置望环控制，请先停用 index_ring",true);
        moduleConflict("lh10512_borders","encounter_frame","雷横斜框与 encounter_frame 请保留一个",true);
        moduleConflict("lh10512_vo","bari_10414","巴里原版插件需要雷横标准命名，请切换为标准语音",true);
        moduleConflict("lh10512_fx","bari_10414","巴里原版插件需要雷横标准命名，请切换为标准特效",true);
        foreach(string fx in new[]{"leiheng_audio_trace","lh10512_fx"})
            moduleConflict(fx,"leis5","雷横会让出时间轴回调，部分语音或特效可能缺失",false);
        foreach(var mod in active){
            if(!String.IsNullOrEmpty(mod.AudioOwner)){
                var owner=active.FirstOrDefault(x=>x.Id==mod.AudioOwner&&AudioProvider(x));
                if(owner==null||mod.Parts.Count!=1||!Enabled(owner,profile).Any(f=>AudioTarget(f)&&Fs.Eq.Equals(f.Target,mod.Parts[0].Target)))
                    result.Add(new Decision{State="硬冲突",Slot=mod.Name,Reason="原音频槽位未启用或已移除，请启用对应模组和组件，或关闭此替换",Ids=new[]{mod.Id}});
            }
            foreach(var dep in Dependencies(mod,profile,a).Distinct(Fs.Eq).Where(x=>!Meets(x,a,participants.Where(t=>t!=mod),profile)))
                result.Add(new Decision{State="硬冲突",Slot=dep,Reason=mod.Name+" 缺少前置",Ids=new[]{mod.Id}});
            foreach(var entry in SelectedPlugins(mod,profile)){
                var exclude=entry.Excludes.Intersect(ActiveGuids(mod,profile),Fs.Eq).FirstOrDefault();
                if(exclude!=null)result.Add(new Decision{State="硬冲突",Slot=mod.Name,Reason="插件声明互斥 · "+exclude,Ids=new[]{mod.Id}});
            }
            if(mod.IsGuest&&!mod.Approved)result.Add(new Decision{State="待信任",Slot=mod.Name,Reason="LVH · 尚未审核此版本，需先信任后再部署",Ids=new[]{mod.Id}});
            foreach(var text in mod.Warnings)result.Add(new Decision{State="潜在冲突",Slot=mod.Name,Reason=text,Current=receipt.Files.Any(r=>r.Id==mod.Id)?mod.Id:"",Next=mod.Id,Ids=new[]{mod.Id}});
            foreach(var ext in a.External.Where(x=>x.Folder!=""&&mod.Parts.Any(p=>p.Target.StartsWith(Plugins+x.Folder+"/",StringComparison.OrdinalIgnoreCase)))){
                result.Add(new Decision{State="硬冲突",Slot=ext.Folder,Reason="外部目录受保护",Ids=new[]{mod.Id,ext.Id},Current=ext.Id});
            }
        }
        foreach(var issue in a.Issues)result.Add(new Decision{State="硬冲突",Slot="环境检查",Reason=issue});
        foreach(var e in a.External.Where(x=>x.Owner==Unknown))result.Add(new Decision{State="潜在冲突",Slot=e.Folder,Reason="来源未知，已保留",Current=e.Id});
        for(int i=0;i<participants.Count;i++)for(int j=i+1;j<participants.Count;j++){
            var x=participants[i];var y=participants[j];
            var left=ActiveGuids(x,profile).ToArray();var right=ActiveGuids(y,profile).ToArray();
            var common=left.Intersect(right,Fs.Eq).FirstOrDefault();
            var denied=SelectedPlugins(x,profile).SelectMany(f=>f.Excludes).Intersect(right,Fs.Eq)
                .Concat(SelectedPlugins(y,profile).SelectMany(f=>f.Excludes).Intersect(left,Fs.Eq)).FirstOrDefault();
            var hook=x.Hooks.Intersect(y.Hooks,Fs.Eq).FirstOrDefault();
            string msg=denied!=null?"插件声明互斥 · "+denied:common!=null?"GUID 重复 · "+common:hook!=null?"Hook 互斥 · "+hook:
                x.Mutex.Contains(y.Key,Fs.Eq)||y.Mutex.Contains(x.Key,Fs.Eq)?"声明互斥":
                x.NativeId!=""&&Fs.Eq.Equals(x.NativeId,y.NativeId)?"LVH ID 已占用":null;
            if(msg!=null)result.Add(new Decision{State="硬冲突",Slot=x.Name+" × "+y.Name,Reason=msg,Ids=new[]{x.Id,y.Id}});
        }
        foreach(var l in Loaders.Skip(2).Where(l=>l.Ready(a))){
            string msg=l.Name=="Lvb.Shared"?"frame  /  SkillFormSwitch  /  pinky_s3":l.Name=="Lvb.Rodion"?"rodion_mang":"ABI-1 白名单与模块分流";
            result.Add(new Decision{State="已协调",Slot=l.Name,Reason=msg,Resolved=true});
        }
        return result.OrderBy(x=>x.Blocks?0:x.History?6:x.State=="可选择"?1:x.State=="共用"?2:x.State=="已协调"?5:3).ToList();
    }
}
}
