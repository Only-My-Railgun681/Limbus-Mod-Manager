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

 readonly Dictionary<string,Border> rowPool=new Dictionary<string,Border>();
 readonly Dictionary<string,string> signatures=new Dictionary<string,string>();
 readonly Dictionary<string,double> offsets=new Dictionary<string,double>();
 readonly HashSet<string> expanded=new HashSet<string>();
 readonly Dictionary<string,ScrollViewer> panes=new Dictionary<string,ScrollViewer>();
 List<Mod> filtered=new List<Mod>();
 string anchor="";
 bool InOpenGroup(Mod x){return view==1||GroupOf(x)==folder;}
 IEnumerable<Mod> Selection(){return visible.Where(x=>chosen.Contains(x.Id));}
 static bool UnderGroup(string path,string parent){return parent==""||path==parent||path.StartsWith(parent+"/",StringComparison.Ordinal);}
 static string ParentOf(string s){int i=s.LastIndexOf('/');return i<0?"":s.Substring(0,i);}
 static string Leaf(string s){return s.Substring(s.LastIndexOf('/')+1);}
 List<string> Paths(){
  var paths=new List<string>{""};string at="";
  foreach(string seg in folder.Split(new[]{'/'},StringSplitOptions.RemoveEmptyEntries)){at=at==""?seg:at+"/"+seg;paths.Add(at);}return paths;
 }
 List<string> ChildrenOf(string root){
  var prefix=root==""?"":root+"/";
  IEnumerable<string> paths=filtered.Select(GroupOf);
  if(filter==""&&typeFilter==""&&tagIn==""&&tagOut==""&&query=="")paths=paths.Concat(m.Db.Layout.Folders);
  return paths.Where(g=>g.StartsWith(prefix,StringComparison.Ordinal)&&g.Length>prefix.Length).Select(g=>prefix+g.Substring(prefix.Length).Split('/')[0]).Distinct().OrderBy(g=>g).ToList();
 }
 static void Reconcile(Panel panel,List<UIElement> target){
  var keep=new HashSet<UIElement>(target);
  for(int j=panel.Children.Count-1;j>=0;j--)if(!keep.Contains(panel.Children[j]))panel.Children.RemoveAt(j);
  for(int i=0;i<target.Count;i++){
   var v=target[i];if(panel.Children.Count>i&&panel.Children[i]==v)continue;
   var parent=VisualTreeHelper.GetParent(v) as Panel;if(parent!=null)parent.Children.Remove(v);
   panel.Children.Insert(i,v);
  }
 }
 void RenderRows(bool reset=false){
  if(rows==null)return;
  if(!reset)Remember();var terms=Terms(query);
  filtered=Mods().Where(x=>Filter(x,filter)&&MatchesQuery(x,terms)&&(typeFilter==""||x.Kind==typeFilter||Filter(x,typeFilter))&&TagMatch(x)).ToList();
  if(view==0&&folder!=""&&!filtered.Any(x=>UnderGroup(GroupOf(x),folder))&&!m.Db.Layout.Folders.Contains(folder))folder=folderFocus="";
  visible=filtered.Where(InOpenGroup).ToList();
  if(folderFocus==""&&loaderFocus==""){
   if(!visible.Any(x=>x.Id==selected)){selected=visible.Select(x=>x.Id).FirstOrDefault()??"";chosen.Clear();}
   chosen.IntersectWith(visible.Select(x=>x.Id));if(!chosen.Any()&&selected!="")chosen.Add(selected);
  }
  if(view==1){
   var desired=visible.Select((x,i)=>(UIElement)Row(x,i,false)).ToList();
   if(desired.Count==0)desired.Add(Empty());Reconcile(rows,desired);
   if(reset)libraryScroll.ScrollToTop();
  }else{
   var paths=Paths();var list=new List<UIElement>();
   double room=LayoutWidth-(compact?183+306+32:228+376+(LayoutWidth<1350?40:52));
   int cols=Math.Min(paths.Count,Math.Max(1,(int)(room/239)));
   int width=(int)Math.Floor((room-1)/cols);
   foreach(var path in paths){
    ScrollViewer scroll;
    if(!panes.TryGetValue(path,out scroll)||!ReferenceEquals(VisualTreeHelper.GetParent(scroll),rows)){
     scroll=Scroll(new StackPanel());scroll.Tag="pane:"+path;scroll.Focusable=false;panes[path]=scroll;
     scroll.ScrollChanged+=(o,e)=>{if(e.ViewportHeightChange==0&&scroll.ActualHeight>0)offsets[path]=scroll.VerticalOffset;};
     scroll.Loaded+=delegate{if(offsets.ContainsKey(path))scroll.ScrollToVerticalOffset(offsets[path]);};
    }
    scroll.Width=width;scroll.BorderBrush=B(Edge);scroll.BorderThickness=new Thickness(0,0,1,0);list.Add(scroll);
    var items=new List<UIElement>();
    foreach(var dir in ChildrenOf(path))items.Add(FolderRow(dir));
    var children=filtered.Where(x=>GroupOf(x)==path).ToList();
    for(int j=0;j<children.Count;j++)items.Add(Row(children[j],j,true));
    if(items.Count==0&&path=="")items.Add(Empty());
    if(path==""||path.Split('/').Length<3){
     var add=Btn("新建分组","\uE710",()=>NewGroup(path),false,true);add.Tag="folder:"+path;add.HorizontalAlignment=HorizontalAlignment.Left;items.Add(Gap(add,8,6));
    }
    Reconcile((Panel)scroll.Content,items);
   }
   Reconcile(rows,list);
  }
  Detail(Current);
 }
 FrameworkElement Empty(){
  var p=new StackPanel();p.Children.Add(T(Mods().Any()?"没有匹配的模组":"从第一个模组开始",18,Light,true));
  p.Children.Add(Para(Mods().Any()?"调整筛选条件，或清除搜索。":"1. 直接把模组 ZIP 压缩包或文件夹拖进窗口，或点下方「添加 MOD…」导入。\n2. 勾选需要的模组（可展开左侧箭头单选组件），再点右下角「部署」即可生效；随时可一键恢复原版。"));
  if(Mods().Any()){
   var clr=Btn("清除筛选","",()=>{filter=query=tagIn=tagOut=typeFilter=folder=folderFocus="";Show(0);});clr.HorizontalAlignment=HorizontalAlignment.Left;p.Children.Add(Gap(clr,0,10));
  }else{
   var actions=H(Btn("添加 MOD…","",Pick,true));
   if(!scan.GameReady||!scan.Bep)actions.Children.Add(Gap(Btn("检查游戏与加载器","",()=>Show(!scan.GameReady?3:2)),10));
   p.Children.Add(Gap(actions,0,10));
  }
  return Gap(p,20,30,20,20);
 }
 string FolderInk(string g){int h=g.Split('/')[0].Aggregate(1,(v,c)=>(v*31+c)%997);return new[]{Gold,Blue,"#4AC399","#AC8DFF","#FFA563"}[h%5];}
 FrameworkElement FolderIcon(string dir,int size){
  var shape=new System.Windows.Shapes.Path{Data=Geometry.Parse("M0,0 L13,0 18,5 40,5 40,31 0,31Z"),Fill=B(FolderInk(dir)),Stretch=Stretch.Fill};
  var box=new Grid{Width=size,Height=Math.Round(size*.79)};box.Children.Add(shape);
  box.Children.Add(new Border{Background=B("#66111519"),Height=size*.11,Margin=new Thickness(0,size*.18,0,0),VerticalAlignment=VerticalAlignment.Top});return box;
 }
 Border FolderRow(string g){
  bool hot=UnderGroup(folder,g);
  var row=GridOf(42,0,20);At(row,0,FolderIcon(g,34));var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  info.Children.Add(T(Leaf(g),15,Light,true));var group=filtered.Where(x=>UnderGroup(GroupOf(x),g)).ToList();
  bool conflict=rules.Any(d=>d.Blocks&&group.Any(x=>d.Ids.Contains(x.Id)));
  info.Children.Add(T(group.Count+" 个 MOD"+(conflict?"   冲突":""),12,conflict?Gold:Muted));At(row,1,Gap(info,8));At(row,2,Glyph("\uE76C",Muted,13));
  var box=Box(row,hot?"#1E232A":Dark,11,0,hot?Gold:"Transparent");box.BorderThickness=new Thickness(4,0,0,0);box.Height=61;box.Cursor=Cursors.Hand;box.Tag="folder:"+g;
  if(!hot)Hover(box,Dark,"#292F38");Wire(box,null,g);return box;
 }
 void SelectFolder(string g){
  folder=folderFocus=g;ClearLoaderFocus();chosen.Clear();anchor=selected="";RenderRows();Reveal();
 }
 void Reveal(){
  if(libraryScroll==null)return;
  var sc=libraryScroll;sc.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
   if(sc!=libraryScroll)return;
   if(view==0)sc.ScrollToRightEnd();
   Border b;if(Current!=null&&rowPool.TryGetValue(selected,out b)&&b.IsLoaded)b.BringIntoView();
  }));
 }
 void SelectRow(Mod x,ModifierKeys mods){
  if(view==0&&folder!=GroupOf(x)){folder=GroupOf(x);chosen.Clear();anchor="";visible=filtered.Where(InOpenGroup).ToList();}
  folderFocus="";ClearLoaderFocus();
  int a=visible.FindIndex(y=>y.Id==anchor),b=visible.IndexOf(x);if(b<0)return;
  if((mods&ModifierKeys.Shift)!=0&&a>=0){
   if((mods&ModifierKeys.Control)==0)chosen.Clear();
   foreach(var y in visible.Skip(Math.Min(a,b)).Take(Math.Abs(b-a)+1))chosen.Add(y.Id);
  }else{
   if((mods&ModifierKeys.Control)==0)chosen.Clear();
   if(!chosen.Add(x.Id)&&chosen.Count>1)chosen.Remove(x.Id);
   anchor=x.Id;
  }
  selected=chosen.Contains(x.Id)?x.Id:chosen.First();RenderRows();
 }
 Border Row(Mod x,int pos,bool group){
  var key=x.Id;bool on=chosen.Contains(key)&&folderFocus==""&&loaderFocus=="",open=!group&&expanded.Contains(key);
  var opts=Options(x);int count=opts.Count(o=>Manager.On(m.Db.Current,x,o.Id));
  int conflicts=rules.Count(d=>d.Blocks&&d.State!="待信任"&&d.Ids.Contains(key)),same=rules.Count(d=>d.State=="共用"&&d.Ids.Contains(key));
  bool needTrust=rules.Any(d=>d.State=="待信任"&&d.Ids.Contains(key));
  bool merged=rules.Any(d=>(d.State=="合并"||d.State=="整库共用")&&d.Ids.Contains(key));
  var sig=string.Join("|",needTrust,merged,Name(x),x.Identities.Count==0?"":typeFilter+"|"+query,x.Active,open,group,on,on&&chosen.Count>1,on&&x.Id==selected,pos,conflicts,same,compact,low,count,Placement(x),open?string.Join(",",Mods().Where(z=>z.Active).Select(z=>z.Id).Concat(m.Db.Current.Off)):"",string.Join(",",m.Db.Current.Off.Where(keyPart=>keyPart.StartsWith(x.Id+":"))));
  Border old;string prevSig;if(rowPool.TryGetValue(key,out old)&&signatures.TryGetValue(key,out prevSig)&&prevSig==sig)return old;
  var stack=new StackPanel();
  var row=group?GridOf(50,50,0):GridOf(30,36,56,54,0,108);
  row.MinHeight=group?48:56;row.Margin=new Thickness(4,8,compact?8:16,8);int k=0;
  if(!group){
   var no=T((pos+1).ToString(),12,Muted,false,Mono);no.TextAlignment=TextAlignment.Right;At(row,k++,Gap(no,0,0,4));
   var arrow=Tip(open?"\uE70D":"\uE76C",open?"收起":"展开可选内容",()=>{if(!expanded.Add(key))expanded.Remove(key);RenderRows();});
   var chevron=new System.Windows.Shapes.Path{Width=24,Height=24,Data=Geometry.Parse("M9 5 L16 12 9 19"),Stroke=B(open?Gold:Muted),StrokeThickness=2.5,RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(open?90:0)};
   arrow.Style=(Style)win.FindResource("PlainBtn");arrow.Tag="expand:"+key;arrow.Padding=Pad(1,1);arrow.Foreground=B(open?Gold:Muted);arrow.Width=36;arrow.Height=44;arrow.Content=chevron;
   arrow.MouseEnter+=delegate{chevron.Stroke=B(Gold);};arrow.MouseLeave+=delegate{chevron.Stroke=B(open?Gold:Muted);};
   At(row,k++,arrow);
  }
  var sw=RowSwitch(x);At(row,k++,sw);
  var pic=Portrait(x);pic.Width=pic.Height=group&&compact?36:48;pic.Opacity=x.Active?1:.38;
  var photo=ButtonOf(pic,()=>{SelectRow(x,ModifierKeys.None);PreviewCover(x);});photo.Style=(Style)win.FindResource("ThumbBtn");photo.Padding=Pad(0,0);photo.BorderThickness=new Thickness(1);photo.ToolTip=x.CoverPreview==""?"打开详情窗口  ·  空格":x.CoverSource+"  ·  空格查看大图";At(row,k++,photo);
  var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};var title=T(Name(x),14,x.Active?Light:"#999990",true);title.ToolTip=Name(x);AddRowIdentity(title,x);info.Children.Add(title);
  string hint=opts.Any()?(x.Locked?"可选内容 · 只读":"可选内容 · 已选 "+count+" / "+opts.Count):"无可选内容";
  var labels=new WrapPanel();
  if(!group&&Ver(x)!="")labels.Children.Add(Gap(T(Ver(x),12,x.Active?Light:Gray,false,Mono),0,0,9));
  labels.Children.Add(Gap(T(hint,12,Muted),0,0,9));
  if(!group){
   var engine=Engine(x);labels.Children.Add(Gap(Box(T(engine,10,Blue,false,Mono),Dark,3,0,Blue),0,0,9));
   if(needTrust)labels.Children.Add(Gap(T("待信任",12,Gold,true),0,0,9));
   if(conflicts>0)labels.Children.Add(Gap(T(conflicts+" 处资源冲突",12,Gold),0,0,9));
   if(merged)labels.Children.Add(Gap(T(rules.Any(d=>d.State=="整库共用"&&d.Ids.Contains(key))?"整库共用":"按条目合并",12,Blue),0,0,9));
   if(same>0)labels.Children.Add(T(same+" 处文件与其他模组相同",12,Muted));
  }
  labels.Opacity=x.Active?1:.65;
  info.Children.Add(Gap(labels,0,4));At(row,k++,Gap(info,group?10:12,0,8,0));
  if(!group){
   var tail=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
   foreach(var t in new[]{T(Fs.Size(Amount(x,m.Db.Current)),12,x.Active?Light:Muted,true,Mono),T(x.Active?Placement(x):Pending(x)?"待停用":"未部署",12,x.Active?Blue:Gray,false,"Microsoft YaHei UI")}){t.TextAlignment=TextAlignment.Right;tail.Children.Add(Gap(t,0,1,0,1));}
   At(row,k,tail);
  }
  stack.Children.Add(row);if(open)stack.Children.Add(ComponentList(x,true));
  bool multiple=on&&chosen.Count>1;int rail=multiple&&x.Id!=selected?2:4;
  string fill=on||open?Ground:Dark;
  var inner=Box(stack,fill,0,0,Edge);inner.BorderThickness=new Thickness(0,0,0,group?0:1);
  var pane=Box(inner,fill,0,0,multiple?Blue:on||open?Gold:"Transparent");
  pane.BorderThickness=new Thickness(rail,0,0,0);pane.Padding=new Thickness(4-rail,0,0,0);
  pane.Cursor=Cursors.Hand;pane.Tag="mod:"+key;Wire(pane,x,null);
  signatures[key]=sig;rowPool[key]=pane;return pane;
 }

 void MoveItems(List<Mod> mods,string g){
  if(g!="")Organize.Folder(g);
  Edit(r=>{foreach(var x in mods)r.Layout.Groups[x.Id]=g;if(g!=""&&!r.Layout.Folders.Contains(g))r.Layout.Folders.Add(g);},true);
 }
 void Reorder(List<Mod> mods,Mod dest,bool after){
  var ids=mods.Select(x=>x.Id).ToList();if(ids.Contains(dest.Id))return;
  var order=Mods().Select(x=>x.Id).Concat(m.Db.Current.Order).Distinct().Except(ids).ToList();
  int i=order.IndexOf(dest.Id);if(i<0)return;order.InsertRange(i+(after?1:0),ids);
  Edit(r=>r.Profile.Order=order,true);
 }
 void Rename(Mod x){
  var name=Input("重命名模组","仅改变库中的显示名称，保留原文件夹。",Name(x));if(name!=null)Edit(r=>r.Layout.Names[x.Id]=name,true);
 }
 void NewGroup(string root){
  string s=Input("新建分组","分组名称","新分组");if(s==null)return;
  Guard(()=>{string g=Organize.Folder((root==""?"":root+"/")+s);Fs.Need(!ChildrenOf(root).Contains(g,Fs.Eq),"已有同名分组");Edit(r=>r.Layout.Folders.Add(g),true);SelectFolder(g);});
 }
 void ChangeFolder(string old,string target){
  Guard(()=>{
   if(old==target)return;
   if(target!=ParentOf(old))Fs.Need(!ChildrenOf(ParentOf(target)).Any(z=>Fs.Eq.Equals(z,target)&&z!=old),"目标中已有同名分组");
   var from=Mods().ToDictionary(x=>x.Id,GroupOf);
   var prior=folder;
   Edit(r=>{foreach(var v in from)r.Layout.Groups[v.Key]=v.Value;r.Layout.Move(old,target);},true);
   if(prior==old)SelectFolder(target);
  });
 }
 void RenameGroup(string g){
  var s=Input("重命名分组","新名称",Leaf(g));if(s!=null)ChangeFolder(g,(ParentOf(g)==""?"":ParentOf(g)+"/")+s);
 }
}
