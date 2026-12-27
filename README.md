# LMM · Limbus Mod Manager v0.5.1

## [下载最新已发布的 LimbusModManager.exe](https://github.com/Only-My-Railgun681/Limbus-Mod-Manager/releases/latest/download/LimbusModManager.exe)

**Windows 10/11 64 位，下载这一个文件，双击即可。** 系统一般已自带运行环境。只有旧系统提示缺失时，才需要安装 [.NET Framework 4.8 运行时](https://dotnet.microsoft.com/download/dotnet-framework/net48)。

LMM 是《边狱公司》的模组管理器。可以管理本地模组、查看冲突和备份，分别核对 BepInEx 和原版 LVH 的加载情况。

[版本说明](https://github.com/Only-My-Railgun681/Limbus-Mod-Manager/releases/latest) · [SHA-256 校验文件](https://github.com/Only-My-Railgun681/Limbus-Mod-Manager/releases/latest/download/LimbusModManager.exe.sha256) · [反馈问题](https://github.com/Only-My-Railgun681/Limbus-Mod-Manager/issues)

本页介绍 **v0.5.1**。上面的链接指向最新公开版本。请在同一个发布页下载程序与 SHA-256 校验文件，使用 PowerShell 的 `Get-FileHash .\LimbusModManager.exe -Algorithm SHA256` 核对。

> **游戏更新后**　Steam Build 27565855 上曾出现 BepInEx 793 无法启动的情况。若加载器提示「暂不兼容」，请勿反复重装或删除缓存。可先使用独立 LVH 或独立皮肤。

> **仅限非商业用途，源码可见。** 可以免费使用、学习、研究、修改及免费分享。严禁任何形式的商用、倒卖、付费搬运或二次打包收费。修改或转载须保留版权声明、[完整许可](LICENSE)与联合署名 **Only.My.Railgun × Antigravity × Codex**。
>
> **Source available for noncommercial use only.** Free use, study, research, modification and free sharing are permitted. Commercial use, resale, paid redistribution and paid repackaging are prohibited. Keep the copyright notice, [license](LICENSE) and joint credit **Only.My.Railgun × Antigravity × Codex** in modified and redistributed copies.

## 也推荐试试 [浮士德启动器（FaustLauncher）](https://github.com/f0lkskill/FaustLauncher)

**FolkSkill** 制作的社区启动器，集成了汉化自动更新、界面美化和扩展管理。想省心维护汉化或调整游戏界面，推荐去作者的[项目主页](https://github.com/f0lkskill/FaustLauncher)看看。感谢 FolkSkill 为边狱巴士玩家做的工具！

两个项目独立维护。LMM 不附带浮士德启动器或 WarpHook。请避免用两个工具同时修改同一份文件。

## 可以做什么

- 拖入模组整包，选择组件，按罪人、人格或 E.G.O 筛选。支持自定义封面与多套方案。
- 对照语音与文字。兼容的语音库可以共用或合并，同一条录音有不同改动时可以试听后选留。
- 在更新后核对已部署文件。出现加载异常时，查看诊断依据，再决定是否停用相应组件。

## v0.5.1 导入指南

- **整合包**　把 ZIP、7z、RAR 或文件夹整体拖入。皮肤、语音、文字、BepInEx 和原版 LVH 可以放在同一包内。展开模组选择组件，切换语音变体时主库与录音库一起切换。
- **皮肤**　支持单个或多个两级缓存目录下的 `__data`。没有附带卸载文件也可以导入。请保留两级目录名，部署时确认本机备份。单独拖入无目录信息的文件时，必须能唯一匹配本机缓存。
- **语音**　本机 FMOD 目录里须有同名的原版主库与录音库。可拖入完整文件对，也可以只拖入 `.assets.bank`，主库沿用本机原件。只有布局、编码和槽位兼容的录音才能逐条合并。遇到整库重编码或版本不一致，请按冲突提示选留。
- **汉化**　支持 `LMM.Text.1`、`Lang/语言目录`、`Localize/CN` 和 `LLC_zh-CN` 下的普通 JSON，也可直接添加同名表。默认目录为 `LLC_zh-CN`，可跟随游戏 `Lang/config.json` 的 `lang` 设置。只比较已有 ID、技能等级和支持的文字字段。完整表中相对本机原件的所有文字差异都可能被视为修改，请先核对文字对照，尤其是不同版本的汉化。当汉化文件被浮士德启动器或零协会更新器还原或更新后，部署预览会提示确认备份当前文件并以新版汉化重新合并（停用或恢复时则解除托管并保留新版汉化）；纯富文本标签变化（如 `<color>`）不会误判为版本不兼容。
- **插件与配置**　支持 `BepInEx/config` 的子目录。保留玩家的 `BepInEx.cfg`，不执行安装脚本。原生插件仍需信任。看到挂钩或 FMOD 停止事件提示时，请先核对作者与来源。静态检查无法证明插件安全。
- **升级**　右键「换新版本」会保留相同组件 ID 的开关。已删除的 ID 从各方案移除，改名后的新 ID 采用新版默认值。包内 `lmm.json` 的选项只能引用已识别的文件，无法指定额外写入位置。

## 第一次使用

1. 先让 Steam 版游戏下载完资源，然后退出游戏。
2. 将上方的单文件版放进单独的文件夹，和游戏、缓存、模组库分开。无需解压，也不用再下载 ZIP 或源码。
3. 打开 `LimbusModManager.exe`，在「存储」核对游戏与 Unity 缓存目录。
4. 把完整模组包拖入「部署」页，展开选择需要的组件。遇到前置安装或插件信任提示，先核对来源。安装前置会立即写入游戏目录。
5. 退出游戏后点「部署」。有冲突时先选留，遇到本机缓存差异时先核对备份提示。需要事先检查文件时，可用「更多操作 → 查看改动清单」。
6. 部署完成后点「启动游戏」。在「加载器」查看加载记录，在「诊断」排查更新影响和报错。

## 两个加载器怎么选

先看「加载器」页。**更新后待验证**表示旧日志已经过期，正常启动一次游戏后再核对。**暂不兼容**表示当前加载器所需的标准入口缺失，请等待兼容版本。原版 LVH 有单独的启动记录，显示「部分可用」时请查看具体提示。

如果只想保留皮肤，可在「部署」展开模组，保留总开关并关闭插件组件，再通过「更多操作 → 查看改动清单」确认。某个辛克莱 11018 和白月骑士·巴里 10414 的缓存外观可独立部署。紫泪 10415 v0.3.4 没有独立缓存皮肤。文件部署成功不代表战斗演出已经生效。

- 只用 BepInEx 插件时，无需另装 LVH。可以拖入兼容的 BepInEx 6 IL2CPP Windows x64 前置整包。
- 完整 LVH 包常自带宿主。单个插件缺宿主时，才需另外提供可信的原版宿主。不要重复运行模组包自带的安装器。
- 双开需要兼容的前置和插件组合。文件检查不能保证每个版本的实机效果，也不能确认第三方程序安全。只运行可信来源的代码。

## 还原与求助

退出游戏后，选择「更多操作 → 还原为原版（保留外部模组）」。核对清单后点「确认恢复」。此操作仅还原 LMM 管理的模组文件。独立安装的前置在「加载器 → 管理前置…」中处理。还原前请保留管理器的数据和备份。

通过「更多操作 → 导出求助包（隐藏隐私）」生成诊断材料。发送前请自行复核，并说明游戏版本、模组版本和复现步骤。

## 已经在用 ZIP 版

原 ZIP 版仍可用，需保留其中的 DLL、后台程序和适配文件。切换到单文件版时，退出旧版，直接打开上方下载的新 EXE。默认沿用同一 Windows 用户的本机模组库、设置和备份。不要同时运行两版，也不要删除原有管理器数据。

单文件版内置适配表。同目录下可选的 `adapters/*.json` 仍优先读取。语音和封面处理会短暂启动第二个同名后台进程。

## 从源码构建

在 Windows x64 上安装 .NET Framework 4.8 和 PowerShell 7。使用当前分支的源码，在源码目录运行 `pwsh -NoProfile -File ./build.ps1 -SingleFile`，生成 `bin/single/LimbusModManager.exe`。省略 `-SingleFile` 可构建含独立命令行程序的多文件版。原始 v0.3.0 标签保留 ZIP 版源码。

本项目为非官方社区工具。程序不附带游戏、加载器或第三方模组。适配描述和文件校验值仅用于本机识别。

主创与美术指导　Only.My.Railgun  
AI 联合开发　Antigravity 与 Codex
