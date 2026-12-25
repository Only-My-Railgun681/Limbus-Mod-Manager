using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Lmm {
// Only user-configured storage roots may cross links. All later IO starts
// at the resolved directory and still goes through Fs.At / Fs.Safe.
public static class StorageRoot {
    const uint Missing=0xffffffff, DirectoryFlag=16, Reparse=1024;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string name,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle file,StringBuilder name,uint size,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern uint GetFileAttributesW(string name);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint GetDriveTypeW(string root);

    static string Local(string value){
        string p=Fs.Plain(value.Replace('/','\\'));
        Fs.Need(p.Length>=3&&Char.IsLetter(p[0])&&p[1]==':'&&p[2]=='\\'&&p.IndexOf(':',2)<0,
            "请选择本机磁盘上的目录，不支持网络位置或设备路径。");
        uint type=GetDriveTypeW(p.Substring(0,3));
        Fs.Need(type==2||type==3||type==6,type==4?"不支持网络磁盘，请选择本机目录。":"找不到磁盘，请接回原来的磁盘或重新选择目录。");
        return p;
    }
    static string Final(string path){
        // OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, no OPEN_REPARSE_POINT.
        using(var h=CreateFileW(@"\\?\"+path,0,7,IntPtr.Zero,3,0x02000000,IntPtr.Zero)){
            Fs.Need(!h.IsInvalid,"打不开迁移目录，可能是目标已移动、磁盘已断开，或没有访问权限。");
            var buf=new StringBuilder(32768);
            uint n=GetFinalPathNameByHandleW(h,buf,(uint)buf.Capacity,0); // normalized, VOLUME_NAME_DOS
            Fs.Need(n>0&&n<buf.Capacity,"无法确认迁移目录的实际位置，请重新选择本机目录。");
            string real=Local(buf.ToString());
            uint attr=GetFileAttributesW(@"\\?\"+real);
            Fs.Need(attr!=Missing&&(attr&(DirectoryFlag|Reparse))==DirectoryFlag,"迁移目录的目标不是可用的本机文件夹。");
            return real.Length==3?real:real.TrimEnd('\\');
        }
    }
    public static string Resolve(string value,string label){return Resolve(value,label,null);}
    internal static string Resolve(string value,string label,List<string> entrances){
        try{
            Fs.Need(!String.IsNullOrWhiteSpace(value),"尚未选择目录。");
            string full=Fs.Full(Local(value));
            Fs.Need(full.Length>3,"请选择具体文件夹，不能选择整个磁盘。");
            string dir=full.Substring(0,3);
            string[] parts=full.Substring(3).Split('\\');
            for(int i=0;i<parts.Length;i++){
                string next=Path.Combine(dir,parts[i]);
                uint attr=GetFileAttributesW(@"\\?\"+next);
                if(attr==Missing){
                    int error=Marshal.GetLastWin32Error();
                    // New users may not have a store/library/cache yet. A link itself
                    // is opened and verified above its missing descendants, never created.
                    Fs.Need(error==2||error==3,"无法读取目录，请检查磁盘或访问权限。");
                    dir=Final(dir);
                    for(;i<parts.Length;i++)dir=Path.Combine(dir,parts[i]);
                    break;
                }
                Fs.Need((attr&DirectoryFlag)!=0,"所选位置不是文件夹。");
                if((attr&Reparse)!=0&&entrances!=null)
                    entrances.Add(Path.Combine(Final(dir),parts[i]));
                dir=(attr&Reparse)!=0||i==parts.Length-1?Final(next):next;
            }
            Fs.Need(dir.Length>3,"迁移目标不能是整个磁盘。");
            Fs.Safe(dir);
            return dir;
        }catch(Exception e){
            if(!(e is IOException||e is InvalidDataException||e is UnauthorizedAccessException||e is ArgumentException||e is NotSupportedException))throw;
            throw new InvalidDataException(label+"无法使用。"+e.Message,e);
        }
    }
    internal static string Binding(string saved,string selected,string actual){
        // A pre-migration receipt may contain the exact configured alias.
        // Never follow unrelated paths supplied by a receipt.
        return !String.IsNullOrEmpty(saved)&&Fs.Eq.Equals(saved,selected)?actual:saved;
    }
}

public sealed class StorageDraft {
    public string Home,Game,Cache;
    public List<string> Libraries;
    internal string Revision,ReceiptRevision;
}

public partial class Manager {
    string gameRoot,cacheRoot;
    readonly List<string> storeLinks=new List<string>();
    List<string> gameLinks=new List<string>();
    void CheckEntrances(string game,string cache,IEnumerable<string> libraries,IEnumerable<string> links){
        var roots=libraries.Concat(new[]{Home,game,cache}).Where(r=>!String.IsNullOrEmpty(r)).ToArray();
        foreach(var entry in storeLinks.Concat(links))
            Fs.Need(!roots.Any(r=>Fs.Under(entry,r)),"不能把游戏、缓存或模组库内部的链接设为存储目录。请选择独立文件夹。");
    }
    public static string ConfiguredHome(string value=null){
        return value??Environment.GetEnvironmentVariable("LMM_HOME")??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LimbusModManager",".lmm");
    }
    static string DefaultCache(){
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@"AppData\LocalLow\Unity\ProjectMoon_LimbusCompany");
    }
    static void Defaults(Store db,string home,bool standard){
        if(String.IsNullOrEmpty(db.Game))db.Game=FindGame();
        if(String.IsNullOrEmpty(db.Cache))db.Cache=DefaultCache();
        if(db.Libraries.Count==0)db.Libraries.Add(standard?DefaultLibrary(db.Game):home+".mods");
    }
    public static StorageDraft ReadStorage(){
        string home=StorageRoot.Resolve(ConfiguredHome(),"管理器数据目录");
        string file=Fs.At(home,"library.json");
        string revision=Fs.Actual(file);
        Store db=Fs.Load<Store>(file);
        Defaults(db,home,Environment.GetEnvironmentVariable("LMM_HOME")==null);
        return new StorageDraft{Home=home,Game=db.Game,Cache=db.Cache,Libraries=db.Libraries,
            Revision=revision,ReceiptRevision=Fs.Actual(Fs.At(home,"receipt.json"))};
    }
    public static void UseHome(string path){
        string real=StorageRoot.Resolve(path,"管理器数据目录");
        Fs.Need(File.Exists(Fs.At(real,"library.json")),"请选择原有的管理器数据目录，里面应有 library.json。");
        Environment.SetEnvironmentVariable("LMM_HOME",real);
    }
    public static void RepairStorage(StorageDraft draft){
        var manager=new Manager(null,null,null,draft);
        using(manager.Lock()){
            Fs.Need(manager.revision==draft.Revision&&manager.receiptRevision==draft.ReceiptRevision,
                "存储记录已更改，请刷新后重试。");
            Fs.Need(!File.Exists(manager.FileAt("trash-pending.json"))&&!File.Exists(manager.FileAt(ParkFile)),
                "请接回原来的目录，完成未结束的操作后再更改存储位置。");
            manager.LoadRuntime();
            manager.ValidReceipt(manager.Installed);
            manager.Persist();
        }
    }
    string GameBinding(string stored){return StorageRoot.Binding(stored,Db.Game,Game);}
    string CacheBinding(string stored){return StorageRoot.Binding(stored,Db.Cache,Cache);}
    void BindRoots(StorageDraft draft){
        string[] old=Db.Libraries.ToArray();
        if(draft!=null){
            Fs.Need(Fs.Eq.Equals(draft.Home,Home)&&draft.Libraries.Count==old.Length,"路径已更改，请刷新后重试。");
            if(!Fs.Eq.Equals(Db.Game,draft.Game))
                Fs.Need(File.Exists(Fs.At(StorageRoot.Resolve(draft.Game,"游戏目录"),"LimbusCompany.exe")),"请选择含 LimbusCompany.exe 的游戏目录。");
            if(!Fs.Eq.Equals(Db.Cache,draft.Cache))
                Fs.Need(Directory.Exists(Fs.Io(StorageRoot.Resolve(draft.Cache,"Unity 缓存"))),"请选择现有的 Unity 缓存目录。");
            Db.Game=draft.Game;Db.Cache=draft.Cache;
        }
        gameRoot=String.IsNullOrEmpty(Db.Game)?"":StorageRoot.Resolve(Db.Game,"游戏目录",gameLinks);
        cacheRoot=StorageRoot.Resolve(Db.Cache,"Unity 缓存",gameLinks);
        var names=draft==null?old:draft.Libraries.ToArray();
        var resolved=names.Select(t=>StorageRoot.Resolve(t,"模组库",storeLinks)).ToList();
        CheckRoots(Game,Cache,resolved,gameLinks);
        var remap=new Dictionary<string,string>(Fs.Eq);
        for(int i=0;i<old.Length;i++){
            bool changed=!Fs.Eq.Equals(names[i],old[i]);
            if(changed)Fs.Need(Directory.Exists(Fs.Io(resolved[i])),"请选择现有的模组库。");
            remap.Add(Fs.Full(old[i]),resolved[i]);
        }
        foreach(var item in Db.Items.Where(x=>!String.IsNullOrEmpty(x.Location))){
            string parent=Path.GetDirectoryName(item.Location),destination;
            if(String.IsNullOrEmpty(parent)||!remap.TryGetValue(parent,out destination))continue;
            string next=Fs.At(destination,Path.GetFileName(item.Location));
            if(draft!=null&&!Fs.Eq.Equals(destination,parent))
                Fs.Need(Directory.Exists(Fs.Io(next)),"新模组库缺少「"+item.Name+"」，请选择原库迁移后的位置。");
            item.Location=next;
        }
        Db.Libraries=resolved;
        Installed.Game=GameBinding(Installed.Game);
        Installed.Cache=CacheBinding(Installed.Cache);
        foreach(var item in Db.Items.Where(x=>x.Adopted)){
            item.AdoptGame=GameBinding(item.AdoptGame);item.AdoptCache=CacheBinding(item.AdoptCache);
        }
    }
}
}
