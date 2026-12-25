<!-- Modified by the AirDows project on 2026-12-25 for the Windows release. -->
# Windows radio sources

See ../THIRD-PARTY-NOTICES.md for attribution and upstream version information. The source revisions are recorded here for provenance. The build reads the files in this directory and never checks out a repository.

| Source | Purpose |
| --- | --- |
| radiocommon and driver | Shared radio code, UMDF 2.31 PCI driver and WinUSB INF |
| iwxradio and iwmradio | Intel |
| mtkradio and mtradio | MediaTek and AMD-branded MediaTek devices |
| qcaradio | Selected Qualcomm hardware |
| rtw89radio and winawdl/radio | Realtek PCI and USB |
| winawdl/awdl | Windows AWDL daemon |

The WinAWDL tree is adapted from raph559/winawdl at 0db7031589dc2bca03c0893db341176376962047. The upstream directory contains Windows build inputs from seemoo-lab/owl at da255a70f221784c836d943dd3f243bc798f223b, radiotap/radiotap-library at 94984dd829a605a2d7af55241145c159607f3b30, xiaoyueRX/devourer at 5392cec53545c352c12bdf42880c4941c844d592 and libusb/libusb v1.0.29. CMake builds libusb from source and omits unused probes and demos.

The Windows driver kit checks the INF files and builds catalogs before packaging. INF verification issues warning 2084 for the Windows-provided WUDFRd.sys reference in regproxy. Both catalog signability checks pass. Driver signing and loading still need hardware testing. Driver packages are signed locally during installation. Keep a working manufacturer driver available before trying native mode.
