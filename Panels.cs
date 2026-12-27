using System;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using Lmm;

partial class Desktop {
 int conflictFilter;
 string logQuery="";
 static string DisplayPath(string input){
  if(String.IsNullOrEmpty(input)||input.Length<3||input[1]!=':')return input;
  string s=char.ToUpperInvariant(input[0])+input.Substring(1);
  try{
   string root=Path.GetPathRoot(s);
   if(root.Length!=3)return s;
   var parts=s.Substring(3).Split('\\');
   for(int i=0;i<parts.Length;i++){
    string part=parts[i];
    if(part.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return s;
    if(!String.IsNullOrEmpty(part)){
     var entry=new DirectoryInfo(root).EnumerateFileSystemInfos(part,SearchOption.TopDirectoryOnly).FirstOrDefault(x=>Fs.Eq.Equals(x.Name,part));
     if(entry==null)break;
     parts[i]=entry.Name;
     if((entry.Attributes&FileAttributes.ReparsePoint)!=0)break;
     root=entry.FullName;
    }
   }
   return s.Substring(0,3)+string.Join("\\",parts);
  }catch{return s;}
 }
 static TextBlock OneLine(string path,string col){
  var text=DisplayPath(path);var t=T(text,13,col);t.ToolTip=text;
  t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;return t;
 }
 Button Chip(string text,bool active,Action fire){
  var b=ButtonOf(T(text,13,active?Gold:Muted,true),fire);
  b.Height=32;b.Padding=Pad(13,2);b.Background=B(active?"#252C34":Ground);
  b.BorderThickness=new Thickness(0,0,0,2);b.BorderBrush=B(active?Gold:Ground);
  return b;
 }
 bool Accept(Decision r){return conflictFilter==0||(conflictFilter==1?r.Blocks:conflictFilter==2?r.Resolved&&!r.History:r.History||r.State=="潜在冲突");}
 FrameworkElement ConflictFilter(){
  var toolbar=H();
  string[] titles={"全部","仅待处理","已解决","潜在与历史"};
  int[] counts={rules.Count,rules.Count(r=>r.Blocks),rules.Count(r=>r.Resolved&&!r.History),rules.Count(r=>r.History||r.State=="潜在冲突")};
  for(int i=0;i<titles.Length;i++){
   int mode=i;var b=Chip(titles[i]+"   "+counts[i],mode==conflictFilter,()=>{conflictFilter=mode;Show(1);});
   toolbar.Children.Add(Gap(b,0,0,5));
  }
  return Gap(toolbar,0,0,0,15);
 }
 static string ShortTarget(string s){
  int i=s.IndexOf("cache/",StringComparison.OrdinalIgnoreCase);
  if(i<0||!s.EndsWith("/__data")||s.Length-i<70)return s;
  return s.Substring(0,i+14)+"…  /  "+s.Substring(s.Length-15,8)+"…  /  __data";
 }
 static string[] PlanIssues(Plan p){
  var causes=p.Decisions.Where(d=>d.Blocks).Select(d=>d.Slot).ToArray();
  return p.Conflicts.Where(s=>!causes.Any(slot=>p.Conflicts.Any(v=>v!=s&&v.EndsWith(" · "+slot))&&(s=="相同缓存 · "+slot||s=="目标文件重复 · "+slot))).Distinct().ToArray();
 }
 void ReviewPlan(Plan p,bool commit){
  bool approve=false;Window dialog=null;
  var layout=new DockPanel();
  var header=new StackPanel();
  var messages=PlanIssues(p);
  var titleGrid=GridOf(0,-1);At(titleGrid,0,T(m.Db.Selected,18,Light,true));At(titleGrid,1,T("保留 "+p.Kept+" 项    /    "+messages.Length+" 项冲突",13,p.Conflicts.Any()?Bad:Muted,true));header.Children.Add(titleGrid);
  var legend=H();
  foreach(string mode in new[]{"新增","替换","移除"}){
   var count=p.Changes.Count(s=>s.Mode==mode&&!p.Decisions.Any(r=>r.Blocks&&Fs.Eq.Equals(r.Slot,s.Target)));
   legend.Children.Add(Gap(Badge(mode+"  "+count,mode=="移除"?Bad:mode=="替换"?Gold:Blue,"#202631"),0,0,8));
  }
  header.Children.Add(Gap(legend,0,13,0,12));header.Children.Add(Line());
  DockPanel.SetDock(header,Dock.Top);layout.Children.Add(header);
  var bottom=new StackPanel();bottom.Children.Add(Line());
  bottom.Children.Add(Para("保留外部登记 "+p.Registered+" 组、未知来源 "+p.Unknown+" 组，以及 "+p.UnknownCache+" 份非托管缓存（含游戏本体）。"+(p.Restore?"仅恢复托管文件，方案不变。":"")));
  var controls=H();controls.HorizontalAlignment=HorizontalAlignment.Right;
  controls.Children.Add(Btn(commit?"取消":"关闭","",()=>dialog.Close()));
  if(p.Conflicts.Count>0)controls.Children.Add(Gap(Btn("查看冲突","",()=>{dialog.Close();conflictFilter=0;Show(1);},true),8));
  else if(commit)controls.Children.Add(Gap(Btn(p.Restore?"确认恢复":"确认部署","",()=>{approve=true;dialog.Close();},true),8));
  bottom.Children.Add(controls);DockPanel.SetDock(bottom,Dock.Bottom);layout.Children.Add(Gap(bottom,0,8));
  var body=new StackPanel();
  var merged=p.Decisions.Where(d=>d.State=="整库共用"||d.State=="合并").Select(d=>d.State=="合并"?Path.GetFileName(d.Slot)+" · "+d.Reason:d.Reason).Distinct().ToArray();
  foreach(var info in merged)body.Children.Add(Gap(Box(Para(info,Blue,13),Dark,12,8,Edge),0,0,6,6));
  foreach(var v in p.CacheDifferences){
   var hint=Para("需确认备份 · "+v.Component+" · 现场 "+v.Actual.Substring(0,12)+(v.LocalCache?"…  /  未附还原文件":"…  /  参考 "+v.Expected.Substring(0,12)+"…"),Gold);
   hint.ToolTip=v.Target;body.Children.Add(Gap(Box(hint,Dark,12,6,Edge),0,0,6,6));
  }
  foreach(var v in p.TextDifferences){
   var hint=Para((v.Mode=="remerge"?"需确认重新合并 · ":"需确认保留当前汉化 · ")+Path.GetFileName(v.Target)+" · "+(v.Restored?"已还原基线":"新版汉化")+" · 现场 "+v.Actual.Substring(0,12)+"…",Gold);
   hint.ToolTip=v.Target;body.Children.Add(Gap(Box(hint,Dark,12,6,Edge),0,0,6,6));
  }
  foreach(var item in messages){var desc=Para(ShortTarget(item),Gold);desc.ToolTip=item;body.Children.Add(Gap(Box(desc,Dark,12,6,Edge),0,0,6,6));}
  if(!p.Changes.Any())body.Children.Add(Gap(Para(p.Conflicts.Any()?"先解决冲突，再核对完整变更。":Dirty()?"无文件写入，确认后仅同步方案记录。":"所有托管文件均已同步。",Light,14),4,14));
  foreach(var step in p.Changes.Where(s=>!p.Decisions.Any(r=>r.Blocks&&Fs.Eq.Equals(r.Slot,s.Target))).OrderBy(s=>s.Mode).ThenBy(s=>s.Target)){
   var row=GridOf(57,0,112);At(row,0,T(step.Mode,13,step.Mode=="移除"?Bad:step.Mode=="新增"?Blue:Gold,true));
   var name=T(ShortTarget(step.Target),13,Light);name.ToolTip=step.Target;At(row,1,Gap(name,0,0,10));
   var state=T(step.After==null?"回收":step.Link?"优先硬链接":"独立副本",12,Muted);state.TextAlignment=TextAlignment.Right;At(row,2,state);
   body.Children.Add(Gap(Box(row,Dark,10,9),0,0,6,3));
  }
  layout.Children.Add(Scroll(body));
  dialog=Dialog(p.Restore?RestoreTitle:"部署前变更预览",800,Math.Min(535,240+merged.Length*66+p.Changes.Count*39+(messages.Length+p.CacheDifferences.Count+p.TextDifferences.Count)*48),layout);
  Present(dialog);
  if(approve&&!preview&&ConfirmCache(p)&&ConfirmText(p))Work("正在写入并复核…",()=>{var done=m.Apply(p.Restore,p.CacheApproval,p.TextApproval);if(!p.Restore)RecordDeploy(done);return p.Restore?"已恢复，保留外部 "+(p.Registered+p.Unknown)+" 组":notice;});
 }
}
