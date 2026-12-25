using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace Lmm {
public partial class Manager {
    internal const string Alt="winhttp_alt.dll", Visual="VisualPlugins/";
    internal const string Desktop="LimbusCompany_Data/StreamingAssets/Assets/Sound/FMODBuilds/Desktop/";
    // Fixed baseline for these resource versions. Never learn rollback hashes from an incoming ZIP.
    static readonly Dictionary<string,string> Stock=new Dictionary<string,string>(Fs.Eq){
        {"cache/f9195854b4971f0444df6c2bdae8671c/346a72dd98f702439efaf54239adf788/__data","031ada794d79e57e312cb07ab48cdcaf7a964bfef6f29986a153eb4ccb7bd8e7"},
        {"cache/290e162f309dbff916f93be891dd02c2/4469a2cdfcd39773bc49002f74fd843f/__data","409d607a4ce8af9178fe61fe013814c701d02891b508005a6a345641f7599167"},
        {"cache/977b949a63c3203388cc1143c4c226ab/272def915b97e59677d3ae4de6a81b79/__data","075849da9a1b6a53f1f42731422043db02c9b2e803d71f29da13ee2a39b65d9b"},
        {"cache/24b616377313ed6fd7c3c7bf48efb1a8/24c12c6060a8179adfd9320c02c0be56/__data","74b70838dbc7f5cdc4b2407e10b542b93f63709bde34437467d3396e90abf43a"},
        {"cache/f58019fa13dc13b0154b3fb970aa2f3b/9a795d6769ffeb078ea29ee8d9a3b9db/__data","20a13308883e7bf8a6f0b4f12ffec557058f4a132740572a824e239dba02bcf2"},
        {"cache/8a58254572d83d9e21a8458bba0b166f/16937fc73f3d692892eb73654eb70ca5/__data","083938e3c9ced0c284b388f93fb5a0be56cf4c80a55aeb86f0afb7e19f743100"},
        {"cache/7c27469e3044a45077a55c54bf396212/c6be430e9fc57b3d0904219cc00ff845/__data","f12727b63d8607e873685091106d45107bdc47a5d8dbc2e00ef53a441d2c6075"},
        {"cache/56fa6a86fb5194e55948325f410fea8c/3f187b554fb13ec9003785286e7f88d6/__data","933513db7eff6cde6497ffee40acc06ce4a71b19b56cb3e0df756966b4b5d942"},
        {"cache/63e85c1174d2414ed3975b66db6ca35f/d6097fab655f3b4212a26560362caf83/__data","dbe92f1beb4e3da569858a4d11696f8eb0636f8710da11a971c5a4312a0ba36c"},
        {"cache/5bc5c89ac16e3504e1249cfd8d3b7d48/8b3b6bb0968e7545a8ad656b7cb986f8/__data","28294eda7df7ae34f55a4ef8e70530aa4c113bdc90288130f89c90a6065913f9"},
        {"cache/64bd0105e9544bef32ddae650b8bcb26/9c565c81d8f5f10b816c86a6ae3e6b27/__data","f784fe55f7f78c944854b54ee98a42854b1a0226e9c43e50695ebde0a793f480"},
        {"cache/b22c5195f7f7b58f46c31166c0aa8459/637783f68c26029e2d86d40087622a85/__data","414a84af6b495095afc4fe1ebe012d17ac13416bb60e0116a02236a7a671ab11"},
        {"cache/c5a88905e63b22a743f0dd9d36c2e75d/6974d70f55a2d6f1e5d35ddfe11b1d7e/__data","23af3561ab36a368f161bef9c20fc5554f853236c5d9f0d7ec59efd188ae157f"},
        {Desktop+"Voice_Default_S7_3.assets.bank","3ca5760daa5351dab136cb7ed45b56a4a46851c29c622e98b77290ef0b324fd2"},
        {Desktop+"Voice_Default_S7_3.bank","c7aa5f302bf324ac6fadbe6307e27992ef10cefdf3e84204498a71c960d82f6a"},
        {Desktop+"Voice_Default_S7_4.assets.bank","40c366fd5899ba78fb2d0bea37a5dec40f175854085a4363843035b6c24295bd"},
        {Desktop+"Voice_Default_S7_4.bank","23a6f6fa74efe15c41ef9a5d8c1ad1c5e99b4ec448f3064b5f0c04753c92938c"},
        {Desktop+"Voice_Default_0.assets.bank","c354be429ac6f326214d3cdba1dad3d8f3a5a3358306575b610ae795f947b0e6"},
        {Desktop+"Voice_Default_0.bank","aefaa839354a06e83bd6759e37b76d1a1c07eb8cca7a59182738bb9af7431f67"},
        {Desktop+"Voice_Default_S4_3.assets.bank","e876373f172cf495590a91f33431e06da200f86d9bc50ef53c8f131962020223"},
        {Desktop+"Voice_Default_S4_3.bank","103a678d96184553ef0b2444f4e444fecc3042794542ec14149b91cdef9088d6"},
        {Desktop+"Voice_Default_S6_3.assets.bank","43c2e7da5c899ddf1278f84d77b90debd8e4cb660dd886a90cf2664de408c55e"},
        {Desktop+"Voice_Default_S6_3.bank","568322019a49989aa720570d0f7fef15e722de00688a42db1571a18cce867e23"},
        {Desktop+"Voice_Default_S3_4.assets.bank","f3bf3b4641ca66b0bd78d3f23e4f0ecd049c5c651132292951249e8a13c42b65"},
        {Desktop+"Voice_Default_S3_4.bank","01f41e66503a1fa4dcded124a8461f4c7539af952937fb99e58105838b23b24a"},
    };
    internal static bool Baseline(string key,out string digest){
        if(Stock.TryGetValue(key,out digest))return true;
        return key.StartsWith("cache/")&&Vanilla.TryGetValue(key.Substring(6),out digest);
    }
    // On a cache mismatch only a complete UnityFS container can enter the consent flow.
    static bool UnityContainer(string path){
        Fs.Safe(path);
        using(var f=File.OpenRead(Fs.Io(path))){
            if(f.Length<48)return false;
            var header=new byte[256];
            int n=f.Read(header,0,header.Length);
            if(n<32||Encoding.ASCII.GetString(header,0,8)!="UnityFS\0")return false;
            int pos=12;
            for(int k=0;k<2;k++){
                while(pos<n&&header[pos]!=0)pos++;
                if(++pos>=n)return false;
            }
            if(pos+20>n)return false;
            long size=0;
            for(int i=0;i<8;i++)size=(size<<8)|header[pos+i];
            return size==f.Length;
        }
    }
    static bool ValidAsset(Part part){
        string pin;
        if(ReviewedAsset(part)||AltDawn(part.Target,part.Hash,part.Original))return true;
        if(BankTarget(part.Target))return Fs.Digest(part.Original);
        if(Baseline(part.Target,out pin))return pin==part.Original;
        return (part.Paired||part.LocalCache)&&part.Target.StartsWith("cache/")&&CacheKey(part.Target.Substring(6))&&Fs.Digest(part.Original);
    }
    static string VoiceKey(string path){
        string name=Path.GetFileName(path);
        return Regex.Replace(name,@"(?:\.assets)?\.bank\z","",RegexOptions.IgnoreCase);
    }
    static bool BankTarget(string key){
        if(!key.StartsWith(Desktop,StringComparison.Ordinal))return false;
        string file=key.Substring(Desktop.Length),stem=VoiceKey(file);
        return !file.Contains("/")&&stem.Length>0&&stem.Length<230&&Fs.Rel(file)==file&&
            !stem.EndsWith(".assets",StringComparison.OrdinalIgnoreCase)&&
            (file==stem+".bank"||file==stem+".assets.bank");
    }
    // Only the live file or the verified first receipt can identify an original.
    static bool BankHeader(string file){
        using(var stream=File.OpenRead(Fs.Io(file))){
            byte[] header=new byte[12];
            return stream.Read(header,0,12)==12&&BitConverter.ToUInt32(header,0)==0x46464952&&
                BitConverter.ToUInt32(header,8)==0x20564546&&stream.Length==8L+BitConverter.ToUInt32(header,4);
        }
    }
    string BankPin(string key){
        Fs.Need(BankTarget(key),"语音库路径无效");
        var prior=Installed.Files.SingleOrDefault(x=>Fs.Eq.Equals(x.Target,key));
        string actual=Fs.Actual(GP(key));
        if(prior!=null){
            Fs.Need(prior.Hash==actual&&Fs.Digest(prior.Original)&&Fs.Actual(Blob(prior.Original))==prior.Original,"语音库已变化或原件备份缺失 · "+Path.GetFileName(key));
            return prior.Original;
        }
        if(actual!=null){
            if(BankHeader(GP(key)))return actual;
            string backed;
            if(Stock.TryGetValue(key,out backed)&&Fs.Actual(Blob(backed))==backed)return backed;
            throw new InvalidDataException("本机语音库文件不完整 · "+Path.GetFileName(key));
        }
        // Legacy catalogues may be imported offline. Deployment still requires both live originals.
        string known;
        Fs.Need(Stock.TryGetValue(key,out known),"没有找到本机原版语音库 · "+Path.GetFileName(key));
        return known;
    }
    static bool IsVisual(string path){return path.StartsWith(Visual,StringComparison.Ordinal);}
    static bool NativeTarget(string path){
        if(path==Alt||LeiAudio(path)||path==Visual+"lh10512_borders.txt"||path==Visual+"SkillFormSwitch.dll"||path==Visual+"frame.flag")return true;
        var hit=Regex.Match(path,@"\AVisualPlugins/(?<id>[a-z][a-z0-9_-]{0,47})(?<ext>\.dll|\.plugin|/.+)\z");
        if(!hit.Success||!ModuleId(hit.Groups["id"].Value))return false;
        string id=hit.Groups["id"].Value;
        return ModuleTarget(id,path);
    }
    static bool ModuleTarget(string id,string path){
        if(id=="frame")return path==Visual+"frame.flag";
        if(id=="form")return path==Visual+"SkillFormSwitch.dll"||path==Visual+"form.plugin";
        return path==Visual+id+".dll"||path==Visual+id+".plugin"||
            (path.StartsWith(Visual+id+"/",StringComparison.Ordinal)&&Fs.Rel(path)==path&&!UnsafeContent(path)&&!path.EndsWith(".dll",StringComparison.OrdinalIgnoreCase));
    }
    public static bool DirectOn(Mod m,Profile p){return m.IsDirect&&p!=null&&Enabled(m,p).Any(t=>IsVisual(t.Target));}
    static object ModuleRecord(ModuleSpec b){
        return new {b.id,b.version,b.host_abi,b.require_host,b.claims,
            files=b.files==null?null:b.files.Select(f=>new {f.target,f.payload,f.sha256}).ToArray()};
    }
    static string NativeDigest(Mod m){
        var data=m.Parts.Where(f=>NativeTarget(f.Target)).OrderBy(f=>f.Target,StringComparer.Ordinal).Select(f=>f.Target+"="+f.Hash);
        // Reflection order depends on the first JSON document the CLR read.
        // Pin v0.4's declaration order so reopening a library preserves its trust.
        var p=m.Package;
        string manifest=p==null?"":("\n"+Fs.Encode(new {
            p.host_capabilities,p.prior_registered_hosts,
            game_assembly=p.game_assembly==null?null:new {p.game_assembly.sha256,p.game_assembly.size,p.game_assembly.timestamp,p.game_assembly.image_size},
            p.display_name,p.format,p.host_abi,p.host_sha256,plugin=ModuleRecord(p.plugin),
            bundled_plugins=p.bundled_plugins.Select(ModuleRecord).ToArray()
        }));
        return Fs.Hash(Fs.Utf.GetBytes(String.Join("\n",data)+manifest));
    }
    static bool ApprovedNative(Mod m){return m.IsDirect&&!m.Blocked&&m.Approved&&m.Fingerprint==NativeDigest(m);}
    public sealed class NativeFile {
        public string target{get;set;} public string payload{get;set;} public string sha256{get;set;}
    }
    public sealed class ModuleSpec {
        public string id{get;set;} public string version{get;set;} public int host_abi{get;set;}
        public string[] require_host{get;set;} public string[] claims{get;set;}
        public NativeFile[] files{get;set;}
    }
    public sealed class AssemblySpec {
        public string sha256{get;set;} public long size{get;set;} public long timestamp{get;set;} public long image_size{get;set;}
    }
    public sealed class NativePack {
        public string[] host_capabilities{get;set;} public string[] prior_registered_hosts{get;set;}
        public AssemblySpec game_assembly{get;set;}
        public string display_name{get;set;}
        public string format{get;set;} public int host_abi{get;set;} public string host_sha256{get;set;}
        public ModuleSpec plugin{get;set;} public ModuleSpec[] bundled_plugins{get;set;}
    }
    static void NativeParts(Mod m,Dictionary<string,string> files,string key,Dictionary<string,string> paths){
        Fs.Need(new FileInfo(Fs.Io(files[key])).Length<=1048576,"LVH 清单过大");
        var pack=Fs.Load<NativePack>(files[key]);
        Fs.Need(pack!=null&&pack.format=="LimbusVisualHost.Package.v1"&&pack.host_abi==1&&pack.plugin!=null&&
            pack.bundled_plugins!=null&&pack.bundled_plugins.Length<=18&&pack.bundled_plugins.All(t=>t!=null)&&pack.bundled_plugins.Any(t=>t.id==pack.plugin.id&&t.version==pack.plugin.version),"不支持的 LVH 清单或主组件缺失");
        ValidateManifest(pack);m.Package=pack;
        string prefix=key.Substring(0,key.Length-"manifest.json".Length)+"payload/";
        string host;
        if(files.TryGetValue(prefix+"winhttp.dll",out host)){
            Fs.Need(new FileInfo(Fs.Io(host)).Length<=16777216&&Fs.Sha(host)==pack.host_sha256&&ValidHost(host,pack.host_sha256),"LVH 宿主摘要或格式无效");
            Add(m,Alt,host,pack.host_sha256,null,paths,true);
        }
        var seen=new HashSet<string>(Fs.Eq);
        foreach(var mod in pack.bundled_plugins.OrderByDescending(t=>t.id==pack.plugin.id)){
            string id=mod.id;
            Fs.Need(mod.host_abi==1&&ModuleId(id)&&seen.Add(id)
                &&Regex.IsMatch(mod.version,@"\A[0-9][0-9.]{0,24}\z")&&mod.files!=null&&mod.files.Length>0,"LVH 组件 ID、版本或 ABI 无效");
            string dll=Visual+(id=="form"?"SkillFormSwitch":id)+".dll",def=Visual+id+".plugin";
            var option=new Option{Id="lvh-"+id,Name=(id=="form"?"SkillFormSwitch":id=="frame"?"技能边框":id)+" "+mod.version,Group="原版 LVH",
                DefaultOff=id!=pack.plugin.id&&!(id=="frame"&&pack.prior_registered_hosts!=null),
                Description=id==pack.plugin.id?"原包主组件":id=="frame"?"共享技能边框":"附带组件，默认关闭"};
            foreach(var file in mod.files){
                var t=Fs.Rel(file.target);
                Fs.Need(ModuleTarget(id,t)&&!UnsafeContent(t)&&
                    Fs.Digest(file.sha256)&&!Fs.Rel(file.payload).Contains("/"),"LVH 清单越界或缺少摘要 · "+t);
                string src;
                Fs.Need(files.TryGetValue(prefix+file.payload,out src)&&new FileInfo(Fs.Io(src)).Length<=67108864,"LVH 组件缺失或过大 · "+t);
                Add(m,t,src,file.sha256,null,paths,true);
                option.Targets.Add(t);
            }
            if(id!="frame"){
                var code=m.Parts.SingleOrDefault(t=>t.Target==dll);
                var descriptor=m.Parts.SingleOrDefault(t=>t.Target==def);
                Fs.Need(code!=null,"LVH 缺少 DLL · "+id);
                if(descriptor==null){
                    Fs.Need(!files.ContainsKey(prefix+id+".plugin"),"存在未在清单登记的描述文件 · "+id);
                    AddDescriptor(m,id,option,files,prefix+id+".plugin",paths);
                }else Fs.Need(Abi(descriptor.Source,id)==code.Hash,"LVH 描述与 DLL 不匹配 · "+id);
                InspectNative(File.ReadAllBytes(Fs.Io(code.Source)),id=="form"?"SkillFormSwitch_Initialize":"LimbusVisualPlugin_Initialize");
            }
            m.Options.Add(option);
        }
        m.Version=pack.plugin.version;m.Kind="原版 LVH";m.Art="guest";m.Fingerprint=NativeDigest(m);
        m.Note=m.Parts.Any(t=>t.Target==Alt)
            ?"自带原版 LVH 宿主 · 信任后即可直接部署（按插件需求共用宿主）"
            :"包内未附带 LVH 宿主 · 请导入并信任任意一个含原版 LVH 宿主的模组包";
    }
    bool OriginalPack(Mod m,Dictionary<string,string> files,Dictionary<string,string> paths){
        var manifests=files.Keys.Where(k=>Regex.IsMatch(k,@"(?:^|/)_internal/manifest\.json$",RegexOptions.IgnoreCase)||
            (Fs.Eq.Equals(Path.GetFileName(k),"manifest.json")&&files.Keys.Any(v=>v.StartsWith(k.Substring(0,k.Length-13)+"payload/",StringComparison.OrdinalIgnoreCase))&&
            new FileInfo(Fs.Io(files[k])).Length<1048576&&Fs.Small(files[k]).Contains("LimbusVisualHost.Package.v1"))).ToArray();
        var assets=files.Keys.Where(k=>Fs.Eq.Equals(Path.GetFileName(k),"__data")).ToArray();
        var assetPath=new Regex(@"\A(?<dir>.*?/)?Assets/(?<mode>Installation|Uninstallation)/(?<rel>.+)\z",RegexOptions.IgnoreCase);
        bool hasBanks=files.Keys.Any(k=>k.EndsWith(".bank",StringComparison.OrdinalIgnoreCase));
        if(!hasBanks&&manifests.Length==0&&assets.Length==0)return false;
        Fs.Need(manifests.Length<=1,"一个包只能包含一份 LVH 宿主清单");
        if(m.Kind==""){
            m.Kind=assets.Length>0?"Unity":"FMOD";m.Art=assets.Length>0?"cache":"voice";
            m.Note="按部署前实测原件还原";
        }
        if(manifests.Length==1)NativeParts(m,files,manifests.Single(),paths);
        else if(assets.Length>0)PairedPlugins(m,files,paths);
        var skins=new Dictionary<string,Option>(Fs.Eq);
        foreach(var k in assets.OrderBy(x=>x,StringComparer.Ordinal)){
            var match=assetPath.Match(k);
            if(!match.Success){
                Fs.Need(!Has("/"+k,"/Uninstallation/"),"不能单独导入还原文件");
                AddLocalSkin(m,files[k],paths);continue;
            }
            Fs.Need(CacheKey(match.Groups["rel"].Value),"无效的缓存路径 · "+k);
            var dir=match.Groups["dir"].Value;
            string rel=match.Groups["rel"].Value.ToLowerInvariant(),target="cache/"+rel;
            bool install=Fs.Eq.Equals(match.Groups["mode"].Value,"Installation");
            string pair=dir+"Assets/"+(install?"Uninstallation":"Installation")+"/"+rel;
            string original;
            if(install&&!files.ContainsKey(pair)){AddLocalSkin(m,files[k],paths);continue;}
            Fs.Need(files.ContainsKey(pair),"缺少安装文件 · "+k);
            if(!install)continue;
            string paired=Fs.Sha(files[pair]);
            if(Baseline(target,out original)){
                if(paired!=original){
                    Fs.Need(AltDawn(target,Fs.Sha(files[k]),paired),"包内还原文件摘要不符 · "+rel);
                    original=paired;
                }
            }else{
                Fs.Need(UnityContainer(files[pair])&&UnityContainer(files[k]),"新缓存必须包含一对完整的 UnityFS 文件 · "+rel);
                original=paired;
                m.Warnings.Add("新缓存路径仅有原包参考值，部署时须核对现场备份 · "+rel.Substring(0,8));
            }
            string bound=BindCache(rel,original);
            if(bound!=rel){
                string baseline;
                Fs.Need(!Baseline("cache/"+bound,out baseline)||baseline==original,"替代缓存版本与已知基线不符");
                target="cache/"+bound;
                m.Note+=" 已按原件哈希匹配现场版本 "+bound.Substring(0,8)+"。";
            }
            Add(m,target,files[k],null,original,paths);
            m.Parts.Last().Paired=true;
            Option option;
            if(!skins.TryGetValue(dir,out option)){
                string name=dir==""?"皮肤":Path.GetFileName(dir.TrimEnd('/'));
                option=new Option{Id="skin-"+Fs.Hash(Fs.Utf.GetBytes(dir)).Substring(0,12),Name=name,Group="Unity 皮肤"};
                skins.Add(dir,option);m.Options.Add(option);
            }
            if(rel.StartsWith("18032581"))option.Name+=" · 11015 未来辛克莱";
            if(rel.StartsWith("64bd0105")){
                option.Name+=" · 含 static_s1_0";m.Warnings.Add("非映射皮包含 static_s1_0 文本变更，与本组皮肤一起切换");
            }
            option.Targets.Add(target);
        }
        var banks=files.Keys.Where(k=>k.EndsWith(".bank",StringComparison.OrdinalIgnoreCase)).GroupBy(VoiceKey,Fs.Eq);
        foreach(var bank in banks.OrderBy(g=>g.Key,StringComparer.Ordinal)){
            var pairs=bank.GroupBy(Path.GetDirectoryName,Fs.Eq).OrderBy(g=>Regex.IsMatch(Path.GetFileName(g.Key),@"^(单|仅|solo\b|single\b)",RegexOptions.IgnoreCase)?0:1)
                .ThenBy(g=>Path.GetFileName(g.Key).Count(c=>"+＋、&".Contains(c))).ThenBy(g=>g.Key,StringComparer.Ordinal).ToList();
            bool variants=pairs.Count>1;
            string group=variants?"语音版本 · "+bank.Key.Replace("Voice_Default_",""):"FMOD 语音";
            foreach(var pair in pairs){
                Fs.Need(pair.Count()==2&&pair.Any(k=>Path.GetFileName(k)==bank.Key+".bank")&&pair.Any(k=>Path.GetFileName(k)==bank.Key+".assets.bank"),
                    "请把同名主库与 .assets.bank 放在同一文件夹，拖入整个文件夹或 ZIP · "+bank.Key);
                string title=variants?Path.GetFileName(pair.Key):bank.Key;
                Fs.Need(!variants||!String.IsNullOrEmpty(title)&&!m.Options.Any(q=>q.Group==group&&q.Name==title),"重复或缺失语音版本名称");
                var o=new Option{Id="voice-"+(Regex.IsMatch(bank.Key,@"\A[A-Za-z0-9_.-]{1,70}\z")?bank.Key:Fs.Hash(Fs.Utf.GetBytes(bank.Key)).Substring(0,16))+(variants?"-"+Fs.Hash(Fs.Utf.GetBytes(title)).Substring(0,12):""),
                    Name=title,Group=group,Single=variants,Description="主库和录音库一起切换"};
                foreach(var k in pair){
                    string target=Desktop+Path.GetFileName(k),original=BankPin(target);
                    Fs.Need(BankHeader(files[k]),"FMOD 文件头或长度无效 · "+Path.GetFileName(k));
                    Add(m,target,files[k],null,original,paths,true,variants?o.Id:"");o.Targets.Add(target);
                }
                m.Options.Add(o);
            }
            if(variants)m.Options.Add(new Option{Id="voice-"+bank.Key+"-off",Name="保留原版",Group=group,Single=true,Description="此模组不替换这组语音"});
        }
        foreach(var file in files.Where(x=>Has(x.Key,"LCJE")&&x.Key.EndsWith("/文本.json",StringComparison.OrdinalIgnoreCase))){
            if(Fs.Sha(file.Value)==ReviewedIndices)AddTextSpec(m,file.Value,paths,true);
            else m.Warnings.Add("LCJE 索引未经核对，仅供对照，不会部署");
        }
        LabelPaired(m);
        m.Note=m.Note.TrimEnd('。')+"。安装脚本、源码及未声明文件不会部署。";
        return true;
    }
}
}
