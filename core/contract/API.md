# Penda Contracts 2 · Penda Developer Edition · Windows

系统 .NET Framework 4.x、AnyCPU。运行 powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -OutDir .\bin 获取 Penda.Contracts.dll。不要将 Contracts.cs 编入插件或宿主。核心文件 Penda.Core.dll，程序集简单名 Penda.Core，契约和核心 AssemblyVersion 均为 2.0.0.0。公开密封类 Penda.Core.Engine 有无参构造函数并实现 IPenCore。ApiVersion 为 2，Id 可显示且非空。v1 单声道 DLL 不兼容。插件可以使用当前用户的权限，兼容性或摘要无法证明可信。

单一控制线程串行调用，每实例 Initialize 一次。0 自动，1 低延迟，2 稳定，3 waveOut，-1 离线。实时后端在 Core 的工作线程运行。可传返回只读流的 openBank 委托，按名提供 Nylon.csv、Honey.pcm、SoftContacts.pcm，由 Core 关闭流。宿主在同一核心程序集生命期内固定使用同一套资源，允许预热并缓存，只在首次初始化读取。传 null 使用不依赖文件的合成示例，音色可有不同。示例不需要外部音频。离线种子 44517，实时按会话随机。

- Update 默认 Parameters(3,.55,0,50,50,.70,.72)。档位 0..6 对应稳定 ID 0/1/2/5/4/6/3。Volume、Impact、Space 是 0..1 线性音量、落笔音、空间感。StartX 为 0..X-1，X/Y 为 5..95 整数百分数。MapPressure 仅绘图，不发声。改参数不能重触落笔或延长输入时效。
- Process 一帧，TimeMs 是本会话单调非递减毫秒，可有小数。Speed 为无量纲 0..1 笔速。RawPressure 和 RawPeak 均为量程归一化后、用户曲线前的 0..1。HasPressure 决定连续压感是否映射，Hardware 决定起笔峰值是否映射，分别仅一次。指针的替代权重跳过映射。SpeedOnly 表示纯笔速模式。Touching 表示允许发声且有接触。Blocked 表示控件输入，取消待发落笔。Released 表示已抬起，允许与 Touching 同帧表示完整短点。Confirmed 为峰值已有连续报告，ChangedSource 为来源切换，ReleaseLag 为释放到本帧的整数毫秒 0..100。构造函数默认模拟已确认、居中的笔触。
- X/Y 已归一到 -1..1，正向为右、下。调用方在落笔时固定当前屏幕或试笔区，将每轴相对位置映射为 t=clamp(2*(value-start)/size-1,-1,1)，传 t*(2-abs(t))。尾音固定最后位置。返回 Pressure 为本帧的映射值，Strike 为接受的起笔请求，Active 为 Strike 或有效摩擦（有接触、笔速、映射值和音量均为正）。实际提交块数、超过 ±8 的非静音块数见 TotalWrites、TotalSound，另有 Status、Failed 和 Report()。
- 离线 Process 后 Render 填满非空偶数长度 short[]，44100 Hz PCM16，左右交织。离线以帧时间和已渲染时长推进，实时保留原 100 ms 失效保护。实时不调用 Render。CancelLanding 取消待发起笔。Stop 可重复，复位时间、接触与等待队列，不重建输出，允许尾音自然衰减和下一笔。Dispose 幂等，初始化失败也可调用。切换输出模式先释放旧实例。
- 越界、非有限值、时间倒退等抛 ArgumentException 或子类。生命周期错误抛 InvalidOperationException 或子类。初始化异常由宿主捕获并回退。后端错误显示原因并停止。
- frames.csv 每行新建离线实例，使用构造器默认峰值、居中位置与默认落笔音及空间感，时间从 0 按 10 ms 递增，每帧 Render 882 个交织采样，共 100 帧。比较 Pressure、Active、双通道 RMS 和 PCM16LE SHA-256。曲线点 0.25 → 0.60，指针 0.42 不变。