using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lmm {
// View data only. Names and associations must never become claims or profile choices.
public sealed class IdentityLink {
    public string Id,Sinner,Category,Title,Kind,OptionId,Component;
    public string Label {get{return (Title==""?Id:Title)+" · "+Sinner;}}
    public string Full {get{return Category+"   "+Label+(Title==""?"":"   "+Id);}}
}

public partial class Manager {
    static readonly Regex KnownIdentity=new Regex(@"\A[124](?:0[1-9]|1[0-2])[0-9]{2}\z");
    static readonly Regex SlotIdentity=new Regex(@"(?<![0-9])[124](?:0[1-9]|1[0-2])[0-9]{2}(?![0-9])");
    static readonly Regex GuidIdentity=new Regex(@"(?:^|[._/-])([124](?:0[1-9]|1[0-2])[0-9]{2})(?=$|[._/-])");
    static readonly Regex IdentityFile=new Regex(@"\A(Personalities|Egos|(?:Personality|Identity|Character)?(?:Skins?|SkinItems?|Projections?|Appearances?)).*\.json\z",RegexOptions.IgnoreCase);
    static string IdentityType(string id){
        return id[0]=='4'?"外观投影":id[0]=='2'?"E.G.O":"人格";
    }
    Dictionary<string,string> IdentityNames(){
        var names=new Dictionary<string,string>();
        try{
            string directory=GP(LanguageDir().TrimEnd('/'));
            if(!Directory.Exists(Fs.Io(directory)))return names;
            // Also read split localization tables. Prefer the receipt's unmodified
            // copy when a deployed translation renames the target itself.
            var files=Directory.EnumerateFiles(Fs.Io(directory),"*.json").Select(Path.GetFileName)
                .Where(f=>IdentityFile.IsMatch(f)).OrderBy(f=>f.Length).ThenBy(f=>f,Fs.Eq);
            foreach(string f in files){
                try{
                    bool ego=f.StartsWith("Egos",StringComparison.OrdinalIgnoreCase);
                    bool personal=f.StartsWith("Personalities",StringComparison.OrdinalIgnoreCase);
                    foreach(var row in Entries(Doc(Fs.Small(BaseText(LanguageDir()+f))),"dataList")){
                        string id=Val(row,"id");
                        if(!KnownIdentity.IsMatch(id)||ego!=(id[0]=='2')||(!ego&&!personal&&id[0]!='4'))continue;
                        var title=Val(row,ego?"name":"title");
                        if(id[0]=='4'&&String.IsNullOrWhiteSpace(title)){
                            title=Val(row,"skinItemTitle");
                            if(String.IsNullOrWhiteSpace(title))title=Val(row,"name");
                            title=Regex.Replace(title,@"^\s*[\[【]外观投影[\]】]\s*","");
                            if(Sinners.Contains(title))continue;
                        }
                        title=Regex.Replace(Simple(title),@"\s+"," ").Replace(":: ","::");
                        if(title.Length>0&&title.Length<=128&&!title.Any(Char.IsControl)&&!names.ContainsKey(id))names[id]=title;
                    }
                }catch(Exception){/* A broken optional table must not hide the others. */}
            }
        }catch(Exception){/* Missing language pack or game directory. */}
        return names;
    }
    static string[] BundleIdentities(string path){
        var scan=new UnitySinner.TextureScan{IndexOnly=true};
        UnitySinner.ScanBundleSinners(path,null,scan);
        // An album or a shared skill sheet is not a set of skin replacements.
        if(scan.Ids.Count!=0)return scan.Complete&&scan.Ids.Count==1?scan.Ids.ToArray():new string[0];
        var ids=new HashSet<string>();
        UnitySinner.ScanBundleSinners(path,null,null,ids);
        return ids.Count==1?ids.ToArray():new string[0];
    }
    // Immutable library objects can be reused across refreshes in this process.
    // Never cache translated titles or choices, both may change independently.
    static readonly Dictionary<string,string[]> IdentityObjects=new Dictionary<string,string[]>();
    string[] PartIdentities(Part part,bool voice){
        if(!Fs.Digest(part.Hash)||part.Hash==part.Original)return new string[0];
        var path=Blob(part.Hash);
        var info=new FileInfo(Fs.Io(path));
        if(!info.Exists||info.Length>536870912)return new string[0];
        string key=(voice?part.Target+"|"+part.Original:"bundle")+"|"+path+"|"+info.Length+"|"+info.LastWriteTimeUtc.Ticks;
        string[] ids;
        lock(IdentityObjects)if(IdentityObjects.TryGetValue(key,out ids))return ids;
        if(voice){
            ids=VoiceChanges(part).Select(slot=>SlotIdentity.Match(slot)).Where(hit=>hit.Success)
                .Select(hit=>hit.Value).Distinct().OrderBy(s=>s).ToArray();
        }else ids=BundleIdentities(path);
        lock(IdentityObjects){
            if(IdentityObjects.Count>=4096)IdentityObjects.Clear();
            IdentityObjects[key]=ids;
        }
        return ids;
    }
    public Dictionary<string,List<IdentityLink>> Identify(bool includeVoice=true){
        var names=IdentityNames();
        var result=new Dictionary<string,List<IdentityLink>>();
        foreach(var mod in Db.Items){
            var links=new List<IdentityLink>();result[mod.Id]=links;
            if(mod.Blocked||mod.Loader)continue;
            Action<string,string,Option> add=(id,kind,opt)=>{
                if(!KnownIdentity.IsMatch(id))return;
                string option=opt==null?"":opt.Id;
                if(links.Any(l=>l.Id==id&&l.Kind==kind&&l.OptionId==option))return;
                string title;
                links.Add(new IdentityLink{Id=id,Kind=kind,Category=IdentityType(id),
                    Sinner=Sinners[Int32.Parse(id.Substring(1,2))-1],Title=names.TryGetValue(id,out title)?title:"",
                    OptionId=option,Component=opt==null?"":opt.Name});
            };
            foreach(var part in mod.Parts){
                try{
                    bool voice=VoiceBank(part);
                    if(voice&&!includeVoice)continue;
                    if(!voice&&!part.Target.StartsWith("cache/",StringComparison.OrdinalIgnoreCase))continue;
                    foreach(var id in PartIdentities(part,voice))
                        add(id,voice?"语音候选":"外观",ForFile(mod,part.Target));
                }catch(Exception){/* No inference from an unreadable bundle or an unknown original. */}
            }
            // A complete ID token in the plugin GUID is a reference, not proof of a skin.
            if(!links.Any(l=>l.Kind=="外观")){
                foreach(var info in mod.NativeModules.Where(t=>!t.Packed&&t.Ids.Count==1))
                    add(info.Ids[0],"插件关联",ForFile(mod,info.Target));
            }
            foreach(var guid in mod.Guids){
                foreach(Match hit in GuidIdentity.Matches(guid??"")){
                    string id=hit.Groups[1].Value;
                    if(!links.Any(l=>l.Id==id&&l.Kind!="语音候选"))add(id,"插件关联",null);
                }
            }
        }
        return result;
    }
}
}
