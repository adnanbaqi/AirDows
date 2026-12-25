# SPDX-License-Identifier: GPL-2.0-only
param([Parameter(Mandatory)][string]$Engine)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\Installer\hardware.ps1"
$devices=@(
    'PCI\VEN_8086&DEV_2723\A','PCI\VEN_8086&DEV_A370\B',
    'PCI\VEN_14C3&DEV_0616\C','PCI\VEN_14C3&DEV_7925\D',
    'PCI\VEN_10EC&DEV_C852\E','PCI\VEN_10EC&DEV_8922\F',
    'PCI\VEN_17CB&DEV_1107&SUBSYS_E0F7105B\G','USB\VID_2357&PID_0150\H'
)
foreach($id in $devices) {
    $card=[pscustomobject]@{InstanceId=$id;FriendlyName='Wi-Fi';Class='Net'}
    if((Get-RadioPlan @($card)).LanOnly){throw "Missing native profile: $id"}
    $entry=Classify-WifiCard $id 'Wi-Fi'
    $spec="$($entry.VendorId):$($entry.DeviceId)"
    & $Engine cli fetch-firmware --device $spec --dest "$PSScriptRoot\..\.work\profile-check" --dry-run | Out-Null
    if($LASTEXITCODE){throw "Missing firmware plan for $spec"}
}
foreach($id in 'PCI\VEN_8086&DEV_3165\A','USB\VID_1234&PID_4567\B','PCI\VEN_10EC&DEV_8168\C','USB\VID_0BDA&PID_C820&MI_00\D') {
    $unknown=[pscustomobject]@{InstanceId=$id;FriendlyName='Network card';Class='Net'}
    if(!(Get-RadioPlan @($unknown)).LanOnly){throw "Unsafe driver match: $id"}
}
if(!(Get-RadioPlan @()).LanOnly){throw 'Empty hardware list must allow Wi-Fi sharing'}
Write-Host 'PASS native profiles across seven radios and Wi-Fi-only fallback'
