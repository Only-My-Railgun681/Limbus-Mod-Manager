using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace Lmm {
// Read only the public x64 export directory. Never load GameAssembly or
// interpret an inaccessible or malformed image as a missing entry point.
internal static class UnityEntry {
    static readonly byte[] Required=Encoding.ASCII.GetBytes("il2cpp_init\0");
    static long FileOffset(MemoryMappedViewAccessor image,long sections,int count,uint rva,long size){
        if(rva==0)throw new InvalidDataException();
        for(int n=0;n<count;n++){
            long header=sections+n*40;
            long delta=(long)rva-image.ReadUInt32(header+12);
            if(delta<0||delta+size>image.ReadUInt32(header+16))continue;
            long start=image.ReadUInt32(header+20)+delta;
            if(start+size<=image.Capacity)return start;
        }
        throw new InvalidDataException();
    }
    internal static bool? Check(string path){
        try{
            Fs.Safe(path);
            using(var f=new FileStream(Fs.Io(path),FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                if(f.Length<128||f.Length>Int32.MaxValue)return null;
                using(var map=MemoryMappedFile.CreateFromFile(f,null,0,MemoryMappedFileAccess.Read,HandleInheritability.None,true))
                using(var v=map.CreateViewAccessor(0,f.Length,MemoryMappedFileAccess.Read)){
                    if(v.ReadUInt16(0)!=0x5a4d)return null;
                    long pe=v.ReadUInt32(60);
                    if(pe<64||pe>f.Length-144||v.ReadUInt32(pe)!=0x4550||v.ReadUInt16(pe+4)!=0x8664||
                       (v.ReadUInt16(pe+22)&0x2000)==0)return null;
                    int count=v.ReadUInt16(pe+6),opt=v.ReadUInt16(pe+20);
                    long h=pe+24,sections=h+opt;
                    if(count==0||count>96||opt<120||sections+count*40>f.Length||v.ReadUInt16(h)!=0x20b)return null;
                    if(v.ReadUInt32(h+108)==0)return false;
                    uint dir=v.ReadUInt32(h+112),size=v.ReadUInt32(h+116);
                    if(dir==0&&size==0)return false;
                    if(size<40)return null;
                    long table=FileOffset(v,sections,count,dir,40);
                    uint names=v.ReadUInt32(table+24),funcs=v.ReadUInt32(table+20);
                    if(names==0)return false;
                    if(names>65536||funcs==0||funcs>65536)return null;
                    long ids=FileOffset(v,sections,count,v.ReadUInt32(table+32),4L*names);
                    long ord=FileOffset(v,sections,count,v.ReadUInt32(table+36),2L*names);
                    long entries=FileOffset(v,sections,count,v.ReadUInt32(table+28),4L*funcs);
                    for(int i=0;i<names;i++){
                        uint name=v.ReadUInt32(ids+4*i);
                        long start=FileOffset(v,sections,count,name,1);
                        if(v.ReadByte(start)!=Required[0])continue;
                        int j=1;
                        while(j<Required.Length&&start+j<f.Length&&v.ReadByte(start+j)==Required[j])j++;
                        if(j!=Required.Length)continue;
                        int index=v.ReadUInt16(ord+2*i);
                        if(index>=funcs)return null;
                        return v.ReadUInt32(entries+index*4)!=0;
                    }
                    return false;
                }
            }
        }catch(Exception){return null;}
    }
}
public partial class Manager {
    static DateTime Stamp(string path){
        try{return File.GetLastWriteTimeUtc(Fs.Io(path));}catch(Exception){return DateTime.MinValue;}
    }
    public bool GameFileChanged(Audit a){
        return a!=null&&a.GameReady&&a.GameStamp!=Stamp(GP("GameAssembly.dll"));
    }
    void CheckLoader(Audit a){
        string file=GP("GameAssembly.dll"),log=GP("BepInEx/LogOutput.log");
        a.GameStamp=Stamp(file);
        bool hasLog=File.Exists(Fs.Io(log));
        var stamp=Stamp(log);
        a.BepLogStale=hasLog&&stamp<a.GameStamp;
        if(hasLog)a.BepLogTime=stamp.ToLocalTime().ToString("MM-dd HH:mm:ss");
        if(a.ParkedBep&&a.ParkedMode!=""){a.BepState="paused";return;}
        if(!a.Bep||!a.Doorstop)return;
        a.BepState="pending";
        bool? entry=UnityEntry.Check(file);
        if(entry==false){
            a.BepState="incompatible";
            a.BepNote="游戏已更新，当前 BepInEx 暂不兼容。请勿反复重装或删除缓存。可先使用兼容的原版 LVH 模组或独立皮肤，等待加载器更新。";
            a.BepEvidence="GameAssembly.dll 缺少标准 il2cpp_init 导出。";
        }else if(a.BepLogStale){
            a.BepState="stale";
            a.BepNote="游戏更新后尚未验证 BepInEx。请正常启动一次游戏，退出后再核对。无需重装或删除缓存。";
        }else if(!entry.HasValue){
            a.BepState="unverified";
            if(!File.Exists(Fs.Io(file)))return;
            a.BepNote="暂时无法核对游戏入口。请等待游戏更新完成后刷新，无需删除缓存。";
            a.BepEvidence="无法读取或识别 GameAssembly.dll。";
        }
        if(a.BepLogStale)a.BepEvidence+="启动日志 "+a.BepLogTime+" 早于游戏文件 "+a.GameStamp.ToLocalTime().ToString("MM-dd HH:mm:ss")+"。";
        if(a.BepNote!="")a.Alerts.Add(a.BepNote);
    }
}
}
