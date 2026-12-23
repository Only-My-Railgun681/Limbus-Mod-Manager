using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Lmm;
using Path=System.IO.Path;
partial class Desktop {

 readonly Dictionary<string,List<Option>> previews=new Dictionary<string,List<Option>>();
 List<Option> Options(Mod x){
  if(!x.Locked)return x.Options;
  List<Option> opts;
  if(previews.TryGetValue(x.Id,out opts))return opts;
  opts=new List<Option>();
  if(Manager.Eligible(x)){
   try{
    var d=Fs.Load<Descriptor>(Fs.At(AppDomain.CurrentDomain.BaseDirectory,"adapters/"+x.Folder+".json"));
    if(Fs.Eq.Equals(d.Folder,x.Folder)&&d.Options!=null)
     opts=d.Options.Where(o=>o!=null&&!String.IsNullOrWhiteSpace(o.Id)&&!String.IsNullOrWhiteSpace(o.Name)).ToList();
   }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.Message);}
  }
  return previews[x.Id]=opts;
 }
 bool Pending(Mod x){
  if(x.Locked)return false;
  var before=m.Installed.Snapshot;
  if(before.On.Contains(x.Id)!=x.Active)return true;
  if(!x.Active)return false;
  return x.Options.Any(o=>before.Off.Contains(x.Id+":"+o.Id)!=m.Db.Current.Off.Contains(x.Id+":"+o.Id))
    ||x.Parts.Any(f=>PendingSlot(f.Target,x.Id))
    ||m.Installed.Files.Any(r=>r.Includes(x.Id)&&!r.Matches(x))
    ||rules.Any(d=>d.Parent!=""&&d.Ids.Contains(x.Id)&&PendingSlot(d.Slot,x.Id))
    ||rules.Any(d=>d.Ids.Contains(x.Id)&&(d.State=="整库共用"&&d.Current!=d.Next||
      d.State=="合并"&&m.Installed.Files.Any(r=>r.Target==d.Slot&&r.Inputs!=null&&!new HashSet<string>(r.Inputs.Keys).SetEquals(d.Ids))));
 }
 bool PendingSlot(string target,string id){
  target=target.ToLowerInvariant();string old,now;m.Installed.Snapshot.Picks.TryGetValue(target,out old);m.Db.Current.Picks.TryGetValue(target,out now);
  return old!=now&&(old==id||now==id);
 }
 static string Ver(Mod x){
  var label=x.Version.Trim().TrimStart('v','V');
  return label==""?x.Kind:"v"+label;
 }
 static string UnitLabel(Mod x){
  return x.Art=="sin"?"醉手夜客":x.Sinner==""?x.Kind:x.Sinner;
 }
 FrameworkElement Switch(bool on,Action action,bool blocked=false,bool external=false){
  var g=new Grid();
  var thumb=new Border{Width=20,Height=20,HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left,Background=B(on?Ink:Muted),Margin=new Thickness(0)};
  if(external){var mark=Glyph("\uE72E",Gold,11);mark.HorizontalAlignment=HorizontalAlignment.Center;thumb.Child=mark;}
  g.Children.Add(thumb);
  var t=ButtonOf(g,action);System.Windows.Automation.AutomationProperties.SetName(t,external?"外部安装":on?"已启用":"已停用");t.Padding=new Thickness(2);t.BorderThickness=new Thickness(0);t.HorizontalContentAlignment=HorizontalAlignment.Stretch;t.Width=44;t.Height=24;
  if(on)t.Style=win.TryFindResource("GoldBtn") as Style;
  t.Background=B(on?Gold:Edge);t.IsEnabled=!blocked;t.ToolTip=external?"外部安装受到保护，需先备份并接管":on?"停用":"启用";
  ToolTipService.SetShowOnDisabled(t,true);return t;
 }
 FrameworkElement RowSwitch(Mod x){
  if(x.Locked){
   var enabled=Manager.Eligible(x);
   var b=Switch(x.Active,()=>{if(enabled)Adopt(x);else Info(x.Name,new[]{x.Note,"此项来自外部，保持只读。"});},false,true);
   if(!enabled)b.ToolTip="外部安装受保护，只读";
   return b;
  }
  return Switch(x.Active,()=>Flip(new[]{x},!x.Active),x.Blocked);
 }
 static FrameworkElement Wave(){
  var grid=new Grid{Background=B("#202733"),ClipToBounds=true};
  var geom=new GeometryGroup();
  for(int i=0;i<47;i++){
   double t=i/47.0;double a=1.5+27*Math.Abs(Math.Sin(t*7)*Math.Cos(t*10))*(.27+.7*Math.Abs(Math.Sin(1.51*i+.66)));
   geom.Children.Add(new RectangleGeometry(new Rect(4*i,30-a,2,2*a)));
  }
  geom.Freeze();
  grid.Children.Add(Gap(new System.Windows.Shapes.Path{Data=geom,Stretch=Stretch.Fill,Fill=B(Gold)},12,12,12,12));return grid;
 }
 static void Value(Panel p,string key,string value,string color=Light){
  var g=GridOf(-1,0);At(g,0,T(key,13,Muted));var v=T(value,13,color,true);v.TextAlignment=TextAlignment.Right;v.ToolTip=value;
  At(g,1,Gap(v,9));p.Children.Add(Gap(g,0,0,0,6));
 }
 static string Volume(string path){return String.IsNullOrEmpty(path)?"—":Path.GetPathRoot(path).ToUpperInvariant();}
}
