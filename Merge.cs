using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
namespace Lmm {
internal sealed class MergeSource {
    internal string Error="";
    internal Dictionary<string,int> AudioIndices=new Dictionary<string,int>();
    internal Dictionary<string,string> Edits=new Dictionary<string,string>();
}
public partial class Manager {
    // Choices are scoped to a resource and the exact versions that disagree.
    static string InputKey(string path,string hash){return path+"|"+hash;}
    static string Brief(string value){
        value=value.Replace('\n',' ').Replace('\r',' ');
        return value.Length>200?value.Substring(0,96)+" … "+value.Substring(value.Length-96):value;
    }
    static Dictionary<string,string> ResolveChanges(string path,Dictionary<string,string> inputs,
        Dictionary<string,MergeSource> data,Profile profile,List<Decision> choices){
        bool audio=path.StartsWith(Desktop);
        var result=new Dictionary<string,string>();
        foreach(var group in inputs.SelectMany(x=>data[InputKey(path,x.Value)].Edits.Select(edit=>
            new{Id=x.Key,Hash=x.Value,edit.Key,edit.Value})).GroupBy(x=>x.Key)){
            var candidates=group.OrderBy(x=>x.Id,StringComparer.Ordinal).ToList();
            if(candidates.All(x=>x.Value==candidates[0].Value)){
                result[group.Key]=candidates[0].Value;continue;
            }
            var tag=Fs.Hash(Fs.Utf.GetBytes(path+"|"+group.Key+"|"+String.Join("|",candidates.Select(x=>x.Id+x.Hash)))).Substring(0,16);
            string slot=Path.GetFileName(path)+" · "+group.Key+" #"+tag;
            string pick;profile.Picks.TryGetValue(slot.ToLowerInvariant(),out pick);
            var selected=candidates.FirstOrDefault(x=>x.Id==pick);
            if(choices==null)Fs.Need(selected!=null,"需要选择 · "+slot);
            else choices.Add(new Decision{State="可选择",Slot=slot,Parent=path,Field=group.Key,Next=selected==null?"":pick,
                Resolved=selected!=null,Ids=candidates.Select(x=>x.Id).ToArray(),
                AudioIndex=audio?data[InputKey(path,candidates[0].Hash)].AudioIndices[group.Key]:-1,
                Values=candidates.ToDictionary(x=>x.Id,x=>audio?"录音 "+x.Value.Substring(0,8):Brief(x.Value)),
                Reason=(audio?"只选择这一条录音，其他兼容录音仍会合并":"只选择此字段，其他文字仍会合并")+" · "+group.Key});
            if(selected!=null)result[group.Key]=selected.Value;
        }
        return result;
    }
    void ReadMergeInputs(Audit a){
        var groups=Db.Items.Where(m=>!m.Blocked).SelectMany(m=>m.Parts)
            .Where(p=>TextTarget(p.Target)||VoiceBank(p)).GroupBy(p=>p.Target);
        foreach(var g in groups){
            bool text=TextTarget(g.Key);
            var parts=g.GroupBy(p=>p.Hash).Select(t=>t.First()).ToList();
            if(!text&&(parts.Count<2||parts.All(p=>ReviewedVoice(p.Hash)!=null)))continue;
            TextTable table=null;BankLayout stock=null;
            foreach(var part in parts){
                string k=InputKey(g.Key,part.Hash);
                try{
                    if(text){
                        if(table==null){
                            Fs.Need(g.Key.StartsWith(LanguageDir(),StringComparison.OrdinalIgnoreCase),"汉化目录已切换，请重新导入文字组件");
                            bool drifted;
                            string file=LiveTextBase(g.Key,out drifted);string hash=Fs.Actual(file);
                            Fs.Need(hash!=null,"未安装对应的零协会汉化");table=new TextTable(file,hash);
                        }
                        a.MergeData[k]=table.Read(g.Key,part.Hash,Blob(part.Hash));
                    }else{
                        if(ReviewedVoice(part.Hash)!=null)continue;
                        if(!Db.Items.Any(m=>m.Parts.Any(p=>p.Target==part.Target&&p.Hash==part.Hash&&m.Parts.Any(q=>q.Variant==p.Variant&&q.Target==Desktop+VoiceKey(g.Key)+".bank"&&q.Hash==q.Original))))continue;
                        if(stock==null)stock=BankLayout.Read(SourceBank(part),part.Original);
                        a.MergeData[k]=BankLayout.Read(Blob(part.Hash),part.Hash).Compare(stock);
                    }
                }catch(Exception e){a.MergeData[k]=new MergeSource{Error=e.Message};}
            }
        }
    }
    static void AnalyzeChanges(Audit a,Profile profile,List<Decision> result,Decision d,Dictionary<string,string> inputs){
        bool audio=d.Slot.StartsWith(Desktop);
        foreach(var pair in inputs){
            MergeSource source;
            if(!a.MergeData.TryGetValue(InputKey(d.Slot,pair.Value),out source)||source.Error!=""){
                d.State="硬冲突";d.Reason=Path.GetFileName(d.Slot)+" · "+(source==null?"缺少可核对的合并依据":source.Error)+
                    (audio?"。请只保留一组语音":"。可关闭这项汉化，其他组件仍可使用");return;
            }
        }
        int before=result.Count;
        var merged=ResolveChanges(d.Slot,inputs,a.MergeData,profile,result);
        if(!audio&&inputs.Count==1&&merged.Count!=0)return;
        d.State="合并";d.Resolved=true;d.Next=d.Ids[0];
        int pending=result.Skip(before).Count(x=>x.Blocks);
        if(pending!=0){d.State="待选择";d.Resolved=false;d.Next="";}
        d.Reason=(audio?"按录音合并":"按 ID 和字段合并")+" · "+merged.Count+" 项"+(pending==0?"":"，另有 "+pending+" 项待选择")+
            (merged.Count==0&&pending==0?" · 与原件一致，无需写入":"");
    }
    static void AnalyzeContent(Audit a,Profile profile,List<Mod> active,Dictionary<string,string> current,
        ILookup<string,Mod> held,List<Decision> result){
        var grouped=active.Where(m=>!m.Blocked).SelectMany(m=>Enabled(m,profile).Where(p=>TextTarget(p.Target)||p.Target.StartsWith(Desktop))
            .Select(p=>new{m,p})).GroupBy(x=>x.p.Target.StartsWith(Desktop)?Desktop+VoiceKey(x.p.Target):x.p.Target,Fs.Eq);
        foreach(var g in grouped){
            var mods=g.Select(x=>x.m).Distinct().OrderBy(x=>x.Id,StringComparer.Ordinal).ToList();
            bool voice=g.Key.StartsWith(Desktop);
            var keys=voice?new[]{g.Key+".bank",g.Key+".assets.bank"}:new[]{g.Key};
            var other=keys.SelectMany(k=>held[k]).Distinct().ToList();
            var ids=mods.Concat(other).Select(x=>x.Id).ToArray();
            var defs=keys.Select(k=>new Decision{Slot=k,Ids=ids,Current=current.ContainsKey(k)?current[k]:""}).ToArray();
            if(other.Any()){
                foreach(var d in defs){d.State="硬冲突";d.Reason="外部项目占用 · 请先核对归属";}
            }else if(!voice){
                AnalyzeChanges(a,profile,result,defs[0],g.ToDictionary(x=>x.m.Id,x=>x.p.Hash));
            }else{
                var pairs=mods.Select(m=>g.Where(e=>e.m==m).Select(e=>e.p).ToArray()).ToArray();
                if(pairs.Any(pair=>pair.Length!=2||keys.Any(k=>!pair.Any(p=>p.Target==k&&BankTarget(k)&&Fs.Digest(p.Original))))){
                    foreach(var d in defs){d.State="硬冲突";d.Reason="语音主库与录音库必须来自同一版本的完整文件对";}
                }else if(mods.Count>1){
                    var main=pairs.Select(p=>p.Single(t=>t.Target==keys[0])).ToArray();
                    var audio=pairs.Select(p=>p.Single(t=>t.Target==keys[1])).ToArray();
                    if(main.Any(f=>f.Original!=main[0].Original)||audio.Any(f=>f.Original!=audio[0].Original)){
                        foreach(var d in defs){d.State="硬冲突";d.Reason="原版语音库版本不一致，请按当前版本重新导入";}
                    }else if(main.All(f=>f.Hash==main[0].Hash)&&audio.All(f=>f.Hash==audio[0].Hash)){
                        string winner=ids.Contains(defs[0].Current)?defs[0].Current:ids[0];
                        foreach(var d in defs){d.State="共用";d.Resolved=true;d.Next=winner;d.Reason="主库和录音库均相同 · 仅部署一对";}
                    }else if(!UseReviewedPair(mods,main,audio,defs)){
                        if(main.All(f=>f.Hash==f.Original)){
                            AnalyzeChanges(a,profile,result,defs[1],mods.Select((m,i)=>new{m.Id,audio[i].Hash}).ToDictionary(t=>t.Id,t=>t.Hash));
                            defs[0].State=defs[1].State;defs[0].Next=defs[1].Next;defs[0].Resolved=defs[1].Resolved;
                            defs[0].Reason=defs[1].State=="待选择"?"请先选择冲突录音":defs[1].Resolved?"共用原版事件主库，录音逐条合并":defs[1].Reason;
                        }else foreach(var d in defs){
                            d.State="硬冲突";d.Reason=VoiceKey(d.Slot)+" · "+(main.Select(f=>f.Size).Distinct().Count()>1?
                                "主库长度不同，可能跨版本":"事件主库未通过兼容核对")+"。只保留一组语音，皮肤和插件仍可单独启用";
                        }
                    }
                }
            }
            result.AddRange(defs.Where(d=>d.State!=null));
        }
    }
    // Generate from the original snapshot every time. Never merge into a previous output.
    byte[] Compose(string key,string before,Dictionary<string,string> inputs,Profile profile){
        string src=Blob(before);
        if(!Fs.Exists(src))src=GP(key);
        var data=new Dictionary<string,MergeSource>();
        if(TextTarget(key)){
            var table=new TextTable(src,before);
            foreach(string hash in inputs.Values.Distinct())data[InputKey(key,hash)]=table.Read(key,hash,Blob(hash));
            return table.Apply(ResolveChanges(key,inputs,data,profile,null));
        }
        Fs.Need(BankTarget(key)&&key.EndsWith(".assets.bank")&&Fs.Digest(before),"语音库基线不符");
        var stock=BankLayout.Read(src,before);
        var banks=new List<BankLayout>();
        foreach(string hash in inputs.Values.Distinct()){
            var bank=BankLayout.Read(Blob(hash),hash);banks.Add(bank);
            data[InputKey(key,hash)]=bank.Compare(stock);
        }
        return stock.Build(banks,ResolveChanges(key,inputs,data,profile,null));
    }
    void PlanComposition(string key,List<Mod> mods,Dictionary<string,Record> old,Dictionary<string,Record> desired,Dictionary<string,byte[]> generated,List<TextDifference> textDiffs=null){
        var inputs=mods.SelectMany(m=>Enabled(m,Db.Current).Where(p=>p.Target==key).Select(p=>new{m.Id,p.Hash}))
            .OrderBy(x=>x.Id,StringComparer.Ordinal).ToDictionary(x=>x.Id,x=>x.Hash);
        Record prior;
        bool hasPrior=old.TryGetValue(key,out prior);
        string liveHash=TextTarget(key)&&hasPrior?Fs.Actual(GP(key)):null;
        bool drifted=TextTarget(key)&&hasPrior&&liveHash!=null&&liveHash!=prior.Hash;
        string before=drifted?liveHash:hasPrior?prior.Original:Fs.Actual(GP(key));
        Fs.Need(before!=null,"缺少待合并的原件");
        if(BankTarget(key))Fs.Need(mods.SelectMany(m=>Enabled(m,Db.Current)).Where(p=>p.Target==key).All(p=>p.Original==before),"录音库基线已变化，请重新导入");
        byte[] data=Compose(key,before,inputs,Db.Current);
        string hash=Fs.Hash(data);
        if(hash==before){
            if(drifted&&textDiffs!=null)textDiffs.Add(new TextDifference{Target=key,PreviousOriginal=prior.Original,PreviousDeployed=prior.Hash,Actual=liveHash,Restored=liveHash==prior.Original,Mode="release"});
            return;
        }
        if(generated!=null)generated[hash]=data;
        desired.Add(key,new Record{Id=inputs.Keys.First(),Target=key,Hash=hash,Original=before,Inputs=inputs});
        if(drifted&&textDiffs!=null)textDiffs.Add(new TextDifference{Target=key,PreviousOriginal=prior.Original,PreviousDeployed=prior.Hash,Actual=liveHash,Restored=liveHash==prior.Original,Mode="remerge"});
    }
    void CheckComposition(Record item,Receipt rec){
        Fs.Need(item.PackageOriginal==null&&!item.Link&&Fs.Digest(item.Original)&&item.Inputs.Count>0&&item.Inputs.ContainsKey(item.Id),"合并回执不完整");
        bool text=TextTarget(item.Target);
        Fs.Need(text||item.Target.StartsWith(Desktop)&&item.Target.EndsWith(".assets.bank")&&BankTarget(item.Target),"不允许生成该文件");
        if(!text){
            string main=Desktop+VoiceKey(item.Target)+".bank";
            Fs.Need(rec.Files.Any(f=>f.Target==main&&Fs.Digest(f.Hash)&&f.Original==f.Hash),"合并语音的主库不符");
        }
        foreach(var pair in item.Inputs){
            var mod=Db.Items.SingleOrDefault(m=>m.Id==pair.Key);
            Fs.Need(mod!=null&&rec.Snapshot.On.Contains(pair.Key)&&mod.Parts.Concat(mod.Previous).Any(p=>p.Target==item.Target&&p.Hash==pair.Value&&
                (text?p.Original==null:p.Original==item.Original)),"缺少合并来源 · "+item.Target);
        }
        Fs.Need(Fs.Hash(Compose(item.Target,item.Original,item.Inputs,rec.Snapshot))==item.Hash,"合并结果与回执不符");
    }
}
}
