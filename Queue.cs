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

 bool saving,again;
 readonly Stack<Revision> past=new Stack<Revision>(),future=new Stack<Revision>();
 string logTime="—",lastDeployDetail="";
 List<LoaderImpact> loaderImpacts=new List<LoaderImpact>();
 void RefreshLoaderModel(){
  if(m==null||scan==null)return;
  loaderImpacts=m.AnalyzeLoaders(scan,m.Db.Current,m.Installed,all,logTime);
  if(loaderFocus!=""&&!loaderImpacts.Any(z=>Fs.Eq.Equals(z.Key,loaderFocus)))loaderFocus="";
 }
 void RecordDeploy(Plan p){
  if(p==null)return;
  int links=p.Changes.Count(c=>c.Link&&c.After!=null);
  int copies=p.Changes.Count(c=>!c.Link&&c.After!=null);
  int removed=p.Changes.Count(c=>c.After==null);
  lastDeployDetail="部署摘要\n\n"+p.Summary+"\n新增/替换硬链接："+links+"\n新增/替换独立副本："+copies+"\n移除："+removed+"\n保留外部登记："+p.Registered+" 组\n未知来源保护："+p.Unknown+" 组\n\n变更文件：\n"+(p.Changes.Count==0?"（仅同步方案记录）":String.Join("\n",p.Changes.Take(40).Select(c=>c.Mode+"  "+c.Target)));
  notice=p.Changes.Count==0?"已完成部署 · 方案已同步":"已完成部署 · "+p.Changes.Count+" 个文件";
 }
 void LoadData(){
  var mm=new Manager();var a=mm.Scan();var ix=new Manager.SlotIndex();
  var checks=Manager.Analyze(a,mm.Db.Current,mm.Db.Items,mm.Installed,ix);
  var settings=Fs.Load<Preferences>(Fs.At(mm.Home,"desktop.json"));
  var path=String.IsNullOrEmpty(mm.Game)?"":mm.GP("BepInEx/LogOutput.log");
  logTime=File.Exists(path)?File.GetLastWriteTime(path).ToString("MM-dd HH:mm"):"无记录";
  CheckReceipts(mm);health=mm.Shield(a,drifted);m=mm;scan=a;index=ix;rules=checks;prefs=settings;
  all=m.Db.Items.Concat(scan.External.OrderBy(x=>x.Art=="sin"?0:x.Art=="bari"?1:x.Art=="tear"?2:3)).ToList();
  RefreshLoaderModel();
 }
 void Refresh(){Work("读取模组库…",()=>"");}
 void ProgressText(string caption){
  status.Children.Clear();status.Children.Add(T(caption,14,Blue));
 }
 void Freeze(bool on){
  busy=on;
  Find<StackPanel>("Tabs").IsEnabled=page.IsEnabled=Find<Border>("Sidebar").IsEnabled=status.IsEnabled=footer.IsEnabled=!on;
 }
 async void Work(string caption,Func<string> run,string focus="",Action completed=null){
  if(preview||busy)return;
  if(saving){notice="正在保存，请稍后重试";Bar();return;}
  ++epoch;Freeze(true);ProgressText(caption);
  Exception error=null;
  try{
   try{notice=await Task.Run(run);}catch(Exception e){error=e;}
   await Task.Run((Action)LoadData);
   past.Clear();future.Clear();lookup.Clear();previews.Clear();chosen.Clear();rowPool.Clear();
   var item=focus==""?null:all.FirstOrDefault(x=>x.Id==focus);
   if(item!=null)FocusMod(item);else Show(tab);
  }catch(Exception e){StorageRecovery(error??e);return;}
  finally{Freeze(false);}
  if(error==null){LoadCovers();LoadIdentities();if(completed!=null)completed();}
  if(error!=null)Report(error);
 }
 void ShowBlockers(Plan p){
  if(p.Decisions.Any(d=>d.Blocks)){
   rules=p.Decisions;conflictFilter=1;Show(1);return;
  }
  var errors=PlanIssues(p);string issue=errors.FirstOrDefault()??"请检查当前方案";
  if(issue.Length>72)issue=issue.Substring(0,69)+"…";
  QuickAsk("暂时无法部署",issue,String.Join("\n",errors),"知道了",null,null);
 }
 async void PreviewAction(bool restore,bool commit){
  if(busy||saving||preview)return;
  Freeze(true);ProgressText(commit?"正在检查变更…":"正在预检…");
  try{plan=await Task.Run(()=>m.Preview(restore));}
  catch(Exception e){Report(e);return;}finally{Freeze(false);Bar();}
  if(restore||!commit){ReviewPlan(plan,commit);return;}
  if(plan.Conflicts.Any()){ShowBlockers(plan);return;}
  if(!plan.CacheDifferences.Any()&&!plan.TextDifferences.Any()&&!plan.Changes.Any()&&!Dirty()){
   notice="当前方案已部署，无需更改";Bar();return;
  }
  if(!ConfirmCache(plan)||!ConfirmText(plan))return;
  string approval=plan.CacheApproval,textApproval=plan.TextApproval;
  Work("正在部署…",()=>{RecordDeploy(m.Apply(false,approval,textApproval));return notice;});
 }
 async void Launch(){
  if(preview||busy||saving)return;
  Freeze(true);bool applied=false;
  ProgressText("正在检查启动状态…");
  try{
   var p=await Task.Run(()=>{
    var a=m.Scan();Fs.Need(!a.Running&&a.GameReady&&!a.Pending&&!a.Issues.Any(),
      a.Running?"游戏已在运行":a.Issues.FirstOrDefault()??"启动环境已变化，请刷新后重试");
    return m.Preview(a,false);
   });
   string steamDir=await Task.Run(()=>Manager.FindGame());
   int k=LaunchPrompt(p,Manager.LogicalChangeCount(m.Db.Current,m.Installed,m.Db.Items),Dirty(),steamDir);
   if(k<0)return;
   if(k==0){
    if(p.Conflicts.Any()){ShowBlockers(p);return;}
    ProgressText("正在部署…");
    var done=await Task.Run(()=>m.Apply(false,p.CacheApproval,p.TextApproval));RecordDeploy(done);applied=true;
   }
   ProgressText("正在启动游戏…");
   await Task.Run(()=>{
    var a=m.Scan();
    Fs.Need(a.RuntimeSlot!="winhttp.dll"||!a.LegacyBridge&&!a.ExternalNative&&!a.AltPresent,"独立 LVH 与旧桥或其他入口发生冲突");
    Fs.Need(!a.AltPresent||!a.LegacyBridge&&!a.ExternalNative&&a.DualProxy&&a.Doorstop&&a.Bep,"检测到外部宿主、旧桥或入口不匹配，请先核对原版 LVH 归属。");
    Fs.Need(!a.Running&&!a.Pending&&a.Issues.Count==0&&m.Installed.Files.All(r=>(a.ParkedMode=="none"&&(r.Target=="winhttp_alt.dll"||r.Target=="winhttp.dll"))||Fs.Actual(m.Target(r.Target))==r.Hash),"启动前状态变化，请重新核验已部署文件。");
    Fs.Need(Fs.Eq.Equals(steamDir,Manager.FindGame()),"Steam 游戏目录已变化，请重新启动。");
   });
   Process.Start(new ProcessStartInfo("steam://rungameid/1973530"){UseShellExecute=true});
   notice=applied?"已完成部署 · 正通过 Steam 启动":"正通过 Steam 启动游戏";
  }catch(Exception e){Report(e);}finally{
   Freeze(false);
   if(applied){string result=notice;Work("正在刷新…",()=>result);}
   else Bar();
  }
 }
 void SwitchProfile(Profile p){
  if(p.Name==m.Db.Selected||saving||busy)return;
  var a=m.Db.Current;
  string note=m.Db.Selected+"   →   "+p.Name+"\n\n方案成员  "+a.Members.Count+" → "+p.Members.Count+(a.Order.SequenceEqual(p.Order)?"":"     顺序有变化")+"\n新增启用  "+p.On.Except(a.On).Count()+"     停用  "+a.On.Except(p.On).Count()+"     组件变动  "+(p.Off.Except(a.Off).Count()+a.Off.Except(p.Off).Count())+"\n变更的资源选择  "+a.Picks.Keys.Union(p.Picks.Keys).Count(k=>!p.Picks.ContainsKey(k)||!a.Picks.ContainsKey(k)||p.Picks[k]!=a.Picks[k])+"\n\n切换只改变方案，部署后写入游戏。";
  if(Ask("切换方案",note,"切换到 "+p.Name)==0)Work("切换方案…",()=>{m.ProfileOp("use",p.Name);return "";});
 }
 void Edit(Action<Revision> edit,bool structure=false){
  if(busy)return;
  Guard(()=>{
   var r=m.Snapshot();var n=r.Clone();edit(n);
   if(Fs.Encode(r)==Fs.Encode(n))return;
   past.Push(r);future.Clear();Use(n,structure);
  });
 }
 void StepBack(bool redo){
  var from=redo?future:past;if(from.Count==0||busy)return;
  (redo?past:future).Push(m.Snapshot());Use(from.Pop(),true);
 }
 void Use(Revision r,bool structure){
  m.Db.Profiles[m.Db.Profiles.IndexOf(m.Db.Current)]=r.Profile;m.Db.Layout=r.Layout;
  foreach(var x in m.Db.Items)x.Active=r.Profile.On.Contains(x.Id);
  epoch++;notice="";again=true;
  if(preview)rules=Manager.Analyze(scan,r.Profile,m.Db.Items,m.Installed,index);
  if(!preview&&!saving)SaveLoop();
  if(structure){lookup.Clear();if(tab==6)Show(6);else if(tab==0)RenderRows();}
  else if(tab==0)RenderRows();
  if(tab==0)UpdateCounts();
  Bar();if(PopupOpen)PaintPopup();
 }
 async void SaveLoop(){
  saving=true;
  try{
   while(again){
    again=false;int ticket=epoch;
    await Task.Delay(100);if(ticket!=epoch)continue;
    var r=m.Snapshot();var list=m.Db.Items.ToList();var state=scan;var receipt=m.Installed;var ix=index;
    var result=await Task.Run(()=>{m.SaveDraft(r);return Manager.Analyze(state,r.Profile,list,receipt,ix);});
    if(ticket!=epoch)continue;
    rules=result;
    health.RemoveAll(f=>f.Source=="原版 LVH");
    health.AddRange(m.HostHealth(state,r.Profile));
   }
  }catch(Exception ex){saving=false;ClosePopup();Report(ex);Refresh();return;}
  saving=false;Bar();
  if(tab==0){UpdateCounts();RefreshLoaderModel();RenderRows();}
  else if(tab==1||tab==2){RefreshLoaderModel();Show(tab);}
  if(PopupOpen)PaintPopup();
 }
 void Flip(IEnumerable<Mod> mods,bool on){
  var items=mods.Where(x=>!x.Locked&&(!on||!x.Blocked)).ToList();if(items.Count==0)return;
  Edit(r=>{foreach(var x in items){
   Manager.Include(r.Profile,x.Id);if(!on)r.Profile.On.Remove(x.Id);else if(!r.Profile.On.Contains(x.Id))r.Profile.On.Add(x.Id);
  }});
 }
 void PickWinner(Decision d,string id){
  if(d.State!="可选择"||!d.Ids.Contains(id))return;
  Edit(r=>r.Profile.Picks[d.Slot.ToLowerInvariant()]=id);
 }
 void RemoveMembers(IEnumerable<Mod> items){
  var ids=items.Where(x=>!x.Locked).Select(x=>x.Id).ToList();
  if(ids.Count==0)return;
  Edit(r=>{foreach(var id in ids){r.Profile.On.Remove(id);r.Profile.Members.Remove(id);}});
 }
}
