using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lmm {
public partial class Manager {
    const string HostLog="LimbusVisualHost.log";
    const string OptionalBuffLookup="FORM LOOKUP FAILED: BufIconSlot.SetIcon argc=3 return=System.Void matches=0";
    const string BuffFallback="FORM PRESCRIPT UI UNAVAILABLE: exact optional UI signatures/field/hook missing; original Buff display and all previous skill features retained";
    const string MusicEnd="FORM SAIKAI STOP: own music stopped/released; restore only the exact battle instance paused by this module";
    public static int NativeLogLevel(Audit a,string line,int level){
        if(line==MusicEnd)return 2;
        return a.OriginalPartial&&line==OptionalBuffLookup?1:level;
    }
    static string DirectId(string key){
        if(!IsVisual(key)||key.Substring(Visual.Length).Contains("/")||LeiHelper(key))return null;
        if(key==Visual+"frame.flag")return "frame";
        if(key==Visual+"SkillFormSwitch.dll")return "form";
        return key.EndsWith(".dll")?Path.GetFileNameWithoutExtension(key):null;
    }
    public string DirectStatus(Audit a,Mod mod){
        var expected=Enabled(mod,Installed.Snapshot).Where(t=>DirectId(t.Target)!=null).ToArray();
        if(!Installed.Snapshot.On.Contains(mod.Id)||expected.Length==0)
            return Installed.Files.Any(r=>r.Id==mod.Id&&IsHostSlot(r.Target))?"提供共享宿主":"未部署原生组件";
        if(a.OriginalFailed&&(a.FailedModules.Count==0||expected.Any(t=>a.FailedModules.Contains(DirectId(t.Target)))))return "上次验证失败";
        var shared=ResolveHost(Db.Items,Installed.Snapshot,a);
        if(expected.Any(t=>!shared.Skip(mod,t)&&!Installed.Files.Any(r=>r.Target==t.Target&&r.Hash==t.Hash)))return "组件版本已变";
        if(a.OriginalPartial&&expected.Any(t=>DirectId(t.Target)=="form"))return "已初始化 · 原版状态图标";
        return expected.All(t=>a.NativeStates.ContainsKey(DirectId(t.Target))&&a.NativeStates[DirectId(t.Target)]=="initialized")?"上次已初始化":"尚未验证";
    }
    void ReadOriginal(Audit a){
        var records=Installed.Files.Where(r=>r.Target==Entry||NativeTarget(r.Target)).Concat(a.OriginalFiles.Select(f=>new Record{Target=f.Target,Hash=f.Hash})).ToArray();
        bool single=a.RuntimeSlot==Entry;
        var host=records.FirstOrDefault(r=>r.Target==(single?Entry:Alt));
        string path=GP(HostLog);
        if(a.ParkedMode=="none")return;
        if(host==null&&!a.AltPresent&&!File.Exists(path))return;
        foreach(var id in records.Select(r=>DirectId(r.Target)).Where(t=>t!=null))a.NativeStates[id]="unverified";
        string text="";
        try{text=Fs.Tail(path,2097152);}catch(IOException){}catch(UnauthorizedAccessException){}
        var lines=text.Split('\n').Select(l=>Regex.Replace(l.TrimEnd('\r'),@"^\d\d:\d\d:\d\d\.\d{3}\s+","")).ToArray();
        int last=Array.FindLastIndex(lines,l=>l.StartsWith("LimbusVisualHost ABI-1:"));
        if(last>=0)lines=lines.Skip(last).ToArray();
        var evidence=lines.Where(l=>Regex.IsMatch(l,@"^(LimbusVisualHost ABI-1:|NATIVE STATUS:|UI READY:|PLUGIN |FORM READY |CONFLICT:|FRAME OWNERSHIP:)|\b(STOP|ERROR|FAILED|DENIED|REJECT)\b|managed_errors=[1-9]",RegexOptions.IgnoreCase));
        a.Logs.Add(String.Join("\n",evidence.Take(120).Select(l=>Redact(l.Substring(0,Math.Min(l.Length,380))))));
        if(host==null){a.OriginalNote=a.AltPresent?"外部宿主，未核验":"未部署原版宿主";return;}
        if(!single&&(!a.AltPresent||!a.DualProxy)||a.ExternalNative||a.LegacyBridge||records.Any(r=>Fs.Actual(GP(r.Target))!=r.Hash)){
            a.OriginalFailed=true;a.OriginalNote="入口、组件或旧桥状态与部署不符";a.Alerts.Add(a.OriginalNote);return;
        }
        if(last<0){a.OriginalNote="缺少完整的 LVH 启动日志";return;}
        var stamp=File.GetLastWriteTimeUtc(path);
        a.OriginalTime=stamp.ToLocalTime().ToString("MM-dd HH:mm:ss");
        if(stamp<a.GameStamp||stamp.Ticks<Installed.NativeSince||records.Any(r=>File.GetLastWriteTimeUtc(GP(r.Target))>stamp)||
            !single&&!a.IgnoreBepLog&&File.GetLastWriteTimeUtc(GP("BepInEx/LogOutput.log"))>stamp.AddMinutes(2)){
            a.OriginalNote="原版日志早于部署或最近启动，等待复测";return;
        }
        var ready=new HashSet<string>(Fs.Eq);
        bool native=false,ui=false,failed=false,color=false;
        // Require the explicit fallback AND subsequent form readiness in this session.
        int fallback=Array.LastIndexOf(lines,BuffFallback);
        bool optional=fallback>=0&&a.NativeStates.ContainsKey("form")&&
            lines.Skip(fallback+1).Any(l=>l.StartsWith("FORM READY ",StringComparison.Ordinal));
        for(int i=0;i<lines.Length;i++){
            var line=lines[i];
            if(optional&&i<fallback&&line==OptionalBuffLookup)continue;
            if(line.StartsWith("CONFLICT: FORM hook GetAttributeTypeFrameColor reports MH_ERROR_ALREADY_CREATED")&&
                i+1<lines.Length&&lines[i+1]=="FORM STOP: hook transaction rejected; existing frame hooks retained"&&
                a.NativeStates.ContainsKey("pinky_s3")&&lines.Skip(i+2).Any(l=>l=="PLUGIN READY pinky_s3: ABI-1")){
                color=true;i++;continue;
            }
            if(Regex.IsMatch(line,@"^NATIVE STATUS: READY mode=(standard-exports|family-fast)(\s|$)"))native=true;
            if(line.StartsWith("UI READY: "))ui=true;
            if(line.StartsWith("FORM READY ")){
                var form=records.FirstOrDefault(r=>DirectId(r.Target)=="form");
                // The 2.1.0 package reports "READY 2.0.0" in its own log.
                if(form!=null&&(form.Hash.StartsWith("667871a05adf")?!line.StartsWith("FORM READY Rien 3.0 RELEASE:"):
                    form.Hash.StartsWith("ea03a96bb5e5")&&!line.StartsWith("FORM READY 2.0.0:"))){failed=true;a.FailedModules.Add("form");}
                ready.Add("form");
            }
            var hit=Regex.Match(line,@"^PLUGIN READY ([a-z][a-z0-9_-]{0,47}): ABI-1$");
            if(hit.Success)ready.Add(hit.Groups[1].Value);
            // An ordinary end-of-battle music teardown, not a module STOP. Keep the failure matcher strict elsewhere.
            if(line==MusicEnd)continue;
            if(Regex.IsMatch(line,@"^(?:CONFLICT:|PLUGIN LIMIT:|(?:[\w -]+ )?(?:STOP|ERROR|FATAL|FAILED|DENIED|REJECT)\b|NATIVE STATUS: (?:FAIL|STOP))|\bmanaged_errors=[1-9]|\binstall denied\b",RegexOptions.IgnoreCase)){
                failed=true;
                foreach(var id in a.NativeStates.Keys)
                    if(Regex.IsMatch(line,@"(?<![\w-])"+(id=="form"?"(?:form|SkillFormSwitch)":Regex.Escape(id))+@"(?![\w-])",RegexOptions.IgnoreCase))
                        a.FailedModules.Add(id);
            }
        }
        if(lines[0].Contains("frame=1"))ready.Add("frame");
        if(ready.Any(id=>!a.NativeStates.ContainsKey(id)))failed=true;
        if(color){a.Warnings++;a.Alerts.Add("小指辛克莱已就绪（重复的技能边框已自动跳过，保留原有边框，不影响使用）");}
        foreach(var id in a.NativeStates.Keys.ToArray())
            a.NativeStates[id]=failed&&(a.FailedModules.Count==0||a.FailedModules.Contains(id))?"failed":
                native&&ui&&ready.Contains(id)?"initialized":"unverified";
        a.OriginalFailed=failed;
        a.OriginalLoaded=!failed&&native&&ui&&a.NativeStates.Count>0&&a.NativeStates.Values.All(t=>t=="initialized");
        a.OriginalPartial=optional&&a.OriginalLoaded;
        a.OriginalNote=failed?"最新会话有失败或不匹配记录":!a.OriginalLoaded?"最新会话缺少部分就绪记录":
            (a.BepLoaded&&!single?"已就绪，与 BepInEx 一起运行":"原版 LVH 已就绪")+(color?"（重复技能边框已自动跳过）":"");
        if(a.OriginalPartial){
            a.OriginalNote="原版 LVH 已初始化，变招插件的状态图标保留游戏原版显示。";
            a.Warnings++;a.Alerts.Add(a.OriginalNote);
        }
        if(failed){a.Errors++;a.Alerts.Add(a.OriginalNote);}
    }
}
}
