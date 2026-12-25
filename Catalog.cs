using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace Lmm {
public class Option {
    public string Id="",Name="",Group="",Description=""; public bool Single,DefaultOff,Auto;
    public List<string> Linked=new List<string>();
    public List<string> Targets=new List<string>(),Requires=new List<string>();
}
public class Descriptor {
    public Dictionary<string,string> PluginNames=new Dictionary<string,string>();
    public List<string> Tags=new List<string>();public string Description="";
    public string Folder="",Name="",Id="",Author="",Sinner="",Version="",Cover="";
    public List<string> Requires=new List<string>(), Mutex=new List<string>(), Hooks=new List<string>();
    public List<Option> Options=new List<Option>();
}
public interface IPackageRecognizer { Descriptor Describe(Mod item); }
public interface ILoaderAdapter { string Name{get;} bool Ready(Audit scan); }
public sealed class DataRecognizer:IPackageRecognizer {
    public Descriptor Describe(Mod m){
        if(String.IsNullOrWhiteSpace(m.Folder))return null;
        var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"adapters");
        // Explicit data-only overrides take precedence over built-in definitions.
        if(Directory.Exists(dir)){
            Fs.Safe(dir);
            foreach(var file in Directory.GetFiles(dir,"*.json").OrderBy(x=>x)){
                var d=Manager.Meta(file);
                if(Fs.Eq.Equals(d.Folder,m.Folder))return d;
            }
        }
#if SINGLE_FILE
        var asm=typeof(DataRecognizer).Assembly;
        foreach(string key in asm.GetManifestResourceNames().Where(n=>n.StartsWith("Lmm.adapters.",StringComparison.Ordinal)).OrderBy(n=>n,StringComparer.Ordinal)){
            using(var stream=asm.GetManifestResourceStream(key))
            using(var reader=new StreamReader(stream,Fs.Utf)){
                Fs.Need(stream.Length<131072,"声明文件过大");
                var d=Manager.ParseMeta(Fs.Json().Deserialize<Dictionary<string,object>>(reader.ReadToEnd()));
                if(Fs.Eq.Equals(d.Folder,m.Folder))return d;
            }
        }
#endif
        return null;
    }
}
public partial class Manager {
    public static string DefaultLibrary(string game){
        return Path.Combine(Path.GetPathRoot(String.IsNullOrEmpty(game)?Environment.SystemDirectory:game).ToUpperInvariant(),"Limbus Mods");
    }
    void LibrarySafe(string path,string game,string cache){
        Fs.Need(Path.IsPathRooted(path)&&Path.GetFileName(path).Length>0,"请选择本地文件夹");
        Fs.Safe(path);
        Fs.Need(!path.Split('\\','/').Contains(".lmm",Fs.Eq),"私有 .lmm 目录不能作为模组库");
        foreach(var d in new[]{Home,game,cache}.Where(x=>!String.IsNullOrEmpty(x)))
            Fs.Need(!Fs.Under(path,d)&&!Fs.Under(d,path)&&!Fs.Eq.Equals(d,path),"库与游戏、缓存、私有记录必须分开");
    }
    public void Library(string op,string path){
        using(Lock()){
            var entries=new List<string>();
            path=StorageRoot.Resolve(path,"模组库",entries); LibrarySafe(path,Game,Cache);
            var libs=Db.Libraries;
            CheckEntrances(Game,Cache,libs.Concat(new[]{path}),gameLinks.Concat(entries));
            Fs.Need(!libs.Any(x=>Fs.Under(x,path)||Fs.Under(path,x)),"库路径不可嵌套");
            if(op=="remove"){
                Fs.Need(libs.Count>1&&!Db.Items.Any(x=>Fs.Under(x.Location,path)),"库中仍有模组，或这是唯一的库");
                libs.RemoveAll(x=>Fs.Eq.Equals(path,x));
            }else{
                Fs.Need(op=="add"||op=="default","未知库操作");
                if(op=="default")libs.RemoveAll(x=>Fs.Eq.Equals(path,x));
                if(!libs.Contains(path,Fs.Eq))libs.Insert(op=="add"?libs.Count:0,path);
            }
            Persist();
        }
    }
    public IEnumerable<string> Discover(){
        foreach(var path in Db.Libraries.Where(Directory.Exists)){
            LibrarySafe(path,Game,Cache);
            foreach(var sub in Directory.GetDirectories(path)){
                Fs.Safe(sub);
                if(!Path.GetFileName(sub).StartsWith(".")&&!Db.Items.Any(x=>Fs.Eq.Equals(x.Location,sub)))yield return sub;
            }
        }
    }
    internal static Descriptor Meta(string file){
        Fs.Safe(file);Fs.Need(new FileInfo(file).Length<131072,"声明文件过大");
        return ParseMeta(ReadMap(file));
    }
    internal static Descriptor ParseMeta(Dictionary<string,object> map){
        Fs.Need(map!=null,"声明文件为空");
        var known=new[]{"folder","name","author","id","version","sinner","cover","requires","mutex","hooks","options","tags","description","pluginnames"};
        Fs.Need(!map.Keys.Intersect(new[]{"command","script","execute","run","__type","postinstall","preinstall"},Fs.Eq).Any(),"清单只能声明数据，不能执行命令");
        return Fs.Json().ConvertToType<Descriptor>(map.Where(k=>known.Contains(k.Key,Fs.Eq)).ToDictionary(k=>k.Key,k=>k.Value,Fs.Eq));
    }
    static bool Code(string s){return s!=null&&Regex.IsMatch(s,@"\A[a-zA-Z0-9_.:-]{1,100}\z");}
    static void Describe(Mod m,Descriptor d){
        if(d==null)return;
        foreach(string s in new[]{d.Name,d.Author,d.Sinner,d.Version})Fs.Need(s!=null&&s.Length<100&&!s.Any(Char.IsControl),"无效显示信息");
        Fs.Need(ValidSinnerSpec(d.Sinner),"未知罪人");
        if(d.Id!=""){Fs.Need(Code(d.Id),"无效包 ID");m.Key=d.Id;}
        if(d.Name!="")m.Name=d.Name;if(d.Sinner!="")m.Sinner=d.Sinner;
        if(d.Version!="")m.Version=d.Version;if(d.Author!="")m.Author=d.Author;
        Fs.Need(d.Requires.Concat(d.Mutex).Concat(d.Hooks).All(Code),"无效前置或互斥标识");
        m.Requires.AddRange(d.Requires);m.Mutex.AddRange(d.Mutex);m.Hooks.AddRange(d.Hooks);
        Fs.Need(d.Description!=null && d.Description.Length<=4000 && d.Tags.Count<=32,"说明或标签过长");
        if(d.Description!="")m.Description=d.Description;
        foreach(string tag in d.Tags){ValidateLabel(tag);if(!m.Tags.Contains(tag))m.Tags.Add(tag);}
        if(d.Options.Count==0)return;
        var seen=new HashSet<string>(Fs.Eq);
        var claimed=new HashSet<string>(Fs.Eq);
        foreach(var opt in d.Options){
            Fs.Need(!opt.DefaultOff&&!opt.Auto&&opt.Linked!=null&&opt.Linked.Count==0&&Code(opt.Id)&&!opt.Id.Contains(":")&&seen.Add(opt.Id)&&opt.Name.Length>0&&opt.Name.Length<45&&opt.Targets.Count>0,"重复或无效组件");
            Fs.Need(opt.Group!=null&&opt.Group.Length<40&&opt.Description!=null&&opt.Description.Length<200&&(!opt.Single||opt.Group!=""),"无效选项分组");
            var targets=new HashSet<string>(Fs.Eq);
            foreach(var t in opt.Targets){
                var key=Fs.Rel(t.TrimEnd('/'));
                var found=m.Parts.Where(x=>x.Target!=Alt&&Match(x.Target,t)).Select(x=>x.Target).ToArray();
                Fs.Need((t==key||t==key+"/")&&found.Length>0,"组件文件不在本包中 "+t);
                targets.UnionWith(found);
            }
            // A user switch may own a complete native module or bank, never half of one.
            foreach(var generated in m.Options.Where(o=>o.Targets.Any(t=>targets.Contains(t)&&(IsVisual(t)||BankTarget(t)))))
                targets.UnionWith(generated.Targets);
            Fs.Need(!claimed.Overlaps(targets),"组件映射重叠");
            claimed.UnionWith(targets);
            foreach(var t in targets.Where(t=>!opt.Targets.Any(spec=>Match(t,spec))))opt.Targets.Add(t);
        }
        // Preserve built-in radio choices as a second gate, e.g. alternative recordings.
        foreach(var o in m.Options.Where(o=>!o.Single))
            o.Targets=o.Targets.SelectMany(t=>m.Parts.Where(x=>Match(x.Target,t)&&!claimed.Contains(x.Target)).Select(x=>x.Target)).Distinct(Fs.Eq).ToList();
        m.Options.RemoveAll(o=>!o.Single&&o.Targets.Count==0);
        m.Options.AddRange(d.Options);
        Fs.Need(m.Options.Select(o=>o.Id).Distinct(Fs.Eq).Count()==m.Options.Count,"重复组件 ID");
        foreach(var opt in m.Options)Fs.Need(!m.Options.Any(v=>v.Group==opt.Group&&v.Single!=opt.Single),"选项组类型不一致");
        foreach(var opt in m.Options)Fs.Need(opt.Requires.All(k=>m.Options.Any(x=>x.Id==k&&x!=opt)),"组件依赖不存在");
        var done=new HashSet<string>();
        while(done.Count<m.Options.Count){
            int n=done.Count;
            foreach(var opt in m.Options.Where(x=>x.Requires.All(done.Contains)))done.Add(opt.Id);
            Fs.Need(done.Count!=n,"循环组件依赖");
        }
    }
    static bool Match(string path,string spec){return spec.EndsWith("/")?path.StartsWith(spec,StringComparison.OrdinalIgnoreCase):Fs.Eq.Equals(path,spec);}
    public static List<Option> ConflictingOptions(Mod m,Profile p,IEnumerable<string> slots){
        if(m==null||p==null||m.Locked||m.Options==null||m.Options.Count==0)return new List<Option>();
        var list=slots==null?new List<string>():slots.Where(s=>!String.IsNullOrEmpty(s)).ToList();
        if(list.Count==0)return new List<Option>();
        return m.Options.Where(o=>!o.Single&&On(p,m,o.Id)&&o.Targets.Any(t=>list.Any(s=>Match(s,t)))).ToList();
    }
    void Recognize(Mod m,string dir){
        m.Key=m.IsGuest?"lvh:"+m.NativeId:m.Guids.Count>0?String.Join("+",m.Guids.OrderBy(g=>g)):m.Kind+":"+m.Name;
        Describe(m,new DataRecognizer().Describe(m));
        if(m.Digest!=""){
            var file=Fs.Walk(dir).Single(p=>Fs.Eq.Equals(Path.GetFileName(p),"lmm.json"));
            var meta=Meta(file);Describe(m,meta);m.DeclaredKey=meta.Id!="";
            m.Id=Fs.Hash(Fs.Utf.GetBytes(m.Id+m.Digest)).Substring(0,16);
        }
        DiscoverComponents(m,p=>dir==null?Target(p.Target):p.Source);
        m.Digest=m.Id;
    }
    public static bool SameFamily(Mod m,Mod n){
        if(m.DeclaredKey&&n.DeclaredKey&&Fs.Eq.Equals(m.Key,n.Key))return true;
        return m.Kind==n.Kind&&Fs.Eq.Equals(m.Key,n.Key)&&Fs.Eq.Equals(m.NativeId,n.NativeId)&&
            (m.Guids.Count==0&&n.Guids.Count==0||m.Guids.Intersect(n.Guids,Fs.Eq).Any());
    }
    // A scanner may briefly hold a child after File.Copy. Retry only the atomic rename
    // of our private import stage. Never replace an existing library directory.
    static void FinishImport(string stage,string path){
        for(int attempt=0;;attempt++){
            Fs.Safe(stage);Fs.Safe(path);
            try{Directory.Move(Fs.Io(stage),Fs.Io(path));return;}
            catch(Exception error){
                int code=error.HResult&65535;
                if(!(error is IOException||error is UnauthorizedAccessException)||
                    (code!=5&&code!=32&&code!=33)||!Directory.Exists(Fs.Io(stage))||Fs.Exists(path))throw;
                if(attempt==4)throw new IOException("无法将模组移入库。请检查库目录的写入权限或文件占用，再重新导入。"+Path.GetFileName(path),error);
                System.Threading.Thread.Sleep(80<<attempt);
            }
        }
    }
    void Publish(Mod m,string folder){
        var lib=Db.Libraries[0];LibrarySafe(lib,Game,Cache);
        if(folder!=null&&Db.Libraries.Contains(Path.GetDirectoryName(folder),Fs.Eq)){
            Fs.Need(!Db.Items.Any(x=>Fs.Eq.Equals(x.Location,folder)&&x.Key!=m.Key),"该文件夹已登记");
            m.Location=folder;VerifySources(m);return;
        }
        var title=Regex.Replace(m.Name,@"[^\p{L}\p{N} _·.-]","_").Trim(' ','.');
        if(title=="")title="Mod";
        title=title.Substring(0,Math.Min(title.Length,48)).TrimEnd(' ','.');
        if(title=="__data")title="Unity 皮肤";
        var path=Fs.At(lib,title);
        if(Fs.Exists(path))path=Fs.At(lib,title+" ["+m.Digest.Substring(0,8)+"]");
        int number=1;string first=path;while(Fs.Exists(path))path=first+" "+(++number);
        string stage=Fs.At(lib,".i-"+Guid.NewGuid().ToString("N").Substring(0,8));
        Directory.CreateDirectory(Fs.Io(stage));
        try{
            if(folder!=null){
                foreach(var f in Fs.Walk(folder)){
                    var rel=Fs.Rel(f.Substring(folder.Length+1));
                    if(!(Companion(rel)&&new FileInfo(Fs.Io(f)).Length<=262144)&&!(m.Parts.Any(x=>x.Hash==IndexActor)&&new[]{"v2","stock"}.Contains(Path.GetFileName(rel),Fs.Eq))&&
                       (!m.IsDirect||!rel.EndsWith("_internal/payload/winhttp.dll",StringComparison.OrdinalIgnoreCase))&&
                       !(m.Options.Any(o=>o.Group=="Unity 皮肤")&&Has("/"+rel,"/Assets/Uninstallation/")&&rel.EndsWith("/__data",StringComparison.OrdinalIgnoreCase))&&
                       !m.Parts.Any(x=>Fs.Eq.Equals(x.Source,rel))&&!Fs.Eq.Equals(m.Cover,rel)&&
                       !new[]{"changes.json","manifest.json","lmm-voice.json","lmm.json"}.Contains(Path.GetFileName(rel),Fs.Eq)&&m.Parts.Count>0)continue;
                    var dest=Fs.At(stage,rel);
                    Directory.CreateDirectory(Fs.Io(Path.GetDirectoryName(dest)));File.Copy(Fs.Io(f),Fs.Io(dest));
                }
            }else foreach(var file in m.Parts){
                var dest=Fs.At(stage,file.Source);Directory.CreateDirectory(Fs.Io(Path.GetDirectoryName(dest)));File.Copy(Fs.Io(Blob(file.Hash)),Fs.Io(dest));
            }
            m.Location=stage;VerifySources(m);FinishImport(stage,path);m.Location=path;m.Inventory=TreeStamp(path);
        }finally{if(Directory.Exists(Fs.Io(stage))){Fs.Safe(stage);Fs.DeleteTree(stage);}}
    }
    void VerifySources(Mod m,IEnumerable<Part> demand=null){
        Fs.Need(Db.Libraries.Contains(Path.GetDirectoryName(m.Location),Fs.Eq),"模组目录不在已登记库内");
        foreach(var p in (demand??m.Parts).Where(t=>!t.Generated))Fs.Need(Fs.Actual(Fs.At(m.Location,p.Source))==(p.SourceHash??p.Hash),"模组库内容已变化，请重新导入 · "+m.Name+" / "+Path.GetFileName(p.Source));
    }
    static Profile UpgradeProfile(Profile source,Mod old,Mod next){
        var p=source.Copy();
        var prefix=old.Id+":";
        p.Off.RemoveAll(k=>k.StartsWith(prefix,StringComparison.Ordinal));
        var previous=new HashSet<string>(old.Options.Select(o=>o.Id));
        foreach(var o in next.Options.Where(x=>!x.Single&&previous.Contains(x.Id)))
            if(On(source,old,o.Id)==o.DefaultOff)p.Off.Add(prefix+o.Id);
        foreach(var group in next.Options.Where(x=>x.Single).GroupBy(x=>x.Group)){
            var chosen=group.FirstOrDefault(o=>previous.Contains(o.Id)&&On(source,old,o.Id))??group.First();
            foreach(var o in group.Where(x=>x!=chosen))p.Off.Add(prefix+o.Id);
        }
        CheckOptions(next,p);
        return p;
    }
    Mod Register(Mod m,string dir,string replace,bool enable,Mod splitPartner){
        List<Profile> updated=null;
        Mod old=replace==null?null:Db.Items.Single(x=>x.Id==replace);
        if(old!=null){
            Fs.Need(!old.Adopted&&(SameFamily(m,old)||old==splitPartner)&&!m.Blocked,"不可替换其他模组、已接管项目或受限包");
            m.Previous=old.Previous.Concat(old.Parts).ToList();
            m.Group=old.Group;m.Id=old.Id;m.Active=old.Active;
            updated=Db.Profiles.Select(profile=>UpgradeProfile(profile,old,m)).ToList();
            if((m.IsGuest||m.IsDirect)&&m.Fingerprint==old.Fingerprint)m.Approved=old.Approved;
        }else{
            Fs.Need(!Db.Items.Any(x=>x.Id==m.Id||Fs.Eq.Equals(x.Location,dir)),"同一文件夹或旧版本已登记，请选更新");
        }
        Publish(m,dir);
        if(updated!=null)Db.Profiles=updated;
        if(splitPartner!=null){
            // Another profile using the first download must not gain enabled files.
            foreach(var profile in Db.Profiles.Where(p=>p!=Db.Current&&p.Members.Contains(old.Id)))
                foreach(var option in m.Options.Where(o=>!o.DefaultOff&&!old.Options.Any(x=>x.Id==o.Id))){
                    string key=old.Id+":"+option.Id;
                    if(!profile.Off.Contains(key))profile.Off.Add(key);
                }
        }
        if(old==null)Include(Db.Current,m.Id);
        if(enable){Db.Current.On.Add(m.Id);m.Active=true;}
        if(old==null)Db.Items.Add(m);else Db.Items[Db.Items.IndexOf(old)]=m;
        Persist();return m;
    }

    void Sync(){foreach(var m in Db.Items)m.Active=Db.Current.On.Contains(m.Id);}
    public void Batch(IEnumerable<string> ids,bool? on,string group){
        using(Lock()){
            var items=ids.Distinct().Select(id=>Db.Items.Single(x=>x.Id==id&&!x.Locked)).ToList();
            if(group!=null&&group!=""){
                group=Fs.Rel(group);Fs.Need(group.Length<=90&&group.Split('/').Length<=3,"分组最多三级");
            }
            Fs.Need(on!=true||items.All(m=>!m.Blocked),"含不可启用的模组");
            foreach(var m in items){
                if(group!=null)m.Group=group;
                if(on.HasValue)Include(Db.Current,m.Id);
                if(on==false)Db.Current.On.Remove(m.Id);
                if(on==true&&!Db.Current.On.Contains(m.Id))Db.Current.On.Add(m.Id);
            }
            Sync();Persist();
        }
    }
    public void Undo(){
        using(Lock()){
            var p=Installed.Snapshot.Copy();p.Name=Db.Selected;
            Fs.Need(p.On.All(id=>Db.Items.Any(m=>m.Id==id)),"上次部署的模组已不在库中");
            Db.Profiles[Db.Profiles.IndexOf(Db.Current)]=p;Sync();Persist();
        }
    }
    public static bool On(Profile p,Mod m,string id){
        var o=m.Options.FirstOrDefault(t=>t.Id==id);
        if(p.Off.Contains(m.Id+":"+id)!=(o!=null&&o.DefaultOff))return false;
        return o==null||!o.Single||m.Options.First(t=>t.Group==o.Group&&!p.Off.Contains(m.Id+":"+t.Id))==o;
    }
    static void CheckOptions(Mod m,Profile profile){
        foreach(var g in m.Options.Where(o=>o.Single).GroupBy(o=>o.Group))
            Fs.Need(g.Count(o=>On(profile,m,o.Id))==1,"请选择一个版本 · "+g.Key);
        CheckPluginLinks(m,profile);
        if(IsLei(m))Fs.Need(!LeiIds.Take(2).Any(id=>On(profile,m,id))||!LeiIds.Skip(2).Any(id=>On(profile,m,id)),"雷横不能同时使用两套命名");
        foreach(var o in m.Options.Where(x=>On(profile,m,x.Id)))
            foreach(var id in o.Requires)Fs.Need(On(profile,m,id),o.Name+" 依赖 "+id+"，请先调整关联选项");
    }
    public void Feature(string id,string option,bool on){
        using(Lock()){
            var m=Db.Items.Single(x=>x.Id==id);var p=Db.Current.Copy();
            Fs.Need(m.Options.Any(o=>o.Id==option),"未声明的组件");
            SetFeature(p,m,option,on);
            Db.Profiles[Db.Profiles.IndexOf(Db.Current)]=p;Persist();
        }
    }
    public static IEnumerable<Part> Enabled(Mod m,Profile profile){
        bool hasPlugin=NeedsManaged(m,profile);
        var variants=new HashSet<string>(m.Parts.Where(f=>!String.IsNullOrEmpty(f.Variant)).Select(f=>f.Variant));
        return m.Parts.Where(f=>f.Target!=Alt&&(String.IsNullOrEmpty(f.Variant)?Selected(m,profile,f.Target):
            profile!=null&&On(profile,m,f.Variant)&&!m.Options.Any(o=>!variants.Contains(o.Id)&&o.Targets.Any(t=>Match(f.Target,t))&&!On(profile,m,o.Id)))&&
            (hasPlugin||!f.Target.StartsWith(Plugins)&&!f.Target.StartsWith(Config)||ForFile(m,f.Target)!=null));
    }
    public void Choose(string target,string id){
        using(Lock()){
            var candidates=Db.Items.Where(m=>Db.Current.On.Contains(m.Id)&&Enabled(m,Db.Current).Any(f=>Fs.Eq.Equals(f.Target,target))).ToList();
            bool valid=Selectable(target)&&candidates.Count>=2&&candidates.Any(m=>m.Id==id);
            if(!valid&&target.Contains(" #"))valid=Decisions(Scan()).Any(d=>d.State=="可选择"&&d.Parent!=""&&d.Slot==target&&d.Ids.Contains(id));
            Fs.Need(valid,"该资源不能选择或候选已失效");
            Db.Current.Picks[target.ToLowerInvariant()]=id;Persist();
        }
    }
}
}
