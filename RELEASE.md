# AirDows 1.2.0 for Windows

Send and receive files between Windows and iPhone, iPad or Mac. On supported hardware, your PC appears in the Apple AirDrop picker. You can also share through Safari on the same private network. Neither mode requires an app on your Apple device.

> [!IMPORTANT]
> **A fresh install is required.** This release changes the Windows service, driver package names and communication between components. Uninstall earlier versions before running `AirDows-Setup-x64.exe`. Previous service settings are not imported.

## Features

- **Native AirDrop** with nearby device discovery, drag-and-drop file selection and approval of incoming transfers.
- **Share over Wi-Fi** using a QR code or temporary Safari link. Works over 2.4 GHz, 5 GHz or Ethernet on a reachable private IPv4 network.
- **Compact dark interface** that opens above the taskbar. Close the panel to keep AirDows running in the system tray.
- **Connection controls** to request simultaneous Wi-Fi and AirDrop on compatible hardware, or dedicate the Wi-Fi adapter to AirDrop while using Ethernet.

## Native AirDrop compatibility

Setup checks the exact hardware ID, radio variant and, where applicable, the board revision. These are the included profiles. Physical device testing is incomplete.

| Adapter family | Included models | Restrictions |
| --- | --- | --- |
| Intel Wi-Fi 6 / 6E | AX200, AX201, AX203, AX210, AX211, AX411 | Selected variants only. Some AX211 profiles are experimental. |
| Intel Wireless-AC and Wi-Fi 7 | AC 9560, BE200, BE201, BE211 | Experimental. AC 9560 includes `8086:A370`, excludes `8086:9DF0`. BE211 requires Panther Lake `8086:E440`. |
| MediaTek / AMD | MT7902, MT7920, MT7921 / RZ608, MT7922 / RZ616, MT7925 / RZ717, MT7927 / RZ738 | MT7921 / RZ608 and MT7927 / RZ738 are on-demand only. MT7927 / RZ738 is experimental. |
| Realtek PCIe | RTL8852BE, RTL8852CE, RTL8922AE, RTL8922AE-VS, RTL8821CE, RTL8822CE | On-demand only. RTL8821CE and RTL8822CE are experimental. |
| Realtek / TP-Link USB | RTL8832CU (`2357:0150`), RTL8821CU (`0BDA:C820`, WLAN interface), RTL8811CU (`0BDA:C811`) | On-demand only. RTL8821CU and RTL8811CU are experimental. |
| Qualcomm | WCN7850 / FastConnect 7800 | On-demand only. Requires `17CB:1107` with subsystem `E0F7105B`. |

**On-demand** means AirDows dedicates the Wi-Fi adapter to AirDrop while sharing. Use Ethernet or a second adapter if you need internet access during a transfer.

To check your adapter, open **Device Manager → Network adapters**, right-click the adapter and select **Properties → Details → Hardware Ids**. If setup finds no match, it skips the native components and keeps Safari sharing available.

## Installation

1. Use **Windows 10 x64 build 19041 or later, or Windows 11 x64**. Native AirDrop also requires Bluetooth and a compatible Wi-Fi adapter. Save a copy of your manufacturer's Wi-Fi driver offline.
2. If upgrading, quit AirDows from the tray and uninstall it in **Windows Settings → Apps**.
3. Download **AirDows-Setup-x64.exe** from **Assets**. The installer is unsigned and requires administrator approval.
4. Run setup. On supported PCs it installs a locally trusted driver-signing certificate, driver packages, a virtual adapter, the AirDows service and two inbound firewall rules. Setup may download firmware. It also fetches TAP-Windows from OpenVPN if needed. If driver signing fails, install Microsoft's Windows SDK Signing Tools and retry.
5. Open **AirDows**. For native transfers, turn on AirDrop and select **Find Devices**. To receive on your Apple device, choose **Everyone for 10 Minutes** on iPhone or iPad, or **Everyone** on Mac. For browser transfers, leave AirDrop off and select **Share over Wi-Fi**.

Windows saves received files in `Downloads\AirDows`.

## Known limitations

- Native mode can interrupt Wi-Fi. Concurrent operation depends on the adapter and network. The MT7922 / RZ616 requires 5 GHz for concurrent mode. If Wi-Fi does not return, quit AirDows and run **Start → AirDows → Restore Windows Wi-Fi**.
- Native sharing supports files. Zip folders before sending. Contacts Only, Apple Account sign-in and URL transfers are unavailable.
- Safari sharing uses unencrypted HTTP. Anyone with the link can see selected filenames. Use a trusted network and keep the link private. Sessions expire after 10 minutes, including active transfers. Browser uploads are limited to 8 GiB per file.

When reporting an issue, include your Windows build, adapter hardware ID, Apple device and OS version, sharing mode and transfer direction. Omit personal information and sharing links.

## Source and license

Download **AirDows-1.2.0-source.zip** under **Assets** for the matching source, dependency archives and build instructions. Use **SHA256SUMS.txt** to check the downloads. GitHub's automatic source snapshots omit the bundled dependency sources.

AirDows was modified on 2026-12-25 and is free software under the GNU GPL version 2 only, without warranty. See `LICENSE` and `THIRD-PARTY-NOTICES.md` for the full terms and separate component licenses.

AirDows is an independent project and is unaffiliated with Apple.
