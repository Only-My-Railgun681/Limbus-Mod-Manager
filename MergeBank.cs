using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using System.Text;
namespace Lmm {
public partial class Manager {
    // Offline evidence is tied to both files and to the pinned stock revision, never the mod name.
    sealed class VoiceEvidence {
        public string Stem,Main,Audio,Reason;public int Rank;
    }
    static readonly VoiceEvidence[] ReviewedBanks={
        new VoiceEvidence{Stem="Voice_Default_S7_3",Main="95feb62f4c31b2faf4034c14664b11a4aea8659876c8c524a34ce912e94205fa",Audio="3d74a2ef2e0c2cf257d33e0ea3afcffa172984ce2279347c0bbbf75921a600bc"},
        new VoiceEvidence{Stem="Voice_Default_S7_3",Main="6bbdb926eff47be16ad0ba014efa4faea3381327b8b5ffff1cfd9607333fa9f4",Audio="5d1b0681107daf02e1347de4062d53541a87458a97111082b507da4a9acb2e4f",Rank=1,
            Reason="共同的 95 条候选波形接近，编码有差异。另含 11015 的 5 条差异"},
        new VoiceEvidence{Stem="Voice_Default_S7_4",Main="36936d9180988b2ab36c3690553e6e1545e59a389fea52eeef4fcb38a73b064e",Audio="f9c43020ebfed6e8a1568139e9a30a9ec5128c35666071d19dd48e6a1833b153"},
        new VoiceEvidence{Stem="Voice_Default_S7_4",Main="36936d9180988b2ab36c3690553e6e1545e59a389fea52eeef4fcb38a73b064e",Audio="fc6bd94d89966b636423a151eb0ab8803b8af5d5ef071468e30f04ca1f061a3e",Rank=1,
            Reason="共同的 49 条候选逐样本相同。另有 62 条解码差异，含 22 条近等长录音，其中 2 条待试听"}
    };
    static VoiceEvidence ReviewedVoice(string hash){return ReviewedBanks.FirstOrDefault(x=>x.Audio==hash);}
    static bool UseReviewedPair(List<Mod> mods,Part[] main,Part[] audio,Decision[] defs){
        var refs=audio.Select(x=>ReviewedVoice(x.Hash)).ToArray();
        for(int i=0;i<refs.Length;i++)
            if(!Stock.ContainsKey(main[i].Target)||main[i].Original!=Stock[main[i].Target]||
               !Stock.ContainsKey(audio[i].Target)||audio[i].Original!=Stock[audio[i].Target]||
               refs[i]==null||refs[i].Main!=main[i].Hash||refs[i].Stem!=VoiceKey(main[i].Target))return false;
        int pick=Array.FindIndex(refs,x=>x.Rank==1);
        if(pick<0)return false;
        foreach(var d in defs){
            d.State="整库共用";d.Next=mods[pick].Id;d.Resolved=true;
            d.Reason=refs[pick].Stem+" · 同时勾选时使用「"+mods[pick].Name+"」的整对文件。"+refs[pick].Reason+"。只想保留较小范围时，关闭「"+mods[pick].Name+"」的这组语音。";
        }
        return true;
    }

    // Generic packet merge. Require the exact stock event bank and a common, unambiguous
    // sample layout. Preserve extension records and encoded packets without decoding them.
    sealed class BankLayout {
        const int Limit=268435456;
        const string Invalid="语音容器布局不兼容";
        sealed class Slot {
            public string Name,Hash;
            public int Head,HeaderSize,Start,Length;
            public ulong Meta;
        }
        sealed class Block {
            public int At,Length,Data,Snd,Codec;
            public Slot[] Slots;
        }
        readonly List<Block> blocks=new List<Block>();
        readonly byte[] bytes;
        readonly int directory;
        readonly string layout;
        static int Num(byte[] b,int at){return BitConverter.ToInt32(b,at);}
        static void Put(byte[] b,int at,int value){Buffer.BlockCopy(BitConverter.GetBytes(value),0,b,at,4);}
        static int Tag(byte[] b,int start,string word,int end){
            var key=Encoding.ASCII.GetBytes(word);
            for(int i=start;i<=end-4;i++)
                if(b[i]==key[0]&&b[i+1]==key[1]&&b[i+2]==key[2]&&b[i+3]==key[3])return i;
            return -1;
        }
        public static BankLayout Read(string path,string expected){
            Fs.Safe(path);Fs.Need(new FileInfo(Fs.Io(path)).Length<=Limit,Invalid);
            var data=File.ReadAllBytes(Fs.Io(path));Fs.Need(Fs.Hash(data)==expected,"录音库摘要已变化");
            return new BankLayout(data);
        }
        BankLayout(byte[] b){
            bytes=b;
            Fs.Need(b.Length>=80&&Num(b,0)==0x46464952&&Num(b,4)==b.Length-8&&Num(b,8)==0x20564546,Invalid);
            directory=Tag(b,12,"SNDH",Math.Min(b.Length-12,4194304));
            Fs.Need(directory>=12,Invalid);
            int length=Num(b,directory+4);
            Fs.Need(length>=12&&length<=132&&(length-4)%8==0&&directory+8+length<=b.Length,Invalid);
            int end=directory+8+length;
            var normalized=new MemoryStream();
            int previous=0;
            using(var sha=SHA256.Create()){
                for(int q=directory+12;q<end;q+=8){
                    int at=Num(b,q),size=Num(b,q+4);
                    Fs.Need(at>=end&&at>=previous+8&&at-previous<=4194304&&size>=60&&at<=b.Length-size&&at%32==0,Invalid);
                    int snd=Tag(b,Math.Max(previous,at-48),"SND ",at);
                    Fs.Need(snd>=previous&&snd+8<=at&&Num(b,snd+4)==size+at-snd-8,Invalid);
                    var prefix=new byte[at-previous];Buffer.BlockCopy(b,previous,prefix,0,prefix.Length);
                    if(previous==0){Put(prefix,4,0);Array.Clear(prefix,directory+12,length-4);}
                    Put(prefix,snd-previous+4,0);normalized.Write(prefix,0,prefix.Length);
                    Fs.Need(Num(b,at)==0x35425346&&Num(b,at+4)==1,Invalid);
                    int n=Num(b,at+8),h=Num(b,at+12),names=Num(b,at+16),total=Num(b,at+20),codec=Num(b,at+24);
                    Fs.Need(n>0&&n<=12000&&h>=8*n&&names>=4*n&&total>0&&60L+h+names+total==size&&(codec==15||codec==16),Invalid);
                    int pos=at+60,table=pos+h,data=table+names;
                    var block=new Block{At=at,Length=size,Data=data,Snd=snd,Codec=codec,Slots=new Slot[n]};
                    normalized.Write(b,at,20);normalized.Write(b,at+24,20);normalized.Write(b,table,names);
                    var seen=new HashSet<string>();
                    for(int i=0;i<n;i++){
                        int head=pos;Fs.Need(pos+8<=table,Invalid);
                        ulong v=BitConverter.ToUInt64(b,pos);pos+=8;
                        long offset=(long)((v>>7)&0x7ffffff)*32;
                        Fs.Need(offset<total&&(i==0?offset==0:offset+data>block.Slots[i-1].Start),Invalid);
                        bool more=(v&1)!=0;
                        while(more){
                            Fs.Need(pos+4<=table,Invalid);
                            uint ext=BitConverter.ToUInt32(b,pos);pos+=4;
                            int count=(int)((ext>>1)&0xffffff);Fs.Need(count<=table-pos,Invalid);
                            // Include extension kinds and sizes in the layout. Frequency, channel
                            // count and loop ranges may override the compact 64-bit sample header.
                            normalized.Write(b,pos-4,4);
                            uint type=ext>>25;
                            if(type==1||type==2||type==3)normalized.Write(b,pos,count);
                            pos+=count;more=(ext&1)!=0;
                        }
                        int index=Num(b,table+i*4);
                        Fs.Need(index>=4*n&&index<names,Invalid);
                        int last=Array.IndexOf(b,(byte)0,table+index,Math.Min(256,names-index));
                        Fs.Need(last>table+index,Invalid);
                        string name=Fs.Utf.GetString(b,table+index,last-table-index);
                        Fs.Need(!name.Any(Char.IsControl)&&seen.Add(name),"录音 ID 不唯一");
                        block.Slots[i]=new Slot{Head=head,HeaderSize=pos-head,Start=data+(int)offset,Name=blocks.Count+"/"+name,Meta=v&~(0x7ffffffUL<<7)};
                    }
                    Fs.Need(pos==table,Invalid);
                    for(int i=0;i<n;i++){
                        var s=block.Slots[i];
                        s.Length=(i+1<n?block.Slots[i+1].Start:at+size)-s.Start;
                        Fs.Need(s.Length>0&&s.Length%32==0,Invalid);
                        s.Hash=Fs.Hash(Fs.Utf.GetBytes(Fs.Hex(sha.ComputeHash(b,s.Head+8,s.HeaderSize-8))+Fs.Hex(sha.ComputeHash(b,s.Start,s.Length))));
                    }
                    blocks.Add(block);previous=at+size;
                }
            }
            Fs.Need(previous==b.Length,Invalid);layout=Fs.Hash(normalized.ToArray());
        }
        // A loose bank can omit complete final SND chunks. Only the stock event
        // directory may supply those chunks. Never guess a slot or repair a partial FSB.
        static bool EqualRange(byte[] a,int i,byte[] b,int j,int n){
            if(n<0||i<0||i>a.Length-n||j<0||j>b.Length-n)return false;
            for(int k=0;k<n;k++)if(a[i+k]!=b[j+k])return false;
            return true;
        }
        public byte[] CompleteTail(string file,out int restored){
            Fs.Safe(file);Fs.Need(new FileInfo(Fs.Io(file)).Length<=Limit,Invalid);
            return CompleteBytes(File.ReadAllBytes(Fs.Io(file)),out restored);
        }
        public byte[] CompleteBytes(byte[] input,out int restored){
            restored=0;
            Fs.Need(input.Length>=directory+12&&input.Length<=Limit&&Num(input,4)==input.Length-8&&
                EqualRange(input,0,bytes,0,4)&&EqualRange(input,8,bytes,8,directory-4)&&
                Num(input,directory+8)==Num(bytes,directory+8),Invalid);
            int length=Num(input,directory+4),stockLen=Num(bytes,directory+4);
            Fs.Need(length>=12&&length<=stockLen&&(length-4)%8==0,Invalid);
            int first=directory+12,end=directory+8+length,stockEnd=directory+8+stockLen;
            Fs.Need(end<=input.Length,Invalid);
            var spans=new List<Tuple<int,int>>();
            int previous=0,stockPrevious=0;
            bool stale=false;
            for(int q=first;q<end&&previous<input.Length;q+=8){
                var reference=blocks[spans.Count];
                int at=Num(input,q),declared=Num(input,q+4);
                Fs.Need(at>=end&&at>=previous+8&&at<=input.Length-60&&at%32==0,Invalid);
                int snd=Tag(input,Math.Max(previous,at-48),"SND ",at);
                Fs.Need(snd>=previous&&snd+8<=at&&Num(input,at)==0x35425346&&Num(input,at+4)==1,Invalid);
                int start=previous==0?end:previous,refStart=previous==0?stockEnd:stockPrevious;
                int gap=reference.Snd-refStart;
                Fs.Need(snd-start==gap&&EqualRange(input,start,bytes,refStart,gap),Invalid);
                for(int pad=snd+8;pad<at;pad++)Fs.Need(input[pad]==0,Invalid);
                int head=Num(input,at+12),names=Num(input,at+16),data=Num(input,at+20);
                long size64=60L+head+names+data;
                Fs.Need(Num(input,at+8)==reference.Slots.Length&&head>0&&names>0&&data>0&&
                    size64<=input.Length-at&&size64%32==0,Invalid);
                int size=(int)size64;
                int sndLength=Num(input,snd+4);
                if(declared!=size||sndLength!=size+at-snd-8){
                    // Some exporters leave the stock SND length and exclude the
                    // eight-byte chunk header in SNDH. Only accept this at exact EOF.
                    Fs.Need(at+size==input.Length&&spans.Count+1<blocks.Count&&
                        (declared==size||declared==size-8||declared==reference.Length)&&
                        (sndLength==size+at-snd-8||sndLength==Num(bytes,reference.Snd+4)),Invalid);
                    stale=true;
                }
                spans.Add(Tuple.Create(at,size));previous=at+size;
                stockPrevious=reference.At+reference.Length;
            }
            Fs.Need(spans.Count>0&&previous==input.Length,Invalid);
            if(spans.Count==blocks.Count){
                Fs.Need(!stale,Invalid);
                var whole=new BankLayout(input);whole.CheckDirectory(this);
                // Nothing is being spliced. The complete recording bank owns its
                // sample counts, but the original event/format directory must match.
                Fs.Need(whole.layout==layout,"录音目录或编码与本机原版不同");
                for(int j=0;j<blocks.Count;j++)for(int i=0;i<blocks[j].Slots.Length;i++){
                    var a=blocks[j].Slots[i];var b=whole.blocks[j].Slots[i];
                    Fs.Need(a.HeaderSize==b.HeaderSize&&(a.Meta&127UL)==(b.Meta&127UL)&&
                        ((b.Meta>>34)!=0||(a.Meta>>34)==0),"录音格式不符或缺少采样数 · "+a.Name);
                }
                return input;
            }
            // Unused entries must be vacant or match the original tail, possibly
            // shifted as a unit when the preserved blocks changed length.
            int delta=previous-stockPrevious;
            for(int q=first+spans.Count*8;q<end;q+=8){
                int at=Num(input,q),lengthAt=Num(input,q+4);
                var stock=blocks[(q-first)/8];
                Fs.Need(at==0&&lengthAt==0||lengthAt==stock.Length&&(at==stock.At||at==stock.At+delta),Invalid);
            }
            long total=bytes.Length;
            for(int i=0;i<spans.Count;i++)total+=spans[i].Item2-blocks[i].Length;
            Fs.Need(total>0&&total<=Limit,Invalid);
            var output=new byte[(int)total];
            int pos=0;stockPrevious=0;
            for(int i=0;i<blocks.Count;i++){
                var block=blocks[i];
                int gap=block.At-stockPrevious;
                Buffer.BlockCopy(bytes,stockPrevious,output,pos,gap);
                int at=pos+gap,snd=at-(block.At-block.Snd);
                bool keep=i<spans.Count;
                int lengthHere=keep?spans[i].Item2:block.Length;
                Buffer.BlockCopy(keep?input:bytes,keep?spans[i].Item1:block.At,output,at,lengthHere);
                Put(output,first+8*i,at);Put(output,first+8*i+4,lengthHere);
                Put(output,snd+4,at-snd-8+lengthHere);
                if(!keep)restored+=block.Slots.Length;
                pos=at+lengthHere;stockPrevious=block.At+block.Length;
            }
            Fs.Need(pos==output.Length,Invalid);
            Put(output,4,pos-8);
            var checkedBank=new BankLayout(output);
            checkedBank.CheckDirectory(this);
            return output;
        }
        public void CheckDirectory(BankLayout stock){
            Fs.Need(blocks.Count==stock.blocks.Count&&blocks.Select((b,i)=>
                b.Slots.Select(x=>x.Name).SequenceEqual(stock.blocks[i].Slots.Select(x=>x.Name))).All(ok=>ok),
                "录音目录的分段、名称或顺序与原版不同，不能借用原版主库");
        }
        // Same-length edits are visible in the actual packets if the encoder was
        // retained. A wholesale transcode alone is not evidence for every character.
        public IEnumerable<string> EditedSlots(BankLayout stock){
            CheckDirectory(stock);
            for(int i=0;i<blocks.Count;i++){
                var b=blocks[i];var reference=stock.blocks[i];
                if(b.Codec!=reference.Codec)continue;
                var changed=b.Slots.Where((s,j)=>s.Hash!=reference.Slots[j].Hash||s.Meta!=reference.Slots[j].Meta).ToList();
                if(changed.Count==b.Slots.Length&&changed.Count>1)continue;
                foreach(var slot in changed)yield return slot.Name;
            }
        }
        public MergeSource Compare(BankLayout stock){
            Fs.Need(blocks.Select(x=>x.Codec).SequenceEqual(stock.blocks.Select(x=>x.Codec)),"录音编码与原版不同，无法逐条确认改动");
            Fs.Need(layout==stock.layout,"事件目录、名称或录音头布局与原版不同");
            var changes=new MergeSource();int ordinal=0;
            for(int j=0;j<blocks.Count;j++)for(int i=0;i<blocks[j].Slots.Length;i++){
                var x=blocks[j].Slots[i];var o=stock.blocks[j].Slots[i];
                Fs.Need(x.Name==o.Name&&x.Meta==o.Meta&&x.HeaderSize==o.HeaderSize,"录音顺序、时长或格式改变 · "+o.Name);
                Fs.Need(blocks[j].Codec!=16||x.Length==o.Length,"FADPCM 录音块长度不兼容 · "+o.Name);
                if(x.Hash!=o.Hash){changes.Edits[x.Name]=x.Hash;changes.AudioIndices[x.Name]=ordinal;}
                ordinal++;
            }
            return changes;
        }
        public byte[] Build(List<BankLayout> banks,Dictionary<string,string> changes){
            if(changes.Count==0)return bytes;
            using(var stream=new MemoryStream()){
                int previous=0;
                for(int j=0;j<blocks.Count;j++){
                    var block=blocks[j];int skip=block.At-previous;
                    int start=checked((int)stream.Position+skip);
                    Fs.Need(start<=Limit-(block.Data-block.At),Invalid);
                    stream.Write(bytes,previous,block.Data-previous);
                    int data=(int)stream.Position;
                    for(int i=0;i<block.Slots.Length;i++){
                        var slot=block.Slots[i];string hash;
                        BankLayout donor=changes.TryGetValue(slot.Name,out hash)?banks.First(t=>t.blocks[j].Slots[i].Hash==hash):this;
                        var packet=donor.blocks[j].Slots[i];
                        int pos=(int)stream.Position;Fs.Need(pos<=Limit-packet.Length,"合并语音超过 256 MiB");
                        int head=start+slot.Head-block.At;
                        stream.Position=head;
                        stream.Write(BitConverter.GetBytes(slot.Meta|((ulong)((pos-data)/32)<<7)),0,8);
                        stream.Write(donor.bytes,packet.Head+8,slot.HeaderSize-8);
                        stream.Position=pos;stream.Write(donor.bytes,packet.Start,packet.Length);
                    }
                    int size=(int)stream.Position-start;
                    var buf=stream.GetBuffer();
                    Put(buf,directory+12+8*j,start);Put(buf,directory+16+8*j,size);
                    Put(buf,start+block.Snd-block.At+4,size+block.At-block.Snd-8);
                    Put(buf,start+20,(int)stream.Position-data);
                    if(block.Slots.Any(x=>changes.ContainsKey(x.Name))){
                        using(var sha=SHA256.Create())Buffer.BlockCopy(sha.ComputeHash(buf,start+60,size-60),0,buf,start+44,16);
                    }
                    previous=block.At+block.Length;
                }
                byte[] output=stream.ToArray();Put(output,4,output.Length-8);
                var check=new BankLayout(output).Compare(this);
                Fs.Need(check.Edits.Count==changes.Count&&changes.All(x=>check.Edits[x.Key]==x.Value),"合并后逐条校验失败");
                return output;
            }
        }
    }
}
}
