using System.Runtime.InteropServices;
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

 IEnumerable<string> Labels(){
  return m.Db.Layout.Labels.Concat(Mods().SelectMany(x=>x.Tags)).Distinct(Fs.Eq).OrderBy(x=>x);
 }
 bool TagMatch(Mod x){
  var tags=m.Db.Layout.LabelsOf(x);
  return (tagIn==""||tags.Contains(tagIn,Fs.Eq))&&(tagOut==""||!tags.Contains(tagOut,Fs.Eq));
 }
 Grid filtersAnchor;
 void SelectFilter(bool tags){
  var p=Context();Action refresh=()=>{folder=folderFocus="";Show(0);};
  if(tags){
   Add(p,"清除标签筛选",()=>{tagIn=tagOut="";refresh();});
   foreach(var t in Labels().Where(t=>!m.Db.Layout.Hidden.Contains(t))){
    Add(p,(t==tagIn?"✓ ":"")+"包含  "+t,()=>{tagIn=t==tagIn?"":t;if(tagOut==t)tagOut="";refresh();});
    Add(p,(t==tagOut?"✓ ":"")+"排除  "+t,()=>{tagOut=t==tagOut?"":t;if(tagIn==t)tagIn="";refresh();});
   }
   p.Items.Add(new Separator());Add(p,"管理标签",()=>Show(6));
  }else{
   var list=Mods().ToArray();
   var pick=new MenuItem{Header=T("按人格筛选…",14,Blue,true)};
   pick.Click+=delegate{Guard(ChooseIdentity);};p.Items.Add(pick);p.Items.Add(new Separator());
   var states=new[]{"","方案内","有可选内容","已启用","已停用","外部安装"};
   int k=0;
   foreach(var t in states.Concat(list.Select(x=>x.Kind)).Distinct()){
    if(k++==states.Length)p.Items.Add(new Separator());
    var g=GridOf(0,-1);g.Width=160;bool active=t==typeFilter;
    At(g,0,T(t==""?"全部类型":t,14,active?Gold:Light,true));
    At(g,1,T(list.Count(x=>x.Kind==t||Filter(x,t)).ToString(),13,active?Gold:Muted,true,Mono));
    var opt=new MenuItem{Header=g};opt.Click+=delegate{typeFilter=t;refresh();};p.Items.Add(opt);
   }
  }
  if(filtersAnchor!=null){p.Placement=PlacementMode.Bottom;p.PlacementTarget=filtersAnchor.Children[tags?1:0];p.VerticalOffset=3;}
  PresentMenu(p);
 }
 void SetTag(string tag,List<Mod> mods,bool add){
  Manager.ValidateLabel(tag);
  Edit(r=>{
   if(!r.Layout.Labels.Contains(tag,Fs.Eq))r.Layout.Labels.Add(tag);
   foreach(var x in mods){
    List<string> list;if(!r.Layout.Tags.TryGetValue(x.Id,out list))r.Layout.Tags[x.Id]=list=new List<string>();
    list.RemoveAll(s=>Fs.Eq.Equals(s,tag));if(add)list.Add(tag);
   }
  },true);
 }
 void NewTag(List<Mod> mods){string t=Input("新建标签","输入标签名称","");if(t!=null)Guard(()=>SetTag(t,mods,true));}
 bool Marked(Mod x,string tag){List<string> tags;return m.Db.Layout.Tags.TryGetValue(x.Id,out tags)&&tags.Contains(tag,Fs.Eq);}
 void ManageTags(List<Mod> items){
  var p=Context();Add(p,"新建标签…",()=>NewTag(items));
  foreach(var k in Labels()){
   bool on=items.All(x=>Marked(x,k));Add(p,(on?"✓ ":"")+k,()=>SetTag(k,items,!on));
  }
  PresentMenu(p);
 }
 string labelFocus="";
 void LabelsPage(){
  Header("标签",H(Btn("新建标签","\uE710",()=>NewTag(new List<Mod>()),true)));
  var grid=GridOf(compact?257:316,0);page.Children.Add(grid);
  var l=new StackPanel();var body=new StackPanel();At(grid,0,Box(Scroll(l),Surface,15,16,Edge));At(grid,1,Gap(Box(Scroll(body),Dark,20,18,Edge),14));
  var alltags=Labels().ToList();if(!alltags.Contains(labelFocus))labelFocus=alltags.FirstOrDefault()??"";
  l.Children.Add(Gap(T("标签库   "+alltags.Count,14,Muted,true),8,0,0,13));
  foreach(var name in alltags){
   var row=GridOf(0,-1);At(row,0,T(name,14,labelFocus==name?Gold:Light,true));At(row,1,T(Mods().Count(x=>m.Db.Layout.LabelsOf(x).Contains(name,Fs.Eq)).ToString(),13,Muted));
   l.Children.Add(Nav(row,labelFocus==name,()=>{labelFocus=name;Show(6);},42));
  }
  var s=labelFocus;
  if(s==""){body.Children.Add(T("为模组添加标签",20,Light,true));body.Children.Add(Para("新建第一个标签，或在部署页右键批量标记。"));return;}
  var head=GridOf(0,-1);At(head,0,T(s,21,Light,true));var tools=H();
  if(Mods().Any(x=>x.Tags.Contains(s))){
   bool hide=m.Db.Layout.Hidden.Contains(s);
   tools.Children.Add(Gap(Btn(hide?"显示作者标签":"隐藏作者标签","",()=>Edit(r=>{if(hide)r.Layout.Hidden.Remove(s);else r.Layout.Hidden.Add(s);},true)),0,0,9));
  }
  tools.Children.Add(Btn("筛选此标签","",()=>{tagIn=s;filter=query=folder=folderFocus=typeFilter=tagOut="";Show(0);}));
  At(head,1,tools);body.Children.Add(head);body.Children.Add(Gap(Para("作者标签随包提供，可选择隐藏。右侧开关只修改你的个人标记。"),0,14,0,18));
  int j=0;foreach(var x in Mods()){
   var row=GridOf(49,0,110,51);var img=Portrait(x);img.Width=img.Height=34;At(row,0,img);
   At(row,1,T(Name(x),15,Light,true));At(row,2,T(x.Tags.Contains(s)?"作者标签":"个人标签",13,Muted));
   bool mark=Marked(x,s);At(row,3,Switch(mark,()=>SetTag(s,new List<Mod>{x},!mark)));
   body.Children.Add(Box(row,++j%2==1?"#0FFFFFFF":"Transparent",8,8));
  }
 }
 string ModernFolder(){
  object com=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")));
  IShellItem item=null;IntPtr ptr=IntPtr.Zero;
  try{
   var picker=(IFolderDialog)com;uint flags;picker.GetOptions(out flags);picker.SetOptions(flags|0x20|0x40|0x800|0x8);
   int hr=picker.Show(new System.Windows.Interop.WindowInteropHelper(win).Handle);
   if(hr==unchecked((int)0x800704C7))return null;Marshal.ThrowExceptionForHR(hr);
   picker.GetResult(out item);item.GetDisplayName(0x80058000,out ptr);return Marshal.PtrToStringUni(ptr);
  }finally{if(ptr!=IntPtr.Zero)Marshal.FreeCoTaskMem(ptr);if(item!=null)Marshal.FinalReleaseComObject(item);Marshal.FinalReleaseComObject(com);}
 }
 [ComImport,Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IFolderDialog {
  [PreserveSig]int Show(IntPtr hwnd);
  void SetFileTypes();void SetFileTypeIndex();void GetFileTypeIndex();void Advise();void Unadvise();
  void SetOptions(uint flags);void GetOptions(out uint flags);
  void SetDefaultFolder();void SetFolder();void GetFolder();void GetCurrentSelection();void SetFileName();void GetFileName();void SetTitle();void SetOkButtonLabel();void SetFileNameLabel();
  void GetResult(out IShellItem item);
 }
 [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IShellItem{
  void BindToHandler();void GetParent();void GetDisplayName(uint type,out IntPtr ptr);
 }
}
