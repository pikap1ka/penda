# Penda Core SDK 2.1 · 授权范围与分发说明

## Core

声音核心的实现、构建脚本、测试和命令行示例使用 GNU GPL 第 3 版，仅此版本。适用范围为 src/、example/、tests/、根目录 build.ps1 与 test.ps1，以及由这些实现生成的默认、Light 和 Studio 版 Penda.Core.dll。[LICENSE](LICENSE) 是完整协议。[NOTICE](NOTICE) 列出第 7(b) 条的署名要求。

- 自己使用或修改，无需公开。允许免费分享或收费出售原版和修改版。接收者仍可按 GPLv3 再分发。
- 分发时请保留适用的版权、许可及免责说明。修改版须标明修改及相关日期，按 GPLv3 第 5 条许可受覆盖的整体。分发 DLL 时须按第 6 条提供这一版的完整对应源码和构建所需文件。可以把它们随 DLL 一起提供。改过代码后请同步更新所附源码。
- 第 7(b) 条要求保留下列作者署名。随包保留 NOTICE 即可，无需指定文件名、关于页、广告或弹窗。

> This software uses Penda Core, developed by pika.

## 与客户端一起分发

Penda Developer Edition 使用本 SDK 中的 Core。两者的实现代码均采用 GPLv3（仅第 3 版）。分发开发版时，请提供客户端和所用 Core 版本的完整对应源码与构建文件。

如果自制界面和 Core 结合构成受 GPL 覆盖的单一程序，分发该程序时须按 GPLv3 提供相应的整体源码，并保留上述署名。

## 独立配套代码

contract/（含 Penda.Contracts.dll 的接口源码）、community/ 的墨迹试音台示例和 tools/LocalPacks.cs 各自适用 [Apache License 2.0](LICENSE-APACHE-2.0)。再分发这些组件须遵守相应许可，包括保留适用声明、附许可文本、标注改动等。独立的设备适配模块另附自己的许可。设备表、第三方 MOD、用户音库及其他素材按各自授权处理。

## 运行环境

构建和离线示例使用系统 .NET Framework，实时后端使用 Windows WASAPI 和 waveOut。系统组件适用各自条款。源码和核心 DLL 均不附运行时、驱动、第三方设备表、第三方音频库或独立音频文件。

## 预设和声音

七种预设的控制逻辑、摩擦模型、落笔合成与混音代码适用同一许可证。档位从 0 开始，ID 用于持久化选择。原理和参数见 README.md 与 contract/API.md。

| 档位 | ID | 名称 | 主要摩擦模型 |
|---|---|---|---|
| 0 | 0 | 奶油 | Glide.cs 的 Glide |
| 1 | 1 | 水润 | Film.cs 的 Dew 及 Glide |
| 2 | 2 | 板面 | Friction.cs 内的 Tablet 共振模型 |
| 3 | 5 | 细纹 | Friction.cs 的 graphite 混合 |
| 4 | 4 | 纸笺 | Materials.cs 的 Letter |
| 5 | 6 | 炭砂 | Materials.cs 的 Charcoal |
| 6 | 3 | 砂糖 | Materials.cs 的 Sugar |

Palette.cs 记录名称和顺序。Impacts.cs、PressureTones.cs、Detail.cs 和 SoundMixer.cs 共同处理落笔音色、变化及立体声。未传音库时使用独立的合成示例。文件名 Nylon.csv、Honey.pcm、SoftContacts.pcm 只用于说明和调用可选流接口。此源码包不包含这三项数据，也不授予外部素材的使用权。使用自备素材时，请自行确认授权。