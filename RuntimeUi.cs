using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using Lmm;

partial class Desktop {
 void RuntimeMenu(){
  var menu=new ContextMenu{Resources=win.Resources,FontFamily=win.FontFamily};
  Action<string,Action> add=(name,act)=>{var item=Entry(name);item.Click+=delegate{act();};menu.Items.Add(item);};
  add("安装前置 ZIP 或 LVH 宿主…",()=>{
   var d=new Microsoft.Win32.OpenFileDialog{Title="选择 BepInEx 前置 ZIP 或原版 LVH 宿主",Filter="前置包或原版宿主|*.zip;winhttp.dll;winhttp_alt.dll"};
   if(d.ShowDialog(win)==true)Import(new[]{d.FileName});
  });
  add("从文件夹导入…",PickFolder);
  if(scan.RuntimeBuild!="")add("卸载托管的 BepInEx…",()=>RemoveRuntime("bep"));
  if(scan.RuntimeSlot!=""&&!scan.RuntimeMigrated&&!scan.ManagedHost&&!scan.ExternalState&&scan.ParkedMode=="")add("卸载独立 LVH 宿主…",()=>RemoveRuntime("lvh"));
  PresentMenu(menu);
 }
 int RuntimePrompt(RuntimeOffer r,string mod){
  string title=r.Remove?"卸载此前置？":r.Moving?"保留 LVH 并接入 BepInEx？":r.Mixed?"模组和前置一起安装？":r.Action+"此前置？";
  string message=(mod==""?"":mod+"\n")+r.Product+"\n"+r.Message+
   (r.Remove?"\n保留外部插件和个人配置。":"\n前置含可执行文件，请只安装可信来源。");
  return QuickAsk(title,message,r.Details,r.Remove?"确认卸载":r.Mixed?"一起安装":r.Action=="安装"?"信任并安装":r.Action,r.Mixed?"仅添加模组":null);
 }
 async void SwitchLoader(string mode){
  if(preview||saving||busy)return;
  RuntimeOffer offer;
  ++epoch;Freeze(true);ProgressText("正在核对加载器入口…");
  try{
   offer=await Task.Run(()=>m.PreviewSwitch(mode));
   if(offer.Count==0){notice=offer.Message;return;}
   string title=mode=="none"?"临时停用加载器？":mode=="lvh"?"仅用原版 LVH？":"恢复 BepInEx？";
   string btn=mode=="none"?"临时停用":mode=="lvh"?"确认切换":"使用此加载器";
   if(QuickAsk(title,offer.Message,offer.Details,btn)!=0)return;
  }catch(Exception e){Report(e);return;}
  finally{Freeze(false);Bar();}
  Work("正在切换加载器…",()=>m.ApplySwitch(mode,offer.Key));
 }
 async void RemoveRuntime(string kind){
  if(preview||saving||busy)return;
  RuntimeOffer review;
  ++epoch;Freeze(true);ProgressText("核对托管前置和原件…");
  try{
   review=await Task.Run(()=>m.RemovePreview(kind));
   if(RuntimePrompt(review,"")!=0)return;
  }
  catch(Exception e){Report(e);return;}
  finally{Freeze(false);Bar();}
  Work("正在撤回前置…",()=>m.AcceptRuntime(null,kind,review.Key));
 }
 sealed class RuntimeResult {
  public string Note="",Focus="";
  public bool Installed,Updated;
 }
 async Task<RuntimeResult> ImportRuntime(string path,Mod replace){
  var offer=await Task.Run(()=>m.ReviewRuntime(path));
  if(offer==null||offer.Count==0&&offer.Mixed)return null;
  Fs.Need(replace==null||offer.Mixed,"前置不能替换模组，请直接拖入窗口");
  var result=new RuntimeResult();
  if(offer.Count==0){result.Note=offer.Message;return result;}
  Mod mod=null,old=null,same=null;
  string summary="";
  if(offer.Mixed){
   mod=await Task.Run(()=>m.InspectPackage(path));
   Fs.Need(!mod.Blocked&&mod.Kind=="BepInEx"&&mod.Guids.Count>0,"整合包内未能核实托管模组，未安装前置");
   same=m.Db.Items.FirstOrDefault(x=>x.Kind==mod.Kind&&x.Digest==mod.Digest);
   var matches=m.Db.Items.Where(x=>!x.Adopted&&Manager.SameFamily(x,mod)).ToArray();
   Fs.Need(replace!=null||same!=null||matches.Length<=1,"模组已有多个版本，请右键选择要换新的版本");
   old=replace??(matches.Length==1?matches[0]:null);
   Fs.Need(old==null||Manager.SameFamily(old,mod),"此整合包不是同一模组");
   summary="「"+ShortName(mod.Name)+"」"+(same!=null?"已入库":old!=null?"将原位更新，保留选择":"将添加到模组库");
   offer.Details=summary+"\n模组仍需部署后生效。安装脚本不会运行。\n\n"+offer.Details;
  }
  int answer=RuntimePrompt(offer,summary);
  if(answer<0){result.Note="已取消安装";return result;}
  if(mod!=null){
   ProgressText("核对整合包中的模组…");
   var item=same??await Task.Run(()=>m.FinishDrop(path,old==null?null:old.Id,mod.Digest));
   result.Focus=item.Id;result.Updated=old!=null&&same==null;
   result.Note=same!=null?"模组已在库中":old==null?"已添加模组":"已更新模组";
  }
  if(answer==0){
   ProgressText("正在备份并安装前置…");
   try{result.Note=await Task.Run(()=>m.AcceptRuntime(path,null,offer.Key));}
   catch(Exception e){if(mod!=null&&same==null)throw new InvalidOperationException(result.Note+"，前置安装未完成。"+e.Message,e);throw;}
   result.Installed=true;
  }
  if(mod!=null&&same==null){
   if(old==null)await Task.Run(()=>m.Toggle(result.Focus,true));
   result.Note+=" · 模组待部署";
  }
  return result;
 }
}
