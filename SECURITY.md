# 安全说明 · Security

[中文首页](README.md) · [English overview](README_EN.md)

## 运行前

- 只运行来源可信的构建脚本、示例和 DLL。声音核心和设备模块在宿主进程内执行，能以当前用户权限读写文件和访问网络。版本检查和文件摘要不能证明代码安全。
- 尽量用普通用户权限测试。修改设备表前备份整个 `DeviceDatabase/`。用[虚构设备配置](device-sdk/example.pendadevice)复现解码问题，避免把真实输入写进测试或提交记录。
- 若另装的官方 Developer Edition 在更换模块后无法启动，可按住 Shift 启动，或在客户端目录运行 `.\PendaDeveloper.exe --safe`。这会清除自定义声音核心和设备适配的选择。恢复内置模块后，如有需要请重新选择可信的模块。若「本机诊断」显示设备库已停用，恢复备份后重启。

## 如何尽量少披露信息

Developer Edition 没有在线问题反馈入口。若问题可能影响安全，请先查看项目当前是否公布了可核实的私下联系方式。没有确认渠道时，先在本地保留细节，公开讨论中只说明受影响的组件、版本和大致影响。

1. 首次说明可包含 Windows 版本、相关模块版本、预期行为和观察到的现象。
2. 使用最小的合成输入和经过删减的错误信息。分享前检查路径、用户名、设备序列号、窗口标题和截图。
3. 请勿公开可利用的细节、密钥、令牌、完整日志、内存转储、真实笔迹、原始 HID 报告或未获许可的文件。

本项目不承诺维护期限、响应时间或修复日期。

## Before running code

- Run only trusted build scripts, samples and DLLs. Sound and device modules run inside the host process. They can read and write files and access the network with your account's permissions. Version checks and hashes cannot establish that code is safe.
- Prefer a regular user account for testing. Back up the entire `DeviceDatabase/` directory before editing tables. Use the [synthetic device profile](device-sdk/example.pendadevice) to reproduce decoding issues without committing real input data.
- If the separately installed Developer Edition client stops launching after a module change, hold Shift during launch or run `.\PendaDeveloper.exe --safe` in the client directory. This clears the selection of custom sound and device modules. Select them again if needed after confirming their source. If **本机诊断** (local diagnostics) reports a disabled database, restore your backup and restart.

## Minimal disclosure

Developer Edition has no online feedback endpoint. For a suspected security issue, first check whether the project currently lists a verifiable private contact. If you cannot verify a channel, keep sensitive details local. Limit public discussion to the affected component, version and general impact.

1. An initial description can include the Windows version, module versions and expected and observed behavior.
2. Prefer a small synthetic input and a redacted error message. Check paths, usernames, device serial numbers, window titles and screenshots before sharing.
3. Keep exploit details, keys, tokens, full logs, memory dumps, real pen strokes, raw HID reports and files you lack permission to share out of public posts.

The project makes no commitments about maintenance periods, response times or fix dates.
