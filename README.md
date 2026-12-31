# Penda Developer Edition

[English](README_EN.md) · [安全说明](SECURITY.md) · [许可范围](NOTICE)

**[Penda 正式版官网](https://pikap1ka.com/penda)** 提供正式版下载、更新记录和使用教程。本仓库提供[开源开发版](https://github.com/pikap1ka/penda/releases/tag/developer-edition)，暂无持续维护计划。

Penda 把数位笔的压感、笔速、落笔和位置转换成立体声笔触音效。你可以用鼠标在示例画布上试听，调整笔触音色，也可以把声音核心接到自己的绘画工具里。构建和离线测试都不需要数位板、官方客户端或外部音库。

直接使用开发版时，下载 **Penda-Developer-Edition-Windows.zip**，完整解压后打开 PendaDeveloper.exe。EXE 文件使用钢笔图标。官方包启动后显示熊猫美术和窗口图标。程序未签名，下载后请对照 SHA256SUMS.txt 核对文件。

| 想做什么 | 从这里开始 |
| --- | --- |
| 调整音色、压感或混音 | [Core SDK 2.1](core/README.md) · [笔触与参数](core/SDK.md) · [输入接口](core/contract/API.md) |
| 自制窗口和试笔区 | [墨迹试音台](core/community/README.md) · [WPF 布局](core/community/Window.xaml) |
| 按厂商规格解析数位笔报告 | [设备 SDK 1.0](device-sdk/README.md) · [虚构配置示例](device-sdk/example.pendadevice) |
| 核对型号、固件和已知报文布局 | [设备数据库 1.0](device-database/README.md) · [逐行来源](device-database/origins.csv) |

## 快速上手

开发版以紧凑主窗口提供笔触、声音与设备设置，不使用悬浮窗、系统托盘或后台更新。最小化后从任务栏恢复，点 × 退出。请在启动前先退出其他 Penda 版本。参阅 [客户端结构和资源](client/README.md)。

在 64 位 Windows 的 Windows PowerShell 5.1 中进入仓库根目录。构建使用系统 .NET Framework 4.x 的 C# 编译器和 WPF，不需要联网安装软件包。请选择新的输出目录，避免覆盖已有配置。

### 构建桌面客户端

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -OutDir .\out\developer
if ($LASTEXITCODE) { throw 'Client build failed' }
& .\out\developer\PendaDeveloper\PendaDeveloper.exe
```

第一次运行显示独立笔尖图形，使用 Core 的合成声音。主程序会在本机采集输入以实时发声。若只想在示例画布内试笔，请先关闭主程序，再使用下方的墨迹试音台。

### 在画布上试听

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\core\community\build.ps1 -OutDir .\out\inkdesk -Studio
if ($LASTEXITCODE) { throw 'InkDesk build failed' }
& .\out\inkdesk\InkDesk.exe
```

点右上角「开启试音」，在画布上拖动鼠标或数位笔。鼠标模拟 55% 压感。Studio 有 12 种笔触。要试默认的 7 种，请去掉 `-Studio`，并为构建和启动命令换一个输出目录。

### 构建和回归测试

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\core\test.ps1 -OutDir .\out\core
if ($LASTEXITCODE) { throw 'Core tests failed' }
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\device-sdk\test.ps1 -OutDir .\out\device
if ($LASTEXITCODE) { throw 'Device tests failed' }
```

Core 测试会构建 `default`、`light`、`studio` 三版，每版各有 `Penda.Core.dll`、`metrics.csv` 和试听 WAV。Light 增强低压响应。用同一笔轻压输入依次试听默认版和 Light，便能直接比较差别。

```powershell
foreach ($variant in 'default', 'light') {
    $wav = (Resolve-Path -LiteralPath ".\out\core\$variant\light.wav").Path
    $player = New-Object System.Media.SoundPlayer -ArgumentList $wav
    try { $player.PlaySync() } finally { $player.Dispose() }
}
```

设备测试在 `out/device/` 构建 `Penda.Device.dll`，用合成报告测试识别与解码。只编译模块时可单独运行以下命令。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\core\build.ps1 -OutDir .\out\build-core
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\device-sdk\build.ps1 -OutDir .\out\build-device
```

## 接入设备

设备 SDK 接收宿主提供的 HID 报告。编写配置前需要确认设备的报告格式和量程。只改示例里的 USB 编号不足以判断压感字段。接入兼容宿主时，请保留宿主自带的 `Penda.Contracts.dll`。模块 DLL 可以用当前用户权限运行代码，只加载可信来源的文件。

`device-database/` 保存真实设备的三张表。手动更新设备库时，先退出客户端并备份原目录，再把本目录的内容放到 `PendaDeveloper.exe` 同级的 `DeviceDatabase/`。重启后查看「本机诊断」。表缺失或格式错误会停用整套设备库，通用 HID 和本地适配仍可用。

表中一台设备可能有多条记录。匹配成功仍需实机验证。项目不承诺持续维护、适配指定型号或提供技术支持。开发版没有在线问题反馈入口，处理敏感信息请参阅[安全说明](SECURITY.md)。

## 仓库与独立包

开发版直接使用本仓库的 core/ 和 device-sdk/。独立 SDK 包取自相同目录，只想接入音效或设备解码时可以单独下载。官方熊猫美术、字标、图标和可选音库单独保留权利，未进入源码仓库。

- `Penda-Developer-Edition-Windows.zip` 包含开源 Windows 客户端、对应源码和可选官方素材。官方素材的使用范围见包内 ASSETS.txt。
- `Penda-Developer-Edition-MOD-Examples.zip` 包含 MOD 示例。仅 `Paper/` 下的六段 WAV 和 `Soft.pendapreset` 适用 CC0 1.0。DLL 与设备模板按各自的许可提供。

## 许可与署名

[根目录 LICENSE](LICENSE) 收录 GPLv3 全文，组件范围见 [NOTICE](NOTICE)。

- **开发版客户端、声音核心和设备解码器**采用 GPL-3.0-only。分发编译版时，按 GPLv3 提供该版本对应的完整源码与构建文件。详见 [Core 声明](core/NOTICE)、[分发说明](core/THIRD-PARTY.md)和[设备模块声明](device-sdk/NOTICE)。
- **接口与配套示例**中的 Penda.Contracts、墨迹试音台示例自身代码和 LocalPacks 采用 [Apache-2.0](core/LICENSE-APACHE-2.0)。与 Core 结合为受 GPL 覆盖的整体时，分发该整体须遵守 GPLv3。
- **设备数据库**中 Penda 自有贡献采用 [Apache-2.0](device-database/LICENSES/Apache-2.0.txt)。第三方内容保留各自条款，见[数据库声明](device-database/NOTICE)和[来源记录](device-database/SOURCES.md)。

分发 Core 或含有 Core 的作品时，请按第 7(b) 条保留以下署名。随包附上 Core 的 NOTICE 即可。

> This software uses Penda Core, developed by pika.
