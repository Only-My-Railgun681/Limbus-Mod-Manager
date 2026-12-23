using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Lmm {
static partial class UnitySinner {
    // A streamed texture may only reference a node of this same UnityFS bundle.
    // The archive:/ path is never resolved against the filesystem.
    internal sealed class TextureScan {
        internal readonly Dictionary<string,Tuple<long,long>> Streams=new Dictionary<string,Tuple<long,long>>(Fs.Eq);
        internal readonly HashSet<int> Types=new HashSet<int>();
        internal readonly HashSet<string> Ids=new HashSet<string>();
        internal readonly HashSet<string> Wanted=new HashSet<string>();
        internal bool IndexOnly,Reference,Complete;
        internal Bitmap Picture;
        internal string Selected="";
        class Texture {
            internal int Width,Height,Format,Bytes,Rank;
            internal string Name,Id;
            internal long Offset;
        }
        readonly List<Texture> images=new List<Texture>();
        int seen;
        static readonly Regex Role=new Regex(@"\A(?:(?<id>[1-4][0-9]{4})_(?:normal|gacksung|awaken|erosion)(?:_info|_profile)?|(?:portrait|illustration|cover|character_card)(?:_?(?<id>\d{5}))?)\z",RegexOptions.IgnoreCase);
        internal void Visit(Func<long,int,byte[]> read,long start,uint size){
            if(++seen>4096)return;
            var raw=read(start,(int)Math.Min(384u,size));if(raw==null)return;
            int length=BitConverter.ToInt32(raw,0);
            if(length<4||length>96||length+4>raw.Length)return;
            string name=Encoding.ASCII.GetString(raw,4,length).ToLowerInvariant();
            var match=Role.Match(name);if(!match.Success)return;
            string id=match.Groups["id"].Value;
            // Unity 6 stripped Texture2D, little endian. Verify the expected layout
            // against the dimensions, mip count, payload size and object boundary.
            int at=(length+7)&~3;
            if(at+92>raw.Length)return;
            Func<int,int> field=i=>BitConverter.ToInt32(raw,at+i);
            int w=field(4),h=field(8),fmt=field(20),mips=field(24),total=field(12);
            if(w<112||h<112||w>4096||h>4096||w*h>8704000||w>h*3||h>w*3||mips<1||mips>16)return;
            int bytes=fmt==3?w*h*3:fmt==4?w*h*4:fmt==10||fmt==12?((w+3)/4)*((h+3)/4)*(fmt==10?8:16):0;
            if(bytes==0||total<bytes||total>bytes*2||mips==1&&bytes!=total||field(44)!=1||field(48)!=2)return;
            int inline=field(88);long offset=start+at+92;
            if(inline>0){
                if(inline!=total||at+92L+inline>size)return;
            }else{
                if(inline!=0||at+108>raw.Length||field(100)!=total)return;
                long stream=BitConverter.ToInt64(raw,at+92);int len=field(104);
                if(stream<0||len<1||at+108+len>raw.Length)return;
                string path=Encoding.ASCII.GetString(raw,at+108,len);
                Tuple<long,long> node;
                if(!Streams.TryGetValue(path.Substring(path.LastIndexOf('/')+1),out node)||stream>node.Item2-total)return;
                offset=node.Item1+stream;
            }
            if(id!="")Ids.Add(id);
            if(IndexOnly||Reference&&!Wanted.Contains(id))return;
            bool portrait=name.EndsWith("_profile");
            int rank=Reference?(portrait?80:10):name.EndsWith("_info")?80:portrait?40:60;
            if(w<320&&!portrait)rank-=35;
            if(name.Contains("gacksung"))rank+=5;
            if(Wanted.Contains(id))rank+=100;
            images.Add(new Texture{Offset=offset,Name=name,Id=id,Width=w,Height=h,Format=fmt,Bytes=bytes,Rank=rank});
        }
        internal void Finish(Func<long,int,byte[]> read){
            Complete=true;
            // Shared galleries can contain many unrelated identities.
            foreach(var t in images.Where(q=>Ids.Count<=1||Wanted.Contains(q.Id)).OrderByDescending(q=>q.Rank).Take(5)){
                var raw=read(t.Offset,t.Bytes);if(raw==null)continue;
                var image=Decode(raw,t);
                if(Manager.UsableCover(image)){Picture=image;Selected=t.Name;break;}
                image.Dispose();
            }
        }
        static int Color565(int v){
            return (v>>11)*255/31*65536+((v>>5)&63)*255/63*256+(v&31)*255/31;
        }
        static int Mix(int a,int b,int k,int n){
            int result=0;
            for(int s=0;s<24;s+=8)result|=((((a>>s)&255)*k+((b>>s)&255)*(n-k))/n)<<s;
            return result;
        }
        static Bitmap Decode(byte[] b,Texture t){
            int w=t.Width,h=t.Height,f=t.Format,i=0;
            var argb=new int[w*h];
            if(f==3||f==4){
                for(int y=h-1;y>=0;y--)for(int x=0;x<w;x++,i+=f)
                    argb[y*w+x]=((f==4?b[i+3]:255)<<24)|(b[i]<<16)|(b[i+1]<<8)|b[i+2];
            }else{
                var colors=new int[4];var alpha=new int[8];
                for(int y=0;y<h;y+=4)for(int x=0;x<w;x+=4){
                    ulong mask=0;
                    if(f==12){
                        alpha[0]=b[i];alpha[1]=b[i+1];int n=alpha[0]>alpha[1]?7:5;
                        alpha[6]=0;alpha[7]=255;
                        for(int j=1;j<n;j++)alpha[j+1]=((n-j)*alpha[0]+j*alpha[1])/n;
                        mask=BitConverter.ToUInt64(b,i)>>16;i+=8;
                    }
                    int a=BitConverter.ToUInt16(b,i),c=BitConverter.ToUInt16(b,i+2);
                    uint bits=BitConverter.ToUInt32(b,i+4);i+=8;
                    bool cut=f==10&&a<=c;
                    colors[0]=Color565(a);colors[1]=Color565(c);
                    colors[2]=Mix(colors[0],colors[1],cut?1:2,cut?2:3);
                    colors[3]=cut?0:Mix(colors[0],colors[1],1,3);
                    for(int j=0;j<16;j++,bits>>=2,mask>>=3){
                        int px=x+(j&3),py=h-1-y-(j>>2);if(px>=w||py<0)continue;
                        int s=(int)bits&3;
                        argb[py*w+px]=colors[s]|((f==12?alpha[mask&7]:cut&&s==3?0:255)<<24);
                    }
                }
            }
            var img=new Bitmap(w,h,PixelFormat.Format32bppArgb);
            var dst=img.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,img.PixelFormat);
            try{Marshal.Copy(argb,0,dst.Scan0,argb.Length);}finally{img.UnlockBits(dst);}
            return img;
        }
    }
}
}
