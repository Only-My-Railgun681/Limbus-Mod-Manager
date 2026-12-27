using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lmm;

partial class Desktop {
 // A roomy decision surface with one row of actions. Evidence stays inside the window.
 static int DecisionWidth {get{return Math.Min(700,(int)SystemParameters.WorkArea.Width-32);}}
 static int DecisionHeight(double content){
  return Math.Min((int)SystemParameters.WorkArea.Height-32,Math.Min(650,Math.Max(258,(int)Math.Ceiling(content)+112)));
 }
 static Button DecisionButton(Button b,bool primary){
  b.Height=46;b.MinWidth=primary?162:120;b.Padding=Pad(20,0);
  var panel=b.Content as Panel;
  if(panel!=null)foreach(var t in panel.Children.OfType<TextBlock>())t.FontSize=16;
  return b;
 }
 int QuickAsk(string heading,string summary,string detail,string primary,string other=null,string cancel="取消",bool defaultPrimary=false){
  int width=DecisionWidth,answer=-1;Window dialog=null;
  var panel=new DockPanel{Resources=win.Resources};
  var footerRow=GridOf(0,-1);var actions=H();At(footerRow,1,actions);
  Func<string,int,Button> action=(title,code)=>{
   var b=DecisionButton(Btn(title,"",()=>{answer=code;dialog.Close();},code==0),code==0);
   b.IsDefault=code==(defaultPrimary||cancel==null?0:-1);return b;
  };
  if(!String.IsNullOrEmpty(cancel))actions.Children.Add(Gap(action(cancel,-1),0,0,12));
  if(!String.IsNullOrEmpty(other))actions.Children.Add(Gap(action(other,1),0,0,12));
  actions.Children.Add(action(primary,0));
  DockPanel.SetDock(footerRow,Dock.Bottom);panel.Children.Add(Gap(footerRow,0,24));
  var body=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  var scroller=Scroll(body);scroller.VerticalContentAlignment=VerticalAlignment.Center;panel.Children.Add(scroller);
  var message=Para(summary,Light,17);message.TextTrimming=TextTrimming.None;
  body.Children.Add(Gap(message,0,0));
  Action fit=()=>{
   body.Measure(new Size(width-62,double.PositiveInfinity));
   int h=DecisionHeight(body.DesiredSize.Height+78);
   if(dialog==null){dialog=Dialog(heading,width,h,panel,true);return;}
   double old=dialog.Height;dialog.Height=h;
   if(dialog.IsVisible){
    var work=SystemParameters.WorkArea;
    if(dialog.Top>=work.Top&&dialog.Top<work.Bottom)
     dialog.Top=Math.Max(work.Top,Math.Min(work.Bottom-h,dialog.Top+(old-h)/2));
   }
  };
  Action toggle=null;
  if(!String.IsNullOrWhiteSpace(detail)){
   var arrow=Glyph("\uE76C",Blue,13);
   var label=T("查看详情",15,Blue,true);
   var data=new TextBox{Text=detail,IsReadOnly=true,IsReadOnlyCaretVisible=true,TextWrapping=TextWrapping.Wrap,
    Background=B(Surface),BorderBrush=B(Edge),Foreground=B(Light),FontFamily=new FontFamily("Consolas, Microsoft YaHei UI"),FontSize=14,
    Padding=Pad(14,12),MaxHeight=264,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Visibility=Visibility.Collapsed};
   Button link=null;
   toggle=()=>{
    bool open=data.Visibility!=Visibility.Visible;
    data.Visibility=open?Visibility.Visible:Visibility.Collapsed;
    label.Text=open?"收起详情":"查看详情";arrow.Text=open?"\uE70D":"\uE76C";
    System.Windows.Automation.AutomationProperties.SetName(link,label.Text);fit();
   };
   link=ButtonOf(H(arrow,Gap(label,8)),toggle);
   link.Style=(Style)win.FindResource("PlainBtn");link.HorizontalAlignment=HorizontalAlignment.Left;
   link.Padding=Pad(0,4);link.Tag="quick-details";link.Height=42;
   System.Windows.Automation.AutomationProperties.SetName(link,label.Text);
   if(width<610&&other!=null)body.Children.Add(Gap(link,0,8));else At(footerRow,0,link);
   body.Children.Add(Gap(data,0,16));
  }
  fit();
  if(preview&&captureName.EndsWith("Expanded")&&toggle!=null)toggle();
  Present(dialog);
  return answer;
 }
 static string ShortName(string name){
  string s=(name??"").Replace('\n',' ').Replace('\r',' ').Trim();
  return s.Length>24?s.Substring(0,22)+"…":s;
 }
 static string CacheSummary(Plan p){
  if(p.CacheDifferences.Any(v=>v.LocalCache))return "有 "+p.CacheDifferences.Count+" 个皮肤文件需确认，其中有皮肤未附还原文件。";
  return "有 "+p.CacheDifferences.Count+(p.CacheDifferences.Any(v=>v.Unregistered)?" 个皮肤文件的版本需要核对。":" 个本地皮肤文件和模组提供的原版不同。");
 }
 static string CacheDetails(Plan p){
  return String.Join("\n\n",p.CacheDifferences.Select(v=>v.Component+"   ·   "+Fs.Size(v.Bytes)+"\n"+v.Target+
   "\n本机 SHA-256   "+v.Actual+(v.LocalCache?"\n未附还原文件 · "+(v.AlreadyBacked?"沿用首次部署前的备份":"备份本机文件"):"\n参考 SHA-256   "+v.Expected+(v.Unregistered?"（仅包内参考）":""))));
 }
 bool ConfirmCache(Plan p){
  return p.CacheDifferences.Count==0||QuickAsk("备份后部署？",
   CacheSummary(p)+"\n游戏更新或其他修改可能影响皮肤兼容性。\n撤回时会恢复首次部署前备份的本机文件。",
   CacheDetails(p),"备份并部署")==0;
 }
 static string TextSummary(Plan p){
  int remerge=p.TextDifferences.Count(v=>v.Mode=="remerge");
  int release=p.TextDifferences.Count-remerge;
  if(remerge>0&&release>0)return "有 "+p.TextDifferences.Count+" 个汉化表已被外部更新或还原（"+remerge+" 个将备份并重新合并，"+release+" 个将解除托管并保留现状）。";
  if(remerge>0)return "有 "+remerge+" 个汉化表已被外部更新或还原（如浮士德或零协会更新器）。\n将先备份当前本机汉化，再按当前汉化基线重新合并。";
  return "有 "+release+" 个汉化表已被外部更新或还原。\n将解除托管并保留当前本机汉化文件，不覆盖外部更新。";
 }
 static string TextDetails(Plan p){
  return String.Join("\n\n",p.TextDifferences.Select(v=>v.Target+
   "\n操作："+(v.Mode=="remerge"?"以当前汉化重新合并并备份":"解除托管并保留当前文件")+
   "\n状态："+(v.Restored?"已还原为上次原版基线":"已更新为新版汉化")+
   "\n本机 SHA-256   "+v.Actual+
   "\n上次部署 SHA-256   "+v.PreviousDeployed));
 }
 bool ConfirmText(Plan p){
  if(p.TextDifferences.Count==0)return true;
  bool anyRemerge=p.TextDifferences.Any(v=>v.Mode=="remerge");
  return QuickAsk(anyRemerge?"按新汉化重新合并？":"保留当前汉化并继续？",
   TextSummary(p)+"\n撤回时会恢复本次备份的本机汉化文件。",
   TextDetails(p),anyRemerge?"备份并重新合并":"确认并继续")==0;
 }
 // 0 deploy, 1 launch the installed files, -1 cancel. Diagnostic history stays on its own page.
 int LaunchPrompt(Plan p,int logical,bool dirty,string steamDir){
  bool clash=p.Conflicts.Any(),cache=!clash&&p.CacheDifferences.Any(),text=!clash&&p.TextDifferences.Any();
  bool pending=clash||cache||text||dirty||p.Changes.Any();
  bool different=!String.IsNullOrEmpty(steamDir)&&!Fs.Eq.Equals(m.Game,StorageRoot.Resolve(steamDir,"Steam 游戏目录"));
  if(!pending&&!different)return 1;
  bool canResolve=clash&&p.Decisions.Any(d=>d.Blocks);
  string primary=clash?(canResolve?"查看冲突":"仅启动"):pending?"部署并启动":"继续启动";
  string question=clash?(canResolve?"有冲突未解决，要先处理吗？":"当前方案无法部署。要按上次部署的状态启动吗？"):
   cache&&text?CacheSummary(p)+"\n"+TextSummary(p)+"\n要备份并继续部署启动吗？":
   cache?CacheSummary(p)+"\n要保留原件备份，部署并启动吗？":
   text?TextSummary(p)+"\n要按此处理并部署启动吗？":
   logical>0?"还有 "+logical+" 项改动未部署。先部署再启动吗？":"当前方案未同步。先部署再启动吗？";
  string details=cache&&text?CacheDetails(p)+"\n\n"+TextDetails(p):cache?CacheDetails(p):text?TextDetails(p):clash&&!canResolve?String.Join("\n",p.Conflicts):"";
  if(different){
   string mismatch="Steam 可能启动其他目录的游戏。";
   question=pending?mismatch+"\n"+question:mismatch+"仍要继续吗？";
   details="当前目录\n"+m.Game+"\nSteam 默认目录\n"+steamDir+(details==""?"":"\n\n"+details);
  }
  bool offerDeploy=pending&&(!clash||canResolve);
  int choice=QuickAsk("启动游戏",question,details,primary,offerDeploy?"仅启动":null,"取消",!cache&&!text&&!different&&offerDeploy);
  return offerDeploy||choice<0?choice:1;
 }
}
