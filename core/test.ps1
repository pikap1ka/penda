# Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
# See LICENSE and NOTICE for the license and applicable section 7 terms.
param(
    [Parameter(Mandatory=$true)][ValidateNotNullOrEmpty()][string]$OutDir,
    [string]$BankDir
)
$ErrorActionPreference = 'Stop'
$root = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
if ($BankDir) { $BankDir = (Resolve-Path -LiteralPath $BankDir).ProviderPath }
foreach ($version in 'default','light','studio') {
    $dest = Join-Path $root $version
    & "$PSScriptRoot\build.ps1" -OutDir $dest -Light:($version -eq 'light') -Studio:($version -eq 'studio') -IncludeTests
    & "$dest\Example.exe"
    if ($LASTEXITCODE) { throw "Example failed ($version)." }
    & "$dest\SdkExample.exe"
    if ($LASTEXITCODE) { throw "SDK example failed ($version)." }
    $synthetic = if ($BankDir) { Join-Path $dest 'synthetic' } else { $dest }
    & "$dest\Tests.exe" "$PSScriptRoot\contract\frames.csv" $version $synthetic
    if ($LASTEXITCODE) { throw "Offline tests failed ($version)." }
    if ($BankDir) {
        & "$dest\Tests.exe" "$PSScriptRoot\contract\frames.csv" $version $dest $BankDir
        if ($LASTEXITCODE) { throw "Bank tests failed ($version)." }
    }
}
$files = @('metrics.csv')
if ($BankDir) { $files += 'synthetic\metrics.csv' }
foreach ($file in $files) {
    $default = Import-Csv -LiteralPath "$root\default\$file"
    $light = Import-Csv -LiteralPath "$root\light\$file"
    $studio = Import-Csv -LiteralPath "$root\studio\$file"
    for ($i = 0; $i -lt $default.Count; $i++) {
        $a = $default[$i]
        $b = $light[$i]
        if ($studio[$i].sha256 -ne $a.sha256) { throw "Studio changed base brush at $($a.case)." }
        if ($a.case -eq 'light') {
            if ([double]$b.rms -le [double]$a.rms -or $b.sha256 -eq $a.sha256) { throw 'Expected more light pressure response.' }
        } elseif ($b.sha256 -ne $a.sha256) {
            throw "Unexpected sample change at $($a.case)."
        }
        [PSCustomObject]@{
            File=$file; Case=$a.case; DefaultPressure=$a.pressure; LightPressure=$b.pressure
            DefaultRMS=$a.rms; LightRMS=$b.rms; SamePCM=($a.sha256 -eq $b.sha256)
        }
    }
}
