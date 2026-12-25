using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Text;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Lmm;
partial class Desktop {
 // Keep the game decoder out of the desktop process.
 string ContentWorker(string verb,Mod item,BankReport bank,string extra){
  Fs.Need(Fs.Digest(bank.Hash)&&System.Text.RegularExpressions.Regex.IsMatch(item.Id,@"\A[a-f0-9]{16}\z"),"无效的模组标识");
  return RunWorker(verb+" "+item.Id+" "+bank.Hash+extra);
 }
 string RunWorker(string args){
#if SINGLE_FILE
  string worker=typeof(Desktop).Assembly.Location;
  args="--worker "+args;
#else
  string worker=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"lmm.exe");
#endif
  var si=new ProcessStartInfo(worker,args){
    UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
    StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory};
  si.EnvironmentVariables["LMM_HOME"]=m.Home;
  using(var proc=Process.Start(si)){
   var stdout=proc.StandardOutput.ReadToEndAsync();var stderr=proc.StandardError.ReadToEndAsync();
   if(!proc.WaitForExit(120000)){proc.Kill();throw new TimeoutException("音频读取超时");}
   Fs.Need(proc.ExitCode==0,stderr.Result.Trim()==""?"音频解码未完成":stderr.Result.Trim());
   return stdout.Result.Trim();
  }
 }
 string ContentState(Mod item,string key,string field=null){
  if(String.IsNullOrEmpty(key))return "未托管";
  bool pick=m.Db.Current.On.Contains(item.Id)&&Manager.Enabled(item,m.Db.Current).Any(p=>p.Target==key);
  var rec=m.Installed.Files.FirstOrDefault(r=>r.Target==key);
  var shared=rules.FirstOrDefault(d=>d.Slot==key&&d.Ids.Contains(item.Id)&&(d.State=="整库共用"||d.State=="共用"||d.State=="合并"));
  bool exists=rec!=null&&rec.Includes(item.Id);
  if(rec!=null&&drifted.Contains(key))return "文件已变化";
  if(!pick)return exists?"待撤回":"未选中";
  var choice=rules.FirstOrDefault(d=>d.Parent==key&&d.Ids.Contains(item.Id)&&field!=null&&d.Field==field);
  if(choice!=null&&choice.Blocks)return "此条待选择";
  if(choice!=null&&choice.Next!=item.Id)return "方案选用其他版本";
  if(rules.Any(d=>d.Blocks&&(d.Parent==key||d.Slot==key&&d.Ids.Contains(item.Id))))return "此文件有冲突";
  if(rules.Any(d=>d.State=="可选择"&&d.Resolved&&!d.History&&d.Slot==key&&d.Ids.Contains(item.Id)&&d.Next!=item.Id))
   return "方案选用其他版本";
  if(shared!=null){
   if(shared.State=="合并"&&shared.Reason.Contains("无需写入"))return "与原件一致";
   bool deployed=rec!=null&&rec.Id==shared.Next&&!Pending(item)&&m.Installed.Snapshot.On.Contains(item.Id)&&
       (shared.State!="合并"||rec.Inputs!=null&&new HashSet<string>(rec.Inputs.Keys).SetEquals(shared.Ids));
   return shared.State=="合并"?(deployed?"已合并部署":"已选 · 待合并"):(deployed?"已共用部署":"已选 · 待共用");
  }
  if(exists&&(!rec.Matches(item)||Pending(item)||rec.Inputs!=null&&rec.Inputs.Count>1))return "已选 · 待更新";
  return exists?"已部署":"已选 · 待部署";
 }
 void ListenChoices(Decision d){
  var body=new StackPanel();
  body.Children.Add(Para(d.Field,Light,14));
  var feedback=Para("比较原件和各包录音，关闭试听后选用来源。",Muted,12);
  var list=new StackPanel();
  body.Children.Add(Gap(feedback,0,10,0,10));
  var scroll=Scroll(list);scroll.MaxHeight=210;body.Children.Add(scroll);
  var dlg=Dialog("试听冲突录音",530,395,body);
  SoundPlayer player=null;int request=0;
  Action stop=()=>{request++;if(player!=null){player.Stop();player.Dispose();player=null;}};
  Action<Mod,bool> play=async (mod,original)=>{
   stop();int token=request;feedback.Text="正在读取录音…";
   try{
    var bank=new BankReport{Hash=Manager.Enabled(mod,m.Db.Current).Single(p=>p.Target==d.Parent).Hash};
    var clip=await Task.Run(()=>Convert.FromBase64String(Fs.Json().Deserialize<string>(
      ContentWorker("listen",mod,bank," "+d.AudioIndex+(original?" before":" after")))));
    if(token!=request)return;
    player=new SoundPlayer(new MemoryStream(clip,false));player.Load();player.Play();
    feedback.Text="正在试听 · "+(original?"原版":Name(mod));
   }catch(Exception ex){if(token==request)feedback.Text=ex.Message;}
  };
  var mods=all.Where(mo=>d.Ids.Contains(mo.Id)).ToArray();
  list.Children.Add(Gap(Btn("原版","\uE768",()=>play(mods[0],true)),0,0,0,6));
  foreach(var mod in mods)list.Children.Add(Gap(Btn(Name(mod),"\uE768",()=>play(mod,false)),0,0,0,6));
  body.Children.Add(Gap(Btn("停止试听","\uE71A",()=>{stop();feedback.Text="已停止试听";}),0,8));
  dlg.Closed+=delegate{stop();};Present(dlg);
 }
 void ShowContent(Mod item,ContentReport sample=null,int initial=0){
  var outer=new DockPanel();
  int selectedBank=initial;
  var tabs=new WrapPanel();
  var summary=new StackPanel();
  var status=T("正在读取语音目录和文字…",12,Muted);
  var cards=new StackPanel();
  var scroll=Scroll(cards);
  var queryBox=new TextBox{Background=System.Windows.Media.Brushes.Transparent,BorderThickness=Pad(0,0),Foreground=B(Light),FontSize=13,Padding=Pad(4,5)};
  var tools=GridOf(0,-1,-1);
  var bottom=GridOf(0,-1,-1,-1);
  var head=new StackPanel();
  head.Children.Add(tabs);head.Children.Add(Gap(summary,0,5,0,9));head.Children.Add(Gap(tools,0,0,0,10));
  DockPanel.SetDock(head,Dock.Top);outer.Children.Add(head);
  DockPanel.SetDock(bottom,Dock.Bottom);outer.Children.Add(Gap(bottom,0,10));
  outer.Children.Add(scroll);
  var width=Math.Max(720,Math.Min(985,(int)SystemParameters.WorkArea.Width-50));
  var height=Math.Max(525,Math.Min(760,(int)SystemParameters.WorkArea.Height-50));
  var dialog=Dialog("语音与文字    /    "+Name(item),width,height,outer);
  SoundPlayer sound=null;
  int ticket=0,offset=0;
  const int perPage=24;
  var number=T("",13,Muted);var total=T("",13,Muted);
  bool closed=false,working=false;
  var decoded=new HashSet<string>();
  var report=sample;
  Action refresh=null,render=null;
  Action stop=()=>{ticket++;if(sound!=null){sound.Stop();sound.Dispose();sound=null;}};
  Action<Recording,bool,BankReport> play=async (clip,before,bank)=>{
   stop();int token=ticket;status.Text="读取录音中…";
   try{
    var bytes=await Task.Run(()=>{
     if(bank!=null||clip.Index>=0){
      var readBank=bank??new BankReport{Hash=item.Parts.First(p=>p.Target==clip.Target).Hash};
      int index=before?clip.OldIndex:clip.Index;
      string encoded=ContentWorker("listen",item,readBank," "+index+(before?" before":" after"));
      return Convert.FromBase64String(Fs.Json().Deserialize<string>(encoded));
     }
     var part=item.Parts.First(p=>p.Target==clip.Target);
     string path=m.Blob(part.Hash);
     Fs.Need(part.Size<=24000000&&Fs.Actual(path)==part.Hash,"独立音频不可用或超过播放上限");
     var data=File.ReadAllBytes(path);
     Fs.Need(data.Length>=44&&Encoding.ASCII.GetString(data,0,4)=="RIFF"&&Encoding.ASCII.GetString(data,8,4)=="WAVE","不支持的 WAV 文件");
     return data;
    });
    if(closed||ticket!=token)return;
    sound=new SoundPlayer(new MemoryStream(bytes,false));sound.Load();sound.Play();
    status.Text=(before?"试听原版   ·   ":"试听模组   ·   ")+clip.Key;
   }catch(Exception ex){if(!closed&&ticket==token)status.Text=ex.Message;}
  };
  dialog.Closed+=delegate{closed=true;stop();};
  var prev=Btn("上一页","",()=>{offset=Math.Max(0,offset-perPage);render();});
  var next=Btn("下一页","",()=>{offset+=perPage;render();});
  At(bottom,0,status);At(bottom,1,prev);At(bottom,2,Gap(number,12,0,12));At(bottom,3,next);
  At(tools,0,Gap(Box(FindBar(queryBox,"搜索人格编号、录音 ID、关键词或台词",s=>{offset=0;if(render!=null)render();}),Ground,9,1,Edge),0,0,12));
  At(tools,1,Gap(total,0,0,12));At(tools,2,Btn("停止试听","\uE71A",()=>{stop();status.Text="已停止试听";}));
  Action<BankReport> deep=async bank=>{
   if(working)return;
   working=true;int index=selectedBank;stop();status.Text="正在解码两份语音库并比对波形…";refresh();
   try{
    var updated=await Task.Run(()=>Fs.Json().Deserialize<BankReport>(ContentWorker("voices",item,bank,"")));
    if(closed)return;
    Fs.Need(updated.Hash==bank.Hash,"语音库已更换，请重新打开");
    report.Banks[index]=updated;decoded.Add(bank.Hash);status.Text="解码完成。波形差异也可能来自剪辑或音量调整，请结合试听判断。";
   }catch(Exception e){if(!closed)status.Text=e.Message;}
   finally{working=false;if(!closed){offset=0;refresh();}}
  };
  render=()=>{
   if(report==null)return;
   var bank=selectedBank<report.Banks.Count?report.Banks[selectedBank]:null;
   var allRows=bank==null?report.Lines:bank.Clips;
   string filterText=queryBox.Text.Trim();
   var visible=allRows.Where(r=>filterText==""||String.Join(" ",r.Key,r.Label,r.Role,r.Before,r.After,r.Evidence,Manager.TriggerName(r.Key)).IndexOf(filterText,StringComparison.OrdinalIgnoreCase)>=0).ToList();
   total.Text=visible.Count+" 条";int pages=Math.Max(1,(visible.Count+perPage-1)/perPage);
   offset=Math.Min(offset,(pages-1)*perPage);number.Text=(1+offset/perPage)+" / "+pages;
   prev.IsEnabled=offset>0;next.IsEnabled=offset+perPage<visible.Count;
   cards.Children.Clear();scroll.ScrollToTop();
   if(visible.Count==0)cards.Children.Add(Gap(Para(filterText!=""?"没有匹配的记录。":"没有可核实的逐条记录。",Muted),6,10));
   foreach(var clip in visible.Skip(offset).Take(perPage)){
    var panel=new StackPanel();
    var top=GridOf(0,-1);var info=new StackPanel();
    string role=clip.Role=="其他"?"":clip.Role+"    ";
    string title=String.IsNullOrWhiteSpace(clip.Label)?Manager.TriggerName(clip.Key):clip.Label;
    info.Children.Add(T(role+title,14,Light,true));info.Children.Add(Gap(T(clip.Key+"    ·    "+clip.Evidence,12,Muted),0,3));
    At(top,0,info);
    if(bank!=null){
     var actions=H(T(clip.OldSec.ToString("0.00")+"s  →  "+clip.NewSec.ToString("0.00")+"s",12,Muted,false,Mono),
         Gap(Btn("原版","\uE768",()=>play(clip,true,bank)),14,0,6),Btn("模组","\uE768",()=>play(clip,false,bank),true));
     At(top,1,Gap(actions,12));
    }else{
     var action=H(Badge(ContentState(item,clip.Target,clip.MergeField),Blue,Ground));
     if(clip.Index>=0||!String.IsNullOrEmpty(clip.Target)&&clip.Target.EndsWith(".wav",StringComparison.OrdinalIgnoreCase))
      action.Children.Add(Gap(Btn("试听","\uE768",()=>play(clip,false,null)),10));
     At(top,1,action);
    }
    panel.Children.Add(top);
    if(!String.IsNullOrEmpty(clip.Before))panel.Children.Add(Gap(Para((bank==null?"原文    ":"原台词    ")+clip.Before,Muted),0,6));
    if(!String.IsNullOrEmpty(clip.After))panel.Children.Add(Para("替换    "+clip.After,Gold));
    if(bank!=null){
     var related=report.Lines.FirstOrDefault(z=>z.Key==clip.Key&&!String.IsNullOrEmpty(z.After));
     if(related!=null)panel.Children.Add(Para("对应文字 · "+ContentState(item,related.Target,related.MergeField)+"    "+related.After,Gold));
    }
    cards.Children.Add(Gap(Box(panel,Ground,14,10,Edge),0,0,7,7));
   }
  };
  refresh=()=>{
   if(report==null)return;
   tabs.Children.Clear();summary.Children.Clear();
   if(report.Banks.Count==0)selectedBank=0;
   for(int i=0;i<report.Banks.Count+(report.Lines.Count>0||report.Notes.Any()||report.Banks.Count==0?1:0);i++){
    int j=i;
    string title=i<report.Banks.Count?"语音 "+Path.GetFileName(report.Banks[i].Target).Replace("Voice_Default_","").Replace(".assets.bank",""):
        "文字与独立音频  "+report.Lines.Count;
    tabs.Children.Add(Gap(Btn(title,"",()=>{stop();selectedBank=j;offset=0;queryBox.Clear();refresh();},i==selectedBank),0,0,8,4));
   }
   if(selectedBank<report.Banks.Count){
    var bank=report.Banks[selectedBank];
    bool ready=decoded.Contains(bank.Hash);
    var body=new StackPanel();
    if(bank.Error!="")body.Children.Add(Para(bank.Error,Gold));
    else{
     var stat=GridOf(0,-1);
     var cnt=bank.Clips.Count(t=>t.LengthChange);
     var col=new StackPanel();
     col.Children.Add(T(ContentState(item,bank.Target)+"   ·   "+bank.Total.ToString("N0")+" 条录音   ·   时长差 > 50 ms 的有 "+cnt+" 条"+
        (bank.Unknown==0?"":"   ·   未对齐 "+bank.Unknown+" 条"),13,Muted));
     col.Children.Add(Para(bank.Summary==""?"未发现明显时长差异":bank.Summary,Gold,15));
     At(stat,0,col);
     var btn=Btn(ready?"波形已核对":working?"正在核对…":"解码核对","\uE9D9",()=>deep(bank));
     btn.IsEnabled=!ready&&!working;At(stat,1,Gap(btn,12));body.Children.Add(stat);
     foreach(string msg in bank.Overlap)body.Children.Add(Para(msg,Blue,13));
     var plan=rules.FirstOrDefault(d=>d.Slot==bank.Target&&d.Ids.Contains(item.Id)&&!d.History);
     if(plan!=null)body.Children.Add(Para("当前方案 · "+plan.Reason,plan.Blocks?Gold:Blue,13));
     body.Children.Add(Para(ready?"另列出 "+(bank.Clips.Count-cnt)+" 条近等长差异或待核对录音。试听播放各包的源录音。":
       "按录音 ID 对齐。时长只能筛选候选，解码可检查近等长差异和共同槽位的声音。是否共用以方案预检为准。",Muted,12));
    }
    summary.Children.Add(Box(body,Surface,14,8,Edge));
   }else{
    summary.Children.Add(Para("原文取自本机汉化、部署前备份或已核对的插件规则。标为未托管的条目仅供对照，配置项不代表游戏已触发。",Blue));
    if(report.Notes.Any())summary.Children.Add(Para(String.Join("   ",report.Notes.Distinct().Take(3)),Muted,12));
   }
   render();
  };
  if(sample!=null){status.Text="只读对照";refresh();}
  else dialog.Loaded+=async delegate{
   try{
    report=await Task.Run(()=>m.Content(item));
    if(!closed){status.Text="只读对照   ·   无需启动游戏";refresh();}
   }catch(Exception e){if(!closed)status.Text=e.Message;}
  };
  dialog.PreviewKeyDown+=(s,e)=>{
   if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){queryBox.Focus();queryBox.SelectAll();e.Handled=true;}
  };
  Present(dialog);
 }
}
