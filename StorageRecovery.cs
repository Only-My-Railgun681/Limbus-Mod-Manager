using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Lmm;

partial class Desktop {
 // This screen deliberately does not construct an operational Manager or
 // call Show, Bar, or the normal tabs until all roots are checked again.
 void StorageRecovery(Exception problem){
  m=null;tab=3;librarySearch=logSearch=null;libraryScroll=null;
  page.Children.Clear();title.Children.Clear();side.Children.Clear();nav.Children.Clear();
  status.Children.Clear();footer.Children.Clear();
  Find<ColumnDefinition>("SidebarWidth").Width=new GridLength(0);
  Find<Border>("Sidebar").Visibility=Visibility.Collapsed;
  var tabs=Find<StackPanel>("Tabs");tabs.Children.Clear();
  tabs.Children.Add(Badge("存储",Ink,Gold));
  TextBlock unused;
  title.Children.Add(Caption("\uE921","最小化","CaptionBtn",()=>win.WindowState=WindowState.Minimized,out unused));
  title.Children.Add(Caption("\uE922","最大化 / 还原","CaptionBtn",Max,out maxIcon));
  title.Children.Add(Caption("\uE8BB","关闭","CloseBtn",()=>win.Close(),out unused));
  page.Margin=Pad(28,24);
  var body=new StackPanel();
  page.Children.Add(Scroll(body));
  body.Children.Add(T("检查存储位置",23,Light,true));
  var message=Para(problem.Message.StartsWith("拒绝重解析路径")?
    "目录内部发现链接，LMM 已停止读写。请移走该链接或改选独立目录。   "+problem.Message:problem.Message,Gold,15);
  body.Children.Add(Gap(message,0,14,0,6));
  body.Children.Add(Gap(Para("如果刚迁移了文件，请选择新位置。外接磁盘已断开时，接回后按 F5 重试。修复前已暂停导入和部署，不需要删除缓存。",Light,14),0,0,0,16));
  var feedback=Para("",Gold,14);
  StorageDraft draft=null;
  try{draft=Manager.ReadStorage();}catch(Exception e){message.Text=e.Message;}
  if(draft==null){
   body.Children.Add(Para("请先恢复管理器数据目录，或选择原来的 .lmm 文件夹。本次选择仅在关闭窗口前有效。"));
   body.Children.Add(Para(Manager.ConfiguredHome()));
   body.Children.Add(SmallAction("选择原数据目录…",()=>Guard(()=>{
    string chosen=Folder();if(chosen==null)return;
    Manager.UseHome(chosen);Refresh();
   })));
  }else{
   StorageChoice(body,"游戏目录",draft.Game,x=>draft.Game=x);
   StorageChoice(body,"Unity 缓存",draft.Cache,x=>draft.Cache=x);
   for(int i=0;i<draft.Libraries.Count;i++){
    int j=i;StorageChoice(body,"模组库 "+(i+1),draft.Libraries[i],x=>draft.Libraries[j]=x);
   }
   body.Children.Add(Gap(Para("只保存位置，不会移动文件。已有部署或备份时，请选回原目录。"),0,10));
   footer.Children.Add(Btn("保存位置并重试","",()=>{
    if(busy)return;
    try{Manager.RepairStorage(draft);Refresh();}
    catch(Exception e){feedback.Text=e.Message;}
   },true));
  }
  body.Children.Add(feedback);
  status.Children.Add(T("存储位置需要检查",14,Gold));
  footer.Children.Add(Gap(SmallAction("重新读取 (F5)",Refresh),12));
 }
 void StorageChoice(StackPanel body,string name,string current,Action<string> select){
  var grid=GridOf(0,-1);
  var info=new StackPanel();
  info.Children.Add(T(name,15,Light,true));
  var label=new TextBox{Text=current??"",Height=37,Padding=Pad(9,2),FontSize=14,ToolTip="可直接粘贴本机文件夹路径"};
  System.Windows.Automation.AutomationProperties.SetName(label,name);
  label.TextChanged+=delegate{select(label.Text.Trim());};
  info.Children.Add(Gap(label,0,5,14));At(grid,0,info);
  var change=SmallAction("更改…",()=>Guard(()=>{
   string chosen=Folder();if(chosen==null)return;
   var actual=StorageRoot.Resolve(chosen,name);
   if(!Directory.Exists(Fs.Io(actual)))throw new IOException("请选择现有文件夹。");
   label.Text=chosen;label.Foreground=B(Blue);
  }));
  System.Windows.Automation.AutomationProperties.SetName(change,"更改"+name);
  At(grid,1,change);body.Children.Add(Gap(Box(grid,Dark,16,10,Edge),0,0,0,8));
 }
}
