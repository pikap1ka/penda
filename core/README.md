# Penda Core · SDK 2.1

Penda Core 实现采用 GNU 通用公共许可证第 3 版（仅此版本，GPL-3.0-only）。分发时请按第 7 条附加条款保留署名 `This software uses Penda Core, developed by pika.`。分发 `Penda.Core.dll` 时，请按第 6 条提供对应源码。接口库 `Penda.Contracts` 仍采用 Apache-2.0。详见 [LICENSE](LICENSE)、[NOTICE](NOTICE) 和 [THIRD-PARTY.md](THIRD-PARTY.md)。

Penda Core 2 把归一化的笔速、压感、落笔峰值和位置转换为立体声笔触音效。离线输出 44.1 kHz、16 位有符号 PCM，实时模式通过 Windows 播放设备输出。七种预设都有内置合成示例，可在没有音库文件的环境独立构建和运行。

默认版和轻笔测试版保留七个笔触。Studio 另含五个分类笔触。三版均支持动态参数、三层本地采样、笔状态映射、效果处理和电平读数。接口、参数表和开发示例见 [SDK.md](SDK.md)。设备适配与声音处理分开，由宿主把归一化数据交给核心。

## 在 Windows 上构建

需要 Windows PowerShell 5.1 和 64 位 .NET Framework 4.x 自带的 C# 编译器。脚本使用系统程序集，无需联网或还原包。在本目录运行以下命令，输出目录可另选。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -OutDir .\bin\default
& .\bin\default\Example.exe
& .\bin\default\SdkExample.exe
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -OutDir .\bin\studio -Studio
& .\bin\studio\SdkExample.exe
```

基础示例使用离线模式，输入压感 0.10，默认输出 `Penda Core 2.0.0: 0.1`。`example/Program.cs` 负责构造实例，`contract/Example.cs` 展示通过接口初始化、提交帧、生成采样和停止的过程。`example/SdkExample.cs` 演示列出笔触、调参、加入抬笔采样、提交倾角和使用自定义效果。`Penda.Contracts.dll` 声明公共接口，`Penda.Core.dll` 实现接口。

接入 v2 宿主时，保留宿主自带的 `Penda.Contracts.dll`。只向宿主提供本次生成的 `Penda.Core.dll`。进程内加载的 DLL 拥有与宿主相同的权限，请只加载自己构建或信任的代码。接口约定见 [API.md](contract/API.md)。

## 输入与播放

入口为 `Penda.Core.Engine`，实现 `Penda.Contracts.IPenCore`。两程序集版本均为 `2.0.0.0`，与旧版单声道接口不兼容。单一控制线程串行调用。每个实例仅初始化一次。

1. 调用 `Initialize` 选择模式。`-1` 离线，`0` 自动，`1` 短缓冲，`2` 稳定，`3` waveOut。自动模式优先使用共享 WASAPI，连续启动或输出失败时可改用 waveOut。模式变更时先释放旧实例。
2. 用 `Update(new Parameters(slot, volume, startX, x, y, impact, space))` 调整预设、音量、曲线、落笔音和空间感。默认值为 `(3, .55, 0, 50, 50, .70, .72)`。音量是线性增益，音量、落笔音和空间感均为 0 到 1。`x`、`y` 为 5 到 95 的整数百分数。`startX` 为 0 到 `x - 1`，表示起笔阈值。
3. 用 `Process(new PenFrame(timeMs, speed, rawPressure, hasPressure))` 提交帧。时间为从零起算的非递减毫秒数，速度与原始压感都在 0 到 1 之间。调用方负责设备量程归一化。提交用户曲线处理前的值。`hasPressure=false` 时该值直接作为权重。`MapPressure` 供查询当前曲线，调用它不会发声。
4. `RawPeak` 表示同一次接触的原始峰值。`Hardware` 决定峰值是否映射，`HasPressure` 独立决定连续压感是否映射。`X`、`Y` 为调用方按 [接口约定](contract/API.md) 换算好的位置，范围 −1 到 1，正向为右和下。抬笔后尾音保留最后的位置。
5. `Process` 返回映射压感、落笔请求 `Strike` 和活动标记 `Active`。接受落笔请求，或有接触且速度、映射压感和音量都大于零时，活动标记为真。离线 `Render(short[])` 填充非空偶数长度数组，左右声道交织。实时模式超过 100 ms 无新输入时按零速衰减。只改参数不会延长时效或重新触发落笔。
6. `CancelLanding()` 取消待发落笔。`Stop` 清空待发落笔及活动输入并重置时间基准，允许自然衰减，之后可再次提交帧。实时后端由后台线程打开及重连，通过 `Failed`、`Status`、`Report()` 检查故障。`TotalWrites` 统计已提交的块数，`TotalSound` 统计其中至少一个采样绝对值超过 8 的块数。最后调用 `Dispose` 释放实例。

## 预设与可选音库

`src/Impacts.cs` 和 `src/PressureTones.cs` 负责七种落笔音的合成及压力变化。`src/Detail.cs` 管理每种预设的八个微变化。`src/SoundMixer.cs` 混合落笔音与持续摩擦，调整左右位置和深度。下表列出各档持续摩擦的代码位置。

| 档位 | 稳定 ID | 预设 | 摩擦合成代码 |
| --- | --- | --- | --- |
| 0 | 0 | 奶油 | `Glide.cs` |
| 1 | 1 | 水润 | `Film.cs`、`Glide.cs` |
| 2 | 2 | 板面 | `Friction.cs` 的 Tablet |
| 3 | 5 | 细纹 | `Friction.cs` 的 Graphite |
| 4 | 4 | 纸笺 | `Materials.cs` 的 Letter |
| 5 | 6 | 炭砂 | `Materials.cs` 的 Charcoal |
| 6 | 3 | 砂糖 | `Materials.cs` 的 Sugar |

独立运行时，`Initialize(mode)` 直接生成七档示例。若宿主拥有兼容音库，可用 `Initialize(mode, openBank)` 提供按名称返回只读流的委托。首次初始化时核心读取 `Nylon.csv`、`Honey.pcm`、`SoftContacts.pcm`，关闭流并缓存合成结果。同一程序集生命周期内保持同一音库。启用音库会改变奶油、水润和板面的落笔音。源码与 DLL 都不含这些文件。

`Nylon.csv` 建议使用 UTF-8，允许带 BOM。文件最多 65536 个原始字节，含 BOM 和换行。必须恰好有 120 行，每行最多 1024 个字符（不含换行），包含 96 个以英文逗号分隔的整数，取值为 0 到 1000。支持 LF 和 CRLF，末行可省略换行或保留一个换行。末行换行后不得再有空行或其他内容。

核心在分块读取时检查这些限制，无需流支持定位。若文件超过上限或格式有误，初始化会抛出 `InvalidDataException`，关闭已打开的流且不写入缓存。修正数据后可重新初始化。离线回归会用内存中生成的测试数据检查上述边界和失败后的重试，无需音库。

## 只调低「细纹」预设

先运行下列命令，得到修改前的试听文件。这里使用默认曲线和离线测试输入，不需要连接绘图设备。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -OutDir .\check\before -IncludeTests
& .\check\before\Tests.exe .\contract\frames.csv default
```

在源码副本中打开 `src/Friction.cs`，搜索 `double graphite=`。在 `Friction.Voice.Render` 内找到这一行。

```csharp
double graphite=(.70*velvet+(.35+.19*weight)*wood+(.19+.35*rough)*lead+.18*hush)*1.15;
```

只把这行末尾的 `1.15` 改为 `0.90` 并保存。这会减小细纹摩擦声进入限幅器之前的增益，保留原有的落笔音。其他六种预设有各自的合成分支。重新构建到新目录。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -OutDir .\check\softer -IncludeTests
& .\check\softer\Tests.exe .\contract\frames.csv default
```

分别双击 `check/before/medium.wav` 和 `check/softer/medium.wav`，在相同播放音量下比较一秒中压笔触。也可以比较两份 `metrics.csv` 的 `medium` 行。压感应同为 0.50，修改后的 RMS 应降低。要在宿主内使用此次修改，只需选用 `check/softer/Penda.Core.dll`。

## 增强轻笔响应与复测

默认构建保留原曲线。测试版只修改 `src/PressureCurve.cs` 的低压响应。以下命令将测试版输出到独立目录。构建脚本会拒绝用另一种版本覆盖已有核心。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -OutDir .\bin\light -Light
& .\bin\light\Example.exe
```

`-Light` 启用 `LIGHT` 条件编译。设起笔阈值为 `s = startX / 100`，上限为 `e = min(0.25, x / 100)`。只有 `s < p < e` 时才把下式的结果交给原有映射函数。

```text
r = (e - p) / (e - s)
p' = p + 2.0 * (p - s) * r * r
```

默认设置下，输入 0.10 的结果为 0.172。上限处平滑接回原曲线，起笔阈值、用户控制点和指针模式保持原值。要试验更轻微的增强，可将 `BoostLight` 中的 `2.0` 调小，并相应更新 `tests/Tests.cs` 中 `light` 行期望值。修改后在单独目录重跑以下命令。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1 -OutDir .\check
```

测试分别构建并运行三版，结果写入 `check/default`、`check/light` 和 `check/studio`。每行使用全新离线实例，严格采用 [frames.csv](contract/frames.csv) 的参数。速度 0.57、音量 0.55、档位 3、落笔音 0.70、空间感 0.72、位置居中、随机种子 44517。每次提交一帧并生成 441 个立体声帧，共 882 个交织采样。从 0 毫秒开始，每 10 毫秒一次，持续一秒。每行重复两次以确认可复现。

- `curve.csv` 记录默认曲线在 0 到 1 之间每隔 0.01 的结果。
- `metrics.csv` 记录压感、活动标记、双声道全体 PCM 样本的均方根值、以 32768 为基准的 dBFS、绝对峰值、块数以及原始小端 PCM 的 SHA-256。零信号的 dBFS 记为 `-Infinity`。
- 六个同名 WAV 可用于检查声音。自动测试要求轻笔测试版仅 `light` 行 RMS 增加，其他五行的 PCM 哈希逐行相同。Studio 的原有细纹预设保持默认版输出。测试还会检查每种笔触、各参数的效果、采样、回调异常、峰值映射、起笔时间窗、尾音位置、左右声道、取消待发落笔、生命周期、参数范围及曲线单调性。

如有可用于测试的兼容音库，运行测试时可额外指定 `-BankDir <音库目录>`。脚本用同一份 DLL 分进程测试两种模式。有音库的输出放在各版本目录中，纯合成对照放在各自的 `synthetic/` 子目录。六个固定用例都使用细纹预设，该预设不依赖音库。请妥善保管音库及使用它生成的测试文件。

这些测试全程离线。实际播放延迟、设备切换和驱动兼容性需在目标音频设备上验证。


## 自制窗口

[墨迹试音台](community/README.md) 演示如何用 WPF 创建自己的窗口、画布和参数面板。设备扩展可独立实现 IDeviceAdapter。两个模块分别选择和恢复，使用同一份 Penda.Contracts.dll。
