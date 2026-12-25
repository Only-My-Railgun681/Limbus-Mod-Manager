using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace Lmm {
public partial class Manager {
    // Parse the x64 export directory without loading or invoking the supplied DLL.
    sealed class NativeImage {
        public string Name="";
        public bool Generic,Form,IsHost,WinProxy;
        public readonly HashSet<string> Exports=new HashSet<string>(StringComparer.Ordinal);
        readonly byte[] data;
        int sections,count;
        int Word(int i){return BitConverter.ToUInt16(data,i);}
        uint Dword(int i){return BitConverter.ToUInt32(data,i);}
        int Offset(uint address,int length,bool executable=false){
            for(int n=0;n<count;n++){
                int h=sections+n*40;
                long delta=(long)address-Dword(h+12),pos=Dword(h+20)+delta;
                if(delta<0||delta+length>Dword(h+16)||pos+length>data.Length)continue;
                if(executable&&(Dword(h+36)&0x20000000)==0)continue;
                return (int)pos;
            }
            return -1;
        }
        string Text(uint address){
            int start=Offset(address,1);
            if(start<0)return "";
            int end=Array.IndexOf(data,(byte)0,start,Math.Min(256,data.Length-start));
            if(end<0||Offset(address,end-start+1)!=start)return "";
            return Encoding.ASCII.GetString(data,start,end-start);
        }
        internal NativeImage(byte[] bytes){
            data=bytes;
            if(data.Length<64||Word(0)!=0x5a4d)return;
            int pe=(int)Dword(60);
            if(pe<64||pe>data.Length-24||Dword(pe)!=0x4550||Word(pe+4)!=0x8664||(Word(pe+22)&0x2000)==0)return;
            count=Word(pe+6);
            int opt=pe+24,size=Word(pe+20);
            sections=opt+size;
            if(count<1||count>96||sections>data.Length-count*40||size<120||Word(opt)!=0x20b||Dword(opt+108)==0)return;
            uint rva=Dword(opt+112),bytesInTable=Dword(opt+116);
            int table=Offset(rva,40);
            if(rva==0||table<0||bytesInTable<40)return;
            Name=Text(Dword(table+12));
            uint funcs=Dword(table+20),names=Dword(table+24);
            if(names==0||names>65536||funcs==0||funcs>65536)return;
            int entries=Offset(Dword(table+28),4*(int)funcs),ids=Offset(Dword(table+32),4*(int)names),ord=Offset(Dword(table+36),2*(int)names);
            if(entries<0||ids<0||ord<0)return;
            int winHttp=0;
            for(int i=0;i<names;i++){
                var label=Text(Dword(ids+4*i));
                int j=Word(ord+2*i);if(j>=funcs)continue;
                uint target=Dword(entries+j*4);
                if(target==0)continue;
                if((target>=rva&&target-rva<bytesInTable)||Offset(target,1,true)<0||!Exports.Add(label))continue;
                if(label.StartsWith("WinHttp",StringComparison.Ordinal))winHttp++;
                if(label=="LimbusVisualPlugin_Initialize")Generic=true;
                if(label=="SkillFormSwitch_Initialize")Form=true;
            }
            WinProxy=winHttp>=40;
            IsHost=WinProxy&&(Encoding.Unicode.GetString(data).IndexOf("VisualPlugins",StringComparison.Ordinal)>=0||Encoding.ASCII.GetString(data).IndexOf("VisualPlugins",StringComparison.Ordinal)>=0);
        }
    }
    static bool ValidHost(string path,string digest){
        if(!Fs.Digest(digest)||!File.Exists(Fs.Io(path)))return false;
        var len=new FileInfo(Fs.Io(path)).Length;
        if(len<4096||len>16777216)return false;
        return new NativeImage(File.ReadAllBytes(Fs.Io(path))).IsHost;
    }
    static bool ModuleId(string id){
        return id!=null&&Regex.IsMatch(id,@"\A[a-z][a-z0-9_-]{0,47}\z")&&
            id!="skillformswitch"&&id!="winhttp_alt"&&!Protected.Contains(id+".dll",Fs.Eq);
    }
    static byte[] DescriptorBytes(Mod m,string target){
        string id=Path.GetFileNameWithoutExtension(target);
        var dll=m.Parts.Single(t=>t.Target==Visual+(id=="form"?"SkillFormSwitch":id)+".dll");
        return Encoding.ASCII.GetBytes("LVHPLUGIN1\n"+id+"\n"+dll.Hash+"\n");
    }
    static void AddDescriptor(Mod m,string id,Option option,Dictionary<string,string> files,string source,Dictionary<string,string> paths){
        string target=Visual+id+".plugin";
        string provided;
        if(files.TryGetValue(source,out provided)){
            var digest=Abi(provided,id);
            Fs.Need(digest==m.Parts.Single(x=>x.Target==option.Targets[0]).Hash,"LVH 描述与 DLL 不匹配 · "+id);
            Add(m,target,provided,null,null,paths,true);
        }else{
            byte[] data=DescriptorBytes(m,target);
            m.Parts.Add(new Part{Target=target,Hash=Fs.Hash(data),Size=data.Length,Source="",Generated=true});
        }
        option.Targets.Add(target);
    }
    void KeepGenerated(Mod m){
        foreach(var part in m.Parts.Where(x=>x.Generated||x.FieldPatch!=null)){
            var bytes=part.FieldPatch??DescriptorBytes(m,part.Target);
            Fs.Need(Fs.Hash(bytes)==part.Hash,"LVH 描述文件不匹配");
            var dest=Blob(part.Hash);
            if(!Fs.Exists(dest)){Directory.CreateDirectory(Fs.Io(Path.GetDirectoryName(dest)));Fs.Write(dest,bytes);}
            Fs.Need(Fs.Actual(dest)==part.Hash,"LVH 描述缓存损坏");
        }
    }
    static bool LooseNative(Mod m,Dictionary<string,string> files,Dictionary<string,string> paths,bool mixed){
        if(Fs.Eq.Equals(Path.GetExtension(m.Origin),".plugin")||files.Keys.Any(k=>Has("/"+k,"/BepInEx/plugins/")||Has("/"+k,"/LvbGuest/")))return false;
        var dlls=files.Keys.Where(k=>k.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(dlls.Length==0)return false;
        var inVisual=dlls.Where(k=>Has("/"+k,"/VisualPlugins/")).ToArray();
        bool explicitTree=inVisual.Length>0;
        bool legacy=!mixed&&!explicitTree&&dlls.Length==1&&files.Keys.Any(k=>k.EndsWith(".plugin",StringComparison.OrdinalIgnoreCase))&&
            !Fs.Eq.Equals(Path.GetExtension(m.Origin),".dll");
        var modules=new List<Tuple<string,string,string>>();
        var handled=new HashSet<string>(Fs.Eq);
        foreach(string key in explicitTree?inVisual:dlls){
            string path=files[key],baseName=Path.GetFileName(key),prefix=key.Substring(0,key.Length-baseName.Length);
            if(Fs.Eq.Equals(baseName,"winhttp.dll")||Fs.Eq.Equals(baseName,Alt)){
                if(!explicitTree&&ValidHost(path,Fs.Sha(path)))continue;
                if(explicitTree)throw new InvalidDataException("插件目录不能包含加载器");
                return false;
            }
            if(new FileInfo(Fs.Io(path)).Length>67108864)continue;
            var image=new NativeImage(File.ReadAllBytes(Fs.Io(path)));
            if(!image.Generic&&!image.Form)continue;
            string id=image.Form?"form":Path.GetFileNameWithoutExtension(baseName).ToLowerInvariant();
            if(!image.Form&&image.Name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)){
                var embedded=image.Name.Substring(0,image.Name.Length-4).ToLowerInvariant();
                if(ModuleId(embedded)&&!Reserved.Contains(id,Fs.Eq)&&!files.ContainsKey(prefix+id+".plugin"))id=embedded;
            }
            // Explicit .plugin drops remain Guest imports. A matching original
            // DLL, a VisualPlugins layout or an explicit .dll drop opts into direct loading.
            if(legacy&&(!Fs.Eq.Equals(baseName,image.Name)||!files.ContainsKey(prefix+id+".plugin")))return false;
            Fs.Need(ModuleId(id)&&id!="frame"&&(image.Form||id!="form")&&!Protected.Contains(baseName,Fs.Eq),"不支持或保留的原生组件名 · "+baseName);
            string canonical=(image.Form?"SkillFormSwitch":id)+".dll";
            Fs.Rel(canonical);
            modules.Add(Tuple.Create(key,id,prefix));
            handled.Add(key);
        }
        if(modules.Count==0){
            Fs.Need(!explicitTree,"VisualPlugins 中未找到具有有效 x64 导出入口的 LVH 插件");
            return false;
        }
        foreach(string key in dlls.Where(k=>!handled.Contains(k))){
            string name=Path.GetFileName(key),h=Fs.Sha(files[key]);
            Fs.Need((Fs.Eq.Equals(name,"winhttp.dll")||Fs.Eq.Equals(name,Alt))&&ValidHost(files[key],h),
                "含未识别或混合 DLL，请分开导入 · "+key);
            Add(m,Alt,files[key],h,null,paths,true);
        }
        foreach(var module in modules.OrderBy(t=>t.Item2,StringComparer.Ordinal)){
            string key=module.Item1,id=module.Item2,prefix=module.Item3;
            string dll=Visual+(id=="form"?"SkillFormSwitch":id)+".dll";
            Add(m,dll,files[key],null,null,paths,true);
            var o=new Option{Id="lvh-"+id,Group="原版 LVH",Name=Path.GetFileNameWithoutExtension(dll),Description="原生插件 · 核对来源后信任"};
            o.Targets.Add(dll);
            string desc=prefix+id+".plugin";
            AddDescriptor(m,id,o,files,desc,paths);handled.Add(desc);
            foreach(string rel in new[]{id+"/display.flag",id+"/ui.flag"}){
                if(!files.ContainsKey(prefix+rel)||!NativeTarget(Visual+rel))continue;
                Add(m,Visual+rel,files[prefix+rel],null,null,paths,true);
                o.Targets.Add(Visual+rel);handled.Add(prefix+rel);
            }
            if(files.ContainsKey(prefix+"frame.flag")&&!handled.Contains(prefix+"frame.flag")){
                Add(m,Visual+"frame.flag",files[prefix+"frame.flag"],null,null,paths,true);
                m.Options.Add(new Option{Id="lvh-frame",Group="原版 LVH",Name="frame",Targets=new List<string>{Visual+"frame.flag"}});
                handled.Add(prefix+"frame.flag");
            }
            m.Options.Add(o);
        }
        Fs.Need(!files.Keys.Any(k=>!handled.Contains(k)&&Regex.IsMatch(k,@"\.(plugin|disable|flag)$",RegexOptions.IgnoreCase)),
            "包中存在未匹配的描述文件、停用标记或未知开关，请核对后分开导入");
        if(modules.Count==1)m.Name=modules[0].Item2=="form"?"SkillFormSwitch":modules[0].Item2;
        m.Kind="原版 LVH";m.Art="guest";m.Fingerprint=NativeDigest(m);
        m.Note="已核对 x64 导出入口。"+(m.Parts.Any(p=>p.Generated)?"缺少的 .plugin 描述由 LMM 按 DLL 哈希生成。":"已核对配套描述。")+
            "需已信任的共享宿主。接口版本及外部资源依赖需启动后验证。";
        return true;
    }
}
}
