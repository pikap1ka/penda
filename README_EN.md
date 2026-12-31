# Penda Developer Edition

[中文](README.md) · [Security](SECURITY.md) · [License overview](NOTICE)

Visit the **[official Penda website](https://pikap1ka.com/penda)** for stable releases, release notes and tutorials. This repository hosts the [open source Developer Edition](https://github.com/pikap1ka/penda/releases/tag/developer-edition). No ongoing maintenance is planned.

Penda turns pen pressure, speed, contact and position into stereo drawing sounds. Try a brush with your mouse, tune its sound or integrate the engine into a drawing tool. You can build and test offline without a tablet, the official client or an external sound bank.

To run the app, download **Penda-Developer-Edition-Windows.zip**, extract the entire archive and open PendaDeveloper.exe. The EXE file has a pen icon. The official package loads the panda artwork and window icon at runtime. The program is unsigned. Check the archive against SHA256SUMS.txt.

| Goal | Start here |
| --- | --- |
| Tune the sound, pressure response or mix | [Core SDK 2.1](core/README.md) · [Brushes and parameters](core/SDK.md) · [Input API](core/contract/API.md) |
| Build your own drawing surface | [InkDesk sample](core/community/README.md) · [WPF layout](core/community/Window.xaml) |
| Decode pen reports using a vendor specification | [Device SDK 1.0](device-sdk/README.md) · [Synthetic profile](device-sdk/example.pendadevice) |
| Look up models, firmware tags and known layouts | [Device Database 1.0](device-database/README.md) · [Record sources](device-database/origins.csv) |

The app builds directly from core/ and device-sdk/. Each standalone SDK contains the same files as its directory in this repository.

## Quick start

The compact desktop client has no floating window, system tray icon or updater. Restore the minimized window from the taskbar and use × to exit. Exit other Penda editions first. See [the client guide](client/README.md).

Run these commands from the repository root in Windows PowerShell 5.1 on 64-bit Windows. The build uses the system .NET Framework 4.x C# compiler and WPF. Use a new output directory for each build.

### Build the desktop client

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -OutDir .\out\developer
if ($LASTEXITCODE) { throw 'Client build failed' }
& .\out\developer\PendaDeveloper\PendaDeveloper.exe
```

A clean checkout renders a pen nib and synthesizes its own sounds. The desktop client uses local device input for live sound. For an isolated canvas, close the client and try InkDesk below.

### Try the drawing sample

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\core\community\build.ps1 -OutDir .\out\inkdesk -Studio
if ($LASTEXITCODE) { throw 'InkDesk build failed' }
& .\out\inkdesk\InkDesk.exe
```

Click **开启试音** (enable sound) at the top right, then drag on the canvas with a mouse or pen. The mouse simulates 55% pressure. Studio offers 12 brushes. To try the default seven, omit `-Studio` and choose a different output folder in both the build and launch commands.

### Build and run the regression tests

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\core\test.ps1 -OutDir .\out\core
if ($LASTEXITCODE) { throw 'Core tests failed' }
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\device-sdk\test.ps1 -OutDir .\out\device
if ($LASTEXITCODE) { throw 'Device tests failed' }
```

The Core tests build `default`, `light` and `studio`. Each folder contains `Penda.Core.dll`, `metrics.csv` and rendered WAV files. Light raises the response to low pressure. Play the same gentle stroke in the default and Light builds to hear the difference.

```powershell
foreach ($variant in 'default', 'light') {
    $wav = (Resolve-Path -LiteralPath ".\out\core\$variant\light.wav").Path
    $player = New-Object System.Media.SoundPlayer -ArgumentList $wav
    try { $player.PlaySync() } finally { $player.Dispose() }
}
```

The device tests build `Penda.Device.dll` in `out/device/` and check matching and decoding with synthetic reports. To build the modules without running the tests, use these commands.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\core\build.ps1 -OutDir .\out\build-core
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\device-sdk\build.ps1 -OutDir .\out\build-device
```

## Device integration

The device SDK decodes HID reports supplied by the host. Get the report layout and ranges from the vendor before adapting the example. USB IDs alone cannot identify a pressure field. Keep the host's own `Penda.Contracts.dll`. Only load trusted DLLs because they run with the current user's permissions.

The `device-database/` directory contains three tables for real hardware. To update the database manually, close the client, back up the existing directory and copy the contents of `device-database/` into `DeviceDatabase/` next to `PendaDeveloper.exe`. Restart and check **本机诊断** (local diagnostics). Missing or invalid tables disable the whole database. Generic HID and local adapters remain available.

One device may have several records. Verify matches on physical hardware. The project makes no commitment to ongoing maintenance, specific hardware support or technical assistance. Developer Edition has no online feedback endpoint. See [Security](SECURITY.md) before sharing diagnostics.

## Separate packages

The repository includes the complete desktop client code, both SDKs and the device database. The optional panda artwork, wordmark, icons and sound bank remain separately licensed and are excluded from the source tree.

- `Penda-Developer-Edition-Windows.zip` includes the Windows client, corresponding source and optional official assets. See ASSETS.txt for the separate asset terms.
- `Penda-Developer-Edition-MOD-Examples.zip` contains sample mods. CC0 1.0 applies only to the six WAV files in `Paper/` and to `Soft.pendapreset`. The DLLs and device template have separate licenses.

## Licensing and attribution

The root [LICENSE](LICENSE) contains GPLv3. See [NOTICE](NOTICE) for the scope of each license.

- **Desktop client, sound engine and device decoder** implementations use GPL-3.0-only. When distributing binaries, provide the complete corresponding source and build files under GPLv3. See the [Core notice](core/NOTICE), [distribution notes](core/THIRD-PARTY.md) and [device notice](device-sdk/NOTICE).
- **Penda.Contracts, the InkDesk sample code and LocalPacks** use [Apache-2.0](core/LICENSE-APACHE-2.0). When combined with Core into a single GPL-covered program, distribution of that program must comply with GPLv3.
- **Device database** contributions owned by Penda use [Apache-2.0](device-database/LICENSES/Apache-2.0.txt). Third-party materials retain their own terms. See the [database notice](device-database/NOTICE) and [sources](device-database/SOURCES.md).

When distributing Core or works containing it, preserve the following attribution under section 7(b). Including the Core NOTICE is sufficient for this credit.

> This software uses Penda Core, developed by pika.
