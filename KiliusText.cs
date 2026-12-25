using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lmm {
public partial class Manager {
    // The K15 tables are patches, never replacement files. Only these five
    // reviewed inputs can participate and each has a separate switch.
    const string ChineseDir="LimbusCompany_Data/Lang/LLC_zh-CN/";
    static readonly Dictionary<string,string> K15Patches=new Dictionary<string,string>(StringComparer.Ordinal){
        {ChineseDir+"BattleKeywords.json","9004ed13a9253b70d46e687e2210ce311cfd4ec2bb024e6abd7521063e1a5f8c"},
        {ChineseDir+"Bufs.json","9004ed13a9253b70d46e687e2210ce311cfd4ec2bb024e6abd7521063e1a5f8c"},
        {ChineseDir+"Skills_personality-02.json","352dfcfaa325bae9199de4aea794ec7193a8d5840b91be849420a295d3ea44de"},
        {ChineseDir+"BattleSpeechBubbleDlg.json","cb0d3a8ff9f3a4387dc20e9624349133cc7afd29ae90ac57349812b6667564f1"},
        {ChineseDir+"PersonalityVoiceDlg/Voice_Faust_KumoRings_10215.json","821ef8f52bbb52a4b1322db5887fb0e5bcbba72fe7c4ebef7d9e2d01974e79ea"}
    };
    static bool IsK15Text(string target){return TextTarget(target)&&K15Patches.ContainsKey(DefaultTable(target));}
    void AddK15Text(Mod m,Dictionary<string,string> files,Dictionary<string,string> paths,string prefix){
        foreach(var entry in K15Patches){
            string name=Path.GetFileName(entry.Key);
            string label=name=="BattleKeywords.json"?"关键词":name=="Bufs.json"?"状态名称":
                name.StartsWith("Skills_")?"技能名称":name.StartsWith("Voice_")?"语音台词":"战斗气泡";
            string path;
            if(!files.TryGetValue(prefix+name,out path)){m.Warnings.Add("K15 缺少可选汉化 · "+label);continue;}
            string target=LanguageDir()+TableKey(entry.Key);
            Add(m,target,path,entry.Value,null,paths,true);
            Component(m,"llc-"+Path.GetFileNameWithoutExtension(name),label,"零协会汉化","自动合并文字，互不覆盖",false).Targets.Add(target);
        }
    }
    static object[] TextList(Dictionary<string,object> d,string key){
        object value;
        Fs.Need(d!=null&&d.ContainsKey(key),"缺少 "+key);
        d.TryGetValue(key,out value);
        Fs.Need(value is object[],key+" 结构不兼容");
        return (object[])value;
    }
    static byte[] MergeK15(string target,string source,string before,string patch){
        Fs.Need(Fs.Digest(before)&&Fs.Actual(patch)==K15Patches[DefaultTable(target)],"K15 文本补丁未通过校验");
        Fs.Safe(source);
        Fs.Need(new FileInfo(source).Length<8388608,"汉化文件过大");
        var input=File.ReadAllBytes(source);
        Fs.Need(Fs.Hash(input)==before,"汉化文件已变化");
        return MergeK15(target,input,patch);
    }
    static byte[] MergeK15(string target,byte[] input,string patch){
        var bytes=File.ReadAllBytes(patch);
        Fs.Need(Fs.Hash(bytes)==K15Patches[DefaultTable(target)],"K15 补丁已变化");
        var json=Fs.Json();
        string raw=Fs.Utf.GetString(input).TrimStart('\uFEFF');
        var doc=json.DeserializeObject(raw) as Dictionary<string,object>;
        var changes=json.DeserializeObject(Fs.Utf.GetString(bytes).TrimStart('\uFEFF')) as Dictionary<string,object>;
        bool skill=Path.GetFileName(target)=="Skills_personality-02.json";
        bool dialogue=target.EndsWith("Dlg.json")||target.Contains("PersonalityVoiceDlg/");
        string field=dialogue?"dlg":"name";
        var existing=TextList(doc,"dataList").OfType<Dictionary<string,object>>()
            .Where(r=>r.ContainsKey("id")).ToLookup(r=>Convert.ToString(r["id"]),StringComparer.Ordinal);
        int hit=0,changed=0;
        foreach(var edit in TextList(changes,"dataList").Cast<Dictionary<string,object>>()){
            string id=Convert.ToString(edit["id"]);
            if(dialogue&&!Regex.IsMatch(id,@"^battle_(select|endcommand|enemy_break|kill|break|dead|special|s3)_10215_"))continue;
            if(!existing.Contains(id))continue;
            Fs.Need(existing[id].Count()==1,"存在重复条目 "+id);
            var row=existing[id].First();
            var targets=skill?TextList(row,"levelList"):new object[]{row};
            foreach(var r in targets.Cast<Dictionary<string,object>>()){
                Fs.Need(r.ContainsKey(field)&&r[field] is string&&edit[field] is string,"条目结构变化 "+id);
                hit++;
                if(!String.Equals(r[field],edit[field])){r[field]=edit[field];changed++;}
            }
        }
        Fs.Need(hit>0,"没有对应条目");
        return changed==0?input:Fs.Utf.GetBytes(Fs.Encode(doc));
    }
    void CheckK15TextReceipt(Mod mod,Record item){
        Fs.Need(mod!=null&&mod.IsDirect&&item.PackageOriginal==null&&Fs.Digest(item.Original)&&!item.Link,"汉化回执无效");
        string hash=K15Patches[DefaultTable(item.Target)];
        Fs.Need(mod.Parts.Concat(mod.Previous).Any(f=>f.Target==item.Target&&f.Hash==hash),"找不到对应汉化补丁");
        string src=Blob(item.Original);
        if(!Fs.Exists(src))src=GP(item.Target);
        Fs.Need(Fs.Hash(MergeK15(item.Target,src,item.Original,Blob(hash)))==item.Hash,"汉化合并结果与回执不符");
    }
}
}
