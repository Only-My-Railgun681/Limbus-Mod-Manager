using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lmm {
public partial class Manager {
    // Unity prints LogException(Exception) and scheduler frames below one actual exception.
    const string ExceptionStart=@"(?<!\w)(?:\w+Exception\b(?![ \t]*\()|Exception(?=[ \t]*:))";
    static readonly Regex ExceptionHeader=new Regex(ExceptionStart);
    public static bool HasException(string line){return ExceptionHeader.IsMatch(line);}
    static readonly Regex CrashLine=new Regex(@"(?i)\[(?:error|fatal)\s*[:\]]|"+ExceptionStart+@"|\b(?:fatal error|access violation|unhandled exception|crashed)\b|Crash!!!|^(?:Error|Fatal|Crash)\s*:|\b(?:could not|failed to) load (?:assembly|plugin|file|library|module)\b");
    static readonly Regex HostFailure=new Regex(@"(?i)\b(?:ERROR|FATAL|FAILED|DENIED|REJECT|FAIL)\b|managed_errors=[1-9]|\bPLUGIN\s+STOP\b");
    static bool BenignTween(string line){return Has(line,"DOTWEEN")||Has(line,"DG.Tweening");}
    static bool ContainsToken(string text,string token,bool dot){
        if(String.IsNullOrWhiteSpace(token)||token.Length>200)return false;
        int n=0;
        while((n=text.IndexOf(token,n,StringComparison.OrdinalIgnoreCase))>=0){
            int end=n+token.Length;
            if((n==0||!NameChar(text[n-1]))&&(end==text.Length||!NameChar(text[end])||dot&&text[end]=='.'))return true;
            n=end;
        }
        return false;
    }
    static bool NameChar(char c){return Char.IsLetterOrDigit(c)||c=='_'||c=='-'||c=='.';}
    class Symbol {
        internal Mod Owner;
        internal Part File;
        internal string Alias,Kind;
        internal int Score;
        internal bool Shipped;
    }
    List<Symbol> TraceSymbols(){
        var symbols=new List<Symbol>();
        foreach(var m in Db.Items.Where(x=>!x.Blocked)){
            foreach(var p in m.Parts.Where(t=>RuntimePart(t)&&t.Target.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))){
                bool shipped=Installed.Files.Any(r=>r.Includes(m.Id)&&r.Hash==p.Hash&&Fs.Eq.Equals(r.Target,p.Target));
                Action<string,string,int> add=(key,kind,score)=>{
                    if(!String.IsNullOrWhiteSpace(key)&&key.Length<=200)
                        symbols.Add(new Symbol{Owner=m,File=p,Alias=key,Kind=kind,Score=score,Shipped=shipped});
                };
                add(p.Target,"插件路径",6);
                add(Path.GetFileName(p.Target),"DLL",4);
                var entry=m.Managed.FirstOrDefault(f=>f.Target==p.Target);
                if(entry!=null){
                    foreach(var id in entry.Ids)add(id,"GUID",5);
                    foreach(var name in entry.Names.Where(n=>n.Length>3))add(name,"日志来源",3);
                    if(entry.Assembly.Length>=5)add(entry.Assembly,"调用栈",2);
                }
                if(IsVisual(p.Target)||p.Target.StartsWith(GuestBase)){
                    add(DirectId(p.Target),"LVH ID",3);
                    add(Path.GetFileNameWithoutExtension(p.Target),"LVH ID",3);
                    if(m.IsGuest)add(m.NativeId,"LVH ID",3);
                }
                if(p.Target.StartsWith(Plugins)&&p.Target.Substring(Plugins.Length).Contains("/"))
                    add(Plugins+p.Target.Substring(Plugins.Length).Split('/')[0]+"/","插件目录",1);
            }
        }
        return symbols;
    }
    static bool Hit(Symbol s,string line){
        if(s.Kind=="插件路径"||s.Kind=="插件目录")return Has("/"+line,"/"+s.Alias)||Has(line," "+s.Alias)||Has(line,"\""+s.Alias);
        if(s.Kind=="日志来源")return Has(line,": "+s.Alias+"]")||Has(line,":"+s.Alias+"]");
        if(s.Kind=="调用栈")return ContainsToken(line,s.Alias,true)&&Has(line,s.Alias+".")&&(Has(line," at ")||Has(line,"\n")||Has(line,"::"));
        if(s.Kind=="LVH ID"&&(!Has(line,"PLUGIN")&&!Has(line,"VisualPlugins/")&&!Has(line,"LVH")))return false;
        return ContainsToken(line,s.Alias,false);
    }
    static string Session(string text,int source){
        string marker=source==0?@"(?im)^.*?\bBepInEx\s+\d+\.\d+.*? - .*?$":
            source==2?@"(?im)^Initialize engine version:":@"(?im)^(?:\d\d:\d\d:\d\d\.\d+\s+)?LimbusVisualHost ABI-1:";
        var starts=Regex.Matches(text,marker);
        return starts.Count==0?text:text.Substring(starts[starts.Count-1].Index);
    }
    void AttributeErrors(Audit a,IList<Symbol> symbols,int source,string text,string path){
        if(text=="")return;
        var lines=Session(text,source).Split('\n');
        DateTime stamp=File.GetLastWriteTimeUtc(path);
        bool old=stamp<File.GetLastWriteTimeUtc(FileAt("receipt.json"))||source==3&&stamp.Ticks<Installed.NativeSince;
        var keys=new HashSet<string>();
        for(int i=lines.Length-1;i>=0&&keys.Count<16;i--){
            var line=lines[i].Trim();
            if(source==3&&a.OriginalPartial&&Regex.Replace(line,@"^\d\d:\d\d:\d\d\.\d{3}\s+","")==OptionalBuffLookup)continue;
            if(line.Length==0||line.Length>4096||BenignTween(line)||Has(line,"MH_ERROR_ALREADY_CREATED"))continue;
            if(!CrashLine.IsMatch(line)&&!(source==3&&HostFailure.IsMatch(line)))continue;
            if(source==3&&Regex.IsMatch(line,@"(?i)\b(?:errors?|failed)=0\b")&&!CrashLine.IsMatch(line))continue;
            string title=line;
            for(int j=i+1;j<lines.Length&&j<=i+8;j++){
                var frame=lines[j].Trim();
                if(frame.Length>800||BenignTween(frame)||!Regex.IsMatch(frame,@"^(?:at |[\w.]+\.[\w+<>]+ ?\(|[\w.]+::)"))break;
                line+="\n"+frame;
            }
            string normalized=line.Replace('\\','/');
            var hits=symbols.Where(s=>Hit(s,normalized)).OrderByDescending(s=>s.Score).ToList();
            Symbol best=hits.FirstOrDefault();
            var top=hits.Where(s=>s.Score==best.Score||best.Score<=5&&s.Score>=4).ToArray();
            if(top.Any(s=>s.Shipped))top=top.Where(s=>s.Shipped).ToArray();
            bool unique=top.Length>0&&top.All(s=>s.Owner==top[0].Owner&&s.File==top[0].File);
            string label=unique?top[0].Owner.Id+"|"+top[0].File.Target:"?";
            if(!keys.Add(label))continue;
            Finding f;
            if(unique){
                var s=top[0];
                f=FindingFor(s.Owner,s.File.Target,(old?"历史线索":s.Shipped?"疑似相关":"仅库内匹配")+" · "+s.Kind+" "+s.Alias);
                try{
                    f.Actionable=f.Actionable&&!old&&s.Shipped&&stamp>=File.GetLastWriteTimeUtc(Target(f.Target))
                        &&File.Exists(Target(f.Target))&&Fs.Actual(Target(f.Target))==s.File.Hash;
                }catch{f.Actionable=false;}
                var frame=line.Split('\n').Skip(1).FirstOrDefault(t=>Has(t,s.Alias));
                if(frame!=null)title+="\n"+frame;
            }else f=new Finding{Name="未定位",Reason=hits.Count==0?"没有直接的插件证据":"多个插件都符合，无法唯一判断"};
            f.Source=Titles[source];f.Evidence=Redact(title.Substring(0,Math.Min(title.Length,520)));
            a.Failures.Add(f);
        }
    }
}
}
