using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;
namespace Lmm {
public partial class Manager {
    // Only data packs can be joined. Never infer a dependency or trust from a filename.
    string SplitStage(ref string root,string name){
        if(root==null){
            var dir=FileAt("i/"+Guid.NewGuid().ToString("N").Substring(0,12));
            Fs.Need(!Fs.Exists(dir),"临时目录已存在，请重试");
            Directory.CreateDirectory(Fs.Io(dir));root=dir;
        }
        var path=Fs.At(root,name);Directory.CreateDirectory(Fs.Io(path));return path;
    }
    static void CopySplit(string from,string to){
        Fs.Safe(from);Fs.Safe(to);Directory.CreateDirectory(Fs.Io(Path.GetDirectoryName(to)));
        File.Copy(Fs.Io(from),Fs.Io(to),false);
    }
    string StockVoice(string file){
        string expected;
        var target=Desktop+file;
        Fs.Need(Stock.TryGetValue(target,out expected)&&Stock.Keys.Contains(target,StringComparer.Ordinal),"语音库版本未登记 · "+file);
        return SourceBank(new Part{Original=expected,Target=target});
    }
    // Work exclusively in our own staging tree, even when a directory was dropped.
    string CompleteVoiceInput(string dir,ref string scratch,out int restoredCount){
        restoredCount=0;
        var files=Fs.Walk(dir).Take(6001).ToList();
        const string suffix=".assets.bank";
        if(!files.Any(s=>s.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))||
           files.Any(s=>!s.EndsWith(".bank",StringComparison.OrdinalIgnoreCase)&&!s.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)))return dir;
        var bare=files.Where(s=>s.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)&&
            !files.Contains(s.Substring(0,s.Length-suffix.Length)+".bank",Fs.Eq)).ToList();
        if(bare.Count==0)return dir;
        Fs.Need(files.Count<=6000&&files.Sum(p=>new FileInfo(Fs.Io(p)).Length)<=2147483648L,"包过大");
        var ready=SplitStage(ref scratch,"paired");
        foreach(var src in files){
            var dest=Fs.At(ready,Fs.Rel(src.Substring(dir.Length+1)));
            if(!bare.Contains(src)){CopySplit(src,dest);continue;}
            var file=Path.GetFileName(src);var main=file.Substring(0,file.Length-suffix.Length)+".bank";
            string events=StockVoice(main),baseline=StockVoice(file);
            int restored;
            var original=BankLayout.Read(baseline,Stock[Desktop+file]);
            var complete=original.CompleteTail(src,out restored);
            Directory.CreateDirectory(Fs.Io(Path.GetDirectoryName(dest)));
            Fs.Write(dest,complete);
            Fs.Need(Fs.Sha(dest)==Fs.Hash(complete),"配套录音库写入校验失败");
            restoredCount+=restored;
            var mainPath=Path.Combine(Path.GetDirectoryName(dest),main);
            CopySplit(events,mainPath);
            Fs.Need(Fs.Sha(mainPath)==Stock[Desktop+main],"原版语音主库已变化");
        }
        return ready;
    }

    sealed class SplitTag {
        public string Key,Title;
        public bool Skin,Sound;
    }
    static SplitTag SplitIdentity(Mod item){
        if(item.Blocked||item.Locked||item.Adopted||item.Kind!="Unity"&&item.Kind!="FMOD"||
           item.Parts.Count==0||item.Parts.Any(p=>p.Generated||!(p.Paired&&p.Target.StartsWith("cache/")||p.Target.StartsWith(Desktop)))||
           item.Options.Any(o=>o.Group!="Unity 皮肤"&&o.Group!="FMOD 语音"))return null;
        var tag=new SplitTag{Skin=item.Parts.Any(p=>p.Paired&&p.Target.StartsWith("cache/")),Sound=item.Parts.Any(VoiceBank)};
        if(tag.Skin&&tag.Sound&&String.IsNullOrEmpty(item.SoundOrigin))return null;
        if(String.IsNullOrEmpty(item.Origin))return null;
        var file=Regex.Replace(Path.GetFileName(item.Origin),@"\.(zip|7z|rar|tar)$","",RegexOptions.IgnoreCase);
        var name=Regex.Match(file,@"\A(?<base>.+?)[\s_.\-（(【\[]+(?<part>skin|sound|voice|audio|皮肤|外观|语音|音效)(?:[\s_-]+mod|包)?[)）】\]]?(?:(?:[\s_-]+(?<id>\d+)[\s_-]+(?<rev>[\w.]+)[\s_-]+\d{4}-\d{2}-\d{2}T\d{2}-\d{2}Z[\s_-]+[a-z0-9]+)|(?:[\s_-]+(?<ver>v?\d+(?:\.\d+)*)))?\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(!name.Success)return null;
        bool skin=Regex.IsMatch(name.Groups["part"].Value,@"^(skin|外观|皮肤)$",RegexOptions.IgnoreCase);
        if(skin!=tag.Skin)return null;
        tag.Title=name.Groups["base"].Value.Trim();
        if(tag.Title.Length<2||Regex.IsMatch(tag.Title,@"^(new|the|mod|skin|sound|voice|模组|皮肤|语音)$",RegexOptions.IgnoreCase))return null;
        string local=Path.GetDirectoryName(item.Origin)+"|"+tag.Title+"|"+name.Groups["ver"].Value;
        tag.Key=name.Groups["id"].Success?"id:"+name.Groups["id"].Value:
            "split:"+Fs.Hash(Fs.Utf.GetBytes(local.ToUpperInvariant()));
        return tag;
    }
    static string SplitFile(Mod mod,Part part){
        return String.IsNullOrEmpty(mod.Location)?part.Source:Fs.At(mod.Location,part.Source);
    }
    static void DescribeSplit(Mod m,SplitTag tag){
        if(tag!=null){
            m.Key=tag.Key;
            m.Name=tag.Title+(tag.Skin&&tag.Sound?"":tag.Skin?" · 皮肤":" · 语音");
            if(tag.Skin&&tag.Sound)m.Note="皮肤和语音可分别开关。";
        }
        if(m.RestoredEffects>0)m.Note="已从原版补齐 "+m.RestoredEffects+" 条尾段音效。"+m.Note;
        if(m.BorrowedMain)m.Note+=" 主库使用已核对的游戏原版。";
    }
    // Build a fresh, validated package from complementary resources. Do not read the
    // old download or copy arbitrary siblings. Re-parse restoration pairs before publish.
    Mod JoinSplit(ref Mod m,ref string dir,Dictionary<string,string> paths,ref string scratch,
                  string replace,out bool supplement,out SplitTag tag){
        tag=SplitIdentity(m);supplement=false;
        if(tag==null||tag.Skin&&tag.Sound)return null;
        var input=tag;
        var matches=Db.Items.Where(x=>replace==null||x.Id==replace).Where(x=>{
            var other=SplitIdentity(x);
            return other!=null&&other.Key==input.Key&&(input.Skin?other.Sound:other.Skin);
        }).ToArray();
        if(matches.Length==0)return null;
        Fs.Need(matches.Length==1,"有多个配套版本，请右键指定要补齐的模组");
        var old=matches[0];var existing=SplitIdentity(old);
        supplement=!(existing.Skin&&existing.Sound);
        var skin=input.Skin?m:old;var audio=input.Sound?m:old;
        var union=SplitStage(ref scratch,"combined");
        var parts=skin.Parts.Where(p=>p.Target.StartsWith("cache/")).Select(p=>new{item=skin,part=p})
            .Concat(audio.Parts.Where(p=>p.Target.StartsWith(Desktop)).Select(p=>new{item=audio,part=p})).ToArray();
        foreach(var entry in parts){
            var p=entry.part;var src=SplitFile(entry.item,p);
            Fs.Need(Fs.Actual(src)==p.Hash,"分包源文件发生变化，请重新导入");
            if(p.Target.StartsWith(Desktop)){
                CopySplit(src,Fs.At(union,"Audio/"+Path.GetFileName(p.Target)));continue;
            }
            var rel=Fs.Rel(entry.item==old?p.Source:src.Substring(dir.Length+1));
            var pos=rel.LastIndexOf("Assets/Installation/",StringComparison.OrdinalIgnoreCase);
            Fs.Need(pos>=0,"皮肤缺少配套原版路径");
            var restore=rel.Substring(0,pos)+"Assets/Uninstallation/"+rel.Substring(pos+"Assets/Installation/".Length);
            CopySplit(src,Fs.At(union,rel));
            CopySplit(Fs.At(entry.item==old?old.Location:dir,restore),Fs.At(union,restore));
        }
        var combined=new Mod{Name=SplitIdentity(skin).Title,Origin=skin.Origin,SoundOrigin=audio.Origin,
            RestoredEffects=audio.RestoredEffects,BorrowedMain=audio.BorrowedMain};
        tag.Title=combined.Name;
        paths.Clear();Parse(combined,union,paths);
        Fs.Need(combined.Parts.Count==parts.Length&&parts.All(e=>combined.Parts.Any(p=>p.Target==e.part.Target&&
          p.Hash==e.part.Hash&&p.Original==e.part.Original)),"合并分包后校验失败");
        if(!String.IsNullOrEmpty(skin.Cover)){
            var cover=Fs.At(skin==old?old.Location:dir,skin.Cover);
            if(File.Exists(Fs.Io(cover))&&!Fs.Exists(Fs.At(union,skin.Cover))&&new FileInfo(Fs.Io(cover)).Length<=8388608){
                CopySplit(cover,Fs.At(union,skin.Cover));combined.Cover=skin.Cover;
            }
        }
        dir=union;m=combined;tag.Skin=tag.Sound=true;
        return old;
    }
}
}
