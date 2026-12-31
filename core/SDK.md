# 声音扩展开发

SDK 2.1 增加的是可选接口。`Penda.Core`、`Penda.Contracts` 的程序集版本仍是 `2.0.0.0`，`ApiVersion` 仍是 2。开发新宿主请使用附带的契约库。加载旧 v2 核心时，逐项用 `as` 检查支持能力。只有 `IPenCore` 时仍可按原有七档使用。旧版契约库没有新接口，部署含扩展的核心前需要支持这些接口的宿主。设备模块与声音模块分开选择。声音核心不实现 `IReportDecoder` 或 `IDeviceAdapter`。

## 先运行示例

以下命令在源码根目录运行，编译要求见 [README](README.md)。使用独立输出目录。`-Studio` 与仅用于对比轻笔响应的 `-Light` 互斥。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Studio -OutDir .\bin\studio
& .\bin\studio\SdkExample.exe
```

[完整示例](example/SdkExample.cs) 在离线模式中生成抬笔采样并渲染 20 块音频，输出笔触数、可调参数数目及状态。省去 `-Studio` 建立默认七档版本。三版均可运行同一示例。

## 笔触和分类

`Initialize` 成功后读取 `IBrushCatalog.GetBrushes()`。数组下标就是 `Parameters.Slot`，目录稳定键 `Key` 用于保存选择。不要把旧预设的存档 ID 或 `BaseSlot` 当作新笔触的目录下标。`BaseSlot` 仅用于复用已有图案和底层合成。`Name`、`Group`、`Description` 可直接用于分类列表和悬停说明。

| 下标 | 稳定键 | 分组 | 笔触 | BaseSlot |
| ---: | --- | --- | --- | ---: |
| 0 | glide | 顺滑 | 奶油 | 0 |
| 1 | dew | 顺滑 | 水润 | 1 |
| 2 | tablet | 顺滑 | 板面 | 2 |
| 3 | graphite | 纸笔 | 细纹 | 3 |
| 4 | letter | 纸笔 | 纸笺 | 4 |
| 5 | charcoal | 颗粒 | 炭砂 | 5 |
| 6 | sugar | 颗粒 | 砂糖 | 6 |
| 7 | pencil | 纸笔 | 木杆铅笔 | 3 |
| 8 | felt | 顺滑 | 羊毛毡 | 0 |
| 9 | glass | 硬面 | 磨砂玻璃 | 2 |
| 10 | chalk | 硬面 | 黑板粉笔 | 5 |
| 11 | linen | 颗粒 | 画布纤维 | 4 |

末五项只在 Studio 构建中出现。`src/Catalog.cs` 的 `MakeBrushes` 维护顺序和说明，`src/SoundMixer.cs` 的 `Colour` 实现附加笔触的处理。木杆铅笔强调低频共鸣，羊毛毡减弱高频，磨砂玻璃突出细粒，黑板粉笔响应压力，画布纹理由笔速驱动。增加一项时同时追加目录描述和对应的声音处理分支，更新自动测试中的目录长度与范围断言。目录可有 1 至 128 项。所有稳定键由不超过 48 个 ASCII 字母、数字、点号、下划线或短横组成。

## 读取和调整参数

`IParameterSet.GetControls()` 返回中文名称、分组、类型、单位、范围、步长、初始值和选项。`GetValue` 和 `SetValue` 按键操作。以下示例适用于已初始化的 `IPenCore core`。

```csharp
var controls = core as IParameterSet;
if (controls != null) {
    foreach (var field in controls.GetControls()) {
        if (field.Key == "speed.gain") controls.SetValue(field.Key, 125);
        if (field.Key == "fx.reverb") controls.SetValue(field.Key, 15);
    }
}
```

所有滑杆步长为 1。开关只接受 0 和 1，选项从 0 开始。未启用的效果按原路径输出。动态改参不会创建落笔事件。笔压、笔速及位置在下一笔输入生效，采样音量和效果在下一音频块生效。

| 参数键 | 范围 | 默认 | 含义 |
| --- | --- | ---: | --- |
| `pressure.gain` | 0–200% | 100 | 曲线映射后的压感及峰值增益 |
| `pressure.smooth` | 0–180 ms | 0 | 按帧时间平滑连续笔压，保留起笔峰值 |
| `contact.debounce` | 0–150 ms | 32 | 上次抬笔后再次接受落笔的最小间隔 |
| `speed.gain` | 0–200% | 100 | 摩擦速度比例 |
| `speed.accel` | 0–100% | 0 | 根据当前速度与相邻帧的提速量增强速度 |
| `tone.variation` | 0–100% | 100 | 内置落笔的八种变体与响度、明暗变化，0 为固定变体 |
| `sample.down` | 0–150% | 100 | 落笔采样音量 |
| `sample.rub` | 0–150% | 100 | 摩擦采样音量 |
| `sample.up` | 0–150% | 100 | 抬笔采样音量 |
| `sample.random` | 开关 | 1 | 同层的随机变体，有多个时避免相邻重复，关闭后固定用第一条 |
| `space.pan` | −100–100% | 0 | 负值偏左，正值偏右 |
| `space.depth` | −100–100% | 0 | 负值偏远，正值偏近 |
| `fx.reverb` | 0–100% | 0 | 双通道反馈延迟产生短混响 |
| `fx.low`、`fx.high` | −12–12 dB | 0 | 低频、高频增益 |
| `fx.filter` | 0–100% | 0 | 数值越大，高频衰减越强 |
| `fx.limit` | 开关 | 0 | 软限幅，内置处理后振幅不超过 8192 |
| `pen.tilt` | 0–100% | 0 | 两轴倾角影响声像和远近 |
| `pen.rotation` | 0–100% | 0 | 旋转角度的正弦分量影响左右声像 |
| `pen.eraser`、`pen.side1`、`pen.side2` | 选项 0–3 | 0 | 不映射、笔压减半、笔压乘 1.5、静音 |

`IExpressivePen.SetPenExtras` 在每次 `Process` 前设置一次。两轴倾角为 −90 到 90 度，旋转为 0 到 360 度，`Buttons` 的第 0、1 位表示侧键。只标记实际可用的 `Available` 特征，未提交时视为无额外输入。多个压力动作同时生效时增益相乘并限至 0 到 1。声像和深度偏移仍受 `Parameters.Space` 影响，设为零时混响和输出回调之前的左右声道相同。

## 加入自己的 WAV

宿主解码本地 WAV，再调用 `ISampleBank.SetSamples`。独立开发者也可以直接提交内存中的 PCM。每层接受 1 到 8 条单声道 44100 Hz 有符号 PCM16，每条最长 10 秒。提交时复制采样，传 `new short[0][]` 清空该层。文件读取、路径选择和解码由宿主完成，核心没有文件搜索逻辑。

| 层 | 建议文件名 | 播放时机 |
| --- | --- | --- |
| `Down` | `down.wav`、`down1.wav` 至 `down7.wav` | 确认落笔时播放，受落笔音和峰值影响 |
| `Rub` | `rub.wav`、`rub1.wav` 至 `rub7.wav` | 有效运动时循环，随笔速和压力调整 |
| `Up` | `up.wav`、`up1.wav` 至 `up7.wav` | 一次有效接触结束时播放一次，悬停或 Stop 不会触发 |

三层叠加到原音色，每层同时播放一条，下一次触发同层时重新开始。抬笔采样在接触结束后播放，内置摩擦尾音则自然衰减。没有提交采样时不添加声音。`Stop` 清空等待队列和额外采样状态，下一帧允许重新计时。

## 自定义处理与状态

`IProcessingChain.Configure(pressure, motion, effect)` 同时替换三个回调。任一参数为 null 时使用相应内置路径。三个参数都为 null 可清除自定义处理。示例中的 `Softer` 是立体声回调。以下两个类可用于定制曲线和笔速。

```csharp
sealed class Ease : IPressureProcessor {
    public double Map(double raw, Parameters settings) {
        return Math.Sqrt(raw);
    }
}
sealed class Slow : IMotionProcessor {
    public double Transform(PenFrame frame, PenExtras extras) {
        return frame.Speed * .75;
    }
}
```

自定义压力函数代替原曲线，应为无副作用的纯函数，零压仍保持零。自定义笔速函数使用原始帧。两者必须返回 0 到 1 的有限值，随后仍可调节增益。压力和笔速回调运行在控制线程。输出回调在音频线程上处理已完成内置效果的 PCM，使用参数指定的帧偏移和数量，单次至多 1024 个立体声帧。禁止阻塞、分配内存、保留音频缓冲区或在处理时回调引擎。抛出异常的回调会停用。非法数值也会停用对应输入回调。输出回调处理隔离的临时块，异常时保留本块输入。重新调用 `Configure` 可恢复回调。

`ICoreMeters.ReadMeters()` 返回当前笔触、压感、笔速、最近渲染块的峰值、三层采样数量和停用回调计数。适合界面低频轮询。线程内执行的代码拥有宿主权限，错误隔离不能限制恶意代码、超时或死锁。只使用可信插件。

## 验证

运行 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1 -OutDir .\check`。`tests/SdkTests.cs` 检查笔触输出是否各异、所有参数是否生效、变体与采样、回调正常及异常路径、抬笔与重连。固定输入、原版七档和双声道检查见 [README](README.md)。
