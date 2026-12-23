using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lmm {
public partial class Manager {
    // These archives don't have Installation/Uninstallation pairs. Bind the reviewed
    // payload to its exact destination. Never run or parse installer commands.
    const string IndexKey="4c3cc603588063c796d9dc13b598511d/6e30b1eb614737919ac415e11f4c4861/__data";
    const string IndexStock="faee33e4a3e60f171401d2f62bdce4d9c26a3c7af6d4789f24ef60688812ab16";
    const string IndexActor="6a7ba4b9cc4818d218e83d2649cc9ef604927ae419745471a112d0341185b46d";
    const string IndexV2="ae8b0e9d1f345ea381bb509ed65352082db87339e4f51597ff92e0e3209003c8";
    const string StageKey="1ae9c255e299c66a528194dd2bba06af/cb58356f60b279910710c256187b30ba/__data";
    const string LeiKey="7c27469e3044a45077a55c54bf396212/c6be430e9fc57b3d0904219cc00ff845/__data";
    const string LeiSkin="102f60a91835f487b9de4f104e86e49804ac3ed6505340ebea1b0e9146ec999c";
    const string DawnKey="8a58254572d83d9e21a8458bba0b166f/16937fc73f3d692892eb73654eb70ca5/__data";
    const string DawnSkin="a7578706e07efd30de796ada7f7afe40ef8e6c6fdcdf5e34cea20e483f2e0180";
    const string DawnStock="cbf81f7b90872d0c98718a9b3f6fb4cc24f8d3a87abd5b1eaee880f1f204950d";
    const string FatherSkin="4aff6821c2396b73bd8cce5acbb61bc7d39342336cc17bb78f6822d302e5eeb9";
    const string VespaSkin="4b04b95b1f98205aa7dad9e541f59cd558c4a6c407491d71a97a97184c342b06";
    const string CoreK15="5062de1545a611e89435ea7bb35a0e76760f29a46ffb98af7240d4ecba0c7bf8";
    static readonly string[] K15Known={
        "8aa0cb3c1beb5793062daa3158f572ca31aa8dc31e71945d8a056ed15171ff4b",
        "39b256cbb6740ee5793608ec09ed0d3fb011f905d506d36e70146e06bfcd9d21",
        "0946f08f4073c7f46fa57dad6d18c70663a65c535fdab4949a9d4894785a3a2b",
        "9f1a01120fa145c421f58f0a7d7cb2a88f3097d11f3ab17dd3f3dfd78508fd8d",
        "9a4650cb0e7ff6431ad3d3d5ec3529b91a30c7b64cb38a7c73e6031c71006aaa",
        "94d037cca36aba8525fa26e830ce29501917e240ff15ce4b451cbc4a7d9e1634",
        "267e31fbfafe7db4e08ebc8bd25e1307db8c6d424a05c5b1590bff5aadbb836c",
        "7bdad15c613970d72fc63e9945f0958112d9ea1f28925509c36b7fd51216934d",
        "f7e44cc74d74aefb1928d30e80a77d5b7b26134cd971464b88a1fbe3994df3a4",
        "f7739236128cc859d0c894ab675f927d6cdc91f9056a78ab06cd621eece08ab1",
        "a8277bbec629a331c493a0026ac1d3e5680d0b76b62826ca90abf3cb3892005f",
        "6502914b8dfd947bf418c3f662dad2f9ee104500b1df11aaad3572d5f1bcc1a7",
        "06dc6afbf82345469d38461fb29b6545697d1453ba57b25ff33495308917ed1b",
        "990218c8ffa45d8f17774742858001c61caf249c188604d59ee72aa5f7e89c99",
        "a5c78c7504fd3eb8c5d6233638e55848b2d04804532da3127c15a9e0cf252e48",
        "af6e7833fbe1842674c015d9c2cc6e10a46dbb49012972e5113cf1218cc14b70",
        "be1839fe79bf9501748db58a9f291997b15b6f5ab336aeb0840f8cca47317a06"
    };
    static readonly string[][] Kilius={
        new[]{"K15.bin","战斗外观","1189a7095a52d042323676f77870f80c/1fd37c6fb45119b59a5aaefc89556db3/__data",CoreK15,"8aa0cb3c1beb5793062daa3158f572ca31aa8dc31e71945d8a056ed15171ff4b"},
        new[]{"__data","技能图标","f8762cd0054b714ba7cca486bdc3216d/2f50d942dcf2163f8d9c1d47f74612bf/__data","4080e442190e2f177017f929a519bd45b9f4942b72dce98f56db470729559078","2b559d86d7864d508cf8613cfc5e23e23fd7fb0d373926f281b76a72956c9770"},
        new[]{"K14Icons.bin","状态图标","838c5df35639f217258fa5a4a61bcf95/5b21c84b3b2f7b4b801e6fdf1d87743b/__data","5d0f2713a2920c5c141f31ea3354cdc51c374ed1f349860a506f69e3b8c50280","2aaeec1cce4f8eef2e8dc32cc322603bde4e03fa9b6f01da8ffb867391c9e057"},
        new[]{"K15Heart.bin","猩红凝视","cbb52e5d616aa0eda0fbd18961fee373/7cc6b1d40f96fd31373838b899493a38/__data","ea04774cf5d1336f850e08f7869c0766898762a5f0cb2832ee5dadf8e420a3ed","905480cbe8af98595e07914656927f32453a5cf4c218623110e03ce376549243"},
        new[]{"K15Thumb.bin","卡面与头像","66e4bcb44068aa6b6313663e967e9eb9/78506aaa8403888e838b60b30271f0a4/__data","e78aed213e94968c499990e80fc25514422ae70827d22930c54915706768415c","34c0a9e5b7a3596bfc5499d60ebeb43ada905e6d448c1e6e8dec99caa6fee1d3"}
    };
    static bool AltDawn(string target,string install,string reference){
        return target=="cache/"+DawnKey&&install==DawnSkin&&reference==DawnStock;
    }
    static bool SameCacheFamily(string target,string key){
        return target.StartsWith("cache/"+key.Substring(0,33),StringComparison.OrdinalIgnoreCase)&&CacheKey(target.Substring(6));
    }
    static bool ReviewedAsset(Part p){
        if(!p.Target.StartsWith("cache/"))return false;
        return (p.Hash==IndexActor&&p.Original==IndexStock&&SameCacheFamily(p.Target,IndexKey))||
            Kilius.Any(row=>row[3]==p.Hash&&row[4]==p.Original&&SameCacheFamily(p.Target,row[2]));
    }
    // Only match an alternate version directory when it is unambiguous and
    // its original bytes agree. The actual bound key is saved in the receipt.
    string[] CacheVersions(string key){
        if(String.IsNullOrWhiteSpace(Cache)||!Directory.Exists(Cache))return new string[0];
        string root=key.Substring(0,32),folder=Fs.At(Cache,root);
        if(!Directory.Exists(folder))return new string[0];
        Fs.Safe(folder);
        var versions=new List<string>();
        foreach(string dir in Directory.GetDirectories(Fs.Io(folder))){
            string rel=root+"/"+Path.GetFileName(dir)+"/__data";
            if(!CacheKey(rel))continue;
            Fs.Safe(dir);
            if(File.Exists(Fs.At(Cache,rel)))versions.Add(rel);
        }
        return versions.ToArray();
    }
    string BindCache(string rel,string reference,params string[] accepted){
        var versions=CacheVersions(rel);
        if(versions.Length!=1||Fs.Eq.Equals(versions[0],rel))return rel;
        string h=Fs.Actual(Fs.At(Cache,versions[0]));
        if(h==reference||accepted.Contains(h,Fs.Eq))return versions[0];
        var rec=Installed.Files.FirstOrDefault(r=>r.Target=="cache/"+versions[0]&&r.Hash==h);
        return rec!=null&&(rec.Original==reference||accepted.Contains(rec.Original,Fs.Eq))?versions[0]:rel;
    }
    static string FindRoot(Dictionary<string,string> fs,string suffix){
        var matches=fs.Keys.Where(k=>Fs.Eq.Equals(k,suffix)||k.EndsWith("/"+suffix,StringComparison.OrdinalIgnoreCase)).ToArray();
        Fs.Need(matches.Length<=1,"存在重复包目录 · "+suffix);
        return matches.Length==0?null:matches[0].Substring(0,matches[0].Length-suffix.Length);
    }
    static string FileOf(Dictionary<string,string> files,string key){
        string path;
        Fs.Need(files.TryGetValue(key,out path),"缺少原包文件 · "+key);
        return path;
    }
    static Option Component(Mod m,string id,string name,string group,string desc="",bool off=false){
        var o=new Option{Id=id,Name=name,Group=group,Description=desc,DefaultOff=off};
        m.Options.Add(o);return o;
    }
    static void Skin(Mod m,Dictionary<string,string> paths,string path,string rel,string hash,string stock,string id,string title,bool off=false){
        Fs.Need(UnityContainer(path),"UnityFS 文件不完整 · "+title);
        Add(m,"cache/"+rel,path,hash,stock,paths);
        Component(m,id,title,"Unity 皮肤",off?"按需安装":"",off).Targets.Add("cache/"+rel);
    }
    static void CompleteNative(Mod m){
        m.Kind="原版 LVH";m.Art="guest";m.Fingerprint=NativeDigest(m);
        m.Note+=m.Parts.Any(p=>p.Target==Alt)?" 内含共享宿主，需先信任。":" 需已信任的原版 LVH 宿主。";
    }
    static Option PluginPair(Mod m,Dictionary<string,string> files,Dictionary<string,string> paths,string prefix,string id,string title,string hash=null,bool off=false){
        Fs.Need(ModuleId(id)&&id!="form"&&id!="frame","原版 LVH 插件名无效 · "+id);
        string path=FileOf(files,prefix+id+".dll");
        Fs.Need(new FileInfo(Fs.Io(path)).Length<=67108864,"插件文件过大");
        InspectNative(File.ReadAllBytes(Fs.Io(path)),"LimbusVisualPlugin_Initialize");
        var o=Component(m,"lvh-"+id,title,"原版 LVH",id,off);
        string target=Visual+id+".dll";
        Add(m,target,path,hash,null,paths,true);o.Targets.Add(target);
        FileOf(files,prefix+id+".plugin");
        AddDescriptor(m,id,o,files,prefix+id+".plugin",paths);
        return o;
    }
    static bool LeiAudio(string key){
        return key==Visual+"lh512.fsb"||key==Visual+"lh_vo_026.wav";
    }
    static bool LeiHelper(string key){
        return key==Visual+"lh10512_effect_a.dll"||key==Visual+"lh10512_effect_b.dll";
    }
    static readonly string[] LeiIds={"lvh-voice_hold","lvh-leiheng_audio_trace","lvh-lh10512_vo","lvh-lh10512_fx"};
    static bool IsLei(Mod m){return m.IsDirect&&m.Parts.Any(p=>p.Hash==LeiSkin);}
    // Select a complete naming scheme. Never register the adapter's private
    // helper as its own plugin, or load both alias pairs at once.
    static void SwitchLei(Profile p,Mod m,string id){
        int at=Array.IndexOf(LeiIds,id);
        if(at<0||!IsLei(m))return;
        bool other=On(p,m,LeiIds[(at^2)^1]);
        for(int i=0;i<4;i++){
            string k=m.Id+":"+LeiIds[i];
            bool on=i==at||i==(at^1)&&(other||On(p,m,LeiIds[i]));
            p.Off.Remove(k);if(on==(i>=2))p.Off.Add(k);
        }
    }
    static void LeiPackage(Mod m,Dictionary<string,string> files,Dictionary<string,string> paths,string root){
        string manifest=FileOf(files,root+"manifest.json");
        Fs.Need(Fs.Sha(manifest)=="bbb4a90c2b357b97757e79ada71d1c84be911d4297e75fa5d297a1403d96cb60","无法核对雷横 R12y 的命名方案，请使用完整原包");
        var map=Fs.Json().ConvertToType<Dictionary<string,string>>(ReadMap(manifest)["files"]);
        string prefix=root+"Plugins/";
        foreach(var kv in map)Fs.Need(Fs.Sha(FileOf(files,prefix+kv.Key))==kv.Value,"雷横组件摘要不符 · "+kv.Key);
        Fs.Need(!files.Keys.Any(k=>k.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&!map.ContainsKey(k.Substring(prefix.Length))),"雷横插件目录包含其他版本或停用标记");
        m.Name="雷横 · 10512";m.Sinner="默尔索";m.Version="R12y";
        m.Note="默认使用标准名。启用专属名将同步切换语音和特效命名。角色外观默认关闭。";
        var voice=PluginPair(m,files,paths,prefix,"voice_hold","标准语音");
        var effect=PluginPair(m,files,paths,prefix,"leiheng_audio_trace","标准特效");
        var borders=PluginPair(m,files,paths,prefix,"lh10512_borders","技能斜框");
        var privateVoice=PluginPair(m,files,paths,prefix,"lh10512_vo","专属语音",null,true);
        var privateEffect=PluginPair(m,files,paths,prefix,"lh10512_fx","专属特效",null,true);
        foreach(var name in new[]{"lh512.fsb","lh_vo_026.wav","lh10512_effect_a.dll","lh10512_effect_b.dll","lh10512_borders.txt"}){
            string key=Visual+name;
            Add(m,key,files[prefix+name],map[name],null,paths,true);
            if(LeiAudio(key)){voice.Targets.Add(key);privateVoice.Targets.Add(key);}
            else if(LeiHelper(key))(name.EndsWith("_a.dll")?effect:privateEffect).Targets.Add(key);
            else borders.Targets.Add(key);
        }
        string original;
        Fs.Need(Baseline("cache/"+LeiKey,out original),"缺少雷横基线");
        Skin(m,paths,files[root+"01_Assets/__data"],LeiKey,LeiSkin,original,"skin-lei","雷横外观",true);
        CompleteNative(m);
    }
    bool CommunityPack(Mod m,Dictionary<string,string> files,Dictionary<string,string> paths){
        string index=FindRoot(files,"actor"),lei=FindRoot(files,"01_Assets/__data"),k=FindRoot(files,"Data/K15.bin");
        bool isIndex=index!=null&&files.ContainsKey(index+"stock")&&files.ContainsKey(index+"v2");
        bool isLei=lei!=null&&files.ContainsKey(lei+"Plugins/lh10512_fx.dll");
        if(!isIndex&&!isLei&&k==null)return false;
        Fs.Need(m.Digest==""&&(isIndex?1:0)+(isLei?1:0)+(k==null?0:1)==1&&!files.Keys.Any(x=>Has("/"+x,"/Assets/Installation/")),"请分开导入原包");
        if(isIndex){
            Fs.Need(Fs.Sha(files[index+"stock"])==IndexStock&&Fs.Sha(files[index+"v2"])==IndexV2,"食指子辈还原或旧版资源摘要不符");
            m.Kind="Unity";m.Art="cache";m.Name="食指子辈 · 空 10314";m.Version="v3";m.Sinner="堂吉诃德";
            m.Note="仅更新外观，保留现有图标。请先停用 index_ring。";
            Skin(m,paths,files[index+"actor"],BindCache(IndexKey,IndexStock,IndexV2,IndexActor),IndexActor,IndexStock,"skin-index","单望外观");
        }else if(isLei)LeiPackage(m,files,paths,lei);
        else{
            m.Name="维吉里乌斯 · 10215";m.Version="K15";m.Sinner="浮士德";
            m.Note="战斗外观需要 9-45 资源。文字替换会自动合并本机已有汉化条目。";
            string prefix=k+"Data/";
            PluginPair(m,files,paths,prefix,"kilius10","战斗演出","50894d9b6d74d30cdc4b438a44c26363e0547235eb3ac62b34254dddeb48b4ea");
            PluginPair(m,files,paths,prefix,"k11frames","技能框","58779fb0787a790a8a5d23cd0d7d96ba256fb8d08dc25a7de83abd0661c8929f");
            int i=0;
            foreach(var row in Kilius){
                string rel=BindCache(row[2],row[4],row[3]==CoreK15?K15Known:new[]{row[3]});
                Skin(m,paths,FileOf(files,prefix+row[0]),rel,row[3],row[4],"skin-k15-"+(++i),row[1]);
            }
            var bank=Component(m,"voice-Voice_Default_S7_3","Voice_Default_S7_3","FMOD 语音","主库和 assets.bank 联动");
            foreach(string suf in new[]{".bank",".assets.bank"}){
                string name=bank.Name+suf,key=Desktop+name;
                string hash=suf==".bank"?"83253a768d7d8aab4485c8bc07863995989134efdae3aaf2d1dd9845b775c338":"1909ff2ad9e844307846e4bd0ac8136267a277b4d9708c10d589c06b652b19f6";
                Add(m,key,FileOf(files,prefix+name),hash,Stock[key],paths,true);bank.Targets.Add(key);
            }
            AddK15Text(m,files,paths,prefix);
            CompleteNative(m);
        }
        return true;
    }
    void CheckCommunityCache(Part part,List<string> conflicts){
        if(part.Hash!=IndexActor&&part.Hash!=CoreK15)return;
        if(part.Hash==CoreK15&&!CacheVersions(StageKey).Any(rel=>UnityContainer(Fs.At(Cache,rel))))
            conflicts.Add("维吉里乌斯 K15 · 缺少 9-45 资源，请先在游戏中下载或关闭战斗外观");
        if(part.Hash==IndexActor&&CacheVersions(IndexKey).Length!=1)
            conflicts.Add("食指子辈 · 需要唯一的 10314 缓存版本");
        var old=Installed.Files.FirstOrDefault(f=>f.Target==part.Target);
        var h=old==null?Fs.Actual(Target(part.Target)):old.Original;
        if(h!=null&&h!=part.Hash&&h!=part.Original&&!(part.Hash==IndexActor?h==IndexV2:K15Known.Contains(h)))
            conflicts.Add((part.Hash==IndexActor?"食指子辈 10314":"维吉里乌斯 K15")+" · 未知战斗包版本，按原作者要求停止覆盖");
    }
    static void PairedPlugins(Mod m,Dictionary<string,string> files,Dictionary<string,string> paths){
        var defs=files.Keys.Where(k=>Has("/"+k,"/Plugins/")&&k.EndsWith(".plugin",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(defs.Length==0)return;
        string prefix=defs[0].Substring(0,defs[0].Length-Path.GetFileName(defs[0]).Length);
        Fs.Need(prefix.EndsWith("Plugins/",StringComparison.OrdinalIgnoreCase)&&!Has("/"+prefix,"/BepInEx/")&&
            defs.All(k=>Fs.Eq.Equals(prefix+Path.GetFileName(k),k)),"请分开导入多个插件目录");
        foreach(string key in defs){
            string id=Path.GetFileNameWithoutExtension(key).ToLowerInvariant();
            PluginPair(m,files,paths,prefix,id,id=="sinclair_ring"?"望环控制":id);
        }
        string host;
        if(files.TryGetValue(prefix+"winhttp.dll",out host)){
            string h=Fs.Sha(host);Fs.Need(ValidHost(host,h),"包内共享宿主无效");
            Add(m,Alt,host,h,null,paths,true);
        }
        Fs.Need(!files.Keys.Any(k=>k.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&
            Regex.IsMatch(k,@"\.(dll|plugin|flag|disable)$",RegexOptions.IgnoreCase)&&!m.Parts.Any(p=>Fs.Eq.Equals(p.Source,files[k]))),
            "原版 Plugins 目录包含未配对 DLL 或未知开关");
        CompleteNative(m);
    }
    static void LabelPaired(Mod m){
        if(m.Parts.Any(p=>p.Hash==VespaSkin)){
            m.Name="维斯帕 · 浮士德 10216";m.Sinner="浮士德";m.Version="P33";
            m.Note+=" 作者提示 9-44 可能出现界面异常，进入前请停用外观并部署。";
        }else if(m.Parts.Any(p=>p.Hash==DawnSkin)){
            m.Name="黎明辛克莱 · 11009";m.Sinner="辛克莱";m.Version="v24";
            m.Note+=" 仅三技能显示双望环。与小指父辈的望环插件二选一。";
        }else if(m.Parts.Any(p=>p.Hash==FatherSkin)){
            m.Name="小指父辈 · 良秀 10415";m.Sinner="良秀";m.Version="v32";
            m.Note+=" 与黎明辛克莱的望环插件二选一。独立 BGM 程序不属于 LVH，不会复制或启动。";
        }else return;
        foreach(var old in m.Options.Where(o=>o.Group=="Unity 皮肤").ToList()){
            var parts=m.Parts.Where(p=>old.Targets.Contains(p.Target)).ToList();
            if(parts.Count==0)continue;
            m.Options.Remove(old);
            foreach(var p in parts){
                string name=p.Target.StartsWith("cache/2703c416")?"战斗特效":
                    p.Target.StartsWith("cache/ef19291b")||p.Target.StartsWith("cache/ec6648c4")?"状态图标":
                    p.Hash==VespaSkin?"外观与卡面":p.Hash==DawnSkin||p.Hash==FatherSkin?"外观与技能图标":"皮肤资源";
                var opt=Component(m,"skin-"+Fs.Hash(Fs.Utf.GetBytes(p.Target)).Substring(0,12),name,"Unity 皮肤",p.Hash==VespaSkin?"9-44 前请关闭":"");
                opt.Targets.Add(p.Target);
            }
        }
    }
}
}
