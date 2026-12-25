using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lmm {
public sealed class AudioSlot {
    public string Owner,ModName,Target;
    public bool Active;
    public bool Accepts(string path){
        string ext=Path.GetExtension(Target);
        return Fs.Eq.Equals(ext,".wav")||Fs.Eq.Equals(ext,Path.GetExtension(path));
    }
}

public partial class Manager {
    static bool AudioProvider(Mod m){
        return !m.Blocked&&!m.Locked&&String.IsNullOrEmpty(m.AudioOwner)&&(m.Kind=="BepInEx"||m.Kind=="语音");
    }
    static bool AudioTarget(Part p){
        return p.Target.StartsWith(Plugins,StringComparison.Ordinal)&&Voice(p.Target)&&!p.Generated;
    }
    public static bool AudioFile(string input){return Voice(input)&&File.Exists(Fs.Io(input));}
    public List<AudioSlot> AudioSlots(){
        var slots=new List<AudioSlot>();
        foreach(var item in Db.Items.Where(AudioProvider)){
            var enabled=new HashSet<Part>(Enabled(item,Db.Current));
            foreach(var file in item.Parts.Where(AudioTarget))
                slots.Add(new AudioSlot{Owner=item.Id,ModName=item.Name,Target=file.Target,
                    Active=Db.Current.On.Contains(item.Id)&&enabled.Contains(file)});
        }
        return slots.OrderByDescending(s=>s.Active).ThenBy(s=>s.ModName).ThenBy(s=>s.Target,Fs.Eq).ToList();
    }
    static bool SimpleWave(byte[] b){
        if(b.Length<=44||BitConverter.ToInt32(b,4)!=b.Length-8||BitConverter.ToInt32(b,12)!=0x20746d66||
           BitConverter.ToInt32(b,16)!=16||BitConverter.ToUInt16(b,20)!=1||BitConverter.ToUInt16(b,34)!=16||
           BitConverter.ToInt32(b,36)!=0x61746164||BitConverter.ToInt32(b,40)!=b.Length-44)return false;
        int rate=BitConverter.ToInt32(b,24),width=BitConverter.ToUInt16(b,22)*2;
        return (width==2||width==4)&&rate>=8000&&rate<=96000&&BitConverter.ToUInt16(b,32)==width&&
            BitConverter.ToInt32(b,28)==rate*width&&(b.Length-44)%width==0;
    }
    // Called by the CLI worker. The UI never loads a decoder into the desktop process.
    byte[] AudioBytes(string input,string target){
        byte[] data;
        using(var f=File.Open(Fs.Io(input),FileMode.Open,FileAccess.Read,FileShare.Read)){
            Fs.Need(f.Length>=16&&f.Length<=48000000,"音频为空或过大，请选择 48 MB 以内的录音");
            using(var reader=new BinaryReader(f))data=reader.ReadBytes((int)f.Length);
        }
        string ext=Path.GetExtension(input).ToLowerInvariant(),magic=Encoding.ASCII.GetString(data,0,4);
        Fs.Need(ext==".wav"&&magic=="RIFF"&&Encoding.ASCII.GetString(data,8,4)=="WAVE"||
            ext==".mp3"&&(magic.StartsWith("ID3",StringComparison.Ordinal)||data[0]==255&&(data[1]&224)==224)||
            ext==".ogg"&&magic=="OggS"||ext==".flac"&&magic=="fLaC","音频格式与文件扩展名不符，或文件已损坏");
        if(ext==".wav"&&SimpleWave(data))return data;
        using(var reader=Decoder()){
            var clip=reader.LooseSound(data);
            return Fs.Eq.Equals(Path.GetExtension(target),".wav")?clip.Wave():data;
        }
    }
    public Mod ImportAudio(string input,string owner,string target,string replace,bool enable){
        using(Lock()){
            input=Fs.Full(input);Fs.Safe(input);
            Fs.Need(AudioFile(input)&&!Fs.Under(input,Home),"请选择独立的 WAV、MP3、OGG 或 FLAC 文件");
            var slot=AudioSlots().SingleOrDefault(s=>s.Owner==owner&&Fs.Eq.Equals(s.Target,target));
            Fs.Need(slot!=null,"没有此音频槽位，请重新选择库内的 BepInEx 音频");
            Fs.Need(slot.Accepts(input),"此槽位须使用同格式文件，只有 WAV 槽位接受格式转换");
            target=slot.Target;ValidateTarget(target,false);
            if(replace!=null)Fs.Need(Db.Items.Any(x=>x.Id==replace&&x.AudioOwner==owner&&x.Parts.Count==1&&
                Fs.Eq.Equals(target,x.Parts[0].Target)),"更新时请保留原音频槽位");
            var provider=Db.Items.Single(x=>x.Id==owner);
            VerifySources(provider,provider.Parts.Where(p=>p.Target==target));
            var bytes=AudioBytes(input,target);
            string key="audio:"+owner+":"+target.ToLowerInvariant(),hash=Fs.Hash(bytes);
            string id=Fs.Hash(Fs.Utf.GetBytes(key+"|"+hash)).Substring(0,16);
            var existing=Db.Items.FirstOrDefault(x=>x.Digest==id&&x.AudioOwner==owner);
            if(existing!=null){
                Fs.Need(replace==null||replace==existing.Id,"此录音已单独入库");
                return existing;
            }
            var fileName=Path.GetFileName(target);
            var mod=new Mod{Id=id,Digest=id,Key=key,Name=Path.GetFileNameWithoutExtension(input)+" → "+fileName,
                Kind="语音",Art="voice",Sinner=provider.Sinner,Origin=input,AudioOwner=owner,
                Folder=target.Substring(Plugins.Length).Contains("/")?target.Split('/')[2]:"",
                Note="替换 "+provider.Name+" · "+target.Substring(Plugins.Length)+"。关闭此项并部署即可恢复模组原声。",
                Count=1,Bytes=bytes.Length};
            string dir=FileAt("i/"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Fs.Io(dir));
            try{
                string staged=Fs.At(dir,fileName);File.WriteAllBytes(Fs.Io(staged),bytes);
                Add(mod,target,staged,hash,null,new Dictionary<string,string>());
                mod.Parts[0].Source=fileName;
                Keep(staged,hash);
                return Register(mod,dir,replace,enable&&slot.Active&&replace==null,null);
            }finally{Fs.Safe(dir);Fs.DeleteTree(dir);}
        }
    }

    static string BundleName(string path){
        Fs.Need(UnityContainer(path),"UnityFS 文件不完整，不能作为独立皮肤使用");
        var names=new List<string>();
        UnitySinner.ScanBundleSinners(path,names);
        Fs.Need(names.Count==1,"无法确认唯一的 Unity 资源标识，请使用带还原文件的完整包");
        return names[0];
    }
    // A name locates a family, never an arbitrary version within that family.
    string LooseCacheTarget(string source,string hint){
        if(CacheKey(hint)){
            Fs.Need(UnityContainer(source),"UnityFS 文件不完整");
            var ids=new List<string>();UnitySinner.ScanBundleSinners(source,ids);
            string dir=hint.Substring(0,32);
            if(ids.Count==1&&Regex.IsMatch(ids[0],@"\A[0-9a-f]{32}(?:\.bundle)?\z",RegexOptions.IgnoreCase))
                Fs.Need(Fs.Eq.Equals(dir,ids[0].Substring(0,32)),"缓存目录与包内标识不一致，请检查来源");
            string targetPath=Fs.At(Cache,hint);
            Fs.Need(Fs.Exists(targetPath)&&UnityContainer(targetPath),"本机没有对应缓存或原件不完整，请先下载此版本");
            var originalIds=new List<string>();UnitySinner.ScanBundleSinners(targetPath,originalIds);
            if(ids.Count==1&&originalIds.Count==1)Fs.Need(Fs.Eq.Equals(ids[0],originalIds[0])||
                Regex.IsMatch(ids[0],@"\A"+dir+@"(?:\.bundle)?\z",RegexOptions.IgnoreCase)&&
                Regex.IsMatch(originalIds[0],@"\A"+dir+@"(?:\.bundle)?\z",RegexOptions.IgnoreCase),"本机缓存与皮肤的 Unity 资源标识不一致");
            return "cache/"+hint.ToLowerInvariant();
        }
        string name=BundleName(source);
        var match=Regex.Match(name,@"\A([0-9a-f]{32})(?:\.bundle)?\z",RegexOptions.IgnoreCase);
        string family=match.Success?match.Groups[1].Value.ToLowerInvariant():null;
        Fs.Need(family!=null,"没有可定位的资源标识，请保留两级缓存目录");
        var candidates=CacheVersions(family);
        Fs.Need(candidates.Length==1,candidates.Length==0?"本机没有对应缓存，请先在游戏中下载该资源":"本机有多个缓存版本，无法唯一定位，已阻止部署");
        string rel=candidates[0].ToLowerInvariant();
        string current=BundleName(Fs.At(Cache,rel));
        Fs.Need(Fs.Eq.Equals(name,current)||match.Success&&Regex.IsMatch(current,@"\A"+family+@"(?:\.bundle)?\z",RegexOptions.IgnoreCase),
            "本机缓存与皮肤的 Unity 资源标识不一致");
        return "cache/"+rel;
    }
    bool LooseSkin(Mod m,Dictionary<string,string> files,Dictionary<string,string> paths){
        var assets=files.Keys.Where(k=>Fs.Eq.Equals(Path.GetFileName(k),"__data")).ToArray();
        if(assets.Length!=1||files.Keys.Any(k=>k!=assets[0]&&!Regex.IsMatch(k,@"(?:^|/)__info$|\.(txt|md|png|jpg)$",RegexOptions.IgnoreCase)))return false;
        string key=assets[0],source=files[key];
        Fs.Need(!Has("/"+key,"/Uninstallation/")&&!Has(source.Replace('\\','/'),"/Uninstallation/"),"这是还原文件，请选择安装用的 __data");
        if(m.Kind==""){m.Kind="Unity";m.Art="cache";}
        if(!UnityContainer(source)){
            m.Blocked=true;m.Note="UnityFS 文件不完整，不能部署";m.Warnings.Add(m.Note);
            m.Fingerprint=Fs.Sha(source);paths[m.Fingerprint]=source;return true;
        }
        AddLocalSkin(m,source,paths);
        return true;
    }
    void AddLocalSkin(Mod m,string source,Dictionary<string,string> paths){
        string hint=String.Join("/",source.Replace('\\','/').Split('/').Reverse().Take(3).Reverse());
        string target=LooseCacheTarget(source,hint),pin;
        var was=Installed.Files.SingleOrDefault(r=>Fs.Eq.Equals(target,r.Target));
        string actual=Fs.Sha(Target(target));
        Fs.Need(was==null||actual==was.Hash&&Fs.Digest(was.Original)&&Fs.Actual(Blob(was.Original))==was.Original,
            "已托管的缓存发生变化或备份缺失，请先核对");
        if(!Baseline(target,out pin))pin=was==null?actual:was.Original;
        Add(m,target,source,null,pin,paths);
        var part=m.Parts.Last();
        Fs.Need(was!=null||part.Hash!=actual,"与本机现有缓存完全相同，无需替换");
        part.LocalCache=true;part.ExactCache=CacheKey(hint);
        if(m.Name=="__data"||Regex.IsMatch(m.Name,@"\A[0-9a-f]{32}\z",RegexOptions.IgnoreCase))
            m.Name="独立皮肤 · "+target.Substring(6,8);
        Component(m,"skin-"+Fs.Hash(Fs.Utf.GetBytes(target)).Substring(0,12),"皮肤 · "+target.Substring(6,8),"Unity 皮肤").Targets.Add(target);
        if(!m.Note.Contains("未附还原文件"))m.Note+=" 未附还原文件。部署前需确认备份，撤回时恢复首次部署前的本机文件。";
    }
}
}
