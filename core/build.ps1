# Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
# See LICENSE and NOTICE for the license and applicable section 7 terms.
param(
    [Parameter(Mandatory=$true)][ValidateNotNullOrEmpty()][string]$OutDir,
    [switch]$Light,
    [switch]$Studio,
    [switch]$IncludeTests
)
$ErrorActionPreference = 'Stop'
$dest = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
$expected = 'Penda Core 2.0.0'
if ($Light) { $expected += ' Light' }
if ($Light -and $Studio) { throw 'Select either Light or Studio.' }
if ($Studio) { $expected = 'Penda Core 2.1 Studio' }
$dll = Join-Path $dest 'Penda.Core.dll'
if (Test-Path -LiteralPath $dll) {
    if ([Diagnostics.FileVersionInfo]::GetVersionInfo($dll).FileDescription -ne $expected) {
        throw 'Different core at destination. Use separate output directories.'
    }
}
[IO.Directory]::CreateDirectory($dest) | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$contract = Join-Path $dest 'Penda.Contracts.dll'
$common = @('/nologo','/optimize+','/platform:anycpu','/codepage:65001','/warnaserror+',"/reference:$contract")
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
try {
    $env:TEMP = $env:TMP = $dest
    & "$PSScriptRoot\contract\build.ps1" -OutDir $dest
    $sources = @('Engine','PressureCurve','Friction','Film','Glide','Materials','Palette','StreamOut','Wave','Wasapi',
                 'Playback','Detail','Impacts','PressureTones','SoundMixer','SoundTap',
                 'Catalog','EngineSdk','Effects','SampleVoices') |
        ForEach-Object { Join-Path $PSScriptRoot "src\$_.cs" }
    $flags = @()
    if ($Light) { $flags += '/define:LIGHT' }
    if ($Studio) { $flags += '/define:STUDIO' }
    & $compiler @common /target:library "/out:$dll" @flags @sources
    if ($LASTEXITCODE) { throw 'Core compilation failed.' }
    & $compiler @common /target:exe "/out:$dest\Example.exe" "/reference:$dll" "$PSScriptRoot\contract\Example.cs" "$PSScriptRoot\example\Program.cs"
    if ($LASTEXITCODE) { throw 'Example compilation failed.' }
    & $compiler @common /target:exe "/out:$dest\SdkExample.exe" "/reference:$dll" "$PSScriptRoot\example\SdkExample.cs"
    if ($LASTEXITCODE) { throw 'SDK example compilation failed.' }
    if ($IncludeTests) {
        & $compiler @common /target:exe "/out:$dest\Tests.exe" "/reference:$dll" "$PSScriptRoot\tests\Tests.cs" "$PSScriptRoot\tests\SdkTests.cs"
        if ($LASTEXITCODE) { throw 'Tests compilation failed.' }
    }
    Write-Host "$expected -> $dll"
} finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
}
