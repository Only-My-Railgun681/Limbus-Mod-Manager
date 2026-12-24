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

 const string Mono="Cascadia Mono, Consolas, Microsoft YaHei UI";
 string typeFilter="",tagIn="",tagOut="",folder="",folderFocus="";
 Border listDropHint; TextBlock listDropWhat;
 bool PopupOpen{get{return Find<Grid>("Modal").Visibility==Visibility.Visible;}}
 Mod Current{get{return visible.FirstOrDefault(x=>x.Id==selected);}}
 string Name(Mod x){return m.Db.Layout.Name(x);}
 string GroupOf(Mod x){return m.Db.Layout.Group(x);}
 IEnumerable<Mod> Mods(){
  var rank=m.Db.Current.Order.Select((id,i)=>new{id,i}).GroupBy(p=>p.id).ToDictionary(g=>g.Key,g=>g.First().i);
  return all.Where(x=>!Manager.Infrastructure(x)).OrderBy(x=>rank.ContainsKey(x.Id)?rank[x.Id]:int.MaxValue);
 }
 static long Amount(Mod x,Profile p){return x.Locked?x.Bytes:Manager.Enabled(x,p).Sum(f=>f.Size);}
 static int FilesOf(Mod x,Profile p){return x.Locked?x.Count:Manager.Enabled(x,p).Count();}
 string Total(Mod x){return FilesOf(x,m.Db.Current)+" 个文件  ·  "+Fs.Size(Amount(x,m.Db.Current));}
 void Telemetry(){
  if(compact||scan.Running||!scan.GameReady)return;
  var p=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  var on=Mods().Where(x=>x.Active).ToList();
  var size=on.Sum(x=>Amount(x,m.Db.Current));int count=on.Sum(x=>FilesOf(x,m.Db.Current));
  var a=T("已启用 "+on.Count+" / "+Mods().Count(),12,Muted,true);a.TextAlignment=TextAlignment.Right;p.Children.Add(a);
  var b=T(count+" 文件 · "+Fs.Size(size),12,Blue,true);b.TextAlignment=TextAlignment.Right;p.Children.Add(b);
  p.ToolTip="按已选内容合计，实际共用与替换见部署预览";title.Children.Add(Gap(p,0,0,12));
 }
 void Tabs(){
  var tabs=Find<StackPanel>("Tabs");tabs.Children.Clear();Find<TextBlock>("Brand").FontSize=compact?15:19;
  foreach(int i in new[]{0,2,3,6,4}){
   bool now=i==tab||i==0&&tab==1;
   var b=ButtonOf(T(pageNames[i]+(i==4&&!now&&NeedsAttention?" •":""),15,now?Ink:Light,true),()=>{if(!busy){if(i==0&&tab==1)filter="";if(i==4)CheckHealth();else Show(i);}});
   b.Margin=new Thickness(2);b.Width=compact?74:LayoutWidth<1430?80:97;b.Height=35;b.Style=(Style)win.FindResource("TabBtn");b.Tag=now?"tab:active":"tab:inactive";
   if(now)b.Background=B(Gold);tabs.Children.Add(b);
  }
 }
 readonly Dictionary<string,TextBlock> counts=new Dictionary<string,TextBlock>();
 bool Broken(Mod x){return x.Blocked||(x.Active&&Manager.Dependencies(x,m.Db.Current,scan).Any(dep=>!Manager.Meets(dep,scan,all.Where(z=>z.Active&&z!=x),m.Db.Current)))||(x.IsGuest||Manager.DirectOn(x,m.Db.Current))&&!x.Approved&&!x.Locked;}
 bool Filter(Mod x,string tag){
  switch(tag){
   case "全部":case "":return true;
   case "已启用":return x.Active;
   case "已停用":return !x.Active;
   case "待部署":return Pending(x);
   case "外部安装":return x.Locked;
   case "无法运行":return Broken(x);
   case "冲突":return rules.Any(r=>r.Blocks&&r.Ids.Contains(x.Id));
   case "方案内":return m.Db.Current.Members.Contains(x.Id);
   case "有可选内容":return Options(x).Count!=0;
   default:return Manager.HasSinner(x,tag)||x.Identities.Any(l=>MatchesIdentity(l,tag));
  }
 }
 void UpdateCounts(){
  foreach(var e in counts){var n=e.Key=="冲突"?rules.Count(x=>x.Blocks):Mods().Count(x=>Filter(x,e.Key));e.Value.Text=n.ToString();
   bool hot=n>0&&(e.Key=="冲突"||e.Key=="待部署");
   e.Value.FontWeight=hot?FontWeights.SemiBold:FontWeights.Normal;
   var row=e.Value.Tag as Button;
   if(row!=null&&(e.Key=="无法运行"||e.Key=="外部安装"||e.Key=="待部署"))
    row.Visibility=n>0||filter==e.Key?Visibility.Visible:Visibility.Collapsed;
   e.Value.Foreground=B(hot?Ink:"#BDC2C9");((Border)e.Value.Parent).Background=B(hot?Gold:Edge);}
 }
 void Show(int i){
  CancelDrag();HideLoaderPopover(false);
  Remember();libraryScroll=null;librarySearch=logSearch=null;listDropHint=null;listDropWhat=null;
  tab=i;lastBand=Band();lastCompact=compact;lastLow=low;
  page.Children.Clear();side.Children.Clear();nav.Children.Clear();counts.Clear();Bar();Tabs();
  bool home=tab==0||tab==1;
  page.Margin=home?new Thickness(0):Pad(25,22);
  Find<ColumnDefinition>("SidebarWidth").Width=new GridLength(home?(compact?183:228):0);
  Find<Border>("Sidebar").Visibility=home?Visibility.Visible:Visibility.Collapsed;
  if(!home){Other();return;}
  MakeSide();
  if(tab==1){ConflictDesk();return;}
  Library();
 }
 void MakeSide(){
  side.Children.Clear();nav.Children.Clear();counts.Clear();
  var line=GridOf(24,0,15);At(line,0,Glyph("\uE8F1",Gold,14));At(line,1,T(m.Db.Selected,15,Light,true));At(line,2,Glyph("\uE70D",Muted,11));
  var b=Nav(line,false,Profiles,38);b.Background=B(Ground);b.ToolTip="配置方案   /   "+m.Db.Selected;b.BorderThickness=new Thickness(1);b.BorderBrush=B(Edge);
  side.Children.Add(b);side.Children.Add(Gap(T("MOD 库",13,Muted,true),4,17,0,6));
  foreach(string name in new[]{"全部","已启用","已停用","待部署","冲突","无法运行","外部安装"}){
   bool active=tab==1?name=="冲突":(filter==""?"全部":filter)==name;
   var g=GridOf(0,-1);At(g,0,T(name,14,active?Gold:Light,true));
   var t=counts[name]=T("",12,Muted,false,Mono);At(g,1,Box(t,Edge,7,1));
   var row=Nav(g,active,()=>{filter=name=="全部"||name=="冲突"?"":name;query=folder=folderFocus="";if(name=="冲突")conflictFilter=0;Show(name=="冲突"?1:0);},low?33:36);
   t.Tag=row;side.Children.Add(row);
  }
  side.Children.Add(Gap(Line(),0,12,0,6));
  bool hasSinners=!compact||Manager.Sinners.Any(n=>filter==n||Mods().Any(x=>Manager.HasSinner(x,n)));
  var sinner=GridOf(0,15);At(sinner,0,T("罪人分类",13,Muted,true));At(sinner,1,Glyph(prefs.Collapsed?"\uE76C":"\uE70D",Muted,12));
  if(hasSinners)side.Children.Add(Nav(sinner,false,()=>{prefs.Collapsed=!prefs.Collapsed;SavePrefs();MakeSide();},32));
  if(hasSinners&&!prefs.Collapsed){
   int i=0;
   foreach(string n in Manager.Sinners){
    int j=++i,k=Mods().Count(x=>Manager.HasSinner(x,n));bool hot=filter==n&&tab==0;
    if(compact&&k==0&&!hot)continue;
    var g=GridOf(32,0,-1);At(g,0,T((j>9?j+1:j).ToString("00"),13,hot||k>0?Gold:Gray,false,Mono));At(g,1,T(n,13,hot?Gold:k>0?Light:Muted,hot));
    if(k>0)At(g,2,Box(T(k.ToString(),12,"#BDC2C9",false,Mono),Edge,7,0));
    side.Children.Add(Nav(g,hot,()=>{filter=hot?"":n;query=folder=folderFocus="";Show(0);},low?25:28));
   }
  }
  if(m.Convertible>0){
   var info=new StackPanel();
   info.Children.Add(T(m.Convertible+" 份副本可转换",12,Gold,true));
   info.Children.Add(Gap(Btn("改为硬链接","",()=>{if(Confirm("仅将已托管、摘要匹配的静态副本改为独立镜像硬链接？"))Work("复核并转换…",()=>{var p=m.Relink();return "已转换 "+p.Changes.Count+" 份";});}),0,7));
   nav.Children.Add(Gap(Box(info,Dark,compact?5:12,12,Edge),0,12));
  }
  nav.Children.Add(Gap(Line(),0,12,0,10));
  if(!loaderImpacts.Any())RefreshLoaderModel();
  sideLoaderNames.Clear();
  var host=new StackPanel();
  var headRow=GridOf(0,-1);
  var titleBtn=ButtonOf(T("加载器",13,Muted,true),()=>{loaderSub=0;Show(2);});
  titleBtn.Style=(Style)win.FindResource("PlainBtn");titleBtn.Padding=Pad(0,0);titleBtn.HorizontalAlignment=HorizontalAlignment.Left;titleBtn.ToolTip="打开加载器页";
  At(headRow,0,titleBtn);
  var infoCircle=new Grid{Width=18,Height=18};
  var infoRing=new System.Windows.Shapes.Ellipse{Stroke=B(Muted),StrokeThickness=1.3};
  var infoGlyph=T("i",11,Muted,true);infoGlyph.HorizontalAlignment=HorizontalAlignment.Center;infoGlyph.VerticalAlignment=VerticalAlignment.Center;infoGlyph.Margin=new Thickness(0,0,0,1);
  infoCircle.Children.Add(infoRing);infoCircle.Children.Add(infoGlyph);
  var infoBtn=ButtonOf(infoCircle,()=>{if(loaderPopPinned)HideLoaderPopover(true);else ShowLoaderPopover(true);});
  infoBtn.Style=(Style)win.FindResource("PlainBtn");infoBtn.Padding=Pad(0,0);infoBtn.Width=22;infoBtn.Height=22;
  System.Windows.Automation.AutomationProperties.SetName(infoBtn,"查看加载器影响");
  loaderInfoAnchor=infoBtn;EnsureLoaderTimers();
  infoBtn.MouseEnter+=delegate{infoRing.Stroke=B(Gold);infoGlyph.Foreground=B(Gold);if(!loaderPopPinned){if(loaderCloseTimer!=null)loaderCloseTimer.Stop();if(loaderOpenTimer!=null)loaderOpenTimer.Start();}};
  infoBtn.MouseLeave+=delegate{infoRing.Stroke=B(Muted);infoGlyph.Foreground=B(Muted);if(loaderOpenTimer!=null)loaderOpenTimer.Stop();if(!loaderPopPinned&&loaderCloseTimer!=null)loaderCloseTimer.Start();};
  At(headRow,1,infoBtn);host.Children.Add(headRow);
  if(!loaderImpacts.Any(z=>z.Key!="none"))host.Children.Add(Gap(T("未检测到已安装加载器",12,Muted),0,8));
  foreach(var item in loaderImpacts.Where(z=>z.Key!="none")){
   var cur=item;
   bool isActive=cur.State=="active";bool isAssist=cur.State=="assist";bool isFailed=cur.State=="failed";bool isMissing=cur.State=="missing";
   string ringStroke=isActive?Blue:isFailed?Bad:isMissing?Gold:Muted;
   string subCol=isActive||isAssist?Blue:isFailed?Bad:isMissing?Gold:Muted;
   var rBtn=GridOf(22,0);
   var ringBox=new Grid{Width=14,Height=14,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,3,0,0)};
   ringBox.Children.Add(new System.Windows.Shapes.Ellipse{Stroke=B(ringStroke),StrokeThickness=1.5});
   if(isActive)ringBox.Children.Add(new System.Windows.Shapes.Ellipse{Width=6,Height=6,Fill=B(Blue),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
   At(rBtn,0,ringBox);
   var rText=new StackPanel();
   bool selectedLoader=Fs.Eq.Equals(loaderFocus,cur.Key);
   var nameTb=T(cur.Name,13,selectedLoader?Blue:isActive?Light:Muted,isActive||selectedLoader);
   sideLoaderNames[cur.Key]=nameTb;
   rText.Children.Add(nameTb);
   rText.Children.Add(T(cur.StateLabel,12,subCol));
   At(rBtn,1,rText);
   var rowBtn=ButtonOf(rBtn,()=>{
    loaderFocus=cur.Key;folderFocus="";RefreshSideLoaderColors();RenderRows();
   });
   rowBtn.Style=(Style)win.FindResource("PlainBtn");rowBtn.FocusVisualStyle=null;rowBtn.Padding=Pad(2,2);rowBtn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
   rowBtn.ToolTip="点击在右侧查看 "+cur.Name+" 详情与协同关系";
   rowBtn.MouseEnter+=delegate{nameTb.Foreground=B(Blue);};
   rowBtn.MouseLeave+=delegate{nameTb.Foreground=B(Fs.Eq.Equals(loaderFocus,cur.Key)?Blue:isActive?Light:Muted);};
   host.Children.Add(Gap(rowBtn,0,8));
  }
  var sumText=scan.BepNote!=""?Para(scan.BepIncompatible?"BepInEx 暂不兼容 · 查看详情":"BepInEx 待验证 · 查看详情",Gold,12):Para("上一局  "+logTime+"：BepInEx "+(logTime=="无记录"?"—":scan.LoaderCount.ToString())+" 次加载 · LVH "+GuestCount()+" 个插件",Muted,12);
  sumText.Margin=new Thickness(0);
  var sumBtn=ButtonOf(sumText,()=>{loaderSub=0;Show(2);});
  sumBtn.Style=(Style)win.FindResource("PlainBtn");sumBtn.Padding=Pad(0,0);sumBtn.HorizontalContentAlignment=HorizontalAlignment.Left;
  if(scan.BepNote!=""||logTime!="无记录"&&!scan.IgnoreBepLog)host.Children.Add(Gap(sumBtn,0,10));
  nav.Children.Add(Box(host,Dark,compact?8:12,12,Edge));
  UpdateCounts();
 }
 void Library(){
  var grid=GridOf(0,compact?306:376);page.Children.Add(grid);right=new StackPanel();
  var box=Box(Scroll(right),Dark,0,0,Edge);box.BorderThickness=new Thickness(1,0,0,0);At(grid,1,box);
  int space=compact?14:LayoutWidth<1350?18:24;
  var main=Gap(new DockPanel(),space,low?16:24,space,low?10:16);At(grid,0,Box(main,Surface));
  var strip=GridOf(-1,0,-1);var segment=H();At(strip,0,Box(segment,Surface,2,2,Edge));
  for(int i=0;i<2;i++){
   int v=i;bool hot=v==view;
   var b=ButtonOf(T(i==0?"分组":"顺序",14,hot?Ink:Light,true),()=>View(v));b.Width=compact?70:94;b.Height=38;
   b.Style=(Style)win.FindResource("TabBtn");b.Tag=hot?"tab:active":"tab:inactive";if(hot)b.Background=B(Gold);segment.Children.Add(b);
  }
  var add=Btn("添加模组…","",Pick);var reload=Btn("刷新","",Refresh);
  At(strip,2,H(Gap(add,0,0,8),reload));DockPanel.SetDock(strip,Dock.Top);main.Children.Add(strip);
  var bar=GridOf(-1,1,-1,1,0);bar.MinHeight=40;
  var filterBtn=ButtonOf(H(T(typeFilter==""?"筛选":typeFilter,14,typeFilter==""?Light:Gold,true),Gap(new System.Windows.Shapes.Path{Width=11,Height=7,Data=Geometry.Parse("M1,1 L5.5,5.5 L10,1"),Stroke=B(Muted),StrokeThickness=1.8,VerticalAlignment=VerticalAlignment.Center},8)),()=>SelectFilter(false));
  filterBtn.Style=(Style)win.FindResource("BarBtn");filterBtn.ClearValue(Control.PaddingProperty);filterBtn.VerticalAlignment=VerticalAlignment.Stretch;At(bar,0,filterBtn);
  At(bar,1,Gap(new Border{Background=B(Edge)},0,8,0,8));
  var tagBtn=ButtonOf(H(T(tagIn==""&&tagOut==""?"标签":"标签 ●",14,tagIn==""&&tagOut==""?Light:Gold,true),Gap(new System.Windows.Shapes.Path{Width=11,Height=7,Data=Geometry.Parse("M1,1 L5.5,5.5 L10,1"),Stroke=B(Muted),StrokeThickness=1.8,VerticalAlignment=VerticalAlignment.Center},8)),()=>SelectFilter(true));
  tagBtn.Style=(Style)win.FindResource("BarBtn");tagBtn.ClearValue(Control.PaddingProperty);tagBtn.VerticalAlignment=VerticalAlignment.Stretch;At(bar,2,tagBtn);
  filtersAnchor=bar;
  At(bar,3,Gap(new Border{Background=B(Edge)},0,8,0,8));
  librarySearch=new TextBox{Text=query,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=Pad(4,2),FontSize=14};
  At(bar,4,Gap(FindBar(librarySearch,compact?"搜索模组、人格、编号…":"搜索模组、人格、E.G.O、编号或文件…",s=>{query=s;folder=folderFocus="";viewportKey=ViewKey();RenderRows(true);}),12,0,6,0));
  var searchBox=Gap(Box(bar,Ground,0,0,Edge),0,low?11:16,0,12);DockPanel.SetDock(searchBox,Dock.Top);main.Children.Add(searchBox);
  if(prefs.Hints){
   var hint=Para(view==0?"拖到文件夹即可分组。双击改名，按方向键逐级浏览。Ctrl / Shift 多选，空格打开详情。":"拖动行调整顺序，点击缩略图或按空格查看内容。Ctrl / Shift 多选，右键批量操作。",Muted,12);
   var help=Gap(hint,0,8);DockPanel.SetDock(help,Dock.Bottom);main.Children.Add(help);
  }
  rows=new StackPanel{Orientation=view==0?Orientation.Horizontal:Orientation.Vertical};
  libraryScroll=Scroll(rows);libraryScroll.Focusable=false;
  if(view==0){libraryScroll.HorizontalScrollBarVisibility=ScrollBarVisibility.Auto;libraryScroll.VerticalScrollBarVisibility=ScrollBarVisibility.Disabled;}
  var listArea=new Grid();
  listArea.Children.Add(Box(libraryScroll,Dark,0,0,Edge));
  var dropTitle=T("松开以添加",22,Gold,true);dropTitle.FontWeight=FontWeights.Bold;dropTitle.HorizontalAlignment=HorizontalAlignment.Center;dropTitle.TextAlignment=TextAlignment.Center;
  listDropWhat=T("支持 ZIP 与文件夹",13,Light);listDropWhat.Margin=new Thickness(24,8,24,0);listDropWhat.HorizontalAlignment=HorizontalAlignment.Center;listDropWhat.TextAlignment=TextAlignment.Center;listDropWhat.TextWrapping=TextWrapping.Wrap;
  var dropStack=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
  dropStack.Children.Add(dropTitle);dropStack.Children.Add(listDropWhat);
  listDropHint=new Border{Background=B(Ground),Opacity=0.94,BorderBrush=B(Gold),BorderThickness=new Thickness(2),Visibility=Visibility.Collapsed,IsHitTestVisible=false,Child=dropStack};
  listArea.Children.Add(listDropHint);
  main.Children.Add(listArea);viewportKey=ViewKey();RenderRows();
  var sc=libraryScroll;sc.Loaded+=delegate{if(sc==libraryScroll&&view==1)RestorePosition();};
 }
 void View(int v){
  if(view==v)return;var x=Current;view=v;folderFocus="";folder=v==0&&x!=null?GroupOf(x):"";Show(0);Reveal();
 }
}
