using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using Row=System.Collections.Generic.Dictionary<string,object>;
namespace Lmm {
public class ContentReport {
    public List<BankReport> Banks=new List<BankReport>();
    public List<Recording> Lines=new List<Recording>();
    public List<string> Notes=new List<string>();
}
public partial class Manager {
    public static bool HasContent(Mod item){
        return !item.Locked&&item.Parts.Any(p=>VoiceBank(p)||TextTarget(p.Target)||Voice(p.Target)||
            p.Target.EndsWith(".fsb",StringComparison.OrdinalIgnoreCase)||p.Target.EndsWith("mapping.json")||p.Target.EndsWith("Text.dll"));
    }
    static string Val(Row row,string key){
        object v;return row!=null&&row.TryGetValue(key,out v)?Convert.ToString(v):"";
    }
    static string Simple(string text){return Regex.Replace(text??"",@"</?(?:color|size|b|i)(?:=[^>]{1,70})?>","",RegexOptions.IgnoreCase).Trim();}
    string BaseText(string target){
        string path=GP(target);
        var rec=Installed.Files.FirstOrDefault(t=>t.Target==target);
        if(rec!=null&&Fs.Digest(rec.Original)){
            path=Blob(rec.Original);
            Fs.Need(Fs.Actual(path)==rec.Original,"汉化原件备份不可用");
        }
        return path;
    }
    static Row Doc(string json){return Fs.Json().DeserializeObject(json) as Row;}
    static IEnumerable<Row> Entries(Row obj,string key){
        if(obj==null||!obj.ContainsKey(key)||!(obj[key] is object[]))return Enumerable.Empty<Row>();
        return ((object[])obj[key]).OfType<Row>();
    }
    static void LineDiff(ContentReport result,string target,string key,string label,string before,string after,string evidence){
        if(before==after||String.IsNullOrWhiteSpace(after))return;
        result.Lines.Add(new Recording{Target=target,Key=key,Role=RoleFor(key),Label=label,Before=before,After=after,Evidence=evidence});
    }
    // Notes from a mod archive are reference material. They must never become deployment targets.
    static bool Companion(string name){
        return (Has(name,"LCJE")&&name.EndsWith("/文本.json",StringComparison.OrdinalIgnoreCase))||
            Path.GetFileName(name)=="替换气泡文本汇总.txt";
    }
    static List<string[]> ArchiveNotes(Mod m){
        var notes=new List<string[]>();
        if(!String.IsNullOrEmpty(m.Location)&&Directory.Exists(m.Location)){
            foreach(var path in Fs.Walk(m.Location).Where(f=>Companion(f.Replace('\\','/'))).Take(4)){
                if(new FileInfo(path).Length<=262144)notes.Add(new[]{Path.GetFileName(path),Fs.Small(path)});
            }
        }
        if(notes.Count!=0||!m.Origin.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)||!File.Exists(m.Origin))return notes;
        Fs.Safe(m.Origin);
        using(var zip=ZipFile.Open(m.Origin,ZipArchiveMode.Read,Encoding.GetEncoding(936))){
            foreach(var e in zip.Entries.Where(e=>Companion(e.FullName.Replace('\\','/'))).Take(4)){
                if(e.Length>262144)continue;
                using(var s=e.Open())using(var r=new StreamReader(s,Fs.Utf)){
                    var buffer=new char[262145];int n=r.ReadBlock(buffer,0,buffer.Length);
                    if(n<buffer.Length)notes.Add(new[]{e.Name,new string(buffer,0,n)});
                }
            }
        }
        return notes;
    }
    void ReferenceLines(ContentReport result,Mod mod){
        foreach(var pair in ArchiveNotes(mod)){
            if(pair[0].EndsWith(".txt")){
                foreach(string line in pair[1].Split('\n')){
                    var fields=line.Trim().Split(new[]{'：'},2);
                    if(fields.Length!=2||fields[0].Length>=45)continue;
                    var trigger=TriggerLabels.FirstOrDefault(t=>t.Value==fields[0]||t.Key=="battle_select"&&fields[0]=="战斗中选中人格"||
                        t.Key=="battle_kill"&&fields[0]=="击杀敌方");
                    string role=mod.Parts.Any(p=>p.Target.StartsWith("cache/18032581"))?"11015":"";
                    string key=role!=""&&trigger.Key!=null?trigger.Key+"_"+role+"_1":fields[0];
                    LineDiff(result,"",key,"原包说明 · "+fields[0],"",fields[1],"手动替换 · 未托管");
                }
                continue;
            }
            if(mod.Parts.Any(p=>p.Hash==ReviewedIndices))continue;
            string json=Regex.Replace(pair[1],@"(""(?:\\.|[^""\\])*"")|,\s*(?=[}\]])",x=>x.Groups[1].Value);
            var spec=Doc(json);
            foreach(var entry in spec){
                string rel=entry.Key.Replace('\\','/');
                if(!Regex.IsMatch(rel,@"\ALLC_zh-CN/(?:BattleSpeechBubbleDlg|BattleKeywords|Bufs|Skills_personality-[0-9]{2}|PersonalityVoiceDlg/Voice_[a-zA-Z0-9_]+)\.json\z"))continue;
                string file=BaseText("LimbusCompany_Data/Lang/"+rel);
                var rows=File.Exists(file)?Entries(Doc(Fs.Small(file)),"dataList").ToArray():new Row[0];
                foreach(var edit in (Row)entry.Value){
                    var hit=Regex.Match(edit.Key,@"^dataList\[(\d{1,5})\](?:\.levelList\[(\d{1,3})\])?\.(name|dlg|desc)$");
                    if(!hit.Success||!(edit.Value is string))continue;
                    var row=rows.ElementAtOrDefault(int.Parse(hit.Groups[1].Value));
                    string id=Val(row,"id");
                    if(hit.Groups[2].Success)row=Entries(row,"levelList").ElementAtOrDefault(int.Parse(hit.Groups[2].Value));
                    LineDiff(result,"",id==""?edit.Key:id,Path.GetFileName(rel)+" · "+edit.Key,Val(row,hit.Groups[3].Value),(string)edit.Value,"LCJE 索引对照 · 未托管");
                }
            }
        }
    }
    static readonly Dictionary<string,string> TriggerLabels=new Dictionary<string,string>{
        {"battle_select","战斗选中"},{"battle_endcommand","进行攻击"},{"battle_break","自身混乱"},{"battle_enemy_break","敌方混乱"},
        {"battle_kill","击杀"},{"battle_dead","阵亡"},{"battle_clear","战斗胜利"},{"battle_clear_ex","EX 胜利"},
        {"battle_defeat","战斗失败"},{"battle_special","特殊演出"},{"battle_s1","一技能"},{"battle_s2","二技能"},
        {"battle_s3","三技能"},{"formation","编入队伍"},{"battleentry","进入战斗"},{"smalltalk","闲聊"},
        {"choice_success_p","判定成功"},{"choice_fail_n","判定失败"},{"get","获得人格"},{"gacksung","人格觉醒"}
    };
    public static string TriggerName(string key){
        string trigger=Regex.Replace(key??"",@"_\d{5}(?:[_-].*)?$","");
        string label;return TriggerLabels.TryGetValue(trigger,out label)?label:trigger;
    }
    void CaptionLookup(IEnumerable<Recording> rows){
        var list=rows.Where(r=>!String.IsNullOrEmpty(r.Key)&&VoiceRole.IsMatch(r.Key)).ToList();
        if(list.Count==0)return;
        string folder=GP(ChineseDir+"PersonalityVoiceDlg");
        if(!Directory.Exists(folder))return;
        Fs.Safe(folder);
        var ids=new HashSet<string>(list.Select(t=>VoiceRole.Match(t.Key).Value));
        var entries=new Dictionary<string,Row>();
        foreach(var path in Directory.GetFiles(folder,"Voice_*.json").Where(f=>ids.Contains(VoiceRole.Match(Path.GetFileName(f)).Value)).Take(60)){
            string src=BaseText(ChineseDir+"PersonalityVoiceDlg/"+Path.GetFileName(path));
            foreach(var line in Entries(Doc(Fs.Small(src)),"dataList"))entries[Val(line,"id")]=line;
        }
        foreach(var t in list){
            Row line;
            if(!entries.TryGetValue(t.Key,out line))continue;
            if(String.IsNullOrEmpty(t.Label))t.Label=Val(line,"desc");
            if(String.IsNullOrEmpty(t.Before))t.Before=Simple(Val(line,"dlg"));
        }
    }
    static string MappedId(string trigger,string role){
        if(trigger=="choice_success")return "choice_success_p_"+role+"_2";
        if(Regex.IsMatch(trigger,@"^smalltalk_[1-5]$"))return "smalltalk_"+role+"_"+trigger.Last();
        if(Regex.IsMatch(trigger,@"^(get|lobby_morning|lobby_noon|lobby_night|neglect|gacksung)$"))return trigger+"_"+role+"_1";
        string key=trigger=="battle_entry"?"battleentry":trigger=="choice_fail"?"choice_fail_n":trigger=="formation"?trigger:"battle_"+trigger;
        return TriggerLabels.ContainsKey(key)?key+"_"+role+"_1":trigger;
    }
    void Mappings(ContentReport result,Mod mod,Part mapping,HashSet<string> used){
        var doc=Doc(Fs.Small(CheckedPart(mapping)));
        if(doc==null||!doc.ContainsKey("slots"))return;
        foreach(var group in new[]{"slots","cutscenes"}){
            if(!doc.ContainsKey(group)||!(doc[group] is Row))continue;
            bool scene=group=="cutscenes";
            foreach(var slot in (Row)doc[group]){
                var value=slot.Value as Row;
                if(value==null||Val(value,"mode")=="disabled"||Val(value,"enabled")=="False")continue;
                foreach(var e in Entries(value,scene?"cues":"entries")){
                    string id=Val(e,"id");if(id=="")continue;
                    var wav=mod.Parts.FirstOrDefault(p=>String.Equals(Path.GetFileName(p.Target),id+".wav",StringComparison.OrdinalIgnoreCase));
                    if(wav!=null)used.Add(wav.Target);
                    string key=mod.Folder=="CertainSinclair"?MappedId(slot.Key,"11018"):slot.Key;
                    result.Lines.Add(new Recording{Key=key,Role=RoleFor(key),Target=wav==null?mapping.Target:wav.Target,
                        Label=Val(value,scene?"title":"label")+" · "+id,After=Val(e,"captionEnabled")=="False"?"字幕关闭":Val(e,"text"),
                        Evidence=scene?"演出配置":"语音配置"});
                }
            }
        }
    }
    // These rows describe exact, reviewed builds of our own plugins. Unknown builds
    // get no guessed replacement strings. Runtime conditions may still skip an edit.
    const string SinclairTextHash="0bcd68e5e13792b7d6bae850c2bc638ccde66d37621c0812da514abe7e1259e1";
    const string BariTextHash="70ac67c03a21fe71b0957b2c637d7312db64364ff9652c7ebb012ff217d1e7eb";
    const string BariVoiceHash="6acf25c5ee520ba055a464a450c658b43748df761098637ebb8403b916df4e8a";
    void RuntimeNames(ContentReport output,Part part){
        bool sin=part.Hash==SinclairTextHash;
        if(!sin&&part.Hash!=BariTextHash){
            output.Notes.Add("未登记的文本插件无法从文件名确认替换内容。");return;
        }
        CheckedPart(part);
        string id=sin?"11018":"10414";
        Action<string,string,string,string> edit=(key,type,before,after)=>{
            if(before==after)return;
            output.Lines.Add(new Recording{Target=part.Target,Role=RoleFor(id),Key=key,Label=type,Before=before,After=after,Evidence="插件规则 · 原文匹配时"});
        };
        edit(id,"人格称号",sin?"醉手夜客":"脑叶公司E.G.O::\n余香·孤独",sin?"阿布拉克萨斯战车":"白月骑士-巴里");
        string[] from=sin?new[]{"前旋斩","取","真镇终斩","醉影步","真-真镇终斩","醉睡浪浪"}:
            new[]{"砰。砰。","自空虚中绽放的芬芳","盛放","艺·观·时","无尽的故事","恍惚的终局"};
        string[] to=sin?new[]{"纵斩","连斩","堑壕战特化交战枪术","醉影步","真-真镇终斩","醉睡浪浪·星"}:
            new[]{"龙泉","赤红之箭","秋莲-绝华","水之镜","星之轨迹","满月"};
        for(int i=0;i<6;i++)edit(id+"0"+(i+1),"技能名称",from[i],to[i]);
        foreach(string suffix in new[]{"01","11"})edit(id+suffix,"被动名称",sin?"醉手的教导":"不凋花",sin?"长柄斧与手半剑":"白月骑士");
        edit(id+"02","被动名称",sin?"于这浓烈的陈年浊酒之中…会有澄明的真髓浮现吧。":"无法填满的空虚",
            sin?"若倾听自己的内在，并抓住那声音的表象的话…":"来自忘川的遗物");
        edit(id+"21","被动名称",sin?"烂醉修行":"春之诞",sin?"空降特战部队-阿布拉克萨斯战车":"于群星中铭刻而成的启明星");
        foreach(string group in new[]{"状态名称","关键词"}){
            if(sin){
                edit("DrunkAwakeningAlly",group,"精神觉醒[醉意]","心-某个辛克莱");
                edit("SipOfAlcoholAlly",group,"小酌（真）","本影 禁制解除");
                edit("Hoegwangbanjo",group,"浪浪","印记-未来显现");
            }else{
                edit("BulletGodok",group,"弹药-孤独","电子加速轨道");
                edit("AlriuneEGOThey",group,"余香","未来之河");
                edit("AlriuneEGOWe",group,"花瓣","月华-望");
                foreach(var key in new[]{"GodokPanicType","Godok_Lowmorale","Godok_Panic","GodokPanicType_Sub","GodokPanicType_Main"})
                    edit(key,group,"孤独","忘川");
            }
        }
        if(sin)edit("SamjaeGeombeop","界面显示","浪浪剑法","长柄斧与手半剑");
        output.Notes.Add("插件名称对照按已核对版本列出。运行时可能跳过，描述和动态拼接文本未全部列出。");
    }
    static void BariMapping(ContentReport output,Mod item,HashSet<string> used){
        string[] labels={"select","endcommand","break","enemy_break","kill","dead","clear","clear_ex","defeat"};
        for(int i=0;i<labels.Length;i++){
            var wav=item.Parts.FirstOrDefault(f=>f.Target.EndsWith("/bari_10414_"+i.ToString("00")+".wav"));
            if(wav==null)continue;
            var id=MappedId(labels[i],"10414");used.Add(wav.Target);
            output.Lines.Add(new Recording{Key=id,Target=wav.Target,Role=RoleFor(id),Label=TriggerName(id)+" · "+Path.GetFileName(wav.Target),
                Evidence="巴里语音映射"});
        }
    }
    public ContentReport Content(Mod mod){
        var result=new ContentReport{Banks=VoiceReports(mod)};
        var used=new HashSet<string>(Fs.Eq);
        foreach(var p in mod.Parts){
            try{
                if(p.Hash==BariVoiceHash){CheckedPart(p);BariMapping(result,mod,used);}
                if(p.Target.EndsWith("Text.dll"))RuntimeNames(result,p);
                if(TextTarget(p.Target))TextLines(result,p);
                if(p.Target.EndsWith("/mapping.json",StringComparison.OrdinalIgnoreCase))Mappings(result,mod,p,used);
            }catch(Exception e){result.Notes.Add(Path.GetFileName(p.Target)+" · "+e.Message);}
        }
        if(result.Banks.Count>0)try{ReferenceLines(result,mod);}catch(Exception e){result.Notes.Add("原包附文无法核对 · "+e.Message);}
        foreach(var p in mod.Parts.Where(f=>Voice(f.Target)&&!used.Contains(f.Target))){
            string key=Path.GetFileNameWithoutExtension(p.Target);
            result.Lines.Add(new Recording{Target=p.Target,Key=key,Role=RoleFor(key),Label=Path.GetFileName(p.Target),Evidence="独立音频 · 触发未核实"});
        }
        foreach(var part in mod.Parts.Where(f=>f.Target.EndsWith(".fsb",StringComparison.OrdinalIgnoreCase))){
            try{
                var clips=ReadClips(CheckedPart(part));
                for(int i=0;i<clips.Count;i++)result.Lines.Add(new Recording{Key=clips[i].Name,Role=IsLei(mod)?"10512 默尔索":RoleFor(clips[i].Name),
                    Label=Path.GetFileName(part.Target)+"  ·  "+clips[i].Seconds.ToString("0.00")+"s",Target=part.Target,
                    Evidence="独立录音 · 触发未核实",Index=i,NewSec=clips[i].Seconds});
            }catch(Exception e){result.Notes.Add("独立录音无法核对 · "+e.Message);}
        }
        try{CaptionLookup(result.Banks.SelectMany(b=>b.Clips).Concat(result.Lines.Where(r=>r.Target.EndsWith(".wav")||r.Target==""&&r.Evidence.StartsWith("手动"))));}
        catch(Exception){result.Notes.Add("部分本机汉化无法读取，仅显示录音 ID。");}
        return result;
    }
}
}
