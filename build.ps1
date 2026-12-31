# Copyright 2027 pika. SPDX-License-Identifier: GPL-3.0-only
# Build the open client and the two replaceable modules without third-party tools.
param(
    [string]$OutDir = (Join-Path $PSScriptRoot 'out\developer'),
    [string]$ApplicationIcon
)
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot 'client\src'
$work=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
if(Test-Path -LiteralPath $work){
    if(!(Test-Path -LiteralPath $work -PathType Container) -or @(Get-ChildItem -LiteralPath $work -Force).Count){
        throw 'Select a new or empty build directory with -OutDir.'
    }
}
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $fx 'csc.exe'
if(!(Test-Path -LiteralPath $csc)){throw 'Requires the .NET Framework 4.x x64 compiler on Windows.'}
$app=Join-Path $work 'PendaDeveloper'
$builtin=Join-Path $app 'builtin'
[IO.Directory]::CreateDirectory($builtin)|Out-Null
& "$PSScriptRoot\core\build.ps1" -OutDir "$work\core"
& "$PSScriptRoot\device-sdk\build.ps1" -OutDir "$work\device"
foreach($name in 'Contracts.cs','DeviceAPI.cs','Extensions.cs','build.ps1'){
    if((Get-FileHash -LiteralPath "$PSScriptRoot\core\contract\$name").Hash -ne
       (Get-FileHash -LiteralPath "$PSScriptRoot\device-sdk\contract\$name").Hash){throw "Mismatched contracts: $name"}
}
Copy-Item -LiteralPath "$work\core\Penda.Contracts.dll" -Destination $app
Copy-Item -LiteralPath "$work\core\Penda.Core.dll","$work\device\Penda.Device.dll" -Destination $builtin
Copy-Item -LiteralPath "$PSScriptRoot\device-sdk\example.pendadevice" -Destination $app
$refs=@('WPF\PresentationFramework','WPF\PresentationCore','WPF\WindowsBase','System.Xaml','System.Drawing','System.Windows.Forms','System.ServiceProcess','System.Web.Extensions','System.IO.Compression') | ForEach-Object {"/reference:$fx\$_.dll"}
# Use a versioned build input for the file icon. No official artwork is
# required for a normal checkout. The window loads optional artwork separately.
if([string]::IsNullOrWhiteSpace($ApplicationIcon)){
    $iconFile=Join-Path $work 'Developer.ico'
    $iconTool=Join-Path $work 'BuildIcon.exe'
    & $csc /nologo /optimize+ /codepage:65001 /target:exe /main:Penda.BuildIcon @refs "/out:$iconTool" "$PSScriptRoot\client\tools\BuildIcon.cs" "$src\NeutralArt.cs"
    if($LASTEXITCODE){throw 'Could not compile the icon generator.'}
    & $iconTool $iconFile
    if($LASTEXITCODE){throw 'Could not render the default application icon.'}
}else{
    $custom=Get-Item -LiteralPath $ApplicationIcon -ErrorAction Stop
    if($custom.PSIsContainer -or $custom.Extension -ne '.ico'){throw 'Use an ICO file for -ApplicationIcon.'}
    $iconFile=$custom.FullName
}
$files=@(Get-ChildItem -LiteralPath $src -File -Filter '*.cs' | Sort-Object Name | ForEach-Object FullName)
$files+="$PSScriptRoot\core\tools\LocalPacks.cs"
& $csc /nologo /optimize+ /codepage:65001 /platform:anycpu /debug- /define:GROUP_BUILD /target:winexe "/win32icon:$iconFile" /main:Penda.MainWindow @refs "/reference:$app\Penda.Contracts.dll" "/resource:$src\Main.xaml,Main.xaml" "/out:$app\PendaDeveloper.exe" @files
if($LASTEXITCODE){throw 'Penda Developer Edition build failed'}
$tables=@('Tablets.txt','Passive.txt','Special.txt','NOTICE','NOTICE.txt','README.md','SOURCES.md','origins.csv','LICENSES\GPL-3.0.txt','LICENSES\LGPL-3.0.txt','LICENSES\Apache-2.0.txt')
foreach($name in $tables){
    $dest=Join-Path "$app\DeviceDatabase" $name
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))|Out-Null
    Copy-Item -LiteralPath "$PSScriptRoot\device-database\$name" -Destination $dest
}
foreach($name in 'LICENSE','NOTICE','core\LICENSE','core\NOTICE','core\THIRD-PARTY.md','core\LICENSE-APACHE-2.0','device-sdk\LICENSE','device-sdk\NOTICE','device-sdk\LICENSE-APACHE-2.0'){
    $dest=Join-Path "$app\licenses" $name
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))|Out-Null
    Copy-Item -LiteralPath "$PSScriptRoot\$name" -Destination $dest
}
Write-Host "Built $app\PendaDeveloper.exe"
Write-Host 'For distribution include complete corresponding source and the applicable notices.'
