<div align="center">

<img src="./App/Logo.png" alt="AirDows logo" width="144">

<h1>AirDows</h1>

<p><b>Windows to iPhone, iPad and Mac</b></p>

<img src="https://readme-typing-svg.demolab.com?font=Fira+Code&size=22&duration=3000&pause=800&color=0E8C9E&center=true&vCenter=true&width=640&lines=Share+files+over+your+Wi-Fi;Use+native+AirDrop+on+supported+hardware;Approve+every+request+on+Windows" alt="Share over Wi-Fi or native AirDrop, and approve every request on Windows" width="640">

<p>
<img src="https://img.shields.io/badge/version-1.2.0-0E8C9E?style=for-the-badge" alt="Version 1.2.0">
<img src="https://img.shields.io/badge/Windows-10%2019041%2B%20%7C%2011-0B2447?style=for-the-badge" alt="Windows 10 build 19041 or later, or Windows 11">
<img src="https://img.shields.io/badge/arch-x64-19567A?style=for-the-badge" alt="x64">
</p>

<p>
<a href="#install-or-upgrade">Install</a> ·
<a href="#use-your-existing-wi-fi">Wi-Fi sharing</a> ·
<a href="#native-airdrop">Native AirDrop</a> ·
<a href="#architecture">Architecture</a> ·
<a href="#security">Security</a> ·
<a href="#test-and-build">Build</a>
</p>

</div>

---

## Choose a mode

| Mode | On the Apple device | Windows requirements |
| --- | --- | --- |
| **Share over Wi-Fi** | Scan the QR code with Camera or open the link in Safari | A reachable private IPv4 network. Uses the normal Windows Wi-Fi or Ethernet driver on any band, including 2.4 GHz. |
| **Native AirDrop** | Use Share → AirDrop or Finder | A supported Windows radio, compatible firmware, Bluetooth and the installed AirDows service. Starting it can interrupt Wi-Fi. |

The compact desktop panel opens above the taskbar. Use the tray icon to reopen it. Received files are saved in **`Downloads\AirDows`**.

## Use your existing Wi-Fi

```mermaid
flowchart LR
    A([Choose files]) e1@--> B([Scan the code]) e2@--> C([Approve on Windows]) e3@--> D([Files arrive])
    e1@{ animate: true }
    e2@{ animate: true }
    e3@{ animate: true }
```

1. Connect both devices to the same trusted home network. Leave native AirDrop off. To send from Windows, choose files or drag them into AirDows.
2. Click **Share over Wi-Fi**. If several addresses appear, select the one for your home network. Scan the code with iPhone or iPad, or copy the link to Safari on Mac.
3. Tap a download or **Choose files** on the Apple device. Check each request on Windows before approving it. Files arrive in the AirDows folder under Downloads. Individual browser uploads are limited to 8 GiB.
4. Close the sharing window to stop. The link expires after ten minutes, including any transfer still running. Changing the selected address also replaces the link.

> [!WARNING]
> The link grants access to the selected filenames. The local HTTP connection is **unencrypted**. Use a trusted private network and keep the link private.

The page does not require an account or cloud server. Windows Firewall may request access for AirDows. Allow only the trusted private network. Guest isolation, VPNs, firewalls and IPv6-only networks can prevent a connection. This mode uses the browser and does not appear in Apple's AirDrop picker.

## Install or upgrade

Download **AirDows-Setup-x64.exe** from the GitHub release assets or run your local build from `Release` on x64 Windows 10 build 19041 or later, or Windows 11.

> [!CAUTION]
> The installer is **unsigned** and requires administrator access.

> [!IMPORTANT]
> Version 1.2.0 requires a **fresh install** because it uses a new service name, control pipe, radio binaries and service data directory. Previous service settings are not imported.
>
> 1. Quit AirDows in the tray.
> 2. Uninstall any existing AirDows installation through Windows Settings.
> 3. Have the manufacturer's Wi-Fi driver available offline before using native mode.

If Windows reports a supported adapter, setup configures a locally trusted driver signing certificate, hardware driver packages, a virtual adapter, a service and two AirDrop firewall rules. The MT7922 firmware is included. Other supported profiles can download verified firmware when needed. If no native profile matches, setup skips that configuration and Wi-Fi sharing remains available.

## Native AirDrop

Native setup may need internet access to fetch TAP-Windows from OpenVPN. Setup verifies its SHA-256 checksum and publisher before running it. If Windows cannot sign the local driver package, install the Windows SDK Signing Tools from Microsoft and retry.

If you see **Wi-Fi sharing** and **Check again**, the native service wasn't detected. The test client alone cannot advertise this PC or discover Apple devices. Close it and run the AirDows installer once on a supported PC. Safari sharing uses a QR code or link and has no nearby device list.

When Ethernet is connected and Wi-Fi is disconnected, turning on AirDrop offers to dedicate the Wi-Fi adapter to AirDrop for this session. Choose **Allow** to use it, or cancel and connect to Wi-Fi first for concurrent mode.

> [!NOTE]
> The build includes seven radio programs for selected Intel, MediaTek, AMD-branded MediaTek, Realtek and Qualcomm PCI or USB adapters. Specific hardware IDs, subsystem restrictions and exclusions are in [`Installer/hardware.ps1`](Installer/hardware.ps1). Some profiles are experimental. A matching vendor name alone is insufficient. There is no universal native Windows AirDrop driver.

Open AirDows and choose **Turn On AirDrop**. The app starts paused. Keep **Keep Wi-Fi connected** enabled to require concurrent Wi-Fi. On MT7922 / RZ616, join your 5 GHz network before starting.

Even in concurrent mode Windows can briefly disconnect and show a wired icon. AirDows checks the local gateway for up to 45 seconds and requests Wi-Fi back on failure or sustained loss. This does not guarantee internet access. Turning the switch off allows on-demand mode, which may disconnect the radio from your router.

<details open>
<summary><b>Send from Windows</b></summary>
<br>

Set AirDrop to **Everyone for 10 Minutes** on iPhone or iPad, or **Everyone** in Finder on Mac. Choose files, click **Find Devices**, select a recipient and send. Zip folders first.

</details>

<details>
<summary><b>Receive on Windows</b></summary>
<br>

Choose the PC from the Apple device's AirDrop sheet. Verify the files and sender before accepting. Names alone do not confirm identity. Contacts Only and Apple Account sign-in are unavailable.

</details>

<details>
<summary><b>Run in the background</b></summary>
<br>

Close the main window to continue listening in the tray. An interactive Windows session is required for approvals. Use **Turn Off AirDrop** or **Quit** to request Wi-Fi hand-back.

</details>

<details>
<summary><b>Recover Wi-Fi</b></summary>
<br>

If Wi-Fi does not return, quit AirDows and use **Start → AirDows → Restore Windows Wi-Fi**. This can disable the service. Uninstall retains received files, the local identity, and possibly shared TAP components, logs and service settings.

</details>

## Architecture

![AirDows architecture showing the C# and WPF client, transfer protocols, Rust Windows service and seven Wi-Fi radio backends](./AirDows-Architecture.png)

Native AirDrop uses the Windows service and a supported radio backend. Browser sharing uses your existing network connection and works without the native service.

## Security

| Area | What to do |
| --- | --- |
| Network | Use only a trusted private network. Browser sharing is unencrypted HTTP. |
| Link | Keep it private. Close the sharing window when you are done. |
| Firewall | Allow AirDows on the trusted private network only. |
| Incoming files | Verify files and sender before approving. A device name is not proof of identity. |
| Installer | It is unsigned, runs as administrator and can add a locally trusted driver signing certificate. Use only a copy from a source you trust. |

## Test and build

To change the logo, replace [App/Logo.png](App/Logo.png) with your own PNG. A square transparent image at least 256 × 256 works best. **Test AirDows.cmd** picks up the change for local testing. **Build Installer.cmd** applies the logo to the popup, tray, application and installer.

| Script | Purpose |
| --- | --- |
| `Test AirDows.cmd` | Recompiles changed desktop files and opens a test client. Quit any running AirDows window from its tray menu first. Browser mode can be tested without installation. Interactive native mode uses the installed AirDows service and its matching engine. Installing an updated release is required to exercise new driver or service code on hardware. |
| `Run Checks.cmd` | Builds and tests the local Rust engine and runs adapter simulation, desktop startup, QR generation, browser transfers and AirDrop transfers over loopback. It does not reconfigure Wi-Fi or install anything. |
| `Build Installer.cmd` | Builds the app and native components, verifies the installer, and writes the installer, matching source ZIP, preview and SHA-256 checksums to `Release`. The existing installation remains unchanged. |

Build tools are cached under `.work`. On a clean Windows x64 development PC, install Python 3.10+ and run this from the project directory to prepare the pinned project-local compilers and Windows kits:

```powershell
python Build\tools.py
```

Use the Microsoft tools only under their applicable license terms. Alternatively, provide Rust, Visual Studio C++ tools, Windows SDK and WDK with UMDF 2.31, CMake, Ninja and MinGW-w64 GCC with `mingw32-make`. The first build downloads locked Cargo dependencies and a checksum-verified Inno Setup compiler.

To select an existing Inno Setup 6.7.3 compiler:

```powershell
Build\package.ps1 -Compiler 'C:\path\to\ISCC.exe'
```

For the matching sources, extract **AirDows-1.2.0-source.zip** from the GitHub release to a short writable path. Run the tool preparation command above, then double-click **Build Installer.cmd**. The release archive includes the source of QRCoder and the locked Windows Cargo packages in `third-party`. Cargo normally downloads dependencies using `Core/Cargo.lock`. The build verifies the QRCoder source archive and downloads it on first use if missing.

> [!NOTE]
> The driver kit can report warning 2084 for the Windows-provided `WUDFRd.sys` reference. Installation, driver loading, Wi-Fi recovery and Apple device interoperability require hardware validation.

## Project layout

| Directory | Contents |
| --- | --- |
| `App` | WPF desktop, AirDrop service connection and local browser sharing |
| `Core` | Rust engine, Apple protocol, file transfers, Windows service and firmware lookup |
| `Radio` | Windows driver sources, Wi-Fi backends, WinAWDL, OWL, libusb and attribution |
| `Installer` | Setup, hardware detection, recovery, QRCoder and external dependencies |
| `Build` and `Tests` | Compilation, packaging, verification and test scripts |
| `Release` | Local installer, matching source archive, checksums and interface preview |

## Credits and licenses

AirDows 1.2.0 was modified by the AirDows project on 2026-12-25. You may copy, modify and redistribute the application and engine under [GNU GPL version 2 only](LICENSE). They come without warranty. The separate AWDL executable, libraries, drivers and firmware retain their own terms. See [third-party notices](THIRD-PARTY-NOTICES.md) and [radio sources](Radio/README.md).

Right-click the tray icon and choose **Licenses** to read the GPL or find the source and credits. For redistribution, keep the matching source ZIP available alongside the installer. Read the [release checklist](Build/RELEASE-CHECKLIST.md) before publishing.

AirDows is unaffiliated with Apple.
