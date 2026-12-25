# SPDX-License-Identifier: GPL-2.0-only
# Modified by the AirDows project on 2026-12-25 for the Windows release.
# Runs from Program Files\AirDows\runtime. Inno owns the files and shortcuts.
[CmdletBinding()]
param([ValidateSet('Check','Install','Remove')][string]$Action='Check', [string]$Tools)
$ErrorActionPreference = 'Stop'
$Target = $PSScriptRoot
$Source = $Tools
$engine = Join-Path $Target 'airdows-engine.exe'
$Service = 'AirDowsService' # Fixed in the bundled Windows service and pipe protocol.
$group = 'AirDows'
$CertSubject = 'CN=AirDows Wi-Fi driver (local)'
$TrustStores = 'Root','TrustedPublisher'
$state = Join-Path $env:ProgramData 'airdows'
$marker = Join-Path $Target 'network.owner'
$driver = Join-Path $Target 'driver'
$winusbInf = Join-Path $driver 'airdows_winusb.inf'
$hasWinusb = Test-Path -LiteralPath $winusbInf
$DryRun = $false
function Step($what, [scriptblock]$do) { Write-Host $what; & $do }
. (Join-Path $Target 'hardware.ps1')

function Get-AirDowsDevices {
    $cards = (Get-RadioPlan @(Get-PnpDevice -PresentOnly -ErrorAction Stop)).Cards
    if (!$cards.Count) { return }
    foreach ($card in $cards) {
        $device = Classify-WifiCard $card.InstanceId $card.FriendlyName
        if ($device.VendorId -and $device.DeviceId) { "$($device.VendorId):$($device.DeviceId)" }
    }
}
function Test-Payload {
    foreach ($item in 'airdows-engine.exe','driver\winawdl_regproxy.inf','driver\winawdl_regproxy.dll','awdl\awdld.exe','awdl\wintun.dll','setup-tap.ps1','restore.ps1','restore.cmd') {
        if (!(Test-Path -LiteralPath (Join-Path $Target $item) -PathType Leaf)) { throw "Missing $item" }
    }
    foreach ($item in 'driver\winawdl_regproxy.cat','driver\winawdl_regproxy.dll','driver\airdows_winusb.cat') {
        if (!(Test-Path -LiteralPath (Join-Path $Tools $item) -PathType Leaf)) { throw "Missing $item" }
    }
    & $engine airdrop --selftest
    if ($LASTEXITCODE) { throw 'AirDrop engine self-test failed.' }
}
function Remove-AirDows {
    if (!(Test-Path -LiteralPath $marker)) { return }
    $svc = Get-CimInstance Win32_Service -Filter "Name='AirDowsService'"
    if ($svc -and $svc.PathName.Trim() -ine ('"' + $engine + '" service')) {
        throw 'Service belongs to another installation. No network components removed.'
    }
    if ($svc) {
        Stop-Service -Name $Service -ErrorAction Stop
        (Get-Service $Service).WaitForStatus('Stopped',[TimeSpan]::FromSeconds(30))
        & $engine service --give-back
        if ($LASTEXITCODE) { throw 'Could not return the Wi-Fi card. Run Restore Windows Wi-Fi before uninstalling.' }
        & "$env:SystemRoot\System32\sc.exe" delete $Service
        if ($LASTEXITCODE) { throw 'Service removal failed.' }
    }
    Get-NetFirewallRule -Group $group -ErrorAction SilentlyContinue | Remove-NetFirewallRule
    if (Test-Path -LiteralPath "$Target\tap.created") { & "$Target\setup-tap.ps1" -Uninstall }
    # Remove only packages signed by this install, including WinUSB if present.
    $thumb = (Get-Content -LiteralPath $marker -Raw).Trim()
    if ($thumb -match '^[0-9A-F]{40}$') {
        foreach ($package in (Get-WindowsDriver -Online | Where-Object { [IO.Path]::GetFileName($_.OriginalFileName) -in 'winawdl_regproxy.inf','airdows_winusb.inf' })) {
            $cat = [IO.Path]::ChangeExtension($package.OriginalFileName,'.cat')
            if ((Test-Path -LiteralPath $cat) -and (Get-AuthenticodeSignature -LiteralPath $cat).SignerCertificate.Thumbprint -eq $thumb) {
                & "$env:SystemRoot\System32\pnputil.exe" /delete-driver $package.Driver /uninstall
                if ($LASTEXITCODE -notin 0,3010) { throw "Could not remove $($package.Driver)" }
            }
        }
        foreach ($store in $TrustStores) {
            $path = "Cert:\LocalMachine\$store\$thumb"
            if ((Test-Path -LiteralPath $path) -and (Get-Item -LiteralPath $path).Subject -eq $CertSubject) {
                Remove-Item -LiteralPath $path
            }
        }
    }
    Remove-Item -LiteralPath $marker -Force
}
function Install-AirDows {
    if (Get-Service $Service -ErrorAction SilentlyContinue) { throw 'An AirDrop service already exists. Uninstall it before installing AirDows.' }
    $ids = @(Get-AirDowsDevices)
    if (!$ids.Count) {
        Write-Host 'Wi-Fi sharing only. Skipping native driver, certificate, TAP, service and AirDrop firewall changes.'
        return
    }
    Test-Payload
    $fw = @('cli','fetch-firmware','--dest',"$Target\radio\firmware")
    foreach ($id in $ids) { $fw += '--device',$id }
    & $engine @fw
    if ($LASTEXITCODE) { throw 'Firmware download or verification failed. Check your internet connection.' }
    # Start paused. The service only takes the card after the user turns on AirDrop.
    New-Item -ItemType Directory -Force -Path $state | Out-Null
    if ((Get-Item -LiteralPath $state -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected service data location.' }
    & icacls.exe $state /setowner '*S-1-5-32-544' | Out-Null
    if ($LASTEXITCODE) { throw 'Cannot secure service folder.' }
    & icacls.exe $state /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null
    if ($LASTEXITCODE) { throw 'Cannot secure service data.' }
    $config = Join-Path $state 'service.json'
    if (Test-Path -LiteralPath $config) {
        $item = Get-Item -LiteralPath $config -Force
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unsafe service configuration path.' }
        $c = Get-Content -LiteralPath $config -Raw -Encoding UTF8 | ConvertFrom-Json
    } else { $c = [pscustomobject]@{mode='concurrent'} }
    $c | Add-Member -Name pausedAfterQuit -MemberType NoteProperty -Value $true -Force
    if ($c.mode -eq 'off') { $c.mode = 'ondemand' }
    [IO.File]::WriteAllText($config, ($c | ConvertTo-Json -Depth 20 -Compress), [Text.UTF8Encoding]::new($false))
    $pnpAll = @(Get-PnpDevice -PresentOnly)
    Install-AirDowsDriver
    if (!(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -in 'airdows','airdows-tap' })) {
        & "$Target\setup-tap.ps1" -TapSetup "$Tools\tap-windows.exe"
        if (Get-NetAdapter -IncludeHidden | Where-Object { $_.Name -in 'airdows','airdows-tap' }) {
            Set-Content -LiteralPath "$Target\tap.created" -Value 'AirDows'
        }
    }
    $rules = @{Group=$group; Direction='Inbound'; Action='Allow'; Profile='Any'; Program=$engine; RemoteAddress='fe80::/64'}
    New-NetFirewallRule @rules -DisplayName 'AirDows file transfers' -Protocol TCP -LocalPort '8771-8779','18771-18779','28771-28779' | Out-Null
    New-NetFirewallRule @rules -DisplayName 'AirDows discovery' -Protocol UDP -LocalPort 5353 | Out-Null
    New-Service -Name $Service -BinaryPathName ('"' + $engine + '" service') -DisplayName 'AirDows' -Description 'AirDows Wi-Fi and AirDrop support' -StartupType Automatic | Out-Null
    Start-Service -Name $Service
}

if ($Action -eq 'Check') {
    Test-Payload
    Get-AirDowsDevices
    return
}
$expected = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'AirDows\runtime'
if ($Target -ine $expected) { throw 'Unexpected AirDows installation folder.' }
Start-Transcript -LiteralPath "$Target\network.log" -Force | Out-Null
try {
    if ($Action -eq 'Remove') { Remove-AirDows }
    else {
        try { Install-AirDows }
        catch {
            $issue = $_
            try { Remove-AirDows } catch { Write-Warning $_ }
            throw $issue
        }
    }
} catch {
    [IO.File]::WriteAllText("$Target\network-error.txt",$_.Exception.Message)
    throw
} finally { Stop-Transcript | Out-Null }
