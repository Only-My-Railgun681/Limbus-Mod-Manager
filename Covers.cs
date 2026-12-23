using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.RegularExpressions;

namespace Lmm {
public partial class Manager {
    static string CoverHash(string value){return Fs.Hash(Fs.Utf.GetBytes(value)).Substring(0,32);}
    string CoverBase(Mod m,bool user){
        string seed=m.Id;
        if(!user){
            seed+="|v1|"+m.Digest+"|"+m.Cover+"|"+Cache;
            if(!String.IsNullOrEmpty(m.Cover)&&!String.IsNullOrEmpty(m.Location))
                seed+="|"+File.GetLastWriteTimeUtc(Fs.Io(Fs.At(m.Location,m.Cover))).Ticks;
        }
        return FileAt("covers/"+(user?"user-":"auto-")+CoverHash(seed)+".json");
    }
    public void ReadCover(Mod m){
        m.CustomCover=false;m.CoverThumb=m.CoverPreview=m.CoverSource="";
        foreach(bool user in new[]{true,false})try{
            string file=CoverBase(m,user);if(!Fs.Exists(file))continue;
            var entry=Fs.Load<Dictionary<string,string>>(file);
            string key=entry["key"];if(!Fs.Digest(key))continue;
            string full=FileAt("covers/"+key+".png"),small=FileAt("covers/"+key+(user?".thumb.png":".auto-thumb.png"));
            if(!Fs.Exists(full)||!Fs.Exists(small))continue;
            m.CoverSource=user?"自定义封面":entry["label"];
            m.CustomCover=user;m.CoverPreview=full;m.CoverThumb=small;
            return;
        }catch{}
    }
    static Bitmap Scaled(Image image,int limit){
        double ratio=Math.Min(1,(double)limit/Math.Max(image.Width,image.Height));
        var scaled=new Bitmap(Math.Max(1,(int)Math.Round(image.Width*ratio)),Math.Max(1,(int)Math.Round(image.Height*ratio)),PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(scaled)){
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.DrawImage(image,new Rectangle(0,0,scaled.Width,scaled.Height),0,0,image.Width,image.Height,GraphicsUnit.Pixel);
        }
        return scaled;
    }
    internal static bool UsableCover(Image image){
        if(image.Width<112||image.Height<112||image.Width>image.Height*3||image.Height>image.Width*3)return false;
        using(var probe=Scaled(image,64)){
            int pixels=0,n=probe.Width*probe.Height,w=probe.Width;
            var mask=new bool[n];
            var colors=new HashSet<int>();
            for(int y=0;y<probe.Height;y++){

                for(int x=0;x<probe.Width;x++){
                    var c=probe.GetPixel(x,y);bool opaque=c.A>=150;
                    if(opaque){pixels++;colors.Add(c.ToArgb()&0xf8f8f8);}
                    mask[y*w+x]=opaque;
                }
            }
            if(colors.Count<20||pixels<n/10)return false;
            // A transparent standing illustration is one silhouette. A Spine sheet
            // is many disconnected patches, even when both have similar coverage.
            var queue=new Queue<int>();int largest=0;
            for(int start=0;start<n;start++){
                if(!mask[start])continue;
                mask[start]=false;queue.Enqueue(start);int part=0;
                while(queue.Count>0){
                    int at=queue.Dequeue();part++;
                    foreach(int next in new[]{at-1,at+1,at-w,at+w}){
                        if(next<0||next>=n||!mask[next]||Math.Abs(next%w-at%w)>1)continue;
                        mask[next]=false;queue.Enqueue(next);
                    }
                }
                largest=Math.Max(part,largest);
            }
            return largest*100>=pixels*78;
        }
    }
    static byte[] Png(Image image,int size){
        using(var bitmap=Scaled(image,size))using(var s=new MemoryStream()){
            bitmap.Save(s,ImageFormat.Png);return s.ToArray();
        }
    }
    // Trim transparent margins only in the automatic list thumbnail, never the preview.
    static byte[] AutomaticThumb(Image image){
        using(var test=Scaled(image,240)){
            int w=test.Width,h=test.Height,x0=w,y0=h,x1=0,y1=0;
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                if(test.GetPixel(x,y).A<48)continue;
                x0=Math.Min(x0,x);x1=Math.Max(x1,x+1);y0=Math.Min(y0,y);y1=Math.Max(y1,y+1);
            }
            if(x0>=x1||y0>=y1||x0+y0+w-x1+h-y1<9)return Png(image,192);
            int left=Math.Max(0,x0-3)*image.Width/w,top=Math.Max(0,y0-3)*image.Height/h;
            int right=Math.Min(w,x1+3)*image.Width/w,bottom=Math.Min(h,y1+3)*image.Height/h;
            using(var crop=((Bitmap)image).Clone(Rectangle.FromLTRB(left,top,right,bottom),PixelFormat.Format32bppArgb))
                return Png(crop,192);
        }
    }
    void StoreCover(Mod m,Image image,string label,bool user){
        var data=Png(image,1280);
        string key=Fs.Hash(data),prefix=FileAt("covers/"+key);
        if(!Fs.Exists(prefix+".png"))Fs.Write(prefix+".png",data);
        string thumb=prefix+(user?".thumb.png":".auto-thumb.png");
        if(!Fs.Exists(thumb))Fs.Write(thumb,user?Png(image,192):AutomaticThumb(image));
        Fs.Save(CoverBase(m,user),new Dictionary<string,string>{{"key",key},{"label",label}});
        ReadCover(m);
    }
    static Bitmap PictureFile(string path){
        Fs.Safe(path);
        using(var stream=File.Open(Fs.Io(path),FileMode.Open,FileAccess.Read,FileShare.Read)){
            Fs.Need(stream.Length>=24&&stream.Length<=16777216,"封面须为 16 MB 以内的 PNG 或 JPEG 图片");
            var h=new byte[24];stream.Read(h,0,h.Length);stream.Position=0;
            Fs.Need(h[0]==137&&h[1]==80&&h[2]==78&&h[3]==71||h[0]==255&&h[1]==216,"请选择 PNG 或 JPEG 图片");
            using(var image=Image.FromStream(stream,false,false)){
                Fs.Need(image.Width>=32&&image.Height>=32&&image.Width<=8192&&image.Height<=8192&&
                    (long)image.Width*image.Height<=32000000,"封面尺寸不合适");
                return Scaled(image,1600);
            }
        }
    }
    public void SetCover(string id,string input){
        using(Lock()){
            var m=Db.Items.Single(x=>x.Id==id&&!x.Locked);
            if(input==null){File.Delete(Fs.Io(CoverBase(m,true)));ReadCover(m);return;}
            using(var picture=PictureFile(input))StoreCover(m,picture,"",true);
        }
    }
    static HashSet<string> CoverIds(Mod m){
        string text=m.Name+" "+m.Folder+" "+String.Join(" ",m.Guids)+" "+String.Join(" ",m.Parts.Select(p=>Path.GetFileName(p.Target)));
        return new HashSet<string>(Regex.Matches(text,@"(?<!\d)1(?:0[1-9]|1[012])\d{2}(?!\d)").Cast<Match>().Select(v=>v.Value));
    }
    // Fallback portraits are local references. Never resolve an identity from an unrelated gallery.
    Dictionary<string,List<string>> referenceIndex;
    void IndexReferences(){
        var byId=new Dictionary<string,List<string>>();
        string file=FileAt("covers/index-"+CoverHash(Cache)+".json");
        Dictionary<string,string[]> previous;
        try{previous=Fs.Load<Dictionary<string,string[]>>(file);}catch{previous=new Dictionary<string,string[]>();}
        var current=new Dictionary<string,string[]>();
        if(!Directory.Exists(Cache))return;
        Fs.Safe(Cache);
        foreach(string family in Directory.EnumerateDirectories(Fs.Io(Cache))){
            string name=Path.GetFileName(family);
            if(!Regex.IsMatch(name,@"\A[0-9a-fA-F]{32}\z"))continue;
            try{
                var versions=CacheVersions(name);if(versions.Length!=1)continue;
                string rel=versions[0];
                var installed=Installed.Files.FirstOrDefault(r=>Fs.Eq.Equals(r.Target,"cache/"+rel));
                var path=installed==null?Fs.At(Cache,rel):Blob(installed.Original);
                var info=new FileInfo(Fs.Io(path));if(!info.Exists||info.Length<16384||info.Length>536870912)continue;
                string stamp=CoverHash(path+"|"+info.Length+"|"+info.LastWriteTimeUtc.Ticks);
                string[] ids;
                if(!previous.TryGetValue(stamp,out ids)){
                    var scan=new UnitySinner.TextureScan{IndexOnly=true};
                    UnitySinner.ScanBundleSinners(path,null,scan);
                    ids=scan.Ids.ToArray();
                }
                current[stamp]=ids;
                foreach(string id in ids){
                    List<string> paths;
                    if(!byId.TryGetValue(id,out paths))byId[id]=paths=new List<string>();
                    paths.Add(path);
                }
            }catch{}
        }
        referenceIndex=byId;
        Fs.Save(file,current);
    }
    bool FromBundle(Mod m,string path,HashSet<string> ids,bool reference){
        var scan=new UnitySinner.TextureScan{Reference=reference};
        scan.Wanted.UnionWith(ids);
        UnitySinner.ScanBundleSinners(path,null,scan);
        using(var picture=scan.Picture){
            if(picture==null)return false;
            StoreCover(m,picture,(reference?"本机参考头像 · ":"模组内贴图 · ")+scan.Selected,false);
            return true;
        }
    }
    public void PrepareCover(Mod m){
        if(m.Locked||m.Blocked)return;
        ReadCover(m);if(m.CoverPreview!="")return;
        if(!String.IsNullOrEmpty(m.Cover)){
            string candidate=m.Cover;
            var tried=new HashSet<string>(Fs.Eq);
            while(!String.IsNullOrEmpty(candidate)&&tried.Add(candidate)&&tried.Count<=5){
                try{
                    using(var image=PictureFile(Fs.At(m.Location,candidate)))if(UsableCover(image)){
                        StoreCover(m,image,"模组图片",false);return;
                    }
                }catch{}
                candidate=DetectCover(m.Location,m.Parts.Select(p=>p.Source).Where(p=>!tried.Contains(p)));
            }
        }
        var ids=CoverIds(m);
        foreach(var part in m.Parts.Where(p=>p.Target.StartsWith("cache/")&&!p.Generated)){
            try{if(FromBundle(m,Blob(part.Hash),ids,false))return;}catch{}
        }
        if(ids.Count>1)return;
        var sinners=Sinners.Where(s=>HasSinner(m,s)).ToList();
        if(sinners.Count==1)ids.Add("1"+(Array.IndexOf(Sinners,sinners[0])+1).ToString("00")+"01");
        if(ids.Count==0)return;
        if(referenceIndex==null)IndexReferences();
        if(referenceIndex==null)return;
        foreach(string id in ids.OrderBy(t=>t.EndsWith("01"))){
            List<string> paths;if(!referenceIndex.TryGetValue(id,out paths))continue;
            foreach(string path in paths)if(FromBundle(m,path,new HashSet<string>{id},true))return;
        }
    }
}
}
