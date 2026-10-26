# AirDows third-party notices

AirDows adapts the Windows installer, Rust libraries, drivers and radio integrations from **[NekoDrop v3.6.5](https://github.com/zheznanohana/nekodrop)** under GPL-2.0-only. The upstream project supplied AWDL and Realtek fixes. Original copyrights remain with their respective holders.

**Modified by the AirDows project on 2026-12-25.** AirDows 1.2.0 changes the desktop interface, application and service identifiers, radio integration, installation checks, firmware mirror selection, recovery scripts and release packaging.

You may copy, modify and redistribute the AirDows application and engine under the GNU General Public License version 2 only. They are provided without warranty, including any implied warranty of merchantability or fitness for a particular purpose. See [LICENSE](LICENSE) for the full terms.

## Source and components

Download **AirDows-1.2.0-source.zip** from the same GitHub release as the installer. It contains the application, service, driver and radio sources, build and installation scripts, and third-party source archives. Follow the build instructions in README.md. Keep this notice, the license texts and the source available with redistributions.

The installed license texts are in `runtime/licenses`. In the source package, see `Installer/runtime/licenses`, `third-party` and `Radio/README.md`. Each component retains its own terms.

| Component | Terms and location |
| --- | --- |
| AirDrop engine contributions and WinAWDL support code | MIT notices in `airdrop-engine-MIT.txt` and `winawdl-MIT.txt` |
| QRCoder 1.6.0, embedded in the desktop client | MIT, see `QRCoder-MIT.txt` |
| Rust dependencies | See `Rust-dependencies.txt` for package versions, licenses and notices. The original crate archives contain file-level notices. |
| Separate AWDL daemon and OWL | GPL version 3 or later, see `awdld-GPL-3.0.txt` and the source headers. Radiotap notices are in `radiotap.txt`. |
| Radio backends | See the source headers and the devourer, ForbiddenItlwm, mt76, connac3 and WCN7850 license files. |
| libusb | See `libusb-LGPL.txt`. The library source and CMake files for rebuilding and relinking the radio are included under `Radio/winawdl`. |
| Wintun and firmware | The unmodified Wintun DLL and device firmware have separate binary terms. See `wintun.txt` and the applicable firmware notices. |

Setup can retrieve TAP-Windows directly from [OpenVPN](https://build.openvpn.net/downloads/releases/). Microsoft's optional SignTool is used only if installed locally. Neither tool is bundled.

AirDows is an independent project and is unaffiliated with Apple.
