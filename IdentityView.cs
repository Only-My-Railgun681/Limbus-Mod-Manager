using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Lmm;

partial class Desktop {
 bool identifying;
 Action refreshIdentities;
 async void LoadIdentities(){
  if(preview||identifying||m==null)return;
  var owner=m;
  identifying=true;
  try{
   bool voices=owner.Db.Items.Any(x=>x.Parts.Any(Manager.VoiceBank));
   // Show visual targets first. A cold FMOD comparison can take several seconds.
   foreach(bool includeVoice in voices?new[]{false,true}:new[]{false}){
    var result=await Task.Run(()=>owner.Identify(includeVoice));
    while(owner==m&&win.IsVisible&&(busy||dragging))await Task.Delay(100);
    if(!win.IsVisible||owner!=m)break;
    foreach(var x in owner.Db.Items){
     var links=result[x.Id];
     if(x.Identities.Count==0&&links.Count==0)continue;
     x.Identities=links;lookup.Remove(x);rowPool.Remove(x.Id);
    }
    if(tab==0){RenderRows();if(PopupOpen)PaintPopup();}
    if(refreshIdentities!=null)refreshIdentities();
   }
  }catch(Exception e){System.Diagnostics.Trace.WriteLine(e);}
  finally{identifying=false;}
  if(win.IsVisible&&owner!=m)LoadIdentities();
  else if(refreshIdentities!=null)refreshIdentities();
 }
 static readonly string[] Scopes={"全部关联","外观","语音候选","插件关联"};
 static string PlainIdentity(string text){
  return new string(text.Where(Char.IsLetterOrDigit).ToArray());
 }
 static string IdentityTerms(IdentityLink l){
  return l.Kind+" "+l.Full+" "+PlainIdentity(l.Full)+" "+PlainIdentity(l.Sinner+l.Title);
 }
 static bool HasTerm(IdentityLink l,string term){
  if(IdentityTerms(l).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)return true;
  var key=PlainIdentity(term);
  return key!=""&&PlainIdentity(l.Full).IndexOf(key,StringComparison.OrdinalIgnoreCase)>=0;
 }
 static bool InScope(IdentityLink l,string scope){return scope==Scopes[0]||l.Kind==scope;}
 static string ScopeText(string scope,string id){return (scope==Scopes[0]?"关联":scope=="语音候选"?"语音":scope=="插件关联"?"插件":scope)+" "+id;}
 static bool MatchesIdentity(IdentityLink l,string filterName){
  return filterName==ScopeText(Scopes[0],l.Id)||filterName==ScopeText(l.Kind,l.Id);
 }
 bool SelectedTarget(Mod x,IdentityLink l){
  return l.OptionId==""||Manager.On(m.Db.Current,x,l.OptionId);
 }
 static int OrderTarget(IdentityLink l){
  return l.Kind=="语音候选"?4:l.Kind=="插件关联"?3:l.Category=="E.G.O"?2:1;
 }
 IEnumerable<IdentityLink> Targets(Mod x){
  return x.Identities.OrderBy(OrderTarget).ThenByDescending(l=>SelectedTarget(x,l)).ThenBy(l=>l.Id);
 }
 static string ShortKind(IdentityLink l){
  return l.Kind=="外观"?l.Category:l.Kind;
 }
 string TargetSummary(Mod x,IdentityLink l){
  return ShortKind(l)+"   "+l.Label+(l.Title==""?"":"   "+l.Id)+(SelectedTarget(x,l)?"":"   ·   未勾选");
 }
 string IdentityTip(Mod x){
  return String.Join("\n",Targets(x).GroupBy(l=>l.Kind+l.Id).Select(g=>TargetSummary(x,g.First())));
 }
 void AddRowIdentity(TextBlock title,Mod x){
  if(x.Identities.Count==0)return;
  var terms=Terms(query);
  var targets=Targets(x).GroupBy(l=>l.Kind+l.Id).Select(g=>g.First()).ToList();
  var first=targets.FirstOrDefault(l=>MatchesIdentity(l,typeFilter))??
    targets.FirstOrDefault(l=>terms.Length>0&&terms.All(t=>HasTerm(l,t)))??targets.First();
  int extra=targets.Count(l=>l.Kind==first.Kind)-1;
  string text=(first.Kind=="外观"&&first.Category=="人格"?"":ShortKind(first)+"  ")+first.Label;
  if(extra>0)text+="  +"+extra;
  title.Inlines.Add(new Run("    "+text){FontSize=12,FontWeight=FontWeights.Normal,Foreground=B(x.Active?Blue:Muted)});
  title.ToolTip=Name(x)+"\n"+IdentityTip(x);
 }
 void InspectTargets(Panel panel,Mod x){
  if(x.Identities.Count==0)return;
  var info=new StackPanel();
  var targets=Targets(x).GroupBy(l=>l.Kind+l.Id).Select(g=>g.First()).ToList();
  var main=targets.Where(l=>l.Kind!="语音候选").ToList();
  foreach(var l in main.Take(3)){
   var t=T(TargetSummary(x,l),13,SelectedTarget(x,l)?Blue:Muted);t.ToolTip=TargetSummary(x,l);
   info.Children.Add(Gap(t,0,3));
  }
  if(main.Count>3)info.Children.Add(T("另有 "+(main.Count-3)+" 项外观或插件关联",12,Muted));
  var voice=targets.Where(l=>l.Kind=="语音候选").ToList();
  if(voice.Count!=0){
   string text=voice.Count==1?TargetSummary(x,voice[0]):"语音候选   "+voice.Count+" 个目标";
   var t=T(text,13,Muted);t.ToolTip=String.Join("\n",voice.Select(l=>TargetSummary(x,l)));
   info.Children.Add(Gap(t,0,3));
  }
  var open=ButtonOf(info,()=>Zoom(x));open.Style=(Style)win.FindResource("PlainBtn");
  open.Padding=Pad(0,0);open.HorizontalContentAlignment=HorizontalAlignment.Stretch;
  open.ToolTip=IdentityTip(x);panel.Children.Add(Gap(open,0,9));
 }
 void IdentityDetails(Panel panel,Mod x){
  if(x.Identities.Count==0)return;
  var parts=new StackPanel();
  foreach(var group in Targets(x).GroupBy(l=>new{l.Kind,l.OptionId})){
   var first=group.First();
   var row=GridOf(92,0,238);
   bool on=SelectedTarget(x,first);
   At(row,0,T(first.Kind,13,first.Kind=="语音候选"?Muted:Blue,true));
   var names=new WrapPanel();
   foreach(var item in group){
    var name=T(item.Full,13,on?Light:Muted);name.ToolTip=item.Full;
    names.Children.Add(Gap(name,0,2,20,2));
   }
   At(row,1,names);
   var component=T((on?"":"未勾选   ")+first.Component,12,on?Muted:Gold);
   component.ToolTip=component.Text;component.TextAlignment=TextAlignment.Right;At(row,2,Gap(component,14));
   parts.Children.Add(Gap(row,0,3,0,3));
  }
  if(x.Identities.Any(l=>l.Kind=="语音候选"))
   parts.Children.Add(Para("语音候选来自与原版时长或音频数据不同的槽位。共享语音库可能涉及其他人格，可在「语音与文字对照」中试听核实。",Muted,12));
  if(x.Identities.Any(l=>l.Kind=="插件关联"))
   parts.Children.Add(Para("插件关联依据插件标识或 DLL 中的编号推断，实际作用范围以插件说明为准。",Muted,12));
  panel.Children.Add(Gap(parts,0,10,0,10));panel.Children.Add(Line());
 }
 void ChooseIdentity(){
  string scope=Scopes.FirstOrDefault(kind=>typeFilter.StartsWith(ScopeText(kind,""),StringComparison.Ordinal))??Scopes[0],chosenFilter=null;
  Window dialog=null;
  var root=new DockPanel{Resources=win.Resources};
  var header=new StackPanel();
  var search=new TextBox{FontSize=15,Height=38,MaxLength=120,BorderThickness=new Thickness(0),Background=Brushes.Transparent};
  var switches=H();var entries=new StackPanel();var scroll=Scroll(entries);
  var statusLine=T("",13,Muted);
  Action render=null;
  render=()=>{
   entries.Children.Clear();switches.Children.Clear();
   foreach(var kind in Scopes){
    var pick=Btn(kind,"",()=>{scope=kind;render();},scope==kind);
    switches.Children.Add(Gap(pick,0,0,8));
   }
   var terms=Terms(search.Text);
   var data=Mods().SelectMany(x=>x.Identities.Select(l=>new{mod=x.Id,link=l}))
    .Where(a=>InScope(a.link,scope)&&terms.All(t=>HasTerm(a.link,t))).GroupBy(a=>a.link.Id).OrderBy(g=>g.Key).ToList();
   foreach(var matches in data){
    var link=matches.First().link;
    string value=ScopeText(scope,link.Id);
    var row=GridOf(68,0,-1);
    At(row,0,T(link.Id,14,Blue,true,Mono));
    var label=T(link.Category+"   "+(link.Title==""?link.Sinner:link.Label),14,Light,true);
    label.ToolTip=label.Text;At(row,1,label);
    At(row,2,Gap(T(matches.Select(a=>a.mod).Distinct().Count()+" 个模组",13,Muted),10));
    var button=ButtonOf(row,()=>{chosenFilter=value;dialog.DialogResult=true;},true);
    button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Tag="identity:"+link.Id;
    button.Padding=Pad(14,10);if(value==typeFilter)button.BorderBrush=B(Gold);
    entries.Children.Add(Gap(button,0,0,4,5));
   }
   statusLine.Text=(identifying?"正在识别…   ":"")+data.Count+" 个目标   ·   包含未勾选的组件";
   if(data.Count==0&&!identifying)entries.Children.Add(Para("没有匹配的目标。可试试罪人名、人格名称或五位编号。"));
   scroll.ScrollToTop();
  };
  header.Children.Add(Box(FindBar(search,"搜索人格、E.G.O、外观投影、罪人或编号",s=>render()),Dark,12,2,Edge));
  header.Children.Add(Gap(switches,0,14,0,14));DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
  var foot=GridOf(0,-1);At(foot,0,statusLine);At(foot,1,Btn("清除人格筛选","",()=>{chosenFilter="";dialog.DialogResult=true;}));
  DockPanel.SetDock(foot,Dock.Bottom);root.Children.Add(Gap(foot,0,12));root.Children.Add(scroll);
  dialog=Dialog("按人格筛选",DecisionWidth,DecisionHeight(490),root,true);
  dialog.ContentRendered+=delegate{search.Focus();};
  render();refreshIdentities=render;
  try{
   if(Present(dialog)==true){
    typeFilter=chosenFilter;query=filter=folder=folderFocus=loaderFocus="";Show(0);
   }
  }finally{refreshIdentities=null;}
 }
}
