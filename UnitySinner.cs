using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lmm {
static partial class UnitySinner {
    const int MaxInfoBytes = 16 * 1024 * 1024;
    const int MaxMetaBytes = 8 * 1024 * 1024;
    const int MaxBlockBytes = 64 * 1024 * 1024;
    const long TailLimit = 1310720L;

    static readonly Dictionary<string, string> EngMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
        { "yisang", "李箱" },
        { "faust", "浮士德" },
        { "donquixote", "堂吉诃德" },
        { "ryoshu", "良秀" },
        { "meursault", "默尔索" },
        { "honglu", "鸿璐" },
        { "heathcliff", "希斯克利夫" },
        { "ishmael", "以实玛利" },
        { "rodion", "罗佳" },
        { "sinclair", "辛克莱" },
        { "outis", "奥提斯" },
        { "gregor", "格里高尔" }
    };

    static readonly Regex PrefabRe = new Regex(
        @"Prefab/SD/(?:[^/\x00?]{1,40}/){0,4}(\d{5})_([A-Za-z]+)_[^/\x00?]{1,80}Appearance\.prefab",
        RegexOptions.IgnoreCase);
    static readonly Regex SkillIconRe = new Regex(
        @"SkillIcon/(1(?:0[1-9]|1[012])\d\d)\d\d\.png",
        RegexOptions.IgnoreCase);
    static readonly Regex IdRe = new Regex(@"(?<!\d)1(0[1-9]|1[012])\d\d(?!\d)");

    struct Block {
        public long UStart, CStart;
        public uint USize, CSize;
        public ushort Flags;
    }

    sealed class BundleReader {
        readonly FileStream stream;
        readonly long dataOff;
        readonly List<Block> blocks;
        readonly long totalU;
        int cachedIdx = -1;
        byte[] cachedData;

        public BundleReader(FileStream stream, long dataOff, List<Block> blocks, long totalU) {
            this.stream = stream;
            this.dataOff = dataOff;
            this.blocks = blocks;
            this.totalU = totalU;
        }

        byte[] ReadBlock(int idx) {
            if (idx == cachedIdx && cachedData != null) return cachedData;
            Block b = blocks[idx];
            if (b.USize > MaxBlockBytes || b.CSize > MaxBlockBytes) return null;
            if (dataOff < 0 || b.CStart < 0 || dataOff + b.CStart + b.CSize > stream.Length) return null;
            byte[] raw = ReadExact(stream, dataOff + b.CStart, (int)b.CSize);
            if (raw == null) return null;
            uint comp = (uint)(b.Flags & 0x3F);
            byte[] decoded;
            if (comp == 0) {
                if (raw.Length != (int)b.USize) return null;
                decoded = raw;
            } else if (comp == 2 || comp == 3) {
                decoded = Lz4Decode(raw, (int)b.USize);
                if (decoded == null) return null;
            } else {
                return null;
            }
            cachedIdx = idx;
            cachedData = decoded;
            return decoded;
        }

        int FindBlock(long pos) {
            int lo = 0, hi = blocks.Count - 1;
            while (lo <= hi) {
                int mid = (lo + hi) >> 1;
                Block b = blocks[mid];
                if (pos < b.UStart) hi = mid - 1;
                else if (pos >= b.UStart + b.USize) lo = mid + 1;
                else return mid;
            }
            return -1;
        }

        public byte[] ReadRange(long startU, int length) {
            if (length < 0 || startU < 0 || startU > totalU || length > totalU - startU) return null;
            byte[] outBuf = new byte[length];
            if (length == 0) return outBuf;
            int idx = FindBlock(startU);
            if (idx < 0) return null;
            long cur = startU;
            int written = 0;
            while (written < length) {
                if (idx >= blocks.Count) return null;
                Block b = blocks[idx];
                if (cur < b.UStart || cur >= b.UStart + b.USize) return null;
                int boff = (int)(cur - b.UStart);
                int avail = (int)(b.USize - boff);
                int take = Math.Min(avail, length - written);
                uint comp = (uint)(b.Flags & 0x3F);
                if (comp == 0) {
                    if (b.USize != b.CSize) return null;
                    if (dataOff < 0 || b.CStart < 0 || dataOff + b.CStart + boff + take > stream.Length) return null;
                    byte[] slice = ReadExact(stream, dataOff + b.CStart + boff, take);
                    if (slice == null) return null;
                    Buffer.BlockCopy(slice, 0, outBuf, written, take);
                } else {
                    byte[] data = ReadBlock(idx);
                    if (data == null) return null;
                    Buffer.BlockCopy(data, boff, outBuf, written, take);
                }
                cur += take;
                written += take;
                idx++;
            }
            return outBuf;
        }
    }

    static byte[] ReadExact(FileStream s, long pos, int count) {
        if (pos < 0 || count < 0 || pos > s.Length || count > s.Length - pos) return null;
        s.Position = pos;
        byte[] buf = new byte[count];
        int off = 0;
        while (off < count) {
            int n = s.Read(buf, off, count - off);
            if (n <= 0) return null;
            off += n;
        }
        return buf;
    }

    static byte[] Lz4Decode(byte[] src, int ulen) {
        if (src == null || ulen < 0 || ulen > MaxBlockBytes) return null;
        byte[] dst = new byte[ulen];
        int si = 0, di = 0;
        while (si < src.Length) {
            int token = src[si++];
            int litLen = token >> 4;
            if (litLen == 15) {
                int extra;
                do {
                    if (si >= src.Length) return null;
                    extra = src[si++];
                    litLen += extra;
                } while (extra == 255);
            }
            if (litLen < 0 || litLen > src.Length - si || litLen > ulen - di) return null;
            Buffer.BlockCopy(src, si, dst, di, litLen);
            si += litLen;
            di += litLen;
            if (si >= src.Length) break;
            if (si + 2 > src.Length) return null;
            int offset = src[si] | (src[si + 1] << 8);
            si += 2;
            if (offset <= 0 || offset > di) return null;
            int matchLen = (token & 0x0F) + 4;
            if ((token & 0x0F) == 15) {
                int extra;
                do {
                    if (si >= src.Length) return null;
                    extra = src[si++];
                    matchLen += extra;
                } while (extra == 255);
            }
            if (matchLen < 0 || matchLen > ulen - di) return null;
            for (int i = 0; i < matchLen; i++) {
                dst[di + i] = dst[di - offset + i];
            }
            di += matchLen;
        }
        return di == ulen ? dst : null;
    }

    static ushort U16BE(byte[] b, ref int p) {
        ushort v = (ushort)((b[p] << 8) | b[p + 1]);
        p += 2;
        return v;
    }

    static uint U32BE(byte[] b, int o) {
        return ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
    }

    static uint U32BE(byte[] b, ref int p) {
        uint v = U32BE(b, p);
        p += 4;
        return v;
    }

    static uint U32LE(byte[] b, int o) {
        return (uint)b[o] | ((uint)b[o + 1] << 8) | ((uint)b[o + 2] << 16) | ((uint)b[o + 3] << 24);
    }

    static ulong U64BE(byte[] b, int o) {
        return ((ulong)U32BE(b, o) << 32) | U32BE(b, o + 4);
    }

    static ulong U64BE(byte[] b, ref int p) {
        ulong v = U64BE(b, p);
        p += 8;
        return v;
    }

    static ulong U64LE(byte[] b, int o) {
        return (ulong)U32LE(b, o) | ((ulong)U32LE(b, o + 4) << 32);
    }

    static int I32(byte[] b, ref int p, bool be) {
        if (p + 4 > b.Length) throw new EndOfStreamException();
        int v = be ? (int)U32BE(b, p) : (int)U32LE(b, p);
        p += 4;
        return v;
    }

    static uint U32(byte[] b, ref int p, bool be) {
        if (p + 4 > b.Length) throw new EndOfStreamException();
        uint v = be ? U32BE(b, p) : U32LE(b, p);
        p += 4;
        return v;
    }

    static long I64(byte[] b, ref int p, bool be) {
        if (p + 8 > b.Length) throw new EndOfStreamException();
        long v = be ? (long)U64BE(b, p) : (long)U64LE(b, p);
        p += 8;
        return v;
    }

    static string ReadCString(byte[] b, ref int p, int limit) {
        int end = p;
        while (end < limit && b[end] != 0) end++;
        if (end >= limit) return null;
        string s = Encoding.ASCII.GetString(b, p, end - p);
        p = end + 1;
        return s;
    }

    static string SinnerFromId(string id5) {
        if (id5 == null || id5.Length != 5 || id5[0] != '1') return null;
        int num;
        if (!int.TryParse(id5.Substring(1, 2), out num)) return null;
        if (num >= 1 && num <= Manager.Sinners.Length) return Manager.Sinners[num - 1];
        return null;
    }

    public static HashSet<string> ScanBundleSinners(string path,List<string> names=null,TextureScan pictures=null,HashSet<string> prefabIds=null) {
        // Only publish bundle identities once the complete object table has been checked.
        var identities = new List<string>();
        HashSet<string> result = new HashSet<string>(StringComparer.Ordinal);
        if (String.IsNullOrEmpty(path)) return result;
        try {
            if (!File.Exists(Fs.Io(path))) return result;
            using (var f = new FileStream(Fs.Io(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                if (f.Length < 64) return result;
                int hlen = (int)Math.Min(512L, f.Length);
                byte[] hdr = ReadExact(f, 0, hlen);
                if (hdr == null || hlen < 32) return result;
                if (Encoding.ASCII.GetString(hdr, 0, 8) != "UnityFS\0") return result;

                int hp = 8;
                uint fmt = U32BE(hdr, ref hp);
                if (ReadCString(hdr, ref hp, hlen) == null) return result;
                if (ReadCString(hdr, ref hp, hlen) == null) return result;
                if (hp + 20 > hlen) return result;
                hp += 8; // totalSize
                uint csize = U32BE(hdr, ref hp);
                uint usize = U32BE(hdr, ref hp);
                uint flags = U32BE(hdr, ref hp);
                if (csize == 0 || csize > MaxInfoBytes || usize == 0 || usize > MaxInfoBytes) return result;

                long pos = hp;
                if (fmt >= 7) pos = (pos + 15L) & ~15L;
                bool infoAtEnd = (flags & 0x80u) != 0;
                long infoPos = infoAtEnd ? f.Length - csize : pos;
                byte[] rawInfo = ReadExact(f, infoPos, (int)csize);
                if (rawInfo == null) return result;

                uint comp = flags & 0x3Fu;
                byte[] info;
                if (comp == 0) {
                    if (rawInfo.Length != (int)usize) return result;
                    info = rawInfo;
                } else if (comp == 2 || comp == 3) {
                    info = Lz4Decode(rawInfo, (int)usize);
                    if (info == null) return result;
                } else {
                    return result;
                }

                int bp = 16; // skip 16-byte hash
                if (bp + 4 > info.Length) return result;
                int blockCount = (int)U32BE(info, ref bp);
                if (blockCount <= 0 || blockCount > 200000) return result;
                var blocks = new List<Block>(blockCount);
                long uAcc = 0, cAcc = 0;
                for (int i = 0; i < blockCount; i++) {
                    if (bp + 10 > info.Length) return result;
                    uint bu = U32BE(info, ref bp);
                    uint bc = U32BE(info, ref bp);
                    ushort bf = U16BE(info, ref bp);
                    blocks.Add(new Block { UStart = uAcc, CStart = cAcc, USize = bu, CSize = bc, Flags = bf });
                    uAcc += bu;
                    cAcc += bc;
                }

                if (bp + 4 > info.Length) return result;
                int nodeCount = (int)U32BE(info, ref bp);
                if (nodeCount <= 0 || nodeCount > 50000) return result;
                long sfOffset = -1, sfSize = 0;
                for (int i = 0; i < nodeCount; i++) {
                    if (bp + 20 > info.Length) return result;
                    long noff = (long)U64BE(info, ref bp);
                    long nsize = (long)U64BE(info, ref bp);
                    if (noff < 0 || nsize < 0 || noff > uAcc - nsize) return result;
                    uint nfl = U32BE(info, ref bp);
                    string name = ReadCString(info, ref bp, info.Length);
                    if (name == null) return result;
                    if(pictures!=null&&name.EndsWith(".resS",StringComparison.OrdinalIgnoreCase))
                        pictures.Streams.Add(name,Tuple.Create(noff,nsize));
                    if ((nfl & 4u) != 0 &&
                        !name.EndsWith(".resS", StringComparison.OrdinalIgnoreCase) &&
                        !name.EndsWith(".resource", StringComparison.OrdinalIgnoreCase)) {
                        if (sfOffset >= 0) {
                            if (names != null) return result;
                            continue;
                        }
                        sfOffset = noff;
                        sfSize = nsize;
                    }
                }
                if (sfOffset < 0) return result;

                long dataOff = infoAtEnd ? pos : pos + csize;
                if ((flags & 0x200u) != 0) dataOff = (dataOff + 15L) & ~15L;
                if (dataOff + cAcc > (infoAtEnd ? infoPos : f.Length)) return result;
                var reader = new BundleReader(f, dataOff, blocks, uAcc);

                byte[] sfHdr = reader.ReadRange(sfOffset, 48);
                if (sfHdr == null) return result;
                uint ver = U32BE(sfHdr, 8);
                bool be;
                uint metaSize;
                long doff, metaOff;
                if (ver >= 22) {
                    be = sfHdr[16] != 0;
                    metaSize = U32BE(sfHdr, 20);
                    doff = (long)U64BE(sfHdr, 32);
                    metaOff = sfOffset + 48;
                } else if (ver >= 9) {
                    metaSize = U32BE(sfHdr, 0);
                    doff = U32BE(sfHdr, 12);
                    be = sfHdr[16] != 0;
                    metaOff = sfOffset + 20;
                } else {
                    return result;
                }
                if (metaSize == 0 || metaSize > MaxMetaBytes) return result;

                byte[] meta = reader.ReadRange(metaOff, (int)metaSize);
                if (meta == null) return result;
                int mp = 0;
                if (ReadCString(meta, ref mp, meta.Length) == null) return result;
                if (mp + 5 > meta.Length) return result;
                mp += 4; // targetPlatform
                bool enableTypeTree = meta[mp++] != 0;

                int typeCount = I32(meta, ref mp, be);
                if (typeCount <= 0 || typeCount > 100000) return result;
                var abTypes = new HashSet<int>();
                for (int i = 0; i < typeCount; i++) {
                    int classId = I32(meta, ref mp, be);
                    if (classId == 142) abTypes.Add(i);
                    if (pictures!=null && classId == 28) pictures.Types.Add(i);
                    mp += 3; // isStripped (1) + scriptTypeIndex (2)
                    if (classId == 114) mp += 16;
                    mp += 16; // oldTypeHash
                    if (mp > meta.Length) return result;
                    if (enableTypeTree) {
                        int nc = I32(meta, ref mp, be);
                        int sb = I32(meta, ref mp, be);
                        if (nc < 0 || sb < 0) return result;
                        mp += nc * 32 + sb;
                        if (mp > meta.Length) return result;
                        if (ver >= 21) {
                            int dc = I32(meta, ref mp, be);
                            if (dc < 0) return result;
                            mp += dc * 4;
                            if (mp > meta.Length) return result;
                        }
                    }
                }
                if (pictures!=null ? pictures.Types.Count==0 || be || ver!=22 : abTypes.Count == 0) return result;

                int objCount = I32(meta, ref mp, be);
                if (objCount <= 0 || objCount > 500000) return result;
                mp = (mp + 3) & ~3;
                for (int i = 0; i < objCount; i++) {
                    if (mp + (ver >= 22 ? 24 : 20) > meta.Length) return result;
                    mp += 8; // pathId
                    long bStart = ver >= 22 ? I64(meta, ref mp, be) : (long)U32(meta, ref mp, be);
                    uint bSize = U32(meta, ref mp, be);
                    int typeIdx = I32(meta, ref mp, be);
                    if(pictures!=null){
                        if(pictures.Types.Contains(typeIdx)&&bSize>=112&&bStart>=0&&doff>=0&&doff<=sfSize&&bStart<=sfSize-doff-bSize)
                            pictures.Visit(reader.ReadRange,sfOffset+doff+bStart,bSize);
                        continue;
                    }
                    if (!abTypes.Contains(typeIdx) || bSize == 0) continue;

                    if (names != null) {
                        if (identities.Count != 0 || doff < 0 || bStart < 0 || doff > sfSize || bSize < 5 || bStart > sfSize - doff - bSize) return result;
                        var head = reader.ReadRange(sfOffset + doff + bStart, (int)Math.Min(260u,bSize));
                        if (head == null) return result;
                        int offset = 0, length = I32(head,ref offset,be);
                        if (length <= 0 || length > head.Length - 4) return result;
                        identities.Add(new UTF8Encoding(false,true).GetString(head,4,length));
                        continue;
                    }
                    int take = (int)Math.Min((long)bSize, TailLimit);
                    long readPos = sfOffset + doff + bStart + (bSize - take);
                    byte[] tail = reader.ReadRange(readPos, take);
                    if (tail == null) continue;
                    string text = Encoding.ASCII.GetString(tail);

                    var allHits = new HashSet<string>(StringComparer.Ordinal);
                    var nonBase = new HashSet<string>(StringComparer.Ordinal);
                    foreach (Match match in PrefabRe.Matches(text)) {
                        string id5 = match.Groups[1].Value;
                        if(prefabIds!=null)prefabIds.Add(id5);
                        string eng = match.Groups[2].Value;
                        string sinner;
                        if (!EngMap.TryGetValue(eng, out sinner)) sinner = SinnerFromId(id5);
                        if (sinner == null) continue;
                        allHits.Add(sinner);
                        if (!id5.EndsWith("01", StringComparison.Ordinal)) nonBase.Add(sinner);
                    }
                    var chosen = nonBase.Count > 0 ? nonBase : allHits;
                    if (chosen.Count == 0) {
                        foreach (Match match in SkillIconRe.Matches(text)) {
                            string sinner = SinnerFromId(match.Groups[1].Value);
                            if (sinner != null) chosen.Add(sinner);
                        }
                    }
                    if (chosen.Count >= 1 && chosen.Count <= 3) {
                        foreach (string s in chosen) result.Add(s);
                        break;
                    }
                }
                if(pictures!=null)pictures.Finish(reader.ReadRange);
                if (names != null) names.AddRange(identities);
            }
        } catch {
            // Best-effort metadata scan; never break import/startup on malformed bundles.
        }
        return result;
    }

    public static void CollectFromText(string text, HashSet<string> found) {
        if (String.IsNullOrEmpty(text)) return;
        foreach (Match match in IdRe.Matches(text)) {
            int num;
            if (int.TryParse(match.Groups[1].Value, out num) && num >= 1 && num <= Manager.Sinners.Length) {
                found.Add(Manager.Sinners[num - 1]);
            }
        }
        foreach (string s in Manager.Sinners) {
            if (text.Contains(s)) found.Add(s);
        }
        foreach (var kv in EngMap) {
            if (text.IndexOf(kv.Key, StringComparison.OrdinalIgnoreCase) >= 0) found.Add(kv.Value);
        }
        if (text.IndexOf("pinky", StringComparison.OrdinalIgnoreCase) >= 0) found.Add("辛克莱");
        if (text.IndexOf("bari", StringComparison.OrdinalIgnoreCase) >= 0 ||
            text.IndexOf("purpletear", StringComparison.OrdinalIgnoreCase) >= 0) found.Add("良秀");
    }
}

public partial class Manager {
    public static bool HasSinner(Mod m, string sinner) {
        if (m == null || String.IsNullOrEmpty(m.Sinner) || String.IsNullOrEmpty(sinner)) return false;
        return m.Sinner.Split('、').Any(s => s == sinner);
    }

    internal static bool ValidSinnerSpec(string spec) {
        if (String.IsNullOrEmpty(spec)) return true;
        return spec.Split('、').All(s => Sinners.Contains(s));
    }

    static string Guess(string text) {
        var found = new HashSet<string>(StringComparer.Ordinal);
        UnitySinner.CollectFromText(text, found);
        var ordered = Sinners.Where(s => found.Contains(s)).ToArray();
        return ordered.Length == 0 ? "" : String.Join("、", ordered);
    }

    public static string DetectSinners(Mod m, Func<Part, string> resolveFile) {
        if (m == null) return "";
        var found = new HashSet<string>(StringComparer.Ordinal);
        if (resolveFile != null && m.Parts != null) {
            foreach (Part p in m.Parts) {
                if (p == null || p.Target == null || !p.Target.StartsWith("cache/", StringComparison.OrdinalIgnoreCase)) continue;
                string fp = resolveFile(p);
                if (String.IsNullOrEmpty(fp) || !File.Exists(Fs.Io(fp))) continue;
                foreach (string s in UnitySinner.ScanBundleSinners(fp)) found.Add(s);
            }
        }
        var nativeInfos = m.NativeModules != null && m.NativeModules.Count > 0
            ? m.NativeModules
            : new List<NativeModuleInfo>();
        if (nativeInfos.Count == 0 && resolveFile != null && m.Parts != null) {
            foreach (Part p in m.Parts) {
                if (!NativePluginDll(p)) continue;
                string fp = resolveFile(p);
                if (String.IsNullOrEmpty(fp) || !File.Exists(Fs.Io(fp))) continue;
                var ni = InspectNativeModule(fp, p.Target);
                if (ni != null) nativeInfos.Add(ni);
            }
        }
        foreach (NativeModuleInfo ni in nativeInfos) {
            if (ni.Sinners == null || ni.Sinners.Count == 0) continue;
            var owner = m.Options == null ? null : m.Options.FirstOrDefault(o => o.Targets != null && o.Targets.Any(t => Fs.Eq.Equals(t, ni.Target)));
            if (owner != null && owner.DefaultOff) continue;
            foreach (string s in ni.Sinners) found.Add(s);
        }
        var dllNames = m.Parts == null
            ? new string[0]
            : m.Parts.Where(x => x != null && x.Target != null && x.Target.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                .Select(x => Path.GetFileNameWithoutExtension(x.Target))
                .ToArray();
        string text = String.Join(" ", new[] {
            m.Name ?? "",
            m.Folder ?? "",
            m.Guids == null ? "" : String.Join(" ", m.Guids),
            String.Join(" ", dllNames)
        });
        UnitySinner.CollectFromText(text, found);
        var ordered = Sinners.Where(s => found.Contains(s)).ToArray();
        return ordered.Length == 0 ? "" : String.Join("、", ordered);
    }
}
}
