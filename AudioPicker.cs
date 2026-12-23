using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Lmm;

partial class Desktop {
 sealed class AudioEntry {
  public AudioSlot Slot;
  public string FileName {get{return Path.GetFileName(Slot.Target);}}
  public string Info {get{return Slot.ModName+"   ·   "+Slot.Target.Substring("BepInEx/plugins/".Length);}}
  public string Description {get{return Slot.ModName+"\n"+Slot.Target;}}
  public string State {get{return Slot.Active?"原槽位已启用":"原槽位未启用";}}
  public string Color {get{return Slot.Active?Blue:Muted;}}
 }
 string ImportClip(string path,AudioSlot slot,Mod replace){
  Func<string,string> quote=value=>{
   Fs.Need(!String.IsNullOrEmpty(value)&&value.IndexOfAny(new[]{'"','\r','\n'})<0&&!value.EndsWith("\\"),"音频路径无效");
   return "\""+value+"\"";
  };
  string args="audio-import "+quote(Fs.Full(path))+" "+quote(slot.Owner)+" "+quote(slot.Target)+
   (replace==null?" --confirm":" "+quote(replace.Id));
  return Fs.Json().Deserialize<Mod>(RunWorker(args)).Id;
 }
 AudioSlot ChooseAudio(string path,Mod replace){
  var slots=m.AudioSlots().Where(s=>s.Accepts(path)).ToList();
  if(replace!=null){
   slots.RemoveAll(s=>s.Owner!=replace.AudioOwner||replace.Parts.Count!=1||s.Target!=replace.Parts[0].Target);
   Fs.Need(slots.Count==1,"更新独立音频须保留原模组、槽位和兼容格式。更换目标时请重新拖入。");
   return slots.Single();
  }
  Fs.Need(slots.Count>0,"没有匹配的槽位。请先导入含 WAV 或同格式音频的 BepInEx 模组。暂不支持写入原版 FMOD 语音库。");
  Window dialog=null;
  var panel=new DockPanel{Resources=win.Resources};
  var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
  var title=T("导入   "+Path.GetFileName(path),17,Light,true);title.ToolTip=path;
  top.Children.Add(title);
  top.Children.Add(Para("可替换模组中的同格式录音，或转为 WAV。暂不支持重编码写入原版 FMOD .assets.bank。",Muted,13));
  var tools=GridOf(-1,0,-1);
  var search=new TextBox{FontSize=15,Height=38,MaxLength=120};
  var count=T("",13,Muted);
  At(tools,0,Gap(T("搜模组或文件名",14,Light,true),0,0,12));At(tools,1,search);At(tools,2,Gap(count,14));
  top.Children.Add(Gap(tools,0,10,0,12));
  var entries=slots.Select(s=>new AudioEntry{Slot=s}).ToList();
  var list=new ListBox{ItemTemplate=(DataTemplate)win.FindResource("AudioSlotContent"),Background=B(Ground),BorderThickness=new Thickness(0),
    ItemContainerStyle=(Style)win.FindResource("AudioSlotRow")};
  ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
  var footer=GridOf(0,-1,-1);DockPanel.SetDock(footer,Dock.Bottom);
  var help=T("先选择要替换的录音",14,Muted);
  var ok=DecisionButton(Btn("添加替换","",()=>dialog.DialogResult=true,true),true);
  At(footer,0,Gap(help,0,0,12));
  At(footer,1,Gap(DecisionButton(Btn("取消","",()=>dialog.DialogResult=false),false),0,0,12));At(footer,2,ok);
  panel.Children.Add(Gap(footer,0,18));panel.Children.Add(list);
  Func<AudioSlot> choice=()=>list.SelectedItem==null?null:((AudioEntry)list.SelectedItem).Slot;
  Action update=()=>{
   var slot=choice();ok.IsEnabled=slot!=null;ok.Opacity=slot==null?.45:1;
   help.Text=slot==null?"先选择要替换的录音":slot.Active?"添加后启用，部署时生效":"原组件未启用，先添加到库";
   help.ToolTip=slot==null?null:slot.Target;
  };
  Action filterRows=()=>{
   string term=search.Text.Trim();list.SelectedItem=null;
   var found=term==""?entries:entries.Where(e=>e.Description.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0).ToList();
   count.Text=found.Count==0?"无匹配结果":found.Count+" 个槽位";
   list.ItemsSource=found;
   if(found.Count>0)list.ScrollIntoView(found[0]);
   update();
  };
  list.SelectionChanged+=delegate{update();};
  search.TextChanged+=delegate{filterRows();};filterRows();
  dialog=Dialog("选择要替换的音频",Math.Min(780,(int)SystemParameters.WorkArea.Width-32),DecisionHeight(Math.Min(510,235+slots.Count*64)),panel,true);
  dialog.ContentRendered+=delegate{search.Focus();};
  return Present(dialog)==true?choice():null;
 }
}
