using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lmm;
partial class Desktop {

 Point press; Mod drag;string dragFolder,hoverDir;bool dragging;
 List<Mod> carried;Border ghost,dropMark,dragRow;Thickness oldEdge;Brush oldStroke;double dragX,dragOffY,edgeBy;
 DispatcherTimer edge,hover;
 Mod target;bool dropAfter;string dropFolder;
 static Border RowGhost(Border row,int count){
  double w=row.ActualWidth,h=row.ActualHeight;
  var dpi=VisualTreeHelper.GetDpi(row);
  var drawn=new DrawingVisual();
  using(var dc=drawn.RenderOpen())dc.DrawRectangle(new VisualBrush(row),null,new Rect(0,0,w,h));
  var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(Math.Max(1,(int)Math.Ceiling(w*dpi.DpiScaleX)),Math.Max(1,(int)Math.Ceiling(h*dpi.DpiScaleY)),dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
  bmp.Render(drawn);bmp.Freeze();
  var g=new Grid{Width=w,Height=h};
  g.Children.Add(new Image{Source=bmp,Width=w,Height=h,Stretch=Stretch.Fill});
  if(count>1){
   var badge=Box(T("共 "+count+" 项",12,Ink,true),Gold,8,3);
   badge.HorizontalAlignment=HorizontalAlignment.Right;badge.VerticalAlignment=VerticalAlignment.Top;badge.Margin=new Thickness(0,6,8,0);g.Children.Add(badge);
  }
  return new Border{Width=w,Height=h,Child=g,Background=B("#FF1A1D21"),BorderBrush=B(Gold),BorderThickness=new Thickness(1),IsHitTestVisible=false};
 }
 static TParent Up<TParent>(DependencyObject node) where TParent:DependencyObject{
  while(node!=null){var v=node as TParent;if(v!=null)return v;node=node is Visual?VisualTreeHelper.GetParent(node):node is FrameworkContentElement?((FrameworkContentElement)node).Parent:null;}return null;
 }
 void Wire(Border row,Mod x,string dir){
  row.PreviewMouseLeftButtonDown+=(s,e)=>{
   if(Up<ButtonBase>(e.OriginalSource as DependencyObject)!=null)return;
   if(e.ClickCount==2){e.Handled=true;CancelDrag();if(x!=null)Rename(x);else RenameGroup(dir);return;}
   press=e.GetPosition(win);drag=x;dragFolder=dir;dragRow=row;dragOffY=e.GetPosition(row).Y;
  };
  row.MouseLeftButtonUp+=(s,e)=>{
   if(dragging||drag!=x||dragFolder!=dir||drag==null&&dragFolder==null)return;
   CancelDrag();if(x==null)SelectFolder(dir);else SelectRow(x,Keyboard.Modifiers);e.Handled=true;
  };
  row.MouseRightButtonUp+=(s,e)=>{
   if(x==null){SelectFolder(dir);FolderMenu(dir);}
   else{if(!chosen.Contains(x.Id))SelectRow(x,ModifierKeys.None);Menu(x);}e.Handled=true;
  };
 }
 void ClearDrop(){
  if(dropMark!=null){dropMark.BorderBrush=oldStroke;dropMark.BorderThickness=oldEdge;dropMark=null;}
  target=null;dropFolder=null;
 }
 void ClearDragLayer(){var c=Find<Canvas>("DragLayer");if(c!=null)c.Children.Clear();}
 void CancelDrag(){
  if(edge!=null)edge.Stop();if(hover!=null)hover.Stop();
  ClearDrop();if(dragRow!=null){dragRow.Opacity=1;dragRow=null;}
  drag=null;dragFolder=hoverDir=null;dragging=false;ghost=null;edgeBy=0;
  ClearDragLayer();
  if(Mouse.Captured==win)Mouse.Capture(null);
 }
 void Track(Point? pos=null){
  if(!dragging)return;
  Point p=pos.HasValue?pos.Value:Mouse.GetPosition(win);
  if(view==1&&drag!=null&&libraryScroll!=null&&rows!=null){
   double listTop=libraryScroll.TranslatePoint(new Point(0,0),win).Y;
   double listH=libraryScroll.ActualHeight;
   if(ghost!=null){
    double clamped=Math.Max(listTop,Math.Min(listTop+Math.Max(0,listH-ghost.Height),p.Y-dragOffY));
    Canvas.SetLeft(ghost,dragX);Canvas.SetTop(ghost,clamped);
   }
   double relY=p.Y-listTop;
   edgeBy=relY<40?-10:relY>listH-40?10:0;
   if(edge!=null){if(edgeBy==0)edge.Stop();else if(!edge.IsEnabled)edge.Start();}
   ClearDrop();
   Border over=null;Mod onto=null;bool below=false;
   foreach(UIElement child in rows.Children){
    var r=child as Border;string id=r==null?null:r.Tag as string;
    if(id==null||!id.StartsWith("mod:"))continue;
    double top=r.TranslatePoint(new Point(0,0),win).Y;
    onto=visible.FirstOrDefault(z=>z.Id==id.Substring(4));over=r;below=p.Y>top+r.ActualHeight/2;
    if(p.Y<top+r.ActualHeight)break;
   }
   if(onto==null||over==null)return;
   bool noop=false;
   if(carried!=null&&carried.Count==1){
    int srcIdx=visible.IndexOf(carried[0]),dstIdx=visible.IndexOf(onto);
    int to=below?dstIdx+1:dstIdx;
    if(srcIdx>=0&&srcIdx<to)to-=1;
    noop=onto==carried[0]||to==srcIdx;
   }else if(carried!=null&&carried.Contains(onto))noop=true;
   if(noop)return;
   var mark=over.Child as Border??over;
   target=onto;dropAfter=below;
   dropMark=mark;oldStroke=mark.BorderBrush;oldEdge=mark.BorderThickness;
   mark.BorderBrush=B(Gold);
   mark.BorderThickness=below?new Thickness(0,0,0,3):new Thickness(0,3,0,1);
   return;
  }
  var hit=win.InputHitTest(p) as DependencyObject;var sc=Up<ScrollViewer>(hit);
  if(sc!=null){
   var at=Mouse.GetPosition(sc);
   if(at.Y<30)sc.ScrollToVerticalOffset(sc.VerticalOffset-10);else if(at.Y>sc.ActualHeight-30)sc.ScrollToVerticalOffset(sc.VerticalOffset+10);
  }
  if(view==0&&libraryScroll!=null){
   var loc=Mouse.GetPosition(libraryScroll);if(loc.X<20)libraryScroll.ScrollToHorizontalOffset(libraryScroll.HorizontalOffset-9);else if(loc.X>libraryScroll.ActualWidth-20)libraryScroll.ScrollToHorizontalOffset(libraryScroll.HorizontalOffset+9);
  }
  if(ghost!=null){Canvas.SetLeft(ghost,p.X+12);Canvas.SetTop(ghost,p.Y+12);}
  ClearDrop();
  DependencyObject node=hit;Border box=null;string path=null;
  while(node is Visual){
   var elem=node as FrameworkElement;string id=elem==null?null:elem.Tag as string;
   if(id!=null&&(id.StartsWith("folder:")||id.StartsWith("pane:"))&&view==0){
    path=id.Substring(id.IndexOf(':')+1);box=node as Border;break;
   }
   node=VisualTreeHelper.GetParent(node);
  }
  if(hoverDir!=path){hover.Stop();hoverDir=path;if(path!=null&&path!=""&&path!=folder&&box!=null)hover.Start();}
  if(path!=null)dropFolder=path;
  if(box==null)return;
  dropAfter=Mouse.GetPosition(box).Y>box.ActualHeight/2;
  dropMark=box;oldStroke=box.BorderBrush;oldEdge=box.BorderThickness;box.BorderBrush=B(Gold);
  box.BorderThickness=new Thickness(2);
 }
 void DragSetup(){
  edge=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(16)};
  edge.Tick+=delegate{
   if(!dragging){edge.Stop();return;}
   if(view==1&&libraryScroll!=null&&edgeBy!=0){libraryScroll.ScrollToVerticalOffset(libraryScroll.VerticalOffset+edgeBy);Track();}
   else if(view==0)Track();
   else edge.Stop();
  };
  hover=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};hover.Tick+=delegate{hover.Stop();if(dragging&&hoverDir!=null){SelectFolder(hoverDir);}};
  win.PreviewMouseMove+=(s,e)=>{
   if(dragging){
    if(e.LeftButton!=MouseButtonState.Pressed){CancelDrag();return;}
    Track(e.GetPosition(win));e.Handled=true;return;
   }
   if(drag==null&&dragFolder==null)return;
   if(e.LeftButton!=MouseButtonState.Pressed){CancelDrag();return;}
   Point pt=e.GetPosition(win);if(Math.Abs(pt.X-press.X)<6&&Math.Abs(pt.Y-press.Y)<6)return;
   carried=drag==null?new List<Mod>():chosen.Contains(drag.Id)?Selection().ToList():new List<Mod>{drag};
   // Set dragging before Mouse.Capture: WPF can re-enter PreviewMouseMove synchronously during Capture.
   dragging=true;
   HideLoaderPopover(false);
   if(!Mouse.Capture(win)){CancelDrag();return;}
   ClearDragLayer();
   if(view==1&&drag!=null&&dragRow!=null&&dragRow.Child!=null&&dragRow.ActualWidth>40&&dragRow.ActualHeight>1){
    dragX=dragRow.TranslatePoint(new Point(0,0),win).X;
    ghost=RowGhost(dragRow,carried.Count);
    dragRow.Opacity=0.3;
   }else{
    ghost=Box(T(drag==null?Leaf(dragFolder):carried.Count>1?"移动 "+carried.Count+" 个模组":Name(drag),13,Light,true),"#E61A1D21",12,8,Gold);
    ghost.Opacity=0.94;ghost.IsHitTestVisible=false;
   }
   Find<Canvas>("DragLayer").Children.Add(ghost);
   if(view==0)edge.Start();
   Track(pt);e.Handled=true;
  };
  win.PreviewMouseLeftButtonUp+=(s,e)=>{
   if(!dragging)return;Track();var dir=dropFolder;var src=dragFolder;var dest=target;var list=carried;CancelDrag();e.Handled=true;
   Guard(()=>{if(view==1&&dest!=null)Reorder(list,dest,dropAfter);
    if(view==0&&dir!=null){if(src!=null)ChangeFolder(src,dir==""?Leaf(src):dir+"/"+Leaf(src));else MoveItems(list,dir);}
   });
  };
  win.LostMouseCapture+=(s,e)=>{if(dragging&&Mouse.Captured!=win)CancelDrag();};
  win.Deactivated+=delegate{CancelDrag();};
 }
 void Wheel(object sender,MouseWheelEventArgs e){
  var v=Up<ScrollViewer>(e.OriginalSource as DependencyObject);
  while(v!=null&&v.ScrollableHeight<=0)v=Up<ScrollViewer>(VisualTreeHelper.GetParent(v));
  if(v==null)return;
  v.ScrollToVerticalOffset(v.VerticalOffset-e.Delta/120.0*48);e.Handled=true;
 }
 void Shortcuts(){
  DragSetup();win.SizeChanged+=OnResize;win.PreviewMouseWheel+=Wheel;
  win.PreviewTextInput+=(s,e)=>{
   var tb=Keyboard.FocusedElement as TextBox;
   if(busy||PopupOpen||tab!=0||librarySearch==null||dragging||(tb!=null&&!tb.IsReadOnly)||string.IsNullOrWhiteSpace(e.Text)||e.Text.Any(Char.IsControl)||(Keyboard.Modifiers&~ModifierKeys.Shift)!=0)return;
   librarySearch.Focus();librarySearch.CaretIndex=librarySearch.Text.Length;
   int indexOfText=librarySearch.CaretIndex;librarySearch.SelectedText=e.Text;librarySearch.CaretIndex=indexOfText+e.Text.Length;e.Handled=true;
  };
  win.PreviewKeyDown+=(s,e)=>{
   if(busy||m==null)return;
   if(PopupOpen){
    if(e.Key==Key.Escape||e.Key==Key.Space)ClosePopup();
    else if(e.Key==Key.Left||e.Key==Key.Right)PopupNext(e.Key==Key.Left?-1:1);else return;
    e.Handled=true;return;
   }
   if(loaderPopPinned){
    if(e.Key==Key.Escape){HideLoaderPopover(true);e.Handled=true;return;}
    if(e.Key==Key.Space||e.Key==Key.Delete||e.Key==Key.F2||e.Key==Key.Up||e.Key==Key.Down||e.Key==Key.Left||e.Key==Key.Right){e.Handled=true;return;}
   }
   if(dragging){if(e.Key==Key.Escape)CancelDrag();e.Handled=true;return;}
   bool ctrl=Keyboard.Modifiers==ModifierKeys.Control;
   if(e.Key==Key.F&&ctrl){var box=tab==0?librarySearch:logSearch;if(box!=null){box.Focus();box.SelectAll();e.Handled=true;}return;}
   var field=Keyboard.FocusedElement as TextBox;
   if(field!=null&&(!field.IsReadOnly||ctrl&&e.Key==Key.C))return;
   if(ctrl&&(e.Key==Key.Z||e.Key==Key.Y)){StepBack(e.Key==Key.Y);e.Handled=true;return;}
   if(tab!=0)return;
   var x=Current;
   switch(e.Key){
    case Key.A:if(!ctrl)return;chosen.Clear();chosen.UnionWith(visible.Select(z=>z.Id));folderFocus="";if(x==null&&visible.Any())selected=visible.First().Id;RenderRows();break;
    case Key.Space:if(x!=null&&!e.IsRepeat)PreviewCover(x);break;
    case Key.F2:if(folderFocus!="")RenameGroup(folderFocus);else if(x!=null)Rename(x);break;
    case Key.Delete:RemoveMembers(Selection().ToList());break;
    case Key.Left:if(view==0&&folder!="")SelectFolder(ParentOf(folder));else if(view==1)return;break;
    case Key.Right:if(view==0&&ChildrenOf(folder).Any())SelectFolder(ChildrenOf(folder).First());else if(view==1)return;break;
    case Key.Up:case Key.Down:
     if(visible.Any()){
      int i=x==null?0:Math.Max(0,Math.Min(visible.Count-1,visible.IndexOf(x)+(e.Key==Key.Up?-1:1)));
      SelectRow(visible[i],Keyboard.Modifiers&ModifierKeys.Shift);Reveal();
     }else if(view==0&&ChildrenOf(folder).Any())SelectFolder(ChildrenOf(folder).First());
     break;
    default:return;
   }
   e.Handled=true;
  };
 }
 string Input(string heading,string note,string start){
  var panel=new StackPanel();panel.Children.Add(Para(note));var t=new TextBox{Text=start,MaxLength=48};panel.Children.Add(Gap(t,0,6));
  var d=Dialog(heading,455,226,panel);d.ContentRendered+=delegate{t.Focus();t.SelectAll();};
  var b=Btn("保存","",()=>d.DialogResult=true,true);b.IsDefault=true;panel.Children.Add(Gap(b,0,16));
  if(Present(d)!=true)return null;string name=t.Text.Trim();if(name=="")return null;return name;
 }
 void GroupDialog(List<Mod> items){
  string s=Input("移动至分组","用 / 分隔，最多三级。输入 / 返回最外层。",items.Count==0?"":GroupOf(items[0]));
  if(s!=null)Guard(()=>MoveItems(items,s=="/"?"":s));
 }
 ContextMenu Context(){return new ContextMenu{Resources=win.Resources,FontFamily=win.FontFamily};}
 void Add(ContextMenu p,string label,Action a){
  var item=Entry(label);item.Click+=delegate{Guard(a);};p.Items.Add(item);
 }
 void FolderMenu(string g){
  var menu=Context();Add(menu,"重命名",()=>RenameGroup(g));if(g.Split('/').Length<3)Add(menu,"新建子分组",()=>NewGroup(g));Add(menu,"解散分组",()=>{if(Confirm("保留原文件并解散分组？"))ChangeFolder(g,ParentOf(g));});PresentMenu(menu);
 }
 void Menu(Mod x){
  var p=Context();var set=Selection().ToList();int k=set.Count(z=>!z.Locked&&!z.Blocked);
  if(k!=set.Count){var note=Entry("跳过 "+(set.Count-k)+" 项受保护开关");note.IsEnabled=false;p.Items.Add(note);}
  if(k>0){Add(p,"启用所选  ·  "+k,()=>Flip(set,true));Add(p,"停用所选",()=>Flip(set,false));}
  Add(p,"移动到分组…",()=>GroupDialog(set));Add(p,"设置标签…",()=>ManageTags(set));p.Items.Add(new Separator());
  if(set.Count==1){
   Add(p,"打开详情窗口",()=>Zoom(x));Add(p,"重命名",()=>Rename(x));Add(p,"打开文件夹",()=>OpenMod(x));
   if(!x.Locked){
    if(x.IsDirect&&!x.Blocked&&x.Options.Any(t=>t.Group=="Unity 皮肤"||t.Group=="FMOD 语音"||t.Group.StartsWith("语音版本 · ")))
     Add(p,"仅外观与语音",()=>Edit(r=>{
      foreach(var o in x.Options.Where(t=>!t.Single))Manager.SetFeature(r.Profile,x,o.Id,o.Group=="Unity 皮肤"||o.Group=="FMOD 语音");
      Manager.Include(r.Profile,x.Id);
      if(!r.Profile.On.Contains(x.Id))r.Profile.On.Add(x.Id);
     }));
    Add(p,"设置封面…",()=>ChangeCover(x,false));
    if(x.CustomCover)Add(p,"清除自定义封面",()=>ChangeCover(x,true));
   }
   if(!x.Locked&&!x.Adopted&&!x.Blocked){
    Add(p,"换新版本…",()=>PickReplacement(x,false));
    Add(p,"换新版本（文件夹）…",()=>PickReplacement(x,true));
   }
   if(Manager.Eligible(x))Add(p,"备份并接管…",()=>Adopt(x));
   if(!x.Locked&&!x.Adopted)Add(p,"从库索引移除",()=>{if(Confirm("移除所有方案里的登记？磁盘文件保留。"))Work("移除登记…",()=>{m.Forget(x.Id);return "已移除";});});
  }
  if(k>0)Add(p,"移出方案",()=>RemoveMembers(set));PresentMenu(p);
 }
 void SavePrefs(){if(!preview)Guard(()=>Fs.Save(PrefFile,prefs));}
}
