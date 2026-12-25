using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Lmm;

partial class Desktop {
 List<Finding> health=new List<Finding>();
 bool NeedsAttention {get{return health.Any(x=>x.Actionable||x.Release)||scan!=null&&(scan.BepNote!=""||scan.Failures.Any(x=>x.Actionable));}}
 void WatchGame(){
  bool wasRunning=Manager.Running();
  var watch=new DispatcherTimer{Interval=TimeSpan.FromSeconds(4)};
  watch.Tick+=delegate{
   if(busy||saving||dragging||PopupOpen||!win.IsEnabled||m==null)return;
   bool running=Manager.Running();
   // Steam can replace the game while the manager stays open.
   if(!running&&(wasRunning||m.GameFileChanged(scan)))Work(wasRunning?"正在核对本次游戏日志…":"正在核对更新后的加载器…",()=>"", "",()=>{
    if(scan.BepNote!=""||scan.Failures.Any()){notice=scan.BepNote!=""?"BepInEx 尚未就绪，请查看「诊断」":"本次扫描有报错记录，可在「诊断」查看线索";Bar();}
   });
   wasRunning=running;
  };
  win.Closed+=delegate{watch.Stop();};watch.Start();
 }
 void CheckHealth(){
  if(preview){Show(4);return;}
  if(busy||saving)return;
  tab=4;Work("正在核对资源版本和游戏日志…",()=>"");
 }
 static string FindingTitle(Finding f){return f.Name+(f.Component==""?"":"  /  "+f.Component);}
 void HealthCards(StackPanel d){
  var tools=GridOf(0,-1);
  At(tools,0,T("游戏更新检查",18,Light,true));d.Children.Add(tools);
  if(health.Any(x=>x.Source!="原版 LVH"&&(x.Actionable||x.Release)))
    At(tools,1,Btn("预览停用受影响项","",()=>ReviewFix(null)));
  if(scan.LvhStatus!=""){
   var info=new StackPanel();
   var row=GridOf(0,-1);var note=new StackPanel();
   note.Children.Add(T("原版 LVH   ·   "+scan.LvhStatus,14,scan.LvhStatus=="不兼容"?Bad:scan.LvhStatus=="版本匹配"?"#79D5A5":Gold,true));
   note.Children.Add(Gap(Para(scan.LvhNote,Muted,13),0,4));
   At(row,0,note);
   if(health.Any(f=>f.Source=="原版 LVH"&&f.Actionable))
    At(row,1,Btn("仅暂停受影响插件","",()=>ReviewSafetySelection(null,true)));
   info.Children.Add(row);
   foreach(var group in health.Where(f=>f.Source=="原版 LVH").GroupBy(f=>new{f.Option,f.Component,f.Reason})){
    var f=group.First();var detail=GridOf(0,-1);
    string names=String.Join("、",group.Select(q=>q.Name).Distinct());
    At(detail,0,Para(f.Component+"     "+names,Light,13));
    At(detail,1,T(f.Reason,13,Gold));
    detail.ToolTip=f.Evidence;
    info.Children.Add(Gap(Line(),0,10,0,8));info.Children.Add(detail);
   }
   d.Children.Add(Gap(Box(info,Dark,14,14,Edge),0,8,0,6));
  }
  if(!scan.GameReady)d.Children.Add(Para("请先确认游戏目录。",Muted));
  else if(health.Count==0&&scan.LvhStatus=="")d.Children.Add(Gap(Para("已选模组与当前游戏版本匹配，暂未发现失效文件。",Blue,14),0,6,0,8));
  else{
   if(scan.BepNote!=""){
    var info=new StackPanel();info.Children.Add(Para(scan.BepNote,Gold,14));
    info.Children.Add(Gap(Para(scan.BepEvidence,Muted,12),0,4));
    d.Children.Add(Gap(Box(info,Dark,12,10,Edge),0,7,0,6));
   }
   var other=health.Where(f=>f.Source!="加载器"&&f.Source!="原版 LVH");
   if(other.Any())d.Children.Add(Para("仅检查已启用或已部署的文件。版本差异可能来自更新或外部修改。",Muted));
   foreach(var set in other.GroupBy(f=>new{f.Id,f.Option,f.Reason})){
    var f=set.First();var card=GridOf(0,-1);
    At(card,0,Gap(T(FindingTitle(f)+(set.Count()>1?"  ·  "+set.Count()+" 项":""),14,Light,true),0,0,12));
    At(card,1,T(f.Reason,13,Gold));
    var line=Box(card,Dark,12,10,Edge);
    line.ToolTip=String.Join("\n",set.Select(x=>x.Target))+(f.Evidence==""?"":"\n"+f.Evidence);d.Children.Add(Gap(line,0,0,0,5));
   }

  }
  d.Children.Add(Gap(Line(),0,12,0,12));
  d.Children.Add(T("报错定位",18,Light,true));
  if(!scan.Failures.Any())d.Children.Add(Para("最近日志里没有可定位的报错。",Muted,14));
  else{
   d.Children.Add(Para("日志线索只表示可能相关。可先停用对应组件，重试后再判断。",Muted));
   foreach(var finding in scan.Failures){
    var f=finding;var grid=GridOf(0,-1);var info=new StackPanel();
    info.Children.Add(T(FindingTitle(f)+"   ·   "+f.Source,14,Light,true));
    info.Children.Add(Gap(T(f.Reason,13,f.Actionable?Gold:Muted),0,4));
    var show=SmallAction("查看依据",()=>QuickAsk(FindingTitle(f),f.Reason+"\n"+f.Source,f.Evidence,"知道了",null,null));
    At(grid,0,Gap(info,0,0,12));var controls=H(show);
    if(f.Actionable)controls.Children.Add(Gap(SmallAction("停用重试",()=>ReviewFix(f)),9));
    At(grid,1,controls);d.Children.Add(Gap(Box(grid,Dark,12,9,Edge),0,0,0,5));
   }
  }
  d.Children.Add(Gap(Line(),0,12,0,12));
 }
 void ReviewFix(Finding issue){ReviewSafetySelection(issue,false);}
 async void ReviewSafetySelection(Finding issue,bool lvh){
  if(preview||saving||busy)return;
  string key=lvh?"lvh":issue==null?null:issue.Key;
  Freeze(true);ProgressText("正在检查停用范围和备份…");
  SafetyReview r;
  try{r=await Task.Run(()=>new Manager().Safety(key));}
  catch(Exception e){Report(e);return;}finally{Freeze(false);Bar();}
  bool retry=issue!=null&&r.Deploy;
  string title=issue==null?"游戏更新检查 · 确认停用项":"停用疑似组件";
  string summary=r.Disable.Count>0?"将停用 "+r.Disable.Count+" 项，含必要的关联项。\n"+String.Join("\n",r.Disable.Take(3)):"组件已关闭。";
  if(r.Disable.Count>3)summary+="\n其余项目见详情。";
  if(r.Preserve.Count>0)summary+="\n"+r.Preserve.Count+" 项现场变化只解除托管。保留现状和首次备份。";
  if(!r.Deploy)summary+="\n"+(r.Disable.Count==0?"没有改动。":"只保存方案，不改游戏文件。")+r.Blocks.FirstOrDefault();
  else summary+="\n将同步 "+r.Changes.Count+" 项文件改动。"+(r.Separate?"其他待部署改动继续保留。":"保留其他模组。");
  string details=String.Join("\n",r.Disable.Concat(r.Preserve).Concat(r.Changes).Concat(r.Blocks));
  if(!r.Deploy&&r.Disable.Count==0){QuickAsk(title,summary,details,"知道了",null,null);return;}
  int answer=QuickAsk(title,summary,details,retry?"停用并重试":r.Deploy?"确认并同步":"仅保存方案",retry?"只停用":null);
  if(answer<0)return;
  Work("正在核对并处理选中项…",()=>{
   var done=m.Safety(key,r.Token);
   return done.Deploy?"已同步 · 保留现场变化和原件备份":"已保存停用选择 · 尚未部署";
  },"",retry&&answer==0?(Action)Launch:null);
 }
}
