# SPDX-License-Identifier: GPL-2.0-only
# Modified by the AirDows project on 2026-12-25 for the Windows release.
param([string]$TestEngine,[switch]$Development,[switch]$ChecksOnly)
$ErrorActionPreference='Stop'
if ($TestEngine) { $TestEngine = (Resolve-Path -LiteralPath $TestEngine).Path }
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$metadata="$env:windir\System32\WinMetadata"
$out=Join-Path $PSScriptRoot '..\.work\AirDows'
if ($Development) { $out=Join-Path $PSScriptRoot '..\.work\dev\client' }
New-Item -ItemType Directory -Path $out -Force | Out-Null
Push-Location (Join-Path $PSScriptRoot '..\App')
try {
    $refs = foreach ($dll in @('System.Web.Extensions','System.Drawing','System.Windows.Forms','System.Management','System.Xaml','System.Runtime','System.Collections','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework')) {
        "/r:$fx\$dll.dll"
    }
    foreach ($win in 'Foundation','Devices','Storage') { $refs += "/r:$metadata\Windows.$win.winmd" }
    if (!(Test-Path -LiteralPath 'Logo.png' -PathType Leaf)) { throw 'Place your PNG logo at App\Logo.png.' }
    $argsList = @('/nologo','/platform:x64','/optimize+','/codepage:65001','/resource:Main.xaml,Main.xaml','/resource:Logo.png,Logo.png') + $refs
    $qr="$PSScriptRoot\..\Installer\Libraries\QRCoder.dll"
    if ((Get-FileHash -LiteralPath $qr).Hash -ne '5AE2792C76262943A4E34140BBD64B2AA7D9ED5C5822680C00D9EAA322412680') { throw 'QR library checksum mismatch' }
    $argsList += @("/r:$qr","/resource:$qr,QRCoder.dll")
    if ($Development) { $argsList += '/define:DEVELOPMENT' }
    # Main.xaml, the radar controller and the Wi-Fi share window are one UI.
    $sources = @('Protocol.cs','Radio.cs','LocalShare.cs','ShareLocal.cs','AirDows.cs')
    & "$fx\csc.exe" @argsList /target:exe /main:Checks "/out:$out\..\AirDowsChecks.exe" @sources ..\Tests\Checks.cs
    if ($LASTEXITCODE) { throw 'Test compilation failed' }
    if ($ChecksOnly) {
        if (!$TestEngine) { throw 'Specify a trusted engine for the offline checks.' }
        & "$out\..\AirDowsChecks.exe" $TestEngine
        if ($LASTEXITCODE) { throw 'Tests failed' }
        return
    }
    & "$out\..\AirDowsChecks.exe" --icon
    if ($LASTEXITCODE) { throw 'Icon generation failed' }
    & "$fx\csc.exe" @argsList /target:winexe "/win32icon:$out\..\AirDows.ico" "/out:$out\AirDows.exe" @sources
    if ($LASTEXITCODE) { throw 'Compilation failed' }
    Copy-Item ..\README.md,..\LICENSE,..\THIRD-PARTY-NOTICES.md -Destination $out
    if ($TestEngine) {
        & "$out\..\AirDowsChecks.exe" $TestEngine
        if ($LASTEXITCODE) { throw 'Tests failed' }
    }
    Write-Output "Built $out\AirDows.exe"
} finally { Pop-Location }
