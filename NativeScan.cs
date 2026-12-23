using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lmm {
public class NativeModuleInfo {
    public string Target = "", FileName = "", Entry = "", Version = "", ReadyLine = "";
    public bool Packed;
    public List<string> Capabilities = new List<string>();
    public List<string> Sinners = new List<string>();
    public List<string> Ids = new List<string>();
    public List<string> Hooks = new List<string>();
    public List<string> Signals = new List<string>();

    public string Summary() {
        if (Packed) return "特征不可读（可能已加壳或混淆）";
        var parts = new List<string>();
        foreach (string c in Capabilities) parts.Add(c);
        if (Sinners.Count >= 1 && Sinners.Count <= 3) parts.Add(String.Join("、", Sinners));
        if (!String.IsNullOrEmpty(Version)) parts.Add("v" + Version);
        if (parts.Count == 0) return "原生 ABI-1 模块（未检出已知游戏接口）";
        return String.Join(" · ", parts);
    }
}

public partial class Manager {
    static readonly string[] PackerSections = { "UPX0", "UPX1", ".vmp0", ".vmp1", ".themida", ".enigma", ".aspack" };
    static readonly string[] HookTokens = {
        "BattleUnitModel", "BattleUnitView", "SkillModel", "BattleSkillViewer",
        "OperationSkillSlot", "SkillCoinUIInfo", "BuffDetail", "CharacterAppearance",
        "CharacterAppearanceMangController", "MangSkillController", "ActivateMangBySkillID",
        "TimelineAsset", "ChangeSkillMotion", "FMODUnity", "FMOD.Studio",
        "PlayUnitVoice", "BgmPlaybackVolume", "FrameColor", "EgoSkillModel",
        "PassiveDetail", "MentalSystem"
    };
    static readonly Regex NativeIdRe = new Regex(@"(?<!\d)(1(?:0[1-9]|1[012])\d\d)(?:\d\d)?(?!\d)");
    static readonly Regex InitVerRe = new Regex(@"\bINITIALIZING\s+(?:[A-Za-z0-9_-]+\s+)?v?(\d+\.\d+(?:\.\d+)?)\b", RegexOptions.IgnoreCase);
    static readonly Regex ReadyVerRe = new Regex(@"\bREADY\s+(?:[A-Za-z0-9_-]+\s+)?v?(\d+\.\d+(?:\.\d+)?)\b", RegexOptions.IgnoreCase);
    static readonly Regex ReadyLineRe = new Regex(@"\b(?:INITIALIZING|READY)\b[^:\r\n]{0,40}:[^\r\n]{8,140}", RegexOptions.IgnoreCase);

    static bool HasAnyToken(string text, params string[] tokens) {
        foreach (string tok in tokens) {
            if (text.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }

    static bool HasPackerSection(byte[] data) {
        if (data.Length < 64 || BitConverter.ToUInt16(data, 0) != 0x5A4D) return false;
        int pe = BitConverter.ToInt32(data, 60);
        if (pe < 64 || pe > data.Length - 24 || BitConverter.ToUInt32(data, pe) != 0x4550) return false;
        int secCount = BitConverter.ToUInt16(data, pe + 6);
        int optSize = BitConverter.ToUInt16(data, pe + 20);
        int secOff = pe + 24 + optSize;
        if (secCount < 1 || secCount > 96 || secOff > data.Length - secCount * 40) return false;
        for (int i = 0; i < secCount; i++) {
            int h = secOff + i * 40;
            int len = 0;
            while (len < 8 && data[h + len] != 0) len++;
            string name = Encoding.ASCII.GetString(data, h, len).Trim();
            foreach (string p in PackerSections) {
                if (name.Equals(p, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        return false;
    }

    static string ExtractNativeStrings(byte[] data) {
        var sb = new StringBuilder(Math.Min(data.Length / 4, 262144));
        int n = data.Length;
        int start = -1;
        for (int i = 0; i < n; i++) {
            byte b = data[i];
            bool ok = b >= 0x20 && b <= 0x7E;
            if (ok) {
                if (start < 0) start = i;
            } else {
                if (start >= 0) {
                    int len = i - start;
                    if (len >= 4) {
                        if (len > 240) len = 240;
                        sb.Append(Encoding.ASCII.GetString(data, start, len));
                        sb.Append('\n');
                    }
                    start = -1;
                }
            }
        }
        if (start >= 0) {
            int len = n - start;
            if (len >= 4) {
                if (len > 240) len = 240;
                sb.Append(Encoding.ASCII.GetString(data, start, len));
                sb.Append('\n');
            }
        }
        // Scan UTF-16LE printable ASCII runs >= 6 chars.
        int uStart = -1;
        int uLen = 0;
        for (int i = 0; i + 1 < n; i += 2) {
            byte lo = data[i], hi = data[i + 1];
            bool ok = hi == 0 && lo >= 0x20 && lo <= 0x7E;
            if (ok) {
                if (uStart < 0) { uStart = i; uLen = 0; }
                uLen++;
            } else {
                if (uStart >= 0) {
                    if (uLen >= 6) {
                        int take = Math.Min(uLen, 140);
                        for (int k = 0; k < take; k++) sb.Append((char)data[uStart + k * 2]);
                        sb.Append('\n');
                    }
                    uStart = -1;
                }
            }
        }
        return sb.ToString();
    }

    static NativeModuleInfo InspectNativeModule(string path, string target) {
        if (String.IsNullOrEmpty(path) || String.IsNullOrEmpty(target)) return null;
        try {
            if (!File.Exists(Fs.Io(path))) return null;
            var fi = new FileInfo(Fs.Io(path));
            if (fi.Length < 64 || fi.Length > 67108864L) return null;
            byte[] data = File.ReadAllBytes(Fs.Io(path));
            var image = new NativeImage(data);
            var info = new NativeModuleInfo {
                Target = target,
                FileName = Path.GetFileName(target),
                Entry = image.Form ? "SkillFormSwitch_Initialize" : (image.Generic ? "LimbusVisualPlugin_Initialize" : "")
            };
            bool packer = HasPackerSection(data);
            string text = ExtractNativeStrings(data);

            if (HasAnyToken(text, "GetSkillName", "GetSkillSprite", "OperationSkillSlot", "SkillCoinUIInfo", "SkillInfoUI", "SkillIcon/", "SkillIconUI", "SetSkill", "GetSkillModel"))
                info.Capabilities.Add("技能替换");
            if (HasAnyToken(text, "TimelineAsset", "ChangeSkillMotion", "PlayableDirector", "Cutscene", "BattleSkillViewBase", "timelineAssets", "SkeletonAnimation", "Spine."))
                info.Capabilities.Add("演出动作");
            if (HasAnyToken(text, "CharacterAppearanceMangController", "MangSkillController", "ActivateMangBySkillID", "Mang_VisualOnly", "Fx_Mang"))
                info.Capabilities.Add("望环特效");
            else if (HasAnyToken(text, "EffectsRoot", "ParticleSystem", "Fx_BaseFx"))
                info.Capabilities.Add("角色特效");

            bool hasAudio = HasAnyToken(text, "FMODUnity", "FMOD.Studio", "PlayUnitVoice", "AudioClip", "AudioSource");
            bool hasBgm = HasAnyToken(text, "BgmPlaybackVolume", "BgmParameterUtility", "complete music reset", "BGM");
            if (hasAudio && hasBgm) info.Capabilities.Add("语音/BGM");
            else if (hasAudio) info.Capabilities.Add("语音/音频");

            if (HasAnyToken(text, "HasActivatedBuff", "GetActivatedBuffStack", "BUFF_UNIQUE_KEYWORD", "PassiveDetail", "MentalSystem", "Sanity"))
                info.Capabilities.Add("Buff 联动");
            if (HasAnyToken(text, "FrameColor", "FrameSprite", "CharacterPortrait", "PortraitSprite", "MaterialPropertyBlock", "Shader.Find"))
                info.Capabilities.Add("外观/边框");
            if (HasAnyToken(text, "EgoSkillModel", "EgoDetail", "ActivateEgo", "EgoAppearance"))
                info.Capabilities.Add("E.G.O 演出");

            foreach (string tok in HookTokens) {
                if (info.Hooks.Count >= 8) break;
                if (text.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0) info.Hooks.Add(tok);
            }

            var idSet = new HashSet<string>(StringComparer.Ordinal);
            var sinnerSet = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match match in NativeIdRe.Matches(text)) {
                string id5 = match.Groups[1].Value;
                int num;
                if (int.TryParse(id5.Substring(1, 2), out num) && num >= 1 && num <= Sinners.Length) {
                    idSet.Add(id5);
                    sinnerSet.Add(Sinners[num - 1]);
                }
            }
            if (sinnerSet.Count >= 1 && sinnerSet.Count <= 4) {
                foreach (string s in Sinners) {
                    if (sinnerSet.Contains(s)) info.Sinners.Add(s);
                }
                foreach (string id5 in idSet.OrderBy(x => x, StringComparer.Ordinal).Take(8)) info.Ids.Add(id5);
            }

            Match vm = InitVerRe.Match(text);
            if (!vm.Success) vm = ReadyVerRe.Match(text);
            if (vm.Success) info.Version = vm.Groups[1].Value;

            foreach (Match rm in ReadyLineRe.Matches(text)) {
                string line = rm.Value.Trim();
                if (line.Contains("%s") || line.Contains("%d") || line.Contains("%u")) continue;
                info.ReadyLine = line.Length > 130 ? line.Substring(0, 127) + "..." : line;
                break;
            }

            if (HasAnyToken(text, "MinHook", "MH_CreateHook", "DobbyHook")) info.Signals.Add("原生挂钩");
            if (HasAnyToken(text, "FMOD_Studio_EventInstance_Stop")) info.Signals.Add("FMOD Stop");

            info.Packed = packer || (info.Capabilities.Count == 0 && info.Hooks.Count == 0 &&
                !HasAnyToken(text, "il2cpp_", "UnityEngine", "BattleUnit", "SkillModel", "CharacterAppearance", "FMOD"));
            return info;
        } catch {
            return null;
        }
    }

    internal static bool NativePluginDll(Part p) {
        if (p == null || String.IsNullOrEmpty(p.Target)) return false;
        if (!p.Target.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return false;
        return p.Target.StartsWith(Visual, StringComparison.OrdinalIgnoreCase) ||
               p.Target.StartsWith(GuestBase, StringComparison.OrdinalIgnoreCase);
    }

    internal static void PopulateNativeModules(Mod m, Func<Part, string> resolveFile) {
        if (m == null) return;
        m.NativeModules.Clear();
        if (resolveFile == null || m.Parts == null) return;
        var list = new List<NativeModuleInfo>();
        foreach (Part p in m.Parts) {
            if (!NativePluginDll(p)) continue;
            string fp = resolveFile(p);
            if (String.IsNullOrEmpty(fp)) continue;
            NativeModuleInfo info = InspectNativeModule(fp, p.Target);
            if (info != null) list.Add(info);
        }
        m.NativeModules.AddRange(list.OrderBy(x => x.FileName, StringComparer.OrdinalIgnoreCase));
    }

    public static NativeModuleInfo NativeInfoFor(Mod m, Option opt) {
        if (m == null || opt == null || m.NativeModules == null || opt.Targets == null) return null;
        foreach (NativeModuleInfo info in m.NativeModules) {
            if (opt.Targets.Any(t => Match(info.Target, t))) return info;
        }
        return null;
    }

    public static string NativeSubtitle(Mod m, Option opt) {
        if (opt == null) return "";
        NativeModuleInfo info = NativeInfoFor(m, opt);
        if (info != null) return (opt.DefaultOff ? "默认关闭 · " : "") + info.Summary();
        if (opt.Targets != null && opt.Targets.Any(t => Fs.Eq.Equals(t, Visual + "frame.flag")))
            return (opt.DefaultOff ? "默认关闭 · " : "") + "宿主内置技能边框路由";
        return "";
    }
}
}
