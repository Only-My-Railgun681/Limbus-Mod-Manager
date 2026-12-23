using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lmm;
partial class Desktop {
 string captureName="";
 readonly Dictionary<string,bool> uiChecks=new Dictionary<string,bool>();
 void StartupError(Exception e){
  try{
   if(win==null||!win.IsLoaded){
    var alert=new Window{Background=B(Ground),Foreground=B(Light),Title="LMM",WindowStyle=WindowStyle.None,Width=530,Height=255,WindowStartupLocation=WindowStartupLocation.CenterScreen};
    var dock=new DockPanel();var close=ButtonOf(T("关闭",14,Ink,true),()=>alert.Close());close.Background=B(Gold);close.Height=36;
    DockPanel.SetDock(close,Dock.Bottom);dock.Children.Add(close);dock.Children.Add(Scroll(Para(e.GetBaseException().Message,Light,14)));
    alert.Content=Box(dock,Ground,18,18,Edge);alert.ShowDialog();
   }else Notice("无法继续",e.GetBaseException().Message,Bad);
  }catch{System.Diagnostics.Debug.WriteLine(e);}
 }
 static void SaveSurface(string name,FrameworkElement frame){
  var bmp=new RenderTargetBitmap((int)Math.Ceiling(frame.ActualWidth),(int)Math.Ceiling(frame.ActualHeight),96,96,PixelFormats.Pbgra32);
  bmp.Render(frame);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
  using(var file=File.Create(name+".png"))enc.Save(file);
 }
 void RenderSurface(FrameworkElement surface,int w,int h){
  surface.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty,win.FontFamily);
  surface.SetValue(System.Windows.Documents.TextElement.FontSizeProperty,14.0);
  surface.SetValue(System.Windows.Documents.TextElement.ForegroundProperty,B(Light));
  surface.Resources=win.Resources;
  surface.Measure(new Size(w,h==0?double.PositiveInfinity:h));
  if(h==0)h=(int)Math.Ceiling(surface.DesiredSize.Height);
  surface.Arrange(new Rect(0,0,w,h));surface.UpdateLayout();
  SaveSurface(captureName,surface);
  uiChecks[Path.GetFileName(captureName)+" content"]=Descend(surface).OfType<TextBlock>().Any(t=>!string.IsNullOrEmpty(t.Text));
  uiChecks[Path.GetFileName(captureName)+" credit"]=!Descend(surface).OfType<TextBlock>().Any(t=>t.Text.Contains(Credit));
  captureName="";
 }
 bool? Present(Window dialog){
  if(!preview)return dialog.ShowDialog();
  if(captureName=="")throw new InvalidOperationException("Unexpected modal "+dialog.Title);
  var frame=(FrameworkElement)dialog.Content;dialog.Content=null;
  RenderSurface(frame,(int)dialog.Width,(int)dialog.Height);dialog.Close();return false;
 }
 void PresentMenu(ContextMenu menu){
  if(!preview){menu.IsOpen=true;return;}
  // Render the same styled WPF menu items without opening a native Popup on the user's desktop.
  var items=new StackPanel();
  while(menu.Items.Count>0){
   var item=(FrameworkElement)menu.Items[0];menu.Items.RemoveAt(0);
   item.Style=(Style)win.FindResource(item.GetType());items.Children.Add(item);
  }
  RenderSurface(Box(items,Surface,0,4,Edge),captureName=="FilterMenu"?194:288,0);
 }
}