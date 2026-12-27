using System;
using System.Linq;
using System.Text;
using System.IO;
using Lmm;
class Cli {
    const string Help=@"LMM · 边狱巴士模组管理器
lmm [--home 仓库] [--game 游戏目录] [--cache 缓存根目录] 命令
  library add|default|remove 路径 | discover | rules | undo
  feature ID 组件 on|off | group ID 分组 | choose 槽位 ID
  adopt external:目录 [--confirm] | update ID 路径 --confirm
  console on|off --confirm
  status | list | plan | plan-restore | diagnose | health | identities
  content ID | voices ID [语音库摘要]
  audio-slots | audio-import 音频路径 模组ID 完整槽位 [替换ID] [--confirm 启用]
  import 路径  | enable ID | disable ID | forget ID
  approve ID 完整SHA256 --confirm
  profile new|clone|use|delete 方案名
  deploy --confirm [--accept-cache 本次plan返回的CacheApproval] [--accept-text 本次plan返回的TextApproval] | restore --confirm | recover --confirm
  paths 游戏根目录 缓存根目录
默认只预览。restore 只恢复 LMM 回执文件，保留外部模组。";
    public static int Main(string[] raw){
        AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling",false);
        AppContext.SetSwitch("Switch.System.IO.BlockLongPaths",false);
#if SINGLE_FILE
        // A windowed worker has redirected pipes but no attached console.
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),Fs.Utf){AutoFlush=true});
        Console.SetError(new StreamWriter(Console.OpenStandardError(),Fs.Utf){AutoFlush=true});
#else
        Console.OutputEncoding=new UTF8Encoding(false);
#endif
        try{
            var args=raw.ToList();
            Func<string,string> read=key=>{int idx=args.IndexOf(key);if(idx<0)return null;string v=args[idx+1];args.RemoveRange(idx,2);return v;};
            string home=read("--home"),game=read("--game"),cache=read("--cache"),acceptCache=read("--accept-cache"),acceptText=read("--accept-text");
            bool yes=args.Remove("--confirm");string cmd=args.FirstOrDefault()??"help";
            if(cmd=="help"||cmd=="--help"){Console.WriteLine(Help);return 0;}
            var m=new Manager(home,game,cache);object result;
            switch(cmd){
            case "covers":
                foreach(var item in m.Db.Items)try{m.PrepareCover(item);}catch(IOException){}
                result=m.Db.Items.Select(x=>new{x.Id,x.CoverSource,x.CustomCover,x.CoverPreview}).ToArray();break;
            case "audio-slots":result=m.AudioSlots();break;
            case "audio-import":
                Fs.Need(args.Count==4||args.Count==5,"请用 audio-slots 查询模组 ID 和音频槽位");
                result=m.ImportAudio(args[1],args[2],args[3],args.Count==5?args[4]:null,yes);break;
            case "content":result=m.Content(m.Db.Items.Single(x=>x.Id==args[1]));break;
            case "voices":{
                var item=m.Db.Items.Single(x=>x.Id==args[1]);
                result=args.Count==2?(object)m.VoiceReports(item):m.DeepVoice(item,args[2]);break;
            }
            case "listen":result=m.Audition(m.Db.Items.Single(x=>x.Id==args[1]),args[2],Int32.Parse(args[3]),args[4]=="before");break;
            case "library":m.Library(args[1],args[2]);result=m.Db.Libraries;break;
            case "rules":result=m.Decisions(m.Scan());break;
            case "discover":result=m.Discover().ToArray();break;
            case "undo":m.Undo();result=m.Db.Current;break;
            case "group":m.Batch(new[]{args[1]},null,args[2]);result=m.Db.Items.Single(x=>x.Id==args[1]);break;
            case "choose":m.Choose(args[1],args[2]);result=m.Db.Current;break;
            case "adopt":result=m.Adopt(args[1],yes);break;
            case "feature":Fs.Need(args[3]=="on"||args[3]=="off","on / off");m.Feature(args[1],args[2],args[3]=="on");result=m.Db.Current;break;
            case "update":Fs.Need(yes,"需 --confirm");result=m.Update(args[2],args[1]);break;
            case "console":Fs.Need(yes&&(args[1]=="on"||args[1]=="off"),"on / off --confirm");m.ConsoleSwitch(args[1]=="on");result=m.ConsoleStatus();break;
            case "paths":m.Paths(args[1],args[2]);result="ok";break;
            case "list":case "status":
                var a=m.Scan();result=new{m.Game,m.Cache,m.Db.Libraries,m.Db.Selected,profiles=m.Db.Profiles,a.GameReady,a.Running,a.Doorstop,a.Bep,a.BepLoaded,a.BepState,a.BepLogStale,a.BepLogTime,a.BepNote,a.BepEvidence,a.Guest,a.Shared,a.Rodion,a.DualProxy,a.RuntimeBuild,a.RuntimeSlot,a.RuntimeMigrated,a.HostAvailable,a.AltPresent,a.LegacyBridge,a.ExternalNative,a.NativeStates,a.OriginalLoaded,a.OriginalPartial,a.OriginalFailed,a.OriginalNote,a.OriginalTime,a.HostDigest,a.ExternalState,a.AssemblyHash,a.LvhProvider,a.LvhStatus,a.LvhNote,a.Pending,a.Issues,a.Alerts,a.CacheEntries,a.UnknownCache,a.LoaderCount,a.Errors,a.Warnings,a.Exceptions,mods=m.Db.Items.Concat(a.External).Select(x=>new{x.Id,x.Name,x.Location,x.Group,x.Options,x.Author,x.Owner,x.Version,x.Kind,x.Sinner,x.Guids,SelectedGuids=Manager.ActiveGuids(x,m.Db.Current).ToArray(),x.Active,x.Count,x.Bytes,x.Warnings,x.Blocked,x.Approved,x.Fingerprint,x.NativeModules}).ToArray()};break;
            case "import":result=m.Import(args[1]);break;
            case "profile":m.ProfileOp(args[1],args[2]);result=m.Db;break;
            case "enable":case "disable":m.Toggle(args[1],cmd=="enable");result="ok";break;
            case "approve":Fs.Need(yes,"需 --confirm");m.Trust(args[1],args[2].ToLowerInvariant());result="ok";break;
            case "forget":m.Forget(args[1]);result="ok";break;
            case "recover":Fs.Need(yes,"需 --confirm");m.Recover();result="ok";break;
            case "plan":case "deploy":case "plan-restore":case "restore":
                bool restore=cmd.Contains("restore");bool apply=yes&&(cmd=="restore"||cmd=="deploy");
                var plan=apply?m.Apply(restore,acceptCache,acceptText):m.Preview(restore);
                result=new{applied=apply,restore,plan.Summary,plan.Registered,plan.Unknown,plan.UnknownCache,plan.Kept,plan.CacheDifferences,plan.CacheApproval,plan.TextDifferences,plan.TextApproval,plan.Conflicts,plan.Changes,merges=plan.Decisions.Where(d=>d.State=="合并"||d.State=="整库共用"||d.Parent!="").ToArray()};
                if(plan.Conflicts.Count>0){Console.WriteLine(Fs.Encode(result));return 3;}
                break;
            case "identities":{
                var links=m.Identify();
                result=m.Db.Items.Select(x=>new{x.Id,x.Name,x.Active,Targets=links[x.Id]});
                break;
            }
            case "health":{var scan=m.Scan();result=new{Updates=m.Shield(scan),scan.Failures};break;}
            case "diagnose":result=m.Diagnostics();break;
            default:throw new ArgumentException(Help);
            }
            Console.WriteLine(Fs.Encode(result));return 0;
        }catch(Exception ex){Console.Error.WriteLine("LMM · "+ex.Message);return 2;}
    }
}

