using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.IO.Compression;
using System.Diagnostics;
using System.Reflection;
using System.Collections.Generic;

namespace Lmm {
// Separate from the current profile. A shared entry point must survive normal mod restores.
public class RuntimeReceipt {
    public string Game="",Build="",Slot="";
    public bool RootFirst;
    public List<Part> Files=new List<Part>(),External=new List<Part>();
}
public class RuntimeOffer {
    public string Product,Action,Details,Key,Message;
    public bool Mixed,Moving,Remove;
    public int Count;
}
public class RuntimeJournal {
    public string Tx;
    public RuntimeReceipt Before,After;
    public string MovedOwner,MovedHash;
    public List<Step> Steps=new List<Step>();
}
public partial class Manager {
    const string Entry="winhttp.dll", DoorIni="doorstop_config.ini", BepCore="BepInEx/core/", MainCfg="BepInEx/config/BepInEx.cfg";
    const string RuntimeFile="runtime-receipt.json", RuntimeTx="runtime-pending.json";
    static bool EqName(string a,string b){return Fs.Eq.Equals(a,b);}
    static bool CorePath(string k){
        return Regex.IsMatch(k,@"\A(?:BepInEx/core/[\w.+-]+\.(?:dll|xml)|BepInEx/core/BepInEx\.Unity\.IL2CPP\.dll\.config|BepInEx/unity-libs/\d+\.\d+\.\d+\.zip|dotnet/(?:[\w.+-]+\.dll|\.version|Microsoft\.NETCore\.App\.(?:deps|runtimeconfig)\.json)|winhttp\.dll|doorstop_config\.ini|\.doorstop_version)\z",RegexOptions.IgnoreCase);
    }
    static bool LoaderTarget(string k){return k==MainCfg||k==Alt||CorePath(Fs.Rel(k));}
    static bool RuntimeCandidate(IEnumerable<string> names){
        return names.Any(s=>Regex.IsMatch(s.Replace('\\','/'),@"(?:^|/)(?:doorstop_config\.ini|BepInEx/core/BepInEx\.(?:Core|Unity\.IL2CPP)\.dll)$",RegexOptions.IgnoreCase));
    }
    static bool PeDll(byte[] b,bool native){
        if(b.Length<128||b[0]!=77||b[1]!=90)return false;
        int p=BitConverter.ToInt32(b,60);
        if(p<64||p>b.Length-264||BitConverter.ToUInt32(b,p)!=17744||(BitConverter.ToUInt16(b,p+22)&0x2000)==0)return false;
        int cpu=BitConverter.ToUInt16(b,p+4),magic=BitConverter.ToUInt16(b,p+24);
        return cpu==0x8664&&magic==523||!native&&cpu==332&&magic==267&&BitConverter.ToUInt32(b,p+24+208)!=0;
    }
    static bool DoorFile(string path,bool chain=false){
        Fs.Safe(path);
        if(!File.Exists(Fs.Io(path))||new FileInfo(Fs.Io(path)).Length>4194304)return false;
        var b=File.ReadAllBytes(Fs.Io(path));
        var image=new NativeImage(b);
        if(!PeDll(b,true)||!image.WinProxy||image.IsHost||!image.Exports.Contains("WinHttpOpen")||!image.Exports.Contains("WinHttpSendRequest"))return false;
        string ascii=Encoding.ASCII.GetString(b),wide=Encoding.Unicode.GetString(b);
        return (Has(ascii,"doorstop_config.ini")||Has(wide,"doorstop_config.ini"))&&
            (Has(ascii,"DOORSTOP_INITIALIZED")||Has(wide,"DOORSTOP_INITIALIZED")||Has(ascii,"Doorstop.Entrypoint"))&&
            (!chain||Has(wide,"_alt.dll\0")||Has(ascii,"_alt.dll\0"));
    }
    bool SavedDoor(string hash){
        return Fs.Digest(hash)&&Fs.Actual(Blob(hash))==hash&&DoorFile(Blob(hash),true);
    }
    static void CheckDoorIni(string path){
        var values=new Dictionary<string,string>(Fs.Eq);string section="";
        foreach(var line in Fs.Small(path).Split('\n').Select(x=>x.Trim())){
            if(line==""||line[0]=='#'||line[0]==';')continue;
            if(line.StartsWith("[")&&line.EndsWith("]")){section=line;continue;}
            int cut=line.IndexOf('=');
            Fs.Need(cut>0,"Doorstop 配置行无效");
            var k=section+line.Substring(0,cut).Trim();
            Fs.Need(!values.ContainsKey(k),"Doorstop 配置项重复");
            values[k]=line.Substring(cut+1).Trim().Replace('\\','/');
        }
        foreach(var check in new[]{"[General]enabled=true","[General]target_assembly=BepInEx/core/BepInEx.Unity.IL2CPP.dll","[Il2Cpp]coreclr_path=dotnet/coreclr.dll","[Il2Cpp]corlib_dir=dotnet"}){
            var a=check.Split('=');string v;
            Fs.Need(values.TryGetValue(a[0],out v)&&EqName(v,a[1]),"Doorstop 未启用或目标路径不兼容 · "+a[0]);
        }
        foreach(var k in new[]{"[General]boot_config_override","[UnityMono]dll_search_path_override"}){
            string val;Fs.Need(!values.TryGetValue(k,out val)||val=="","不支持重定向游戏路径的前置");
        }
    }
    static string BepVersion(string path){
        var a=AssemblyName.GetAssemblyName(Fs.Io(path));
        Fs.Need(a.Name=="BepInEx.Core"&&a.Version.Major==6,"需要 BepInEx 6 IL2CPP");
        string v=FileVersionInfo.GetVersionInfo(Fs.Io(path)).ProductVersion??"";
        return Regex.IsMatch(v,@"^6[\w.-]{1,55}(?:\+[\w.-]+)?$")?v.Split('+')[0]:a.Version.ToString();
    }
    static void CheckUnityLibs(string path){
        using(var z=ZipFile.OpenRead(Fs.Io(path))){
            Fs.Need(z.Entries.Count>0&&z.Entries.Count<512&&z.Entries.Sum(x=>x.Length)<268435456,"Unity 依赖包不完整或过大");
            var set=new HashSet<string>(Fs.Eq);
            foreach(var e in z.Entries){
                Fs.Need(Regex.IsMatch(Fs.Rel(e.FullName),@"\AUnityEngine(?:\.\w+)?\.dll\z")&&set.Add(e.FullName)&&e.Length<33554432,"Unity 依赖包包含无关文件");
                using(var f=e.Open()){
                    var head=new byte[1024];int n=0,b;
                    while(n<head.Length&&(b=f.Read(head,n,head.Length-n))>0)n+=b;
                    Fs.Need(PeDll(head,false),"Unity 依赖文件格式不符");
                }
            }
        }
    }
    static Dictionary<string,string> BepPayload(Dictionary<string,string> all,RuntimeOffer result){
        string[] anchors=all.Keys.Where(k=>EqName(Path.GetFileName(k),DoorIni)).ToArray();
        Fs.Need(anchors.Length==1,"请拖入一份完整的 BepInEx 6 IL2CPP x64 前置，包含 Doorstop 配置");
        string prefix=anchors[0].Substring(0,anchors[0].Length-DoorIni.Length);
        var payload=new Dictionary<string,string>(Fs.Eq);
        bool layout=all.Keys.Any(x=>Has("/"+x,"/BepInEx/plugins/"));
        bool bundle=all.Keys.Any(x=>EqName(Path.GetFileName(x),"changes.json")||EqName(Path.GetFileName(x),"manifest.json")&&all.Keys.Any(y=>Has(y,"Assets/PurpleTear10415/")));
        result.Mixed=layout||bundle;
        foreach(var kv in all){
            var k=kv.Key;
            if(!k.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)){
                // Installer scripts outside a recognized mod's runtime tree are never copied or run.
                Fs.Need((bundle||layout&&Has("/"+k,"/BepInEx/plugins/")||DocFile(k))&&!Has("/"+k,"/BepInEx/core/")&&!EqName(Path.GetFileName(k),Entry),"前置目录外含有无关文件 · "+k);
                continue;
            }
            string rel=k.Substring(prefix.Length);
            if(DocFile(rel))continue;
            if(layout&&(rel.StartsWith(Plugins,StringComparison.OrdinalIgnoreCase)||rel.StartsWith(Config,StringComparison.OrdinalIgnoreCase)&&!EqName(rel,MainCfg)))continue;
            Fs.Need(CorePath(rel),"前置包包含无关文件或配置 · "+rel);
            Fs.Need(new FileInfo(Fs.Io(kv.Value)).Length<=67108864,"前置文件过大");
            payload.Add(rel,kv.Value);
        }
        string[] required={Entry,DoorIni,".doorstop_version",BepCore+"BepInEx.Unity.IL2CPP.dll",BepCore+"BepInEx.Core.dll",BepCore+"BepInEx.Preloader.Core.dll",BepCore+"BepInEx.Unity.Common.dll",BepCore+"0Harmony.dll",BepCore+"Il2CppInterop.Runtime.dll",BepCore+"Il2CppInterop.Generator.dll",BepCore+"dobby.dll","dotnet/coreclr.dll","dotnet/clrjit.dll","dotnet/System.Private.CoreLib.dll","dotnet/mscorlib.dll","dotnet/System.Runtime.dll","dotnet/Microsoft.NETCore.App.deps.json"};
        foreach(var name in required)Fs.Need(payload.ContainsKey(name),"缺少前置文件 · "+name);
        foreach(var kv in payload){
            if(kv.Key.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))CheckUnityLibs(kv.Value);
            if(!kv.Key.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))continue;
            bool native=EqName(kv.Key,Entry)||Regex.IsMatch(kv.Key,@"/(coreclr|clrjit|dobby)\.dll$",RegexOptions.IgnoreCase);
            Fs.Need(PeDll(File.ReadAllBytes(Fs.Io(kv.Value)),native),"不是兼容的 x64 或托管 DLL · "+kv.Key);
        }
        try{CheckRuntimeInventory(payload);}catch(InvalidDataException){throw;}
        catch(Exception e){throw new InvalidDataException("无法核对 .NET 运行清单或程序集，请使用完整的 x64 包。",e);}
        Fs.Need(DoorFile(payload[Entry]),"入口不是可识别的 x64 Doorstop");
        CheckDoorIni(payload[DoorIni]);
        string door=Fs.Small(payload[".doorstop_version"]).Trim();
        Fs.Need(Regex.IsMatch(door,@"^(?:[4-9]|[1-9]\d{1,2})\.\d{1,3}\.\d{1,3}$"),"需要 Doorstop 4 或更高版本");
        result.Product="BepInEx "+BepVersion(payload[BepCore+"BepInEx.Core.dll"])+"  /  Doorstop "+door;
        return payload;
    }
    static void CheckRuntimeInventory(Dictionary<string,string> payload){
        // Only the x64 .NET runtime described by the package and compatible framework dependencies.
        var map=ReadMap(payload["dotnet/Microsoft.NETCore.App.deps.json"]);
        var rid=Get(map["runtimeTarget"] as Dictionary<string,object>,"name");
        Fs.Need(rid.EndsWith("/win-x64",StringComparison.OrdinalIgnoreCase),"需要 Windows x64 .NET 运行库");
        var targets=(Dictionary<string,object>)map["targets"];
        var apps=(Dictionary<string,object>)targets[rid];
        var runtime=apps.Single(p=>p.Key.StartsWith("Microsoft.NETCore.App.Runtime.win-x64/"));
        var manifest=(Dictionary<string,object>)runtime.Value;
        var files=new HashSet<string>(Fs.Eq);
        foreach(var group in new[]{"runtime","native"}){
            foreach(string name in ((Dictionary<string,object>)manifest[group]).Keys){
                if(!name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)||name.StartsWith("api-ms-")||name=="ucrtbase.dll")continue;
                string rel="dotnet/"+Fs.Rel(name);files.Add(rel);
                Fs.Need(payload.ContainsKey(rel),"运行库缺少文件 · "+name);
            }
        }
        // Follow managed AssemblyRef edges from the IL2CPP entry, without loading any assemblies.
        var graph=new Dictionary<string,PluginInfo>(Fs.Eq);
        foreach(var k in payload.Keys.Where(k=>k.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))){
            if(files.Contains(k)||EqName(k,Entry)||EqName(k,BepCore+"dobby.dll"))continue;
            string name=Path.GetFileNameWithoutExtension(k);
            var mod=PluginMetadata.Read(File.ReadAllBytes(Fs.Io(payload[k])));
            Fs.Need(mod!=null&&EqName(mod.Assembly,name)&&!graph.ContainsKey(name)&&!mod.Ids.Any(),"非前置程序集或文件名不符 · "+k);
            graph.Add(name,mod);
        }
        // Symbol readers and the async compatibility shim are resolved dynamically.
        var required=new HashSet<string>(Fs.Eq);
        var queue=new Queue<string>(new[]{"BepInEx.Unity.IL2CPP","Mono.Cecil.Mdb","Mono.Cecil.Pdb","Mono.Cecil.Rocks","Microsoft.Bcl.AsyncInterfaces"});
        while(queue.Count>0){
            var name=queue.Dequeue();PluginInfo node;
            if(!required.Add(name)||!graph.TryGetValue(name,out node))continue;
            foreach(var dep in node.References){
                if(Regex.IsMatch(dep,@"^(?:BepInEx|Il2CppInterop|MonoMod|Mono\.Cecil|AsmResolver|Microsoft\.Extensions)(?:\.|$)"))
                    Fs.Need(graph.ContainsKey(dep)||files.Contains("dotnet/"+dep+".dll"),"前置缺少依赖 · "+dep);
                queue.Enqueue(dep);
            }
        }
        foreach(string name in graph.Keys)Fs.Need(required.Contains(name),"前置包内含不相关的 DLL · "+name);
    }
    static bool DocFile(string k){return Regex.IsMatch(k,@"^(?:readme|changelog|license|说明|使用说明)(?:\.(?:md|txt))?$",RegexOptions.IgnoreCase);}

    RuntimeReceipt LoadRuntime(){
        var r=Fs.Load<RuntimeReceipt>(FileAt(RuntimeFile));
        r.Game=GameBinding(r.Game);
        VerifyRuntime(r);return r;
    }
    void VerifyRuntime(RuntimeReceipt r){
        Fs.Need(r.Files.Count==0||EqName(Game,r.Game),"前置回执与游戏目录不一致");
        var seen=new HashSet<string>(Fs.Eq);
        foreach(var f in r.Files){
            Fs.Need(LoaderTarget(f.Target)&&seen.Add(f.Target)&&Fs.Digest(f.Hash)&&(f.Original==null||Fs.Digest(f.Original)),"前置回执异常");
        }
        foreach(var f in r.External)Fs.Need(Fs.Rel(f.Target).StartsWith(Visual)&&seen.Add(f.Target)&&Fs.Digest(f.Hash),"外部 LVH 记录异常");
        Fs.Need(r.Slot==""||((r.Slot==Entry||r.Slot==Alt)&&seen.Contains(r.Slot)),"前置入口回执异常");
    }
    List<Part> ExternalVisual(){
        var dir=GP(Visual.TrimEnd('/'));
        var files=RealFiles(dir).Where(x=>!Installed.Files.Any(r=>EqName(r.Target,Fs.Rel(x.Substring(Game.Length+1))))).OrderBy(x=>x,Fs.Eq);
        return files.Select(x=>new Part{Target=Fs.Rel(x.Substring(Game.Length+1)),Hash=Fs.Sha(x)}).ToList();
    }
    bool MatchesOutside(RuntimeReceipt r){
        // External ownership depends on the complete path / digest set, not JSON field order.
        var disk=ExternalVisual();
        if(disk.Count!=r.External.Count)return false;
        var expected=r.External.ToDictionary(f=>f.Target,f=>f.Hash,Fs.Eq);
        foreach(var f in disk){
            string hash;
            if(!expected.TryGetValue(f.Target,out hash)||hash!=f.Hash)return false;
            expected.Remove(f.Target);
        }
        return expected.Count==0;
    }
    void ScanRuntime(Audit a){
        if(!File.Exists(FileAt(RuntimeFile)))return;
        try{
            var r=LoadRuntime();a.RuntimeBuild=r.Build;a.RuntimeMigrated=r.RootFirst;
            if(File.Exists(FileAt(ParkFile)))return;
            if(r.Slot=="")return;
            var host=r.Files.Single(v=>v.Target==r.Slot);
            Fs.Need(Fs.Actual(GP(r.Slot))==host.Hash&&ValidHost(GP(r.Slot),host.Hash),"前置中的 LVH 宿主已变化");
            Fs.Need(MatchesOutside(r),"原有 VisualPlugins 已变化，请先核对外部文件");
            a.RuntimeSlot=r.Slot;a.HostAvailable=true;
            a.OriginalFiles=r.External.Concat(new[]{host}).ToList();
        }catch(Exception e){a.Issues.Add("请核对前置 · "+e.Message);}
    }
    public RuntimeOffer ReviewRuntime(string input){return RuntimeAction(input,null,null);}
    public RuntimeOffer RemovePreview(string kind){return RuntimeAction(null,kind,null);}
    public string AcceptRuntime(string input,string remove,string key){
        Fs.Need(Fs.Digest(key),"请先预览前置");
        var result=RuntimeAction(input,remove,key);
        Fs.Need(result!=null,"前置来源变化，请重新添加");
        return result.Message;
    }
    RuntimeOffer RuntimeAction(string input,string remove,string accept){
        bool bare=false,dir=false;
        if(remove==null){
            input=Fs.Full(input);Fs.Safe(input);
            dir=Directory.Exists(Fs.Io(input));
            bare=!dir&&(EqName(Path.GetFileName(input),Entry)||EqName(Path.GetFileName(input),Alt));
            if(!dir&&!bare){
                if(!EqName(Path.GetExtension(input),".zip"))return null;
                using(var z=ZipFile.Open(Fs.Io(input),ZipArchiveMode.Read,ZipNames)){
                    if(!RuntimeCandidate(z.Entries.Select(e=>e.FullName)))return null;
                }
            }
            if(dir&&!RuntimeCandidate(Fs.Walk(input).Select(f=>Fs.Rel(f.Substring(input.Length+1)))))return null;
        }
        using(Lock()){
            Fs.Need(!String.IsNullOrEmpty(Game)&&Fs.Exists(GP("LimbusCompany.exe")),"请先在「存储」页设置游戏目录");
            Fs.Need(!new[]{RuntimeTx,"pending.json","trash-pending.json"}.Any(k=>Fs.Exists(FileAt(k))),"请先恢复未完成的事务");
            Fs.Need(!File.Exists(FileAt(ParkFile)),"请先在「加载器」页点「使用此加载器」恢复加载器，再安装或卸载前置");
            string temp=null;
            var result=new RuntimeOffer{Remove=remove!=null};
            try{
                var sources=new Dictionary<string,string>(Fs.Eq);
                if(remove==null){
                    if(bare){
                        var digest=Fs.Sha(input);
                        Fs.Need(ValidHost(input,digest),"未识别为原版 LVH 宿主。BepInEx 请拖入完整前置 ZIP。");
                        result.Product="原版 LVH 宿主";
                    }else{
                        string folder=input;
                        if(!dir){
                            temp=folder=FileAt("i/"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(Fs.Io(folder));
                            Unpack(input,folder);
                        }
                        var files=Fs.Walk(folder).ToDictionary(f=>Fs.Rel(f.Substring(folder.Length+1)),f=>f,Fs.Eq);
                        sources=BepPayload(files,result);
                    }
                }
                return RuntimePlan(result,sources,bare?input:null,remove,accept);
            }finally{if(temp!=null&&Directory.Exists(Fs.Io(temp))){Fs.Safe(temp);Fs.DeleteTree(temp);}}
        }
    }
    RuntimeOffer RuntimePlan(RuntimeOffer info,Dictionary<string,string> src,string hostFile,string remove,string accept){
        var before=LoadRuntime();
        var after=Fs.Json().Deserialize<RuntimeReceipt>(Fs.Encode(before));after.Game=Game;
        var tx=new RuntimeJournal{Tx=Guid.NewGuid().ToString("N"),Before=before,After=after};
        string entry=GP(Entry),alt=GP(Alt),current=Fs.Actual(entry),other=Fs.Actual(alt);
        bool isLVH=current!=null&&ValidHost(entry,current);
        bool door=current!=null&&DoorFile(entry);
        var env=new Dictionary<string,string>(Fs.Eq);
        var owned=before.Files.ToDictionary(f=>f.Target,Fs.Eq);
        var desired=after.Files.ToDictionary(f=>f.Target,Fs.Eq);
        var material=new Dictionary<string,string>(Fs.Eq);
        Func<string,string> observe=k=>{
            string h;if(!env.TryGetValue(k,out h))env[k]=h=Fs.Actual(GP(k));return h;
        };
        foreach(var f in before.Files){
            if(f.Target==MainCfg&&observe(f.Target)!=f.Hash){desired.Remove(f.Target);continue;}
            Fs.Need(observe(f.Target)==f.Hash,"托管前置已被外部修改，已停止 · "+f.Target);
        }
        Action<string,string> set=(k,h)=>{
            string was=observe(k);
            Part prior;owned.TryGetValue(k,out prior);
            if(was!=h)tx.Steps.Add(new Step{Target=k,Before=was,After=h});
            string original=prior==null?was:prior.Original;
            if(h==original)desired.Remove(k);
            else desired[k]=new Part{Target=k,Hash=h,Original=original};
        };
        bool autoConfig=false;
        if(remove!=null){
            bool bep=remove=="bep";
            Fs.Need(bep?before.Build!="":remove=="lvh"&&before.Slot!=""&&!before.RootFirst,"该前置未由 LMM 单独托管");
            Fs.Need(!Installed.Files.Any(r=>r.Target==Entry||NativeTarget(r.Target)||bep&&(r.Target.StartsWith(Plugins)||r.Target.StartsWith(GuestBase))),"请先停用并部署依赖此前置的模组，或恢复托管文件");
            info.Action="卸载";info.Product=bep?before.Build:"原版 LVH 宿主";
            if(bep){
                bool originalBare=before.RootFirst&&owned[Entry].Original==null;
                foreach(var f in before.Files){
                    if(f.Target==MainCfg&&!desired.ContainsKey(MainCfg))continue;
                    if(f.Target==Alt&&!before.RootFirst)continue;
                    set(f.Target,f.Target==Entry&&originalBare?owned[Alt].Hash:f.Original);
                }
                if(before.RootFirst){
                    info.Moving=true;after.Slot=originalBare?Entry:"";after.RootFirst=false;
                }else if(before.Slot==Alt&&observe(Entry)!=null&&owned.ContainsKey(Entry)&&!SavedDoor(owned[Entry].Original))
                    throw new InvalidDataException("请先在加载器页卸载单独安装的原版 LVH 宿主");
                after.Build="";
            }else{
                set(before.Slot,owned[before.Slot].Original);after.Slot="";
            }
            if(after.Slot=="")after.External.Clear();
        }else{
            Fs.Need(current==null||isLVH||door,"winhttp.dll 归属未知，保留原件。请先核对现有加载器。");
            Fs.Need(!Fs.Exists(GP("LVHCore.dll"))&&!new[]{"LimbusVisualHost.Backup","SkillFormSwitch.Backup","LvbBridge.Backup","CertainSinclair.Backup","Bari10414.Backup"}.Any(k=>Fs.Exists(GP(k+"/pending.json"))),"旧桥或安装事务待处理，请先核对");
            var standalone=Installed.Files.SingleOrDefault(r=>r.Target==Entry);
            if(standalone!=null)Fs.Need(isLVH&&standalone.Hash==current,"独立 LVH 已被替换");
            bool modOwnsAlt=Installed.Files.Any(r=>r.Target==Alt&&r.Hash==other);
            Fs.Need(modOwnsAlt||!Installed.Files.Any(r=>r.Target==Alt),"已部署的 LVH 宿主发生变化，请先核对");
            Fs.Need(other==null||before.Slot==Alt||modOwnsAlt,"winhttp_alt.dll 已被其他安装占用，已保留两个入口");
            if(hostFile!=null){
                var hash=Fs.Sha(hostFile);
                if((isLVH&&hash==current)||hash==other)return SameRuntime(info);
                Fs.Need(other==null||before.Slot==Alt&&!before.RootFirst,"已有共享宿主，先撤回原有部署");
                Fs.Need(!door||DoorFile(entry,true)&&BepReady(),"现有 BepInEx 不支持双加载，请先安装兼容前置");
                Fs.Need(!isLVH||before.Slot==Entry,"已存在手动安装的 LVH，请先核对版本，保留原件");
                after.Slot=door?Alt:Entry;src.Add(after.Slot,hostFile);
            }else{
                bool dual=DoorFile(src[Entry],true);
                Fs.Need(dual||!isLVH&&other==null,"此 Doorstop 未验证双加载兼容性，已保留 LVH");
                if(isLVH){
                    Fs.Need(other==null,"备用入口被占用");
                    info.Moving=true;src.Add(Alt,entry);
                    if(standalone==null){after.Slot=Alt;after.RootFirst=true;}
                    else{tx.MovedOwner=standalone.Id;tx.MovedHash=standalone.Hash;}
                }
                if(door)Fs.Need(BepReady(),"当前 Doorstop 未指向有效的 BepInEx 6 IL2CPP，请先核对");
                if(Fs.Exists(GP(DoorIni))){CheckDoorIni(GP(DoorIni));src[DoorIni]=GP(DoorIni);}
                if(!door&&!Fs.Exists(GP(MainCfg))&&!Fs.Exists(GP(BepCore+"BepInEx.Core.dll")))autoConfig=true;
                after.Build=info.Product;
            }
            foreach(var pair in src.OrderBy(x=>x.Key,Fs.Eq)){
                string k=CanonicalLoaderKey(pair.Key),hash=Fs.Sha(pair.Value);
                Fs.Need(LoaderTarget(k),"未知前置目标");
                if(k!=Entry&&k!=DoorIni&&observe(k)!=null&&observe(k)!=hash&&!owned.ContainsKey(k))
                    Fs.Need(door&&k!=Alt,"已有其他文件占用 · "+k);
                set(k,hash);material[hash]=pair.Value;
            }
            if(autoConfig)set(MainCfg,Fs.Hash(ConsoleOff));
            if(hostFile==null&&before.Build!=""){
                // Retire only obsolete dependencies tracked in our receipt.
                foreach(var f in before.Files.Where(f=>CorePath(f.Target)&&!src.ContainsKey(f.Target)&&f.Target.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)))set(f.Target,f.Original);
            }
            if(tx.Steps.Count==0)return SameRuntime(info);
            if(after.Slot!=""){
                Fs.Need(!new[]{ "Lvb.Shared.dll","Lvb.Rodion.dll","Lvb.Guest.dll"}.Intersect(RealFiles(GP("BepInEx/plugins")).Select(Path.GetFileName),Fs.Eq).Any(),"检测到旧桥，请先停用后再安装 LVH");
                if(before.Slot=="")after.External=ExternalVisual();
                else Fs.Need(MatchesOutside(before),"外部 VisualPlugins 已变化，请先核对");
            }
            info.Action=info.Moving?"接入并安装":tx.Steps.Any(s=>s.Before!=null)?"备份并更新":"安装";
        }

        if(tx.MovedOwner!=null){
            // The mod receipt follows the host to Alt. The runtime owns only
            // Doorstop; uninstalling it must not resurrect a removed package.
            desired.Remove(Alt);desired[Entry].Original=null;
        }
        after.Files=desired.Values.OrderBy(f=>f.Target,Fs.Eq).ToList();
        // Install the entry last; when removing, restore the old entry before touching its dependencies.
        tx.Steps=tx.Steps.OrderBy(s=>EqName(s.Target,Entry)?(info.Remove?-1:1):0).ToList();
        VerifyRuntime(after);
        info.Count=tx.Steps.Count;
        string note=info.Moving?(info.Remove?"将恢复原 LVH 入口并移除备用入口。":"保留现有 LVH，改用备用入口。"):
            hostFile!=null?(after.Slot==Alt?"与已装 BepInEx 共用入口。":"先单独使用，后装兼容 BepInEx 时自动接入。"):
            info.Remove?"只撤回本次托管的前置文件。":"不改已有插件和个人配置。";
        info.Message=note;
        if(after.External.Count>0&&!info.Remove)info.Message+=" 继续使用现有 VisualPlugins（"+after.External.Count+" 个文件）。";
        info.Key=Fs.Hash(Fs.Utf.GetBytes(Fs.Encode(new{before,after,tx.Steps,env,current,other,info.Mixed,info.Action,info.Product})));
        info.Details=Game+"\n"+info.Product+"   ·   "+info.Count+" 项改动\n"+note+
            "\n\n"+String.Join("\n",tx.Steps.Select(s=>s.Mode+"   "+s.Target+"\n"+(s.After??s.Before)))+
            (after.External.Count==0?"":"\n\n外部文件保留原位\n"+String.Join("\n",after.External.Select(f=>f.Target+"  "+f.Hash)));
        if(accept==null)return info;
        Fs.Need(accept==info.Key,"来源或本机前置已变化，请重新核对");
        Closed();
        using(var exclusive=RuntimeLock()){
            foreach(var s in tx.Steps){
                if(s.Before!=null)Keep(GP(s.Target),s.Before);
                if(s.After==null)continue;
                string path;
                if(material.TryGetValue(s.After,out path))Keep(path,s.After);
                else if(s.Target==MainCfg&&autoConfig&&!Fs.Exists(Blob(s.After)))Fs.Write(Blob(s.After),ConsoleOff);
                Fs.Need(Fs.Actual(Blob(s.After))==s.After,"前置备份缺失 · "+s.Target);
            }
            Fs.Need(env.All(p=>Fs.Actual(GP(p.Key))==p.Value)&&Fs.Actual(entry)==current&&Fs.Actual(alt)==other,"安装前检测到外部变化");
            Fs.Need(info.Remove||after.Slot==""||MatchesOutside(after),"外部插件已变化");
            Closed();
            Fs.Save(FileAt(RuntimeTx),tx);
            try{
                foreach(var s in tx.Steps)WriteRuntime(s,tx.Tx,false);
                Closed();MoveHostReceipt(tx,false);Fs.Save(FileAt(RuntimeFile),after);File.Delete(FileAt(RuntimeTx));
            }catch{
                if(!IsRunning())UndoRuntime(tx);
                throw;
            }
        }
        info.Message=(info.Remove?"已卸载 ":info.Moving?"已接入 LVH 并安装 ":"已安装 ")+info.Product+(info.Remove&&info.Moving?" · 已还原原有 LVH 入口":"");
        return info;
    }
    static string CanonicalLoaderKey(string k){
        foreach(var s in new[]{Entry,DoorIni,Alt,".doorstop_version"})if(EqName(k,s))return s;
        return k;
    }
    static readonly byte[] ConsoleOff=Fs.Utf.GetBytes("[Logging.Console]\r\nEnabled = false\r\n");
    bool BepReady(){
        if(!Fs.Exists(GP(DoorIni))||!Fs.Exists(GP(BepCore+"BepInEx.Core.dll"))||!Fs.Exists(GP(BepCore+"BepInEx.Unity.IL2CPP.dll")))return false;
        CheckDoorIni(GP(DoorIni));BepVersion(GP(BepCore+"BepInEx.Core.dll"));return true;
    }
    static RuntimeOffer SameRuntime(RuntimeOffer info){info.Message="已安装相同前置，已跳过";return info;}
    IDisposable RuntimeLock(){return new FileStream(GP(".lmm-deploy.lock"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1024,FileOptions.DeleteOnClose);}
    void WriteRuntime(Step s,string tx,bool undo){
        Closed();
        string path=GP(s.Target),tmp=path+".lmm-"+tx+".tmp",h=Fs.Actual(path),expected=undo?s.After:s.Before,to=undo?s.Before:s.After;
        Fs.Safe(tmp);
        if(undo&&Fs.Exists(tmp)){
            Fs.Need(Fs.Actual(tmp)==s.After||Fs.Actual(tmp)==s.Before,"前置暂存文件异常");File.Delete(Fs.Io(tmp));
        }
        if(undo&&h==to)return;
        Fs.Need(h==expected&&!Fs.Exists(tmp),"文件被外部修改，已停止 · "+s.Target);
        if(to==null){
            Fs.Need(expected!=null&&Fs.Actual(path)==expected,"禁止删除未知文件");
            File.Delete(Fs.Io(path));return;
        }
        Directory.CreateDirectory(Fs.Io(Path.GetDirectoryName(path)));
        bool created=false;
        try{
            using(var f=File.OpenRead(Fs.Io(Blob(to))))
            using(var t=new FileStream(Fs.Io(tmp),FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;f.CopyTo(t);t.Flush(true);
            }
            Closed();Fs.Need(Fs.Sha(tmp)==to&&Fs.Actual(path)==expected,"文件校验失败 · "+s.Target);
            if(expected==null)File.Move(Fs.Io(tmp),Fs.Io(path));else File.Replace(Fs.Io(tmp),Fs.Io(path),null);
            Fs.Need(Fs.Actual(path)==to,"写入校验失败");
        }finally{if(created&&Fs.Exists(tmp))File.Delete(Fs.Io(tmp));}
    }
    void MoveHostReceipt(RuntimeJournal tx,bool undo){
        if(tx.MovedOwner==null)return;
        var next=Fs.Json().Deserialize<Receipt>(Fs.Encode(Installed));
        var host=next.Files.Single(r=>IsHostSlot(r.Target));
        Fs.Need(host.Id==tx.MovedOwner&&host.Hash==tx.MovedHash,"迁移宿主与托管记录不符");
        host.Target=undo?Entry:Alt;
        next.NativeSince=DateTime.UtcNow.Ticks;
        ValidReceipt(next);WriteReceipt(next);
    }
    void UndoRuntime(RuntimeJournal tx){
        VerifyRuntime(tx.Before);VerifyRuntime(tx.After);
        Fs.Need(EqName(tx.After.Game,Game)&&Regex.IsMatch(tx.Tx,@"\A[a-f0-9]{32}\z"),"前置恢复目录不一致");
        string receipt=Fs.Encode(LoadRuntime());
        Fs.Need(receipt==Fs.Encode(tx.Before)||receipt==Fs.Encode(tx.After),"前置回执已变化");
        var seen=new HashSet<string>(Fs.Eq);
        if(tx.MovedOwner!=null)Fs.Need(Installed.Files.Any(r=>IsHostSlot(r.Target)&&r.Id==tx.MovedOwner&&r.Hash==tx.MovedHash)&&
            tx.Steps.Any(s=>s.Target==Alt&&s.Before==null&&s.After==tx.MovedHash)&&tx.Steps.Any(s=>s.Target==Entry&&s.Before==tx.MovedHash&&SavedDoor(s.After)),"迁移事务不一致");
        foreach(var s in tx.Steps){
            var a=tx.Before.Files.SingleOrDefault(p=>EqName(p.Target,s.Target));
            var b=tx.After.Files.SingleOrDefault(p=>EqName(p.Target,s.Target));
            if(tx.MovedOwner!=null&&s.Target==Entry)a=new Part{Hash=tx.MovedHash};
            if(tx.MovedOwner!=null&&s.Target==Alt)b=new Part{Hash=tx.MovedHash};
            Fs.Need(seen.Add(s.Target)&&(a!=null||b!=null)&&s.Before==(a==null?b.Original:a.Hash)&&s.After==(b==null?a.Original:b.Hash),"前置事务与回执不符");
            Fs.Need(s.Before==null||Fs.Actual(Blob(s.Before))==s.Before,"原件缺失 · "+s.Target);
            string live=Fs.Actual(GP(s.Target));
            Fs.Need(live==s.Before||live==s.After,"外部改动，暂停恢复 · "+s.Target);
        }
        foreach(var s in tx.Steps.AsEnumerable().Reverse())WriteRuntime(s,tx.Tx,true);
        MoveHostReceipt(tx,true);Fs.Save(FileAt(RuntimeFile),tx.Before);File.Delete(FileAt(RuntimeTx));
    }
}
}
