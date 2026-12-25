using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Reflection;
namespace Lmm {
public class Bundle {public string version{get;set;}public object text{get;set;}public Asset[] assets{get;set;}public Asset[] plugins{get;set;}}
public class Asset {public string rel{get;set;}public string file{get;set;}public string hash{get;set;}public string old{get;set;}public string @new{get;set;}}
public partial class Manager {
    internal const string Config="BepInEx/config/",Plugins="BepInEx/plugins/",GuestBase="LvbGuest/VisualPlugins/",Approv="LvbGuest/approved.txt";
    static readonly string[] Reserved={"frame","form","skillformswitch","pinky_s3","rodion_mang"};
    static readonly string[] Protected={"lvbshared","lvbrodion","lvbguest","lvb.guest.dll","lvb.shared.dll","lvb.rodion.dll","lvhcore.rodion.dll","lvhcore.dll","winhttp.dll","winhttp_alt.dll","doorstop_config.ini","version.dll","gameassembly.dll"};
    public static readonly string[] Sinners={"李箱","浮士德","堂吉诃德","良秀","默尔索","鸿璐","希斯克利夫","以实玛利","罗佳","辛克莱","奥提斯","格里高尔"};
    internal static readonly Dictionary<string,string> Vanilla=new Dictionary<string,string>(Fs.Eq){
      {"b61432f19be5d5f4d0b5e1cb7c24a73b/b9384d231a7df1916688a05fc699beb7/__data","a438ad05a39715870c28f0840507088ba20b920191921cb6fce0c68369ef35e5"},
      {"35c854dad2d70b12f3e17dca5002b1c3/9f0e7c30e5ed1a58ba58a0aa5a5934f0/__data","716be289a1312293d3be974f1acaa67fade50f91a18c4c51f8eb5a57c82e5baf"},
      {"dc8a18674de826362dcd02a6fa1c2b10/732ddaea30ff8802c59c5f8f4fdad904/__data","cf974ff4f9b7274f6f3d36afe8dc48d212147015307c341ee30642be9d296fd9"},
      {"180325819a1d965e9974b248ebc106fe/757c1e8d255af6d25bb86104b2cfdbb9/__data","85be75ef4edb04ffa28f287fb1642be8426bb7adf6c3e96facf41602b7d38c57"}};
    static bool Has(string v,string s){return v.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0;}
    static bool CacheKey(string s){return Regex.IsMatch(s,@"\A[a-fA-F0-9]{32}/[a-fA-F0-9]{32}/__data\z");}
    internal static string Abi(string file,string id){
        Fs.Need(Regex.IsMatch(id,@"\A[a-z][a-z0-9_-]{0,47}\z")&&new FileInfo(Fs.Io(file)).Length<=127,"LVH ID 或描述文件长度有误");
        var b=File.ReadAllBytes(Fs.Io(file));
        string text=Encoding.ASCII.GetString(b);
        Fs.Need(b.All(x=>x<128)&&Regex.IsMatch(text,@"\ALVHPLUGIN1\n"+Regex.Escape(id)+@"\n[0-9a-f]{64}\n\z"),"LVH 需要无 BOM 的三行 ASCII 和末尾 LF");
        return text.Split('\n')[2];
    }
    static void InspectNative(byte[] b,string entry){
        var image=new NativeImage(b);
        Fs.Need(entry=="SkillFormSwitch_Initialize"?image.Form:image.Generic,"未识别为 x64 LVH ABI-1 模块，缺少有效导出 "+entry);
    }
    static void Inspect(Mod m,string f,bool native){
        Fs.Need(new FileInfo(Fs.Io(f)).Length<=64*1024*1024,"DLL 超过 64 MiB");
        byte[] b=File.ReadAllBytes(Fs.Io(f));
        Fs.Need(b.Length>64&&b[0]==77&&b[1]==90,"DLL 缺少 PE 文件头");
        var text=Encoding.ASCII.GetString(b);
        if(native){
            InspectNative(b,"LimbusVisualPlugin_Initialize");
        }else{
            try{var a=AssemblyName.GetAssemblyName(f);if(m.Version=="")m.Version=a.Version.ToString();}
            catch(BadImageFormatException){m.Blocked=true;m.Warnings.Add("无法确认托管程序集 "+Path.GetFileName(f));}
            var metadata=PluginMetadata.Read(b);
            if(metadata!=null)foreach(var id in metadata.Ids){Fs.Need(!m.Guids.Contains(id,Fs.Eq),"包内插件 GUID 重复 "+id);m.Guids.Add(id);}
        }
        if(Regex.IsMatch(text,"MinHook|MH_CreateHook|MH_EnableHook|DobbyHook|FMOD_Studio_EventInstance_Stop",RegexOptions.IgnoreCase)){
            m.Warnings.Add("检测到原生挂钩或 FMOD Stop 引用，可能与其他插件冲突。请核对来源后决定是否启用 · "+Path.GetFileName(f));
        }else if(Has(text,"fmod"))m.Warnings.Add("检测到 FMOD 引用，需检查声音资源归属");
    }
    static bool UnsafeContent(string file){
        return Regex.IsMatch(file,@"\.(cmd|bat|ps1|psm1|psd1|ps1xml|exe|com|vbs|vbe|lnk|msi|msp|sys|url|scr|js|jse|hta|reg|cpl|inf|pif|wsf|wsh|py|pyw|sh|jar|msix|application|gadget|scf|chm|sct|ahk|vba|msu)\z",RegexOptions.IgnoreCase);
    }
    internal static void ValidateTarget(string target,bool generated){
        if(target.StartsWith("cache/")){Fs.Need(CacheKey(target.Substring(6)),"缓存目标无效");return;}
        Fs.Need(!UnsafeContent(target),"拒绝脚本或可执行文件");
        if(generated&&(target==Approv||TextTarget(target)||NativeTarget(target)||BankTarget(target)))return;
        if(target.StartsWith(Config)){
            string fileName=Fs.Rel(target.Substring(Config.Length));
            Fs.Need(Regex.IsMatch(fileName,@"\.(cfg|json|ini|toml|xml|yaml|yml|txt)\z",RegexOptions.IgnoreCase)&&!fileName.Split('/').Any(n=>Fs.Eq.Equals(n,"BepInEx.cfg")),"拒绝全局或未知配置");
            return;
        }
        string part=Fs.Rel(target);
        Fs.Need(part.StartsWith(Plugins)||part.StartsWith(GuestBase),"不允许的部署根路径");
        string file=part.Substring(part.StartsWith(Plugins)?Plugins.Length:GuestBase.Length);
        Fs.Need(!file.Split('/').Any(s=>Protected.Contains(s,Fs.Eq)),"包内包含保留的加载器文件");
        if(target.StartsWith(GuestBase)){
            var id=Regex.Split(file,@"[./]")[0];
            Fs.Need(!Reserved.Contains(id,Fs.Eq)&&Regex.IsMatch(file,@"^[a-z][a-z0-9_-]{0,47}(\.plugin|\.dll|/[^:]+)$"),"受保护的 LVH 模块");
        }
    }
    public string Blob(string h){Fs.Need(Fs.Digest(h),"无效的内容摘要");return FileAt("objects/"+h.Substring(0,2)+"/"+h);}
    internal static string DetectCover(string folder,IEnumerable<string> relPaths){
        if(String.IsNullOrEmpty(folder)||relPaths==null)return "";
        string best="";int bestTier=99;int bestDepth=999;long bestSize=-1;
        foreach(var raw in relPaths){
            if(String.IsNullOrEmpty(raw))continue;
            string rel=raw.Replace('\\','/');
            string ext=Path.GetExtension(rel);
            if(!Regex.IsMatch(ext,@"^\.(png|jpg|jpeg|webp)$",RegexOptions.IgnoreCase))continue;
            string lo="/"+rel.ToLowerInvariant();
            if(lo.Contains("/spine/")||lo.Contains("/spine_")||lo.Contains("skeleton")||lo.Contains("atlas")||lo.Contains("spritesheet")||lo.Contains("effect")||lo.Contains("particle")||lo.Contains("shadow")||lo.Contains("mask"))continue;
            long len;
            try{
                string full=Fs.Io(Fs.At(folder,rel));
                var fi=new FileInfo(full);
                if(!fi.Exists)continue;
                len=fi.Length;
            }catch{continue;}
            if(len<1024||len>8388608)continue;
            string stem=Path.GetFileNameWithoutExtension(rel).ToLowerInvariant();
            int tier=2;
            if(Regex.IsMatch(stem,@"^(icon|cover|preview|thumb|thumbnail|portrait|banner|logo|default)([_\-. ]|$)"))tier=0;
            else if(lo.Contains("/hd/")||lo.Contains("/portrait/")||lo.Contains("/profile/")||lo.Contains("/standing/")||lo.Contains("/illust/"))tier=1;
            else if(len>4194304)continue;
            int depth=rel.Count(c=>c=='/');
            long scoreSize=Math.Min(len,2097152);
            bool better=best==""||tier<bestTier||
                (tier==bestTier&&depth<bestDepth)||
                (tier==bestTier&&depth==bestDepth&&scoreSize>bestSize)||
                (tier==bestTier&&depth==bestDepth&&scoreSize==bestSize&&String.Compare(rel,best,StringComparison.OrdinalIgnoreCase)<0);
            if(better){best=rel;bestTier=tier;bestDepth=depth;bestSize=scoreSize;}
        }
        return best;
    }
    string Keep(string f,string hash){
        var dst=Blob(hash);Directory.CreateDirectory(Fs.Io(Path.GetDirectoryName(dst)));
        if(!File.Exists(Fs.Io(dst))){
            var tmp=dst+"."+Guid.NewGuid().ToString("N");
            try{File.Copy(Fs.Io(f),Fs.Io(tmp));Fs.Need(Fs.Sha(tmp)==hash,"入库前文件已变化");File.Move(Fs.Io(tmp),Fs.Io(dst));}
            finally{if(File.Exists(Fs.Io(tmp)))File.Delete(Fs.Io(tmp));}
        }
        Fs.Need(Fs.Sha(dst)==hash,"仓库内容受损 "+hash.Substring(0,8));return hash;
    }
    static void Add(Mod m,string target,string path,string expected,string orig,Dictionary<string,string> paths,bool original=false,string variant=""){
        ValidateTarget(target,original);Fs.Need(!m.Parts.Any(x=>Fs.Eq.Equals(x.Target,target)&&(variant==""||!target.StartsWith(Desktop)||String.IsNullOrEmpty(x.Variant)||x.Variant==variant)),"重复目标 "+target);
        string h=Fs.Sha(path);Fs.Need(expected==null||Fs.Eq.Equals(h,expected),"包内文件哈希不符 "+target);
        if(!original&&target.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)){
            Inspect(m,path,target.StartsWith(GuestBase));
        }
        m.Parts.Add(new Part{Variant=variant,Target=target,Hash=h,Original=orig,Source=path,Size=new FileInfo(Fs.Io(path)).Length});paths[h]=path;
        if(target.StartsWith("cache/"))m.Claims.Add(target);
    }
    static string Stem(string name){
        string s=Regex.Replace(name,@"[^\w.-]+","-").Trim('-','.');
        Fs.Need(s.Length>0,"包名为空");return s.Substring(0,Math.Min(48,s.Length));
    }
    static bool Voice(string p){return Regex.IsMatch(p,@"\.(wav|mp3|ogg|flac)$",RegexOptions.IgnoreCase);}
    void Parse(Mod m,string folder,Dictionary<string,string> paths){
        var files=Fs.Walk(folder).ToDictionary(p=>Fs.Rel(p.Substring(folder.Length+1)),p=>p,Fs.Eq);
        Fs.Need(files.Count>0&&files.Count<=6000&&files.Values.Sum(p=>new FileInfo(Fs.Io(p)).Length)<=2147483648L,"包为空或过大");
        foreach(var key in files.Keys.Where(k=>Has("/"+k,"/_internal/source/")).ToArray())files.Remove(key);
        var meta=files.Where(k=>Fs.Eq.Equals(Path.GetFileName(k.Key),"lmm.json")).ToList();
        Fs.Need(meta.Count<=1,"一个包只能包含一份 lmm.json");
        if(meta.Count>0){var entry=meta.Single();files.Remove(entry.Key);m.Digest=Fs.Sha(entry.Value);var info=Meta(entry.Value);if(!String.IsNullOrEmpty(info.Cover)){var image=Fs.Rel(Path.GetDirectoryName(entry.Key)==""?info.Cover:Path.Combine(Path.GetDirectoryName(entry.Key),info.Cover));Fs.Need(Regex.IsMatch(image,@"\.(jpg|png)$",RegexOptions.IgnoreCase)&&files.ContainsKey(image)&&new FileInfo(Fs.Io(files[image])).Length<8388608,"封面须为本地 PNG/JPG");m.Cover=image;files.Remove(image);}}
        Fs.Need(files.Count>0,"模组无文件");
        var changes=files.Keys.Where(k=>Fs.Eq.Equals(k,"changes.json")||k.EndsWith("/changes.json",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(changes.Length==1){
            var bundle=Fs.Load<Bundle>(files[changes[0]]);
            Fs.Need(bundle.text==null&&bundle.assets!=null&&bundle.plugins!=null,"不支持直接修改汉化表的安装包");
            string prefix=changes[0].Substring(0,changes[0].Length-12)+"data/";
            bool cs=bundle.plugins.Any(x=>Fs.Eq.Equals(x.file,"CertainSinclairVoice.dll"));
            Fs.Need(cs||bundle.plugins.Any(x=>Fs.Eq.Equals(x.file,"BariVoice.dll")),"未知 changes.json 包格式");
            m.Kind="BepInEx";m.Name=cs?"某个辛克莱":"白月骑士 · 巴里";m.Folder=cs?"CertainSinclair":"Bari10414";m.Version=bundle.version??(cs?"":"2.4");
            m.Art=cs?"sin":"bari";
            foreach(var a in bundle.assets){
                var rel=Fs.Rel(a.rel);string official;
                Fs.Need(CacheKey(rel)&&Vanilla.TryGetValue(rel,out official)&&Fs.Eq.Equals(official,a.old),"未受信的原版缓存摘要");
                Add(m,"cache/"+rel,files[prefix+Fs.Rel(a.file)],a.@new,a.old.ToLowerInvariant(),paths);
            }
            foreach(var a in bundle.plugins){
                string rel=Fs.Rel(a.file);Add(m,Plugins+m.Folder+"/"+(!cs&&Voice(rel)?"Voice/":"")+rel,files[prefix+rel],a.hash,null,paths);
            }
            m.Note="按 changes.json 逐项校验。前置单独管理，不运行安装脚本。";
            ParseComponents(m,files,paths,true);return;
        }
        var purple=files.Keys.FirstOrDefault(k=>k.EndsWith("manifest.json",StringComparison.OrdinalIgnoreCase)&&files.ContainsKey(k.Substring(0,k.Length-13)+"Assets/PurpleTear10415/PurpleTearBattle.dll"));
        if(purple!=null){
            var spec=ReadMap(files[purple]);
            Fs.Need(Get(spec,"name")=="PurpleTear10415"&&spec.ContainsKey("files"),"紫泪清单不完整");
            var map=spec["files"] as Dictionary<string,object>;
            string prefix=purple.Substring(0,purple.Length-13)+"Assets/PurpleTear10415/";
            Fs.Need(map!=null&&map.ContainsKey("PurpleTearBattle.dll")&&map.ContainsKey("PurpleTearMusic.dll"),"紫泪插件记录缺失");
            m.Name="紫泪 · 堇紫泪滴";m.Folder="PurpleTear10415";m.Art="tear";m.Kind="BepInEx";m.Version=Get(spec,"version");
            foreach(var file in map){
                string rel=Fs.Rel(file.Key);Add(m,Plugins+m.Folder+"/"+rel,files[prefix+rel],Convert.ToString(file.Value),null,paths);
            }
            m.Note="已校验紫泪清单，仅部署插件资产";ParseComponents(m,files,paths,true);return;
        }
        ParseComponents(m,files,paths,CommunityPack(m,files,paths));
    }
    void ParseComponents(Mod m,Dictionary<string,string> files,Dictionary<string,string> paths,bool specialized){
        // Keep recognizers disjoint. Never let a plugin root consume other resource types.
        if(specialized){
            var consumed=new HashSet<string>(m.Parts.Select(p=>p.Source),Fs.Eq);
            foreach(var key in files.Keys.Where(k=>consumed.Contains(files[k])).ToArray())files.Remove(key);
        }
        var managed=files.Where(e=>Has("/"+e.Key,"/BepInEx/plugins/")||Has("/"+e.Key,"/BepInEx/config/")).ToDictionary(e=>e.Key,e=>e.Value,Fs.Eq);
        foreach(string k in managed.Keys)files.Remove(k);
        bool text=ImportText(m,files,paths);
        if(!specialized&&LooseSkin(m,files,paths)){
            if(m.Blocked||managed.Count==0)return;
        }else OriginalPack(m,files,paths);
        if(m.Kind==""&&text){m.Kind="汉化";m.Art="cache";m.Note="仅按 ID 和字段合并文字。";}
        bool mixed=m.Parts.Count>0||managed.Count>0;
        var available=files.Where(e=>!Has("/"+e.Key,"/_internal/")&&!m.Parts.Any(p=>Fs.Eq.Equals(p.Source,e.Value)))
            .ToDictionary(e=>e.Key,e=>e.Value,Fs.Eq);
        if(m.Package!=null||specialized){
            foreach(string key in available.Keys.Where(k=>!Has("/"+k,"/VisualPlugins/")&&!Has("/"+k,"/Assets/Installation/")).ToArray())available.Remove(key);
        }
        if(mixed){
            foreach(string key in available.Keys.Where(k=>k.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)&&
                !Has("/"+k,"/VisualPlugins/")&&!Has("/"+k,"/Plugins/")).ToArray()){
                var path=available[key];
                if(new FileInfo(Fs.Io(path)).Length>67108864)continue;
                var image=new NativeImage(File.ReadAllBytes(Fs.Io(path)));
                if(image.Generic||image.Form||image.IsHost)continue;
                if(PluginMetadata.Read(File.ReadAllBytes(Fs.Io(path)))!=null){
                    managed.Add(Plugins+Stem(m.Name)+"/"+Path.GetFileName(key),path);available.Remove(key);
                }
            }
        }
        string originalName=m.Name;
        bool direct=LooseNative(m,available,paths,mixed);
        if(direct&&mixed)m.Name=originalName;
        if(managed.Count>0){
            int oldIds=m.Guids.Count;
            bool hasDll=false;
            foreach(var e in managed){
                string prefix=Has("/"+e.Key,"/BepInEx/plugins/")?Plugins:Config;
                string rel=Fs.Rel(e.Key.Substring(e.Key.IndexOf(prefix,StringComparison.OrdinalIgnoreCase)+prefix.Length));
                if(prefix==Plugins&&rel.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))hasDll=true;
                Add(m,prefix+rel,e.Value,null,null,paths);
            }
            if(hasDll&&oldIds==m.Guids.Count){m.Blocked=true;m.Warnings.Add("未识别 BepInPlugin 声明，禁止自动部署");}
            if(!m.IsDirect)m.Kind=hasDll||m.Guids.Count>0||m.Parts.Any(p=>p.Target.StartsWith(Config))?"BepInEx":"语音";
            if(!hasDll&&m.Guids.Count==0&&!managed.Keys.Any(Voice)&&!m.Parts.Any(p=>p.Target.StartsWith(Config)))throw new InvalidDataException("未找到可用插件");
        }
        if(m.IsDirect)m.Fingerprint=NativeDigest(m);
        if(mixed||direct||text||specialized)return;
        var defs=files.Keys.Where(x=>x.EndsWith(".plugin",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(defs.Length>0){
            Fs.Need(defs.Length==1,"请逐个导入 LVH 插件");
            var key=defs.Single();var id=Path.GetFileNameWithoutExtension(key);
            m.Kind="LVH";m.NativeId=id;m.Name=id;m.Art="guest";
            if(Reserved.Contains(id,Fs.Eq)){m.Blocked=true;m.Note="已委派给 "+(id=="rodion_mang"?"Lvb.Rodion":"Lvb.Shared");m.Warnings.Add(m.Note+"，禁止双开");return;}
            string hash=Abi(files[key],id),prefix=key.Substring(0,key.Length-id.Length-7);
            m.Fingerprint=hash;
            Add(m,GuestBase+id+".dll",files[prefix+id+".dll"],hash,null,paths);
            Add(m,GuestBase+id+".plugin",files[key],null,null,paths);
            foreach(string k in files.Keys.Where(x=>x.StartsWith(prefix+id+"/",StringComparison.OrdinalIgnoreCase))){
                Fs.Need(!k.EndsWith(".dll",StringComparison.OrdinalIgnoreCase),"不允许原生附带 DLL");Add(m,GuestBase+k.Substring(prefix.Length),files[k],null,null,paths);
            }
            m.Note="ABI-1 · 启用前请核实原生模块来源";return;
        }
        Fs.Need(!files.Keys.Any(k=>Fs.Eq.Equals(Path.GetFileName(k),"__data")),"缺少成对还原文件，请逐个导入独立的 __data");
        string top="";
        var selected=files.Keys.ToList();
        while(selected.All(k=>k.Substring(top.Length).Contains("/"))&&selected.Select(k=>k.Substring(top.Length).Split('/')[0]).Distinct(Fs.Eq).Count()==1){
            var seg=selected[0].Substring(top.Length).Split('/')[0];if(Fs.Eq.Equals(seg,"Voice"))break;
            if(selected.Any(k=>k.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)))m.Folder=seg;
            top+=seg+"/";
        }
        bool dll=selected.Any(k=>k.EndsWith(".dll",StringComparison.OrdinalIgnoreCase));
        Fs.Need(dll||selected.Any(Voice),"未找到插件、语音或 Unity 资源");
        m.Kind=dll?"BepInEx":"语音";
        if(!dll)m.Art="voice";
        if(m.Folder=="")m.Folder=Stem(m.Name);
        if(!dll){
            var voiceConfig=files.Keys.FirstOrDefault(k=>Path.GetFileName(k)=="lmm-voice.json");
            if(voiceConfig==null){m.Blocked=true;m.Warnings.Add("请单独拖入音频文件并选择替换目标，或用 lmm-voice.json 指明插件目录");}
            else{
                m.Folder=Fs.Rel(Fs.Load<Dictionary<string,string>>(files[voiceConfig])["target"]);
                Fs.Need(!m.Folder.Contains("/"),"语音目标只能是插件目录名");
            }
        }
        foreach(var k in selected){
            string rel=Fs.Rel(k.Substring(top.Length));
            if(!dll&&!Voice(k)&&!Regex.IsMatch(rel,@"(^|/)(mapping|manifest)\.json$"))continue;
            if(!dll&&!Has("/"+rel,"/Voice/"))rel="Voice/"+rel;
            Add(m,Plugins+m.Folder+"/"+rel,files[k],null,null,paths);
        }
        if(dll && m.Guids.Count==0){m.Blocked=true;m.Warnings.Add("未识别 BepInPlugin 声明，禁止自动部署");}
        if(m.Guids.Count>0)m.Note="已识别 "+m.Guids.Count+" 个插件标识";
    }
    static void Unpack(string input,string temp){
        long bytes=0;
        using(var z=ZipFile.Open(input,ZipArchiveMode.Read,ZipNames)){
            Fs.Need(z.Entries.Count<=6000,"压缩包条目过多");
            foreach(var entry in z.Entries){
                int kind=(entry.ExternalAttributes>>16)&0xf000;
                Fs.Need((kind==0||kind==0x4000||kind==0x8000)&&(entry.ExternalAttributes&(int)FileAttributes.ReparsePoint)==0,
                    "ZIP 含链接或特殊文件，请只导入普通文件。");
                var name=entry.FullName.Replace('\\','/');Fs.Need(!name.Contains('\ufffd'),"ZIP 文件名编码无效");if(name.EndsWith("/")){Fs.Rel(name.TrimEnd('/'));continue;}
                var path=Fs.At(temp,name);
                Fs.Need(entry.Length<=1073741824&&(bytes+=entry.Length)<=2147483648L,"压缩包过大");
                Directory.CreateDirectory(Fs.Io(Path.GetDirectoryName(path)));
                using(var to=File.Open(Fs.Io(path),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var from=entry.Open()){
                    var buf=new byte[81920];int n;
                    while((n=from.Read(buf,0,buf.Length))>0){Fs.Need(to.Position+n<=entry.Length,"解压大小不符");to.Write(buf,0,n);}
                    Fs.Need(to.Length==entry.Length,"压缩条目不完整");
                }
            }
        }
    }
    public Mod Import(string input){return Import(input,null,false);}
    public Mod InspectPackage(string input){return Import(input,null,true);}
    public Mod Update(string input,string id){return Import(input,id,false);}
    // New desktop drops are registered in one pass. Stop before publishing if the
    // player needs to choose between versions. CLI imports retain their old defaults.
    public Mod AddFromDrop(string input){return Import(input,null,false,true);}
    public Mod FinishDrop(string input,string replace,string reviewedDigest){
        Fs.Need(!String.IsNullOrEmpty(reviewedDigest),"缺少待更新版本信息");
        return Import(input,replace,false,false,reviewedDigest);
    }
    Mod Import(string input,string replace,bool dry,bool drop=false,string reviewedDigest=null){
        using(Lock()){
            input=Fs.Full(input);Fs.Safe(input);
            Fs.Need(!Fs.Under(Home,input)&&!Fs.Eq.Equals(input,Home)&&!Fs.Under(input,Home),"不可重复导入仓库内部路径");
            string folder=input,temp=null,scratch=null;var m=new Mod{Origin=input,Name=Directory.Exists(input)?Path.GetFileName(input):Path.GetFileNameWithoutExtension(input)};
            var paths=new Dictionary<string,string>();
            try{
                if(!Directory.Exists(input)){
                    temp=FileAt("i/"+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(Fs.Io(temp));
                    folder=temp;
                    if(Fs.Eq.Equals(Path.GetExtension(input),".zip"))Unpack(input,temp);
                    else if(new[]{".rar",".7z",".tar"}.Contains(Path.GetExtension(input),Fs.Eq))ExtractTar(input,temp);
                    else if(Fs.Eq.Equals(Path.GetExtension(input),".plugin")){
                        var dll=Path.ChangeExtension(input,".dll");Fs.Safe(dll);
                        File.Copy(input,Fs.At(temp,Path.GetFileName(input)));File.Copy(dll,Fs.At(temp,Path.GetFileName(dll)));
                     }else if(Fs.Eq.Equals(Path.GetExtension(input),".dll")){
                        File.Copy(input,Fs.At(temp,Path.GetFileName(input)));
                        var descriptor=Fs.Eq.Equals(Path.GetFileName(input),"SkillFormSwitch.dll")?
                            Path.Combine(Path.GetDirectoryName(input),"form.plugin"):Path.ChangeExtension(input,".plugin");
                        if(File.Exists(descriptor)){
                            Fs.Safe(descriptor);
                            Fs.Need(new FileInfo(descriptor).Length<=127,"LVH 描述文件过长");
                            File.Copy(descriptor,Fs.At(temp,Path.GetFileName(descriptor)));
                        }
                    }else if(Path.GetFileName(input)=="__data"){
                        Fs.Need(!Has(input.Replace('\\','/'),"/Uninstallation/"),"请选择安装用的 __data，不要导入还原文件");
                        string asset=Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(input)))+"/"+Path.GetFileName(Path.GetDirectoryName(input))+"/__data";
                        var to=Fs.At(temp,CacheKey(asset)?asset:"__data");Directory.CreateDirectory(Fs.Io(Path.GetDirectoryName(to)));File.Copy(Fs.Io(input),Fs.Io(to));
                    }else File.Copy(input,Fs.At(temp,Path.GetFileName(input)));
                }
                var prepared=CompleteVoiceInput(folder,ref scratch,out m.RestoredEffects);
                m.BorrowedMain=prepared!=folder;folder=prepared;
                Parse(m,folder,paths);
                bool supplement;SplitTag split;
                var partner=JoinSplit(ref m,ref folder,paths,ref scratch,replace,out supplement,out split);
                if(supplement)replace=partner.Id;
                Fs.Need(m.Parts.Count!=0||m.Blocked,"无可部署文件");
                m.Warnings=m.Warnings.Distinct().ToList();
                PopulateNativeModules(m,p=>p.Source);
                if(m.Kind=="FMOD"){m.Sinner=VoiceSinners(m,p=>p.Source);m.VoiceIndexed=true;}
                else if(String.IsNullOrEmpty(m.Sinner))m.Sinner=DetectSinners(m,p=>p.Source);
                if(m.Parts.Any(p=>p.LocalCache)&&m.Name.StartsWith("独立皮肤 · ")&&!String.IsNullOrEmpty(m.Sinner))m.Name=m.Sinner+" · "+m.Name;
                m.Count=m.Parts.Count;m.Bytes=m.Parts.GroupBy(x=>x.Generated?x.Target:x.Source,Fs.Eq).Sum(g=>g.First().Size);
                m.Id=Fs.Hash(Fs.Utf.GetBytes(m.Kind+"|"+m.NativeId+"|"+m.Fingerprint+"|"+String.Join("|",m.Parts.OrderBy(x=>x.Target,StringComparer.Ordinal).Select(x=>(x.LocalCache?"local:":"")+(String.IsNullOrEmpty(x.Variant)?"":x.Variant+":")+x.Target+":"+x.Hash)))).Substring(0,16);
                Recognize(m,folder);
                DescribeSplit(m,split);
                if(String.IsNullOrEmpty(m.Cover)&&Directory.Exists(Fs.Io(folder))){
                    try{m.Cover=DetectCover(folder,Fs.Walk(folder).Select(f=>Fs.Rel(f.Substring(folder.Length+1))));}catch{}
                }
                foreach(var part in m.Parts.Where(x=>!x.Generated))part.Source=Fs.Rel(part.Source.Substring(folder.Length+1));
                Fs.Need(reviewedDigest==null||reviewedDigest==m.Digest,"确认期间文件发生变化，请重新添加");
                if(dry||drop&&!supplement&&Db.Items.Any(x=>(x.Kind==m.Kind&&x.Digest==m.Digest)||(!x.Adopted&&SameFamily(x,m))))return m;
                var previous=Db.Items.FirstOrDefault(x=>x.Digest==m.Digest&&x.Kind==m.Kind);if(previous!=null){Fs.Need(replace==null||replace==previous.Id,"该版本已经在库中");return previous;}
                Fs.Need(partner==null||replace!=null,"分包版本已有变化，请选择原位更新");
                foreach(var kv in paths)Keep(kv.Value,kv.Key);
                KeepGenerated(m);
                return Register(m,folder,replace,drop&&replace==null&&!m.Blocked&&!m.IsDirect&&!m.IsGuest&&!m.WarnHook,partner);
            }finally{
                if(scratch!=null&&Directory.Exists(Fs.Io(scratch))&&Fs.Under(scratch,Home)){Fs.Safe(scratch);Fs.DeleteTree(scratch);}
                if(temp!=null&&Directory.Exists(Fs.Io(temp))&&Fs.Under(temp,Home)){Fs.Safe(temp);Fs.DeleteTree(temp);}
            }
        }
    }
}
}

