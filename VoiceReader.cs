using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Lmm {
// The desktop dispatches bank reads to the CLI. Never load a DLL supplied by a mod.
public partial class Manager {
    internal static bool AudioRuntime(byte[] data){
        if(!PeDll(data,true))return false;
        var image=new NativeImage(data);
        var required=new[]{"System_CreateSound","Sound_GetNumSubSounds","Sound_GetSubSound","Sound_GetName",
            "Sound_GetDefaults","Sound_GetFormat","Sound_GetLength","Sound_SeekData","Sound_ReadData","Sound_Release",
            "Studio_System_Release","Studio_System_Create","Studio_System_GetCoreSystem","System_SetOutput","Studio_System_Initialize"};
        return required.All(s=>image.Exports.Contains("FMOD_"+s));
    }
}
internal sealed class VoiceReader : IDisposable {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Ansi)]static extern IntPtr GetProcAddress(IntPtr module,string name);
    [DllImport("kernel32.dll")]static extern bool FreeLibrary(IntPtr module);
    delegate int Create(out IntPtr studio,uint version);
    delegate int Core(IntPtr studio,out IntPtr core);
    delegate int Output(IntPtr core,int output);
    delegate int Init(IntPtr studio,int channels,uint sf,uint cf,IntPtr extra);
    delegate int Open(IntPtr core,IntPtr data,uint mode,IntPtr info,out IntPtr sound);
    delegate int Count(IntPtr sound,out int n);
    delegate int Sub(IntPtr sound,int i,out IntPtr sub);
    delegate int Name(IntPtr sub,[Out]byte[] name,int size);
    delegate int Format(IntPtr sub,out int type,out int format,out int channels,out int bits);
    delegate int Defaults(IntPtr sub,out float hz,out int priority);
    delegate int Length(IntPtr sub,out uint length,int unit);
    delegate int Seek(IntPtr sub,uint sample);
    delegate int Read(IntPtr sub,IntPtr pcm,uint size,out uint got);
    delegate int Release(IntPtr obj);
    IntPtr module,studio,core;
    Open open;Count count;Sub sub;Name name;Format format;Defaults defaults;Length length;Seek seek;Read read;Release release,close;
    T Api<T>(string symbol) where T:class{
        var fn=GetProcAddress(module,"FMOD_"+symbol);
        Fs.Need(fn!=IntPtr.Zero,"缺少本机 FMOD 接口 "+symbol);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(fn,typeof(T));
    }
    static void Ok(int code){Fs.Need(code==0,"本机 FMOD 读取失败 "+code);}
    public VoiceReader(Manager manager){
        Fs.Need(!String.IsNullOrEmpty(manager.Game)&&File.Exists(manager.GP("LimbusCompany.exe")),"请先确认游戏目录");
        string path=manager.GP("LimbusCompany_Data/Plugins/x86_64/fmodstudio.dll");
        Fs.Safe(path);
        Fs.Need(File.Exists(path),"缺少游戏自带 FMOD，无法核对录音");
        using(var guard=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Fs.Need(guard.Length<=67108864&&Manager.AudioRuntime(File.ReadAllBytes(Fs.Io(path))),"游戏 FMOD 不是有效的 x64 DLL 或缺少必要的导出，未执行解码");
            module=LoadLibraryEx(path,IntPtr.Zero,0x800);
        }
        Fs.Need(module!=IntPtr.Zero,"无法打开游戏自带 FMOD");
        try{
            open=Api<Open>("System_CreateSound");count=Api<Count>("Sound_GetNumSubSounds");
            sub=Api<Sub>("Sound_GetSubSound");name=Api<Name>("Sound_GetName");
            defaults=Api<Defaults>("Sound_GetDefaults");format=Api<Format>("Sound_GetFormat");
            length=Api<Length>("Sound_GetLength");seek=Api<Seek>("Sound_SeekData");read=Api<Read>("Sound_ReadData");
            release=Api<Release>("Sound_Release");close=Api<Release>("Studio_System_Release");
            Ok(Api<Create>("Studio_System_Create")(out studio,0x20226));
            Ok(Api<Core>("Studio_System_GetCoreSystem")(studio,out core));
            Ok(Api<Output>("System_SetOutput")(core,4));
            Ok(Api<Init>("Studio_System_Initialize")(studio,32,4,3,IntPtr.Zero));
        }catch{Dispose();throw;}
    }
    public void Dispose(){
        if(studio!=IntPtr.Zero){close(studio);studio=IntPtr.Zero;}
        if(module!=IntPtr.Zero){FreeLibrary(module);module=IntPtr.Zero;}
    }
    public sealed class Audio {
        public string Key;
        public int Channels,Rate;
        public short[] Pcm;
        public int Frames {get{return Pcm.Length/Channels;}}
        public double Seconds {get{return (double)Frames/Rate;}}
        public byte[] Wave(){
            using(var stream=new MemoryStream())
            using(var w=new BinaryWriter(stream)){
                w.Write(0x46464952);w.Write(36+2*Pcm.Length);w.Write(0x45564157);w.Write(0x20746d66);
                w.Write(16);w.Write((short)1);w.Write((short)Channels);w.Write(Rate);w.Write(2*Rate*Channels);
                w.Write((short)(2*Channels));w.Write((short)16);w.Write(0x61746164);w.Write(2*Pcm.Length);
                var data=new byte[Pcm.Length*2];Buffer.BlockCopy(Pcm,0,data,0,data.Length);w.Write(data);
                return stream.ToArray();
            }
        }
    }
    Audio Decode(IntPtr s,int index){
        var text=new byte[512];if(index>=0)Ok(name(s,text,text.Length));
        string key=Encoding.UTF8.GetString(text).TrimEnd('\0');
        int type,fmt,channels,bits,priority;float hz;uint bytes;
        Ok(format(s,out type,out fmt,out channels,out bits));Ok(defaults(s,out hz,out priority));Ok(length(s,out bytes,4));
        bool integer=index<0&&(bits==24&&fmt==3||bits==32&&fmt==4);
        Fs.Need((bits==16&&fmt==2||bits==32&&fmt==5||integer)&&channels>=1&&channels<=2&&hz>=8000&&hz<=96000&&bytes>0&&bytes<48000000&&bytes%((bits/8)*channels)==0,"录音格式或时长不支持 · "+fmt+" / "+bits+" 位");
        var a=new Audio{Rate=(int)Math.Round(hz),Channels=channels,Key=key==""?"#"+index:key,Pcm=new short[bytes/(bits/8)]};
        Ok(seek(s,0));
        float[] floats=fmt==5?new float[a.Pcm.Length]:null;
        byte[] wide=integer?new byte[bytes]:null;
        var pinned=GCHandle.Alloc(integer?(object)wide:floats!=null?(object)floats:a.Pcm,GCHandleType.Pinned);
        try{
            uint done=0;
            while(done<bytes){
                uint frame=(uint)(bits/8*channels);
                uint got,ask=Math.Min(65536u/frame*frame,bytes-done);
                int code=read(s,IntPtr.Add(pinned.AddrOfPinnedObject(),(int)done),ask,out got);
                Fs.Need((code==0||code==16)&&got>0&&got<=ask,index<0?"录音未完整解码，请检查文件是否损坏":"录音未完整解码 · "+a.Key);
                done+=got;
            }
        }finally{pinned.Free();}
        if(integer)for(int i=0;i<a.Pcm.Length;i++)a.Pcm[i]=BitConverter.ToInt16(wide,(i+1)*(bits/8)-2);
        if(floats!=null)for(int i=0;i<floats.Length;i++)a.Pcm[i]=(short)Math.Max(-32768,Math.Min(32767,floats[i]*32768));
        return a;
    }
    public Audio LooseSound(byte[] data){
        IntPtr info=Marshal.AllocHGlobal(224),sound=IntPtr.Zero;
        var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
        try{
            Marshal.Copy(new byte[224],0,info,224);Marshal.WriteInt32(info,224);Marshal.WriteInt32(info,4,data.Length);
            // ACCURATETIME indexes compressed frames before using the PCM length (notably MP3).
            Ok(open(core,pin.AddrOfPinnedObject(),0x6880,info,out sound));
            return Decode(sound,-1);
        }finally{
            if(sound!=IntPtr.Zero)release(sound);
            Marshal.FreeHGlobal(info);pin.Free();
        }
    }
    // Each FEV bank may contain multiple FSB5 sections. Keep the memory pinned until release.
    public IEnumerable<Audio> Sounds(string file,int selected=-1,HashSet<int> wanted=null){
        Fs.Safe(file);
        Fs.Need(new FileInfo(file).Length<=268435456,"语音库超过 256 MiB");
        var data=File.ReadAllBytes(file);
        Fs.Need(data.Length>60&&(Encoding.ASCII.GetString(data,0,4)=="FSB5"||
            Encoding.ASCII.GetString(data,0,4)=="RIFF"&&Encoding.ASCII.GetString(data,8,4)=="FEV "),"无法识别音频容器");
        int ordinal=0,blocks=0;
        for(int at=0;at<=data.Length-60;at++){
            if(data[at]!=70||data[at+1]!=83||data[at+2]!=66||data[at+3]!=53||BitConverter.ToInt32(data,at+4)!=1)continue;
            int n=BitConverter.ToInt32(data,at+8);
            long size=60L+BitConverter.ToUInt32(data,at+12)+BitConverter.ToUInt32(data,at+16)+BitConverter.ToUInt32(data,at+20);
            Fs.Need(n>0&&n<=12000&&ordinal+n<=20000&&++blocks<=32&&size<=data.Length-at&&size>60&&BitConverter.ToUInt32(data,at+12)>=8*n,"语音库目录异常");
            if(selected>=ordinal+n){ordinal+=n;at+=(int)size-1;continue;}
            var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
            IntPtr info=Marshal.AllocHGlobal(224),parent=IntPtr.Zero;
            try{
                Marshal.Copy(new byte[224],0,info,224);Marshal.WriteInt32(info,224);Marshal.WriteInt32(info,4,(int)size);
                Ok(open(core,IntPtr.Add(pin.AddrOfPinnedObject(),at),0x2880,info,out parent));
                int total;Ok(count(parent,out total));Fs.Need(n==total,"语音库条数与目录不符");
                for(int i=0;i<n;i++,ordinal++){
                    if(selected>=0&&selected!=ordinal||wanted!=null&&!wanted.Contains(ordinal))continue;
                    IntPtr item;Ok(sub(parent,i,out item));
                    Audio a;try{a=Decode(item,ordinal);}finally{release(item);}
                    yield return a;
                    if(selected>=0)yield break;
                }
            }finally{
                if(parent!=IntPtr.Zero)release(parent);
                Marshal.FreeHGlobal(info);pin.Free();
            }
            at+=(int)size-1;
        }
        Fs.Need(ordinal!=0,"没有可解码的 FSB5 录音");
    }
    // Compare aligned energy envelopes and waveform shape on a common time base.
    // Gain, codec and sample-rate changes alone do not imply a different spoken line.
    static double[] Signal(Audio a,bool envelope){
        int n=(int)(Math.Min(120,a.Seconds)*(envelope?100:4000));
        var v=new double[n];int channels=a.Channels;
        for(int i=0;i<n;i++){
            if(envelope){
                int start=i*a.Rate/100,end=(i+1)*a.Rate/100;
                double power=0;
                for(int j=start;j<end;j++){double x=a.Pcm[j*channels];power+=x*x;}
                v[i]=Math.Sqrt(power/(end-start));
            }else{
                double pos=(double)i*a.Rate/4000;
                int left=(int)pos;
                v[i]=a.Pcm[left*channels]+(pos-left)*(a.Pcm[(left+1)*channels]-a.Pcm[left*channels]);
            }
        }
        return v;
    }
    static double Match(double[] a,double[] b,int shift){
        int n=Math.Min(a.Length,b.Length);
        double peak=0;
        for(int q=0;q<=shift*2;q++){
            int lag=(q%2==0?1:-1)*((q+1)/2);
            double aa=0,bb=0,ab=0;
            for(int i=Math.Max(0,-lag);i<n-Math.Max(0,lag);i++){
                double u=a[i],v=b[i+lag];aa+=u*u;bb+=v*v;ab+=u*v;
            }
            if(aa>0&&bb>0)peak=Math.Max(peak,Math.Abs(ab)/Math.Sqrt(aa*bb));
            if(peak>.97)break;
        }
        return peak;
    }
    public static string Compare(Audio a,Audio b){
        var x=Signal(a,true);var y=Signal(b,true);
        bool one=x.Any(t=>t>16),two=y.Any(t=>t>16);
        if(!one||!two)return one==two?"近静音":two?"新增声音":"改为静音";
        double delta=Math.Abs(a.Seconds-b.Seconds);
        if(delta>.5&&delta>.25*Math.Min(a.Seconds,b.Seconds))return "时长明显变化";
        double env=Match(x,y,2);
        if(env<.78)return "波形变化";
        double score=Match(Signal(a,false),Signal(b,false),4);
        if(score>.90&&env>.96&&delta<.05)return "";
        if(score<.55&&env<.94)return "波形变化";
        return score>.90?"时长或剪辑变化":"待试听核对";
    }
}
}
