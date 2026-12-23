using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Lmm;

partial class Desktop {
 string loaderFocus="";
 Border loaderPop;
 Button loaderInfoAnchor;
 bool loaderPopPinned,loaderPopHover,loaderScrollHooked,loaderRepositionQueued;
 string loaderPopExpanded="";
 DispatcherTimer loaderOpenTimer,loaderCloseTimer;
 readonly Dictionary<string,TextBlock> sideLoaderNames=new Dictionary<string,TextBlock>(Fs.Eq);
 bool LoaderPopOpen{get{return loaderPop!=null&&Find<Canvas>("Float").Children.Contains(loaderPop);}}
 void ClearLoaderFocus(){
  if(loaderFocus=="")return;
  loaderFocus="";
  RefreshSideLoaderColors();
 }
 void RefreshSideLoaderColors(){
  foreach(var kv in sideLoaderNames){
   var info=loaderImpacts.FirstOrDefault(x=>Fs.Eq.Equals(x.Key,kv.Key));
   bool lit=Fs.Eq.Equals(loaderFocus,kv.Key)||info!=null&&info.State=="active";
   kv.Value.Foreground=B(Fs.Eq.Equals(loaderFocus,kv.Key)?Blue:lit?Light:Muted);
  }
 }
 void HideLoaderPopover(bool restoreFocus){
  if(loaderOpenTimer!=null)loaderOpenTimer.Stop();
  if(loaderCloseTimer!=null)loaderCloseTimer.Stop();
  var anchor=loaderInfoAnchor;
  if(loaderPop!=null){
   var fl=Find<Canvas>("Float");
   if(fl!=null)fl.Children.Remove(loaderPop);
   loaderPop=null;
  }
  bool wasPinned=loaderPopPinned;
  loaderPopPinned=false;loaderPopHover=false;
  if(restoreFocus&&wasPinned&&anchor!=null&&anchor.IsLoaded&&anchor.IsVisible)anchor.Focus();
 }
 void EnsureLoaderTimers(){
  if(loaderOpenTimer==null){
   loaderOpenTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(120)};
   loaderOpenTimer.Tick+=delegate{loaderOpenTimer.Stop();if(!loaderPopPinned&&loaderInfoAnchor!=null&&loaderInfoAnchor.IsMouseOver)ShowLoaderPopover(false);};
  }
  if(loaderCloseTimer==null){
   loaderCloseTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(180)};
   loaderCloseTimer.Tick+=delegate{loaderCloseTimer.Stop();if(!loaderPopPinned&&!loaderPopHover&&(loaderInfoAnchor==null||!loaderInfoAnchor.IsMouseOver))HideLoaderPopover(false);};
  }
  if(!loaderScrollHooked){
   var ls=Find<ScrollViewer>("LeftScroll");
   if(ls!=null){
    loaderScrollHooked=true;
    ls.ScrollChanged+=delegate{
     if(!LoaderPopOpen||loaderRepositionQueued)return;
     loaderRepositionQueued=true;
     ls.Dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(()=>{loaderRepositionQueued=false;RepositionLoaderPopover();}));
    };
   }
  }
 }
 void RepositionLoaderPopover(){
  if(!LoaderPopOpen||loaderInfoAnchor==null||!loaderInfoAnchor.IsLoaded){HideLoaderPopover(false);return;}
  var ls=Find<ScrollViewer>("LeftScroll");
  if(ls!=null){
   var topLeft=loaderInfoAnchor.TranslatePoint(new Point(0,0),ls);
   if(topLeft.Y+loaderInfoAnchor.ActualHeight<0||topLeft.Y>ls.ActualHeight){HideLoaderPopover(false);return;}
  }
  var pt=loaderInfoAnchor.TranslatePoint(new Point(0,0),win);
  double w=340;
  double maxH=Math.Max(180,LayoutHeight*0.7);
  loaderPop.MaxHeight=maxH;
  loaderPop.Measure(new Size(w,maxH));
  double h=Math.Min(maxH,loaderPop.DesiredSize.Height);
  double left=pt.X+loaderInfoAnchor.ActualWidth+12;
  if(left+w>LayoutWidth-12)left=Math.Max(12,pt.X-w-12);
  double top=pt.Y-6;
  if(top+h>LayoutHeight-12)top=Math.Max(12,LayoutHeight-h-12);
  Canvas.SetLeft(loaderPop,left);Canvas.SetTop(loaderPop,top);
 }
 void JumpToModByName(string modName){
  var targetMod=all.FirstOrDefault(x=>!Manager.Infrastructure(x)&&Fs.Eq.Equals(Name(x),modName));
  if(targetMod==null)targetMod=all.FirstOrDefault(x=>!Manager.Infrastructure(x)&&Name(x).IndexOf(modName,StringComparison.OrdinalIgnoreCase)>=0);
  HideLoaderPopover(false);
  if(targetMod==null){loaderSub=1;Show(2);return;}
  ClearLoaderFocus();
  filter=query=typeFilter=tagIn=tagOut=folder=folderFocus="";
  selected=targetMod.Id;chosen.Clear();chosen.Add(targetMod.Id);
  view=1;Show(0);Reveal();
 }
 void ShowLoaderPopover(bool pin){
  if(loaderInfoAnchor==null||!loaderInfoAnchor.IsLoaded)return;
  if(!loaderImpacts.Any())RefreshLoaderModel();
  if(loaderPop!=null)Find<Canvas>("Float").Children.Remove(loaderPop);
  loaderPopPinned=pin;
  var body=new StackPanel();
  if(pin){
   var hdr=GridOf(0,-1);
   At(hdr,0,T("加载器实时影响清单",13,Gold,true));
   var cls=ButtonOf(Glyph("\uE8BB",Muted,11),()=>HideLoaderPopover(true));
   cls.Style=(Style)win.FindResource("PlainBtn");cls.Padding=Pad(2,0);cls.Width=22;cls.Height=20;cls.ToolTip="关闭  ·  Esc";
   System.Windows.Automation.AutomationProperties.SetName(cls,"关闭加载器影响浮层");
   At(hdr,1,cls);body.Children.Add(Gap(hdr,0,0,0,8));
  }
  foreach(var item in loaderImpacts){
   bool isNone=item.Key=="none";
   bool active=item.State=="active"||item.State=="assist";
   var title=T(item.Name+(isNone?"（仅预览）":""),14,active?Light:Muted,true);
   if(pin&&!isNone){
    var tb=ButtonOf(title,()=>{HideLoaderPopover(false);loaderFocus=item.Key;folderFocus="";RenderRows();});
    tb.Style=(Style)win.FindResource("PlainBtn");tb.Padding=Pad(0,0);tb.HorizontalAlignment=HorizontalAlignment.Left;
    body.Children.Add(Gap(tb,0,body.Children.Count==0?0:10,0,2));
   }else{
    body.Children.Add(Gap(title,0,body.Children.Count==0?0:10,0,2));
   }
   if(item.Key=="bepinex"){
    var desc=T(item.State=="missing"?"未检测到 BepInEx / Doorstop 入口":item.Summary,12,item.State=="missing"?Gold:Muted);
    desc.TextWrapping=TextWrapping.Wrap;body.Children.Add(desc);
   }else if(!isNone){
    var users=item.PlannedUsers;
    if(users.Count==0){
     var d=T(item.Summary,12,Muted);d.TextWrapping=TextWrapping.Wrap;body.Children.Add(d);
    }else{
     string lead=item.State=="missing"||item.State=="failed"?"无法启动以下项目：":"依赖 / 协作项目：";
     string txt=lead+String.Join("、",users.Take(5))+(users.Count>5?" 等 "+users.Count+" 项":"");
     var d=T(txt,12,item.State=="missing"||item.State=="failed"?Gold:Muted);d.TextWrapping=TextWrapping.Wrap;body.Children.Add(d);
     if(pin){
      bool exp=Fs.Eq.Equals(loaderPopExpanded,item.Key);
      var toggle=ButtonOf(T((exp?"▼ ":"▸ ")+"查看受影响条目 ("+users.Count+")",12,Blue),()=>{loaderPopExpanded=exp?"":item.Key;ShowLoaderPopover(true);});
      toggle.Style=(Style)win.FindResource("PlainBtn");toggle.Padding=Pad(0,2);toggle.HorizontalAlignment=HorizontalAlignment.Left;
      body.Children.Add(toggle);
      if(exp){
       foreach(var u in users.Take(8)){
        string targetName=u;
        int paren=u.IndexOf('(');if(paren>0)targetName=u.Substring(0,paren).Trim();
        var link=ButtonOf(T("· "+u,12,Gold),()=>JumpToModByName(targetName));
        link.Style=(Style)win.FindResource("PlainBtn");link.Padding=Pad(8,1);link.HorizontalAlignment=HorizontalAlignment.Left;
        body.Children.Add(link);
       }
      }
     }
    }
   }else{
    if(item.PlannedUsers.Count>0){
     var stop=T("停用加载器后无法启动："+String.Join("、",item.PlannedUsers.Take(5))+(item.PlannedUsers.Count>5?"…":""),12,Gold);
     stop.TextWrapping=TextWrapping.Wrap;body.Children.Add(stop);
    }
    if(item.AffectedFeatures.Count>0){
     var part=T("部分失效："+String.Join("、",item.AffectedFeatures.Take(3)),12,Gold);
     part.TextWrapping=TextWrapping.Wrap;body.Children.Add(Gap(part,0,2));
    }
    if(item.RetainedAssets.Count>0){
     var keep=T("仍可能保留："+String.Join("、",item.RetainedAssets.Take(3)),12,Muted);
     keep.TextWrapping=TextWrapping.Wrap;body.Children.Add(Gap(keep,0,2));
    }
   }
  }
  var scroll=Scroll(body);scroll.MaxHeight=Math.Max(140,LayoutHeight*0.7-28);
  var inner=new Border{Background=B("#F01A1D21"),Padding=Pad(14,12),Child=scroll,CornerRadius=new CornerRadius(6)};
  var dash=new Rectangle{Stroke=B("#4B5058"),StrokeThickness=1,StrokeDashArray=new DoubleCollection{2,2},RadiusX=6,RadiusY=6,IsHitTestVisible=false,SnapsToDevicePixels=true};
  var layered=new Grid{Width=340};layered.Children.Add(inner);layered.Children.Add(dash);
  loaderPop=new Border{Child=layered,IsHitTestVisible=true};
  loaderPop.MouseEnter+=delegate{loaderPopHover=true;if(loaderCloseTimer!=null)loaderCloseTimer.Stop();};
  loaderPop.MouseLeave+=delegate{loaderPopHover=false;if(!loaderPopPinned&&loaderCloseTimer!=null)loaderCloseTimer.Start();};
  loaderPop.PreviewMouseWheel+=(s,e)=>{
   if(scroll.ScrollableHeight<=0){e.Handled=true;return;}
   scroll.ScrollToVerticalOffset(scroll.VerticalOffset-e.Delta/120.0*36);e.Handled=true;
  };
  Find<Canvas>("Float").Children.Add(loaderPop);
  RepositionLoaderPopover();
  if(pin){
   var firstBtn=Descend(loaderPop).OfType<Button>().FirstOrDefault();
   if(firstBtn!=null)firstBtn.Focus();
  }
 }
 void RenderLoaderDetail(Panel d,LoaderImpact item){
  var head=GridOf(80,0);
  var glyphCode=item.Key=="bepinex"?"\uE7E8":item.Key=="shared"?"\uE71B":item.Key=="rodion"?"\uEA3A":item.Key=="guest"?"\uE950":"\uE7BA";
  string accent=item.State=="active"||item.State=="assist"?Blue:item.State=="failed"?Bad:item.State=="missing"?Gold:Muted;
  var iconGrid=new Grid{Width=64,Height=64,Background=B("#1A1D21")};
  var iconG=Glyph(glyphCode,accent,26);iconG.HorizontalAlignment=HorizontalAlignment.Center;iconG.VerticalAlignment=VerticalAlignment.Center;iconGrid.Children.Add(iconG);
  var stripe=new Border{Height=4,Background=B(item.State=="active"?Gold:accent),VerticalAlignment=VerticalAlignment.Bottom};iconGrid.Children.Add(stripe);
  At(head,0,Box(iconGrid,Ground,1,1,Edge));
  var top=new StackPanel();
  top.Children.Add(Copyable(item.Name,compact?18:21,Light,true,false,2));
  top.Children.Add(Gap(Box(T(item.StateLabel,12,accent,true),Ground,7,2,item.State=="active"||item.State=="assist"?Blue:item.State=="failed"?Bad:Edge),0,4));
  if(item.FileCount>0)top.Children.Add(Gap(Copyable(item.FileCount+" 个文件  ·  "+Fs.Size(item.Bytes),12,Muted,false,true),0,4));
  At(head,1,top);d.Children.Add(head);
  var panel=new StackPanel();
  var plate=Box(T("组件说明",11,Ink,true,Mono),Gold,8,0);plate.HorizontalAlignment=HorizontalAlignment.Left;panel.Children.Add(plate);
  bool trunc;var summary=ManifestSummary(item.DetailText,out trunc);
  panel.Children.Add(Gap(summary,0,9));
  var openFull=ButtonOf(T("打开详情窗口",14,Blue,true),()=>ShowCompactManifest(item.Name,"组件说明",item.DetailText));
  openFull.Style=(Style)win.FindResource("PlainBtn");openFull.HorizontalAlignment=HorizontalAlignment.Left;openFull.Padding=Pad(0,0);
  var linkWrap=Gap(openFull,0,8);linkWrap.Visibility=Visibility.Collapsed;
  summary.SizeChanged+=delegate{linkWrap.Visibility=summary.Tag as string=="manifest:truncated"?Visibility.Visible:Visibility.Collapsed;};
  panel.Children.Add(linkWrap);
  d.Children.Add(Gap(Box(panel,Ground,14,14,Edge),0,16,0,16));
  Fact(d,"角色",item.Role);
  Fact(d,"归属",item.Ownership);
  if(!String.IsNullOrEmpty(item.FolderPath))Fact(d,"文件夹",item.FolderPath);
  Fact(d,"上次日志",String.IsNullOrEmpty(item.LastSession)?"无记录":item.LastSession);
  var tools=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  tools.Children.Add(Gap(Btn("加载器页","",()=>{loaderSub=item.Key=="guest"?1:0;Show(2);}),0,0,6));
  if(item.HasLog)tools.Children.Add(Gap(Btn("日志","",()=>{loaderSub=2;logSource=item.Key=="original"?3:item.Key=="guest"?1:0;logLevel=-1;logQuery="";Show(2);}),0,0,6));
  if(item.CanOpenFolder&&!String.IsNullOrEmpty(item.FolderPath))tools.Children.Add(Btn("打开文件夹","",()=>OpenDir(item.FolderPath)));
  d.Children.Add(Gap(tools,0,10,0,12));
  var card=new StackPanel();
  card.Children.Add(T("协同关系与影响",14,Muted,true));
  card.Children.Add(Gap(Para(item.Summary,item.State=="failed"?Bad:item.State=="missing"?Gold:Blue,13),0,6));
  if(item.PlannedUsers.Count>0){
   var listTxt=Para((item.Key=="bepinex"?"调度 / 支撑：":item.Key=="none"?"停用后无法启动：":"供以下模组 / 功能使用：")+String.Join("、",item.PlannedUsers),item.Key=="none"||item.State=="missing"?Gold:Blue,12);
   card.Children.Add(listTxt);
  }
  if(item.AffectedFeatures.Count>0){
   card.Children.Add(Para((item.Key=="none"?"部分失效：":"关联路由 / 模块：")+String.Join("\n",item.AffectedFeatures),item.Key=="none"?Gold:Muted,12));
  }
  if(item.RetainedAssets.Count>0){
   card.Children.Add(Para("仍可能保留："+String.Join("、",item.RetainedAssets),Muted,12));
  }
  d.Children.Add(Gap(Box(card,Surface,14,13,Edge),0,6,0,8));
  d.Children.Add(Para((item.IsExternal?"由外部安装器管理。":"由 LMM 托管，可随方案启用或撤回。")+"如需返回模组详情，点击列表中的任意模组即可。",Gray,12));
 }
}
