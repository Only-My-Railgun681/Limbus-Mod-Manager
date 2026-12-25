using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Lmm;

partial class Desktop {
 [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
 static extern void SHChangeNotify(uint change,uint flags,string item,IntPtr unused);
 static void NotifyShellIcon(string exe){
  // A portable in-place upgrade can retain Explorer's old icon for this path.
  // Only notify for our executable, never invalidate the whole desktop at startup.
  const uint SHCNE_UPDATEITEM=0x2000,SHCNF_PATHW=5;
  if(!String.IsNullOrEmpty(exe))SHChangeNotify(SHCNE_UPDATEITEM,SHCNF_PATHW,exe,IntPtr.Zero);
 }
 [StructLayout(LayoutKind.Sequential)]
 struct Margins {public int left,right,top,bottom;}
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int key,ref int value,int size);
 [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margins margins);
 void TryBackdrop(){
  if(preview||SystemParameters.HighContrast||SystemParameters.IsRemoteSession)return;
  try{
   int build;
   if(!int.TryParse(Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber","")),out build)||build<22000)return;
   var hwnd=new WindowInteropHelper(win).Handle;
   int round=2,border=0x00463E38;
   if(DwmSetWindowAttribute(hwnd,33,ref round,4)==0){
    DwmSetWindowAttribute(hwnd,34,ref border,4);
    var ch=System.Windows.Shell.WindowChrome.GetWindowChrome(win);
    if(ch!=null&&ch.GlassFrameThickness==new Thickness(0)){
     if(ch.IsFrozen){ch=(System.Windows.Shell.WindowChrome)ch.Clone();System.Windows.Shell.WindowChrome.SetWindowChrome(win,ch);}
     ch.GlassFrameThickness=new Thickness(1);
    }
    Find<Border>("Ground").BorderThickness=new Thickness(0);
   }
   if(build<22621)return;
   var source=HwndSource.FromHwnd(hwnd);
   if(source==null||source.CompositionTarget==null)return;
   var margins=new Margins{left=-1,right=-1,top=-1,bottom=-1};
   int kind=3, dark=1;
   DwmSetWindowAttribute(hwnd,20,ref dark,4);
   if(DwmSetWindowAttribute(hwnd,38,ref kind,4)!=0)return;
   source.CompositionTarget.BackgroundColor=Colors.Transparent;
   var chrome=System.Windows.Shell.WindowChrome.GetWindowChrome(win);
   if(chrome!=null){
    if(chrome.IsFrozen){chrome=(System.Windows.Shell.WindowChrome)chrome.Clone();System.Windows.Shell.WindowChrome.SetWindowChrome(win,chrome);}
    chrome.GlassFrameThickness=new Thickness(-1);
   }
   if(DwmExtendFrameIntoClientArea(hwnd,ref margins)!=0)return;
   win.Background=Brushes.Transparent;
   Find<Border>("Ground").Background=B("#E00C0E11");
   foreach(var name in new[]{"TitleBar","Sidebar","BottomBar"})Find<Border>(name).Background=B("#F01A1D21");
  }catch(Exception ex){System.Diagnostics.Debug.WriteLine("DWM backdrop: "+ex.Message);}
 }
 double LayoutWidth {get{return preview||win.ActualWidth<1?win.Width:win.ActualWidth;}}
 double LayoutHeight {get{return preview||win.ActualHeight<1?win.Height:win.ActualHeight;}}
 bool low {get{return LayoutHeight<815;}}
 DispatcherTimer resize;
 void OnResize(object sender,SizeChangedEventArgs args){
  if(preview||busy||m==null)return;
  if(resize==null){
   resize=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(120)};
   resize.Tick+=delegate{
    resize.Stop();if(busy||m==null||!win.IsLoaded)return;
    if(PopupOpen)PaintPopup();
    if(lastCompact!=compact||lastLow!=low||lastBand!=Band())Show(tab);
    else if(tab==0&&right!=null&&view==0){RenderRows();Reveal();}
   };
  }
  resize.Stop();resize.Start();
 }
 int lastBand;
 int Band(){return (LayoutWidth<1430?200:0)+(LayoutWidth<1350?100:0)+(int)Math.Min(32,Math.Max(20,(LayoutHeight-586)/12));}
 bool lastCompact,lastLow;
 static FrameworkElement Stripes(int n,int width,int height,string color){
  var p=new System.Windows.Shapes.Path{Fill=B(color),Stretch=Stretch.Fill,Width=width,Height=height};
  var geo=new GeometryGroup();
  for(int i=0;i<n;i++){
   double x=i*10;
   geo.Children.Add(new PathGeometry(new[]{new PathFigure(new Point(x,10),new PathSegment[]{
    new LineSegment(new Point(x+5,0),false),new LineSegment(new Point(x+10,0),false),
    new LineSegment(new Point(x+5,10),false)},true)}));
  }
  geo.Freeze();p.Data=geo;return p;
 }
 void StyleModal(Window w){
  if(preview)return;
  try{
   int build;
   if(!int.TryParse(Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber","")),out build)||build<22000)return;
   var hwnd=new WindowInteropHelper(w).Handle;
   int dark=1,round=2,border=0x004C413A;
   DwmSetWindowAttribute(hwnd,20,ref dark,4);
   if(DwmSetWindowAttribute(hwnd,33,ref round,4)==0){
    DwmSetWindowAttribute(hwnd,34,ref border,4);
    var outer=w.Content as Border;
    if(outer!=null)outer.BorderThickness=new Thickness(0);
    var grid=w.Content as Grid;
    if(grid!=null&&grid.Children.Count>0&&grid.Children[0] is Border)((Border)grid.Children[0]).BorderThickness=new Thickness(0);
   }
  }catch(Exception ex){System.Diagnostics.Debug.WriteLine("DWM modal: "+ex.Message);}
 }
 const string RestoreTitle="还原为原版（保留外部模组）";
 void More(){
  var menu=new ContextMenu{Resources=win.Resources,FontFamily=win.FontFamily};
  Action<string,Action> add=(name,act)=>{var mi=Entry(name);mi.Click+=delegate{act();};menu.Items.Add(mi);};
  add("查看改动清单",PlanDialog);add("游戏更新检查与报错排查",CheckHealth);add("检查前置",Prereqs);add("从文件夹导入…",PickFolder);
  menu.Items.Add(new Separator());add("导出求助包（隐藏隐私）",Diag);add(RestoreTitle,()=>Commit(true));if(scan.Pending)add("恢复上次中断的操作",Recover);
  PresentMenu(menu);
 }
 void Bottom(){
  int n=rules.Count(x=>x.Blocks);
  int realClash=rules.Count(x=>x.Blocks&&x.State!="待信任");
  int trustNeed=rules.Count(x=>x.State=="待信任");
  bool onlyTrust=realClash==0&&trustNeed>0;
  bool dirty=Dirty();
  int logical=m==null?0:Manager.LogicalChangeCount(m.Db.Current,m.Installed,m.Db.Items);
  string note=saving?"正在保存方案…":scan.Pending?"上次操作未完成":onlyTrust?trustNeed+" 个模组待信任":n>0?n+" 项冲突待处理":notice!=""?notice:logical>0?logical+" 项改动待部署":dirty?"设置已改，待部署":"当前方案已同步";
  string color=scan.Pending||rules.Any(r=>r.Blocks&&r.State=="硬冲突")?Bad:n>0?Gold:Blue;
  Action openTrustOrConflict=()=>{
   if(onlyTrust&&trustNeed==1){
    var targetId=rules.First(x=>x.State=="待信任").Ids.FirstOrDefault();
    var targetMod=all.FirstOrDefault(z=>z.Id==targetId);
    if(targetMod!=null){FocusMod(targetMod);Trust(targetMod);return;}
   }
   conflictFilter=1;Show(1);
  };
  var label=T(note,13,color,true);label.MaxWidth=compact?228:340;label.TextTrimming=TextTrimming.CharacterEllipsis;
  var check=ButtonOf(H(Gap(T("●",11,color),0,0,8),label),()=>{
   if(scan.Pending)Recover();
   else if(n>0)openTrustOrConflict();
   else if(!String.IsNullOrEmpty(lastDeployDetail)&&notice.StartsWith("已完成部署"))ShowCompactManifest("最近一次部署记录","部署记录",lastDeployDetail);
   else PlanDialog();
  });
  check.Style=(Style)win.FindResource("PlainBtn");check.Padding=Pad(0,4);check.HorizontalContentAlignment=HorizontalAlignment.Left;
  check.ToolTip=note+"   /   "+(scan.Pending?"查看恢复选项":onlyTrust?"核对并信任原生 DLL":n>0?"前往冲突页":!String.IsNullOrEmpty(lastDeployDetail)&&notice.StartsWith("已完成部署")?"查看本次部署回执":"查看部署计划");
  status.Children.Add(check);
  status.Children.Add(Gap(new Border{Background=B(Edge),Width=1,Height=17},14,0,6));
  var undo=Btn(compact?"撤销":"撤销改动","\uE7A7",Undo,false,true);undo.IsEnabled=Edited();undo.ToolTip="撤销未部署改动，保留当前部署和分组";status.Children.Add(undo);
  var more=ButtonOf(H(T("更多操作",14,Muted,true),Gap(Glyph("\uE70D",Muted,12),10)),More);more.Height=42;more.BorderThickness=new Thickness(0);more.Padding=Pad(12,0);
  footer.Children.Add(Gap(more,0,0,compact?9:18));
  string applyText=onlyTrust?(trustNeed==1?"核对并信任":"待信任 · "+trustNeed+" 项"):n>0?"查看冲突 · "+n+" 项":logical>0?"部署 · "+logical+" 项变更":dirty?"同步方案":"部署";
  Action applyAct=()=>{if(n>0)openTrustOrConflict();else Commit(false);};
  var apply=Btn(applyText,"",applyAct,true);apply.Width=compact?148:194;apply.Height=44;apply.ToolTip=onlyTrust?"核对并信任原生 DLL 后即可部署":n>0?"处理冲突后再部署":"直接应用当前方案。可在「更多操作」中查看改动清单。";apply.IsEnabled=!scan.Running&&!scan.Pending&&!saving;
  if(apply.IsEnabled)apply.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=14,Opacity=.35,ShadowDepth=0,Color=((SolidColorBrush)B(Gold)).Color};
  footer.Children.Add(Gap(apply,0,0,9));
  var launch=Btn(scan.Running?"游戏运行中":"启动游戏","",Launch);launch.Width=compact?105:126;launch.Height=44;launch.IsEnabled=!scan.Running&&scan.GameReady&&!scan.Pending&&!saving;footer.Children.Add(launch);
 }
}
