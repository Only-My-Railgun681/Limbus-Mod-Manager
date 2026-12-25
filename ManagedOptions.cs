using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;

namespace Lmm {
public partial class Manager {
    const int PluginSchema=1;
    static bool ManagedDll(Part p){
        return p.Target.StartsWith(Plugins,StringComparison.OrdinalIgnoreCase)&&p.Target.EndsWith(".dll",StringComparison.OrdinalIgnoreCase);
    }
    static Option ForFile(Mod m,string target){
        return m.Options.FirstOrDefault(o=>o.Targets.Any(t=>Match(target,t)));
    }
    // Per-library metadata is recoverable from the immutable object store. Loading an older
    // library must not install anything, change its profile selections, or write library.json.
    void UpgradeComponents(Mod m){
        if(!m.Parts.Any(ManagedDll)||m.Blocked||m.PluginSchema==PluginSchema)return;
        try{
            DiscoverComponents(m,p=>Blob(p.Hash));
        }catch(Exception e){
            if(!(e is IOException||e is InvalidDataException||e is UnauthorizedAccessException))throw;
            m.Warnings.Add("组件信息读取失败，请检查模组库 · "+m.Name);
        }
    }
    void DiscoverComponents(Mod m,Func<Part,string> path){
        if(!m.Parts.Any(ManagedDll)||m.Blocked)return;
        var files=new List<PluginInfo>();
        foreach(var part in m.Parts.Where(ManagedDll)){
            string f=path(part);
            Fs.Safe(f);
            Fs.Need(new FileInfo(f).Length<=67108864,"插件文件过大");
            byte[] data=File.ReadAllBytes(f);
            Fs.Need(Fs.Hash(data)==part.Hash,"组件已变化 · "+part.Target);
            var info=PluginMetadata.Read(data);
            if(info==null)continue;
            info.Target=part.Target;info.Hash=part.Hash;
            files.Add(info);
        }
        var entries=files.Where(r=>r.Ids.Count!=0).OrderBy(r=>r.Target,StringComparer.OrdinalIgnoreCase).ToList();
        if(entries.Count==0)return;
        var labels=new DataRecognizer().Describe(m);
        // Existing manifest choices always win. A single physical DLL can contain several plugins.
        foreach(var file in entries){
            var o=ForFile(m,file.Target);
            if(o==null){
                string name=String.Join(" + ",file.Names);
                if(file.Ids.Count==1&&labels!=null&&labels.PluginNames!=null){
                    string label;
                    if(labels.PluginNames.TryGetValue(file.Ids[0],out label)&&!String.IsNullOrWhiteSpace(label)&&!label.Any(Char.IsControl))name=label;
                }
                if(name.Length>58)name=Path.GetFileNameWithoutExtension(file.Target);
                string key=String.Join("\n",file.Ids.OrderBy(x=>x,Fs.Eq)).ToLowerInvariant();
                string id="dll-"+Fs.Hash(Fs.Utf.GetBytes(key)).Substring(0,16);
                while(m.Options.Any(x=>Fs.Eq.Equals(x.Id,id)))id+="-";
                o=new Option{Id=id,Name=name,Group="BepInEx 插件",Description=Path.GetFileName(file.Target),Auto=true};
                o.Targets.Add(file.Target);
                m.Options.Add(o);
            }else if(o.Group=="")o.Group="BepInEx 插件";
            // Associate only exact same-name plugin sidecars and exact GUID config files.
            // Shared resources and helper assemblies remain available to other enabled plugins.
            string stem=file.Target.Substring(0,file.Target.Length-4);
            foreach(var p in m.Parts.Where(p=>!ManagedDll(p)&&ForFile(m,p.Target)==null)){
                if(new[]{".dll.config",".deps.json",".runtimeconfig.json"}.Any(s=>Fs.Eq.Equals(p.Target,stem+s))||
                    file.Ids.Any(g=>Fs.Eq.Equals(p.Target,Config+g+".cfg")))o.Targets.Add(p.Target);
            }
        }
        foreach(var o in m.Options)o.Linked.Clear();
        foreach(var file in entries){
            var own=ForFile(m,file.Target);
            var pending=new Queue<PluginInfo>();pending.Enqueue(file);
            var visited=new HashSet<PluginInfo>();
            while(pending.Count>0){
                var current=pending.Dequeue();
                if(!visited.Add(current))continue;
                foreach(var candidate in files){
                    bool soft=candidate.Ids.Intersect(current.Soft,Fs.Eq).Any();
                    bool hard=candidate.Ids.Intersect(current.Hard,Fs.Eq).Any();
                    if(!hard&&(soft||!current.References.Contains(candidate.Assembly,Fs.Eq)))continue;
                    var required=ForFile(m,candidate.Target);
                    if(required==null)pending.Enqueue(candidate);
                    else if(required!=own&&!own.Linked.Contains(required.Id))own.Linked.Add(required.Id);
                }
            }
        }
        m.Managed=entries;
        m.Guids=entries.SelectMany(r=>r.Ids).Distinct(Fs.Eq).ToList();
        m.PluginSchema=PluginSchema;
    }
    static bool Selected(Mod m,Profile p,string target){
        if(p!=null&&LeiAudio(target)&&IsLei(m))return On(p,m,LeiIds[0])||On(p,m,LeiIds[2]);
        return p==null||!m.Options.Any(o=>!On(p,m,o.Id)&&o.Targets.Any(t=>Match(target,t)));
    }
    static IEnumerable<PluginInfo> SelectedPlugins(Mod m,Profile p){
        return m.Managed.Where(r=>Selected(m,p,r.Target));
    }
    public static IEnumerable<string> ActiveGuids(Mod m,Profile p){
        if(m.Managed.Count==0)return m.Guids;
        return SelectedPlugins(m,p).SelectMany(r=>r.Ids);
    }
    static bool NeedsManaged(Mod m,Profile p){return m.Managed.Count==0||SelectedPlugins(m,p).Any();}
    static IEnumerable<string> PluginPrerequisites(Mod m,Profile p){
        return SelectedPlugins(m,p).SelectMany(z=>z.Hard).Except(m.Guids,Fs.Eq);
    }
    static void CheckPluginLinks(Mod m,Profile p){
        foreach(var opt in m.Options.Where(o=>On(p,m,o.Id)))
            foreach(var id in opt.Linked)
                Fs.Need(On(p,m,id),opt.Name+" 依赖 "+m.Options.Single(z=>z.Id==id).Name);
    }
    public static string ComponentHint(Mod m,Option option){
        var lines=new List<string>();
        var deps=m.Options.Where(o=>option.Linked.Contains(o.Id)||option.Requires.Contains(o.Id)).Select(o=>o.Name).ToList();
        var users=m.Options.Where(o=>o.Linked.Contains(option.Id)).Select(o=>o.Name).ToList();
        if(deps.Any())lines.Add("需要 "+String.Join("、",deps));
        if(users.Any())lines.Add("关闭时一并停用 "+String.Join("、",users));
        var ni=NativeInfoFor(m,option);
        if(ni!=null){
            lines.Add(ni.FileName+" · "+ni.Summary());
            if(ni.Hooks.Count>0)lines.Add("挂钩接口："+String.Join("、",ni.Hooks));
            if(ni.Ids.Count>0)lines.Add("识别编号："+String.Join("、",ni.Ids));
            if(ni.Signals.Count>0)lines.Add("特征提示："+String.Join("、",ni.Signals));
        }
        foreach(var entry in m.Managed.Where(r=>ForFile(m,r.Target)==option)){
            lines.Add(Path.GetFileName(entry.Target)+" · "+String.Join("、",entry.Ids));
            var others=entry.Hard.Except(m.Guids,Fs.Eq).ToArray();
            if(others.Any())lines.Add("外部依赖 "+String.Join("、",others));
            if(entry.Soft.Any())lines.Add("可选依赖 "+String.Join("、",entry.Soft));
            if(entry.Excludes.Any())lines.Add("互斥 "+String.Join("、",entry.Excludes));
        }
        return String.Join("\n",lines);
    }
}
}
