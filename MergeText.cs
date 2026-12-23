using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Row=System.Collections.Generic.Dictionary<string,object>;

namespace Lmm {
public partial class Manager {
    static bool TextTarget(string path){
        return path.StartsWith(ChineseDir,StringComparison.Ordinal)&&Regex.IsMatch(path.Substring(ChineseDir.Length),
            @"\A(?:BattleSpeechBubbleDlg|BattleKeywords|Bufs|Skills_personality-(?:0[1-9]|1[0-2])|PersonalityVoiceDlg/Voice_[a-zA-Z0-9_]{1,90})\.json\z");
    }
    static Row ParseTextSpec(string raw,bool indices){
        if(indices)return Doc(Regex.Replace(raw,@"(""(?:\\.|[^""\\])*"")|,\s*(?=[}\]])",x=>x.Groups[1].Value));
        var data=Doc(raw);
        Fs.Need(Val(data,"format")=="LMM.Text.1"&&data.ContainsKey("files")&&data["files"] is Row,"需要 LMM.Text.1 字段补丁，不能整表覆盖");
        return (Row)data["files"];
    }
    static string TextPath(string path,bool indices){
        string key=indices?"LimbusCompany_Data/Lang/"+path.Replace('\\','/'):ChineseDir+path;
        Fs.Need(TextTarget(key),"汉化表路径不受支持 · "+path);return key;
    }
    static void AddTextSpec(Mod m,string file,Dictionary<string,string> paths,bool indices){
        Fs.Need(new FileInfo(file).Length<=524288,"汉化补丁过大");
        string hash=Fs.Sha(file);
        Fs.Need(!indices||hash==ReviewedIndices,"未核对的索引补丁");
        var files=ParseTextSpec(Fs.Small(file),indices);
        Fs.Need(files.Count>0&&files.Count<=32,"汉化表数量异常");
        foreach(var k in files.Keys){
            var target=TextPath(k,indices);var name=Path.GetFileNameWithoutExtension(target);
            var label=name=="BattleKeywords"?"关键词":name=="Bufs"?"状态":name.StartsWith("Skills_")?"技能":name.StartsWith("Voice_")?"语音台词":"战斗气泡";
            if(!indices)PatchFields(files,k).ToList();
            Add(m,target,file,hash,null,paths,true);
            Component(m,"llc-"+name,label,"零协会汉化","自动合并文字，互不覆盖",false).Targets.Add(target);
        }
    }
    sealed class TextField {
        public string Id,Field,Before,After;
        public int Level;
        public string Key {get{return Id+" · "+(Level==0?"":"等级 "+Level+" · ")+Field;}}
    }
    static IEnumerable<TextField> PatchFields(Row spec,string name){
        var edits=TextList(spec,name);
        Fs.Need(edits.Length>0&&edits.Length<=2048,"每张表限 1–2048 项");
        foreach(var e in edits.Cast<Row>()){
            var x=new TextField{Id=Val(e,"id"),Field=Val(e,"field"),Level=e.ContainsKey("level")?Convert.ToInt32(e["level"]):0};
            Fs.Need(Regex.IsMatch(x.Id,@"\A[a-zA-Z0-9_.-]{1,120}\z")&&new[]{"name","dlg","desc"}.Contains(x.Field)&&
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
            Fs.Safe(path);Fs.Need(new FileInfo(path).Length<8388608,"汉化文件过大");
            Original=File.ReadAllBytes(path);Fs.Need(Fs.Hash(Original)==digest,"汉化文件已变化");
            Doc=Manager.Doc(Fs.Utf.GetString(Original).TrimStart('\uFEFF'));
        }
        public MergeSource Read(string target,string hash,string patch){
            var result=new MergeSource();
            var original=TextList(Doc,"dataList").Cast<Row>().ToArray();
            var lookup=original.ToLookup(r=>Val(r,"id"),StringComparer.Ordinal);
            string known;
            var edits=new List<TextField>();
            if(K15Patches.TryGetValue(target,out known)&&hash==known){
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
                Fs.Need(new FileInfo(patch).Length<=524288,"汉化补丁过大");
                byte[] bytes=File.ReadAllBytes(patch);
                Fs.Need(Fs.Hash(bytes)==hash,"文字补丁已改变");
                bool indices=hash==ReviewedIndices;
                var files=ParseTextSpec(Fs.Utf.GetString(bytes).TrimStart('\uFEFF'),indices);
                string k=files.Keys.Single(f=>TextPath(f,indices)==target);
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
                Fs.Need(x.Before==null||old==x.Before,"原文与补丁版本不同 · "+x.Key);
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
