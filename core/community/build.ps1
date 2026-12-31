param([Parameter(Mandatory=$true)][string]$OutDir,[switch]$Studio)
$ErrorActionPreference='Stop'
$dest=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
$root=Split-Path $PSScriptRoot
& "$root\build.ps1" -OutDir $dest -Studio:$Studio
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('WPF\PresentationFramework','WPF\PresentationCore','WPF\WindowsBase','System.Xaml')|ForEach-Object {"/reference:$fx\$_.dll"}
& "$fx\csc.exe" /nologo /optimize+ /codepage:65001 /target:winexe @refs "/reference:$dest\Penda.Contracts.dll" "/reference:$dest\Penda.Core.dll" "/resource:$PSScriptRoot\Window.xaml,Window.xaml" "/out:$dest\InkDesk.exe" "$PSScriptRoot\InkDesk.cs"
if($LASTEXITCODE){throw 'Community demo build failed'}
