using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Reflection;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;
using Lmm;
using Forms=System.Windows.Forms;
using IO=System.IO.Path;

partial class Desktop {
 const string Gold="#FFD23F",Blue="#5AAAFF",Light="#F2EFE4",Muted="#A9A596",Gray="#979DA7",Dark="#1A1D21",Surface="#14171C",Ground="#0C0E11",Ink="#14120A",Edge="#30353C",Good=Blue,Bad="#E5484D";
 const string Credit="Only.My.Railgun × Antigravity × Codex";
 static readonly Dictionary<string,BitmapImage> art=new Dictionary<string,BitmapImage>();
 static readonly string[] pageNames={"部署","冲突","加载器","存储","诊断","设置","标签"};
 static readonly string[] symbols={"\uE8F1","\uE8FD","\uE950","\uE7B8","\uE9D9","\uE713"};
 Window win;
 Manager m;Audit scan;Plan plan;
 StackPanel side,nav,footer,status,title,rows,right;
 DockPanel page;
 List<Mod> all;
 string selected="",query="",filter="",notice="";
 int tab;
 bool preview,busy;
 T Find<T>(string x) where T:class{return win.FindName(x) as T;}
 static Brush B(string hex){var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);b.Freeze();return b;}
 static Thickness Pad(double x,double y){return new Thickness(x,y,x,y);}
 static TextBlock T(string text,double size=14,string col=Light,bool bold=false,string font=null){
  var t=new TextBlock{Text=text??"",FontSize=size,Foreground=B(col),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
  if(font!=null)t.FontFamily=new FontFamily(font);
  return t;
 }
 static TextBlock Glyph(string code,string color=Gold,double size=16){return T(code,size,color,false,"Segoe MDL2 Assets");}
 static TextBlock Para(string text,string color=Muted,double size=13){
  var t=T(text,size,color);t.TextWrapping=TextWrapping.Wrap;t.LineHeight=size*1.6;t.Margin=new Thickness(0,4,0,5);return t;
 }
 static StackPanel H(params UIElement[] els){var p=new StackPanel{Orientation=Orientation.Horizontal};foreach(var e in els)p.Children.Add(e);return p;}
 static Border Box(UIElement content,string color=Dark,int x=0,int y=0,string border=null){
  return new Border{Background=B(color),Padding=Pad(x,y),BorderThickness=new Thickness(border==null?0:1),BorderBrush=B(border??"Transparent"),CornerRadius=new CornerRadius(border==null?3:4),Child=content};
 }
 static T Gap<T>(T element,double left=0,double top=0,double right=0,double bottom=0) where T:FrameworkElement{element.Margin=new Thickness(left,top,right,bottom);return element;}
 static Grid GridOf(params int[] sizes){
  var g=new Grid();
  foreach(int n in sizes)g.ColumnDefinitions.Add(new ColumnDefinition{Width=n<0?GridLength.Auto:new GridLength(n==0?1:n,n==0?GridUnitType.Star:GridUnitType.Pixel)});
  return g;
 }
 static void At(Grid grid,int i,UIElement e){Grid.SetColumn(e,i);grid.Children.Add(e);}
 static ScrollViewer Scroll(UIElement el){return new ScrollViewer{Content=el,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,CanContentScroll=false,PanningMode=PanningMode.VerticalOnly};}
 static Border Line(){return new Border{Height=1,Background=B(Edge)};}
 static Button ButtonOf(UIElement inner,Action callback,bool outline=false){
  var b=new Button{Content=inner,BorderBrush=B(outline?"#373E47":"Transparent"),Background=B(outline?"#1A1D21":"Transparent"),HorizontalContentAlignment=HorizontalAlignment.Center,Padding=Pad(10,6)};
  b.Click+=delegate{callback();};return b;
 }
 Button Btn(string text,string code,Action callback,bool gold=false,bool clean=false){
  string c=gold?"#14120A":Light;
  var h=H();if(!String.IsNullOrEmpty(code))h.Children.Add(Gap(Glyph(code,c,15),0,0,text==""?0:9));
  if(text!="")h.Children.Add(T(text,14,c,!clean||gold));
  var b=ButtonOf(h,callback,!clean);b.Height=40;if(text!="")System.Windows.Automation.AutomationProperties.SetName(b,text);
  if(!gold&&!clean){
   b.Style=(Style)win.FindResource("Ghost");b.ClearValue(Control.BackgroundProperty);b.ClearValue(Control.BorderBrushProperty);
   b.Padding=Pad(compact||text.Length>5?10:18,0);foreach(var q in h.Children.OfType<TextBlock>())q.ClearValue(TextBlock.ForegroundProperty);
  }
  if(gold){b.BorderThickness=new Thickness(0);b.Style=win.TryFindResource("GoldBtn") as Style;b.Background=B(Gold);b.BorderBrush=B(Gold);}
  return b;
 }
 Button Tip(string code,string hint,Action callback){var b=Btn("",code,callback,false,true);b.ToolTip=hint;return b;}
 static BitmapImage Picture(string name){
  if(!art.ContainsKey(name)){
   using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Lmm."+name+".png")){
    if(stream==null){art.Add(name,null);return null;}
    var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.StreamSource=stream;img.EndInit();img.Freeze();art.Add(name,img);
   }
  }return art[name];
 }
 static FrameworkElement Badge(string text,string fg,string bg){
  var b=Box(T(text,12,fg,true),bg,7,3);b.VerticalAlignment=VerticalAlignment.Center;b.HorizontalAlignment=HorizontalAlignment.Left;return b;
 }
 static string Accent(Mod x){
  return x.Art=="tear"?"#C8A7F9":x.Art=="ring"?"#5AAAFF":x.Art=="guest"?"#77B6C6":x.Art=="bridge"?"#FFD23F":"#86BDF8";
 }
 static FrameworkElement Portrait(Mod x,bool wide=false){
  bool image=x.Art=="sin"||x.Art=="tear"||x.Art=="bari";
  BitmapImage photo=image?Picture(x.Art+((wide&&x.Art!="bari")?"-wide":"")):null;
  Grid g=new Grid{ClipToBounds=true,Background=B("#1A1D21")};
  if(ArtOverride(x,g)){}
  else if(photo!=null){
   var ib=new ImageBrush(photo){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Center};
   g.Background=ib;
  }else{
   string c=Accent(x);var a=x.Art;
   g.Background=new LinearGradientBrush(((SolidColorBrush)B("#30"+c.Substring(1))).Color,Color.FromRgb(23,24,27),48);
   var geo=new System.Windows.Shapes.Path{Data=Geometry.Parse("M 5 28 L 17 7 41 7 53 28 41 49 17 49 Z M 9 28 L 19 11 39 11 49 28 39 45 19 45 Z"),Stroke=B(c),StrokeThickness=1.2,Opacity=.50,Stretch=Stretch.Uniform,Height=wide?145:43,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
   g.Children.Add(geo);
   var glyph=Glyph(a=="ring"?"\uEA3A":a=="bridge"?"\uE71B":a=="voice"?"\uE8D6":a=="cache"?"\uE7B8":x.IsGuest?"\uE8DA":a=="guest"?"\uE950":"\uE74C",c,wide?58:19);
   glyph.HorizontalAlignment=HorizontalAlignment.Center;g.Children.Add(glyph);
  }
  if(!wide){g.Width=49;g.Height=49;g.HorizontalAlignment=HorizontalAlignment.Left;}
  return g;
 }
 void Report(Exception e){
  if(preview)throw new InvalidOperationException("WPF",e);
  Notice("操作未完成",e.GetBaseException().Message,Bad);
 }
 void Notice(string heading,string message,string accent){
  Window dialog=null;
  var panel=new DockPanel();
  var ok=DecisionButton(Btn("确定","",()=>dialog.Close(),true),true);ok.IsDefault=true;
  ok.HorizontalAlignment=HorizontalAlignment.Right;
  DockPanel.SetDock(ok,Dock.Bottom);panel.Children.Add(Gap(ok,0,24));
  var body=GridOf(4,0);body.VerticalAlignment=VerticalAlignment.Center;
  At(body,0,new Border{Background=B(accent)});
  At(body,1,Gap(Para(message,Light,17),16,0));
  body.Measure(new Size(DecisionWidth-62,double.PositiveInfinity));panel.Children.Add(Scroll(body));
  dialog=Dialog(heading,DecisionWidth,DecisionHeight(body.DesiredSize.Height+78),panel,true);
  Present(dialog);
 }
 bool Confirm(string text){
  return QuickAsk("请确认",text,"","确认")==0;
 }
 void Guard(Action a){try{a();}catch(Exception e){Report(e);}}
 TextBlock maxIcon;
 Button Caption(string code,string hint,string styleKey,Action click,out TextBlock glyphOut){
  var g=Glyph(code,Light,11);g.ClearValue(TextBlock.ForegroundProperty);glyphOut=g;
  var b=ButtonOf(g,click);b.Style=win.TryFindResource(styleKey) as Style;
  b.Width=48;b.VerticalAlignment=VerticalAlignment.Stretch;b.BorderThickness=new Thickness(0);b.Padding=new Thickness(0);
  b.ToolTip=hint;System.Windows.Automation.AutomationProperties.SetName(b,hint);
  return b;
 }
 void Bar(){
  title.Children.Clear();status.Children.Clear();footer.Children.Clear();
  Telemetry();
  var pill=Box(H(Gap(T("●",11,scan.Running?Gold:scan.GameReady?Blue:Bad),0,0,7),T(scan.Running?"游戏运行中":scan.GameReady?"游戏未运行":"未找到游戏",13,Muted,true)),Surface,10,7);
  pill.VerticalAlignment=VerticalAlignment.Center;
  if(scan.Running||!scan.GameReady)title.Children.Add(Gap(pill,0,0,7));
  var gear=Btn("","\uE713",()=>{if(!busy&&m!=null&&!PopupOpen)Show(5);},tab==5,tab!=5);gear.Width=38;gear.Height=38;gear.VerticalAlignment=VerticalAlignment.Center;gear.ToolTip="设置";title.Children.Add(Gap(gear,0,0,compact?8:16));
  TextBlock dummy;
  title.Children.Add(Caption("\uE921","最小化","CaptionBtn",()=>win.WindowState=WindowState.Minimized,out dummy));
  title.Children.Add(Caption(win.WindowState==WindowState.Maximized?"\uE923":"\uE922","最大化 / 还原","CaptionBtn",Max,out maxIcon));
  title.Children.Add(Caption("\uE8BB","关闭","CloseBtn",()=>win.Close(),out dummy));
  Bottom();
 }
 static bool Matches(Mod x,string sinner){
  return sinner==""||Manager.HasSinner(x,sinner);
 }
 Button Nav(Grid g,bool active,Action click,int size){
  var b=ButtonOf(g,click);b.Style=win.TryFindResource("NavBtn") as Style;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Height=size;b.Padding=Pad(12,2);
  b.BorderThickness=new Thickness(3,0,0,0);if(active){b.Background=B("#1A1D21");b.BorderBrush=B(Gold);}return b;
 }
 void Header(string text,StackPanel controls){
  var head=GridOf(0,-1);head.Height=40;controls.Margin=new Thickness(0,0,1,0);At(head,0,T(text,23,Light,true));At(head,1,controls);DockPanel.SetDock(head,Dock.Top);page.Children.Add(Gap(head,0,0,0,16));
 }
 static FrameworkElement Tile(string name,string value,string note,string c=Gold){
  var p=new StackPanel();p.Children.Add(T(name,13,Muted));p.Children.Add(Gap(T(value,24,c,true),0,4,0,3));p.Children.Add(T(note,12,Gray));
  return Box(p,"#1A1D21",16,14,Edge);
 }
 static Grid Trio(FrameworkElement a,FrameworkElement b,FrameworkElement c){
  var tr=GridOf(0,13,0,13,0);At(tr,0,a);At(tr,2,b);At(tr,4,c);return Gap(tr,0,0,0,18);
 }
 static void LineItem(Panel d,string name,string info,string state,string c=Good){
  var g=GridOf(205,0,-1);At(g,0,T(name,14,Light,true));At(g,1,Para(info));At(g,2,Badge(state,c,"#252B33"));
  d.Children.Add(Gap(Box(g,Dark,16,10,Edge),0,0,0,6));
 }
 void Other(){
  if(tab==6){LabelsPage();return;}
  var d=Workspace();
  if(tab==2)LoaderPage(d);
  if(tab==3)Storage(d);
  if(tab==4)Diagnostics(d,false);
  if(tab==5){if(about)Diagnostics(d,true);else Settings(d);}
 }
 void LicenseInfo(){
  using(var stream=typeof(Desktop).Assembly.GetManifestResourceStream("Lmm.LICENSE"))
  using(var reader=new StreamReader(stream,Fs.Utf))
   Info("非商业使用与署名许可",reader.ReadToEnd().Replace("\r","").Split('\n'),true);
 }
 void Info(string heading,IEnumerable<string> files,bool wrap=false){
  var list=files.ToArray();string joined=String.Join(Environment.NewLine,list);
  Window dialog=null;
  var panel=new DockPanel();
  var bar=GridOf(0,-1);
  At(bar,0,T("共 "+list.Length+" 行",13,Muted));
  var copy=Btn("复制全部","\uE8C8",()=>{Clipboard.SetText(joined);});
  var close=Btn("关闭","",()=>{if(dialog!=null)dialog.Close();},true);close.Width=88;
  At(bar,1,H(copy,Gap(close,8)));
  DockPanel.SetDock(bar,Dock.Bottom);panel.Children.Add(Gap(bar,0,12,0,0));
  var text=new TextBox{Text=joined,IsReadOnly=true,TextWrapping=TextWrapping.NoWrap,FontFamily=new FontFamily("Consolas"),FontSize=13,Foreground=B(Light),Background=B(Ground),BorderBrush=B(Edge),BorderThickness=new Thickness(1),VerticalContentAlignment=VerticalAlignment.Top,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=Pad(12,10)};
  if(wrap){text.TextWrapping=TextWrapping.Wrap;text.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;text.FontFamily=win.FontFamily;text.FontSize=15;}
  panel.Children.Add(text);
  dialog=Dialog(heading,765,510,panel);Present(dialog);
 }
 Border BuildDialogFrame(string heading,int w,int h,UIElement inside,Action closeAction,bool roomy){
  var outer=new Border{Background=B(Ground),BorderBrush=B("#3A414C"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(0),SnapsToDevicePixels=true,UseLayoutRounding=true,Width=w,Height=h,Resources=win.Resources};
  var root=new Grid();root.RowDefinitions.Add(new RowDefinition{Height=new GridLength(roomy?62:44)});root.RowDefinitions.Add(new RowDefinition());
  var bar=new Border{Background=B(Dark),BorderBrush=B(Edge),BorderThickness=new Thickness(0,0,0,1)};
  var barGrid=GridOf(4,0,-1);
  At(barGrid,0,new Border{Background=B(Gold)});
  At(barGrid,1,Gap(T(heading,roomy?20:14,Light,true),roomy?26:14,0,10,0));
  var close=Tip("\uE8BB","关闭",closeAction);close.Style=win.TryFindResource("CloseBtn") as Style;foreach(var t in ((Panel)close.Content).Children.OfType<TextBlock>()){t.FontSize=roomy?14:11;t.ClearValue(TextBlock.ForegroundProperty);}close.Height=roomy?61:43;close.Width=roomy?62:46;
  At(barGrid,2,close);
  bar.Child=barGrid;Grid.SetRow(bar,0);root.Children.Add(bar);
  var body=Box(inside,Ground,roomy?30:18,roomy?24:16);Grid.SetRow(body,1);root.Children.Add(body);
  outer.Child=root;return outer;
 }
 Window Dialog(string heading,int w,int h,UIElement inside,bool roomy=false){
  Window d=null;
  var frame=BuildDialogFrame(heading,w,h,inside,()=>{if(d!=null)d.Close();},roomy);
  frame.Width=double.NaN;frame.Height=double.NaN;
  d=new Window{Owner=win,WindowStartupLocation=WindowStartupLocation.CenterOwner,Title=heading,Width=w,Height=h,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Background=B(Ground),Foreground=B(Light),FontFamily=win.FontFamily,FontSize=14,SnapsToDevicePixels=true,UseLayoutRounding=true,Resources=win.Resources,Content=frame};
  d.SourceInitialized+=delegate{StyleModal(d);};
  var bar=(Border)((Grid)frame.Child).Children[0];
  bar.MouseLeftButtonDown+=(o,e)=>{if(e.LeftButton==MouseButtonState.Pressed)d.DragMove();};
  d.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape){d.Close();e.Handled=true;}};
  return d;
 }
 void Profiles(){
  var menu=new ContextMenu{Resources=win.Resources,FontFamily=win.FontFamily};
  Action<string,Action> option=(s,action)=>{var item=Entry(s);item.Click+=delegate{action();};menu.Items.Add(item);};
  foreach(var p in m.Db.Profiles)option((p.Name==m.Db.Selected?"✓  ":"     ")+p.Name,()=>SwitchProfile(p));
  menu.Items.Add(new Separator());option("＋ 新建方案",()=>NewProfile(false));option("复制当前方案",()=>NewProfile(true));option("删除当前方案",DeleteProfile);PresentMenu(menu);
 }
 void DeleteProfile(){if(Confirm("删除方案「"+m.Db.Selected+"」？不会立即改变游戏文件。"))Work("删除方案…",()=>{m.ProfileOp("delete",m.Db.Selected);return "";});}
 void NewProfile(bool clone){
  var p=new StackPanel();var input=new TextBox{MaxLength=32,Height=44,FontSize=16,Text=SuggestedName(clone)};
  p.Children.Add(Gap(T("新方案名称",16,Muted,true),0,0,0,7));p.Children.Add(input);Window dialog=null;
  var ok=Btn("保存方案","\uE73E",()=>dialog.DialogResult=true,true);ok.IsDefault=true;
  input.TextChanged+=delegate{ok.IsEnabled=!String.IsNullOrWhiteSpace(input.Text)&&!m.Db.Profiles.Any(x=>Fs.Eq.Equals(x.Name,input.Text.Trim()));};
  var buttons=H(DecisionButton(Btn("取消","",()=>dialog.DialogResult=false),false),Gap(DecisionButton(ok,true),12));buttons.HorizontalAlignment=HorizontalAlignment.Right;p.Children.Add(Gap(buttons,0,24));
  dialog=Dialog(clone?"复制方案":"新建方案",DecisionWidth,DecisionHeight(150),p,true);dialog.ContentRendered+=delegate{input.Focus();input.SelectAll();};
  if(Present(dialog)==true){string name=input.Text;Work("保存方案…",()=>{m.ProfileOp(clone?"clone":"new",name);return "";});}
 }
 bool ConfirmNative(Mod x,bool enable=false){
  Func<Part,string> describe=p=>{
   string fn=System.IO.Path.GetFileName(p.Target);
   var ni=x.NativeModules==null?null:x.NativeModules.FirstOrDefault(z=>Fs.Eq.Equals(z.Target,p.Target));
   return ni!=null?fn+"（"+ni.Summary()+"）\n  "+p.Hash:fn+"  "+p.Hash;
  };
  string evidence=x.Name+"\n"+x.Origin+"\n\n"+String.Join("\n\n",x.Parts.Where(p=>p.Target.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)).Select(describe))+
     "\n\n"+(x.IsDirect?"组件清单 SHA-256":"SHA-256")+"\n"+x.Fingerprint;
  return QuickAsk("信任此版本？","「"+ShortName(x.Name)+"」含可执行插件，\n请只信任可信来源。",evidence,
     enable?"信任并启用":"信任此版本",null,enable?"仅入库":"暂不信任")==0;
 }
 void Trust(Mod x){if(ConfirmNative(x))Work("保存信任…",()=>{m.Trust(x.Id,x.Fingerprint);return x.IsDirect?"已信任此版本，按方案部署原版 LVH":"已保存信任，部署时更新信任清单";});}
 string Folder(){try{return ModernFolder();}catch(System.Runtime.InteropServices.COMException){}catch(InvalidCastException){}using(var d=new Forms.FolderBrowserDialog{Description="选择目录",ShowNewFolderButton=false})return d.ShowDialog()==Forms.DialogResult.OK?d.SelectedPath:null;}
 void PickFolder(){string p=Folder();if(p!=null)Import(new[]{p});}
 void Pick(){
  var d=new Microsoft.Win32.OpenFileDialog{Multiselect=true,Filter="模组归档与独立补丁|*.zip;*.rar;*.7z;*.tar;*.dll;*.plugin;*.assets.bank;*.wav;*.mp3;*.ogg;*.flac;__data;lmm-text.json|全部文件|*.*"};
  if(d.ShowDialog(win)==true)Import(d.FileNames);
 }
 void Recover(){if(Confirm("按上次记录恢复操作前的状态？如果文件已被其他程序改过，会自动停下。"))Work("恢复中…",()=>{m.Recover();return "已恢复到操作前状态";});}
 void Commit(bool restore){PreviewAction(restore,true);}
 void Diag(){Work("正在生成求助包（隐藏隐私）…",()=>{string d=m.Diagnostics();Process.Start("explorer.exe","/select,\""+d+"\"");return "已保存求助包";});}
 void Max(){win.WindowState=win.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
 void Init(){
  using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Lmm.Main.xaml"))win=(Window)XamlReader.Load(stream);
  win.Icon=Picture("brand");
  Find<Image>("BrandIcon").Source=win.Icon;
  if(!preview)NotifyShellIcon(Assembly.GetExecutingAssembly().Location);
  title=Find<StackPanel>("TitleActions");side=Find<StackPanel>("Side");nav=Find<StackPanel>("NavBottom");page=Find<DockPanel>("Page");status=Find<StackPanel>("Status");footer=Find<StackPanel>("Actions");
  ConfigureChrome();Shortcuts();
  if(!preview)win.SourceInitialized+=delegate{TryBackdrop();};
  win.StateChanged+=delegate{if(maxIcon!=null)maxIcon.Text=win.WindowState==WindowState.Maximized?"\uE923":"\uE922";};
  var bar=Find<Border>("TitleBar");
  bar.MouseLeftButtonDown+=(o,e)=>{if(e.ClickCount==2)Max();else if(e.LeftButton==MouseButtonState.Pressed)win.DragMove();};
  win.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.F5&&!saving&&!PopupOpen&&!dragging)Work("重新扫描…",()=>"");};
  win.PreviewMouseLeftButtonDown+=(o,e)=>{
   if(!loaderPopPinned||!LoaderPopOpen)return;
   var src=e.OriginalSource as DependencyObject;
   if(src!=null&&(Up<Border>(src)==loaderPop||Descend(loaderPop).Contains(src)||src==loaderInfoAnchor||Up<Button>(src)==loaderInfoAnchor))return;
   HideLoaderPopover(false);
  };
  win.Closing+=(o,e)=>{
   if(busy||saving){e.Cancel=true;return;}
   if(!preview&&m!=null){
    prefs.Maximized=win.WindowState==WindowState.Maximized;
    if(win.WindowState==WindowState.Normal){prefs.Width=Math.Round(win.Width);prefs.Height=Math.Round(win.Height);}
    else if(win.RestoreBounds.Width>=win.MinWidth&&win.RestoreBounds.Height>=win.MinHeight){prefs.Width=Math.Round(win.RestoreBounds.Width);prefs.Height=Math.Round(win.RestoreBounds.Height);}
    SavePrefs();
   }
  };
  var overlay=Find<Border>("DragPanel");
  var overlayWhat=Find<TextBlock>("DragWhat");
  Action<bool,string[]> showDrop=(show,files)=>{
   string what=files!=null&&files.Length>0?files.Length+" 项 · 模组或前置":"支持 ZIP 与文件夹";
   if(!show){overlay.Visibility=Visibility.Collapsed;if(listDropHint!=null)listDropHint.Visibility=Visibility.Collapsed;return;}
   if(tab==0&&listDropHint!=null){
    overlay.Visibility=Visibility.Collapsed;
    if(listDropWhat!=null)listDropWhat.Text=what;
    listDropHint.Visibility=Visibility.Visible;
   }else{
    if(listDropHint!=null)listDropHint.Visibility=Visibility.Collapsed;
    if(overlayWhat!=null)overlayWhat.Text=what;
    overlay.Visibility=Visibility.Visible;
   }
  };
  win.PreviewDragOver+=(o,e)=>{bool ok=e.Data.GetDataPresent(DataFormats.FileDrop)&&!busy;showDrop(ok,ok?e.Data.GetData(DataFormats.FileDrop) as string[]:null);e.Effects=ok?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
  win.DragLeave+=delegate{showDrop(false,null);};
  win.PreviewDrop+=(o,e)=>{showDrop(false,null);Import(e.Data.GetData(DataFormats.FileDrop) as string[]);e.Handled=true;};
  if(!preview){
   var area=SystemParameters.WorkArea;
   win.MinWidth=Math.Min(win.MinWidth,area.Width-12);win.MinHeight=Math.Min(win.MinHeight,area.Height-12);
   bool restored=false;
   try{
    string home=Fs.Full(Environment.GetEnvironmentVariable("LMM_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LimbusModManager",".lmm"));
    var saved=Fs.Load<Preferences>(Fs.At(home,"desktop.json"));
    if(saved!=null&&saved.Width>=win.MinWidth&&saved.Height>=win.MinHeight){
     win.Width=Math.Min(saved.Width,area.Width-12);
     win.Height=Math.Min(saved.Height,area.Height-12);
     restored=true;
    }
    if(saved!=null&&saved.Maximized)win.WindowState=WindowState.Maximized;
   }catch{}
   if(!restored){
    win.Width=Math.Min(win.Width,Math.Max(win.MinWidth,Math.Floor(area.Width*.94)));
    win.Height=Math.Min(win.Height,Math.Max(win.MinHeight,Math.Floor(area.Height*.90)));
   }
  }else if(!Environment.GetCommandLineArgs().Contains("--quick-check")){win.Width=1440;win.Height=900;}
  if(!preview)win.Loaded+=delegate{Refresh();WatchGame();};
  if(preview){LoadData();Show(0);
   win.WindowStartupLocation=WindowStartupLocation.Manual;win.Top=20;win.Left=-3200;win.ShowActivated=false;win.ShowInTaskbar=false;
   win.ContentRendered+=Capture;
  }
 }
 static IEnumerable<DependencyObject> Descend(DependencyObject root){
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
   var child=VisualTreeHelper.GetChild(root,i);yield return child;
   foreach(var z in Descend(child))yield return z;
  }
 }
 [STAThread]static int Main(string[] args){
#if SINGLE_FILE
  if(args.Length>0&&args[0]=="--worker")return Cli.Main(args.Skip(1).ToArray());
#endif
  AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling",false);
  AppContext.SetSwitch("Switch.System.IO.BlockLongPaths",false);
  AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges",false);
  AppContext.SetSwitch("Switch.System.Windows.DoNotUsePresentationDpiCapabilityTier2OrGreater",false);
  var ui=new Desktop{preview=args.Contains("--screenshots")};
  try{
   var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
   ui.Init();return app.Run(ui.win);
  }catch(Exception e){if(ui.preview)File.WriteAllText("build/ui-error.txt",e.ToString());else ui.StartupError(e);return 1;}
 }
}
