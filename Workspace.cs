using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lmm;
partial class Desktop {
 StackPanel Workspace(){
  var tools=H();string heading=pageNames[tab];
  if(tab==4){heading="运行诊断";var diagBtn=Btn("导出求助包","\uE896",Diag);diagBtn.ToolTip="导出求助包（自动隐藏本机路径与用户名）";tools.Children.Add(diagBtn);}
  if(tab==2){heading="加载器";tools.Children.Add(Btn("管理前置…","",RuntimeMenu));tools.Children.Add(Gap(Btn("检查前置","",Prereqs),8));tools.Children.Add(Gap(Btn("游戏日志文件夹","",()=>OpenDir(m.GP("BepInEx"))),8));}
  if(tab==3){
   heading="MOD 库文件夹";
   tools.Children.Add(Btn("添加库文件夹…","",()=>{var path=Folder();if(path!=null)Work("登记目录…",()=>{m.Library("add",path);return "已添加模组库";});}));
   tools.Children.Add(Gap(Btn("查找未登记文件夹","",()=>Guard(()=>{
    var list=m.Discover().ToArray();if(!list.Any()){Info("模组库",new[]{"没有未登记的文件夹。"});return;}Import(list);
   })),9));
  }
  if(tab==5){
   page.Margin=Pad(Math.Max(25,(LayoutWidth-838)/2),22);
   tools.Children.Add(Segments(new[]{"常规","关于与诊断"},about?1:0,k=>{about=k==1;Show(5);},121));
  }else tools.Children.Add(Gap(Btn("刷新","\uE72C",Refresh),9));
  Header(heading,tools);
  var d=new StackPanel();page.Children.Add(Scroll(d));
  return d;
 }
 void PlanDialog(){if(preview){ReviewPlan(m.Preview(scan,false),false);return;}PreviewAction(false,false);}
 string NameOf(string id,string def){
  var x=all.FirstOrDefault(y=>y.Id==id);return x==null?def:x.Name;
 }
 static FrameworkElement PreviewCell(string text,bool next,string color){
  var grid=new Grid();
  grid.Children.Add(new System.Windows.Shapes.Rectangle{Fill=B(next?"#111C29":"#14171C"),Stroke=B(next?"#5AAAFF":"#414955"),StrokeDashArray=next?new DoubleCollection{5,4}:null});
  var label=T(text,13,color,true);label.ToolTip=text;grid.Children.Add(Gap(label,12,10,10,10));return grid;
 }
}
