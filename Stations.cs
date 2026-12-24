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
using System.Text.RegularExpressions;
using Lmm;
partial class Desktop {

 bool about,sortNames;
 int logLevel=-1,logSource=-1,loaderSub=0;
 FrameworkElement Segments(string[] labels,int selectedIndex,Action<int> choose,int width){
  var group=H();
  for(int i=0;i<labels.Length;i++){
   bool on=i==selectedIndex;int k=i;
   var b=ButtonOf(T(labels[i],13,on?Ink:Light,true),()=>choose(k));
   b.Style=(Style)win.FindResource("TabBtn");b.Tag=on?"tab:active":"tab:inactive";b.Width=width;b.Height=32;
   if(on)b.Background=B(Gold);group.Children.Add(b);
  }
  return Box(group,Ground,2,2,Edge);
 }
 Button SmallAction(string text,Action click){
  var b=Btn(text,"",click);b.Height=31;b.MinHeight=0;b.Padding=Pad(11,0);return b;
 }
 Button ClickTile(string label,string value,string sub,string color,Action click,string tip){
  var tile=(Border)Tile(label,value,sub,color);
  var b=ButtonOf(tile,click);b.Style=(Style)win.FindResource("PlainBtn");b.Padding=Pad(0,0);
  b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.VerticalContentAlignment=VerticalAlignment.Stretch;b.ToolTip=tip;
  b.MouseEnter+=delegate{tile.BorderBrush=B(Blue);};b.MouseLeave+=delegate{tile.BorderBrush=B(Edge);};
  return b;
 }
 static void Section(Panel p,string text,int top=18){
  p.Children.Add(Gap(T(text,16,Light,true),0,top,0,9));
 }
 void LoaderMenu(LoaderImpact item,Button anchor){
  var menu=Context();
  Add(menu,"查看详情",()=>ShowCompactManifest(item.Name,"组件说明",item.DetailText));
  Add(menu,"在部署页右侧查看",()=>{loaderFocus=item.Key;folderFocus="";Show(0);});
  Add(menu,"查看插件与模块",()=>{loaderSub=1;Show(2);});
  if(item.Key=="bepinex"||item.Key=="original"){
   menu.Items.Add(new Separator());
   Add(menu,"安装 / 更新前置…",()=>{
    var dlg=new Microsoft.Win32.OpenFileDialog{Title="选择 BepInEx 前置 ZIP 或原版 LVH 宿主",Filter="前置包或原版宿主|*.zip;winhttp.dll;winhttp_alt.dll"};
    if(dlg.ShowDialog(win)==true)Import(new[]{dlg.FileName});
   });
   if(item.Key=="bepinex"&&scan.RuntimeBuild!="")Add(menu,"卸载托管的 BepInEx…",()=>RemoveRuntime("bep"));
   if(item.Key=="original"&&scan.RuntimeSlot!=""&&!scan.RuntimeMigrated)Add(menu,"卸载独立 LVH 宿主…",()=>RemoveRuntime("lvh"));
  }
  menu.Items.Add(new Separator());
  var open=Entry("打开文件夹");open.IsEnabled=item.CanOpenFolder&&!String.IsNullOrEmpty(item.FolderPath);
  open.Click+=delegate{OpenDir(item.FolderPath);};menu.Items.Add(open);
  if(!String.IsNullOrEmpty(item.FolderPath))
   Add(menu,"复制组件路径",()=>Guard(()=>{Clipboard.SetText(item.FolderPath);notice="已复制路径："+item.Name;Show(tab);}));
  if(item.Key=="bepinex"){
   menu.Items.Add(new Separator());
   Add(menu,"BepInEx 控制台设置",()=>Show(5));
  }
  menu.Placement=PlacementMode.Bottom;menu.PlacementTarget=anchor;menu.VerticalOffset=2;
  PresentMenu(menu);
 }
 void LoaderPage(StackPanel d){
  if(!loaderImpacts.Any())RefreshLoaderModel();
  var items=loaderImpacts;
  int activeCount=items.Count(z=>z.Key!="none"&&(z.State=="active"||z.State=="assist"));
  var bad=rules.Where(r=>r.Blocks).ToList();
  var brokenCount=Mods().Count(Broken);
  var kpis=GridOf(0,10,0,10,0,10,0,10,0);
  At(kpis,0,ClickTile("已就绪",activeCount+" / "+items.Count(z=>z.Key!="none"),scan.RuntimeSlot=="winhttp.dll"?"独立 LVH 入口":scan.BepIncompatible?"BepInEx 暂不兼容":scan.DualProxy&&scan.BepLoaded?"支持双开":"按日志核对",(scan.Doorstop||scan.RuntimeSlot=="winhttp.dll")&&activeCount>0?Blue:Gold,()=>{loaderSub=0;Show(2);},"点击查看全部加载器卡片"));
  At(kpis,2,ClickTile("BepInEx 插件",scan.IgnoreBepLog||logTime=="无记录"?"—":scan.LoaderCount.ToString(),scan.IgnoreBepLog?(scan.BepState=="paused"?"已暂停":"未验证当前版本"):"上一局   "+logTime,scan.IgnoreBepLog?Gold:Blue,()=>{loaderSub=1;Show(2);},"点击查看插件与原生模块列表"));
  At(kpis,4,ClickTile("LVH 插件",GuestCount(),scan.AltPresent||scan.RuntimeSlot!=""?(scan.OriginalPartial?"原版 LVH 部分可用":scan.OriginalLoaded?"原版 LVH 已就绪":"原版 LVH 待核对"):(scan.Guest?"Guest 信任回执":"未部署原生模块"),Light,()=>{loaderSub=1;Show(2);},"点击查看原生模块列表"));
  At(kpis,6,ClickTile("无法运行",brokenCount.ToString(),"缺少前置或受限",brokenCount>0?Gold:Light,()=>{filter="无法运行";folder=folderFocus="";ClearLoaderFocus();Show(0);},"点击筛选无法运行的模组"));
  At(kpis,8,ClickTile("冲突",bad.Count.ToString(),"当前方案   /   含前置",bad.Any()?Gold:Light,()=>{conflictFilter=bad.Any()?1:0;Show(1);},"点击查看冲突与前置详情"));
  d.Children.Add(kpis);
  var managedList=all.Where(v=>!Manager.Infrastructure(v)||v.IsGuest).ToList();
  var subBar=Segments(new[]{"加载器","插件与模块 · "+managedList.Count,"日志"},loaderSub,k=>{loaderSub=k;Show(2);},122);
  subBar.HorizontalAlignment=HorizontalAlignment.Left;
  d.Children.Add(Gap(subBar,0,16,0,6));
  if(loaderSub==1){
   Section(d,"已识别插件与原生模块",10);
   if(!managedList.Any()){d.Children.Add(Para("当前未识别到任何插件或原生模块。",Muted));return;}
   foreach(var x in managedList){
    var row=GridOf(0,-1,-1);
    var left=new StackPanel();
    var titleLine=H(T(Name(x),14,Light,true),Gap(Box(T(Engine(x),10,Blue,false,Mono),Dark,4,0,Blue),8));
    left.Children.Add(titleLine);
    string subId=x.IsGuest?(String.IsNullOrEmpty(x.Fingerprint)?x.NativeId:x.NativeId+"   ·   SHA-256 "+x.Fingerprint.Substring(0,16)+"…"):(x.Folder!=""?x.Folder:x.Guids.FirstOrDefault()??x.Kind);
    left.Children.Add(Gap(T(subId,12,Muted,false,Mono),0,3));
    At(row,0,left);
    string logLabel;string logCol;
    if(x.IsDirect){
     logLabel=m.DirectStatus(scan,x);
     logCol=scan.OriginalFailed?Bad:logLabel=="上次已初始化"?Blue:Muted;
    }else if(x.IsGuest){
     string ms=scan.ModuleStates.ContainsKey(x.NativeId)?scan.ModuleStates[x.NativeId]:"unverified";
     logLabel=Manager.ModuleStateLabel(ms);
     logCol=ms=="running"||ms=="initialized"||ms=="delegated"?Blue:ms=="failed"||ms=="denied"?Bad:ms=="waiting-bridge"||ms=="changed"?Gold:Muted;
    }else{
     bool seen=x.Folder!=""&&scan.Seen.Contains(x.Folder);
     logLabel=seen?"命中加载记录":x.Kind=="BepInEx"&&scan.BepIncompatible?"暂不兼容":"未见加载记录";
     logCol=seen?Blue:Muted;
    }
    At(row,1,Gap(T(logLabel,12,logCol,logCol!=Muted),14,0,14));
    var acts=H();
    var stateTxt=x.Blocked?"受限":x.Locked?"游戏里原有":x.Active?"已启用":"已停用";
    acts.Children.Add(Gap(Box(T(stateTxt,12,x.Blocked||x.Owner=="external-unknown"?Gold:x.Active?Blue:Muted,true),Ground,7,2,x.Active&&!x.Blocked?Blue:Edge),0,0,10));
    if((x.IsGuest||x.IsDirect)&&!x.Locked&&!x.Blocked&&!x.Approved){var tr=SmallAction("信任",()=>Trust(x));tr.Padding=Pad(12,0);acts.Children.Add(Gap(tr,0,0,8));}
    var viewBtn=SmallAction("查看",()=>{if(!Manager.Infrastructure(x)){ClearLoaderFocus();selected=x.Id;chosen.Clear();chosen.Add(x.Id);Show(0);}else ShowCompactManifest(x.Name,"模块信息",x.Note+"\n\n"+subId+(scan.ModuleEvidence.ContainsKey(x.NativeId)?"\n\n最近会话证据：\n"+scan.ModuleEvidence[x.NativeId]:""));});
    viewBtn.Padding=Pad(12,0);acts.Children.Add(viewBtn);
    At(row,2,acts);
    d.Children.Add(Gap(Box(row,Dark,16,10,Edge),0,0,0,6));
   }
   return;
  }
  if(loaderSub==2){
   Section(d,"加载器日志",10);
   LogViewer(d,false,true);
   return;
  }
  Section(d,"已安装的加载器",10);
  bool hasLegacy=scan.LegacyBridge||scan.Shared||scan.Rodion||scan.Guest;
  if(scan.BepNote!="")d.Children.Add(Gap(Para(scan.BepNote,Gold,14),0,0,0,10));
  if(hasLegacy||scan.BepNote=="")d.Children.Add(Gap(Para(hasLegacy?"检测到旧桥残留，使用原版 LVH 前请先停用旧桥。":"加载器分别核验。切换入口会保留原有插件与配置。",Muted,12),0,0,0,10));
  int cols=compact?2:3;
  int rowsNeeded=(items.Count+cols-1)/cols;
  var cards=new Grid();
  for(int c=0;c<cols*2-1;c++)cards.ColumnDefinitions.Add(new ColumnDefinition{Width=c%2==1?new GridLength(12):new GridLength(1,GridUnitType.Star)});
  for(int r=0;r<rowsNeeded*2-1;r++)cards.RowDefinitions.Add(new RowDefinition{Height=r%2==1?new GridLength(12):GridLength.Auto});
  for(int i=0;i<items.Count;i++){
   var item=items[i];
   bool isActive=item.State=="active";bool isAssist=item.State=="assist";bool isFailed=item.State=="failed";bool isMissing=item.State=="missing";bool isNone=item.Key=="none";
   string badgeCol=isActive||isAssist?Blue:isFailed?Bad:isMissing?Gold:Muted;
   string borderCol=isActive?Blue:isFailed?Bad:Edge;
   var cardGrid=new Grid();
   cardGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   cardGrid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
   cardGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   var h=GridOf(0,-1);At(h,0,T(item.Name,16,Light,true));
   At(h,1,Box(T(item.StateLabel,12,badgeCol,true),Ground,7,2,isActive||isAssist?Blue:isFailed?Bad:Edge));
   Grid.SetRow(h,0);cardGrid.Children.Add(h);
   var mid=new StackPanel{Margin=new Thickness(0,8,0,12)};
   if(isNone){
    if(item.PlannedUsers.Count>0){
     var stop=Para("停用加载器后不会启动："+String.Join("、",item.PlannedUsers.Take(5))+(item.PlannedUsers.Count>5?" 等 "+item.PlannedUsers.Count+" 项":""),Gold,12);
     stop.Margin=new Thickness(0,0,0,4);mid.Children.Add(stop);
    }else mid.Children.Add(Para("当前方案没有依赖加载器的启用模组。",Muted,12));
    if(item.AffectedFeatures.Count>0){
     var part=Para("部分失效："+String.Join("、",item.AffectedFeatures.Take(3)),Gold,12);
     part.Margin=new Thickness(0,2,0,4);mid.Children.Add(part);
    }
    if(item.RetainedAssets.Count>0){
     var keep=Para("仍可能保留："+String.Join("、",item.RetainedAssets.Take(3)),Muted,12);
     keep.Margin=new Thickness(0,2,0,0);mid.Children.Add(keep);
    }
   }else{
    var sum=Para(item.Summary,isFailed?Bad:isMissing?Gold:isActive||isAssist?Blue:Muted,12);
    sum.Margin=new Thickness(0,0,0,6);mid.Children.Add(sum);
    if(item.PlannedUsers.Count>0){
     string lead=item.Key=="original"&&item.State=="assist"&&scan.BepLoaded?"协助 BepInEx 同时启动：":"供以下模组使用：";
     var u=Para(lead+String.Join("、",item.PlannedUsers.Take(4))+(item.PlannedUsers.Count>4?" 等 "+item.PlannedUsers.Count+" 项":""),isAssist?Blue:Muted,12);
     u.Margin=new Thickness(0,0,0,6);mid.Children.Add(u);
    }
    if(!String.IsNullOrEmpty(item.SubMeta)){
     var meta=Para(item.SubMeta,Gray,12);
     meta.Margin=new Thickness(0,0,0,4);mid.Children.Add(meta);
    }
    mid.Children.Add(T((item.Key=="bepinex"&&scan.IgnoreBepLog?"历史日志  ":"上一局  ")+(String.IsNullOrEmpty(item.LastSession)?"无记录":item.LastSession),12,Gray,false,Mono));
   }
   Grid.SetRow(mid,1);cardGrid.Children.Add(mid);
   var footRow=new WrapPanel();
   if(isNone){
    if(scan.ParkedMode=="none"){
     var infoBtn=SmallAction("查看停用影响",()=>ShowCompactManifest(item.Name,"停用影响说明",item.DetailText));
     infoBtn.Padding=Pad(14,0);footRow.Children.Add(infoBtn);
    }else if(scan.Doorstop||scan.AltPresent||scan.RuntimeSlot=="winhttp.dll"){
     var parkBtn=SmallAction("临时停用加载器",()=>SwitchLoader("none"));
     parkBtn.Padding=Pad(12,0);footRow.Children.Add(Gap(parkBtn,0,0,8));
     var infoBtn=SmallAction("查看影响",()=>ShowCompactManifest(item.Name,"停用影响说明",item.DetailText));
     infoBtn.Padding=Pad(12,0);footRow.Children.Add(infoBtn);
    }else{
     var previewBtn=Btn("查看停用影响与排查步骤","",()=>ShowCompactManifest(item.Name,"停用影响说明",item.DetailText),true);
     previewBtn.Height=34;previewBtn.Padding=Pad(14,0);footRow.Children.Add(previewBtn);
    }
   }else{
    if(item.Key=="bepinex"&&scan.ParkedMode!=""&&scan.ParkedBep){
     var useBtn=Btn("使用此加载器","",()=>SwitchLoader("bep"),true);
     useBtn.Height=31;useBtn.MinHeight=0;useBtn.Padding=Pad(14,0);footRow.Children.Add(Gap(useBtn,0,0,8));
    }else if(item.Key=="original"&&scan.ParkedMode=="none"&&scan.ParkedLvh){
     var useBtn=Btn("使用此加载器","",()=>SwitchLoader("lvh"),true);
     useBtn.Height=31;useBtn.MinHeight=0;useBtn.Padding=Pad(14,0);footRow.Children.Add(Gap(useBtn,0,0,8));
    }else if(item.Key=="original"&&scan.ParkedMode==""&&scan.Bep&&scan.Doorstop&&(scan.AltPresent||scan.HostAvailable)){
     var onlyBtn=SmallAction("仅用原版 LVH",()=>SwitchLoader("lvh"));
     onlyBtn.Padding=Pad(12,0);footRow.Children.Add(Gap(onlyBtn,0,0,8));
    }else if(isMissing&&(item.Key=="bepinex"||item.Key=="original")){
     var instBtn=Btn("安装前置…","",()=>{
      var dlg=new Microsoft.Win32.OpenFileDialog{Title="选择 BepInEx 前置 ZIP 或原版 LVH 宿主",Filter="前置包或原版宿主|*.zip;winhttp.dll;winhttp_alt.dll"};
      if(dlg.ShowDialog(win)==true)Import(new[]{dlg.FileName});
     },true);
     instBtn.Height=31;instBtn.MinHeight=0;instBtn.Padding=Pad(12,0);footRow.Children.Add(Gap(instBtn,0,0,8));
    }
    var logBtn=SmallAction("日志",()=>{loaderSub=2;logSource=item.Key=="original"?3:item.Key=="guest"?1:0;logLevel=-1;logQuery="";Show(2);});logBtn.Padding=Pad(14,0);logBtn.MinWidth=60;
    Button moreBtn=null;
    moreBtn=SmallAction("更多…",()=>LoaderMenu(item,moreBtn));moreBtn.Padding=Pad(14,0);moreBtn.MinWidth=68;
    footRow.Children.Add(logBtn);footRow.Children.Add(Gap(moreBtn,8));
   }
   Grid.SetRow(footRow,2);cardGrid.Children.Add(footRow);
   var card=Box(cardGrid,isActive?Ground:Dark,18,16,borderCol);
   Grid.SetRow(card,(i/cols)*2);Grid.SetColumn(card,(i%cols)*2);cards.Children.Add(card);
  }
  d.Children.Add(cards);
  d.Children.Add(Gap(Para("按当前游戏文件和最近一次启动日志核对。更新前的日志不计入加载结果。",Gray,12),0,8,0,0));
  Section(d,"加载器之间的兼容性",12);
  var rows=new List<string[]>{new[]{"组合","兼容性","协作范围"},
   new[]{"BepInEx + 原版 LVH",scan.BepIncompatible?"暂不能双开":scan.IgnoreBepLog?"待核对":"可共用入口",
     scan.BepIncompatible?"BepInEx 插件暂不可用，原版 LVH 按自己的日志核对。":"Doorstop 4.6.0 通过 winhttp_alt.dll 加载原版宿主。"}};
  if(hasLegacy)rows.Add(new[]{"原版 LVH + 旧桥 / Guest","互斥","请先停用旧桥，再启用原生组件。"});
  for(int i=0;i<rows.Count;i++){
   var r=GridOf(compact?240:295,155,0);for(int j=0;j<3;j++)At(r,j,T(rows[i][j],13,i==0?Muted:j==1?(rows[i][1]=="可共用入口"?Blue:Gold):Light,j==0||i==0));
   d.Children.Add(Box(r,i==0?Ground:i%2==1?Surface:Dark,14,8));
  }
  Section(d,"冲突",12);var issue=GridOf(0,-1);
  At(issue,0,Para(bad.Any()?String.Join("  ·  ",bad.Take(2).Select(z=>z.Reason)):"未发现会阻止部署的冲突。静态检查无法判定插件内部的全部运行时行为。",bad.Any()?Gold:Blue));
  At(issue,1,SmallAction("查看冲突",()=>{conflictFilter=bad.Any()?1:0;Show(1);}));d.Children.Add(Box(issue,Ground,16,8,Edge));
 }


 void PathChoice(bool game,bool detect){
  Guard(()=>{
   var path=detect?Manager.FindGame():Folder();if(path==null)return;
   if(path==""){Notice("未找到游戏","未在 Steam 库中找到 Limbus Company，请手动选择目录。",Gold);return;}
   if(!Confirm("使用以下"+(game?"游戏目录":"缓存目录")+"？\n\n"+DisplayPath(path)+"\n\n仅更新管理器路径，不移动文件。"))return;
   Work("复核路径…",()=>{m.Paths(game?path:m.Game,game?m.Cache:path);return "路径已保存";});
  });
 }
 static string Capacity(long n){return n>=1073741824?(n/1073741824.0).ToString("0.0")+" GB":Fs.Size(n);}
 void Storage(StackPanel d){
  var files=m.Installed.Files.Where(r=>!drifted.Contains(r.Target)).ToArray();
  var cache=files.Where(f=>f.Target.StartsWith("cache/")).ToList();var links=files.Where(f=>f.Link).ToList();
  d.Children.Add(Gap(Para("模组保存在可读的独立目录。部署只处理发生变化的文件，配置与 Unity 缓存始终独立复制。"),0,0,0,14));
  foreach(bool game in new[]{true,false}){
   var path=game?m.Game:m.Cache;var row=GridOf(0,-1);var label=new StackPanel();var tools=H();
   bool ok=game?scan.GameReady:Directory.Exists(m.Cache);
   label.Children.Add(H(T(game?"游戏目录":"Unity 缓存",15,Light,true),Gap(T(!ok?"● 未就绪":game?"● 已识别 Limbus Company":"● "+scan.CacheEntries+" 份缓存 · "+scan.UnknownCache+" 份非 LMM 托管（含本体）",12,ok?Blue:Gold),12)));
   label.Children.Add(Gap(OneLine(path==""?"尚未选择":path,Muted),0,3,12));
   tools.Children.Add(SmallAction("更改…",()=>PathChoice(game,false)));
   if(game)tools.Children.Add(Gap(SmallAction("自动识别",()=>PathChoice(true,true)),8));
   tools.Children.Add(Gap(SmallAction("打开文件夹",()=>OpenDir(path)),8));At(row,0,label);At(row,1,tools);
   d.Children.Add(Gap(Box(row,Dark,14,11,Edge),0,0,0,8));
  }
  foreach(var dir in m.Db.Libraries){
   var entries=m.Db.Items.Where(x=>Fs.Under(x.Location,dir)).ToList();bool primary=dir==m.Db.Libraries[0];
   var p=new StackPanel();var row=GridOf(-1,0,-1);var buttons=H();var path=OneLine(dir,Light);path.MaxWidth=compact?260:420;path.FontSize=15;path.FontWeight=FontWeights.SemiBold;
   At(row,0,path);var badges=H();
   if(primary)badges.Children.Add(Gap(Badge("默认",Ink,Gold),9));
   badges.Children.Add(Gap(Badge(m.LinkReady?"硬链接 · 独立镜像":"独立副本",Blue,"#1B2B3F"),7));At(row,1,badges);
   if(!primary)buttons.Children.Add(Gap(SmallAction("设为默认",()=>Work("保存设置",()=>{m.Library("default",dir);return "默认库已更新";})),0,0,7));
   if(!primary&&entries.Count==0)buttons.Children.Add(Gap(SmallAction("移除索引",()=>Work("更新索引",()=>{m.Library("remove",dir);return "已移除空库索引";})),0,0,7));
   buttons.Children.Add(SmallAction("打开文件夹",()=>OpenDir(dir)));At(row,2,buttons);p.Children.Add(row);
   string info=entries.Count+" 个 MOD   ·   "+Fs.Size(entries.Sum(x=>x.Bytes));
   try{
    var vol=new DriveInfo(Path.GetPathRoot(dir));long n=vol.TotalSize,free=vol.AvailableFreeSpace;
    info+="     /     "+vol.Name.ToUpperInvariant()+"  "+vol.DriveFormat+"     可用 "+Capacity(free)+"  /  "+Capacity(n);
    p.Children.Add(Gap(T(info,13,Muted,false,Mono),0,6,0,9));
    var meter=new Grid{Height=6,Background=B("#343A43"),ToolTip="分区占用 "+((n-free)/(double)n).ToString("P1")};
    foreach(long v in new[]{n-free,free})meter.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(Math.Max(0,v/(double)n),GridUnitType.Star)});
    At(meter,0,new Border{Background=B(primary?Gold:Blue)});p.Children.Add(meter);
   }catch{p.Children.Add(T(info+"     容量不可用",13,Muted));}
   d.Children.Add(Gap(Box(p,Dark,14,12,primary?Gold:Edge),0,5,0,7));
  }
  var twin=GridOf(0,12,0);var stats=new StackPanel();stats.Children.Add(T("节省的硬盘空间",15,Light,true));
  stats.Children.Add(Gap(T(links.Count+" 个文件   ·   "+Fs.Size(links.Sum(z=>VolumeOf(z))),22,Blue,true,Mono),0,7,0,7));
  stats.Children.Add(Para("免重复复制省下的空间（模组原件仍保存在模组库里）。",Muted,12));
  var backup=new StackPanel();backup.Children.Add(T("原件备份与缓存",15,Light,true));
  backup.Children.Add(Gap(T("Unity  "+Fs.Size(cache.Sum(z=>VolumeOf(z)))+"   ·   其他副本  "+Fs.Size(files.Except(cache).Except(links).Sum(z=>VolumeOf(z))),15,Blue,true,Mono),0,7,0,9));
  backup.Children.Add(H(SmallAction("打开备份目录",()=>OpenDir(m.Home)),Gap(SmallAction("硬链接镜像",()=>OpenDir(m.LinkRoot)),7)));
  At(twin,0,Box(stats,Dark,16,13,Edge));At(twin,2,Box(backup,Dark,16,13,Edge));d.Children.Add(Gap(twin,0,6,0,14));
  if(drifted.Count!=0)d.Children.Add(Para(drifted.Count+" 份文件与回执不符，未计入上方数据。",Gold));
  var head=GridOf(0,-1,-1);var list=new StackPanel();At(head,0,T("库中的 MOD   "+m.Db.Items.Count,16,Light,true));At(head,1,Gap(T("排序",13,Muted),0,0,12));d.Children.Add(head);d.Children.Add(Gap(list,0,9,0,18));
  Action render=null;render=()=>{
   list.Children.Clear();if(head.Children.Count==3)head.Children.RemoveAt(2);
   At(head,2,Segments(new[]{"大小","名称"},sortNames?1:0,k=>{sortNames=k==1;render();},75));
   int i=0;
   foreach(var mod in sortNames?m.Db.Items.OrderBy(Name):m.Db.Items.OrderByDescending(x=>x.Bytes).ThenBy(Name)){
    var row=GridOf(48,0,145,-1);var icon=Portrait(mod);icon.Height=icon.Width=34;icon.HorizontalAlignment=HorizontalAlignment.Left;At(row,0,icon);
    var body=new StackPanel();body.Children.Add(T(Name(mod),14,Light,true));var label=T(mod.Location,12,Muted,false,Mono);label.ToolTip=mod.Location;body.Children.Add(label);At(row,1,Gap(body,0,0,12));
    var size=T(Fs.Size(mod.Bytes),13,Light,true,Mono);size.TextAlignment=TextAlignment.Right;At(row,2,Gap(size,0,0,18));At(row,3,Tip("\uE838","打开文件夹",()=>OpenMod(mod)));
    list.Children.Add(Box(row,i++%2==0?Dark:Surface,13,8)); 
   }
   if(i==0)list.Children.Add(Box(T("模组库为空。已在游戏目录中发现的外部安装需先备份并接管。",13,Muted),Ground,14,15,Edge));
  };render();
 }


 void OptionLine(Panel d,string title,string hint,bool value,Action change,bool blocked=false){
  var toggle=Switch(value,change,blocked);toggle.Tag="pref:"+title;var row=H(toggle,Gap(T(title,14,Light,true),12));
  d.Children.Add(Gap(row,0,4));d.Children.Add(Gap(Para(hint,Muted,13),0,5,0,9));
 }
 void Settings(StackPanel d){
  Section(d,"界面",0);
  OptionLine(d,"显示操作提示","在列表下方显示快捷键与鼠标操作提示。",prefs.Hints,()=>{prefs.Hints=!prefs.Hints;SavePrefs();Show(5);});
  Section(d,"MOD 管理",9);
  OptionLine(d,"展开罪人分类","在部署页左侧显示十二位罪人，分类可随时折叠。",!prefs.Collapsed,()=>{prefs.Collapsed=!prefs.Collapsed;SavePrefs();Show(5);});
  var profiles=GridOf(0,-1);At(profiles,0,T("当前方案    "+m.Db.Selected,14,Light,true));
  At(profiles,1,H(SmallAction("新建",()=>NewProfile(false)),Gap(SmallAction("复制当前方案",()=>NewProfile(true)),8),Gap(SmallAction("删除当前方案",DeleteProfile),8)));
  d.Children.Add(Gap(profiles,0,3,0,9));
  Section(d,"游戏与路径",9);
  bool? state=null;try{if(scan.GameReady)state=m.ConsoleStatus();}catch(Exception e){d.Children.Add(Para(e.Message,Gold));}
  OptionLine(d,"BepInEx 控制台黑窗",(state==null?"当前未配置。":"")+"改动前自动备份。只设置窗口是否显示，保留磁盘日志。下次启动生效。",state==true,()=>{
   int action=Ask("控制台窗口","修改前会自动备份配置，下次启动游戏生效。","关闭黑窗","开启黑窗");
   if(action>=0)Work("正在备份并更新…",()=>{m.ConsoleSwitch(action==1);return "控制台配置已保存";});
  },!scan.GameReady||!scan.Bep||scan.Running);
  foreach(bool game in new[]{true,false}){
   string path=game?m.Game:m.Cache;
   var r=GridOf(115,0,-1);At(r,0,T(game?"游戏目录":"Unity 缓存",14,Light,true));At(r,1,Gap(OneLine(path==""?"未指定":path,Muted),0,0,12));
   At(r,2,SmallAction("选择目录",()=>PathChoice(game,false)));d.Children.Add(Gap(r,0,7));
  }
  var link=Btn("管理存储位置与模组库","\uE8A7",()=>Show(3),false,true);link.HorizontalAlignment=HorizontalAlignment.Left;link.Foreground=B(Blue);d.Children.Add(Gap(link,0,7));
 }
 static int Level(string s){
  if(s.StartsWith("CONFLICT: FORM hook GetAttributeTypeFrameColor")||s.StartsWith("FORM STOP: hook transaction rejected; existing frame hooks retained"))return 1;
  if(Regex.IsMatch(s,@"(?i)DOTWEEN\s*►.*(?:SAFE MODE|Tween startup failed|Target or field is missing/null)"))return 2;
  if(Manager.HasException(s)||Regex.IsMatch(s,@"(?i)^(?:CONFLICT|(?:[\w -]+ )?(?:STOP|ERROR|FAILED))\b|managed_errors=[1-9]|\[(Error|Fatal)|Crash!!!|\bREJECT\b|denied|SAFE MODE"))return 0;
  if(Regex.IsMatch(s,@"(?i)\[Warn|\bwarning\b|\bwarn\b"))return 1;
  return 2;
 }
 string[] sources={"LogOutput.log","joint_boot.log","Player.log","LimbusVisualHost.log"};
 string LogPath(int i){
  if(i==2)return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@"AppData\LocalLow\ProjectMoon\LimbusCompany\Player.log");
  if(String.IsNullOrWhiteSpace(m.Game))return "";
  return m.GP(i==3?"LimbusVisualHost.log":i==1?"LvbGuest/joint_boot.log":"BepInEx/LogOutput.log");
 }
 void OpenLog(int i){
  if(i<0)i=Ask("打开原始日志","原始文件未脱敏，分享前请检查个人信息。",sources);
  if(i<0||i>=sources.Length)return;
  Guard(()=>{string path=LogPath(i);Fs.Need(File.Exists(path),"未找到该日志。");Fs.Safe(path);Process.Start(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+path+"\"");});
 }
 void Diagnostics(StackPanel d,bool settings){
  if(!settings){
   d.Children.Add(Trio(Tile("启动错误",scan.BepNote!=""&&scan.Errors==0?"—":scan.Errors.ToString(),scan.BepNote!=""?"未验证启动":"LogOutput.log",scan.Errors>0?Bad:scan.BepNote!=""?Gold:Blue),Tile("启动警告",scan.BepNote!=""&&scan.Warnings==0?"—":scan.Warnings.ToString(),"近期日志",scan.BepNote!=""||scan.Warnings>0?Gold:Blue),Tile("异常记录",scan.Exceptions.ToString(),"近期日志",scan.Exceptions==0?Blue:Bad)));
   HealthCards(d);
   foreach(var v in scan.Issues.Concat(scan.Alerts).Where(v=>v!=scan.BepNote))d.Children.Add(Para(v,Gold));
  }else{
   var r=GridOf(0,-1);At(r,0,T("诊断与支持",17,Light,true));At(r,1,SmallAction("导出求助包（隐藏隐私）",Diag));d.Children.Add(r);
  }
  LogViewer(d,settings,false);
  if(settings){
   d.Children.Add(Gap(Line(),0,16,0,13));var brand=GridOf(0,-1);At(brand,0,T("关于   /   Limbus Mod Manager",16,Light,true));At(brand,1,T("v0.3.1  C-Edition",14,Blue,true,Mono));d.Children.Add(brand);
   var credit=GridOf(0,-1);
   At(credit,0,T("联合创作｜"+Credit,14,Light));
   At(credit,1,SmallAction("使用许可",LicenseInfo));
   d.Children.Add(Gap(credit,0,7,0,9));
  }
 }
 void LogViewer(StackPanel d,bool settings,bool loaderOnly){
  if(loaderOnly&&logSource==2)logSource=0;
  d.Children.Add(Gap(Para("下方按来源筛选最近的脱敏摘要，计数仅包含匹配的行。打开原始文件时请留意隐私。",Muted,13),0,2,0,12));
  var field=logSearch=new TextBox{Text=logQuery,Background=Brushes.Transparent,FontSize=13,BorderThickness=new Thickness(0),Padding=Pad(3,0),Height=31};
  var filterRow=GridOf(-1,0);var levelRow=GridOf(0,-1);
  var box=new RichTextBox{IsReadOnly=true,Background=B(Ground),Foreground=B(Light),FontFamily=new FontFamily(Mono),FontSize=13,Padding=new Thickness(7),BorderBrush=B(Edge),BorderThickness=new Thickness(1),
    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Height=settings?(low?177:Math.Max(216,Math.Min(382,LayoutHeight-525))):Math.Max(159,LayoutHeight-573),ContextMenu=Context()};
  box.Document.PagePadding=new Thickness(6);box.Document.LineHeight=20;
  string text="";
  var copy=SmallAction("复制显示的内容",()=>Guard(()=>Clipboard.SetText(text)));
  var open=SmallAction("打开文件",()=>OpenLog(logSource));
  var levels=H();At(levelRow,0,levels);At(levelRow,1,H(copy,Gap(open,8)));
  Add(box.ContextMenu,"复制所选",()=>box.Copy());Add(box.ContextMenu,"复制显示的内容",()=>Guard(()=>{if(text!="")Clipboard.SetText(text);}));
  var tally=T("",12,Muted,false,Mono);
  var data=scan.Logs.SelectMany((s,i)=>Regex.Replace(s,@"</?(?:b|i|u|size|color)(?:=[^<>\r\n]{1,48})?>","",RegexOptions.IgnoreCase).Split('\n').Where(l=>!String.IsNullOrWhiteSpace(l)).Select(l=>new{log=i,line=l,level=i==3?Manager.NativeLogLevel(scan,l,Level(l)):Level(l)})).Where(l=>!loaderOnly||l.log!=2).ToArray();
  Action render=null;render=()=>{
   var terms=Terms(logQuery);var scoped=data.Where(l=>(logSource<0||l.log==logSource)&&terms.All(w=>l.line.IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
   levels.Children.Clear();
   foreach(int j in new[]{0,1,2,-1}){
    int count=scoped.Count(l=>j<0||l.level==j);bool on=logLevel==j;
    string title=(j<0?"全部":new[]{"错误","警告","信息"}[j])+"  "+count;
    var b=ButtonOf(T(title,13,on?Ink:Light,true),()=>{logLevel=j;render();});b.Height=32;b.Width=89;
    b.Style=(Style)win.FindResource("TabBtn");b.Tag="level:"+j;b.Background=B(on?Gold:Edge);levels.Children.Add(Gap(b,0,0,6));
   }
   var show=scoped.Where(l=>logLevel<0||l.level==logLevel).ToList();
   box.Document.Blocks.Clear();
   var para=new System.Windows.Documents.Paragraph{Margin=new Thickness(0)};
   var sb=new System.Text.StringBuilder();
   foreach(var l in show){
    string category=new[]{"错误","警告","信息"}[l.level];string src=logSource<0?new[]{ "BEP","LVB","PM ","LVH"}[l.log]+"  ":"";
    if(sb.Length>0)para.Inlines.Add(new System.Windows.Documents.LineBreak());
    var tone=l.level==0?Bad:l.level==1?Gold:Blue;
    para.Inlines.Add(new System.Windows.Documents.Run(src+category+"  "){Foreground=B(tone),FontWeight=FontWeights.Bold});
    para.Inlines.Add(new System.Windows.Documents.Run(l.line){Foreground=B(l.level==2?"#CFD4DC":tone)});
    sb.AppendLine(src+category+"  "+l.line);
   }
   text=sb.ToString();copy.IsEnabled=show.Any();
   if(!show.Any())para.Inlines.Add(new System.Windows.Documents.Run("没有符合条件的日志记录。"){Foreground=B(Muted)});
   box.Document.Blocks.Add(para);box.ScrollToHome();tally.Text="显示 "+show.Count+" 行   /   已读取 "+data.Length+" 行";
  };
  var tabLabels=new List<string>{"全部","BepInEx"};var tabIds=new List<int>{-1,0};
  if(scan.Guest||File.Exists(LogPath(1))){tabLabels.Add("Guest");tabIds.Add(1);}
  if(!loaderOnly){tabLabels.Add("Unity");tabIds.Add(2);}
  tabLabels.Add("原版 LVH");tabIds.Add(3);
  int selIdx=tabIds.IndexOf(logSource);if(selIdx<0){selIdx=0;logSource=-1;}
  At(filterRow,0,Segments(tabLabels.ToArray(),selIdx,k=>{logSource=tabIds[k];Show(tab);},78));
  At(filterRow,1,Gap(Box(FindBar(field,"搜索日志    Ctrl + F",q=>{logQuery=q;render();}),Ground,10,1,Edge),12));
  d.Children.Add(filterRow);d.Children.Add(Gap(levelRow,0,11,0,11));d.Children.Add(box);d.Children.Add(Gap(tally,0,6));render();
 }
}

