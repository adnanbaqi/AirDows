# SPDX-License-Identifier: GPL-2.0-only
# Modified by the AirDows project on 2026-12-25 for the Windows release.
# Adapted for AirDows. See THIRD-PARTY-NOTICES.md for project origins.
# ------------------------------------------------ Wi-Fi card classification
# Without a supported card the setup said only "no Intel Wi-Fi card AirDows
# supports", so an RTL8852CE owner did not learn that winawdl runs their card,
# and nobody learned which ID to post (docs/HARDWARE.md, step 4). The setup
# runs this script from its own temporary folder, alone: the tables below match
# installer/report.ps1's, and -SelfTest fails when they drift apart (or from
# restore.ps1's supported IDs).
#
# The supported IDs are iwxradio/src/cards.h's kDeviceIds, the register
# proxy's INF, report.ps1's, restore.ps1's and install.ps1's check: keep them in step.
$SupportedIntelIds = @('43F0', 'A0F0', '02F0', '06F0', '34F0', '3DF0', '4DF0', '2723', '2725', '7A70', '7AF0', '51F0', '51F1', '54F0', '7F70', '7740', 'A840', '7E40', 'E440')
# Known Wi-Fi chips, 'vendor:device' -> kind, name. Used to name the chip and to
# find a card that has no driver (it is then no network adapter). Never used to
# call a device wireless by its vendor alone: Intel and Realtek make Ethernet
# chips too (10EC:8168, 8086:15xx), which must not show up here.
$WifiChips = @{
  # Intel AC 3165 cannot run AWDL; LAN protocols can use Windows' native Wi-Fi driver.
  '8086:3165' = @('lan-share-only', 'Intel Dual Band Wireless-AC 3165')
  # Intel cards cards.h knows but cannot run: no firmware upstream.
  '8086:2720' = @('intel-fw', 'Intel QnJ')
  '8086:2726' = @('intel-fw', 'Intel SnJ')
  '8086:2729' = @('intel-fw', 'Intel Ma (Meteor Lake CNVi)')
  # Intel cards before the AX200 generation (Linux iwlwifi's 7000/8000/9000 device
  # IDs): upstream has firmware, but loading it and the queues work differently.
  '8086:08B1' = @('intel-old', 'Intel Wireless-AC 7260')
  '8086:08B2' = @('intel-old', 'Intel Wireless-AC 7260')
  '8086:08B3' = @('intel-old', 'Intel Wireless-AC 3160')
  '8086:08B4' = @('intel-old', 'Intel Wireless-AC 3160')
  '8086:095A' = @('intel-old', 'Intel Wireless-AC 7265')
  '8086:095B' = @('intel-old', 'Intel Wireless-AC 7265')
  '8086:3166' = @('intel-old', 'Intel Wireless-AC 3165')
  '8086:24FB' = @('intel-old', 'Intel Wireless-AC 3168')
  '8086:24F3' = @('intel-old', 'Intel Wireless-AC 8260')
  '8086:24F4' = @('intel-old', 'Intel Wireless-AC 8260')
  '8086:24FD' = @('intel-old', 'Intel Wireless-AC 8265')
  '8086:2526' = @('intel-old', 'Intel Wireless-AC 9260')
  '8086:9DF0' = @('intel-old', 'Intel Wireless-AC 9560 (8th/9th gen Core)')
  '8086:A370' = @('supported-iwm', 'Intel Wireless-AC 9560 (9000, experimental)')
  # Intel Wi-Fi 7 (Linux iwlwifi's Bz/Gl/Sc device IDs): BE200 and the
  # BE201-class FM radio are experimental (Concurrent and on-demand).
  '8086:272B' = @('intel-be-exp', 'Intel BE200 (Wi-Fi 7)')
  '8086:A840' = @('intel-be-exp', 'Intel BE201 (Wi-Fi 7, CNVi)')
  '8086:E440' = @('intel-be-exp', 'Intel BE211 (Panther Lake, Wi-Fi 7)') # 0094 is an AX211, below
  '8086:E340' = @('intel-be', 'Intel Wi-Fi 7 (CNVi)')
  '8086:D340' = @('intel-be', 'Intel Wi-Fi 7 (CNVi)')
  # Realtek (Linux rtw88/rtw89 device IDs). RTL8852BE/RTL8852CE are natively
  # supported via AirDows's built-in devourer backend (on-demand AirDrop).
  '10EC:C852' = @('supported-rtl', 'Realtek RTL8852CE')
  # MediaTek MT7902: built-in mt76 port (airdows-radio-mt.exe, 5 GHz Wi-Fi beside AirDrop or on-demand).
  '14C3:7902' = @('supported-mtk', 'MediaTek MT7902')
  '10EC:8852' = @('rtl', 'Realtek RTL8852AE')
  '10EC:A85A' = @('rtl', 'Realtek RTL8852AE')
  '10EC:B852' = @('supported-rtl', 'Realtek RTL8852BE')
  '10EC:B85B' = @('supported-rtl', 'Realtek RTL8852BE')
  '10EC:B851' = @('rtl', 'Realtek RTL8851BE')
  '10EC:8922' = @('supported-rtw89', 'Realtek RTL8922AE')
  '10EC:892B' = @('supported-rtw89', 'Realtek RTL8922AE-VS')
  '10EC:C822' = @('supported-rtl', 'Realtek RTL8822CE (experimental)')
  '10EC:B822' = @('rtl', 'Realtek RTL8822BE')
  '10EC:C821' = @('supported-rtl', 'Realtek RTL8821CE (experimental)')
  '10EC:D723' = @('rtl', 'Realtek RTL8723DE')
  '10EC:B723' = @('rtl', 'Realtek RTL8723BE')
  # MediaTek, also sold as AMD RZ6xx/RZ7xx (Linux mt76).
  '14C3:7920' = @('supported-mtk', 'MediaTek MT7920')
  '14C3:7961' = @('supported-mtk', 'MediaTek MT7921')
  '14C3:0608' = @('supported-mtk', 'MediaTek MT7921 (AMD RZ608)')
  '14C3:7922' = @('supported-mtk', 'MediaTek MT7922')
  '0B48:7922' = @('supported-mtk', 'MediaTek MT7922')
  '14C3:0616' = @('supported-mtk', 'MediaTek MT7922 (AMD RZ616)')
  '14C3:7925' = @('supported-mt7925', 'MediaTek MT7925')
  '14C3:0717' = @('supported-mt7925', 'MediaTek MT7925 (AMD RZ717)')
  '14C3:7927' = @('supported-mt7927', 'MediaTek MT7927 (Wi-Fi 7)')
  '14C3:6639' = @('supported-mt7927', 'MediaTek MT7927 (Wi-Fi 7)')
  '14C3:0738' = @('supported-mt7927', 'MediaTek MT7927 (AMD RZ738)')
  '14C3:7663' = @('mtk', 'MediaTek MT7663')
  '14C3:7615' = @('mtk', 'MediaTek MT7615')
  # Qualcomm (Linux ath11k/ath12k) and Qualcomm Atheros (ath10k/ath9k).
  '17CB:1101' = @('qcom', 'Qualcomm QCA6390')
  '17CB:1103' = @('qcom', 'Qualcomm WCN6855 (FastConnect 6800/6900)')
  '17CB:1107' = @('qcom-unverified', 'Qualcomm WCN7850 (FastConnect 7800)')
  '168C:003E' = @('qcom', 'Qualcomm Atheros QCA6174')
  '168C:0042' = @('qcom', 'Qualcomm Atheros QCA9377')
  '168C:0036' = @('qcom', 'Qualcomm Atheros QCA9565')
  '168C:0034' = @('qcom', 'Qualcomm Atheros AR9462')
  '168C:0032' = @('qcom', 'Qualcomm Atheros AR9485')
  # Broadcom (Linux brcmfmac/b43/wl).
  '14E4:43A0' = @('bcm', 'Broadcom BCM4360')
  '14E4:43B1' = @('bcm', 'Broadcom BCM4352')
  '14E4:43A3' = @('bcm', 'Broadcom BCM4350')
  '14E4:43BA' = @('bcm', 'Broadcom BCM43602')
  '14E4:4464' = @('bcm', 'Broadcom BCM4364')
  '14E4:4331' = @('bcm', 'Broadcom BCM4331')
  '14E4:4353' = @('bcm', 'Broadcom BCM43224')
  '14E4:4357' = @('bcm', 'Broadcom BCM43225')
  # TP-Link USB adapters (Realtek silicon under TP-Link's own USB VID), driven
  # over libusb/WinUSB. The RTL8832CU is the C8852C die the RTL backend runs.
  '2357:0150' = @('supported-rtl-usb', 'TP-Link RTL8832CU (USB)')
  # Realtek RTL8821CU (USB 0BDA:C820, MI_02 WLAN function, Jaguar2 C8821C).
  '0BDA:C820' = @('supported-rtl-usb', 'Realtek RTL8821CU (USB, experimental)')
  # Realtek RTL8811CU (USB 0BDA:C811, single Wi-Fi interface, the same Jaguar2 C8821C).
  '0BDA:C811' = @('supported-rtl-usb', 'Realtek RTL8811CU (USB, experimental)')
}
# kind -> what the report says, and a hint for the reader (may be empty).
$WifiKinds = @{
  'supported'     = @('supported by AirDows', '')
  'supported-iwm' = @('supported by AirDows (experimental, on-demand AirDrop; built-in Intel 9000-series iwm backend)', 'Windows keeps Wi-Fi normally; AirDows takes the card only during AirDrop transfers. Please post a diagnostic report in an issue whether it works or not.')
  'lan-share-only' = @('AirDrop unavailable on this adapter', 'Keep the Windows Wi-Fi driver. AirDows cannot use this card for AirDrop.')
  'supported-mtk' = @('supported by AirDows (5 GHz Wi-Fi beside AirDrop, or on-demand; built-in MediaTek backend)', 'Joins 5 GHz Wi-Fi beside AirDrop, or runs on demand while Windows keeps Wi-Fi.')
  'supported-mt7925' = @('supported by AirDows (5 GHz Wi-Fi beside AirDrop, or on-demand; built-in MediaTek MT7925 backend)', 'Joins 5 GHz Wi-Fi beside AirDrop, or runs on demand while Windows keeps Wi-Fi.')
  'supported-mt7927' = @('supported by AirDows (experimental, on-demand AirDrop; built-in MediaTek MT7927 backend)', 'Windows keeps Wi-Fi normally; AirDows takes the card only during AirDrop transfers. Please post a diagnostic report in an issue whether it works or not.')
  'supported-rtl' = @('supported by AirDows (on-demand AirDrop, built-in Realtek devourer backend: RTL8821CE/RTL8822CE/RTL8852BE/RTL8852CE)', 'Windows keeps Wi-Fi normally; AirDows takes the card only during AirDrop transfers.')
  'supported-rtw89' = @('supported by AirDows (on-demand AirDrop, built-in RTL8922AE backend)', 'Windows keeps Wi-Fi normally; AirDows takes the card only during AirDrop transfers.')
  'supported-qca' = @('supported by AirDows (on-demand AirDrop, built-in Qualcomm WCN7850 backend; verified board E0F7105B)', 'Windows keeps Wi-Fi normally; AirDows takes the card only during AirDrop transfers. Uses exact BDF bus=pci,vendor=17cb,device=1107,subsystem-vendor=105b,subsystem-device=e0f7,qmi-chip-id=2,qmi-board-id=255.')
  'qcom-unverified' = @('not supported: unverified Qualcomm WCN7850 OEM board (keeping qcwlan)', 'Automatic takeover is currently restricted to verified subsystem E0F7105B. Keep Qualcomm qcwlan in place on other OEM boards until an exact BDF and hand-back are verified.')
  'supported-rtl-usb' = @('supported by AirDows (on-demand AirDrop, USB WinUSB backend)', 'Windows keeps Wi-Fi normally; AirDows takes the adapter only during AirDrop transfers.')
  'intel-fw'      = @('not supported: its firmware is not shipped upstream', 'AirDows runs the Intel cards whose firmware ForbiddenItlwm ships (API 68); this one has none there.')
  'intel-old'     = @('not supported: an older Intel generation that needs a separate radio driver', 'Adding its ID is not enough, so AirDows has no plan for it. An Intel AX200 or AX210 works if the laptop accepts another card.')
  'intel-be-exp'  = @('supported by AirDows (experimental, Concurrent Wi-Fi beside AirDrop or on-demand)', 'Joins Wi-Fi beside AirDrop or runs on demand while Windows keeps Wi-Fi. Please post a diagnostic report in an issue whether it works or not.')
  'intel-be211'   = @('not supported: Intel BE211 uses an unported WH radio', 'The BE211 needs different firmware from the BE201 despite sharing PCI ID 8086:A840.')
  'intel-be'      = @('not supported: this Intel Wi-Fi 7 card is not ported yet', 'Among Intel Wi-Fi 7 cards AirDows runs only the BE200, the BE201 and the Panther Lake BE211, all experimental; others need a port (docs/BE200.md).')
  'intel-other'   = @('not supported: an Intel device ID AirDows does not know', 'Please post this report in an issue: if upstream ships firmware for this card, its ID can be added.')
  'rtl'           = @('not supported: Realtek', 'Check the exact hardware ID against the Realtek profiles in hardware.ps1.')
  'mtk'           = @('not supported: MediaTek', 'Among MediaTek chips, AirDows currently has built-in support for MT7902, MT7920, MT7921 (RZ608), MT7922 (RZ616), MT7925 (14C3:7925 / RZ717 14C3:0717), and MT7927 (14C3:7927 / 6639 / RZ738 14C3:0738, experimental) only.')
  'qcom'          = @('not supported: Qualcomm', 'Among Qualcomm chips, AirDows currently has built-in support for WCN7850 (17CB:1107) only.')
  'bcm'           = @('not supported: Broadcom', 'There is no open Windows driver path for Broadcom Wi-Fi.')
  'usb'           = @('not supported: USB adapter', 'This USB hardware ID or interface has no native AirDrop profile.')
  'other'         = @('not supported: unrecognized wireless adapter', '')
}
$WifiVendors = @{ '8086' = 'Intel'; '10EC' = 'Realtek'; '14C3' = 'MediaTek'; '17CB' = 'Qualcomm'; '168C' = 'Qualcomm Atheros'; '14E4' = 'Broadcom'
                  '0BDA' = 'Realtek'; '0E8D' = 'MediaTek'; '148F' = 'MediaTek (Ralink)'; '0CF3' = 'Qualcomm Atheros'; '8087' = 'Intel'; '2357' = 'TP-Link' }

# A840 covers both the ported FM radio and a BE211 whose WH radio needs Bz
# firmware that is not ported. The Panther Lake BE211 (E440) is.
function Test-UnportedBe211([string]$InstanceId, [string]$FriendlyName) {
  return ($FriendlyName -match '\bBE211\b' -and $InstanceId -match '^PCI\\VEN_8086&DEV_A840(?=&|\\|$)')
}

function Classify-WifiCard([string]$InstanceId, [string]$FriendlyName = '') {
  $id = "$InstanceId".ToUpper()
  $parts = $id -split '\\'
  $bus = $parts[0]
  $vendor = ''; $device = ''
  if ($id -match '^PCI\\VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})(?:&|\\|$)') { $vendor = $Matches[1]; $device = $Matches[2] }
  elseif ($id -match '^USB\\VID_([0-9A-F]{4})&PID_([0-9A-F]{4})(?:&|\\|$)') { $vendor = $Matches[1]; $device = $Matches[2] }
  $kind = 'other'; $chip = ''
  if ($bus -eq 'USB') {
    # A USB adapter AirDows drives (its ID is in the table with a supported
    # kind); every other USB adapter stays unsupported.
    $key = $vendor + ':' + $device
    # 0BDA:C820 is composite: MI_02 is the WLAN function; MI_00 is Bluetooth
    # and any other interface must not be classified as the Wi-Fi card.
    $usbFunction = ''
    if ($id -match '&MI_([0-9A-F]{2})(?=&|\\|$)') { $usbFunction = $Matches[1] }
    $wifiFunction = -not ($key -eq '0BDA:C820' -and $usbFunction -and $usbFunction -ne '02')
    if ($vendor -and $WifiChips.ContainsKey($key) -and $WifiChips[$key][0] -like 'supported*' -and $wifiFunction) {
      $kind = $WifiChips[$key][0]; $chip = $WifiChips[$key][1]
    } else { $kind = 'usb' }
  }
  elseif ($bus -eq 'PCI' -and $vendor) {
    $key = $vendor + ':' + $device
    # 8086:7740 carries AX203, AX211 or a Wi-Fi 7 module; Intel's driver names it (#30).
    # On an FM radio it is the BE201 (#347): experimental, like the A840 BE201.
    # Once the register proxy has taken the card its friendly name is the proxy's,
    # so the Intel INF's BE201 subsystems (00E0/00E4/00E8/00EC) are recognised too.
    if ($vendor -eq '8086' -and $device -eq '7740' -and
        ($InstanceId -match '^PCI\\VEN_8086&DEV_7740&SUBSYS_00E[048C]8086(?=&|\\|$)' -or $FriendlyName -match '\bBE201\b')) {
      $kind = 'intel-be-exp'; $chip = 'Intel BE201 (Wi-Fi 7, CNVi)' }
    elseif ($vendor -eq '8086' -and $device -eq '7740' -and $FriendlyName -match '(?i)Wi-?Fi 7|\bBE2\d\d\b') { $kind = 'intel-be'; $chip = 'Intel Wi-Fi 7 (CNVi, 8086:7740)' }
    # A840 on these subsystems is an AX211 (GF radio), not a BE201 (#383).
    elseif ($id -match '^PCI\\VEN_8086&DEV_A840&SUBSYS_009[048C]8086(?=&|\\|$)') { $kind = 'supported'; $chip = 'Intel AX211 (Wi-Fi 6E, CNVi)' }
    elseif ($id -match '^PCI\\VEN_8086&DEV_E440&SUBSYS_00948086(?=&|\\|$)') { $kind = 'supported'; $chip = 'Intel AX211 (Panther Lake GF)' }
    elseif ($vendor -eq '17CB' -and $device -eq '1107') {
      if ($id -match '^PCI\\VEN_17CB&DEV_1107&SUBSYS_E0F7105B(?=&|\\|$)') { $kind = 'supported-qca'; $chip = 'Qualcomm WCN7850 (FastConnect 7800, E0F7105B)' }
      else { $kind = 'qcom-unverified'; $chip = 'Qualcomm WCN7850 (unverified OEM board)' }
    }
    elseif (Test-UnportedBe211 $id $FriendlyName) { $kind = 'intel-be211'; $chip = 'Intel BE211 (Wi-Fi 7, CNVi)' }
    elseif ($WifiChips.ContainsKey($key)) { $kind = $WifiChips[$key][0]; $chip = $WifiChips[$key][1] }
    elseif ($vendor -eq '8086' -and $SupportedIntelIds -contains $device) { $kind = 'supported'; $chip = 'Intel Wi-Fi 6/6E' }
    else {
      # Only reached for a device already known to be wireless (by its medium
      # or name), so the vendor is enough to say which family it is.
      $byVendor = @{ '8086' = 'intel-other'; '10EC' = 'rtl'; '14C3' = 'mtk'; '17CB' = 'qcom'; '168C' = 'qcom'; '14E4' = 'bcm' }
      if ($byVendor.ContainsKey($vendor)) { $kind = $byVendor[$vendor] }
    }
  }
  $vendorName = if ($WifiVendors.ContainsKey($vendor)) { $WifiVendors[$vendor] } elseif ($vendor) { "vendor $vendor" } else { 'unknown vendor' }
  if (-not $chip) { $chip = if ($device) { "$vendorName $device (not in AirDows's table)" } else { "$vendorName (not in AirDows's table)" } }
  return [pscustomobject]@{
    Bus = $bus; Vendor = $vendorName; VendorId = $vendor; DeviceId = $device
    HardwareId = $(if ($parts.Count -gt 1) { $parts[1] } else { $id })
    Chip = $chip; Family = $chip; Kind = $kind; Status = $WifiKinds[$kind][0]; Note = $WifiKinds[$kind][1]
  }
}
# A known Wi-Fi chip by its PCI ID (supported or not).
function Test-KnownWifiId([string]$InstanceId) {
  $c = Classify-WifiCard $InstanceId
  if ($c.Bus -eq 'USB') { return ($c.Kind -like 'supported*') }
  if ($c.Bus -ne 'PCI') { return $false }
  return ($c.Kind -eq 'supported' -or $WifiChips.ContainsKey($c.VendorId + ':' + $c.DeviceId))
}

# ------------------------------------------------------ the refusal message
# The supported-card check: exact Intel, Realtek, MediaTek and TP-Link USB IDs,
# with a 4-hex boundary so a 5-digit device ID (e.g. DEV_43F01, DEV_C8520 or
# PID_01500) can never match.
$SupportedCardPattern = '^(?:PCI\\(?:VEN_8086&DEV_(' + ($SupportedIntelIds -join '|') + ')|VEN_8086&DEV_272B|VEN_8086&DEV_A370|VEN_10EC&DEV_(C852|C822|C821|B852|B85B|8922|892B)|VEN_14C3&DEV_(7902|7920|7961|0608|7922|0616|7925|0717|7927|6639|0738)|VEN_0B48&DEV_7922|VEN_17CB&DEV_1107&SUBSYS_E0F7105B)|USB\\(?:VID_2357&PID_0150|VID_0BDA&PID_C820|VID_0BDA&PID_C811))(?=&|\\|$)'
# 8086:7740 is the Arrow Lake CNVi slot. Which radio module sits on it (AX203
# HR, AX211 GF, BE201/BE211 Wi-Fi 7) the radio only reads at bring-up, so the
# card failed there with "unsupported card: Bz with RF type ..." (#30). Intel's
# own driver names the module, so a Wi-Fi 7 name on that ID is refused here;
# the BE201 is the one ported (FM radio, #347).
function Test-UnportedCnviRadio($dev) {
  return ("$($dev.InstanceId)" -match '^PCI\\VEN_8086&DEV_7740(?=&|\\|$)' -and
          "$($dev.FriendlyName)" -match '(?i)Wi-?Fi 7|\bBE2\d\d\b' -and
          "$($dev.FriendlyName)" -notmatch '\bBE201\b')
}
function Format-CnviWifi7Message($dev) {
  $name = (ConvertTo-AsciiText "$($dev.FriendlyName)").Trim()
  return "This PC's Intel card ($name, PCI\VEN_8086&DEV_7740) carries a Wi-Fi 7 radio. On this ID AirDows runs only the AX203, AX211 and BE201 radios; AirDows cannot run here."
}
function Test-NonWifiRtl8821Function([string]$InstanceId) {
  return ("$InstanceId" -match '^USB\\VID_0BDA&PID_C820&MI_(?!02(?=&|\\|$))[0-9A-F]{2}(?=&|\\|$)')
}
function Test-SupportedWifiCard($dev) {
  return ($dev.InstanceId -match $SupportedCardPattern -and -not (Test-NonWifiRtl8821Function $dev.InstanceId) -and
          -not (Test-UnportedCnviRadio $dev) -and
          -not (Test-UnportedBe211 $dev.InstanceId $dev.FriendlyName))
}

# Decide from the complete PnP snapshot. Unknown hardware is never handed
# to an AWDL backend, even if its friendly name matches a supported card.
function Get-RadioPlan($Devices) {
  $cards = @($Devices | Where-Object { $null -ne $_ -and (Test-SupportedWifiCard $_) })
  return [pscustomobject]@{ Cards = $cards; LanOnly = ($cards.Count -eq 0) }
}

function New-AirDowsDriverCertificate {
  $options = @{
    Subject = $CertSubject
    CertStoreLocation = 'Cert:\CurrentUser\My'
    KeyExportPolicy = 'NonExportable'
    HashAlgorithm = 'SHA256'
    NotAfter = (Get-Date).AddYears(10)
    ErrorAction = 'Stop'
  }
  try {
    New-SelfSignedCertificate @options -Type CodeSigningCert
  } catch {
    $first = $_.Exception.Message
    Write-Warning "New-SelfSignedCertificate (CodeSigningCert): $first; trying explicit code-signing EKU"
    try {
      New-SelfSignedCertificate @options -Type Custom -KeyAlgorithm RSA -KeyLength 2048 `
        -Provider 'Microsoft Enhanced RSA and AES Cryptographic Provider' -KeySpec Signature `
        -KeyUsage DigitalSignature -TextExtension '2.5.29.37={text}1.3.6.1.5.5.7.3.3'
    } catch {
      throw "New-SelfSignedCertificate failed (CodeSigningCert: $first; Custom: $($_.Exception.Message)). Previous driver trust unchanged."
    }
  }
}

function Invoke-AirDowsDriverSigning([scriptblock]$Sign) {
  $cert = New-AirDowsDriverCertificate
  if (-not $cert.Thumbprint) { throw 'New-SelfSignedCertificate returned no driver certificate' }
  try {
    try {
      $public = Join-Path $driver 'airdows-signing.cer'
      Export-Certificate -Cert $cert -FilePath $public | Out-Null
      foreach ($store in $TrustStores) {
        Import-Certificate -FilePath $public -CertStoreLocation "Cert:\LocalMachine\$store" | Out-Null
      }
      & $Sign $cert
    } finally {
      Remove-Item -LiteralPath "Cert:\CurrentUser\My\$($cert.Thumbprint)" -DeleteKey
    }
  } catch {
    # A partial import or signing failure must not revoke the installed driver.
    foreach ($store in $TrustStores) {
      $path = "Cert:\LocalMachine\$store\$($cert.Thumbprint)"
      if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -ErrorAction Continue }
    }
    throw
  }

}
function Install-AirDowsDriver {
function Invoke-SignTool([string]$Tool, [string[]]$Arguments) {
  $ErrorActionPreference = 'Continue'
  $output = @(& $Tool @Arguments 2>&1 | ForEach-Object { "$_" })
  [pscustomobject]@{ Exit = $LASTEXITCODE; Output = ($output -join ' ').Trim() }
}
Step 'sign the driver packages (register proxy, WinUSB) with a certificate made and trusted on this PC' {
  Invoke-AirDowsDriverSigning {
    param($cert)
    Set-Content -LiteralPath $marker -Value $cert.Thumbprint -Encoding ASCII
    # SignTool is an optional locally installed SDK tool. Never search PATH or bundle it.
    $signtool = $null
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    foreach ($sdk in (Get-ChildItem -LiteralPath $kits -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^10\.0\.\d+\.\d+$' } | Sort-Object { [version]$_.Name } -Descending)) {
      $candidate = Join-Path $sdk.FullName 'x64\signtool.exe'
      if (!(Test-Path -LiteralPath $candidate -PathType Leaf)) { continue }
      $signature = Get-AuthenticodeSignature -LiteralPath $candidate -ErrorAction SilentlyContinue
      if ($signature.Status -eq 'Valid' -and $signature.SignerCertificate.Subject -match '(^|, )O=Microsoft Corporation(,|$)') {
        $signtool = $candidate
        break
      }
    }
    $driverFiles = @('winawdl_regproxy.cat', 'winawdl_regproxy.dll')
    # WinUSB ships no custom DLL, so only its catalog is signed.
    if ($hasWinusb) { $driverFiles += 'airdows_winusb.cat' }
    foreach ($file in $driverFiles) {
      $full = Join-Path $driver $file
      # Windows 11 25H2 (build 26200.9974+) makes Set-AuthenticodeSignature fail in
      # two ways although signtool.exe signs the same files cleanly (#73): it returns
      # UnknownError 0xC0000225 for the .cat, and for the .dll it throws ("hash
      # algorithm not supported") instead of returning. Both go to signtool.
      $primary = $null
      try {
        $r = Set-AuthenticodeSignature -FilePath $full -Certificate $cert -HashAlgorithm SHA256 -ErrorAction Stop
        if ($r.Status -ne 'Valid' -or $r.SignerCertificate.Thumbprint -ne $cert.Thumbprint) {
          $primary = "$($r.Status): $($r.StatusMessage)"
        }
      } catch {
        $primary = $_.Exception.Message
      }
      if ($null -eq $primary) { continue }
      if (!$signtool) { throw "$file could not be signed ($primary). Install the Windows SDK Signing Tools from Microsoft and retry setup." }
      "    Set-AuthenticodeSignature failed on $file ($primary); retrying with signtool.exe"
      # The failed cmdlet may have left the file half-written: sign the shipped copy.
      $original = Join-Path $Source "driver\$file"
      if ((Test-Path -LiteralPath $original) -and (Resolve-Path -LiteralPath $original).Path -ne (Resolve-Path -LiteralPath $full).Path) {
        Copy-Item -LiteralPath $original -Destination $full -Force
      }
      $st = Invoke-SignTool $signtool @('sign', '/fd', 'SHA256', '/s', 'My', '/sha1', $cert.Thumbprint, $full)
      $stExit = $st.Exit
      $v = Get-AuthenticodeSignature -FilePath $full
      $stVerified = $false
      if ($stExit -eq 0 -and $v.SignerCertificate.Thumbprint -eq $cert.Thumbprint) {
        if ($v.Status -eq 'Valid') {
          $stVerified = $true
        } else {
          if ((Invoke-SignTool $signtool @('verify', '/pa', '/q', $full)).Exit -eq 0) { $stVerified = $true }
        }
      }
      if ($stVerified) { "    $file signed with signtool.exe and verified"; continue }
      throw "$file could not be signed: Set-AuthenticodeSignature=$primary; signtool (exit $stExit, verify=$($v.Status)): $($st.Output)"
    }
    # For the log: the DLL and INF match the signed catalog (pnputil checks it too).
    if ($signtool) {
      $cat = Join-Path $driver 'winawdl_regproxy.cat'
      foreach ($file in 'winawdl_regproxy.dll', 'winawdl_regproxy.inf') {
        $check = Invoke-SignTool $signtool @('verify', '/pa', '/q', '/c', $cat, (Join-Path $driver $file))
        if ($check.Exit -ne 0) { "    note: signtool could not match $file to the catalog (exit $($check.Exit))" }
      }
      if ($hasWinusb) {
        $wcat = Join-Path $driver 'airdows_winusb.cat'
        $check = Invoke-SignTool $signtool @('verify', '/pa', '/q', '/c', $wcat, $winusbInf)
        if ($check.Exit -ne 0) { "    note: signtool could not match airdows_winusb.inf to the catalog (exit $($check.Exit))" }
      }
    }

  }
}
Step 'add the driver packages to the store (binds nothing)' {
  $pnputil = if (-not [Environment]::Is64BitProcess -and (Test-Path "$env:WINDIR\sysnative\pnputil.exe")) {
    "$env:WINDIR\sysnative\pnputil.exe"
  } elseif (Test-Path "$env:WINDIR\System32\pnputil.exe") {
    "$env:WINDIR\System32\pnputil.exe"
  } else {
    'pnputil.exe'
  }

  & $pnputil /add-driver (Join-Path $driver 'winawdl_regproxy.inf') | Out-Null
  if ($LASTEXITCODE -ne 0) { throw "pnputil could not add the driver ($LASTEXITCODE)" }
  # WinUSB only when the USB adapter is actually present: a PCI-only PC must not
  # carry our USB driver in its store. The service installs it on demand when the
  # USB card is taken (Card.Bind forces the signed INF), so skipping it here loses
  # nothing.
  if ($hasWinusb) {
    $usbPresent = [bool]@($pnpAll | Where-Object { "$($_.InstanceId)" -match '^USB\\VID_(?:2357&PID_0150|0BDA&PID_C820|0BDA&PID_C811)(?=&|\\|$)' }).Count
    if ($usbPresent) {
      & $pnputil /add-driver $winusbInf | Out-Null
      if ($LASTEXITCODE -ne 0) { throw "pnputil could not add the WinUSB driver ($LASTEXITCODE)" }
    }
  }
}
}
