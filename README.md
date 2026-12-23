# LMM · Limbus Mod Manager

## [下载 LimbusModManager.exe](https://github.com/Only-My-Railgun681/Limbus-Mod-Manager/releases/download/v0.3.0/LimbusModManager.exe)

**Windows 10/11 64 位，下载这一个文件，双击即可。** 系统一般已自带运行环境。只有旧系统提示缺失时，才需要安装 [.NET Framework 4.8 运行时](https://dotnet.microsoft.com/download/dotnet-framework/net48)。

LMM 是《边狱公司》的模组管理器。可以管理本地模组、查看冲突和备份，还可以让兼容的 BepInEx 与原版 LVH 模组一起运行。

[版本说明与 SHA-256](https://github.com/Only-My-Railgun681/Limbus-Mod-Manager/releases/latest) · [反馈问题](https://github.com/Only-My-Railgun681/Limbus-Mod-Manager/issues)

> **仅限非商业用途，源码可见。** 可以免费使用、学习、研究、修改及免费分享。严禁任何形式的商用、倒卖、付费搬运或二次打包收费。修改或转载须保留版权声明、[完整许可](LICENSE)与联合署名 **Only.My.Railgun × Antigravity × Codex**。
>
> **Source available for noncommercial use only.** Free use, study, research, modification and free sharing are permitted. Commercial use, resale, paid redistribution and paid repackaging are prohibited. Keep the copyright notice, [license](LICENSE) and joint credit **Only.My.Railgun × Antigravity × Codex** in modified and redistributed copies.

## 可以做什么

- 拖入模组整包，选择组件，按罪人、人格或 E.G.O 筛选。支持自定义封面与多套方案。
- 对照语音与文字。兼容的语音库可以共用或合并，同一条录音有不同改动时可以试听后选留。
- 在更新后核对已部署文件。出现加载异常时，查看诊断依据，再决定是否停用相应组件。

## 第一次使用

1. 先让 Steam 版游戏下载完资源，然后退出游戏。
2. 将上方的单文件版放进单独的文件夹，和游戏、缓存、模组库分开。无需解压，也不用再下载 ZIP 或源码。
3. 打开 `LimbusModManager.exe`，在「存储」核对游戏与 Unity 缓存目录。
4. 把完整模组包拖入「部署」页，展开选择需要的组件。遇到前置安装或插件信任提示，先核对来源。安装前置会立即写入游戏目录。
5. 退出游戏后点「部署」。有冲突时先选留，遇到本机缓存差异时先核对备份提示。需要事先检查文件时，可用「更多操作 → 查看改动清单」。
6. 部署完成后点「启动游戏」。在「加载器」查看加载记录，在「诊断」排查更新影响和报错。

## 两个加载器怎么选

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
