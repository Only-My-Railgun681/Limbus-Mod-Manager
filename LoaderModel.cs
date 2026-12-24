using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lmm {
public class LoaderImpact {
    public string Key="",Name="",Role="",State="",StateLabel="",Summary="",SubMeta="",DetailText="",FolderPath="",LastSession="",Ownership="";
    public int FileCount;
    public long Bytes;
    public bool IsExternal,CanOpenFolder,HasLog;
    public List<string> CurrentUsers=new List<string>(),PlannedUsers=new List<string>(),AffectedFeatures=new List<string>(),RetainedAssets=new List<string>();
}
public partial class Manager {
    public static string ModuleStateLabel(string state){
        switch(state){
            case "running":return "上次已运行";
            case "initialized":return "上次已初始化";
            case "delegated":return "已委派协同桥";
            case "waiting-bridge":return "等待协同桥确认";
            case "disabled":return "已停用";
            case "denied":return "请求被拒，已停用";
            case "failed":return "加载失败";
            case "changed":return "版本已变化，等待验证";
            default:return "尚未验证";
        }
    }
    internal static void ParseJointSession(string raw,Audit a,IEnumerable<Mod> guests){
        if(a.ModuleStates==null)a.ModuleStates=new Dictionary<string,string>(Fs.Eq);
        if(a.ModuleEvidence==null)a.ModuleEvidence=new Dictionary<string,string>(Fs.Eq);
        a.ModuleStates.Clear();a.ModuleEvidence.Clear();
        a.GuestLoaded=false;a.GuestSafeMode=false;a.JointIncomplete=false;
        if(String.IsNullOrEmpty(raw))return;
        var allLines=raw.Split('\n').Select(l=>l.TrimEnd('\r')).ToList();
        int start=-1;
        for(int i=allLines.Count-1;i>=0;i--){
            if(allLines[i].IndexOf("Doorstop ->",StringComparison.OrdinalIgnoreCase)>=0||
               allLines[i].IndexOf("LVH Guest ABI-1",StringComparison.OrdinalIgnoreCase)>=0){
                int candidate=i;
                if(allLines[i].IndexOf("LVH Guest ABI-1",StringComparison.OrdinalIgnoreCase)>=0){
                    for(int j=i-1;j>=Math.Max(0,i-10);j--)
                        if(allLines[j].IndexOf("Doorstop ->",StringComparison.OrdinalIgnoreCase)>=0){candidate=j;break;}
                }
                start=candidate;break;
            }
        }
        List<string> session;
        if(start<0){
            a.JointIncomplete=true;
            session=allLines;
        }else{
            session=allLines.Skip(start).ToList();
        }
        var guestMap=new Dictionary<string,Mod>(Fs.Eq);
        if(guests!=null)foreach(var g in guests.Where(x=>!String.IsNullOrEmpty(x.NativeId)))guestMap[g.NativeId]=g;
        foreach(var line in session){
            string t=line.Trim();
            if(t.Length==0)continue;
            if(t.IndexOf("SAFE MODE",StringComparison.OrdinalIgnoreCase)>=0){a.GuestSafeMode=true;continue;}
            if(t.IndexOf("Guest ready",StringComparison.OrdinalIgnoreCase)>=0&&t.IndexOf("ABI-1",StringComparison.OrdinalIgnoreCase)>=0){a.GuestLoaded=true;continue;}
            // Skip free-form module output ("ID | ...") unless it matches exact host-emitted structured tokens.
            var match=Regex.Match(t,@"^(?:[\d\-T:\.\s]+\s+)?(?:\[[^\]]+\]\s*)?([a-z][a-z0-9_-]{0,47})\s+(READY ABI-1|install denied|REJECT|disabled by flag|disabled|delegated|reserved, bridge not confirmed)\b(.*)$",RegexOptions.IgnoreCase);
            if(match.Success){
                string id=match.Groups[1].Value;
                string token=match.Groups[2].Value.ToLowerInvariant();
                string rest=match.Groups[3].Value;
                if(token=="ready abi-1"){
                    string prev;
                    if(!a.ModuleStates.TryGetValue(id,out prev)||prev=="unverified"||prev=="waiting-bridge"){
                        a.ModuleStates[id]="initialized";a.ModuleEvidence[id]=Redact(t);
                    }
                }else if(token=="install denied"){
                    a.ModuleStates[id]="denied";a.ModuleEvidence[id]=Redact(t);
                }else if(token=="reject"){
                    a.ModuleStates[id]="failed";a.ModuleEvidence[id]=Redact(t);
                }else if(token=="disabled by flag"){
                    a.ModuleStates[id]="disabled";a.ModuleEvidence[id]=Redact(t);
                }else if(token=="disabled"){
                    if(Regex.IsMatch(rest,@"Exception|Error|denied|fail",RegexOptions.IgnoreCase)){
                        a.ModuleStates[id]="failed";a.ModuleEvidence[id]=Redact(t);
                    }else{
                        a.ModuleStates[id]="disabled";a.ModuleEvidence[id]=Redact(t);
                    }
                }else if(token=="delegated"){
                    a.ModuleStates[id]=rest.IndexOf("bridge registered",StringComparison.OrdinalIgnoreCase)>=0?"delegated":"waiting-bridge";
                    a.ModuleEvidence[id]=Redact(t);
                }else if(token=="reserved, bridge not confirmed"){
                    a.ModuleStates[id]="waiting-bridge";a.ModuleEvidence[id]=Redact(t);
                }
                continue;
            }
            if(t.IndexOf("verified-main-thread tick",StringComparison.OrdinalIgnoreCase)>=0){
                var tickMatch=Regex.Match(t,@"\b([a-z][a-z0-9_-]{0,47})\b\s*(?:\|\s*)?verified-main-thread tick",RegexOptions.IgnoreCase);
                if(tickMatch.Success){
                    string id=tickMatch.Groups[1].Value;
                    string prev;
                    if(!a.ModuleStates.TryGetValue(id,out prev)||prev=="initialized"||prev=="unverified"){
                        a.ModuleStates[id]="running";a.ModuleEvidence[id]=Redact(t);
                    }
                }
            }
        }
        foreach(var kv in guestMap){
            string id=kv.Key;var mod=kv.Value;
            if(!a.ModuleStates.ContainsKey(id))a.ModuleStates[id]="unverified";
            string ev;
            if(a.ModuleEvidence.TryGetValue(id,out ev)&&!String.IsNullOrEmpty(mod.Fingerprint)){
                var hm=Regex.Match(ev,@"\b([a-f0-9]{64})\b",RegexOptions.IgnoreCase);
                if(hm.Success&&!Fs.Eq.Equals(hm.Groups[1].Value,mod.Fingerprint))a.ModuleStates[id]="changed";
            }
        }
    }
    public static int LogicalChangeCount(Profile current,Receipt installed,List<Mod> items){
        var keys=new HashSet<string>(Fs.Eq);
        var snap=installed==null||installed.Snapshot==null?new Profile():installed.Snapshot;
        var map=items==null?new Dictionary<string,Mod>(Fs.Eq):items.ToDictionary(x=>x.Id,x=>x,Fs.Eq);
        foreach(var id in snap.On.Except(current.On,Fs.Eq))keys.Add("mod:"+id);
        foreach(var id in current.On.Except(snap.On,Fs.Eq))keys.Add("mod:"+id);
        foreach(var id in current.On.Intersect(snap.On,Fs.Eq)){
            var oldOff=new HashSet<string>(snap.Off.Where(k=>k.StartsWith(id+":",StringComparison.OrdinalIgnoreCase)),Fs.Eq);
            var newOff=new HashSet<string>(current.Off.Where(k=>k.StartsWith(id+":",StringComparison.OrdinalIgnoreCase)),Fs.Eq);
            if(!oldOff.SetEquals(newOff))keys.Add("mod:"+id);
        }
        var pickKeys=new HashSet<string>(snap.Picks.Keys.Concat(current.Picks.Keys),Fs.Eq);
        foreach(var slot in pickKeys){
            string a,b;snap.Picks.TryGetValue(slot,out a);current.Picks.TryGetValue(slot,out b);
            if(!Fs.Eq.Equals(a??"",b??""))keys.Add("slot:"+slot);
        }
        if(installed!=null&&installed.Files!=null){
            foreach(var r in installed.Files.Where(f=>f.Id!="@guest")){
                foreach(string owner in r.Inputs==null?(IEnumerable<string>)new[]{r.Id}:r.Inputs.Keys){
                    Mod m;
                    if(!map.TryGetValue(owner,out m)||!r.Matches(m))keys.Add("mod:"+owner);
                }
            }
        }
        return keys.Count;
    }
    public List<LoaderImpact> AnalyzeLoaders(Audit scan,Profile current,Receipt installed,List<Mod> all,string lastLogTime){
        var list=new List<LoaderImpact>();
        var items=all??new List<Mod>();
        var onIds=new HashSet<string>(current==null?new List<string>():current.On,Fs.Eq);
        var depIds=new HashSet<string>(installed==null||installed.Snapshot==null?new List<string>():installed.Snapshot.On,Fs.Eq);
        Func<Mod,bool> isPlugin=m=>!Infrastructure(m)&&!m.IsGuest&&(m.Kind=="BepInEx"||m.Parts.Any(p=>p.Target.StartsWith(Plugins,StringComparison.OrdinalIgnoreCase))||m.Claims.Any(c=>c.StartsWith(Plugins,StringComparison.OrdinalIgnoreCase)));
        Func<Mod,bool> isCache=m=>!Infrastructure(m)&&(m.Kind=="Unity"||m.Parts.Any(p=>p.Target.StartsWith("cache/",StringComparison.OrdinalIgnoreCase))||m.Claims.Any(c=>c.StartsWith("cache/",StringComparison.OrdinalIgnoreCase)));
        var pluginMods=items.Where(isPlugin).ToList();
        var guestMods=items.Where(m=>m.IsGuest).ToList();
        var cacheOnlyMods=items.Where(m=>isCache(m)&&!isPlugin(m)&&!m.IsGuest).ToList();
        var hybridMods=items.Where(m=>isCache(m)&&isPlugin(m)).ToList();
        var bepCurrent=pluginMods.Where(m=>m.Locked||depIds.Contains(m.Id)&&NeedsManaged(m,installed.Snapshot)).Select(m=>Db.Layout.Name(m)).Distinct().ToList();
        var bepPlanned=pluginMods.Where(m=>m.Locked||onIds.Contains(m.Id)&&NeedsManaged(m,current)).Select(m=>Db.Layout.Name(m)).Distinct().ToList();
        var guestCurrent=guestMods.Where(m=>m.Locked||depIds.Contains(m.Id)).Select(m=>Db.Layout.Name(m)).Distinct().ToList();
        var guestPlanned=guestMods.Where(m=>m.Locked||onIds.Contains(m.Id)).Select(m=>Db.Layout.Name(m)).Distinct().ToList();
        var bepMod=items.FirstOrDefault(x=>x.Folder=="LvbShared");
        var rodMod=items.FirstOrDefault(x=>x.Folder=="LvbRodion");
        var gstMod=items.FirstOrDefault(x=>x.Folder=="LvbGuest");
        bool bepPresent=scan.Bep&&scan.Doorstop;
        bool bepActive=bepPresent&&scan.BepLoaded&&!scan.IgnoreBepLog;
        bool bepParked=scan.ParkedMode!=""&&scan.ParkedBep;
        var bep=new LoaderImpact{
            Key="bepinex",Name=String.IsNullOrEmpty(scan.BepVer)?"BepInEx":"BepInEx "+scan.BepVer,Role="主宿主",
            State=bepParked?"installed":!bepPresent?"missing":scan.BepIncompatible?"failed":bepActive?"active":"installed",
            StateLabel=bepParked?"已暂停":!bepPresent?"缺少前置":scan.BepIncompatible?"暂不兼容":scan.BepState=="stale"?"更新后待验证":scan.BepState=="unverified"?"待核对":bepActive?"生效中":"已安装，待核对",
            Summary=bepParked?"已临时停用，点下方按钮即可恢复入口。":scan.BepNote!=""?(scan.BepIncompatible?"当前游戏版本无法加载 BepInEx 插件。":"暂未确认插件已随当前游戏版本启动。"):bepActive?(bepPlanned.Count>0?"已就绪，已启用的 "+bepPlanned.Count+" 个插件模组会随游戏启动。":"已就绪，当前方案还没有启用的 BepInEx 插件模组。"):bepPresent?"已安装前置，进一次游戏后会自动核对运行记录。":"还没安装 BepInEx 前置，拖入前置 ZIP 或点下方按钮即可安装。",
            SubMeta=bepParked?"插件目录与配置已保留，随时可恢复":scan.BepNote!=""?"已保留原有插件和配置":scan.DualProxy?(bepActive?"支持双开（Doorstop ":"入口已安装（Doorstop ")+(scan.DoorVer!=""?scan.DoorVer:"4.6.0")+"）":scan.Doorstop?"入口：Doorstop "+(scan.DoorVer!=""?scan.DoorVer:"已安装")+"（不支持与 LVH 同开）":"",
            DetailText=scan.BepNote!=""?scan.BepNote+"\n\n"+scan.BepEvidence:"主加载器，负责启动 BepInEx 插件模组；支持双开的版本会自动同时拉起原版 LVH。\n\n上一局日志："+(String.IsNullOrEmpty(lastLogTime)?"无记录":lastLogTime)+"\n加载记录："+scan.LoaderCount+" 次（仅统计启动日志，不代表全部运行成功）。",
            FolderPath=String.IsNullOrEmpty(Game)?"":GP("BepInEx"),
            FileCount=scan.Bep?2:0,Bytes=0,LastSession=lastLogTime,
            Ownership=scan.RuntimeBuild!=""?"LMM 安装":bepPresent||bepParked?"游戏里原有":"未安装",IsExternal=scan.RuntimeBuild=="",CanOpenFolder=!String.IsNullOrEmpty(Game),HasLog=true,
            CurrentUsers=bepCurrent,PlannedUsers=bepPlanned
        };
        if(scan.Bep||scan.Doorstop||bepParked||pluginMods.Count>0)list.Add(bep);
        var originals=items.Where(m=>m.IsDirect).ToList();
        var planned=originals.Where(m=>onIds.Contains(m.Id)&&DirectOn(m,current)).Select(m=>Db.Layout.Name(m)).Distinct().ToList();
        var deployed=originals.Where(m=>depIds.Contains(m.Id)&&DirectOn(m,installed.Snapshot)).Select(m=>Db.Layout.Name(m)).Distinct().ToList();
        bool hasOrig=scan.RuntimeSlot!=""||originals.Count>0||scan.AltPresent||scan.ExternalNative||scan.ParkedLvh;
        bool lvhOnly=scan.ParkedMode=="lvh";
        bool lvhParked=scan.ParkedMode=="none"&&scan.ParkedLvh;
        bool collision=scan.LegacyBridge||scan.Shared||scan.Guest||scan.Rodion||scan.ExternalNative;
        bool standalone=scan.RuntimeSlot=="winhttp.dll";
        bool requested=planned.Any()||scan.AltPresent||standalone;
        bool blocked=hasOrig&&requested&&collision;
        bool missing=hasOrig&&requested&&!lvhParked&&(!standalone&&(!scan.Doorstop||!scan.DualProxy||!scan.Bep)||!scan.HostAvailable||originals.Any(x=>onIds.Contains(x.Id)&&DirectOn(x,current)&&!ApprovedNative(x)));
        var origFiles=installed==null?new List<Record>():installed.Files.Where(r=>NativeTarget(r.Target)).ToList();
        string origNote=lvhParked?"已临时停用，点下方按钮即可恢复原版 LVH。":lvhOnly?"当前仅使用原版 LVH 启动（BepInEx 已暂停，随时可在左侧卡片切回双开）。":standalone&&!blocked&&!scan.OriginalFailed?(scan.OriginalLoaded?"独立运行中，拖入兼容 BepInEx 前置即可自动切换双开。":"独立宿主已安装，拖入兼容 BepInEx 前置即可自动切换双开。"):!hasOrig?"拖入含原版 LVH 的模组包或 DLL 并启用后自动部署":blocked?"请先停用旧桥或移开游戏里原有的原生文件":missing?"请核对前置、共享宿主和插件信任状态":
            scan.OriginalNote!=""?scan.OriginalNote:planned.Any()?"部署时自动装入宿主":"启用原生组件后自动部署";
        bool lvhActive=scan.OriginalLoaded&&!scan.OriginalFailed;
        string origMeta=lvhParked?"宿主组件与 VisualPlugins 已保留":lvhOnly?"宿主组件：独立入口（可一键切回双开）":standalone?"宿主组件：已安装（独立入口）":scan.AltPresent?"宿主组件：已安装（独立核验）":scan.HostAvailable?"宿主组件：已就绪（部署时自动装入）":"宿主组件：未安装";
        if(hasOrig)list.Add(new LoaderImpact{
            Key="original",Name="原版 LVH",Role=standalone?"独立宿主":"链式宿主",
            State=lvhParked?"installed":!hasOrig?"unused":blocked||scan.OriginalFailed?"failed":missing?"missing":lvhActive?(standalone||!bepActive?"active":"assist"):scan.AltPresent||standalone?"installed":"unused",
            StateLabel=lvhParked?"已暂停":!hasOrig?"未使用":blocked?"入口冲突":scan.OriginalFailed?"核验失败":missing?"缺少前置":scan.OriginalPartial?"部分可用":lvhActive?(standalone||!bepActive?"已初始化":"协助中"):standalone?"已安装":scan.AltPresent?"待核对":"未部署",
            Summary=origNote,SubMeta=origMeta,DetailText=origNote+"\n\nDoorstop 4.6.0 → winhttp_alt.dll → VisualPlugins\n模组自带的共享宿主随最后一个插件撤回。单独安装或从原入口接入的宿主保留，由加载器页管理。\n\nLimbusVisualHost.log 只说明加载是否完成，战斗效果请进游戏确认。",
            FolderPath=String.IsNullOrEmpty(Game)?"":GP("VisualPlugins"),FileCount=origFiles.Count,
            Bytes=origFiles.Sum(r=>originals.Where(m=>m.Id==r.Id).SelectMany(m=>m.Parts).Where(t=>t.Target==r.Target).Sum(t=>t.Size)),
            LastSession=scan.OriginalTime,Ownership=scan.RuntimeSlot!=""?"LMM 安装":scan.ExternalNative?"游戏里原有":origFiles.Any()?"LMM 托管":"未部署",IsExternal=scan.ExternalNative,
            CanOpenFolder=scan.AltPresent,HasLog=true,CurrentUsers=deployed,PlannedUsers=planned,
            AffectedFeatures=scan.NativeStates.Select(k=>k.Key+" · "+ModuleStateLabel(k.Value)).ToList()
        });
        bool shPresent=scan.Shared;
        bool shActive=shPresent&&scan.SharedLoaded;
        if(shPresent||bepMod!=null)list.Add(new LoaderImpact{
            Key="shared",Name="LVB Shared",Role="协助组件",
            State=!shPresent?"missing":shActive?"assist":"installed",
            StateLabel=!shPresent?"缺少前置":shActive?"协助中":"已安装，未验证",
            Summary=shActive?"作为 BepInEx 的协同组件运行（共享路由已登记）":shPresent?"已检测插件文件，未见路由初始化日志":"未检测到 LVB Shared 组件",
            DetailText="作为 BepInEx 的协同组件运行，接管 frame、SkillFormSwitch 与 pinky_s3 等共享表现路由，避免与托管插件重复挂钩。\n\n上一局日志："+(String.IsNullOrEmpty(lastLogTime)?"无记录":lastLogTime),
            FolderPath=String.IsNullOrEmpty(Game)?"":GP(Plugins+"LvbShared"),
            FileCount=bepMod==null?0:bepMod.Count,Bytes=bepMod==null?0:bepMod.Bytes,LastSession=lastLogTime,
            Ownership=bepMod!=null&&bepMod.Locked?"外部登记":shPresent?"外部登记":"未检测",IsExternal=true,CanOpenFolder=!String.IsNullOrEmpty(Game),HasLog=true,
            CurrentUsers=new List<string>{"技能框路由 (frame)","李箱形态切换 (SkillFormSwitch)","小指辛克莱 (pinky_s3)"},
            PlannedUsers=new List<string>{"技能框路由 (frame)","李箱形态切换 (SkillFormSwitch)","小指辛克莱 (pinky_s3)"},
            AffectedFeatures=new List<string>{"frame","SkillFormSwitch","pinky_s3"}
        });
        bool rdPresent=scan.Rodion;
        bool rdActive=rdPresent&&scan.RodionLoaded;
        if(rdPresent||rodMod!=null)list.Add(new LoaderImpact{
            Key="rodion",Name="LVB Rodion",Role="协助组件",
            State=!rdPresent?"missing":rdActive?"assist":"installed",
            StateLabel=!rdPresent?"缺少前置":rdActive?"协助中":"已安装，未验证",
            Summary=rdActive?"作为 BepInEx 的协同组件运行（点环桥已就绪）":rdPresent?"已检测插件文件，未见点环桥就绪日志":"未检测到 LVB Rodion 组件",
            DetailText="作为 BepInEx 的协同组件运行，独立托管罗佳望环（rodion_mang）点环演出适配，不改动共享宿主或战斗数值。\n\n上一局日志："+(String.IsNullOrEmpty(lastLogTime)?"无记录":lastLogTime),
            FolderPath=String.IsNullOrEmpty(Game)?"":GP(Plugins+"LvbRodion"),
            FileCount=rodMod==null?0:rodMod.Count,Bytes=rodMod==null?0:rodMod.Bytes,LastSession=lastLogTime,
            Ownership=rodMod!=null&&rodMod.Locked?"外部登记":rdPresent?"外部登记":"未检测",IsExternal=true,CanOpenFolder=!String.IsNullOrEmpty(Game),HasLog=true,
            CurrentUsers=new List<string>{"罗佳 · 望环 (rodion_mang)"},
            PlannedUsers=new List<string>{"罗佳 · 望环 (rodion_mang)"},
            AffectedFeatures=new List<string>{"rodion_mang"}
        });
        bool gPresent=scan.Guest;
        bool gFailed=scan.GuestSafeMode;
        bool gActive=gPresent&&scan.GuestLoaded&&!gFailed;
        if(gPresent||gstMod!=null||guestMods.Count>0)list.Add(new LoaderImpact{
            Key="guest",Name="LVH Guest",Role="协助组件",
            State=!gPresent?"missing":gFailed?"failed":gActive?"assist":"installed",
            StateLabel=!gPresent?"缺少前置":gFailed?"启动失败":gActive?"协助中":"已安装，未验证",
            Summary=gFailed?"检测到 SAFE MODE，已阻止部分启动逻辑":gActive?"作为 BepInEx 的协同组件运行（ABI-1 宿主已就绪）":gPresent?(scan.JointIncomplete?"联合日志不完整，等待验证":"已检测宿主文件，未见 ABI-1 就绪回执"):"未检测到 LVH Guest 宿主",
            DetailText="作为 BepInEx 的协同组件运行，仅加载通过 SHA-256 信任登记的 ABI-1 原生模块。单个模块的运行状态以 joint_boot.log 最新启动会话为准。\n\n上一局日志："+(String.IsNullOrEmpty(lastLogTime)?"无记录":lastLogTime)+(scan.JointIncomplete?"\n注意：当前日志尾部缺少会话起点标记，状态可能不完整。":""),
            FolderPath=String.IsNullOrEmpty(Game)?"":GP("LvbGuest"),
            FileCount=gstMod==null?0:gstMod.Count,Bytes=gstMod==null?0:gstMod.Bytes,LastSession=lastLogTime,
            Ownership=gstMod!=null&&gstMod.Locked?"外部登记":gPresent?"外部登记":"未检测",IsExternal=true,CanOpenFolder=!String.IsNullOrEmpty(Game),HasLog=true,
            CurrentUsers=guestCurrent,PlannedUsers=guestPlanned,
            AffectedFeatures=guestMods.Select(g=>g.NativeId+": "+ModuleStateLabel(scan.ModuleStates.ContainsKey(g.NativeId)?scan.ModuleStates[g.NativeId]:"unverified")).ToList()
        });
        if(hasOrig&&requested){
            foreach(var bridge in list.Where(t=>t.Key=="shared"||t.Key=="rodion"||t.Key=="guest")){
                if(bridge.State!="missing")continue;
                bridge.State="unused";bridge.StateLabel="无需安装";
                bridge.Summary="当前使用原版 LVH，请保持旧桥停用";
                bridge.PlannedUsers.Clear();
            }
        }
        var stopAll=bepPlanned.Concat(guestPlanned).Concat(planned).Distinct().ToList();
        var retained=cacheOnlyMods.Where(m=>m.Locked||onIds.Contains(m.Id)&&Enabled(m,current).Any(f=>f.Target.StartsWith("cache/")||f.Target.StartsWith(Desktop))).Select(m=>Db.Layout.Name(m)).Distinct().ToList();
        if(retained.Count==0&&scan.UnknownCache>0)retained.Add("非 LMM 托管的 Unity 缓存（含游戏本体，共 "+scan.UnknownCache+" 份）");
        var partial=hybridMods.Where(m=>m.Locked||onIds.Contains(m.Id)).Select(m=>Db.Layout.Name(m)+"（插件失效，缓存仍保留）").Distinct().ToList();
        bool allParked=scan.ParkedMode=="none";
        list.Add(new LoaderImpact{
            Key="none",Name="不使用加载器",Role=allParked?"纯净模式":"仅预览",
            State=allParked?"active":"unused",StateLabel=allParked?"生效中":"仅预览",
            Summary=allParked?"已临时停用全部加载器，可直接纯净启动游戏；插件目录和配置均已保留，随时可在左侧卡片一键恢复。":"仅预览停用加载器后的影响，或点「临时停用加载器」快速纯净启动游戏。",
            DetailText="若要完全纯净启动游戏，需要同时处理两部分：\n1) 在左栏点「还原为原版（保留外部模组）」撤回 LMM 托管的文件与皮肤替换；\n2) 点本卡片的「临时停用加载器」移开加载器入口（插件与配置保留，随时可一键恢复）。\n\n注意：仅关闭 INI 不会停用 winhttp_alt.dll，也不会还原皮肤或语音库。",
            FolderPath="",FileCount=0,Bytes=0,LastSession=lastLogTime,
            Ownership="只读预览",IsExternal=true,CanOpenFolder=false,HasLog=false,
            CurrentUsers=stopAll,PlannedUsers=stopAll,AffectedFeatures=partial,RetainedAssets=retained
        });
        return list;
    }
}
}
