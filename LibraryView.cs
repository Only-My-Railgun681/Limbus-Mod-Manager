using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using System.IO;
using Lmm;
partial class Desktop {
 int view=1,epoch;
 Manager.SlotIndex index;
 List<Decision> rules=new List<Decision>();
 List<Mod> visible=new List<Mod>();
 HashSet<string> chosen=new HashSet<string>();

 bool compact {get{return LayoutWidth<1250;}}
 static readonly Dictionary<string,BitmapImage> coverCache=new Dictionary<string,BitmapImage>(Fs.Eq);
 static bool ArtOverride(Mod x,Grid panel){
  if(x.CoverThumb=="")return false;
  try{
   var path=Fs.Io(x.CoverThumb);
   var fi=new FileInfo(path);
   if(!fi.Exists||fi.Length>8388608)return false;
   string key=path+"|"+fi.LastWriteTimeUtc.Ticks;
   BitmapImage img;
   if(!coverCache.TryGetValue(key,out img)){
    using(var s=File.OpenRead(path)){
     img=new BitmapImage();img.BeginInit();img.StreamSource=s;img.CacheOption=BitmapCacheOption.OnLoad;img.EndInit();img.Freeze();
    }
    if(coverCache.Count>300)coverCache.Clear();coverCache[key]=img;
   }
   var align=img.PixelHeight>img.PixelWidth*1.15?AlignmentY.Top:AlignmentY.Center;
   panel.Background=new ImageBrush(img){Stretch=Stretch.UniformToFill,AlignmentY=align};return true;
  }catch{return false;}
 }
 bool buildingCovers;
 string coverBatch="";
 async void LoadCovers(){
  if(preview||buildingCovers||m==null)return;
  var missing=String.Join("|",m.Db.Items.Where(x=>!x.Blocked&&x.CoverThumb=="").Select(x=>x.Id+x.Digest));
  if(missing==""||coverBatch==missing)return;
  buildingCovers=true;coverBatch=missing;
  var owner=m;
  try{
   await Task.Run(()=>RunWorker("covers"));
   if(!win.IsVisible)return;
   foreach(var x in m.Db.Items){
    var before=x.CoverThumb;m.ReadCover(x);
    if(before!=x.CoverThumb){rowPool.Remove(x.Id);signatures.Remove(x.Id);}
   }
   if(!busy&&!dragging&&tab==0){RenderRows();if(PopupOpen)PaintPopup();}
  }catch{coverBatch="";}finally{buildingCovers=false;}
  if(owner!=m)LoadCovers();
 }
 void ChangeCover(Mod item,bool clear){
  string path=null;
  if(!clear){
   var open=new Microsoft.Win32.OpenFileDialog{Title="设置封面",Filter="封面图片|*.png;*.jpg;*.jpeg"};
   if(open.ShowDialog(win)!=true)return;path=open.FileName;
  }
  coverBatch="";
  Work("正在更新封面…",()=>{m.SetCover(item.Id,path);return clear?"已恢复自动封面":"已保存自定义封面";},item.Id);
 }
 void PreviewCover(Mod x){
  if(x.CoverPreview==""){Zoom(x);return;}
  Guard(()=>{
   var image=new BitmapImage();
   using(var stream=File.OpenRead(Fs.Io(x.CoverPreview))){
    image.BeginInit();image.StreamSource=stream;image.CacheOption=BitmapCacheOption.OnLoad;image.EndInit();image.Freeze();
   }
   var body=new DockPanel();
   var label=T(x.CoverSource+(x.CoverSource.StartsWith("本机")?"   ·   仅作参考":"")+"    /    空格或 Esc 关闭",14,Muted);
   DockPanel.SetDock(label,Dock.Bottom);body.Children.Add(Gap(label,0,12));
   var picture=new Image{Source=image,Stretch=Stretch.Uniform};
   body.Children.Add(picture);
   var area=SystemParameters.WorkArea;
   var dialog=Dialog(Name(x),Math.Min((int)area.Width-36,image.PixelWidth>image.PixelHeight?1080:730),Math.Min((int)area.Height-36,870),body,true);
   dialog.PreviewKeyDown+=(s,e)=>{if(!e.IsRepeat&&e.Key==System.Windows.Input.Key.Space){e.Handled=true;dialog.Close();}};
   picture.MouseLeftButtonUp+=delegate{dialog.Close();};
   Present(dialog);
  });
 }
 bool UpdatePending(){return m.Installed.Files.Any(r=>r.Id!="@guest"&&m.Db.Items.Count(x=>r.Matches(x))!=(r.Inputs==null?1:r.Inputs.Count));}
 bool Dirty(){return UpdatePending()||Edited();}
 bool Edited(){
  var p=m.Db.Current;var old=m.Installed.Snapshot;
  return !p.On.SequenceEqual(old.On)||!p.Off.SequenceEqual(old.Off)||Fs.Encode(p.Picks)!=Fs.Encode(old.Picks);
 }
}
