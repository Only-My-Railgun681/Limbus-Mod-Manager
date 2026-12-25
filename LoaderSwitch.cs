using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace Lmm {
public class LoaderPark {
    public string Game="",Mode="",DoorHash="",LvhRootHash="",AltHash="",HostHash="";
    public bool HadAlt,Managed;
}
public partial class Manager {
    const string ParkFile="loader-park.json";
    LoaderPark LoadPark(){
        var park=File.Exists(FileAt(ParkFile))?Fs.Load<LoaderPark>(FileAt(ParkFile)):null;
        if(park!=null){
            park.Game=GameBinding(park.Game);
            // The package may have been upgraded (or withdrawn) while Doorstop
            // was parked. Only a verified mod receipt can replace this snapshot.
            if(park.Managed){
                var live=Installed.Files.SingleOrDefault(r=>IsHostSlot(r.Target));
                park.HostHash=live==null?"":live.Hash;
                park.HadAlt=live!=null&&Fs.Digest(park.DoorHash);
                park.AltHash=park.HadAlt?live.Hash:"";
                park.LvhRootHash=park.HadAlt?"":park.HostHash;
            }
        }
        return park;
    }
    internal void ScanPark(Audit a){
        if(!File.Exists(FileAt(ParkFile)))return;
        try{
            var park=LoadPark();
            Fs.Need(park!=null&&EqName(park.Game,Game)&&(park.Mode=="lvh"||park.Mode=="none"),"加载器切换记录异常");
            string entry=GP(Entry),alt=GP(Alt),cur=Fs.Actual(entry),other=Fs.Actual(alt);
            if(park.Mode=="lvh"){
                Fs.Need(other==null&&(park.Managed&&park.HostHash==""&&cur==null||Fs.Digest(park.HostHash)&&cur==park.HostHash&&ValidHost(entry,cur)),"已切换的独立 LVH 入口被外部修改，请先核对");
                a.ParkedMode="lvh";
                a.ParkedBep=Fs.Digest(park.DoorHash);
                a.ParkedLvh=cur!=null;
                if(cur==null)return;
                a.RuntimeSlot=Entry;
                a.HostAvailable=true;
            }else{
                Fs.Need(cur==null&&other==null,"临时停用加载器期间检测到新增入口文件，请先核对");
                a.ParkedMode="none";
                a.ParkedBep=Fs.Digest(park.DoorHash);
                a.ParkedLvh=Fs.Digest(park.LvhRootHash)||Fs.Digest(park.AltHash)||Fs.Digest(park.HostHash)||HostSource(Db.Items)!=null;
            }
        }catch(Exception e){a.Issues.Add("请核对加载器状态 · "+e.Message);}
    }
    public RuntimeOffer PreviewSwitch(string mode){return SwitchAction(mode,null);}
    public string ApplySwitch(string mode,string key){
        Fs.Need(Fs.Digest(key),"请先预览切换改动");
        return SwitchAction(mode,key).Message;
    }
    RuntimeOffer SwitchAction(string mode,string accept){
        Fs.Need(mode=="bep"||mode=="lvh"||mode=="none","不支持的加载器模式");
        using(Lock()){
            Fs.Need(!String.IsNullOrEmpty(Game)&&Fs.Exists(GP("LimbusCompany.exe")),"请先在「存储」页设置游戏目录");
            Fs.Need(!new[]{RuntimeTx,"pending.json","trash-pending.json"}.Any(k=>Fs.Exists(FileAt(k))),"请先恢复未完成的事务");
            string entry=GP(Entry),alt=GP(Alt),cur=Fs.Actual(entry),other=Fs.Actual(alt);
            bool isLVH=cur!=null&&ValidHost(entry,cur);
            bool door=cur!=null&&DoorFile(entry);
            var park=LoadPark();
            if(park!=null)Fs.Need(EqName(park.Game,Game)&&(park.Mode=="lvh"||park.Mode=="none"),"加载器切换记录异常");
            else Fs.Need(cur==null||isLVH||door,"winhttp.dll 归属未知，保留原件。请先核对现有加载器。");
            var owned=Installed.Files.SingleOrDefault(r=>IsHostSlot(r.Target));
            if(owned!=null&&(park==null||park.Mode!="none"))
                Fs.Need(Fs.Actual(GP(owned.Target))==owned.Hash,"原版 LVH 入口已被修改，请先核对");
            Mod borrowed=null;
            var steps=new List<Step>();
            var material=new Dictionary<string,string>(Fs.Eq);
            var env=new Dictionary<string,string>(Fs.Eq){{Entry,cur},{Alt,other}};
            LoaderPark afterPark=null;
            var info=new RuntimeOffer{Action="切换加载器"};
            Action<string,string,string> needBlob=(label,h,srcPath)=>{
                Fs.Need(Fs.Digest(h),"缺少备份摘要 · "+label);
                if(srcPath!=null)material[h]=srcPath;
                else Fs.Need(Fs.Actual(Blob(h))==h,"找不到备份原件 · "+label);
            };
            if(park==null){
                if(mode=="bep"){
                    info.Product="BepInEx";info.Message="当前已在运行 BepInEx。";return info;
                }
                if(mode=="lvh"){
                    Fs.Need(cur!=null,"未检测到可切换的加载器入口");
                    if(isLVH){info.Product="原版 LVH";info.Message="当前已经是仅原版 LVH 模式。";return info;}
                    Fs.Need(door,"winhttp.dll 归属未知，保留原件。请先核对现有加载器。");
                    string hostHash="",hostSrc=null;
                    if(other!=null){
                        Fs.Need(ValidHost(alt,other),"winhttp_alt.dll 归属未知，保留原件。请先核对现有加载器。");
                        hostHash=other;
                    }else{
                        var srcMod=borrowed=ResolveHost(Db.Items,Db.Current,new Audit{AssemblyHash=AssemblyDigest()}).Host;
                        Fs.Need(srcMod!=null,"未找到可用的原版 LVH 宿主，请先拖入原版宿主或含宿主的模组包");
                        var part=srcMod.Parts.First(f=>f.Target==Alt);
                        hostSrc=CheckedPart(part);
                        Fs.Need(ValidHost(hostSrc,part.Hash),"原版 LVH 宿主校验失败");
                        hostHash=part.Hash;
                    }
                    needBlob(Entry,cur,entry);
                    needBlob("LVH 宿主",hostHash,other!=null?alt:hostSrc);
                    if(other!=null)needBlob(Alt,other,alt);
                    steps.Add(new Step{Target=Entry,Before=cur,After=hostHash});
                    if(other!=null)steps.Add(new Step{Target=Alt,Before=other,After=null});
                    afterPark=new LoaderPark{Game=Game,Mode="lvh",DoorHash=cur,AltHash=other??"",HadAlt=other!=null,HostHash=hostHash};
                    info.Product="仅用原版 LVH";
                    info.Message="会暂停 BepInEx 插件，仅保留原版 LVH 运行。\nBepInEx 目录、配置和插件都会保留，随时可一键切回双开。";
                }else{
                    Fs.Need(cur!=null||other!=null,"当前没有可停用的加载器入口");
                    Fs.Need(other==null||ValidHost(alt,other),"winhttp_alt.dll 归属未知，保留原件。请先核对现有加载器。");
                    if(cur!=null){needBlob(Entry,cur,entry);steps.Add(new Step{Target=Entry,Before=cur,After=null});}
                    if(other!=null){needBlob(Alt,other,alt);steps.Add(new Step{Target=Alt,Before=other,After=null});}
                    afterPark=new LoaderPark{Game=Game,Mode="none",DoorHash=door?cur:"",LvhRootHash=isLVH?cur:"",AltHash=other??"",HadAlt=other!=null,HostHash=isLVH?cur:(other??"")};
                    info.Product="临时停用加载器";
                    info.Message="会暂时移开加载器入口，以便纯净启动游戏。\nBepInEx 插件、配置和 VisualPlugins 都不会删除，随时可在加载器页一键恢复。";
                }
            }else if(park.Mode=="lvh"){
                Fs.Need(other==null&&(park.Managed&&park.HostHash==""&&cur==null||Fs.Digest(park.HostHash)&&cur==park.HostHash&&ValidHost(entry,cur)),"已切换的独立 LVH 入口被外部修改，请先核对");
                if(mode=="lvh"){info.Product="原版 LVH";info.Message="当前已经是仅原版 LVH 模式。";return info;}
                if(mode=="none"){
                    Fs.Need(cur!=null,"当前没有启用的入口");
                    needBlob(Entry,cur,entry);
                    steps.Add(new Step{Target=Entry,Before=cur,After=null});
                    afterPark=new LoaderPark{Game=Game,Mode="none",DoorHash=park.DoorHash,LvhRootHash=park.LvhRootHash,AltHash=park.AltHash,HadAlt=park.HadAlt,HostHash=park.HostHash};
                    info.Product="临时停用加载器";
                    info.Message="会暂时移开加载器入口，以便纯净启动游戏。\n所有插件、配置和原版宿主备份都会保留，随时可一键恢复。";
                }else{
                    Fs.Need(Fs.Digest(park.DoorHash),"未记录可恢复的 BepInEx 入口");
                    needBlob(Entry,park.DoorHash,null);
                    if(park.HadAlt){
                        Fs.Need(SavedDoor(park.DoorHash),"备份入口不支持双开，已保留当前加载器");
                        needBlob(Alt,park.AltHash,null);
                    }
                    if(park.HadAlt)steps.Add(new Step{Target=Alt,Before=null,After=park.AltHash});
                    steps.Add(new Step{Target=Entry,Before=cur,After=park.DoorHash});
                    afterPark=null;
                    info.Product="BepInEx";
                    info.Message=park.HadAlt?"恢复 BepInEx 并重新启用原版 LVH 双开。":"恢复 BepInEx 入口。";
                }
            }else{
                Fs.Need(cur==null&&other==null,"临时停用加载器期间检测到新增入口文件，请先核对");
                if(mode=="none"){info.Product="临时停用加载器";info.Message="当前已经处于停用加载器状态。";return info;}
                if(mode=="bep"){
                    Fs.Need(Fs.Digest(park.DoorHash),"未记录可恢复的 BepInEx 入口");
                    needBlob(Entry,park.DoorHash,null);
                    if(park.HadAlt){
                        Fs.Need(SavedDoor(park.DoorHash),"备份入口不支持双开，已保留当前加载器");
                        needBlob(Alt,park.AltHash,null);
                    }
                    if(park.HadAlt)steps.Add(new Step{Target=Alt,Before=null,After=park.AltHash});
                    steps.Add(new Step{Target=Entry,Before=null,After=park.DoorHash});
                    afterPark=null;
                    info.Product="BepInEx";
                    info.Message=park.HadAlt?"恢复 BepInEx 并重新启用原版 LVH 双开。":"恢复 BepInEx 入口。";
                }else{
                    string hostHash=Fs.Digest(park.LvhRootHash)?park.LvhRootHash:Fs.Digest(park.HostHash)?park.HostHash:Fs.Digest(park.AltHash)?park.AltHash:"";
                    string hostSrc=null;
                    if(hostHash==""){
                        var srcMod=borrowed=ResolveHost(Db.Items,Db.Current,new Audit{AssemblyHash=AssemblyDigest()}).Host;
                        Fs.Need(srcMod!=null,"未找到可用的原版 LVH 宿主");
                        var part=srcMod.Parts.First(f=>f.Target==Alt);
                        hostSrc=CheckedPart(part);hostHash=part.Hash;
                    }
                    needBlob("LVH 宿主",hostHash,hostSrc);
                    steps.Add(new Step{Target=Entry,Before=null,After=hostHash});
                    afterPark=Fs.Digest(park.DoorHash)?new LoaderPark{Game=Game,Mode="lvh",DoorHash=park.DoorHash,LvhRootHash=park.LvhRootHash,AltHash=park.AltHash,HadAlt=park.HadAlt,HostHash=hostHash}:null;
                    info.Product=afterPark==null?"原版 LVH":"仅用原版 LVH";
                    info.Message=afterPark==null?"恢复独立原版 LVH 入口。":"恢复原版 LVH 启动（BepInEx 仍保持暂停，随时可一键切回双开）。";
                }
            }
            if(afterPark!=null)afterPark.Managed=owned!=null||borrowed!=null;
            var previous=Installed;
            Receipt updated=null;
            if(mode!="none"&&(owned!=null||borrowed!=null)){
                updated=Fs.Json().Deserialize<Receipt>(Fs.Encode(previous));
                var record=updated.Files.SingleOrDefault(r=>IsHostSlot(r.Target));
                if(record==null){
                    record=new Record{Id=borrowed.Id,Hash=HostOf(borrowed)};
                    updated.Files.Add(record);
                }
                record.Target=mode=="lvh"?Entry:Alt;
                Fs.Need(steps.Any(s=>s.Target==record.Target&&s.After==record.Hash),"共享宿主与入口不匹配");
                updated.NativeSince=DateTime.UtcNow.Ticks;
                ValidReceipt(updated);
            }
            info.Count=steps.Count;
            info.Key=Fs.Hash(Fs.Utf.GetBytes(Fs.Encode(new{Game,mode,park,afterPark,steps,env,receiptRevision,revision})));
            info.Details=Game+"\n"+info.Product+"   ·   "+info.Count+" 项入口改动\n\n"+
                String.Join("\n",steps.Select(s=>s.Mode+"   "+s.Target+"\n"+(s.After??s.Before)))+
                "\n\n保留以下目录不变：\nBepInEx/plugins · BepInEx/config · doorstop_config.ini · VisualPlugins";
            if(accept==null)return info;
            Fs.Need(accept==info.Key,"现场加载器状态已变化，请重新确认");
            Closed();
            using(var exclusive=RuntimeLock()){
                foreach(var s in steps){
                    if(s.Before!=null)Keep(GP(s.Target),s.Before);
                    if(s.After!=null){
                        string path;
                        if(material.TryGetValue(s.After,out path))Keep(path,s.After);
                        Fs.Need(Fs.Actual(Blob(s.After))==s.After,"备份缺失 · "+s.Target);
                    }
                }
                Fs.Need(env.All(p=>Fs.Actual(GP(p.Key))==p.Value),"切换前检测到外部改动");
                Closed();
                string txId=Guid.NewGuid().ToString("N");
                var applied=new List<Step>();
                try{
                    foreach(var s in steps){
                        WriteRuntime(s,txId,false);
                        applied.Add(s);
                    }
                    Closed();
                    if(updated!=null)WriteReceipt(updated);
                    if(afterPark==null){
                        if(File.Exists(FileAt(ParkFile)))File.Delete(FileAt(ParkFile));
                    }else{
                        Fs.Save(FileAt(ParkFile),afterPark);
                    }
                }catch{
                    if(!IsRunning()){
                        foreach(var s in applied.AsEnumerable().Reverse())WriteRuntime(s,txId,true);
                        if(updated!=null)WriteReceipt(previous);
                        if(park==null){if(File.Exists(FileAt(ParkFile)))File.Delete(FileAt(ParkFile));}
                        else Fs.Save(FileAt(ParkFile),park);
                    }
                    throw;
                }
            }
            info.Message=mode=="none"?"已临时停用加载器（随时可一键恢复）":mode=="lvh"?"已切换为仅用原版 LVH":"已恢复 BepInEx 加载器";
            return info;
        }
    }
}
}
