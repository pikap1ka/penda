# Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
# See LICENSE and NOTICE for licensing and component scope.
param(
    [Parameter(Mandatory=$true)][ValidateNotNullOrEmpty()][string]$OutDir,
    [ValidateNotNullOrEmpty()][string]$ProfilePath
)
$ErrorActionPreference = 'Stop'
$dest = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
& "$PSScriptRoot\build.ps1" -OutDir $dest
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:exe /platform:anycpu /optimize+ /codepage:65001 `
    "/reference:$dest\Penda.Contracts.dll" "/reference:$dest\Penda.Device.dll" `
    "/out:$dest\DeviceTest.exe" "$PSScriptRoot\tests\DeviceTest.cs"
if ($LASTEXITCODE) { throw 'Device test build failed' }
if ($ProfilePath) {
    $profileFile = (Get-Item -LiteralPath $ProfilePath).FullName
    & "$dest\DeviceTest.exe" $profileFile
} else {
    & "$dest\DeviceTest.exe" "$PSScriptRoot\example.pendadevice" '--test'
}
if ($LASTEXITCODE) { throw 'Device check failed' }
