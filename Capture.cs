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

 readonly Dictionary<string,object> layouts=new Dictionary<string,object>();
 void LayoutNow(){
  win.UpdateLayout();
  var pulse=new DispatcherFrame();win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>pulse.Continue=false));Dispatcher.PushFrame(pulse);win.UpdateLayout();
 }
 void SizeTo(int w,int h){win.Width=w;win.Height=h;LayoutNow();Show(tab);LayoutNow();}
 void Shot(string name){
  LayoutNow();
  var els=Descend(win).OfType<FrameworkElement>().Where(el=>el.IsVisible).ToList();
  bool credit=els.OfType<TextBlock>().Any(z=>z.Text.Contains(Credit));
  layouts[name]=new{win.ActualWidth,win.ActualHeight,selected,view,credit,open=expanded.ToArray(),picked=chosen.Count,modal=PopupOpen,
   options=els.Select(el=>el.Tag as string).Where(t=>t!=null&&(t=="preview"||t=="checked"||t=="unchecked"||t.StartsWith("component:"))).ToList(),
   blocks=rules.Count(v=>v.Blocks),scroll=els.OfType<ScrollViewer>().Where(s=>s.ViewportHeight>0).Select(s=>new{s.VerticalOffset,s.ScrollableHeight,s.ScrollableWidth}).ToList()};
  SaveSurface(name,win);
 }
 void Hit(DependencyObject root,string key){
  LayoutNow();var b=Descend(root).OfType<Button>().First(x=>Equals(x.Tag,key));if(!b.IsEnabled)throw new Exception("Disabled "+key);
  b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));LayoutNow();
 }
 void Capture(object sender,EventArgs e){
  win.ContentRendered-=Capture;
  win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
   try{RunCapture();}catch(Exception ex){File.WriteAllText("build/ui-error.txt",ex.ToString());Environment.Exit(5);}
   finally{win.Close();}
  }));
 }
 void CaptureOriginal(){
  LayoutNow();
  var source=Mods().First(x=>x.IsDirect&&x.Options.Any(o=>o.Id=="lvh-pinky_s3"));
  SelectRow(source,ModifierKeys.None);
  Hit(rows,"expand:"+source.Id);
  Shot("build/OriginalComponents");
  Fs.Need(Descend(rows).OfType<Button>().Any(b=>Equals(b.Tag,"component:lvh-form")),"原版组件未展开");
  Hit(rows,"component:lvh-form");
  Fs.Need(rules.Any(r=>r.Blocks&&r.Reason.Contains("SkillFormSwitch")),"组件开关未触发版本冲突");
  Hit(rows,"component:lvh-form");
  loaderSub=0;Show(2);Shot("build/OriginalLoaders");
  Fs.Need(loaderImpacts.Any(i=>i.Key=="original"&&scan.OriginalLoaded&&(i.State=="assist"||i.State=="active")&&i.PlannedUsers.Count==3),"原版宿主回执未显示");
  loaderSub=2;logSource=3;Show(2);Shot("build/OriginalLog");
  SizeTo(1080,700);Shot("build/OriginalLogNarrow");
  Fs.Need(Descend(page).OfType<RichTextBox>().Any(b=>new System.Windows.Documents.TextRange(b.Document.ContentStart,b.Document.ContentEnd).Text.Contains("PLUGIN READY pinky_s3")),"缺少原版日志筛选结果");
 }
 void CaptureManaged(){
  LayoutNow();var mod=Mods().Single(x=>x.Folder=="CertainSinclair");
  SelectRow(mod,ModifierKeys.None);Hit(rows,"expand:"+mod.Id);Shot("build/ManagedComponents");
  Fs.Need(mod.Options.Count==7&&Descend(rows).OfType<Button>().Count(b=>Convert.ToString(b.Tag).StartsWith("component:"))==7,"组件数错误");
  var opt=mod.Options.First(o=>o.Auto);
  Hit(rows,"component:"+opt.Id);
  Fs.Need(Manager.ActiveGuids(mod,m.Db.Current).Count()==6&&rules.All(d=>!d.Blocks),"插件选择未生效");
  SizeTo(1080,700);Shot("build/ManagedNarrow");
  Hit(rows,"component:"+opt.Id);
  Fs.Need(Manager.ActiveGuids(mod,m.Db.Current).Count()==7,"恢复失败");
 }
 void CaptureCommunity(){
  LayoutNow();
  var lei=Mods().Single(x=>x.Options.Any(t=>t.Id=="lvh-lh10512_fx"));
  SelectRow(lei,ModifierKeys.None);Hit(rows,"expand:"+lei.Id);
  Shot("build/CommunityLei");
  Hit(rows,"component:lvh-lh10512_vo");
  Fs.Need(!Manager.On(m.Db.Current,lei,"lvh-leiheng_audio_trace")&&Manager.On(m.Db.Current,lei,"lvh-lh10512_fx"),"专属名未联动");
  Hit(rows,"component:lvh-voice_hold");
  Hit(rows,"expand:"+lei.Id);
  var k=Mods().Single(x=>x.Options.Any(o=>o.Group=="零协会汉化"));
  SelectRow(k,ModifierKeys.None);Hit(rows,"expand:"+k.Id);
  Shot("build/CommunityK15");
  var opt=k.Options.First(o=>o.Group=="零协会汉化");
  Fs.Need(Manager.On(m.Db.Current,k,opt.Id),"文字替换应默认开启");
  Hit(rows,"component:"+opt.Id);Fs.Need(!Manager.On(m.Db.Current,k,opt.Id),"文字替换关闭未生效");
  Hit(rows,"component:"+opt.Id);Fs.Need(Manager.On(m.Db.Current,k,opt.Id),"文字替换恢复开启未生效");
 }
 void CaptureQuick(){
  LayoutNow();
  Fs.Need(Math.Abs(win.Width-1360)<1&&Math.Abs(win.Height-860)<1,"默认窗口大小异常");
  var item=Mods().First(z=>!z.Locked);SelectRow(item,ModifierKeys.None);Shot("build/QuickHome");
  Hit(right,"info:"+item.Id);Fs.Need(expandedInfo==item.Id,"无法展开技术信息");Hit(right,"info:"+item.Id);
  captureName="build/QuickMenu";Menu(item);
  Fs.Need(((Button)counts["外部安装"].Tag).Visibility==Visibility.Collapsed,"空的外部安装仍显示");
  var p=new Plan();
  Fs.Need(LaunchPrompt(p,0,false,m.Game)==1&&ConfirmCache(p),"普通启动或部署弹窗");
  Freeze(true);ProgressText("正在部署…");LayoutNow();
  Fs.Need(Mouse.OverrideCursor==null&&!page.IsEnabled&&!footer.IsEnabled&&win.IsEnabled,"忙碌状态或鼠标错误");
  Freeze(false);Bar();
  Fs.Need(page.IsEnabled&&footer.IsEnabled&&Mouse.OverrideCursor==null,"操作后未恢复");
  p.Changes.Add(new Step());
  Fs.Need(ConfirmCache(p),"普通部署弹窗");
  captureName="build/QuickLaunch";LaunchPrompt(p,2,true,m.Game);
  p.CacheDifferences.Add(new CacheDifference{Target="cache/"+new string('a',32)+"/"+new string('b',32)+"/__data",
   Component="角色外观",Expected=new string('b',64),Actual=new string('a',64),Bytes=2918275});
  captureName="build/QuickCache";ConfirmCache(p);
  captureName="build/QuickCacheExpanded";ConfirmCache(p);
  captureName="build/QuickLaunchCache";LaunchPrompt(p,2,true,m.Game);
  p.Conflicts.Add("缺少加载器");
  captureName="build/QuickLaunchBlocked";LaunchPrompt(p,2,true,m.Game);
  p.Decisions.Add(new Decision{State="硬冲突"});
  captureName="build/QuickLaunchConflict";LaunchPrompt(p,2,true,m.Game);
  var mod=new Mod{Name="小指辛克莱",Kind="原版 LVH",Origin=@"Mods\小指辛克莱.zip",Version="2.0",Fingerprint=new string('a',64)};
  mod.Parts.Add(new Part{Target="VisualPlugins/pinky_s3.dll",Hash=new string('d',64)});
  captureName="build/QuickTrust";ConfirmNative(mod,true);
  captureName="build/QuickTrustExpanded";ConfirmNative(mod,true);
  var next=new Mod{Name=mod.Name,Version="3.0",Origin=@"Mods\小指辛克莱 v3.zip"};
  captureName="build/QuickUpdate";ReplacementChoice(mod,next);
  captureName="build/QuickUpdateExpanded";ReplacementChoice(mod,next);
  captureName="build/QuickConfirm";Confirm("从当前方案移除？保留库文件，重新启用即可加入。");
  captureName="build/QuickMore";More();
  Fs.Need(captureName==""&&uiChecks.Values.All(x=>x),"交互预览异常");
  SizeTo(1080,700);Shot("build/QuickNarrow");
 }
 void RunCapture(){
  if(Environment.GetCommandLineArgs().Contains("--loader-check")){
   SizeTo(1360,860);loaderSub=0;Show(2);Shot("build/LoaderCheck");
   Show(4);Shot("build/LoaderHealth");return;
  }
  if(Environment.GetCommandLineArgs().Contains("--split-check")){
   SizeTo(1360,860);var mod=Mods().Single(x=>!String.IsNullOrEmpty(x.SoundOrigin));
   SelectRow(mod,ModifierKeys.None);Hit(rows,"expand:"+mod.Id);
   var sound=mod.Options.Single(o=>o.Group=="FMOD 语音");
   var splitSkin=mod.Options.Single(o=>o.Group=="Unity 皮肤");
   Shot("build/SplitComponents");Hit(rows,"component:"+sound.Id);
   Fs.Need(!Manager.On(m.Db.Current,mod,sound.Id)&&Manager.On(m.Db.Current,mod,splitSkin.Id),"语音开关误改皮肤");
   Hit(rows,"component:"+sound.Id);Hit(rows,"component:"+splitSkin.Id);
   Fs.Need(Manager.On(m.Db.Current,mod,sound.Id)&&!Manager.On(m.Db.Current,mod,splitSkin.Id),"皮肤开关误改语音");
   Shot("build/SplitSoundOnly");return;
  }
  if(Environment.GetCommandLineArgs().Contains("--quick-check")){CaptureQuick();return;}
  if(Environment.GetCommandLineArgs().Contains("--merge-check")){
   LayoutNow();SizeTo(1120,735);
   var choice=rules.FirstOrDefault(d=>d.Parent!=""&&d.Blocks);
   var share=rules.FirstOrDefault(d=>d.State=="整库共用"&&d.Slot.EndsWith(".assets.bank"));
   Fs.Need(choice!=null||share!=null,"缺少合并样例");
   clashSlot=(choice??share).Slot;Show(1);LayoutNow();
   Shot("build/"+(choice==null?"SharedVoice":"TextChoice"));
   if(choice!=null){
    var b=Descend(right).OfType<Button>().First(z=>z.IsEnabled);
    b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));LayoutNow();
    Fs.Need(rules.Any(d=>d.Slot==choice.Slot&&d.Resolved)&&!rules.Any(d=>d.Blocks),"逐项选择没有生效");
    Show(1);Shot("build/TextChosen");
   }else{
    var other=Mods().First(z=>share.Ids.Contains(z.Id)&&z.Id!=share.Next);
    Fs.Need(!Pending(other)&&ContentState(other,share.Slot)=="已共用部署","共用回执状态错误");
    FocusMod(other);LayoutNow();Hit(rows,"expand:"+other.Id);Shot("build/SharedComponents");
   }
   return;
  }
  if(Environment.GetCommandLineArgs().Contains("--content-check")){
   LayoutNow();var item=Mods().First(x=>x.IsDirect&&x.Parts.Any(p=>p.Target.EndsWith("/form.plugin"))&&x.Name.Contains("里恩"));
   SelectRow(item,ModifierKeys.None);Fs.Need(Descend(right).OfType<Button>().Any(b=>Equals(b.Tag,"content:"+item.Id)),"缺少语音对照入口");
   var report=m.Content(item);
   string result=ContentWorker("content",item,report.Banks.First(),"");
   var replay=Fs.Json().Deserialize<ContentReport>(result);
   Fs.Need(replay.Banks.Single().Summary==report.Banks.Single().Summary,"子进程未读取同一套语音资料");
   Fs.Need(report.Banks.Count==1&&report.Lines.Count>0,"缺少条目");
   captureName="build/VoiceContent";ShowContent(item,report);
   captureName="build/TextContent";ShowContent(item,report,1);
   captureName="";return;
  }
  if(Environment.GetCommandLineArgs().Contains("--community-check")){CaptureCommunity();return;}
  if(Environment.GetCommandLineArgs().Contains("--managed-check")){CaptureManaged();return;}
  if(Environment.GetCommandLineArgs().Contains("--original-check")){CaptureOriginal();return;}
  LayoutNow();File.WriteAllText("build/ui-error.txt","");
  File.WriteAllText("build/window.json",Fs.Encode(new{window=win.IsVisible,win.ActualWidth,filters=Manager.Sinners.ToDictionary(n=>n,n=>Mods().Where(x=>Manager.HasSinner(x,n)).Select(x=>x.Name).ToList()),unassigned=all.Where(x=>string.IsNullOrEmpty(x.Sinner)).Select(x=>x.Name).ToList()}));
  uiChecks["boot closed"]=expanded.Count==0&&view==1&&Current!=null;
  Shot("Overview");
  var sin=Mods().First(x=>x.Art=="sin");var bari=Mods().First(x=>x.Art=="bari");var purple=Mods().First(x=>x.Art=="tear");
  SelectRow(bari,ModifierKeys.None);Shot("Bari");SelectRow(purple,ModifierKeys.None);Shot("PurpleTear");
  SelectRow(sin,ModifierKeys.None);Zoom(sin);Shot("ExternalDetail");ClosePopup();
  var left=Find<ScrollViewer>("LeftScroll");left.ScrollToBottom();LayoutNow();Shot("LeftRail");uiChecks["independent scroll"]=left.VerticalOffset>0&&libraryScroll.VerticalOffset==0;left.ScrollToTop();LayoutNow();
  captureName="ExternalMenu";Menu(sin);
  captureName="ProfileMenu";Profiles();
  captureName="ProfileDialog";NewProfile(true);
  captureName="PrereqDialog";Prereqs();
  captureName="NoticeDialog";Notice("检查完成","已保留外部安装及未登记的文件。",Blue);
  captureName="LaunchDialog";LaunchPrompt(new Plan(),2,true,m.Game);
  captureName="AskDialog";Ask("备份并接管","将原件及安装记录备份到独立目录，部署前仍可取消。","备份并接管");
  foreach(var kv in new Dictionary<int,string>{{2,"Loaders"},{3,"Storage"},{4,"Diagnostics"},{5,"Settings"}}){Show(kv.Key);Shot(kv.Value);}
  about=true;Show(5);Shot("About");about=false;
  logQuery="LVB";Show(4);Hit(page,"level:2");Shot("LogFilter");logLevel=-1;logQuery="";
  uiChecks["log level parser"]=Level("[Error : Sample]")==0&&Level("[Warning : Sample]")==1&&Level("[Info : Sample]")==2;
  var realScan=scan;scan=new Audit();Show(2);Shot("LoadersMissing");uiChecks["missing game shows loaders"]=Descend(win).OfType<TextBlock>().Any(t=>t.Text=="未找到游戏")&&Descend(page).OfType<TextBlock>().Any(t=>t.Text=="已安装的加载器");scan=realScan;
  Show(0);SizeTo(1280,800);Shot("Home1280");
  SizeTo(1080,700);Shot("Narrow");
  var manifest=Descend(right).OfType<StackPanel>().First(t=>Equals(t.Tag,"manifest")||Equals(t.Tag,"manifest:truncated"));
  uiChecks["two lines at narrow width"]=manifest.Children.OfType<TextBlock>().Count(q=>q.Text!="")==2;
  Show(5);Shot("NarrowSettings");about=true;Show(5);Shot("NarrowAbout");about=false;Show(2);Shot("NarrowLoaders");Show(3);Shot("NarrowStorage");
  SizeTo(1440,900);Show(0);query="__NO_RESULT_000";Show(0);Shot("EmptyState");query="";
  var root=Environment.GetEnvironmentVariable("LMM_SAMPLE");
  if(String.IsNullOrEmpty(root)||!Fs.Under(root,Path.GetFullPath("build")))throw new Exception("Missing sandbox");
  m=new Manager(root);if(File.ReadAllText(m.GP("LimbusCompany.exe"))!="simulation")throw new Exception("Test game only");
  scan=m.Scan();CheckReceipts(m);scan.Running=false;index=new Manager.SlotIndex();rules=Manager.Analyze(scan,m.Db.Current,m.Db.Items,m.Installed,index);logTime="无记录";
  prefs=new Preferences();all=m.Db.Items.Concat(scan.External).OrderBy(x=>x.Art=="sin"?0:x.Art=="bari"?1:x.Art=="tear"?2:x.Name.Contains("咖啡")?3:4).ToList();
  m.Db.Current.Order=all.Select(z=>z.Id).ToList();
  rowPool.Clear();signatures.Clear();previews.Clear();lookup.Clear();chosen.Clear();expanded.Clear();selected=anchor="";filter=tagIn=tagOut=folder=folderFocus="";
  sin=Mods().First(x=>x.Art=="sin");bari=Mods().First(x=>x.Art=="bari");purple=Mods().First(x=>x.Art=="tear");
  var coffee=Mods().First(x=>x.Name.Contains("咖啡"));var train=Mods().First(x=>x.Name.Contains("车厢"));
  coffee.Description="替换登车与收尾音乐。可按需选择两个片段，未选中的片段沿用原有设置。";
  coffee.Tags.Add("原声替换");m.Db.Layout.Labels.AddRange(new[]{"战斗","常用","待测试"});m.Db.Layout.Tags[sin.Id]=new List<string>{"战斗","常用"};
  Show(0);Shot("OrderCollapsed");
  uiChecks["quiet badges"]=((Border)counts["全部"].Parent).Background.ToString()==B(Edge).ToString()&&((Border)counts["冲突"].Parent).Background.ToString()==B(Gold).ToString();
  double y=rowPool[coffee.Id].TranslatePoint(new Point(),rows).Y;
  var untouched=rowPool[train.Id];var probe=rowPool[coffee.Id];
  probe.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=UIElement.PreviewMouseLeftButtonDownEvent});
  probe.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonUpEvent});Shot("OrderSelectedNoExpand");
  uiChecks["selection stays put"]=y==rowPool[coffee.Id].TranslatePoint(new Point(),rows).Y&&Current==coffee&&expanded.Count==0;
  uiChecks["unaffected row retained"]=ReferenceEquals(untouched,rowPool[train.Id]);
  Hit(rows,"expand:"+coffee.Id);Shot("OrderArrowExpanded");
  uiChecks["square option and inline total"]=Descend(rows).OfType<Button>().Any(z=>Equals(z.Tag,"component:call")&&Descend(z).OfType<Border>().Any(b=>b.Width==21&&b.Height==21))&&Descend(rows).OfType<TextBlock>().Any(z=>z.Text.StartsWith("已选 2 项")&&z.Text.Contains("部署 3 个文件"));
  var inspectorScroll=Up<ScrollViewer>(right);inspectorScroll.ScrollToBottom();LayoutNow();Shot("InspectorConflict");
  var coffeeSlot=rules.First(r=>r.State=="可选择"&&r.Ids.Contains(coffee.Id)&&r.Next!=coffee.Id);
  var unchanged=m.Db.Current.Picks.ToDictionary(e=>e.Key,e=>e.Value);
  uiChecks["one card for two conflicts"]=Descend(right).OfType<Border>().Count(b=>Equals(b.Tag,"choice"))==1&&Descend(right).OfType<Border>().Any(b=>Equals(b.Tag,"shared"));
  Hit(right,"priority:"+coffee.Id+":"+coffeeSlot.Slot);Shot("InspectorOverride");
  uiChecks["priority for resource slot"]=m.Db.Current.Picks[coffeeSlot.Slot.ToLowerInvariant()]==coffee.Id&&unchanged.Count(e=>m.Db.Current.Picks[e.Key]!=e.Value)==1;
  StepBack(false);LayoutNow();
  inspectorScroll.ScrollToTop();LayoutNow();
  uiChecks["arrow opens independently"]=expanded.SetEquals(new[]{coffee.Id});
  SelectRow(train,ModifierKeys.None);uiChecks["selection independent of disclosure"]=expanded.SetEquals(new[]{coffee.Id});
  Hit(rows,"expand:"+coffee.Id);Hit(rows,"expand:"+train.Id);Shot("OrderNoOptionsExpanded");
  uiChecks["no options hint"]=Descend(rows).OfType<TextBlock>().Any(t=>t.Text.Contains("此模组没有可选内容"));
  Hit(rows,"expand:"+train.Id);uiChecks["arrow closes"]=expanded.Count==0;
  SelectRow(coffee,ModifierKeys.None);Zoom(coffee);Shot("DetailConflict");
  uiChecks["card names conflict"]=Descend(Find<Grid>("Modal")).OfType<TextBlock>().Any(t=>t.Text.Contains("冲突")&&t.Text.Contains("车厢"));
  PopupNext(1);uiChecks["popup next"]=popupId==train.Id;PopupNext(-1);uiChecks["popup prev"]=popupId==coffee.Id;ClosePopup();
  SelectRow(sin,ModifierKeys.None);Zoom(sin);Shot("DetailWindow");
  int initialCount=FilesOf(sin,m.Db.Current);long bytes=Amount(sin,m.Db.Current);
  Hit(Find<Grid>("Modal"),"component:voice");Shot("DetailReduced");
  uiChecks["component count and bytes fall"]=FilesOf(sin,m.Db.Current)<initialCount&&Amount(sin,m.Db.Current)<bytes;
  StepBack(false);uiChecks["undo"]=FilesOf(sin,m.Db.Current)==initialCount;StepBack(true);uiChecks["redo"]=Amount(sin,m.Db.Current)<bytes;StepBack(false);ClosePopup();
  captureName="ContextMenu";Menu(sin);
  captureName="ProfileDiff";SwitchProfile(m.Db.Profiles.First(z=>z.Name!=m.Db.Selected));
  captureName="AdoptionDialog";AdoptionPrompt(sin);
  captureName="GroupDialog";GroupDialog(new List<Mod>{sin});
  captureName="ImportDialog";ReplacementChoice(coffee,new Mod{Name=coffee.Name,Version="3.0"});
  captureName="ConsoleDialog";Ask("控制台窗口","将先备份 BepInEx.cfg，再原子更新控制台开关。下次启动游戏生效。","关闭黑窗","开启黑窗");
  captureName="TechDialog";Info(Name(sin),sin.Parts.Select(f=>f.Target));
  SelectRow(purple,ModifierKeys.Shift);Shot("MultiSelect");uiChecks["shift visual order"]=chosen.SetEquals(new[]{sin.Id,bari.Id,purple.Id});
  captureName="BatchMenu";Menu(purple);
  SelectRow(sin,ModifierKeys.None);View(0);Shot("Groups");
  SelectFolder("角色外观/良秀");Shot("Folder");captureName="FolderMenu";FolderMenu(folder);
  SelectRow(bari,ModifierKeys.None);SelectRow(purple,ModifierKeys.Shift);uiChecks["shift confined to siblings"]=chosen.SetEquals(new[]{bari.Id,purple.Id});
  View(1);SelectRow(sin,ModifierKeys.None);
  var picks=Fs.Encode(m.Db.Current.Picks);var path=train.Location;
  Reorder(new List<Mod>{train},sin,false);
  uiChecks["reorder without override"]=Mods().First()==train&&Fs.Encode(m.Db.Current.Picks)==picks;
  Shot("Reordered");StepBack(false);
  CancelDrag();uiChecks["drag layer clean"]=Find<Canvas>("DragLayer").Children.Count==0;
  MoveItems(new List<Mod>{train},"声音/战斗/替换");
  uiChecks["virtual move"]=GroupOf(train)=="声音/战斗/替换"&&train.Location==path;StepBack(false);
  tagIn="常用";uiChecks["tag include"]=TagMatch(sin)&&!TagMatch(train);tagOut="战斗";uiChecks["tag exclude"]=!TagMatch(sin);tagIn=tagOut="";
  var outsider=Mods().First(z=>z.Locked);
  Flip(new[]{train,outsider},false);uiChecks["batch lock"]=outsider.Active&&!train.Active;StepBack(false);
  var oldLocation=outsider.Location;MoveItems(new List<Mod>{outsider},"外观/只读");uiChecks["external virtual group"]=outsider.Location==oldLocation&&GroupOf(outsider)=="外观/只读";StepBack(false);
  SelectRow(sin,ModifierKeys.None);Shot("Inspector");uiChecks["deployment offline glow"]=Descend(footer).OfType<Button>().Any(z=>z.IsEnabled&&z.Effect is System.Windows.Media.Effects.DropShadowEffect);
  var receipt=m.Installed.Files.First(r=>r.Id==sin.Id);
  uiChecks["verified live receipt"]=StateLine(sin).StartsWith("已部署");
  drifted.Add(receipt.Target);uiChecks["receipt drift visible"]=StateLine(sin).StartsWith("文件已变化");drifted.Remove(receipt.Target);
  var factScroll=Up<ScrollViewer>(right);factScroll.ScrollToBottom();LayoutNow();Shot("InspectorFacts");factScroll.ScrollToTop();LayoutNow();
  captureName="FilterMenu";SelectFilter(false);captureName="TagMenu";SelectFilter(true);
  var duo=Mods().Where(z=>z.Name.Contains("声道")).ToList();Flip(duo,true);
  SelectRow(duo[0],ModifierKeys.None);LayoutNow();Up<ScrollViewer>(right).ScrollToBottom();Shot("InspectorHard");
  var controls=Descend(right).OfType<Button>().Select(z=>z.Tag as string??"").ToArray();
  uiChecks["hard conflict disables only"]=controls.Any(t=>t.StartsWith("disable:"))&&!controls.Any(t=>t.StartsWith("priority:"));
  StepBack(false);
  var skin=Mods().First(z=>z.Name.Contains("朱红"));SelectRow(skin,ModifierKeys.None);LayoutNow();Up<ScrollViewer>(right).ScrollToBottom();Shot("InspectorCache");
  SelectRow(train,ModifierKeys.None);SelectRow(outsider,ModifierKeys.Control);Shot("MixedSelection");
  SelectRow(sin,ModifierKeys.None);Show(6);Shot("Tags");Show(3);Shot("StorageSandbox");sortNames=true;Show(3);LayoutNow();Descend(page).OfType<ScrollViewer>().First().ScrollToBottom();Shot("StorageByName");sortNames=false;
  Show(1);Shot("Conflicts");conflictFilter=1;Show(1);Shot("Unresolved");conflictFilter=2;Show(1);Shot("Resolved");conflictFilter=0;
  captureName="DeployPreview";ReviewPlan(m.Preview(false),false);
  captureName="RestorePreview";ReviewPlan(m.Preview(true),false);
  Show(0);Find<Border>("DragPanel").Visibility=Visibility.Visible;Shot("Drag");Find<Border>("DragPanel").Visibility=Visibility.Collapsed;
  captureName="MoreMenu";More();captureName="DangerDialog";Ask("删除磁盘文件","将移至回收站。只允许删除管理器创建且所有方案均已停用、未部署的独立目录。","删除并移至回收站");
  SizeTo(1080,700);Shot("ManagedNarrow");Zoom(sin);Shot("NarrowDetail");ClosePopup();
  clashSlot="";Show(1);Shot("NarrowConflicts");Show(0);LayoutNow();
  libraryScroll.ScrollToVerticalOffset(70);LayoutNow();var offset=libraryScroll.VerticalOffset;SelectRow(purple,ModifierKeys.None);LayoutNow();
  layouts["offset"]=new{offset,now=libraryScroll.VerticalOffset,room=libraryScroll.ScrollableHeight};uiChecks["scroll retained"]=offset>0&&Math.Abs(libraryScroll.VerticalOffset-offset)<1;
  View(0);Shot("NarrowGroups");
  layouts["checks"]=uiChecks;File.WriteAllText("build/layout.json",Fs.Encode(layouts));
 }
}
