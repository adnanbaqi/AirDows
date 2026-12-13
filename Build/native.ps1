# SPDX-License-Identifier: GPL-2.0-only
# Modified by the AirDows project on 2026-12-25 for the Windows release.
param([switch]$CoreOnly,[switch]$Tests)
$ErrorActionPreference='Stop'
$oldPath=$env:PATH
$previous=@{}
foreach($var in 'CARGO_HOME','CARGO_TARGET_DIR','CARGO_ENCODED_RUSTFLAGS','AIRDOWS_MINGW_LIB','INCLUDE','LIB','CL') {
    $previous[$var]=[Environment]::GetEnvironmentVariable($var,'Process')
}
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $env:CARGO_TARGET_DIR="$pwd\.work\target"
    # Keep local checkout and compiler paths out of published panic messages.
    $flags = $env:CARGO_ENCODED_RUSTFLAGS
    if (!$flags -and $env:RUSTFLAGS) { $flags=($env:RUSTFLAGS.Trim() -split '\s+') -join [char]31 }
    if ($flags) { $flags += [char]31 }
    $env:CARGO_ENCODED_RUSTFLAGS = $flags + "--remap-path-prefix=$pwd=AirDows"
    $t="$pwd\.work\tools"
    if (Test-Path "$t\bin\cargo.exe") {
        $env:CARGO_HOME="$pwd\.work\cargo"
        $env:PATH="$t\bin;$t\w64devkit\bin;$t\lib\rustlib\x86_64-pc-windows-gnu\bin\self-contained;$oldPath"
        # Supply only the missing Windows import libraries. The Rust toolchain
        # must use its own C runtime and startup objects.
        $env:AIRDOWS_MINGW_LIB="$pwd\.work\mingw-imports"
        New-Item -ItemType Directory -Force $env:AIRDOWS_MINGW_LIB | Out-Null
        foreach($dll in 'newdev','wlanapi','wtsapi32') {
            Copy-Item "$t\w64devkit\lib\lib$dll.a" $env:AIRDOWS_MINGW_LIB -Force
        }
    }
    if (!(Get-Command cargo -ErrorAction SilentlyContinue)) { throw 'Install Rust and the Windows C++ build tools listed in README.md, or run python Build\tools.py.' }
    $common=@('--locked','--release','--manifest-path','Core\Cargo.toml','-j','5')
    & cargo build @common -p airdows-engine
    if($LASTEXITCODE){throw 'Engine compilation failed'}
    $engine='.work\target\release\airdows-engine.exe'
    $commands = @(& $engine --list)
    if($LASTEXITCODE -or ($commands -join ',') -ne 'airdrop,service,cli fetch-firmware'){throw 'Unexpected engine commands'}
    if ($Tests) {
        & cargo test @common --workspace
        if($LASTEXITCODE){throw 'Core tests failed'}
    }
    if ($CoreOnly) { return }
    & $engine service --selftest
    if($LASTEXITCODE){throw 'Service self-test failed'}
    if (Test-Path "$t\cmake\cmake\data\bin\cmake.exe") { $env:PATH="$t\cmake\cmake\data\bin;$env:PATH" }
    $gcc = (Get-Command gcc.exe).Source
    $make = (Get-Command mingw32-make.exe).Source
    & cmake -S Radio/winawdl/awdl -B .work/awdl -G 'MinGW Makefiles' "-DCMAKE_C_COMPILER=$gcc" "-DCMAKE_MAKE_PROGRAM=$make" -DCMAKE_BUILD_TYPE=Release
    if($LASTEXITCODE){throw 'AWDL configuration failed'}
    $offline=@('bh_watchdog_test','slave_frame_test','peer_aging_test')
    & cmake --build .work/awdl -j 5 --target awdld @offline
    if($LASTEXITCODE){throw 'AWDL build failed'}
    foreach($test in $offline){
        & ".work\awdl\$test.exe"
        if($LASTEXITCODE){throw "$test failed"}
    }
    if (Test-Path "$t\vs\VC\Tools\MSVC\14.44.35207") {
        $sdk="$t\sdk"; $v='10.0.26100.0'; $vc="$t\vs\VC\Tools\MSVC\14.44.35207"
        $env:INCLUDE="$vc\include;$sdk\Include\$v\ucrt;$sdk\Include\$v\um;$sdk\Include\$v\shared"
        $env:LIB="$vc\lib\x64;$sdk\Lib\$v\ucrt\x64;$sdk\Lib\$v\um\x64;$vc\lib\onecore\x64"
        $env:Path="$vc\bin\Hostx64\x64;$sdk\bin\$v\x64;$env:Path"
    } elseif (!(Get-Command cl.exe -ErrorAction SilentlyContinue)) {
        . .\Radio\scripts\toolchain.ps1
        $tools=Initialize-Toolchain
    }
    $env:CL='/utf-8'
    $wdk="$t\wdk\c"
    if (!(Test-Path $wdk)) {
        $wdk=(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots').KitsRoot10
    }
    & .\Build\drivers.ps1 -Wdk $wdk
    $radios=[ordered]@{
        mtkradio='airdows-radio-mtk'; iwxradio='winawdl_radio'; iwmradio='airdows-radio-iwm'
        mtradio='airdows-radio-mt'; qcaradio='airdows-radio-qca'; rtw89radio='airdows-radio-rtw89'
        'winawdl/radio'='winawdl_radio'
    }
    foreach($key in $radios.Keys) {
        $b=".work/native/$key"
        & cmake -S "Radio/$key" -B $b -G Ninja -DCMAKE_BUILD_TYPE=Release -DCMAKE_CXX_COMPILER=cl -DCMAKE_C_COMPILER=cl -DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded
        if($LASTEXITCODE){throw "$key configuration failed"}
        & cmake --build $b --target $radios[$key] -j 5
        if($LASTEXITCODE){throw "$key build failed"}
    }
} finally {
    foreach($var in $previous.Keys){ [Environment]::SetEnvironmentVariable($var,$previous[$var],'Process') }
    $env:PATH=$oldPath
    Pop-Location
}
