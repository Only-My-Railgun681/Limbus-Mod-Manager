using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Diagnostics;
namespace Lmm {
public partial class Manager {
    const string Registered="external-registered", Unknown="external-unknown";
    internal Func<bool> IsRunning=Running;
    public static bool Running(){
        var procs=Process.GetProcessesByName("LimbusCompany");foreach(var p in procs)p.Dispose();
        return procs.Length>0;
    }
    static Mod Outside(string name,string key,string kind,bool reg,string version,string art,string msg){
        return new Mod{Name=name,Id="external:"+key,Folder=key,Owner=reg?Registered:Unknown,Kind=kind,Version=version,
            Active=true,Art=art,Sinner=art=="bridge"||art=="guest"?"":Guess(key+" "+name),Note=msg};
    }
    static Dictionary<string,object> ReadMap(string f){
        if(!File.Exists(f))return null;
        return Fs.Load<Dictionary<string,object>>(f);
    }
    internal static string Get(Dictionary<string,object> d,string k){return d!=null&&d.ContainsKey(k)?Convert.ToString(d[k]):"";}
    public static string[] Delegates={"frame","form","pinky_s3","rodion_mang"};
    static string[] RealFiles(string d){return Directory.Exists(d)?Fs.Walk(d).ToArray():new string[0];}
    void ExternalPlugins(Audit a){
        string folder=GP(Plugins.TrimEnd('/'));
        if(!Directory.Exists(folder))return;
        var ours=new HashSet<string>(Installed.Files.Select(f=>f.Target),Fs.Eq);
        foreach(var path in Directory.GetFileSystemEntries(folder)){
            string key=Path.GetFileName(path);
            try{
                Fs.Safe(path);bool dir=Directory.Exists(path);
                var allFiles=(dir?RealFiles(path):new[]{path}).ToArray();
                if(allFiles.Any(t=>new[]{"Lvb.Shared.dll","Lvb.Rodion.dll","Lvb.Guest.dll"}.Contains(Path.GetFileName(t),Fs.Eq)))a.LegacyBridge=true;
                var files=allFiles.Where(x=>!ours.Contains(Plugins+x.Substring(folder.Length+1).Replace('\\','/'))).ToArray();
                if(OwnFolder(key)){
                    files=files.Where(f=>!Fs.Eq.Equals(f,GP(Evidence(key)))).ToArray();
                    if(files.Length==0)continue;
                    var stranger=Outside(key+" · 未登记文件",key,"BepInEx",false,"","","保留未登记文件");
                    stranger.Claims.AddRange(files.Select(f=>Plugins+f.Substring(folder.Length+1).Replace('\\','/')));
                    stranger.Count=files.Length;a.External.Add(stranger);continue;
                }
                if(files.Length==0&&(!dir||Installed.Files.Any(f=>f.Target.StartsWith(Plugins+key+"/",StringComparison.OrdinalIgnoreCase))))continue;
                string name=key,ver="",art="",kind="BepInEx",msg="未找到可信的安装记录，保持原状";
                var receipt=ReadMap(GP(key+".Backup/installed.json"));
                if(key=="PurpleTear10415")receipt=ReadMap(GP(Plugins+key+"/.pt10415-manifest.json"));
                bool known=receipt!=null && (receipt.ContainsKey("token")||receipt.ContainsKey("files"));
                if(known){ver=Get(receipt,"version");msg="已从原安装记录识别，由原安装器维护";}
                switch(key){
                    case "CertainSinclair":name="某个辛克莱";art="sin";break;
                    case "Bari10414":name="白月骑士 · 巴里";art="bari";break;
                    case "PurpleTear10415":name="紫泪 · 堇紫泪滴";art="tear";break;
                    case "LvbGuest":name="LVH 联合宿主";art="guest";kind="加载器";known=File.Exists(GP("LvbGuest/approved.txt"))&&a.Guest;msg="管理通过批准的 ABI-1 原生插件";break;
                    case "LvbShared":case "LvbRodion":
                        var bridge=ReadMap(GP("LvbBridge.Backup/installed.json"));
                        known=Get(bridge,"schema")=="5" && bridge.ContainsKey("files");
                        name=key=="LvbShared"?"LVH 协同桥":"罗佳 · 望环";
                        kind="LVB";art=key=="LvbShared"?"bridge":"ring";
                        msg=key=="LvbShared"?"技能框  /  李箱变招  /  小指辛克莱":"点环演出由 Lvb.Rodion 独立托管";
                        if(known){
                            var entries=bridge["files"] as Dictionary<string,object>;
                            if(entries==null)known=false;
                            else foreach(var kv in entries.Where(x=>x.Key.StartsWith(Plugins+key+"/",StringComparison.OrdinalIgnoreCase)))
                                if(!Fs.Eq.Equals(Fs.Actual(GP(kv.Key)),Convert.ToString(kv.Value)))a.Alerts.Add(key+" 已登记文件变化 "+Path.GetFileName(kv.Key));
                        }
                        break;
                }
                var m=Outside(name,key,kind,known,ver,art,msg);
                var listed=receipt!=null&&receipt.ContainsKey("files")?receipt["files"] as Dictionary<string,object>:null;
                if(key=="LvbShared"||key=="LvbRodion"){
                    var state=ReadMap(GP("LvbBridge.Backup/installed.json"));
                    if(state!=null&&state.ContainsKey("files"))listed=state["files"] as Dictionary<string,object>;
                }
                if(known&&dir){
                    var unknown=Outside(key+" · 未登记文件",key,kind,false,"","","保留未登记文件");
                    unknown.Id+="/unknown";unknown.Sinner=m.Sinner;
                    foreach(string f in files){
                        string file=f.Substring(path.Length+1).Replace('\\','/');
                        bool extra=listed!=null&&file!=".pt10415-manifest.json"&&!listed.Keys.Any(k=>Fs.Eq.Equals(k.Replace('\\','/'),file)||Fs.Eq.Equals(k.Replace('\\','/'),Plugins+key+"/"+file));
                        if(Fs.Eq.Equals(key,"LvbGuest"))extra=!Fs.Eq.Equals(file,"Lvb.Guest.dll");
                        if(file.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)){
                            if(key=="CertainSinclair")extra=!Regex.IsMatch(file,@"^(CoinShowcase|StarNative|StarHud|CertainSinclair(Text|Cards|SkillFrames|Voice))\.dll$",RegexOptions.IgnoreCase);
                            if(key=="Bari10414")extra=!Regex.IsMatch(file,@"^Bari(CoinArt|InlineIcons|Shin|SkillFrames|StatusIcons|Text|Voice)\.dll$",RegexOptions.IgnoreCase);
                        }
                        if(!extra)continue;
                        unknown.Claims.Add(Plugins+key+"/"+file);unknown.Count++;unknown.Bytes+=new FileInfo(f).Length;
                        if(file.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))try{Inspect(unknown,f,false);}catch{unknown.Warnings.Add("无法识别程序集");}
                    }
                    if(unknown.Count>0){
                        unknown.Warnings.Add("未登记的外部文件，禁止覆盖或移除");
                        a.External.Add(unknown);files=files.Where(f=>!unknown.Claims.Contains(Plugins+f.Substring(folder.Length+1).Replace('\\','/'),Fs.Eq)).ToArray();
                    }
                }
                foreach(string f in files){
                    string target=Plugins+f.Substring(folder.Length+1).Replace('\\','/');
                    m.Claims.Add(target);m.Count++;m.Bytes+=new FileInfo(f).Length;
                    if(f.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)&&Path.GetFileName(f)!="LVHCore.Rodion.dll")
                        try{Inspect(m,f,false);}catch(Exception e){m.Warnings.Add("未能读取插件元数据 "+e.GetType().Name);}
                }
                if(key=="CertainSinclair"&&known)m.Claims.AddRange(Vanilla.Keys.Where(x=>x.StartsWith("b614")||x.StartsWith("35c8")).Select(x=>"cache/"+x));
                if(key=="Bari10414"&&known)m.Claims.Add("cache/"+Vanilla.Keys.Single(x=>x.StartsWith("dc8a")));
                if(key=="LvbShared"&&known)m.Claims.Add("cache/"+Vanilla.Keys.Single(x=>x.StartsWith("1803")));
                if(!known)m.Warnings.Add("未知外部文件，禁止覆盖或移除");m.Warnings=m.Warnings.Distinct().ToList();
                a.External.Add(m);
            }catch(Exception ex){
                var m=Outside(key,key,"BepInEx",false,"","","无法校验，已保护");m.Warnings.Add(ex.GetType().Name);a.External.Add(m);
            }
        }
    }
    internal static Dictionary<string,string> Approval(string raw){
        var result=new Dictionary<string,string>(Fs.Eq);
        foreach(var line in raw.Split('\n').Where(l=>l.Length>0)){
            var kv=line.Split(' ');
            Fs.Need(kv.Length==2&&Regex.IsMatch(kv[0],@"\A[a-z][a-z0-9_-]{0,47}\z")&&!Regex.IsMatch(kv[0],@"^(con|prn|aux|nul|com[1-9]|lpt[1-9])$")&&Fs.Digest(kv[1])&&!result.ContainsKey(kv[0]),"approved.txt 格式异常或 ID 重复");
            result.Add(kv[0],kv[1]);
        }
        return result;
    }
    void ExternalGuest(Audit a){
        var approve=GP(Approv);
        var approvals=new Dictionary<string,string>(Fs.Eq);
        try{if(File.Exists(approve)){
            var bytes=File.ReadAllBytes(approve);
            Fs.Need(bytes.Length>=1&&bytes.Length<=16384&&bytes.All(b=>b==10||(b>=32&&b<=126)),"需要无 BOM ASCII LF");
            approvals=Approval(Encoding.ASCII.GetString(bytes));
        }}catch(Exception){a.Issues.Add("LVH 信任记录格式异常");}
        foreach(string prefix in new[]{GuestBase,Visual}){
            string dir=GP(prefix.TrimEnd('/'));if(!Directory.Exists(dir))continue;
            
            var files=RealFiles(dir).Where(x=>!Installed.Files.Any(r=>Fs.Eq.Equals(r.Target,prefix+x.Substring(dir.Length+1).Replace('\\','/'))));
            if(prefix==Visual){
                if(files.Any()&&a.RuntimeSlot=="")a.ExternalNative=true;
                continue;
            }
            foreach(var group in files.GroupBy(x=>x.Substring(dir.Length+1).Split('\\')[0].Split('.')[0],Fs.Eq)){
                string id=group.Key,sha="";bool valid=false;
                try{
                    string def=Fs.At(dir,id+".plugin");string f=Fs.At(dir,id+".dll");
                    valid=approvals.TryGetValue(id,out sha)&&Abi(def,id)==sha&&Fs.Sha(f)==sha;
                }catch(Exception){valid=false;}
                var m=Outside(id=="example"?"LVH · SDK 示例":id,id,"LVH",valid,"ABI-1","guest",valid?"已登记 SHA-256 · 原生模块":"未登记或校验异常");
                m.NativeId=id;m.Active=!File.Exists(Path.Combine(dir,id+".disable"));m.Fingerprint=sha;
                m.Count=group.Count();m.Bytes=group.Sum(f=>new FileInfo(f).Length);
                m.Claims.AddRange(group.Select(f=>prefix+f.Substring(dir.Length+1).Replace('\\','/')));
                if(!valid)m.Warnings.Add("外部模块来源未知，已保护");
                if(Reserved.Contains(id,Fs.Eq)){m.Active=false;m.Note="已委派给兼容桥";m.Warnings.Add("保留 ID，不重复加载");}
                a.External.Add(m);
            }
        }
    }
    // This memo only feeds the count in the storage panel. Deploy always hashes actual files.
    static readonly Dictionary<string,Tuple<long,long,bool>> cacheStats=new Dictionary<string,Tuple<long,long,bool>>(Fs.Eq);
    static bool StockForStats(string path,string expected){
        var f=new FileInfo(path);
        long stamp=f.LastWriteTimeUtc.Ticks,length=f.Length;
        Tuple<long,long,bool> previous;
        lock(cacheStats){
            if(cacheStats.TryGetValue(path,out previous)&&previous.Item1==stamp&&previous.Item2==length)return previous.Item3;
        }
        bool match=Fs.Actual(path)==expected;
        lock(cacheStats)cacheStats[path]=Tuple.Create(stamp,length,match);
        return match;
    }
    public Audit Scan(){
        var a=new Audit{Running=IsRunning(),Pending=File.Exists(FileAt("pending.json"))||File.Exists(FileAt("trash-pending.json"))};
        if(File.Exists(FileAt(RuntimeTx))){a.Pending=true;a.Issues.Add("前置安装或卸载中断，请先恢复事务");}
        if(File.Exists(FileAt("pending.json")))a.Issues.Add("LMM 上次部署中断，请先恢复事务");
        if(File.Exists(FileAt("trash-pending.json")))a.Issues.Add("上次删除事务未完成，请先恢复事务");
        if(String.IsNullOrEmpty(Game)||!Directory.Exists(Game)||!File.Exists(GP("LimbusCompany.exe"))){
            a.Issues.Add("未找到 LimbusCompany.exe，请在设置中指定游戏目录");return a;
        }
        a.GameReady=true;
        if(Installed.Files.Count>0&&(!Fs.Eq.Equals(Game,Installed.Game)||!Fs.Eq.Equals(Cache,Installed.Cache)))a.Issues.Add("回执与当前游戏或缓存路径不一致");
        ScanRuntime(a);ScanPark(a);
        foreach(var k in new[]{"LvbBridge.Backup","CertainSinclair.Backup","Bari10414.Backup","LimbusVisualHost.Backup","SkillFormSwitch.Backup","BepInEx/plugins/LvbShared"})
            if(Fs.Exists(GP(k+"/pending.json")))a.Issues.Add(k+" 有未处理的安装事务");
        foreach(var n in new[]{"LVHCore.dll","LimbusVisualHost.Backup/installed.json","SkillFormSwitch.Backup/installed.json"})
            if(Fs.Exists(GP(n))){if(a.RuntimeSlot!=""&&n!="LVHCore.dll")a.Alerts.Add("保留原 LVH 安装记录，请勿同时运行原安装器");else a.Issues.Add("旧版 LVH 入口冲突 "+n);}
        string proxy=GP("winhttp.dll"),cfg=GP("doorstop_config.ini");
        if(File.Exists(proxy)&&new FileInfo(proxy).Length<4194304&&File.Exists(cfg)){
            a.DualProxy=Fs.Sha(proxy)==DoorHash;
            string txt=Encoding.ASCII.GetString(File.ReadAllBytes(proxy)),conf=Fs.Small(cfg);
            a.Doorstop=Has(txt,"doorstop")&&!Regex.IsMatch(txt,"limbusvisualhost|evadeframepatch|visualplugins",RegexOptions.IgnoreCase)
                && Regex.IsMatch(conf,@"(?im)^\s*enabled\s*=\s*true\s*$") && Regex.IsMatch(conf,@"(?im)^\s*target_assembly\s*=\s*BepInEx[\\/]core[\\/]BepInEx\.Unity\.IL2CPP\.dll\s*$");
        }
        if(!a.Doorstop&&File.Exists(proxy)&&a.RuntimeSlot!=Entry){
            if(a.DualProxy&&Installed.Files.Any(r=>r.Target==Alt))
                a.Alerts.Add("Doorstop 配置未启用，winhttp_alt.dll 仍会加载，请先撤回原版 LVH");
            else a.Issues.Add("winhttp.dll 归属未知，或 Doorstop 配置未启用");
        }
        a.Bep=File.Exists(GP("BepInEx/core/BepInEx.Unity.IL2CPP.dll"))&&File.Exists(GP("BepInEx/core/0Harmony.dll"));
        if(a.Bep){try{a.BepVer=BepVersion(GP("BepInEx/core/BepInEx.Core.dll"));}catch{}}
        if(File.Exists(GP(".doorstop_version"))){try{a.DoorVer=Fs.Small(GP(".doorstop_version")).Trim();}catch{}}
        a.Guest=File.Exists(GP(Plugins+"LvbGuest/Lvb.Guest.dll"));
        a.Shared=File.Exists(GP(Plugins+"LvbShared/Lvb.Shared.dll"));a.Rodion=File.Exists(GP(Plugins+"LvbRodion/Lvb.Rodion.dll"));
        if(Fs.Exists(GP("LvbGuest/startup.pending")))a.Issues.Add("Guest 启动中断，请核对 joint_boot.log，保留保护标记");
        foreach(var own in Db.Items.Where(x=>x.Adopted))
            if(Fs.Actual(GP(own.Evidence))!=own.EvidenceHash||Fs.Actual(Blob(own.EvidenceHash))!=own.EvidenceHash)
                a.Issues.Add("外部收据已变更 · "+own.Name);
        a.HostAvailable=a.HostAvailable||HostSource(Db.Items)!=null;
        a.AltPresent=Fs.Exists(GP(Alt));
        a.ExternalNative=a.AltPresent&&a.RuntimeSlot!=Alt&&!Installed.Files.Any(r=>r.Target==Alt);
        ExternalPlugins(a);ExternalGuest(a);
        if(a.ExternalNative)a.Alerts.Add("发现外部 winhttp_alt.dll 或 VisualPlugins 文件，禁止叠加原版 LVH");
        if(a.AltPresent&&a.LegacyBridge)a.Alerts.Add("原版 LVH 与旧桥同时存在，请撤回其中一套后再启动");
        if(!String.IsNullOrEmpty(Cache)&&Directory.Exists(Cache)){
            Fs.Safe(Cache);
            foreach(var id in Directory.GetDirectories(Cache)){
                if(!Regex.IsMatch(Path.GetFileName(id),"^[a-f0-9]{32}$",RegexOptions.IgnoreCase)||(File.GetAttributes(id)&FileAttributes.ReparsePoint)!=0)continue;
                foreach(var d in Directory.GetDirectories(id)){
                    if((File.GetAttributes(d)&FileAttributes.ReparsePoint)!=0)continue;
                    string code=Path.GetFileName(id)+"/"+Path.GetFileName(d)+"/__data";
                    if(!File.Exists(Path.Combine(d,"__data"))||!CacheKey(code))continue;
                    a.CacheEntries++;
                    if(Installed.Files.Any(f=>Fs.Eq.Equals(f.Target,"cache/"+code))||a.External.Any(m=>m.Claims.Contains("cache/"+code,Fs.Eq)))continue;
                    string original;
                    if(!Baseline("cache/"+code,out original)||!StockForStats(Fs.At(Cache,code),original))a.UnknownCache++;
                }
            }
        }
        foreach(var m in a.External.Where(m=>m.Owner==Unknown))a.Alerts.Add("未知来源，禁止覆盖 · "+m.Name);
        ReadMergeInputs(a);
        ReadLogs(a);
        return a;
    }
    static string Redact(string text){
        if(String.IsNullOrEmpty(text))return "";
        foreach(string s in new[]{Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),Environment.UserName,Environment.MachineName})
            if(!String.IsNullOrEmpty(s))text=Regex.Replace(text,s.Length>2?Regex.Escape(s):@"(?<!\w)"+Regex.Escape(s)+@"(?!\w)","<local>",RegexOptions.IgnoreCase);
        text=Regex.Replace(text,@"(?i)(?:<local>[\\/]|[\\/]users[\\/]|[\\/]home[\\/]|%userprofile%|%localappdata%|%appdata%|file:/+|~[\\/])[^\r\n]*","<path>");
        text=Regex.Replace(text,@"(?i)(?:[A-Z]:[\\/]|\\\\)[^\r\n]*","<path>");
        text=Regex.Replace(text,@"(?i)(?:https?://|\b(?:authorization|password|token|session(?:id)?|api[_ -]?key|secret|cookie|bearer|access[_-]?token|refresh[_-]?token|auth)\b)[^\r\n]*","<private>");
        text=Regex.Replace(text,@"\b(?:\d{1,3}\.){3}\d{1,3}\b|\b\d{8,}\b|\S+@\S+\.\S+","<private>");
        return text;
    }
    static string SafeTail(string s,bool joint){
        var lines=s.Split('\n').Select(l=>l.TrimEnd('\r')).Where(l=>l.Length>0 && (HasException(l)||Regex.IsMatch(l,@"(?i)\[Error|\[Fatal|\[Warn|Crash!!!|LVB|LVH|BepInEx|FMOD|READY|REJECT|denied|delegated|SAFE MODE|Guest|verified-main-thread")));
        if(joint)lines=lines.Where(l=>!l.Contains(" | ")||l.Contains("verified-main-thread")||l.Contains("Guest ready")||l.Contains("delegated"));
        return String.Join("\n",lines.Reverse().Take(75).Reverse().Select(l=>Redact(l.Substring(0,Math.Min(420,l.Length)))));
    }
    string Player(){return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@"AppData\LocalLow\ProjectMoon\LimbusCompany\Player.log");}
    string[] Titles={"LogOutput.log","joint_boot.log","Player.log",HostLog};
    static string ReadLog(string path,bool player=false){try{return Fs.Tail(path,262144,player);}catch{return "";}}
    string[] LogSet(){
        string joint=ReadLog(GP("LvbGuest/joint_boot.log"));
        if(joint.Length>0&&joint.IndexOf("Doorstop ->",StringComparison.OrdinalIgnoreCase)<0&&joint.IndexOf("LVH Guest ABI-1",StringComparison.OrdinalIgnoreCase)<0){
            try{string wider=Fs.Tail(GP("LvbGuest/joint_boot.log"),2097152,false);if(wider.Length>joint.Length)joint=wider;}catch{}
        }
        return new[]{ReadLog(GP("BepInEx/LogOutput.log")),joint,ReadLog(Player(),true)};
    }
    void ReadLogs(Audit a){
        CheckLoader(a);
        var logs=LogSet();
        if(a.BepLogStale||a.BepState=="paused")logs[0]="";
        if(a.IgnoreBepLog||Stamp(GP("LvbGuest/joint_boot.log"))<a.GameStamp)logs[1]="";
        logs[0]=Session(logs[0],0);logs[2]=Session(logs[2],2);
        logs[2]=String.Join("\n",logs[2].Split('\n').Where(l=>!BenignTween(l)));
        var symbols=TraceSymbols();
        // A fresh failure is useful even when a successful startup cannot be verified.
        if(logs[0]!="")AttributeErrors(a,symbols,0,logs[0],GP("BepInEx/LogOutput.log"));
        AttributeErrors(a,symbols,2,logs[2],Player());
        a.Errors=Regex.Matches(logs[0],@"\[Error\s*:").Count;
        a.Warnings=Regex.Matches(logs[0],@"\[Warning\s*:").Count;
        string playerFiltered=String.Join("\n",logs[2].Split('\n').Where(l=>!Has(l,"DOTWEEN")&&!Has(l,"DG.Tweening")));
        a.Exceptions=new[]{logs[0],logs[1],playerFiltered}.Sum(text=>text.Split('\n').Count(HasException));
        string diagnostic="";
        if(a.IgnoreBepLog){
            diagnostic=String.Join("\n",logs[0].Split('\n').Where(l=>HasException(l)||Regex.IsMatch(l,@"(?i)\[(?:Error|Fatal|Warn)|Crash!!!")));
            logs[0]="";
        }
        foreach(var mod in a.External.Concat(Db.Items).Where(x=>x.Folder!="")){
            string key=mod.Folder=="CertainSinclair"?"Certain Sinclair":mod.Folder=="Bari10414"?"Bari":mod.Folder=="PurpleTear10415"?"PurpleTear":mod.Folder;
            if(logs[0].Split('\n').Any(l=>Has(l,"Loading [")&&Has(l,key)))a.Seen.Add(mod.Folder);
        }
        a.LoaderCount=Regex.Matches(logs[0],@"Loading \[").Count;
        a.BepLoaded=a.BepState=="pending"&&Regex.IsMatch(logs[0],@"(?im)^[ \t]*(?:\[Message\s*:\s*BepInEx\][ \t]*)?Chainloader startup complete[ \t]*\r?$");
        if(a.BepLoaded)a.BepState="ready";
        a.SharedLoaded=logs[0].IndexOf("LVH typed routes",StringComparison.OrdinalIgnoreCase)>=0;
        a.RodionLoaded=logs[0].IndexOf("RODION RING READY",StringComparison.OrdinalIgnoreCase)>=0;
        ParseJointSession(logs[1],a,a.External.Concat(Db.Items).Where(x=>x.IsGuest));
        for(int i=0;i<3;i++)a.Logs.Add(SafeTail(logs[i],i==1));
        if(a.IgnoreBepLog)a.Logs[0]=(a.BepNote==""?"":a.BepNote+"\n"+a.BepEvidence+"\n")+SafeTail(diagnostic,false);
        ReadOriginal(a);
        if(Stamp(GP(HostLog))>=a.GameStamp)AttributeErrors(a,symbols,3,ReadLog(GP(HostLog)),GP(HostLog));
        if(a.AltPresent&&Has(logs[2],"Type is StageController."))a.Alerts.Add("Player.log 含 StageController 类型警告，请检查插件日志");
        if(a.Errors+a.Exceptions>0&&a.Failures.Count==0)a.Alerts.Add("日志有异常，尚无足够证据定位到具体模组");
    }
    public string Diagnostics(){
        var a=Scan();var d=FileAt("reports/LMM-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".zip");
        Directory.CreateDirectory(Path.GetDirectoryName(d));
        using(var z=ZipFile.Open(d,ZipArchiveMode.Create)){
            var preview=Preview(a,false);
            var info=new {conflicts=preview.Conflicts.Select(Redact).ToArray(),a.Doorstop,a.Bep,a.BepLoaded,a.BepState,a.BepLogStale,a.BepNote,a.BepEvidence,a.Guest,a.Shared,a.Rodion,a.OriginalLoaded,a.OriginalPartial,a.OriginalFailed,OriginalNote=Redact(a.OriginalNote),NativeStates=a.NativeStates.GroupBy(x=>Redact(x.Key)).ToDictionary(g=>g.Key,g=>Redact(g.First().Value)),a.Pending,a.LoaderCount,a.Errors,a.Warnings,a.Exceptions,a.CacheEntries,a.UnknownCache,
                issues=a.Issues.Select(Redact).ToArray(),mods=a.External.Concat(Db.Items).Select(m=>new{Owner=Redact(m.Owner),Kind=Redact(m.Kind),m.Count,m.Active,name=Redact(m.Name),version=Redact(m.Version)}).ToArray()};
            var findings=Shield(a).Concat(a.Failures).Select(f=>new{source=Redact(f.Source),mod=Redact(f.Name),component=Redact(f.Component),reason=Redact(f.Reason),evidence=Redact(f.Evidence)}).ToArray();
            using(var wr=new StreamWriter(z.CreateEntry("findings.json").Open(),Fs.Utf))wr.Write(Fs.Encode(findings));
            using(var wr=new StreamWriter(z.CreateEntry("environment.json").Open(),Fs.Utf))wr.Write(Fs.Encode(info));
            for(int i=0;i<a.Logs.Count;i++)using(var wr=new StreamWriter(z.CreateEntry(Titles[i]).Open(),Fs.Utf))wr.Write(a.Logs[i]);
        }
        return d;
    }
}
}

