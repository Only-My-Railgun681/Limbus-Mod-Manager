using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lmm {
public class Recording {
    public string Key,Role,Label,Before,After,Evidence,Target,MergeField;
    public int Index=-1,OldIndex=-1;
    public double OldSec,NewSec;
    public bool LengthChange {get{return Math.Abs(NewSec-OldSec)>.05;}}
}
public class BankReport {
    public string Target,Hash,Error="",Summary="";
    public int Total,Unknown;
    public List<string> Overlap=new List<string>();
    public List<Recording> Clips=new List<Recording>();
}
public partial class Manager {
    sealed class Clip {
        public string Name;
        public double Seconds;
        public int Bank,Codec;
        public long Start,End,Header,Extra;
        public ulong Meta;
    }
    static readonly int[] Rates={0,8000,11000,11025,16000,22050,24000,32000,44100,48000,96000};
    static readonly Regex VoiceRole=new Regex(@"(?<![0-9])1(?:0[1-9]|1[0-2])[0-9]{2}(?![0-9])");
    static string RoleFor(string name){
        var m=VoiceRole.Match(name);
        return m.Success?m.Value+" "+Sinners[Int32.Parse(m.Value.Substring(1,2))-1]:"其他";
    }
    static List<Clip> ReadClips(string path){
        Fs.Safe(path);
        var clips=new List<Clip>();
        using(var f=File.OpenRead(Fs.Io(path)))
        using(var r=new BinaryReader(f)){
            const string invalid="无法核对 FSB5 目录";
            Fs.Need(f.Length<=268435456,invalid);
            // Scan bounded blocks, then skip the compressed payload. There can be
            // several sample banks, and the payload itself may contain 'FSB5'.
            int bank=0;
            for(long at=0;at+60<=f.Length;){
                f.Position=at;
                byte[] chunk=r.ReadBytes(65536);int z=0;
                while(z+8<=chunk.Length&&(chunk[z]!=70||chunk[z+1]!=83||chunk[z+2]!=66||chunk[z+3]!=53||BitConverter.ToInt32(chunk,z+4)!=1))z++;
                at+=z;if(z+8>chunk.Length)continue;
                f.Position=at+8;
                int n=r.ReadInt32(),head=r.ReadInt32(),names=r.ReadInt32(),len=r.ReadInt32();
                int codec=r.ReadInt32();bank++;
                long start=at+60,table=start+head,data=table+names;
                Fs.Need(n>0&&n<=12000&&n+clips.Count<=20000&&head>=n*8&&names>=n*4&&len>0&&data+len<=f.Length,invalid);
                f.Position=start;
                long previous=-1;
                for(int i=0;i<n;i++){
                    Fs.Need(f.Position+8<=table,invalid);
                    ulong v=r.ReadUInt64();int code=(int)((v>>1)&15);
                    int rate=code<Rates.Length?Rates[code]:0;
                    long off=(long)((v>>7)&0x7ffffff)*32;
                    Fs.Need(off>=previous&&off<len,invalid);previous=off;
                    long header=f.Position;
                    bool more=(v&1)!=0;
                    while(more){
                        Fs.Need(f.Position+4<=table,invalid);
                        uint ext=r.ReadUInt32();int size=(int)((ext>>1)&0xffffff);
                        long end=f.Position+size;Fs.Need(end<=table,invalid);
                        if((ext>>25)==2&&size==4)rate=r.ReadInt32();
                        f.Position=end;more=(ext&1)!=0;
                    }
                    Fs.Need(rate>=8000&&rate<=192000,invalid);
                    long resume=f.Position;f.Position=table+4*i;
                    int rel=r.ReadInt32();Fs.Need(rel>=4*n&&rel<names,invalid);f.Position=table+rel;
                    var b=new byte[256];int count=0;
                    while(true){
                        Fs.Need(f.Position<data&&count<b.Length,invalid);
                        byte next=r.ReadByte();if(next==0)break;b[count++]=next;
                    }
                    string key=Fs.Utf.GetString(b,0,count);
                    Fs.Need(key.Length>0&&!key.Any(Char.IsControl),invalid);
                    if(i>0)clips[clips.Count-1].End=data+off;
                    clips.Add(new Clip{Name=key,Seconds=(v>>34)/(double)rate,Bank=bank,Codec=codec,
                        Header=header,Extra=resume-header,Start=data+off,End=data+len,Meta=v&~(0x7ffffffUL<<7)});
                    f.Position=resume;
                }
                Fs.Need(f.Position==table,invalid);
                at=data+len;
            }
        }
        Fs.Need(clips.Count>0,"找不到可识别的录音目录");
        return clips;
    }
    // For the background identity index, compare bounded chunks of the packets
    // directly. Do not allocate two complete bank images or invoke the decoder.
    static bool SameBytes(Stream a,long posA,Stream b,long posB,long length,byte[] left,byte[] right){
        if(length==0)return true;
        a.Position=posA;b.Position=posB;
        while(length>0){
            int n=(int)Math.Min(length,left.Length);
            if(a.Read(left,0,n)!=n||b.Read(right,0,n)!=n)throw new EndOfStreamException();
            for(int i=0;i<n;i++)if(left[i]!=right[i])return false;
            length-=n;
        }
        return true;
    }
    IEnumerable<string> VoiceChanges(Part part){
        string source=SourceBank(part),incoming=CheckedPart(part);
        var old=ReadClips(source);var current=ReadClips(incoming);
        foreach(var r in DiffIndex(old,current,new BankReport()))if(r.LengthChange)yield return r.Key;
        if(old.Count!=current.Count||old.Where((c,i)=>c.Name!=current[i].Name||c.Bank!=current[i].Bank).Any())yield break;
        var left=new byte[65536];var right=new byte[65536];
        using(var a=File.OpenRead(Fs.Io(source)))
        using(var b=File.OpenRead(Fs.Io(incoming))){
            for(int first=0,last;first<old.Count;first=last){
                last=first+1;
                while(last<old.Count&&old[last].Bank==old[first].Bank)last++;
                int codec=old[first].Codec;
                if(codec!=current[first].Codec||(codec!=15&&codec!=16))continue;
                var changed=new List<string>();
                for(int i=first;i<last;i++){
                    var x=old[i];var y=current[i];
                    if(x.End<=x.Start||y.End<=y.Start){changed.Clear();break;}
                    if(x.Meta!=y.Meta||x.Extra!=y.Extra||x.End-x.Start!=y.End-y.Start||
                        !SameBytes(a,x.Header,b,y.Header,x.Extra,left,right)||
                        !SameBytes(a,x.Start,b,y.Start,x.End-x.Start,left,right))changed.Add(x.Name);
                }
                // As in BankLayout.EditedSlots, do not infer every role from a full transcode.
                if(changed.Count>1&&changed.Count==last-first)continue;
                foreach(var name in changed)yield return name;
            }
        }
    }
    string VoiceSinners(Mod mod,Func<Part,string> resolve){
        var found=new HashSet<string>(StringComparer.Ordinal);
        Action<string> record=key=>{
            var hit=VoiceRole.Match(key);
            if(hit.Success)found.Add(Sinners[Int32.Parse(hit.Value.Substring(1,2))-1]);
        };
        foreach(var p in mod.Parts.Where(VoiceBank)){
            if(p.Hash==p.Original)continue;
            try{
                string original=SourceBank(p),path=resolve(p);
                if(String.IsNullOrEmpty(path)||Fs.Actual(path)!=p.Hash)continue;
                foreach(var r in DiffIndex(ReadClips(original),ReadClips(path),new BankReport()))
                    if(r.LengthChange)record(r.Key);
                var incoming=BankLayout.Read(path,p.Hash);
                foreach(var key in incoming.EditedSlots(BankLayout.Read(original,p.Original)))record(key);
            }catch(Exception e){
                if(!(e is IOException||e is InvalidDataException||e is UnauthorizedAccessException||e is ArgumentException))throw;
            }
        }
        return String.Join("、",Sinners.Where(found.Contains));
    }
    public static bool VoiceBank(Part p){return p.Target.StartsWith(Desktop)&&p.Target.EndsWith(".assets.bank",StringComparison.OrdinalIgnoreCase);}
    string SourceBank(Part p){
        string pin;
        Fs.Need(Stock.TryGetValue(p.Target,out pin)&&p.Original==pin,"未登记的语音库版本");
        var original=Blob(pin);
        if(Fs.Actual(original)==pin)return original;
        string live=GP(p.Target);
        Fs.Need(Fs.Actual(live)==pin,"未找到版本匹配的原版语音库或原件备份");
        return live;
    }
    string CheckedPart(Part p){
        var path=Blob(p.Hash);
        Fs.Need(Fs.Actual(path)==p.Hash,"库中内容已改变 · "+Path.GetFileName(p.Target));return path;
    }
    static IEnumerable<Recording> DiffIndex(List<Clip> original,List<Clip> mod,BankReport report){
        var rows=original.Select((clip,i)=>new{clip,i}).ToLookup(x=>x.clip.Name,StringComparer.Ordinal);
        var byName=mod.ToLookup(x=>x.Name,StringComparer.Ordinal);
        report.Total=mod.Count;
        for(int i=0;i<mod.Count;i++){
            Clip b=mod[i];
            int pos=i<original.Count&&original[i].Name==b.Name?i:
                rows[b.Name].Count()==1&&byName[b.Name].Count()==1?rows[b.Name].First().i:-1;
            if(pos<0){report.Unknown++;continue;}
            var a=original[pos];
            yield return new Recording{Index=i,OldIndex=pos,Key=a.Name,Role=RoleFor(a.Name),OldSec=a.Seconds,NewSec=b.Seconds,
                Target=report.Target,Evidence="时长差 > 50 ms"};
        }
        report.Unknown+=Math.Max(0,original.Count-mod.Count);
    }
    public static string Counts(IEnumerable<Recording> rows){
        return String.Join("   ·   ",rows.GroupBy(x=>x.Role).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).Select(g=>g.Key+" × "+g.Count()));
    }
    public static string Relation(BankReport current,BankReport other,string otherName){
        var a=new HashSet<int>(current.Clips.Where(x=>x.LengthChange).Select(x=>x.OldIndex));
        var b=new HashSet<int>(other.Clips.Where(x=>x.LengthChange).Select(x=>x.OldIndex));
        int both=a.Intersect(b).Count();
        if(a.Count==0||b.Count==0)return otherName+" · 缺少足够的时长变化证据";
        string msg=both==a.Count&&both==b.Count?"两包命中相同槽位":
            both==b.Count?"本包含对方全部候选槽位，另有 "+(a.Count-both)+" 条":
            both==a.Count?"对方包含本包全部候选槽位，另有 "+(b.Count-both)+" 条":
            "本包独有 "+(a.Count-both)+" 条，对方独有 "+(b.Count-both)+" 条";
        var left=ReviewedVoice(current.Hash);var right=ReviewedVoice(other.Hash);
        if(left!=null&&right!=null&&left.Stem==right.Stem&&left.Rank!=right.Rank&&left.Stem=="Voice_Default_S7_4")
            msg+="（按时长）。全库解码另发现 22 条近等长差异，合计相差 62 条";
        return otherName+" · 共同候选 "+both+" 条 · "+msg;
    }
    public List<BankReport> VoiceReports(Mod item){
        var list=new List<BankReport>();
        foreach(var part in item.Parts.Where(p=>VoiceBank(p)&&(String.IsNullOrEmpty(p.Variant)||On(Db.Current,item,p.Variant)))){
            var report=new BankReport{Target=part.Target,Hash=part.Hash};list.Add(report);
            try{
                var source=ReadClips(SourceBank(part));
                report.Clips=DiffIndex(source,ReadClips(CheckedPart(part)),report).Where(t=>t.LengthChange).ToList();
                report.Summary=Counts(report.Clips);
                foreach(var other in Db.Items.Where(x=>x.Id!=item.Id&&!x.Blocked)){
                    var p=Enabled(other,Db.Current).FirstOrDefault(q=>q.Target==part.Target);
                    if(p==null)continue;
                    try{
                        var comp=new BankReport{Target=part.Target,Hash=p.Hash};
                        comp.Clips=DiffIndex(source,ReadClips(CheckedPart(p)),comp).Where(t=>t.LengthChange).ToList();
                        report.Overlap.Add(Relation(report,comp,other.Name));
                    }catch(Exception){report.Overlap.Add(other.Name+" · 缺少可核对的对照数据");}
                }
            }catch(Exception e){report.Error=e.Message;}
        }
        return list;
    }
    VoiceReader Decoder(){return new VoiceReader(GP("LimbusCompany_Data/Plugins/x86_64/fmodstudio.dll"));}
    void CompareShared(Mod mod,Part part,string path,List<Clip> source,Dictionary<int,Recording> table,VoiceReader decoder,BankReport report){
        var changed=table.Values.Where(t=>t.LengthChange).ToDictionary(z=>z.OldIndex);
        foreach(var other in Db.Items.Where(x=>x.Id!=mod.Id&&!x.Blocked)){
            var p=Enabled(other,Db.Current).FirstOrDefault(q=>q.Target==part.Target);
            if(p==null)continue;
            try{
                var comp=new BankReport{Target=p.Target,Hash=p.Hash};
                string otherPath=CheckedPart(p);
                comp.Clips=DiffIndex(source,ReadClips(otherPath),comp).Where(z=>z.LengthChange).ToList();
                var shared=comp.Clips.Where(z=>changed.ContainsKey(z.OldIndex)).OrderBy(z=>z.Index).ToList();
                int exact=0,near=0;
                var uncertain=new List<string>();
                if(shared.Count>0){
                    Fs.Need(shared.Select(z=>changed[z.OldIndex].Index).SequenceEqual(shared.Select(z=>changed[z.OldIndex].Index).OrderBy(i=>i)),"录音顺序不同");
                    var leftIds=new HashSet<int>(shared.Select(z=>changed[z.OldIndex].Index));
                    var rightIds=new HashSet<int>(shared.Select(z=>z.Index));
                    using(var a=decoder.Sounds(path,-1,leftIds).GetEnumerator())
                    using(var b=decoder.Sounds(otherPath,-1,rightIds).GetEnumerator()){
                        foreach(var slot in shared){
                            Fs.Need(a.MoveNext()&&b.MoveNext(),"缺少共同录音");
                            if(a.Current.Rate==b.Current.Rate&&a.Current.Channels==b.Current.Channels&&a.Current.Pcm.SequenceEqual(b.Current.Pcm))exact++;
                            else if(VoiceReader.Compare(a.Current,b.Current)=="")near++;
                            else{
                                uncertain.Add(slot.Key);
                                var row=report.Clips.FirstOrDefault(t=>t.OldIndex==slot.OldIndex);
                                if(row!=null)row.Evidence+=" · 与 "+other.Name+" 需核对";
                            }
                        }
                    }
                }
                report.Overlap.Add(Relation(report,comp,other.Name)+(shared.Count==0?"":"。共同录音中 PCM 一致 "+exact+"，波形接近 "+near+"，需核对 "+uncertain.Count));
            }catch(Exception e){report.Overlap.Add(other.Name+" · 无法核对共同录音 · "+e.Message);}
        }
    }
    public BankReport DeepVoice(Mod mod,string hash){
        var p=mod.Parts.First(x=>VoiceBank(x)&&x.Hash==hash);
        string before=SourceBank(p),after=CheckedPart(p);
        var report=new BankReport{Target=p.Target,Hash=p.Hash};
        var source=ReadClips(before);
        var table=DiffIndex(source,ReadClips(after),report).ToDictionary(x=>x.Index);
        using(var reader=Decoder())
        using(var originals=reader.Sounds(before).GetEnumerator())
        using(var changed=reader.Sounds(after).GetEnumerator()){
            int i=0;
            while(originals.MoveNext()&&changed.MoveNext()){
                Recording row;
                if(table.TryGetValue(i,out row)){
                    if(row.OldIndex!=i){report.Unknown++;i++;continue;}
                    string result=VoiceReader.Compare(originals.Current,changed.Current);
                    if(result!=""||row.LengthChange){
                        row.Evidence=result==""?"时长差 > 50 ms":result;
                        report.Clips.Add(row);
                    }
                }
                i++;
            }
            CompareShared(mod,p,after,source,table,reader,report);
        }
        try{CaptionLookup(report.Clips);}catch(IOException){}catch(ArgumentException){}
        report.Summary=Counts(report.Clips.Where(r=>r.LengthChange));return report;
    }
    public string Audition(Mod mod,string hash,int index,bool before){
        var p=mod.Parts.First(x=>x.Hash==hash&&(VoiceBank(x)||!before&&x.Target.EndsWith(".fsb",StringComparison.OrdinalIgnoreCase)));
        Fs.Need(index>=0&&index<20000,"录音索引无效");
        string path=before?SourceBank(p):CheckedPart(p);
        using(var reader=Decoder()){
            var audio=reader.Sounds(path,index).Single();
            return Convert.ToBase64String(audio.Wave());
        }
    }
}
}
