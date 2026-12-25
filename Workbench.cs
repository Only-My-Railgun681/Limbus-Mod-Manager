using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lmm;

partial class Desktop {
 string SuggestedName(bool clone){
  string name=clone?m.Db.Selected:"新方案";
  for(int i=1;;i++){
   string tail=(clone?" 副本":"")+(i>1?" "+i:"");
   int size=Math.Min(name.Length,32-tail.Length);
   if(size>0&&char.IsHighSurrogate(name[size-1]))size--;
   string candidate=name.Substring(0,size)+tail;
   if(!m.Db.Profiles.Any(x=>Fs.Eq.Equals(x.Name,candidate)))return candidate;
  }
 }
 MenuItem Entry(string name){
  var line=GridOf(25,0,-1);line.MinWidth=210;line.MinHeight=18;line.UseLayoutRounding=true;
  bool active=name.StartsWith("✓");bool zoom=name=="打开详情窗口";
  string symbol=active?"\uE73E":zoom?"\uE890":name.Contains("详情")?"\uE946":name.Contains("插件")?"\uEA86":name.Contains("设置")?"\uE713":name.Contains("标签")?"\uE8EC":name.Contains("重命名")?"\uE8AC":name.Contains("移出")?"\uE74D":name.StartsWith("移动")?"\uE8DE":name.Contains("文件夹")?"\uE838":name.Contains("启用")?"\uE768":name.Contains("停用")?"\uE71A":name.Contains("分组")?"\uE8B7":name.Contains("接管")?"\uE74E":name.Contains("部署")?"\uE8FD":name.Contains("复制")?"\uE8C8":name.Contains("新建")?"\uE710":name.Contains("前置")?"\uE9D5":name.Contains("恢复")?"\uE777":name.Contains("导出")?"\uE896":name.Contains("移除")||name.Contains("删除")?"\uE74D":"\uE8F1";
  var icon=Glyph(symbol,active?Gold:Muted,13);icon.HorizontalAlignment=HorizontalAlignment.Left;At(line,0,icon);
  string label=name.TrimStart('✓','＋',' ');
  var text=T(label,13,active?Gold:Light,active);text.MaxWidth=205;text.ToolTip=label;text.HorizontalAlignment=HorizontalAlignment.Left;
  At(line,1,text);string key=zoom?"Space":name=="重命名"?"F2":name.StartsWith("移出方案")?"Del":"";if(key!="")At(line,2,Gap(T(key,12,"#8D939B"),16));
  var mi=new MenuItem{Header=line,MinWidth=241};System.Windows.Automation.AutomationProperties.SetName(mi,label);return mi;
 }
 public class Preferences {public bool Hints=true,Fling=true,Collapsed,Maximized;public double Width,Height;}
 Preferences prefs=new Preferences();
 string PrefFile {get{return Fs.At(m.Home,"desktop.json");}}

 TextBox librarySearch,logSearch;
 ScrollViewer libraryScroll;
 readonly Dictionary<Mod,string> lookup=new Dictionary<Mod,string>();
 readonly Dictionary<string,double> positions=new Dictionary<string,double>();
 string viewportKey="";

 string ViewKey(){return query==""?m.Db.Selected+"|"+view+"|"+filter+"|"+folder+"|"+typeFilter+"|"+tagIn+"|"+tagOut:"";}
 void Remember(){
  if(libraryScroll!=null&&viewportKey!=""&&libraryScroll.ViewportHeight>0)
   positions[viewportKey]=libraryScroll.VerticalOffset;
 }
 void RestorePosition(){
  if(libraryScroll==null)return;
  double top;
  if(!positions.TryGetValue(viewportKey,out top))top=0;
  libraryScroll.ScrollToVerticalOffset(top);
 }
 string IndexOf(Mod x){
  string data;
  if(!lookup.TryGetValue(x,out data)){
   data=String.Join("\n",new[]{Name(x),x.Name,x.Author,x.Id,x.Sinner,x.Version,x.Kind,x.Folder,x.Note,x.NativeId,UnitLabel(x)}
     .Concat(x.Identities.Select(IdentityTerms))
     .Concat(x.Claims).Concat(x.Parts.Select(p=>p.Target)).Concat(x.Parts.Select(p=>p.Source))
     .Concat(Options(x).Select(o=>o.Name+" "+o.Id)));
   lookup[x]=data;
  }
  return data;
 }
 bool MatchesQuery(Mod x,string[] terms){
  return terms.All(t=>IndexOf(x).IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0||x.Identities.Any(l=>HasTerm(l,t))||(GroupOf(x)+" "+Name(x)+" "+string.Join(" ",m.Db.Layout.LabelsOf(x))).IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0);
 }
 static string[] Terms(string q){return q.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);}
 FrameworkElement FindBar(TextBox search,string hint,Action<string> changed){
  var area=GridOf(23,0,27);
  var holder=Gap(T(hint,13,Gray),4);holder.IsHitTestVisible=false;
  var reset=Tip("\uE711","清空搜索  ·  Esc",()=>{search.Clear();search.Focus();});
  reset.Padding=Pad(0,0);reset.Width=26;reset.Height=26;
  At(area,0,Glyph("\uE721",Muted,15));At(area,1,holder);At(area,1,search);At(area,2,reset);
  Action refresh=()=>{bool empty=search.Text.Length==0;holder.Visibility=empty?Visibility.Visible:Visibility.Hidden;reset.Visibility=empty?Visibility.Hidden:Visibility.Visible;};
  refresh();search.TextChanged+=delegate{refresh();changed(search.Text);};
  search.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){if(search.Text.Length!=0)search.Clear();else Keyboard.ClearFocus();e.Handled=true;}};
  search.ToolTip="Ctrl + F    搜索     /     Esc    清空";
  System.Windows.Automation.AutomationProperties.SetName(search,hint);
  return area;
 }
 static void Hover(Border box,string normal,string hover){
  var paint=new SolidColorBrush(((SolidColorBrush)B(normal)).Color);
  box.Background=paint;
  Action<string> set=col=>{
   var c=((SolidColorBrush)B(col)).Color;
   if(SystemParameters.ClientAreaAnimation)paint.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(c,TimeSpan.FromMilliseconds(95)));
   else paint.Color=c;
  };
  box.MouseEnter+=delegate{set(hover);};box.MouseLeave+=delegate{set(normal);};
 }
 string OptionInfo(Mod x,Option o){
  Func<string,bool> matches=path=>o.Targets.Any(t=>!String.IsNullOrEmpty(t)&&(t.EndsWith("/")?path.StartsWith(t,StringComparison.OrdinalIgnoreCase):Fs.Eq.Equals(t,path)));
  if(x.Locked){
   int count=x.Claims.Count(matches);
   return count==0?"接管时核对文件":count+" 个文件  ·  只读";
  }
  if(o.Single&&o.Targets.Count==0)return "不替换";
  var list=x.Parts.Where(f=>matches(f.Target)&&(String.IsNullOrEmpty(f.Variant)||f.Variant==o.Id)).ToArray();
  return list.Length+" 个文件  ·  "+Fs.Size(list.Sum(f=>f.Size));
 }
 string Placement(Mod x){
  if(x.Locked)return "外部只读";
  if(x.Blocked)return "受限";
  if(Pending(x))return "待部署";
  if(!x.Active)return "未启用";
  var assets=m.Installed.Files.Where(f=>f.Includes(x.Id)).ToArray();
  var shared=rules.Where(d=>d.Ids.Contains(x.Id)&&(d.State=="整库共用"||d.State=="共用")&&d.Current==d.Next&&d.Next!="").ToList();
  if(assets.Any(f=>drifted.Contains(f.Target))||shared.Any(d=>drifted.Contains(d.Slot)))return "文件已变化";
  if(assets.Any(f=>f.Inputs!=null&&f.Inputs.Count>1))return "已合并部署";
  if(shared.Count>0&&(assets.Length==0||shared.Any(d=>d.State=="整库共用")))return "已共用部署";
  if(assets.Length==0)return x.Options.Any()&&!x.Options.Any(o=>Manager.On(m.Db.Current,x,o.Id))?"未选组件":"未单独写入";
  int links=assets.Count(r=>r.Link);
  return links==0?"独立副本":links==assets.Length?"硬链接":"链接 + 副本";
 }
 void ConfigureChrome(){
  var chrome=new System.Windows.Shell.WindowChrome{CaptionHeight=0,CornerRadius=new CornerRadius(0),GlassFrameThickness=new Thickness(0),ResizeBorderThickness=new Thickness(5),UseAeroCaptionButtons=false};
  System.Windows.Shell.WindowChrome.SetWindowChrome(win,chrome);
 }
}
