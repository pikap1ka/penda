# Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
# See LICENSE and NOTICE for licensing and component scope.
param([Parameter(Mandatory=$true)][ValidateNotNullOrEmpty()][string]$OutDir)
$ErrorActionPreference = 'Stop'
$dest = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
& "$PSScriptRoot\contract\build.ps1" -OutDir $dest
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:library /platform:anycpu /optimize+ /codepage:65001 `
    "/reference:$dest\Penda.Contracts.dll" "/out:$dest\Penda.Device.dll" `
    "/resource:$PSScriptRoot\example.pendadevice,Penda.Device.Example" `
    "$PSScriptRoot\Decoder.cs" "$PSScriptRoot\Profile.cs"
if ($LASTEXITCODE) { throw 'Device build failed' }
