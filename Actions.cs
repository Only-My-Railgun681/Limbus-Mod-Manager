using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Threading.Tasks;
using Lmm;
partial class Desktop {
 void OpenDir(string path){
  Guard(()=>{Fs.Safe(path);Fs.Need(Directory.Exists(path),"目录尚未创建，首次入库时将自动创建。");Process.Start("explorer.exe","\""+path+"\"");});
 }
 void OpenMod(Mod x){
  Guard(()=>{var path=x.Locked?m.GP(x.IsGuest?"LvbGuest/VisualPlugins":"BepInEx/plugins/"+x.Folder):x.Location;
   OpenDir(File.Exists(path)?Path.GetDirectoryName(path):path);});
 }
 int Ask(string caption,string description,params string[] labels){
  var d=new StackPanel();
  var header=GridOf(4,0);At(header,0,new Border{Background=B(Gold)});At(header,1,Gap(Para(description.Trim(),Light,17),15,2,2,2));
  d.Children.Add(Gap(header,0,0,0,13));
  int answer=-1;
  Window dialog=null;
  for(int i=0;i<labels.Length;i++){
   int k=i;Action choose=()=>{answer=k;dialog.DialogResult=true;};var b=labels[k].StartsWith("删除并")?Danger(labels[k],choose):Btn(labels[k],"",choose,i==0);DecisionButton(b,i==0);
   d.Children.Add(Gap(b,0,6));
  }
  d.Children.Add(Gap(DecisionButton(Btn("取消","",()=>dialog.DialogResult=false,false,true),false),0,8));
  d.Measure(new Size(DecisionWidth-62,double.PositiveInfinity));
  dialog=Dialog(caption,DecisionWidth,DecisionHeight(d.DesiredSize.Height+6),Scroll(d),true);Present(dialog);return answer;
 }
 int AdoptionPrompt(Mod review){
  return Ask("接管前核验",review.Name+"   ·   "+review.Count+" 项   /   "+Fs.Size(review.Bytes)+"\n"+review.Note+
    "\n\n将独立保存安装文件、原缓存及收据。接管后请使用 LMM 管理，避免同时运行原安装器。"+(review.Warnings.Count>0?"\n"+String.Join("\n",review.Warnings):""),"备份并接管","查看全部接管范围");
 }
 async void Adopt(Mod x){
  if(busy||saving||preview)return;
  Mod review;Freeze(true);ProgressText("正在检查已有安装…");
  try{review=await Task.Run(()=>m.Adopt(x.Id,false));}
  catch(Exception ex){Report(ex);return;}
  finally{Freeze(false);Bar();}
  Guard(()=>{
   int pick=AdoptionPrompt(review);
   if(pick==1){Info(review.Name,review.Parts.Select(f=>f.Target));return;}
   if(pick!=0)return;
   Work("正在复制并验证全部备份…",()=>{selected=m.Adopt(x.Id,true).Id;filter=query="";tab=0;return "已接管，游戏文件未改动";});
  });
 }
 void FocusMod(Mod x){
  selected=x.Id;filter=query=tagIn=tagOut=typeFilter="";view=1;chosen.Clear();folder=folderFocus="";Show(0);
  win.UpdateLayout();var b=Descend(rows).OfType<Button>().FirstOrDefault(z=>Equals(z.Tag,"expand:"+selected));if(b!=null)b.BringIntoView();
 }
 void PickReplacement(Mod item,bool folder){
  if(preview||busy||saving||item.Locked||item.Adopted)return;
  string path;
  if(folder)path=Folder();
  else{
   var pick=new Microsoft.Win32.OpenFileDialog{Title="换新版本 · "+Name(item),Filter="模组包|*.zip;*.rar;*.7z;*.tar;*.dll;*.plugin;*.bank;*.json;*.wav;*.mp3;*.ogg;*.flac;__data|全部文件|*.*"};
   if(pick.ShowDialog(win)!=true)return;
   path=pick.FileName;
  }
  if(!String.IsNullOrEmpty(path))Import(new[]{path},item);
 }
 int ReplacementChoice(Mod old,Mod next){
  string version=old.Version!=""&&next.Version!=""&&old.Version!=next.Version?
   ShortName(old.Version)+" → "+ShortName(next.Version)+"\n":"";
  bool newNative=(next.IsGuest||next.IsDirect)&&(!old.Approved||old.Fingerprint!=next.Fingerprint);
  return QuickAsk("换新版本？","「"+ShortName(Name(old))+"」"+(version==""?"已有其他版本。\n":version)+
   "保留顺序、启用状态和组件选择。"+(newNative?"\n新版本的原生 DLL 需另行信任。":""),
   "原版本\n"+old.Name+"\n"+old.Origin+"\n\n新版本\n"+next.Name+"\n"+next.Origin+"\n\n"+next.Note,
   "原位更新","另存入库");
 }
 async void Import(string[] paths,Mod replace=null){
  if(preview||busy||saving||paths==null||paths.Length==0)return;
  int added=0,updated=0,skipped=0,disabled=0,untrusted=0,joined=0,runtimes=0;
  string focus="",note="";var errors=new List<string>();
  ++epoch;Freeze(true);
  try{
   for(int i=0;i<paths.Length;i++){
    string path=paths[i];ProgressText(replace!=null?"正在更新模组…":paths.Length==1?"正在添加模组…":"正在添加 "+(i+1)+" / "+paths.Length+" …");
    try{
     var runtime=await ImportRuntime(path,replace);
     if(runtime!=null){
      note=runtime.Note;if(runtime.Installed)runtimes++;
      if(runtime.Focus!=""){focus=runtime.Focus;if(runtime.Updated)updated++;else added++;}
      else if(!runtime.Installed)skipped++;
      else if(paths.Length==1)tab=2;
      continue;
     }
     var before=m.Db.Items.ToArray();
     Mod check;
     if(Manager.AudioFile(path)){
      var slot=ChooseAudio(path,replace);
      if(slot==null){skipped++;note="已取消添加音频";continue;}
      ProgressText("正在核对音频…");
      string audioId=await Task.Run(()=>ImportClip(path,slot,replace));
      m=await Task.Run(()=>new Manager());
      check=m.Db.Items.Single(x=>x.Id==audioId);
     }else check=await Task.Run(()=>replace==null?m.AddFromDrop(path):m.Update(path,replace.Id));
     var same=before.FirstOrDefault(x=>x.Digest==check.Digest&&x.Kind==check.Kind);
     var item=check;
     bool updating=replace!=null,enableNative=replace==null,reviewed=false;
     if(same!=null){
      skipped++;if(focus=="")focus=same.Id;
      note="已在库中 · "+ShortName(Name(same));
      if(paths.Length==1&&replace==null&&!same.Active&&!same.Blocked&&(String.IsNullOrEmpty(same.AudioOwner)||m.AudioSlots().Any(s=>s.Active&&s.Owner==same.AudioOwner&&s.Target==same.Parts[0].Target))){
       if((same.IsDirect||same.IsGuest)&&!same.Approved){
        if(!ConfirmNative(same,true))continue;
        await Task.Run(()=>m.Trust(same.Id,same.Fingerprint));
       }else if(QuickAsk("已在模组库中","「"+ShortName(Name(same))+"」已添加，是否启用？","","启用",null,"保持关闭")!=0)continue;
       await Task.Run(()=>m.Toggle(same.Id,true));note="已启用 · 等待部署";
      }
      continue;
     }
     if(replace==null&&!m.Db.Items.Contains(check)){
      var candidates=before.Where(x=>!x.Adopted&&Manager.SameFamily(x,check)).ToList();
      if(candidates.Count!=1){
       skipped++;note="已有多个版本，请右键旧模组换新版本";continue;
      }
      var old=candidates[0];
      int choice=check.Blocked?1:ReplacementChoice(old,check);
      if(choice<0){skipped++;continue;}
      updating=choice==0;enableNative=false;reviewed=true;
      item=await Task.Run(()=>m.FinishDrop(path,updating?old.Id:null,check.Digest));
     }
     bool linked=!String.IsNullOrEmpty(item.SoundOrigin)&&before.Any(z=>z.Id==item.Id&&String.IsNullOrEmpty(z.SoundOrigin));
     if(linked)joined++;else if(updating)updated++;else added++;
     if(focus=="")focus=item.Id;
     bool native=(item.IsDirect||item.IsGuest)&&!item.Approved&&!item.Blocked;
     if(native&&!reviewed&&paths.Length==1&&ConfirmNative(item,enableNative)){
      await Task.Run(()=>{m.Trust(item.Id,item.Fingerprint);if(enableNative)m.Toggle(item.Id,true);});
     }
     if(native&&!item.Approved)untrusted++;else if(!item.Active)disabled++;
     note=item.WarnHook&&!item.Blocked?"检测到原生挂钩或 FMOD Stop，可能与其他插件冲突 · 请核对来源后自行启用":item.Blocked?"已入库 · 此包暂不能启用":
      native&&!item.Approved?(updating?"已更新":"已入库")+" · 原生组件待信任":
      linked?"已合并皮肤和语音 · 可分别开关":updating?"已换新版本 · 保留原有选择":
      !item.Active?(!String.IsNullOrEmpty(item.AudioOwner)?"已入库 · 请先启用原模组和音频组件":"已入库 · 未启用"):item.Kind=="汉化"?"已添加 · 展开勾选汉化内容":"已添加并启用 · 等待部署";
    }catch(Exception ex){errors.Add(Path.GetFileName(path)+"\n"+ex.Message);}
   }
  }finally{Freeze(false);}
  if(paths.Length>1)note=String.Join(" · ",new[]{runtimes>0?"已安装 "+runtimes+" 份前置":null,added>0?"已添加 "+added+" 个":null,updated>0?"已更新 "+updated+" 个":null,
    joined>0?"已合并 "+joined+" 组分包":null,untrusted>0?untrusted+" 个待信任":null,disabled>0?disabled+" 个未启用":null,skipped>0?"跳过 "+skipped+" 个":null}.Where(s=>s!=null));
  if(errors.Any()){
   string reason=errors.Count==1?errors[0].Split('\n').Skip(1).FirstOrDefault():"请检查这些文件的格式和版本。";
   QuickAsk(errors.Count+" 项未能添加",reason!=null&&reason.Length<=75?reason:"请查看文件名与失败原因。",String.Join("\n\n",errors),"知道了",null,null);
   if(note=="")note="尚未添加新模组";
  }
  if(focus!=""){selected=focus;tab=0;view=1;filter=query=typeFilter=tagIn=tagOut=folder=folderFocus=loaderFocus="";}
  if(runtimes+added+updated==0&&focus==""&&errors.Count==0){notice=note;Bar();return;}
  Work("正在刷新模组库…",()=>note,focus);
 }
 void Undo(){
  if(Confirm("将当前方案的启用项、组件与冲突选择恢复为上次部署状态？已入库的版本和分组不变，不改动游戏文件。"))
   Work("还原方案…",()=>{m.Undo();return "已撤销未部署改动";});
 }
 UIElement BuildPrereqsContent(out int missingCount,Action closeAction,Action openLoaders){
  var users=all.Where(x=>x.Active).ToList();
  var modDeps=users.Where(x=>!x.Loader).ToList();
  var names=modDeps.SelectMany(x=>Manager.Dependencies(x,m.Db.Current,scan)).Distinct(Fs.Eq).ToList();
  var root=new DockPanel();
  var head=new StackPanel();
  head.Children.Add(T("当前方案  ·  "+m.Db.Selected+"    （已启用 "+modDeps.Count+" 个模组）",13,Muted,true));
  DockPanel.SetDock(head,Dock.Top);root.Children.Add(Gap(head,0,0,0,12));
  int missing=0;
  var list=new StackPanel();
  if(names.Count==0){
   list.Children.Add(Box(Para("当前方案未声明额外前置。",Muted,13),Dark,14,12,Edge));
  }else{
   foreach(var dep in names){
    bool ok=Manager.Meets(dep,scan,users,m.Db.Current);
    if(!ok)missing++;
    var reqBy=modDeps.Where(md=>Manager.Dependencies(md,m.Db.Current,scan).Contains(dep,Fs.Eq)).Select(md=>md.Name).ToArray();
    var row=GridOf(78,0);
    var pill=Badge(ok?"已满足":"缺少",ok?Blue:Bad,ok?"#132234":"#2E1619");
    At(row,0,pill);
    var info=new StackPanel();
    info.Children.Add(T(dep,14,Light,true));
    if(reqBy.Length>0)info.Children.Add(Gap(T("依赖来源："+String.Join("、",reqBy.Take(4))+(reqBy.Length>4?" 等 "+reqBy.Length+" 项":""),12,Muted),0,3));
    At(row,1,Gap(info,10,0,0,0));
    list.Children.Add(Gap(Box(row,Dark,14,11,Edge),0,0,0,6));
   }
  }
  var blocking=rules.Where(d=>d.Blocks).ToList();
  if(scan.Issues.Count>0||blocking.Count>0){
   list.Children.Add(Gap(T("环境与冲突提醒",13,Gold,true),0,12,0,6));
   foreach(var issue in scan.Issues){
    var row=GridOf(78,0);At(row,0,Badge("环境",Bad,"#2E1619"));At(row,1,Gap(Para(issue,Light,13),10,0,0,0));
    list.Children.Add(Gap(Box(row,Dark,14,9,Edge),0,0,0,6));
   }
   foreach(var d in blocking){
    var row=GridOf(78,0);At(row,0,Badge("冲突",Gold,"#2B2412"));At(row,1,Gap(Para(d.Reason+"    ·    "+d.Slot,Light,13),10,0,0,0));
    list.Children.Add(Gap(Box(row,Dark,14,9,Edge),0,0,0,6));
   }
  }
  var bar=GridOf(0,-1);
  string summary=missing>0?"缺少 "+missing+" 项前置，请前往加载器页核查。":blocking.Count+scan.Issues.Count>0?"前置已齐备，但仍有环境或冲突项待处理。":"所有声明前置均已满足。";
  At(bar,0,T(summary,13,missing>0?Bad:blocking.Count+scan.Issues.Count>0?Gold:Blue,true));
  var btns=H();
  if(openLoaders!=null&&missing>0)btns.Children.Add(Gap(Btn("前往加载器","\uE950",openLoaders,true),0,0,8));
  var closeBtn=Btn("关闭","",closeAction,missing==0);closeBtn.Width=88;btns.Children.Add(closeBtn);
  At(bar,1,Gap(btns,12,0,0,0));
  DockPanel.SetDock(bar,Dock.Bottom);root.Children.Add(Gap(bar,0,14,0,0));
  root.Children.Add(Scroll(list));
  missingCount=missing;
  return root;
 }
 void Prereqs(){
  Window dialog=null;int missing;
  var content=BuildPrereqsContent(out missing,()=>{if(dialog!=null)dialog.Close();},()=>{if(dialog!=null)dialog.Close();Show(2);});
  dialog=Dialog("检查前置    /    "+m.Db.Selected,640,440,content);
  Present(dialog);
 }
}
