# SPDX-License-Identifier: GPL-2.0-only
param([switch]$Checks, [switch]$PrepareOnly)
$ErrorActionPreference='Stop'
# Keep Get-FileHash available after the nested native build script exits.
Import-Module Microsoft.PowerShell.Utility -ErrorAction Stop
$base=Split-Path -Parent $PSScriptRoot
$folder=Join-Path $base '.work\dev'
$client=Join-Path $folder 'client\AirDows.exe'
$engine=Join-Path $base '.work\target\release\airdows-engine.exe'
if ($Checks) {
    & "$PSScriptRoot\native.ps1" -CoreOnly -Tests
    Write-Host 'Running local checks. The Wi-Fi service will not be changed.'
    & "$base\Tests\adapters.ps1" -Engine $engine
    & "$PSScriptRoot\build.ps1" -Development -ChecksOnly -TestEngine $engine
    Write-Host 'All checks passed.' -ForegroundColor Green
    return
}
if (!$PrepareOnly -and (Get-Process -Name AirDows -ErrorAction SilentlyContinue |
        Where-Object SessionId -eq (Get-Process -Id $PID).SessionId)) {
    Write-Host 'Quit AirDows from its tray menu, then double-click Test AirDows again.' -ForegroundColor Yellow
    exit 1
}
$inputs = @(Get-ChildItem -LiteralPath "$base\App","$base\Tests" -File | Sort-Object FullName)
$inputs += Get-Item -LiteralPath "$PSScriptRoot\build.ps1","$PSScriptRoot\dev.ps1","$base\Installer\Libraries\QRCoder.dll"
$signature = ($inputs | Get-FileHash -Algorithm SHA256 | ForEach-Object Hash) -join ','
$stamp = Join-Path $folder 'inputs.txt'
if (!(Test-Path -LiteralPath $client) -or !(Test-Path -LiteralPath $stamp) -or
    (Get-Content -LiteralPath $stamp -Raw).Trim() -ne $signature) {
    Write-Host 'Updating the test client...'
    & "$PSScriptRoot\build.ps1" -Development
    Set-Content -LiteralPath $stamp -Value $signature -Encoding ASCII
} else {
    Write-Host 'Test client is up to date.'
}
if (!$PrepareOnly) { Start-Process -FilePath $client -WorkingDirectory (Split-Path -Parent $client) }
