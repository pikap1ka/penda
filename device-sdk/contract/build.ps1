param([Parameter(Mandatory=$true)][string]$OutDir)
$ErrorActionPreference='Stop'
[IO.Directory]::CreateDirectory($OutDir) | Out-Null
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
& "$fx\csc.exe" /nologo /target:library /optimize+ /codepage:65001 "/out:$OutDir\Penda.Contracts.dll" "$PSScriptRoot\Contracts.cs" "$PSScriptRoot\Extensions.cs" "$PSScriptRoot\DeviceAPI.cs"
if ($LASTEXITCODE) {throw 'Contract build failed'}
