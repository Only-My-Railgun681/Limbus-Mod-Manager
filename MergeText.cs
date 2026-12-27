using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Row=System.Collections.Generic.Dictionary<string,object>;

namespace Lmm {
public partial class Manager {
    const string LangRoot="LimbusCompany_Data/Lang/";
    static readonly string[] PatchNames={"name","title","oneLineTitle","desc","rawDesc","summary","flavor","dlg","content","abName","acquisitionMethod","skinItemTitle","skinItemDesc"};
    string LanguageDir(){
        if(String.IsNullOrEmpty(Game))return ChineseDir;
        var file=GP(LangRoot+"config.json");
        if(!Fs.Exists(file))return ChineseDir;
        Fs.Need(new FileInfo(Fs.Io(file)).Length<=131072,"语言配置过大");
        var doc=Doc(Fs.Small(file));object value;
        if(doc==null||!doc.TryGetValue("lang",out value)||value==null||value as string=="")return ChineseDir;
        string dir=value as string;
        Fs.Need(dir!=null&&Fs.Rel(dir)==dir&&!dir.Contains("/")&&dir.Length<=96&&!dir.EndsWith(".json",StringComparison.OrdinalIgnoreCase),"语言目录名无效，请核对 Lang/config.json");
        return LangRoot+dir+"/";
    }
    static bool TextTarget(string path){
        if(!path.StartsWith(LangRoot,StringComparison.Ordinal)||!path.EndsWith(".json",StringComparison.OrdinalIgnoreCase))return false;
        string rel=path.Substring(LangRoot.Length);
        return rel.IndexOf('/')>0&&Fs.Rel(rel)==rel&&Path.GetFileName(rel).Length>5&&
            !Fs.Eq.Equals(Path.GetFileName(rel),"config.json")&&rel.Split('/').Length<=10;
    }
    static string TableKey(string target){
        Fs.Need(TextTarget(target),"汉化表路径无效");
        return target.Substring(target.IndexOf('/',LangRoot.Length)+1);
    }
    static string DefaultTable(string target){return ChineseDir+TableKey(target);}
    static string OptionKey(string relative){
        string name=Path.GetFileNameWithoutExtension(relative);
        if(Regex.IsMatch(name,@"\A[A-Za-z0-9_.-]{1,80}\z")&&(!relative.Contains("/")||relative=="PersonalityVoiceDlg/"+name+".json"))return "llc-"+name;
        return "llc-"+Fs.Hash(Fs.Utf.GetBytes(relative)).Substring(0,16);
    }
    static bool SafeField(string id,string name){
        return id!=null&&Regex.IsMatch(id,@"\A[a-zA-Z0-9_.-]{1,120}\z")&&PatchNames.Contains(name);
    }
    static Row ParseTextSpec(string raw,bool indices){
        if(indices)return Doc(Regex.Replace(raw,@"(""(?:\\.|[^""\\])*"")|,\s*(?=[}\]])",x=>x.Groups[1].Value));
        var data=Doc(raw);
        Fs.Need(Val(data,"format")=="LMM.Text.1"&&data.ContainsKey("files")&&data["files"] is Row,"需要 LMM.Text.1 字段补丁，不能整表覆盖");
        return (Row)data["files"];
    }
    static string RelativeTable(string path,bool indices){
        var relative=Fs.Rel(path);
        if(indices){
            Fs.Need(relative.StartsWith("LLC_zh-CN/"),"汉化索引路径不匹配");
            relative=relative.Substring("LLC_zh-CN/".Length);
        }
        Fs.Need(TextTarget(ChineseDir+relative),"汉化表路径不受支持 · "+path);
        return relative;
    }
    void AddTextSpec(Mod m,string file,Dictionary<string,string> paths,bool indices){
        Fs.Need(new FileInfo(file).Length<=524288,"汉化补丁过大");
        string hash=Fs.Sha(file);
        Fs.Need(!indices||hash==ReviewedIndices,"未核对的索引补丁");
        var files=ParseTextSpec(Fs.Small(file),indices);
        Fs.Need(files.Count>0&&files.Count<=32,"汉化表数量异常");
        foreach(var k in files.Keys){
            var target=LanguageDir()+RelativeTable(k,indices);var name=Path.GetFileNameWithoutExtension(target);
            var label=name=="BattleKeywords"?"关键词":name=="Bufs"?"状态":name.StartsWith("Skills_")?"技能":name.StartsWith("Voice_")?"语音台词":name=="BattleSpeechBubbleDlg"?"战斗气泡":name;
            if(!indices)PatchFields(files,k).ToList();
            Add(m,target,file,hash,null,paths,true);
            Component(m,OptionKey(TableKey(target)),label,"零协会汉化","自动合并文字，互不覆盖",false).Targets.Add(target);
        }
    }
    static void DiffFields(List<Row> edits,Row prior,Row incoming,string id,int level){
        foreach(string field in PatchNames){
            object oldValue,newValue;
            if(!incoming.TryGetValue(field,out newValue)||!prior.TryGetValue(field,out oldValue)||
                !(oldValue is string)||!(newValue is string)||(string)oldValue==(string)newValue)continue;
            if(String.IsNullOrWhiteSpace((string)newValue))continue;
            Fs.Need(SafeField(id,field)&&edits.Count<32768,"汉化条目标识无效或变更过多");
            edits.Add(new Row{{"id",id},{"level",level},{"field",field},{"from",oldValue},{"to",newValue}});
        }
    }
    // Freeze the diff against the original snapshot once. Subsequent game edits
    // must still match 'from' and can never be absorbed as new changes.
    void PlainTable(Mod m,string file,string relative,Dictionary<string,string> paths){
        string target=LanguageDir()+relative;
        Fs.Need(TextTarget(target),"汉化目标无效");
        string path=BaseText(target),pin=Fs.Actual(path);
        Fs.Need(pin!=null,"未找到对应的本机汉化表 · "+relative);
        string source=Fs.Sha(file);
        var table=new TextTable(path,pin);
        var incoming=new TextTable(file,source);
        var rows=TextList(table.Doc,"dataList").Cast<Row>().ToLookup(row=>Val(row,"id"),StringComparer.Ordinal);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var edits=new List<Row>();
        foreach(Row row in TextList(incoming.Doc,"dataList")){
            string id=Val(row,"id");
            Fs.Need(id!=""&&seen.Add(id)&&rows[id].Count()==1,"汉化 ID 缺失或重复 · "+id);
            var old=rows[id].Single();DiffFields(edits,old,row,id,0);
            if(!row.ContainsKey("levelList"))continue;
            var levels=Entries(old,"levelList").ToLookup(x=>Val(x,"level"));
            var used=new HashSet<int>();
            foreach(Row version in TextList(row,"levelList")){
                int n;string s=Val(version,"level");
                Fs.Need(Int32.TryParse(s,out n)&&n>0&&n<=99&&n.ToString()==s&&used.Add(n)&&levels[s].Count()==1,"技能等级缺失或重复 · "+id);
                DiffFields(edits,levels[s].Single(),version,id,n);
            }
        }
        if(edits.Count==0){m.Warnings.Add("无可合并的文字差异 · "+relative);return;}
        var fields=new Row{{relative,edits.ToArray()}};
        PatchFields(fields,relative).ToList();
        byte[] bytes=Fs.Utf.GetBytes(Fs.Encode(new Row{{"format","LMM.Text.1"},{"files",fields}}));
        Fs.Need(bytes.Length<16777216,"自动生成的文字补丁过大");
        Add(m,target,file,source,null,paths,true);
        var part=m.Parts.Last();part.SourceHash=source;part.FieldPatch=bytes;part.Hash=Fs.Hash(bytes);
        Component(m,OptionKey(relative),Path.GetFileNameWithoutExtension(relative),"汉化","按 ID 与字段合并 · "+edits.Count+" 处改动").Targets.Add(target);
    }
    bool ImportText(Mod m,Dictionary<string,string> files,Dictionary<string,string> paths){
        bool found=false;
        foreach(var item in files.ToArray()){
            string key=item.Key;
            if(!key.EndsWith(".json",StringComparison.OrdinalIgnoreCase)||Has("/"+key,"/BepInEx/")||Has("/"+key,"/VisualPlugins/")||Has("/"+key,"/_internal/"))continue;
            if(Fs.Eq.Equals(Path.GetFileName(key),"lmm-text.json")){
                if(Fs.Eq.Equals(Path.GetFileName(m.Origin),"lmm-text.json"))m.Name=Path.GetFileName(Path.GetDirectoryName(m.Origin))+" · 汉化";
                AddTextSpec(m,item.Value,paths,false);
            }else{
                var hit=Regex.Match(key,@"(?:\A|/)(?:Lang/(?<lang>[^/]+)|Localize/CN|LLC_zh-CN)/(?<rel>.+\.json)\z",RegexOptions.IgnoreCase);
                bool single=files.Count==1&&Fs.Eq.Equals(Path.GetExtension(m.Origin),".json");
                if(!hit.Success&&!single)continue;
                string name=hit.Groups["lang"].Value;
                if(name!=""&&!Fs.Eq.Equals(name,"LLC_zh-CN")&&!Fs.Eq.Equals(name,"CN")&&!Fs.Eq.Equals(LanguageDir(),LangRoot+name+"/")){
                    m.Warnings.Add("跳过非当前语言 · "+name);continue;
                }
                string rel=hit.Success?hit.Groups["rel"].Value:key;
                if(single&&Fs.Eq.Equals(Path.GetFileName(Path.GetDirectoryName(m.Origin)),"PersonalityVoiceDlg"))rel="PersonalityVoiceDlg/"+rel;
                PlainTable(m,item.Value,rel,paths);
            }
            found=true;files.Remove(key);
        }
        return found;
    }
    sealed class TextField {
        public string Id,Field,Before,After;
        public int Level;
        public string Key {get{return Id+" · "+(Level==0?"":"等级 "+Level+" · ")+Field;}}
    }
    static IEnumerable<TextField> PatchFields(Row spec,string name){
        var edits=TextList(spec,name);
        Fs.Need(edits.Length>0&&edits.Length<=32768,"每张表限 1–32768 项");
        foreach(var e in edits.Cast<Row>()){
            var x=new TextField{Id=Val(e,"id"),Field=Val(e,"field"),Level=e.ContainsKey("level")?Convert.ToInt32(e["level"]):0};
            Fs.Need(SafeField(x.Id,x.Field)&&
                x.Level>=0&&x.Level<=99&&e.ContainsKey("from")&&e["from"] is string&&e.ContainsKey("to")&&e["to"] is string,"需要有效的 id、field、from 和 to");
            x.Before=(string)e["from"];x.After=(string)e["to"];
            Fs.Need(x.Before.Length<=8192&&x.After.Length<=8192&&!String.IsNullOrWhiteSpace(x.After),"替换文字为空或过长");
            yield return x;
        }
    }
    static IEnumerable<TextField> IndexFields(Row spec,string name){
        foreach(var e in (Row)spec[name]){
            string[] binding=IndexBindings[Path.GetFileName(name)+"|"+e.Key].Split('|');
            yield return new TextField{Id=binding[0],Level=Int32.Parse(binding[1]),Field=e.Key.Split('.').Last(),After=(string)e.Value};
        }
    }
    sealed class TextTable {
        public byte[] Original;
        public Row Doc;
        public Dictionary<string,Row> Fields=new Dictionary<string,Row>();
        public TextTable(string path,string digest){
            Fs.Safe(path);Fs.Need(new FileInfo(Fs.Io(path)).Length<8388608,"汉化文件过大");
            Original=File.ReadAllBytes(Fs.Io(path));Fs.Need(Fs.Hash(Original)==digest,"汉化文件已变化");
            Doc=Manager.Doc(Fs.Utf.GetString(Original).TrimStart('\uFEFF'));
        }
        public MergeSource Read(string target,string hash,string patch){
            var result=new MergeSource();
            var original=TextList(Doc,"dataList").Cast<Row>().ToArray();
            var lookup=original.ToLookup(r=>Val(r,"id"),StringComparer.Ordinal);
            string known;
            var edits=new List<TextField>();
            if(K15Patches.TryGetValue(DefaultTable(target),out known)&&hash==known){
                var updated=TextList(Manager.Doc(Fs.Utf.GetString(MergeK15(target,Original,patch)).TrimStart('\uFEFF')),"dataList").Cast<Row>().ToArray();
                for(int i=0;i<original.Length;i++){
                    var row=original[i];var after=updated[i];
                    var levels=Entries(row,"levelList").ToList();var next=Entries(after,"levelList").ToList();
                    for(int j=-1;j<levels.Count;j++){
                        var r=j<0?row:levels[j];var t=j<0?after:next[j];
                        foreach(string field in new[]{"name","dlg"})if(Val(r,field)!=Val(t,field))
                            edits.Add(new TextField{Id=Val(row,"id"),Field=field,Level=j<0?0:Convert.ToInt32(r["level"]),After=(string)t[field]});
                    }
                }
            }else{
                Fs.Need(new FileInfo(Fs.Io(patch)).Length<16777216,"汉化补丁过大");
                byte[] bytes=File.ReadAllBytes(Fs.Io(patch));
                Fs.Need(Fs.Hash(bytes)==hash,"文字补丁已改变");
                bool indices=hash==ReviewedIndices;
                var files=ParseTextSpec(Fs.Utf.GetString(bytes).TrimStart('\uFEFF'),indices);
                string k=files.Keys.Single(f=>RelativeTable(f,indices)==TableKey(target));
                edits.AddRange(indices?IndexFields(files,k):PatchFields(files,k));
            }
            foreach(var x in edits){
                Fs.Need(lookup[x.Id].Count()==1,"ID 缺失或重复 · "+x.Id);
                var row=lookup[x.Id].Single();
                if(x.Level>0){
                    var levels=Entries(row,"levelList").Where(r=>Val(r,"level")==x.Level.ToString()).ToList();
                    Fs.Need(levels.Count==1,"技能等级不匹配 · "+x.Key);row=levels[0];
                }
                Fs.Need(row.ContainsKey(x.Field)&&row[x.Field] is string,"缺少字段 · "+x.Key);
                string old=(string)row[x.Field];
                if(old==x.After)continue;
                Fs.Need(x.Before==null||old==x.Before||(Manager.Simple(old)!=""&&Manager.Simple(old)==Manager.Simple(x.Before)),"原文与补丁版本不同 · "+x.Key);
                Fields[x.Key]=row;
                string prior;
                Fs.Need(!result.Edits.TryGetValue(x.Key,out prior)||prior==x.After,"包内同一字段有不同改动 · "+x.Key);
                result.Edits[x.Key]=x.After;
            }
            return result;
        }
        public byte[] Apply(Dictionary<string,string> changes){
            foreach(var x in changes)Fields[x.Key][x.Key.Split(' ').Last()]=x.Value;
            return changes.Count==0?Original:Fs.Utf.GetBytes(Fs.Encode(Doc));
        }
    }
    string LiveTextBase(string target,out bool drifted){
        drifted=false;
        string livePath=GP(target);
        var rec=Installed.Files.FirstOrDefault(t=>Fs.Eq.Equals(t.Target,target));
        if(rec!=null){
            string liveHash=Fs.Actual(livePath);
            if(liveHash!=null&&liveHash!=rec.Hash){
                drifted=true;
                return livePath;
            }
        }
        return BaseText(target);
    }
    void TextLines(ContentReport report,Part part){
        string file=BaseText(part.Target);string hash=Fs.Actual(file);
        Fs.Need(hash!=null,"未安装相应零协会汉化");
        var table=new TextTable(file,hash);
        var source=table.Read(part.Target,part.Hash,CheckedPart(part));
        foreach(var x in source.Edits){
            string[] info=x.Key.Split(' ');
            int count=report.Lines.Count;
            LineDiff(report,part.Target,info[0],Path.GetFileName(part.Target)+" · "+x.Key,
                Val(table.Fields[x.Key],info.Last()),x.Value,part.Hash==ReviewedIndices?"LCJE · 按 ID 核对":"逐项合并");
            if(report.Lines.Count>count)report.Lines.Last().MergeField=x.Key;
        }
    }
}
}
