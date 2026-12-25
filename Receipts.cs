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

 HashSet<string> drifted=new HashSet<string>(Fs.Eq);
 Dictionary<string,long> sizesByHash=new Dictionary<string,long>(Fs.Eq);
 void CheckReceipts(Manager owner){
  // Called by the scan worker. A matching receipt is not evidence that the file is still present.
  var bad=new HashSet<string>(Fs.Eq);var sizes=new Dictionary<string,long>(Fs.Eq);
  foreach(var f in owner.Installed.Files){
   try{
    var target=owner.Target(f.Target);
    if(!Fs.Eq.Equals(Fs.Actual(target),f.Hash)){bad.Add(f.Target);continue;}
    sizes[f.Hash]=new FileInfo(target).Length;
   }catch{bad.Add(f.Target);}
  }
  drifted=bad;sizesByHash=sizes;
 }
 long VolumeOf(Record f){long size;return sizesByHash.TryGetValue(f.Hash,out size)?size:0;}
 string GuestCount(){
  if(scan.AltPresent||scan.RuntimeSlot!="")return scan.NativeStates.Count(k=>k.Key!="frame"&&k.Value=="initialized").ToString();
  if(!scan.Guest)return "—";
  var ms=System.Text.RegularExpressions.Regex.Matches(scan.Logs.FirstOrDefault()??"",@"(?i)Guest ready[^\n]*?modules\s*=\s*(\d+)");
  return ms.Count==0?"—":ms[ms.Count-1].Groups[1].Value;
 }
 string StateLine(Mod x){
  if(x.Locked)return "外部安装 · 只读保护";
  var files=m.Installed.Files.Where(r=>r.Includes(x.Id)).ToList();
  if(files.Any(f=>drifted.Contains(f.Target)))return "文件已变化 · 请核对回执";
  if(rules.Any(d=>d.State=="待信任"&&d.Ids.Contains(x.Id)))return "待信任 · 需先核对原生 DLL";
  if(Pending(x))return x.Active?"待部署":"待部署 · 将停用";
  if(!x.Active&&files.Any(f=>f.Target=="winhttp_alt.dll"||f.Target=="winhttp.dll"))return "仅提供共享宿主 · 其他组件已停用";
  if(!x.Active)return "未部署 · 已停用";
  if(files.Count==0&&rules.Any(d=>d.Ids.Contains(x.Id)&&(d.State=="整库共用"||d.State=="共用")&&m.Installed.Files.Any(r=>r.Target==d.Slot&&r.Id==d.Next&&!drifted.Contains(d.Slot))))return "已部署 · 共用其他模组的文件";
  if(files.Count==0)return "没有单独写入文件 · 请核对已选组件";
  return "已部署 · 与游戏目录一致";
 }
 void DeploymentFacts(Panel owner,Mod x,Panel details){
  var text=StateLine(x);string c=text.StartsWith("文件")||text.StartsWith("待")?Gold:Blue;
  owner.Children.Add(Gap(Box(T("●  "+text,13,c,true),Ground,13,12,Edge),0,8,0,12));
  var decisions=rules.Where(r=>!r.History&&r.Ids.Contains(x.Id)).ToList();
  var bundles=decisions.Where(r=>r.State=="可选择"||r.State=="硬冲突")
   .GroupBy(r=>r.State+"|"+String.Join("|",r.Ids.OrderBy(id=>id))+(r.State=="硬冲突"?r.Reason:""));
  int budget=12;
  foreach(var bundle in bundles){
   if(budget<1){owner.Children.Add(Btn("查看全部冲突","",()=>Show(1)));break;}
   bool pick=bundle.First().State=="可选择";
   var choices=bundle.First().Ids.Distinct().Select(id=>all.Find(z=>z.Id==id)).Where(z=>z!=null).ToArray();
   var panel=new StackPanel();
   string names=String.Join("、",choices.Where(z=>z.Id!=x.Id).Select(Name));
   var title=Para(pick?"与 "+names+" 有 "+bundle.Count()+" 处资源冲突":"硬冲突 · "+bundle.First().Reason,pick?Gold:Bad,13);
   title.FontWeight=FontWeights.SemiBold;panel.Children.Add(Gap(title,0,0,0,7));
   int index=0;
   if(pick){
    foreach(var d in bundle){
     if(budget--<=0){panel.Children.Add(Btn("查看其余槽位","",()=>Show(1)));break;}
     if(index++>0)panel.Children.Add(Gap(Line(),0,9,0,9));
     if(d.Parent!="")panel.Children.Add(Gap(Para(d.Reason,Muted,12),0,4,0,6));
     if(d.AudioIndex>=0)panel.Children.Add(Gap(Btn("对比试听","\uE768",()=>ListenChoices(d)),0,0,0,6));
     foreach(var mod in choices){
      bool chosen=mod.Id==d.Next;
      var g=GridOf(34,0,-1);var picture=Portrait(mod);picture.Width=picture.Height=26;picture.HorizontalAlignment=HorizontalAlignment.Left;
      At(g,0,picture);var name=T(Name(mod),13,Light,true);name.ToolTip=Name(mod);At(g,1,name);
      if(mod.Locked||mod.Blocked&&!mod.Active)At(g,2,T("受保护",12,Muted));
      else if(chosen)At(g,2,Badge("优先",Ink,Gold));
      else{
       var b=Btn("设为优先","",()=>PickWinner(d,mod.Id));
       b.Tag="priority:"+mod.Id+":"+d.Slot;b.MinHeight=0;b.Height=28;b.Padding=Pad(6,0);At(g,2,b);
      }
      panel.Children.Add(Gap(Box(g,Ground,5,5,chosen?Gold:Edge),0,0,0,5));
      if(d.Values.ContainsKey(mod.Id))panel.Children.Add(Gap(Para(d.Values[mod.Id],Light,12),4,0,0,8));
     }
     var slot=Copyable("["+index+"] "+(d.Parent==""?d.Slot:Path.GetFileName(d.Parent)),12,Gray,false,true);slot.ToolTip=d.Slot;panel.Children.Add(slot);
     if(d.Slot.StartsWith("cache/"))panel.Children.Add(Para("整包二选一，无法拆分内部资源。",Muted,12));
    }
   }else{
    var items=bundle.ToList();
    var slots=items.Select(z=>z.Slot).ToList();
    foreach(var mod in choices){
     var hit=Manager.ConflictingOptions(mod,m.Db.Current,slots);
     bool partialOff=hit.Count>0&&mod.Options.Count(o=>Manager.On(m.Db.Current,mod,o.Id))>hit.Count;
     var g=GridOf(34,0,-1);var picture=Portrait(mod);picture.Width=picture.Height=26;picture.HorizontalAlignment=HorizontalAlignment.Left;
     At(g,0,picture);
     var infoCol=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
     var name=T(Name(mod),13,Light,true);name.ToolTip=Name(mod);infoCol.Children.Add(name);
     if(partialOff){var sub=T("仅关："+String.Join(" / ",hit.Select(o=>o.Name)),11,Muted);sub.ToolTip=sub.Text;infoCol.Children.Add(sub);}
     At(g,1,infoCol);
     if(mod.Locked||mod.Blocked&&!mod.Active)At(g,2,T("受保护",12,Muted));
     else{
      var b=Btn(partialOff?"关闭组件":"停用","",()=>{
       if(partialOff)Edit(r=>{foreach(var o in hit)Manager.SetFeature(r.Profile,mod,o.Id,false);});
       else Flip(new[]{mod},false);
      });
      b.Tag="disable:"+mod.Id+":"+items[0].Slot;b.MinHeight=0;b.Height=28;b.Padding=Pad(8,0);
      b.ToolTip=partialOff?"仅关闭冲突组件，保留「"+Name(mod)+"」其余内容":"停用整个「"+Name(mod)+"」";
      At(g,2,b);
     }
     panel.Children.Add(Gap(Box(g,Ground,5,5,Edge),0,0,0,5));
    }
    foreach(var d in items){
     if(budget--<=0&&index>0){panel.Children.Add(Btn("查看其余槽位","",()=>Show(1)));break;}
     index++;
     var slot=Copyable("["+index+"] "+(d.Parent==""?d.Slot:Path.GetFileName(d.Parent)),12,Gray,false,true);slot.ToolTip=d.Slot;panel.Children.Add(slot);
    }
   }
   var card=Box(panel,Surface,12,12,pick?Gold:Bad);card.Tag=pick?"choice":"block";owner.Children.Add(Gap(card,0,0,0,12));
  }
  foreach(var message in decisions.Where(d=>d.State=="整库共用"||d.State=="合并").Select(d=>d.State=="合并"?Path.GetFileName(d.Slot)+" · "+d.Reason:d.Reason).Distinct())
   owner.Children.Add(Gap(Box(Para(message,Blue,13),Surface,12,12,Edge),0,0,0,10));
  foreach(var group in decisions.Where(r=>r.State=="共用").GroupBy(r=>String.Join("、",r.Ids.Where(id=>id!=x.Id).Select(id=>NameOf(id,id))))){
   var p=new StackPanel();var title=Para("与 "+group.Key+" 有 "+group.Count()+" 处文件完全相同",Light);
   title.FontWeight=FontWeights.SemiBold;p.Children.Add(title);
   p.Children.Add(Para("摘要相同，只部署一份。",Muted,12));
   p.Children.Add(Btn("查看共用文件","",()=>Info("共用文件",group.Select(r=>r.Slot))));
   var b=Box(p,Surface,12,12,Edge);b.Tag="shared";owner.Children.Add(Gap(b,0,0,0,12));
  }
  details.Children.Add(Gap(T("部署",15,Light,true),0,9,0,9));
  var files=m.Installed.Files.Where(f=>f.Id==x.Id&&!drifted.Contains(f.Target)).ToList();
  Fact(details,"方式",Placement(x));
  Fact(details,"库中占用",x.Locked?"外部保管":Fs.Size(x.Bytes));
  Fact(details,"游戏目录额外占用",x.Locked?"—":Fs.Size(files.Where(f=>!f.Link&&!f.Target.StartsWith("cache/")).Sum(z=>VolumeOf(z))));
  Fact(details,"Unity 缓存副本",x.Locked?"—":Fs.Size(files.Where(f=>f.Target.StartsWith("cache/")).Sum(z=>VolumeOf(z))));
  if(!x.Locked)details.Children.Add(Para("按上次部署回执及本次摘要核验统计，共用资源仅计一次。",Muted,12));
 }
}
