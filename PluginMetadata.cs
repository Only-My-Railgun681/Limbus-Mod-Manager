using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;

namespace Lmm {
public sealed class PluginInfo {
    public string Assembly="",Target="",Hash="";
    public List<string> References=new List<string>(),Ids=new List<string>(),Names=new List<string>();
    public List<string> Hard=new List<string>(),Soft=new List<string>(),Excludes=new List<string>();
}
// A bounded ECMA-335 metadata reader. Never resolve a type, load the assembly or run an attribute constructor.
internal sealed class PluginMetadata {
    readonly byte[] data;
    int start,end,strings,stringsEnd,blobs,blobsEnd,tables,tablesEnd;
    int str,blob,guid;
    readonly int[] rows=new int[64],sizes=new int[64],offsets=new int[64];
    const string Invalid="托管程序集元数据无效";
    void Range(int p,int n,int limit){if(p<0||n<0||p>limit-n)throw new InvalidDataException(Invalid);}
    int U16(int i){Range(i,2,data.Length);return BitConverter.ToUInt16(data,i);}
    int I32(int i){Range(i,4,data.Length);return BitConverter.ToInt32(data,i);}
    int Index(int i,int n){return n==2?U16(i):I32(i);}
    int Map(int pe,int address,int n){
        int count=U16(pe+6),first=checked(pe+24+U16(pe+20));
        Fs.Need(count<=96&&address>0&&n>0,Invalid);
        for(int i=0;i<count;i++){
            int s=first+40*i;
            long d=(long)address-I32(s+12),pos=I32(s+20)+d;
            if(d>=0&&d+n<=I32(s+16)&&pos>=0&&pos+n<=data.Length)return (int)pos;
        }
        throw new InvalidDataException(Invalid);
    }
    string Zero(int pos,int limit,int max){
        Range(pos,1,limit);
        int stop=Array.IndexOf(data,(byte)0,pos,Math.Min(max,limit-pos));
        Fs.Need(stop>=pos,Invalid);
        return Fs.Utf.GetString(data,pos,stop-pos);
    }
    string Name(int at){
        int n=Index(at,str);
        Fs.Need(n>=0&&n<stringsEnd-strings,Invalid);
        return Zero(strings+n,stringsEnd,4096);
    }
    int Compressed(ref int p,int limit){
        Range(p,1,limit);
        int n=data[p++];
        if(n<128)return n;
        if(n<192){Range(p,1,limit);return ((n&63)<<8)+data[p++];}
        Fs.Need(n<224,Invalid);Range(p,3,limit);
        return ((n&31)<<24)+(data[p++]<<16)+(data[p++]<<8)+data[p++];
    }
    string Ser(ref int p,int limit){
        int len=Compressed(ref p,limit);
        Fs.Need(len<=4096,Invalid);Range(p,len,limit);
        string s=Fs.Utf.GetString(data,p,len);p+=len;return s;
    }
    int Row(int n,int id){
        Fs.Need(id>0&&id<=rows[n],Invalid);
        return offsets[n]+(id-1)*sizes[n];
    }
    int Ix(int t){return rows[t]<65536?2:4;}
    int Coded(int bits,params int[] tags){return tags.Any(t=>rows[t]>=(65536>>bits))?4:2;}
    int scope,parent,attribute,ctor;
    void Tables(){
        Range(tables,24,tablesEnd);
        int flags=data[tables+6],p=tables+24;
        str=(flags&1)==0?2:4;guid=(flags&2)==0?2:4;blob=(flags&4)==0?2:4;
        for(int i=0;i<64;i++)if((data[tables+8+i/8]&(1<<(i%8)))!=0){
            rows[i]=I32(p);p+=4;Fs.Need(rows[i]>=0&&rows[i]<=data.Length,Invalid);
        }
        if((flags&64)!=0)p+=4;
        scope=Coded(2,0,26,35,1);parent=Coded(3,2,1,26,6,27);
        attribute=Coded(5,6,4,1,2,8,9,10,0,14,23,20,17,26,27,32,35,38,39,40,42,44,43);
        ctor=Coded(3,6,10);
        int type=Coded(2,2,1,27);
        // Table widths from Module (0) through AssemblyRef (35).
        int[] widths={
            2+str+3*guid,scope+2*str,4+2*str+type+Ix(4)+Ix(6),Ix(4),
            2+str+blob,Ix(6),8+str+blob+Ix(8),Ix(8),4+str,Ix(2)+type,
            parent+str+blob,2+Coded(2,4,8,23)+blob,attribute+ctor+blob,
            Coded(1,4,8)+blob,2+Coded(2,2,6,32)+blob,6+Ix(2),4+Ix(4),blob,
            Ix(2)+Ix(20),Ix(20),2+str+type,Ix(2)+Ix(23),Ix(23),2+str+blob,
            2+Ix(6)+Coded(1,20,23),Ix(2)+2*Coded(1,6,10),str,blob,
            2+Coded(1,4,6)+str+Ix(26),4+Ix(4),8,4,16+blob+2*str,4,12,12+2*blob+2*str
        };
        for(int i=0;i<widths.Length;i++){
            sizes[i]=widths[i];offsets[i]=p;
            int bytes=checked(rows[i]*sizes[i]);Range(p,bytes,tablesEnd);p+=bytes;
        }
        Fs.Need(rows[32]==1&&rows[12]<=500000&&rows[35]<=16384,Invalid);
    }
    PluginMetadata(byte[] bytes){
        data=bytes;
        int pe=I32(60);
        Fs.Need(pe>=64&&pe<=data.Length-24&&I32(pe)==0x4550,Invalid);
        int opt=pe+24,kind=U16(opt);
        Fs.Need(kind==0x10b||kind==0x20b,Invalid);
        int cli=Map(pe,I32(opt+(kind==0x10b?96:112)+14*8),16);
        int len=I32(cli+12);
        start=Map(pe,I32(cli+8),len);end=start+len;
        Fs.Need(I32(start)==0x424a5342,Invalid);
        int vlen=I32(start+12);Range(start+16,vlen,end);
        int p=(start+16+vlen+3)&~3;
        int count=U16(p+2);p+=4;Fs.Need(count<=32,Invalid);
        for(int i=0;i<count;i++){
            Range(p,9,end);
            int off=I32(p),size=I32(p+4);Range(off,size,len);
            string name=Zero(p+8,end,32);
            if(name=="#Strings"){strings=start+off;stringsEnd=strings+size;}
            if(name=="#Blob"){blobs=start+off;blobsEnd=blobs+size;}
            if(name=="#~"||name=="#-"){tables=start+off;tablesEnd=tables+size;}
            p=(p+8+name.Length+4)&~3;
        }
        Fs.Need(strings>0&&blobs>0&&tables>0,Invalid);Tables();
    }
    PluginInfo Collect(){
        var info=new PluginInfo{Assembly=Name(Row(32,1)+16+blob)};
        for(int i=1;i<=rows[35];i++)info.References.Add(Name(Row(35,i)+12+blob));
        for(int i=1;i<=rows[12];i++){
            int ca=Row(12,i),owner=Index(ca,attribute),constructor=Index(ca+attribute,ctor);
            if((owner&31)!=3||(constructor&7)!=3)continue; // TypeDef, MemberRef
            int member=Row(10,constructor>>3),refType=Index(member,parent);
            if((refType&7)!=1)continue;
            int row=Row(1,refType>>3),resolution=Index(row,scope);
            if((resolution&3)!=2)continue;
            string provider=Name(Row(35,resolution>>2)+12+blob);
            if(provider!="BepInEx"&&provider!="BepInEx.Core")continue;
            if(Name(row+scope+str)!="BepInEx"||Name(member+parent)!=".ctor")continue;
            string attr=Name(row+scope);
            if(attr!="BepInPlugin"&&attr!="BepInDependency"&&attr!="BepInIncompatibility")continue;
            int idx=Index(ca+attribute+ctor,blob);Range(idx,1,blobsEnd-blobs);
            int cursor=blobs+idx,len=Compressed(ref cursor,blobsEnd);
            Range(cursor,len,blobsEnd);int limit=cursor+len;
            Fs.Need(len>=5&&U16(cursor)==1,Invalid);cursor+=2;
            var id=Ser(ref cursor,limit);
            Fs.Need(id.Length>0&&id.Length<=200&&!id.Any(Char.IsControl),Invalid);
            if(attr=="BepInPlugin"){
                var name=Ser(ref cursor,limit);Ser(ref cursor,limit);
                Fs.Need(name.Length>0&&!name.Any(Char.IsControl),Invalid);
                info.Ids.Add(id);info.Names.Add(name);
            }else if(attr=="BepInIncompatibility")info.Excludes.Add(id);
            else{
                // DependencyFlags.SoftDependency is 2. The minimum-version overload is hard.
                bool soft=limit-cursor==6&&I32(cursor)==2;
                (soft?info.Soft:info.Hard).Add(id);
            }
        }
        return info;
    }
    public static PluginInfo Read(byte[] bytes){
        try{return new PluginMetadata(bytes).Collect();}
        catch(Exception e){
            if(e is InvalidDataException||e is ArgumentException||e is OverflowException||e is IndexOutOfRangeException)return null;
            throw;
        }
    }
}
}
