# 墨迹试音台 · 独立窗口示例

这个 WPF 示例使用公开的 Penda Core SDK 2.1。只在画布上拖动时产生笔触，没有全局输入监听。默认静音，点右上角「开启试音」后使用 Windows 自动输出。鼠标用 55% 的模拟笔压，WPF 提供笔数据时使用笔尖压力。压力条、按钮、配色和布局都可以改。关闭窗口会释放音频。

从本源码包的根目录运行以下命令。请把不同版本构建到不同文件夹。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\community\build.ps1 -OutDir .\example-ui -Studio
& .\example-ui\InkDesk.exe
```

- 在 Window.xaml 换颜色、布局或画布外观。InkDesk.cs 中 Part 调用所需的 x:Name 应同步保留或修改。
- 右侧参数面板从 IParameterSet 建立，笔触列表从 IBrushCatalog 读取。程序直接构造随包编译的 Engine。去掉 -Studio 即可试七档默认核心。
- 可用公开的 tools/LocalPacks.cs 在自己的项目中读取 WAV 目录和预设。ReadWaves 返回落笔、摩擦、抬笔三组 44.1 kHz 单声道 short 数组。逐组调用 ISampleBank.SetSamples 即可，空组表示清除。LocalPacks 只读明确指定的本地普通文件，限制每层八段、每段十秒。预设不装载 DLL，也不保存绝对路径。
- 自己打包时保留 InkDesk.exe、Penda.Core.dll、Penda.Contracts.dll 及适用许可声明。界面示例源码适用 Apache-2.0。若将示例和 GPLv3 的 Core 结合为一个程序对外分发，请按 GPLv3 提供整体对应源码，保留适用的许可和署名。见上层 LICENSE、LICENSE-APACHE-2.0、NOTICE 和 THIRD-PARTY.md。
