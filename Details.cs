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

 readonly HashSet<string> foldedOptions=new HashSet<string>();
 readonly HashSet<string> expandedOptions=new HashSet<string>();
 readonly Dictionary<string,double> dialogOffsets=new Dictionary<string,double>();
 string popupId="";
 ScrollViewer popupScroll;
 bool GroupExpanded(string key){return preview?!foldedOptions.Contains(key):expandedOptions.Contains(key);}
 void SetGroupExpanded(string key,bool open){
  if(preview){if(open)foldedOptions.Remove(key);else foldedOptions.Add(key);}
  else{if(open)expandedOptions.Add(key);else expandedOptions.Remove(key);}
 }
 string Collision(Mod x,Option o){
  var targets=x.Parts.Where(p=>(String.IsNullOrEmpty(p.Variant)||p.Variant==o.Id)&&o.Targets.Any(t=>t.EndsWith("/")?p.Target.StartsWith(t, StringComparison.OrdinalIgnoreCase):Fs.Eq.Equals(t,p.Target))).ToList();
  if(o.Group=="FMOD 语音"||o.Group.StartsWith("语音版本 · ")||o.Group=="零协会汉化"){
   if(!x.Active||!Manager.On(m.Db.Current,x,o.Id))return "";
   var relevant=rules.Where(d=>d.Ids.Contains(x.Id)&&targets.Any(t=>t.Target==d.Slot||t.Target==d.Parent)).ToList();
   var blocked=relevant.FirstOrDefault(d=>d.Blocks);
   if(blocked!=null)return blocked.Parent!=""?"有条目待选择，见冲突页":blocked.Reason;
   var share=relevant.FirstOrDefault(d=>d.State=="整库共用");
   return share!=null?"共用「"+NameOf(share.Next,"已核对版本")+"」的整套语音":relevant.Any(d=>d.State=="合并")?"按条目合并，详见预检":"";
  }
  var shared=rules.FirstOrDefault(d=>d.State=="共用"&&d.Ids.Contains(x.Id)&&targets.Any(t=>t.Target==d.Slot));
  if(shared!=null&&x.Active&&Manager.On(m.Db.Current,x,o.Id))return shared.Reason.StartsWith("共用")?shared.Reason:"共用相同文件";
  var hit=Mods().Where(z=>z.Id!=x.Id&&z.Active).FirstOrDefault(z=>targets.Any(p=>z.Locked&&z.Claims.Any(k=>Fs.Eq.Equals(k,p.Target))||Manager.Enabled(z,m.Db.Current).Any(v=>Fs.Eq.Equals(v.Target,p.Target)&&v.Hash!=p.Hash)));
  if(hit==null)return "";
  return (Manager.On(m.Db.Current,x,o.Id)&&x.Active?"与 ":"启用后与 ")+Name(hit)+" 冲突";
 }
 FrameworkElement OptionTile(Mod x,Option o,bool mini,int width,int height){
  bool on=!x.Locked&&Manager.On(m.Db.Current,x,o.Id);string warn=Collision(x,o);
  var p=new StackPanel();var artbox=new Grid{Height=width-16,Background=B(Surface),ClipToBounds=true};
  var proj=x.Art=="sin"&&o.Id=="cards"?Picture("sin-projection"):null;
  if(proj!=null)artbox.Background=new ImageBrush(proj){Stretch=Stretch.UniformToFill};
  else if(o.Id=="voice"||o.Id=="music"||o.Targets.Any(t=>t.EndsWith(".wav")||t.EndsWith(".bank")))artbox.Children.Add(Wave());else artbox.Children.Add(Portrait(x,true));
  FrameworkElement mark=x.Locked?Box(T("只读",11,Light),"#D0121519",4,2):Box(Glyph(on?"\uE73E":"",Ink,14),on?Gold:Ground,3,3,on?Gold:Muted);
  mark.HorizontalAlignment=HorizontalAlignment.Right;mark.VerticalAlignment=VerticalAlignment.Top;artbox.Children.Add(Gap(mark,0,4,4));p.Children.Add(artbox);
  var title=T(o.Name,o.Name.StartsWith("Voice_Default_")?12:13,Light,true);title.ToolTip=o.Name;p.Children.Add(Gap(title,1,6,0,3));
  if(o.Description!="")p.Children.Add(T(o.Description,12,Muted));
  p.Children.Add(T(OptionInfo(x,o),12,Muted,false,Mono));
  if(warn!=""){var warning=Para(warn,Gold,12);warning.MaxHeight=38;warning.ToolTip=warn;p.Children.Add(warning);}
  var body=Box(p,Ground,7,7,on?Gold:Edge);body.Width=width;body.Height=height;
  body.Tag=x.Locked?"preview":on?"checked":"unchecked";
  if(x.Locked){body.ToolTip="外部只读，接管后可更改";return body;}
  var btn=ButtonOf(body,()=>{if(!on||!o.Single)Edit(r=>Manager.SetFeature(r.Profile,x,o.Id,!on));});btn.Width=width+2;btn.Height=height+2;btn.Tag="component:"+o.Id;btn.BorderThickness=new Thickness(0);btn.Padding=new Thickness(0);
  btn.IsEnabled=x.Active&&!x.Blocked;btn.ToolTip=(!x.Active?"请先启用模组":o.Name+"   "+warn)+"\n"+Manager.ComponentHint(x,o);ToolTipService.SetShowOnDisabled(btn,true);
  btn.MouseEnter+=delegate{body.BorderBrush=B(on?"#FFE683":Blue);};btn.MouseLeave+=delegate{body.BorderBrush=B(on?Gold:Edge);};return btn;
 }
 FrameworkElement PluginSwitch(Mod x,Option opt){
  bool on=Manager.On(m.Db.Current,x,opt.Id);
  var row=GridOf(32,0,-1);
  var mark=Box(Glyph(on?(opt.Single?"\uE91F":"\uE73E"):"",Ink,13),on?Gold:Ground,3,3,on?Gold:Muted);
  if(opt.Single)mark.CornerRadius=new CornerRadius(11);
  mark.Width=21;mark.Height=21;mark.HorizontalAlignment=HorizontalAlignment.Left;mark.VerticalAlignment=VerticalAlignment.Center;
  At(row,0,mark);
  var text=new StackPanel();
  text.Children.Add(T(opt.Name,14,on?Light:Muted,true));
  string nativeSub=Manager.NativeSubtitle(x,opt);
  var files=opt.Targets.Where(s=>s.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)).Select(s=>Path.GetFileName(s)).ToList();
  string note=String.Join("  ·  ",files);
  if(nativeSub!="")note=files.Count>0?note+"   ·   "+nativeSub:nativeSub;
  else if(note=="")note=opt.Description!=""?opt.Description:(opt.Group=="Unity 皮肤"?"Unity 皮肤缓存替换":opt.Group);
  if(opt.Group=="零协会汉化")note="自动合并文字，互不覆盖";
  string conflict=Collision(x,opt);
  string links=String.Join("、",x.Options.Where(t=>opt.Linked.Contains(t.Id)||opt.Requires.Contains(t.Id)).Select(t=>t.Name));
  if(links!="")note+="   ·   依赖 "+links;
  var subText=T(note,12,Muted);subText.ToolTip=note;text.Children.Add(subText);
  if(conflict!="")text.Children.Add(Para(conflict,conflict.StartsWith("共用")||conflict.StartsWith("按条目")?Blue:Gold,12));
  At(row,1,text);
  At(row,2,Gap(T(OptionInfo(x,opt),12,Muted,false,Mono),10));
  var plate=Box(row,Ground,11,7,Edge);
  plate.Tag=on?"checked":"unchecked";
  var btn=ButtonOf(plate,()=>{if(!on||!opt.Single)Edit(r=>Manager.SetFeature(r.Profile,x,opt.Id,!on));});
  btn.Style=(Style)win.FindResource("PlainBtn");btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
  btn.Padding=Pad(0,0);btn.BorderThickness=new Thickness(0);btn.Tag="component:"+opt.Id;
  btn.IsEnabled=x.Active&&!x.Blocked;
  btn.ToolTip=(x.Active?"":"请先启用模组\n")+opt.Name+"\n"+Manager.ComponentHint(x,opt);
  ToolTipService.SetShowOnDisabled(btn,true);
  System.Windows.Automation.AutomationProperties.SetName(btn,opt.Name+(on?" · 已开启":" · 已关闭"));
  btn.MouseEnter+=delegate{plate.BorderBrush=B(Blue);};btn.MouseLeave+=delegate{plate.BorderBrush=B(Edge);};
  return btn;
 }
 FrameworkElement ComponentList(Mod x,bool mini){
  var opts=Options(x);var content=new StackPanel();int count=opts.Count(t=>Manager.On(m.Db.Current,x,t.Id));
  if(opts.Count==0){content.Children.Add(Para("此模组没有可选内容，启用后全部加载。",Muted,13));return Gap(content,mini?52:0,5,0,10);}
  var groups=opts.GroupBy(o=>o.Group).ToList();
  bool anyCollapsed=groups.Any(g=>!GroupExpanded(x.Id+"/"+g.Key));
  var headerRow=GridOf(0,-1);
  if(!mini)At(headerRow,0,T("可选内容 · "+(x.Locked?"外部只读":"已选 "+count+" / "+opts.Count),14,Light,true));
  if(groups.Count>0){
   var allBtn=ButtonOf(T(anyCollapsed?"全部展开":"全部折叠",13,Blue,true),()=>{
    foreach(var g in groups)SetGroupExpanded(x.Id+"/"+g.Key,anyCollapsed);
    signatures.Remove(x.Id);rowPool.Remove(x.Id);
    if(PopupOpen)PaintPopup();else RenderRows();
   });
   allBtn.Style=(Style)win.FindResource("PlainBtn");
   allBtn.HorizontalAlignment=HorizontalAlignment.Right;
   allBtn.Padding=Pad(4,2);
   allBtn.Tag="toggle-groups:"+x.Id;
   System.Windows.Automation.AutomationProperties.SetName(allBtn,anyCollapsed?"全部展开":"全部折叠");
   At(headerRow,1,allBtn);
  }
  if(!mini||groups.Count>0)content.Children.Add(Gap(headerRow,0,mini?0:4,0,mini?4:6));
  bool realArt=!String.IsNullOrEmpty(x.CoverPreview)||(x.Art=="sin"||x.Art=="tear"||x.Art=="bari")&&Picture(x.Art)!=null;
  foreach(var group in groups){
   string key=x.Id+"/"+group.Key;bool open=GroupExpanded(key);
   var list=group.ToList();
   var picked=list.Where(o=>Manager.On(m.Db.Current,x,o.Id)).ToList();
   bool single=list[0].Single;bool groupOn=picked.Count>0;
   Action toggleGroup=()=>{
    SetGroupExpanded(key,!open);
    signatures.Remove(x.Id);rowPool.Remove(x.Id);
    if(PopupOpen)PaintPopup();else RenderRows();
   };
   var chevron=ButtonOf(Gap(Glyph(open?"\uE70D":"\uE76C",Muted,11),0,0,7),toggleGroup);
   chevron.Style=(Style)win.FindResource("PlainBtn");chevron.Padding=Pad(0,3);chevron.VerticalAlignment=VerticalAlignment.Center;
   var rowItems=new List<UIElement>();
   rowItems.Add(chevron);
   if(!x.Locked&&!single){
    var gsw=Switch(groupOn,()=>Edit(r=>{foreach(var o in list)Manager.SetFeature(r.Profile,x,o.Id,!groupOn);}),x.Blocked);
    gsw.IsEnabled=x.Active&&!x.Blocked;gsw.Opacity=x.Active?1:.45;gsw.VerticalAlignment=VerticalAlignment.Center;
    rowItems.Add(Gap(gsw,0,0,10,0));
   }
   var labelParts=new List<UIElement>();
   labelParts.Add(T(group.Key==""?"附加内容":group.Key,14,Light,true));
   labelParts.Add(Gap(T(single?"单选":"可多选",12,Muted),10));
   if(!x.Locked){
    if(!open&&picked.Count==1)labelParts.Add(Gap(T("已选: "+ShortName(picked[0].Name),12,Blue),10));
    else if(!open||!single)labelParts.Add(Gap(T("·  已选 "+picked.Count+" / "+list.Count,12,picked.Count>0?Blue:Muted),10));
   }
   var labelBtn=ButtonOf(H(labelParts.ToArray()),toggleGroup);
   labelBtn.Style=(Style)win.FindResource("PlainBtn");labelBtn.HorizontalAlignment=HorizontalAlignment.Left;labelBtn.Padding=Pad(0,3);
   rowItems.Add(labelBtn);
   var head=H(rowItems.ToArray());
   content.Children.Add(Gap(head,0,4,0,4));
   if(!open)continue;
   if(!x.Locked&&(mini||!realArt||group.Key=="原版 LVH"||group.Key=="Unity 皮肤"||group.Key=="FMOD 语音"||group.Key.StartsWith("语音版本 · ")||
       x.Managed.Any()&&list.All(t=>t.Targets.Any(k=>k.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)))||
       x.IsDirect&&x.Options.Count>=5&&x.Options.Any(o=>o.Group=="零协会汉化"||o.Id=="lvh-lh10512_fx"))){
    if(single&&group.Key.StartsWith("语音版本 · ")){
     var pair=list.SelectMany(o=>o.Targets).Distinct(Fs.Eq).ToList();
     var current=m.Installed.Files.Where(r=>pair.Contains(r.Target,Fs.Eq)).ToList();
     var shared=m.Db.Items.FirstOrDefault(other=>other.Id!=x.Id&&current.Any(r=>r.Includes(other.Id)));
     if(shared!=null){
      var same=list.FirstOrDefault(o=>o.Targets.Count==2&&o.Targets.All(k=>current.Any(r=>r.Target==k&&x.Parts.Any(p=>p.Variant==o.Id&&p.Target==k&&p.Hash==r.Hash))));
      string tip=same!=null?"选择「"+same.Name+"」可沿用已部署的语音。":"仅所选版本参与合并，请在部署前预览差异。";
      content.Children.Add(Gap(Para("「"+shared.Name+"」也使用这组语音。"+tip,Blue,12),22,2,5,4));
     }
    }
    foreach(var opt in list)content.Children.Add(Gap(PluginSwitch(x,opt),22,2,5,2));
    continue;
   }
   var wrap=new WrapPanel();int w=mini?(compact?136:154):(compact||low?169:194);
   int h=(w-16)+65+(list.Any(o=>o.Description!="")?18:0)+(list.Any(o=>Collision(x,o)!="")?39:0);
   foreach(var opt in list)wrap.Children.Add(Gap(OptionTile(x,opt,mini,w,h),0,5,9,5));
   content.Children.Add(Gap(wrap,22,2,0,2));
  }
  if(mini){
   var enabledFiles=Manager.Enabled(x,m.Db.Current).ToList();
   content.Children.Add(Gap(Para(x.Locked?"只读预览  ·  "+Total(x):"已选 "+count+" 项  ·  "+(x.Active?"部署 "+enabledFiles.Count+" 个文件 ("+Fs.Size(Amount(x,m.Db.Current))+")":"停用 · 本次不部署"),Blue,13),0,8));
  }
  return Gap(content,mini?45:0,mini?3:12,10,16);
 }
 void ShowCompactManifest(string heading,string badge,string bodyText){
  Window dialog=null;
  var main=new DockPanel();
  var close=Btn("关闭","",()=>{if(dialog!=null)dialog.Close();});close.Width=92;close.HorizontalAlignment=HorizontalAlignment.Left;
  var foot=new StackPanel();foot.Children.Add(Gap(Line(),0,0,0,14));foot.Children.Add(close);
  DockPanel.SetDock(foot,Dock.Bottom);main.Children.Add(Gap(foot,0,12,0,0));
  var content=new StackPanel();
  content.Children.Add(Gap(Line(),0,0,0,14));
  var plate=Box(T(badge,11,Ink,true,Mono),Gold,8,1);plate.HorizontalAlignment=HorizontalAlignment.Left;content.Children.Add(Gap(plate,0,0,0,10));
  var copy=Copyable(bodyText,14,Light,false,false);content.Children.Add(copy);
  main.Children.Add(Scroll(content));
  dialog=Dialog(heading,680,Math.Min(500,Math.Max(260,210+bodyText.Length/42*22)),main);
  Present(dialog);
 }
 void Zoom(Mod x){
  if(x==null)return;
  bool realArt=!String.IsNullOrEmpty(x.CoverPreview)||(x.Art=="sin"||x.Art=="tear"||x.Art=="bari")&&Picture(x.Art)!=null;
  if(!realArt&&Options(x).Count==0&&x.Identities.Count==0){
   ShowCompactManifest(Name(x),x.Description!=""?"作者说明":"模组说明",InfoText(x)+"\n\n前置："+string.Join("  ·  ",Manager.Dependencies(x,m.Db.Current,scan).DefaultIfEmpty("无额外要求")));
   return;
  }
  popupId=x.Id;var grid=Find<Grid>("Modal");grid.Visibility=Visibility.Visible;grid.Focusable=true;grid.Focus();PaintPopup();
 }
 void ClosePopup(){
  Find<Grid>("Modal").Children.Clear();Find<Grid>("Modal").Visibility=Visibility.Collapsed;popupId="";popupScroll=null;Keyboard.ClearFocus();
 }
 void PopupNext(int delta){
  if(!visible.Any())return;int i=visible.FindIndex(z=>z.Id==popupId);var x=visible[(i+delta+visible.Count)%visible.Count];
  SelectRow(x,ModifierKeys.None);popupId=x.Id;PaintPopup();Reveal();
 }
 void PaintPopup(){
  var grid=Find<Grid>("Modal");var x=all.FirstOrDefault(z=>z.Id==popupId);if(x==null){ClosePopup();return;}
  if(popupScroll!=null&&popupScroll.ActualHeight>0)dialogOffsets[(string)popupScroll.Tag]=popupScroll.VerticalOffset;
  grid.Children.Clear();int width=(int)Math.Min(1070,LayoutWidth-110),height=(int)Math.Min(732,LayoutHeight-96);
  var outer=new Grid();var main=new DockPanel();outer.Children.Add(main);
  int size=height<650?147:196;
  var head=GridOf(size+22,0);var pic=x.Art=="voice"&&x.CoverPreview==""?Wave():Portrait(x);pic.Height=pic.Width=size;pic.VerticalAlignment=VerticalAlignment.Center;
  var artFrame=Box(pic,Ground,0,0,Edge);artFrame.Width=artFrame.Height=size+2;artFrame.HorizontalAlignment=HorizontalAlignment.Left;At(head,0,artFrame);
  if(x.CoverPreview!=""){artFrame.Cursor=System.Windows.Input.Cursors.Hand;artFrame.ToolTip=x.CoverSource+" · 点击查看大图";artFrame.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;PreviewCover(x);};}
  var p=new StackPanel();p.Children.Add(Gap(Copyable(Name(x),23,Light,true,false,2),0,0,44,0));p.Children.Add(Gap(T(Ver(x)+(x.Author==""||x.Author==Credit||x.Author=="LMM"?"":"    ·    "+x.Author),14,Muted),0,3,0,9));
  p.Children.Add(H(RowSwitch(x),Gap(T(x.Locked?"外部只读":x.Active?"已启用":"已停用",13,Light,true),10)));
  p.Children.Add(Gap(Copyable(InfoText(x),14,Light),0,9));p.Children.Add(Gap(Copyable("前置   "+string.Join("  ·  ",Manager.Dependencies(x,m.Db.Current,scan).DefaultIfEmpty("无额外要求")),12,Muted),0,6));
  At(head,1,p);
  var stream=new StackPanel();stream.Children.Add(Gap(head,0,0,0,16));stream.Children.Add(Line());IdentityDetails(stream,x);stream.Children.Add(ComponentList(x,false));
  var bottom=GridOf(0,-1);var opts=Options(x);
  var enabledFiles=Manager.Enabled(x,m.Db.Current).ToList();
  At(bottom,0,T(x.Locked?"只读预览  ·  "+Total(x):"已选 "+opts.Count(o=>Manager.On(m.Db.Current,x,o.Id))+" 项  ·  "+(x.Active?"部署 "+enabledFiles.Count+" 个文件 ("+Fs.Size(Amount(x,m.Db.Current))+")":"停用 · 本次不部署")+Delta(x),13,Blue,true,Mono));
  At(bottom,1,H(T("←  →   切换     Esc / 空格   关闭",12,Muted),Gap(Tip("\uE76B","上一个",()=>PopupNext(-1)),14),Tip("\uE76C","下一个",()=>PopupNext(1))));
  DockPanel.SetDock(bottom,Dock.Bottom);main.Children.Add(Gap(bottom,0,7));popupScroll=Scroll(stream);popupScroll.Tag=x.Id;main.Children.Add(popupScroll);
  var frame=Box(outer,Dark,24,19,Edge);frame.Width=width;frame.Height=height;frame.VerticalAlignment=VerticalAlignment.Center;frame.HorizontalAlignment=HorizontalAlignment.Center;
  var wrap=new Grid{Width=width,Height=height};wrap.Children.Add(frame);wrap.Children.Add(new Border{Height=3,Background=B(Gold),VerticalAlignment=VerticalAlignment.Top});
  var close=Tip("\uE8BB","关闭   Esc",ClosePopup);
  close.HorizontalAlignment=HorizontalAlignment.Right;close.VerticalAlignment=VerticalAlignment.Top;
  close.Width=46;close.Height=38;close.Margin=new Thickness(0,3,1,0);
  close.Content=Glyph("\uE8BB",Light,13);
  ((TextBlock)close.Content).ClearValue(TextBlock.ForegroundProperty);
  close.Style=(Style)win.FindResource("CloseBtn");
  wrap.Children.Add(close);
  grid.Children.Add(wrap);
  if(dialogOffsets.ContainsKey(x.Id))popupScroll.ScrollToVerticalOffset(dialogOffsets[x.Id]);
 }
 void ConflictDesk(){
  var grid=GridOf(0,compact?306:376);page.Children.Add(grid);right=new StackPanel();At(grid,1,Box(Scroll(right),Dark,0,0,Edge));
  var main=new DockPanel{Margin=Pad(compact?14:22,18)};At(grid,0,main);
  var line=GridOf(0,-1);At(line,0,T("冲突与共用",21,Light,true));At(line,1,Btn("查看改动清单","",PlanDialog));DockPanel.SetDock(line,Dock.Top);main.Children.Add(line);
  var tabs=ConflictFilter();DockPanel.SetDock(tabs,Dock.Top);main.Children.Add(Gap(tabs,0,12));
  var list=new StackPanel();var sc=Scroll(list);main.Children.Add(sc);
  var ds=rules.Where(Accept).OrderByDescending(z=>z.Blocks).ToList();
  if(!ds.Any()){list.Children.Add(Para("当前没有匹配的冲突。"));Detail(null);return;}
  var selectedRule=ds.FirstOrDefault(d=>d.Slot==clashSlot)??ds[0];clashSlot=selectedRule.Slot;
  foreach(var r in ds){
   var p=new StackPanel();var cap=GridOf(0,-1);
   bool warning=r.State=="潜在冲突";At(cap,0,T(r.Ids.Any()?string.Join("  /  ",r.Ids.Select(k=>NameOf(k,k)).Distinct()):r.Slot,15,Light,true));At(cap,1,T(r.State,13,r.Blocks||r.State=="待选择"?Gold:Blue,true));
   p.Children.Add(cap);var note=T(warning?r.Reason:r.Parent!=""?Path.GetFileName(r.Parent)+" · "+r.Field:r.Slot.EndsWith(".bank")?Path.GetFileName(r.Slot):r.Slot,12,Muted,false,warning?null:Mono);note.ToolTip=note.Text;p.Children.Add(Gap(note,0,5));
   var cells=GridOf(0,32,0);At(cells,0,PreviewCell(r.Parent!=""?NameOf(r.Current,m.Installed.Files.Any(f=>f.Target==r.Parent)?"已有部署 · 未单独指定":"未部署"):NameOf(r.Current,"未部署"),false,Light));At(cells,1,Gap(Glyph("\uE72A",Gray),9));At(cells,2,PreviewCell(NameOf(r.Next,r.Blocks?"待处理":"保持原状"),true,r.Blocks?Gold:Blue));
   if(r.State=="合并"||r.State=="待选择"||r.State=="待信任")p.Children.Add(Gap(Para(r.Reason,r.Resolved?Blue:Gold,12),0,8));
   else if(!warning)p.Children.Add(Gap(cells,0,9));var b=ButtonOf(p,()=>{clashSlot=r.Slot;Show(1);},true);
   b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Padding=Pad(14,12);if(r==selectedRule)b.BorderBrush=B(Gold);if(r.History)b.Opacity=.58;
   list.Children.Add(Gap(b,0,0,6,9));
  }
  var q=new StackPanel{Margin=new Thickness(19)};right.Children.Add(q);
  q.Children.Add(T(selectedRule.State,21,selectedRule.Blocks?Gold:Light,true));q.Children.Add(Copyable(selectedRule.Parent==""?selectedRule.Slot:selectedRule.Parent,13,Muted,false,true));q.Children.Add(Para(selectedRule.Reason,Light));
  if(selectedRule.State!="潜在冲突"&&selectedRule.State!="合并"&&selectedRule.State!="待选择"&&selectedRule.State!="待信任")q.Children.Add(Gap(Para(selectedRule.Parent==""?"左边是当前游戏里生效的，右边是你新选的。拖动顺序不会覆盖冲突。":"选择仅影响这一条，确认部署后才会写入。"),0,9,0,9));
  if(selectedRule.AudioIndex>=0)q.Children.Add(Gap(Btn("对比试听","\uE768",()=>ListenChoices(selectedRule)),0,0,0,10));
  foreach(var x in all.Where(z=>selectedRule.Ids.Contains(z.Id))){
   if(selectedRule.State=="待信任"){
    var target=x;
    q.Children.Add(Gap(Btn("核对并信任 · "+Name(target),"",()=>Trust(target),true),0,8,0,8));
    if(target.IsDirect){
     var nativeOpts=target.Options.Where(o=>o.Group=="原版 LVH"&&Manager.On(m.Db.Current,target,o.Id)).ToList();
     if(nativeOpts.Count>0&&target.Options.Count(o=>Manager.On(m.Db.Current,target,o.Id))>nativeOpts.Count)
      q.Children.Add(Gap(Btn("仅关闭原生组件","",()=>Edit(r=>{foreach(var o in nativeOpts)Manager.SetFeature(r.Profile,target,o.Id,false);})),0,0,0,8));
    }
    if(!target.Locked)q.Children.Add(Gap(Btn("停用  "+Name(target),"",()=>Flip(new[]{target},false)),0,0,0,8));
    continue;
   }
   bool choose=selectedRule.State=="可选择"&&!selectedRule.History,off=selectedRule.State=="硬冲突"&&!x.Locked;
   var hit=off?Manager.ConflictingOptions(x,m.Db.Current,new[]{selectedRule.Slot}):new List<Option>();
   bool partialOff=hit.Count>0&&x.Options.Count(o=>Manager.On(m.Db.Current,x,o.Id))>hit.Count;
   if(selectedRule.Values.ContainsKey(x.Id))q.Children.Add(Gap(Para(selectedRule.Values[x.Id],Light),0,4,0,6));
   string label=choose?"选用  "+Name(x):off?(partialOff?"关闭组件 · "+Name(x)+" ("+String.Join(" / ",hit.Select(o=>o.Name))+")":"停用  "+Name(x)):"查看  "+Name(x);
   var b=Btn(label,"",()=>{if(choose)PickWinner(selectedRule,x.Id);else if(off){if(partialOff)Edit(r=>{foreach(var o in hit)Manager.SetFeature(r.Profile,x,o.Id,false);});else Flip(new[]{x},false);}else FocusMod(x);},choose&&x.Id==selectedRule.Next);
   q.Children.Add(Gap(b,0,0,0,8));
  }
 }
 string clashSlot="";
}
