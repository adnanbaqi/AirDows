# SPDX-License-Identifier: GPL-2.0-only
# Modified by the AirDows project on 2026-12-25 for the Windows release.
# Compile and validate local driver packages. This never installs or signs them.
param([Parameter(Mandatory)][string]$Wdk)
$ErrorActionPreference='Stop'
$bin = Get-ChildItem -LiteralPath "$Wdk\bin" -Directory | Where-Object {Test-Path "$($_.FullName)\x86\Inf2Cat.exe"} | Sort-Object Name -Descending | Select-Object -First 1
if(!$bin) { throw 'Install the Windows Driver Kit or run python Build\tools.py' }
$ver=$bin.Name
$src=(Resolve-Path "$PSScriptRoot\..\Radio\driver").Path
$dir="$PSScriptRoot\..\.work\drivers"
$env:INCLUDE="$Wdk\Include\wdf\umdf\2.31;$env:INCLUDE"
$env:LIB="$Wdk\Lib\wdf\umdf\x64\2.31;$env:LIB"
New-Item -ItemType Directory -Path "$dir\regproxy","$dir\winusb" -Force | Out-Null
Push-Location $dir
try {
    & cl.exe /nologo /W4 /WX /wd4324 /O2 /GS /guard:cf /MT /DUNICODE /D_UNICODE /D_AMD64_ /D_WIN64 /DUMDF_VERSION_MAJOR=2 /DUMDF_VERSION_MINOR=31 "$src\regproxy\regproxy.c" /link /DLL /OUT:regproxy\winawdl_regproxy.dll /IMPLIB:regproxy.lib /SUBSYSTEM:WINDOWS /GUARD:CF /INCREMENTAL:NO /OPT:REF /OPT:ICF WdfDriverStubUm.lib ntdll.lib mincore.lib
    if ($LASTEXITCODE) { throw 'UMDF driver build failed' }
    foreach($kind in 'regproxy','winusb') {
        $name=if($kind -eq 'regproxy'){'winawdl_regproxy.inf'}else{'airdows_winusb.inf'}
        $inf=Join-Path "$dir\$kind" $name
        Copy-Item "$src\$kind\$name" $inf -Force
        & "$Wdk\bin\$ver\x64\stampinf.exe" -f $inf -d '*' -v 1.1.0.0
        if ($LASTEXITCODE) {throw "Stamping failed for $name"}
        & "$Wdk\tools\$ver\x64\infverif.exe" /v $inf
        if ($LASTEXITCODE) {throw "INF validation failed for $name"}
        & "$Wdk\bin\$ver\x86\Inf2Cat.exe" "/driver:$dir\$kind" /os:10_X64 /uselocaltime
        if ($LASTEXITCODE) {throw "Catalog creation failed for $name"}
    }
} finally { Pop-Location }
