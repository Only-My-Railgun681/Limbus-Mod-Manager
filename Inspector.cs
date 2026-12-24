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

 static string Engine(Mod x){return x.IsDirect?"原版 LVH":x.IsGuest?"LVH":x.Kind=="Unity"||x.Kind=="汉化"||x.Kind=="FMOD"?x.Kind:x.Kind=="语音"?"Audio":"BepInEx";}
 static string InfoText(Mod x){
  if(!string.IsNullOrWhiteSpace(x.Description))return x.Description;
  if(x.Art=="sin")return "11018 · 醉手夜客辛克莱的外观、战斗演出与语音替换。展开组件可分别切换演出、技能框、语音等插件。";
  return x.Note!=""?x.Note:"作者未提供说明。";
 }
 TextBox Copyable(string value,double size=13,string color=Light,bool bold=false,bool mono=false,int lines=0){
  var t=new TextBox{Style=null,Text=value??"",IsReadOnly=true,IsTabStop=false,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(0),FontSize=size,Foreground=B(color),FontWeight=bold?FontWeights.Bold:FontWeights.Normal,FontFamily=mono?new FontFamily(Mono):win.FontFamily,TextWrapping=TextWrapping.Wrap,VerticalContentAlignment=VerticalAlignment.Top,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
  TextOptions.SetTextFormattingMode(t,TextFormattingMode.Display);
  if(lines>0)t.MaxLines=lines;t.ToolTip=value;
  var menu=Context();Add(menu,"复制",()=>Clipboard.SetText(t.SelectionLength>0?t.SelectedText:t.Text));Add(menu,"复制全文",()=>Clipboard.SetText(t.Text));t.ContextMenu=menu;return t;
 }
 StackPanel ManifestSummary(string text){bool ignored;return ManifestSummary(text,out ignored);}
 StackPanel ManifestSummary(string text,out bool truncated){
  // WPF sometimes ellipsizes line 1 at fractional DPI. Measure at the actual width.
  var host=new StackPanel{VerticalAlignment=VerticalAlignment.Top,MaxHeight=48,ToolTip=text,Tag="manifest"};
  string content=string.Join(" ",text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries));
  truncated=false;
  var first=T("",14);var last=T("",14);first.Height=last.Height=21;first.TextTrimming=TextTrimming.None;
  host.Children.Add(first);host.Children.Add(last);
  host.SizeChanged+=(sender,args)=>{
   if(!args.WidthChanged||host.ActualWidth<1)return;
   int a=0,b=Math.Min(120,content.Length);
   var measure=T("",14);measure.FontFamily=win.FontFamily;measure.TextTrimming=TextTrimming.None;
   TextOptions.SetTextFormattingMode(measure,TextFormattingMode.Display);
   while(a<b){
    int k=(a+b+1)/2;measure.Text=content.Substring(0,k);
    measure.Measure(new Size(double.PositiveInfinity,30));
    if(measure.DesiredSize.Width<=host.ActualWidth-4)a=k;else b=k-1;
   }
   if(a>0&&Char.IsHighSurrogate(content[a-1]))a--;
   if(a>0&&a<content.Length&&"、。！？，：）".Contains(content[a]))a--;
   string l1=content.Substring(0,a);
   string rem=content.Substring(a).TrimStart();
   first.Text=l1;last.Text=rem;
   last.Visibility=rem.Length==0?Visibility.Collapsed:Visibility.Visible;
   bool overflows=false;
   if(rem.Length>0){
    measure.Text=rem;measure.Measure(new Size(double.PositiveInfinity,30));
    overflows=measure.DesiredSize.Width>host.ActualWidth-4;
   }
   host.Tag=overflows?"manifest:truncated":"manifest";
  };
  return host;
 }
 void Fact(Panel p,string key,string value){
  var g=GridOf(compact?64:79,0);At(g,0,T(key,12,Muted));
  var t=Copyable(value,12,Light,false,true);t.TextAlignment=TextAlignment.Right;
  if((key=="文件夹"||key=="来源")&&value.Length>(compact?34:47)){
   // Keep the drive and significant suffix, including the full path on copy.
   int tail=compact?27:44;
   int cut=value.IndexOfAny(new[]{'\\','/'},value.Length-tail);
   if(cut<0||cut>value.Length-9)cut=value.Length-tail;
   if(Char.IsLowSurrogate(value[cut]))cut++;
   t.Text=value.Substring(0,Math.Min(3,value.Length))+"…"+value.Substring(cut);
   t.ContextMenu=Context();
   Action copy=()=>Clipboard.SetText(t.SelectionLength==0||t.SelectionLength==t.Text.Length?value:t.SelectedText);
   Add(t.ContextMenu,"复制",copy);Add(t.ContextMenu,"复制完整路径",()=>Clipboard.SetText(value));
   t.PreviewKeyDown+=(sender,e)=>{if(e.Key==Key.C&&Keyboard.Modifiers==ModifierKeys.Control){copy();e.Handled=true;}};
  }
  At(g,1,t);p.Children.Add(Gap(g,0,3,0,3));
 }
 Button Danger(string label,Action action){
  var b=Btn(label,"",action);b.Tag="danger";b.BorderBrush=B(Bad);return b;
 }
 string inspected="",expandedInfo="";
 void Detail(Mod x){
  if(right==null)return;right.Children.Clear();
  var d=new StackPanel{Margin=new Thickness(compact?14:24,low?16:24,compact?14:24,20)};right.Children.Add(d);
  var set=Selection().ToList();var g=folderFocus;
  string key=tab==0&&loaderFocus!=""?"loader:"+loaderFocus:g!=""?"folder:"+g:set.Count>1?"multi":x==null?"":x.Id;
  if(inspected!=key){var sc=Up<ScrollViewer>(right);if(sc!=null)sc.ScrollToTop();inspected=key;}
  if(tab==0&&loaderFocus!=""){
   var li=loaderImpacts.FirstOrDefault(z=>Fs.Eq.Equals(z.Key,loaderFocus));
   if(li!=null){RenderLoaderDetail(d,li);return;}
   loaderFocus="";
  }
  if(tab==0&&g!=""){
   var contents=Mods().Where(z=>UnderGroup(GroupOf(z),g)).ToList();
   var header=GridOf(84,0);At(header,0,FolderIcon(g,65));var info=new StackPanel();
   info.Children.Add(Copyable(Leaf(g),22,Light,true));info.Children.Add(T(contents.Count+" 个 MOD  ·  "+contents.Count(z=>z.Active)+" 个启用",13,Muted));At(header,1,info);d.Children.Add(Gap(header,0,4,0,20));
   Fact(d,"位置",ParentOf(g)==""?"最外层":ParentOf(g));Fact(d,"子分组",ChildrenOf(g).Count.ToString());BatchPanel(d,contents,g);return;
  }
  if(tab==0&&set.Count>1){d.Children.Add(T("已选 "+set.Count+" 个模组",22,Light,true));BatchPanel(d,set,"");return;}
  if(x==null){
   d.Children.Add(T("方案概况",20,Light,true));d.Children.Add(Gap(Copyable(m.Db.Selected,16,Gold),0,13,0,19));
   Fact(d,"已启用",Mods().Count(z=>z.Active)+" / "+Mods().Count());Fact(d,"待部署",Mods().Count(Pending)+" 项");Fact(d,"冲突",rules.Count(r=>r.Blocks)+" 项");Fact(d,"外部安装",Mods().Count(z=>z.Locked)+" 项");d.Children.Add(Gap(Btn("查看部署计划","",PlanDialog),0,20));return;
  }
  var pic=Portrait(x);pic.Width=pic.Height=64;
  var head=GridOf(80,0);var photo=ButtonOf(Box(pic,Ground,1,1,Edge),()=>PreviewCover(x));photo.Style=(Style)win.FindResource("ThumbBtn");photo.Padding=Pad(0,0);photo.BorderThickness=new Thickness(1);photo.HorizontalAlignment=HorizontalAlignment.Left;At(head,0,photo);
  var top=new StackPanel();top.Children.Add(Copyable(Name(x),compact?18:21,Light,true,false,2));
  if(Ver(x)!="")top.Children.Add(Copyable(Ver(x),13,Light,false,true,1));top.Children.Add(Copyable(Total(x),13,Light,false,true));At(head,1,top);d.Children.Add(head);
  InspectTargets(d,x);
  var panel=new StackPanel();
  var summary=ManifestSummary(InfoText(x));
  panel.Children.Add(summary);
  var link=ButtonOf(T("查看详情",14,Blue,true),()=>Zoom(x));link.Style=(Style)win.FindResource("PlainBtn");link.HorizontalAlignment=HorizontalAlignment.Left;link.Padding=Pad(0,0);
  var linkWrap=Gap(link,0,8);
  bool hasFullView=x.Identities.Count!=0||(!String.IsNullOrEmpty(x.CoverPreview)||(x.Art=="sin"||x.Art=="tear"||x.Art=="bari")&&Picture(x.Art)!=null)||Options(x).Count>0;
  if(!hasFullView)linkWrap.Visibility=Visibility.Collapsed;
  summary.SizeChanged+=delegate{if(!hasFullView)linkWrap.Visibility=summary.Tag as string=="manifest:truncated"?Visibility.Visible:Visibility.Collapsed;};
  panel.Children.Add(linkWrap);
  if(Manager.HasContent(x)){
   var auditBtn=Btn("语音与文字对照","\uE8D6",()=>ShowContent(x));
   auditBtn.Tag="content:"+x.Id;auditBtn.ToolTip="查看具体录音、文字改动、共享语音库覆盖范围和试听";
   panel.Children.Add(Gap(auditBtn,0,9));
  }
  d.Children.Add(Gap(Box(panel,Ground,14,14,Edge),0,low?13:20,0,low?13:20));
  var opts=Options(x);
  Fact(d,"加载顺序","第 "+(Mods().ToList().IndexOf(x)+1)+" / "+Mods().Count());Fact(d,"已选内容",x.Locked?"外部只读":!opts.Any()?"全部":opts.Count(o=>Manager.On(m.Db.Current,x,o.Id))+" / "+opts.Count);
  Fact(d,"分组",GroupOf(x)==""?"最外层":GroupOf(x));
  bool trust=(x.IsGuest||x.IsDirect)&&!x.Approved&&!x.Blocked&&!x.Locked;
  bool trustNeeded=rules.Any(z=>z.State=="待信任"&&z.Ids.Contains(x.Id));
  if(trust){
   d.Children.Add(Gap(Btn("核对并信任此版本","",()=>Trust(x),trustNeeded),0,10));
   if(x.IsDirect)d.Children.Add(Para("只用皮肤或语音时，无需信任原生 DLL。",Muted,12));
  }
  if(!trust&&Broken(x))d.Children.Add(Para("缺少前置或受到限制，请检查技术详情。",Gold));
  if(rules.Any(z=>z.Blocks&&z.State!="待信任"&&z.Ids.Contains(x.Id)))d.Children.Add(Gap(Btn("处理冲突","",()=>Show(1)),0,8));
  var details=new StackPanel{Visibility=expandedInfo==x.Id?Visibility.Visible:Visibility.Collapsed};
  DeploymentFacts(d,x,details);
  var chevron=Glyph(expandedInfo==x.Id?"\uE70D":"\uE76C",Muted,12);
  var expand=ButtonOf(H(chevron,Gap(T("文件与技术信息",14,Muted,true),9)),()=>{
   bool open=details.Visibility!=Visibility.Visible;expandedInfo=open?x.Id:"";
   details.Visibility=open?Visibility.Visible:Visibility.Collapsed;chevron.Text=open?"\uE70D":"\uE76C";
  });
  expand.Tag="info:"+x.Id;expand.Style=(Style)win.FindResource("PlainBtn");expand.HorizontalAlignment=HorizontalAlignment.Left;
  expand.Padding=Pad(0,6);d.Children.Add(expand);d.Children.Add(details);
  Fact(details,"文件夹",x.Locked?(x.Folder==""?x.Kind:DisplayPath(m.GP(x.IsGuest?"LvbGuest/VisualPlugins":"BepInEx/plugins/"+x.Folder))):x.Location);
  var tools=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  if(x.Locked){if(Manager.Eligible(x))tools.Children.Add(Gap(Btn("备份并接管","",()=>Adopt(x),true),0,0,6));}
  else{
   bool offAll=!m.Installed.Files.Any(r=>r.Includes(x.Id))&&!m.Installed.Snapshot.On.Contains(x.Id)&&!m.Db.Profiles.Any(p=>p.On.Contains(x.Id));
   string delMsg=x.Adopted?"将把接管备份目录及游戏内对应旧收据移至回收站（原版缓存基线仍保留在管理器仓库中），删后可自由重装新版。\n\n"+x.Location:"将移至回收站。只允许管理器创建且所有方案均已停用、未部署的独立目录。\n\n"+x.Location;
   var del=Danger("删除",()=>{if(Ask("删除磁盘文件",delMsg,"删除并移至回收站")==0)Work("验证目录…",()=>{m.Trash(x.Id);return "已移入回收站";});});
   del.IsEnabled=Fs.Digest(x.Inventory)&&offAll;
   del.ToolTip=!Fs.Digest(x.Inventory)?"仅限管理器创建的目录":!offAll?"需先在所有方案中停用并取消部署后才能删除":x.Adopted?"将接管备份目录与旧外部收据移至回收站（原版缓存基线保留在仓库）":"将此模组目录移至回收站";
   tools.Children.Add(Gap(del,0,0,6));
   tools.Children.Add(Gap(Btn("移除","",()=>{if(Confirm("从当前方案移除？保留库文件，重新启用即可加入。"))RemoveMembers(new[]{x});}),0,0,6));
  }
  tools.Children.Add(Btn("打开文件夹","",()=>OpenMod(x)));d.Children.Add(Gap(tools,0,9,0,10));
  Fact(details,"来源",x.Origin!=""?x.Origin:x.Locked?x.Label:x.Adopted?"外部接管备份":"本地仓库");
  if(!String.IsNullOrEmpty(x.SoundOrigin))Fact(details,"语音来源",x.SoundOrigin);
  bool resource=x.Kind=="FMOD"||x.Kind=="汉化"||x.Kind=="Unity";
  var card=new StackPanel();card.Children.Add(T(resource?"资源与部署":"加载器与上次运行",14,Muted,true));
  if(resource){
   card.Children.Add(Gap(T(Engine(x)+"   /   文件替换",14,Light,true),0,8));
   card.Children.Add(Gap(Para(x.Kind=="汉化"?"需要对应的零协会汉化表，会自动合并文字、互不覆盖。":"直接读取资源，无需插件加载记录。",Muted,12),0,6));
  }else{
  card.Children.Add(Gap(T(x.IsDirect?"原版 LVH   /   ABI-1":Engine(x)+"   /   "+(x.IsGuest?"LVH ABI-1":Engine(x)=="BepInEx"?"BepInEx IL2CPP":x.Kind),14,Light,true),0,8));
  card.Children.Add(Gap(Copyable(x.IsDirect?"winhttp_alt.dll → VisualPlugins/":x.IsGuest?x.NativeId:x.Folder!=""?x.Folder:x.Guids.FirstOrDefault()??x.Kind,12,Light,false,true,2),0,5));
  card.Children.Add(Gap(T(x.IsDirect?m.DirectStatus(scan,x):scan.BepNote!=""&&x.Kind=="BepInEx"?(scan.BepIncompatible?"BepInEx 暂不兼容":"未验证当前游戏版本"):"上次日志  "+logTime+"   ·   "+(scan.Seen.Contains(x.Folder)&&x.Folder!=""?"命中加载记录":"未见加载记录"),12,Muted),0,6));
  }
  card.Children.Add(Gap(T(Placement(x)+Delta(x),13,Blue,true),0,6));details.Children.Add(Gap(Box(card,Surface,14,13,Edge),0,low?12:20,0,8));
  if(x.NativeModules!=null&&x.NativeModules.Count>0){
   var nativeCard=new StackPanel();
   nativeCard.Children.Add(T("原生 DLL 功能识别",14,Muted,true));
   for(int i=0;i<x.NativeModules.Count;i++){
    var ni=x.NativeModules[i];
    if(i>0)nativeCard.Children.Add(Gap(Line(),0,8,0,8));
    var headRow=GridOf(0,-1);
    At(headRow,0,T(ni.FileName,13,Light,true,Mono));
    string meta=(ni.Version!=""?"v"+ni.Version+"  ·  ":"")+(ni.Sinners.Count>0?String.Join("、",ni.Sinners):"ABI-1");
    At(headRow,1,T(meta,12,ni.Sinners.Count>0?Gold:Muted,true,Mono));
    nativeCard.Children.Add(Gap(headRow,0,i==0?8:0,0,2));
    var cap=Para(ni.Packed?"特征不可读（可能已加壳或混淆）":(ni.Capabilities.Count>0?String.Join("  ·  ",ni.Capabilities):"未检出已知游戏接口"),ni.Packed?Gold:Blue,12);
    cap.Margin=new Thickness(0,1,0,2);
    nativeCard.Children.Add(cap);
    if(ni.Hooks.Count>0)nativeCard.Children.Add(Copyable("接口："+String.Join(" · ",ni.Hooks),11,Gray,false,true));
    if(ni.Ids.Count>0)nativeCard.Children.Add(Gap(T("识别编号："+String.Join("、",ni.Ids),11,Muted,false,Mono),0,2,0,0));
    if(ni.Signals.Count>0)nativeCard.Children.Add(Gap(T("特征提示："+String.Join(" · ",ni.Signals),11,Gold),0,2,0,0));
   }
   nativeCard.Children.Add(Gap(T("仅查看插件信息，不会运行它；未加密的新插件会自动识别。",11,Gray),0,7,0,0));
   details.Children.Add(Gap(Box(nativeCard,Surface,14,12,Edge),0,0,0,8));
  }
  var tech=Btn("技术详情","\uE70D",()=>Info(Name(x),x.Warnings.Concat(x.Guids).Concat(x.Claims).Concat(x.Parts.Select(f=>f.Target))),false,true);tech.HorizontalAlignment=HorizontalAlignment.Left;details.Children.Add(tech);
 }
 string Delta(Mod x){
  if(x.Locked)return "";var a=m.Installed.Snapshot;var b=m.Db.Current;
  long diff=(x.Active?Amount(x,b):0)-(a.On.Contains(x.Id)?Amount(x,a):0);
  int files=(x.Active?FilesOf(x,b):0)-(a.On.Contains(x.Id)?FilesOf(x,a):0);
  return diff==0&&files==0?"":"    "+files.ToString("+0;-0;0")+" 文件   "+(diff>=0?"+":"−")+Fs.Size(Math.Abs(diff));
 }
 void BatchPanel(Panel d,List<Mod> items,string g){
  var allowed=items.Where(x=>!x.Locked&&!x.Blocked).ToList();
  d.Children.Add(Gap(Para("可切换 "+allowed.Count+" 项，跳过 "+(items.Count-allowed.Count)+" 项外部或受限模组。"),0,14));
  var bar=new WrapPanel();foreach(bool enable in new[]{true,false}){
   var b=Btn(enable?"全部启用":"全部停用","",()=>Flip(allowed,enable));b.IsEnabled=allowed.Any(z=>z.Active!=enable);bar.Children.Add(Gap(b,0,0,6,8));
  }
  if(g!=""){
   bar.Children.Add(Gap(Btn("重命名","",()=>RenameGroup(g)),0,0,6,8));
   if(g.Split('/').Length<3)bar.Children.Add(Gap(Btn("新建子分组","",()=>NewGroup(g)),0,0,6,8));
   bar.Children.Add(Gap(Btn("解散分组","",()=>{if(Confirm("将内容移回上一级？磁盘目录不变。"))ChangeFolder(g,ParentOf(g));}),0,0,6,8));
  }else{
   bar.Children.Add(Gap(Btn("移动到分组…","",()=>GroupDialog(items)),0,0,6,8));bar.Children.Add(Gap(Btn("标签…","",()=>ManageTags(items)),0,0,6,8));bar.Children.Add(Gap(Btn("移出方案","",()=>RemoveMembers(items)),0,0,6,8));
  }
  d.Children.Add(bar);d.Children.Add(Para("分组只用于整理显示，支持三级目录。调整分组不会移动原文件，也不会变更资源优先级。"));
  foreach(var z in items.Take(24))d.Children.Add(Gap(T(Name(z),13,z.Locked?Gray:Light),0,4));
 }
}
