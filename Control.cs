using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
namespace Lmm {
public class VerifiedInstall {
    public string Hash="";
    public Dictionary<string,string> Files=new Dictionary<string,string>(),Cache=new Dictionary<string,string>();
}
public partial class Manager {
    static Dictionary<string,VerifiedInstall> Catalog(){
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Lmm.catalog.json"))
        using(var r=new StreamReader(s))return Fs.Json().Deserialize<Dictionary<string,VerifiedInstall>>(r.ReadToEnd());
    }
    public static bool Eligible(Mod m){return m.Owner==Registered&&Catalog().ContainsKey(m.Folder);}
    static string Evidence(string key){return key=="PurpleTear10415"?Plugins+key+"/.pt10415-manifest.json":key+".Backup/installed.json";}
    void ReadAdoptions(){
        foreach(var item in Db.Items.Where(x=>x.Adopted))Fs.Need(Fs.Eq.Equals(Game,item.AdoptGame)&&Fs.Eq.Equals(Cache,item.AdoptCache),"接管回执路径不符");
        // Single atomic library.json write creates both the catalogue entry and its initial, immutable ownership evidence.
        foreach(var m in Db.Items.Where(x=>x.Adopted&&!Installed.Accepted.Contains(x.Id))){
            Installed.Game=Game;Installed.Cache=Cache;Installed.Accepted.Add(m.Id);
            Include(Installed.Snapshot,m.Id);Installed.Snapshot.On.Add(m.Id);
            Installed.Files.AddRange(m.Parts.Select(p=>new Record{Id=m.Id,Target=p.Target,Hash=p.Hash,Original=p.Original}));
        }
    }
    bool OwnFolder(string folder){return Db.Items.Any(x=>x.Adopted&&Fs.Eq.Equals(x.Folder,folder));}
    public Mod Adopt(string id,bool confirm){
        using(Lock()){
            Closed();var a=Scan();
            Fs.Need(a.GameReady&&!a.Pending&&a.Issues.Count==0,"部署环境异常，请先处理诊断");
            var m=a.External.SingleOrDefault(x=>x.Id==id);
            Fs.Need(m!=null&&Eligible(m)&&!OwnFolder(m.Folder)&&!m.Blocked,"仅可接管有受支持收据的安装");
            var spec=Catalog()[m.Folder];m.Evidence=Evidence(m.Folder);string physical=GP(m.Evidence);
            var proof=ReadMap(physical);string hash=Fs.Sha(physical);
            Fs.Need(Fs.Eq.Equals(m.Folder=="PurpleTear10415"?hash:Get(proof,"manifest"),spec.Hash),"外部版本不在核验清单中");
            var extras=a.External.Any(x=>x!=m&&Fs.Eq.Equals(x.Folder,m.Folder));
            Fs.Need(!extras&&m.Claims.Where(k=>k!=m.Evidence).OrderBy(x=>x,Fs.Eq).SequenceEqual(spec.Files.Keys.OrderBy(x=>x,Fs.Eq),Fs.Eq),"含未登记或缺失文件，不能接管");
            var backups=new Dictionary<string,string>();
            foreach(var kv in spec.Files){
                string path=Target(kv.Key),actual=Fs.Actual(path);string orig=null;
                bool editable=kv.Key==Plugins+"PurpleTear10415/config.json"||kv.Key==Plugins+"CertainSinclair/Voice/mapping.json";
                Fs.Need(actual!=null&&(actual==kv.Value||editable),"已安装内容不匹配 · "+kv.Key);
                if(editable&&actual!=kv.Value)m.Warnings.Add("保留用户配置 · "+Path.GetFileName(path));
                if(spec.Cache.ContainsKey(kv.Key)){
                    string token=Fs.Rel(Get(proof,"token"));Fs.Need(!token.Contains("/"),"备份编号不合法");
                    var old=GP(m.Folder+".Backup/"+token+"/"+spec.Cache[kv.Key]);
                    orig=Vanilla[kv.Key.Substring(6)];Fs.Need(Fs.Actual(old)==orig,"原始缓存备份不符");
                    backups[old]=orig;
                }
                backups[path]=actual;
                m.Parts.Add(new Part{Source=kv.Key,Hash=actual,Target=kv.Key,Original=orig,Size=new FileInfo(path).Length});
            }
            m.Count=m.Parts.Count;m.Bytes=m.Parts.Sum(p=>p.Size);
            m.AdoptGame=Game;m.AdoptCache=Cache;m.Id="owned-"+m.Folder;m.EvidenceHash=hash;Recognize(m,null);
            m.Note="原收据和备份保留在游戏目录。停用后仅移除已核验文件并恢复原缓存。";
            if(!confirm)return m;
            Closed();backups[physical]=hash;
            foreach(var entry in backups)Keep(entry.Key,entry.Value);
            Publish(m,null);
            Closed();foreach(var entry in backups)Fs.Need(Fs.Actual(entry.Key)==entry.Value,"备份期间文件变化，接管中止");
            m.Owner="managed";Db.Items.Add(m);Include(Db.Current,m.Id);Db.Current.On.Add(m.Id);
            Persist();ReadAdoptions();return m;
        }
    }
    static string EditIni(string ini,bool? value,out bool? current){
        string nl=ini.Length==0||ini.Contains("\r\n")?"\r\n":"\n";
        var lines=ini.Split('\n').ToList();int section=-1,line=-1;bool inside=false;
        current=null;
        for(int i=0;i<lines.Count;i++){
            var t=lines[i].Trim();
            if(t.StartsWith("[")){
                inside=Fs.Eq.Equals(t,"[Logging.Console]");
                if(inside){Fs.Need(section<0,"重复控制台配置段");section=i;}
            }else if(inside&&Regex.IsMatch(t,@"(?i)^enabled\s*=")){
                Fs.Need(line<0,"重复的控制台开关");
                var match=Regex.Match(t,@"(?i)^enabled\s*=\s*(true|false)\s*(?:[#;].*)?$");
                Fs.Need(match.Success,"未知控制台开关格式");current=Boolean.Parse(match.Groups[1].Value);line=i;
            }
        }
        if(!value.HasValue)return ini;
        string flag=value.Value?"true":"false";
        if(section<0)return ini+(ini==""||ini.EndsWith("\n")?"":nl)+"[Logging.Console]"+nl+"Enabled = "+flag+nl;
        if(line<0){
            int start=ini.IndexOf('\n',lines.Take(section).Sum(x=>x.Length+1));
            return start<0?ini+nl+"Enabled = "+flag+nl:ini.Insert(start+1,"Enabled = "+flag+nl);
        }
        lines[line]=Regex.Replace(lines[line],@"(?i)^(\s*enabled\s*=\s*)(true|false)","$1"+flag);
        return String.Join("\n",lines);
    }
    public bool? ConsoleStatus(){
        var path=GP(Config+"BepInEx.cfg");bool? current;
        if(!File.Exists(path))return null;EditIni(Fs.Small(path),null,out current);return current;
    }
    public void ConsoleSwitch(bool on){
        using(Lock()){
            Closed();var a=Scan();Fs.Need(a.GameReady&&a.Doorstop&&a.Bep&&a.Issues.Count==0,"加载器未就绪");
            var path=GP(Config+"BepInEx.cfg");var before=Fs.Actual(path);
            var raw=before==null?new byte[0]:File.ReadAllBytes(path);bool? current;
            var bom=raw.Take(3).SequenceEqual(new byte[]{239,187,191});
            var value=Fs.Utf.GetString(raw).TrimStart('\uFEFF');
            var encoded=Fs.Utf.GetBytes((bom?"\uFEFF":"")+EditIni(value,on,out current));
            if(encoded.SequenceEqual(raw))return;
            if(before!=null)Keep(path,before);
            var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";Fs.Write(tmp,encoded);
            try{
                Closed();Fs.Need(Fs.Actual(path)==before&&Fs.Sha(tmp)==Fs.Hash(encoded),"配置发生变化");
                Fs.Save(FileAt("console/"+Guid.NewGuid().ToString("N")+".json"),new{before,after=Fs.Hash(encoded)});
                if(before==null)File.Move(tmp,path);else File.Replace(tmp,path,null);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
}
}
