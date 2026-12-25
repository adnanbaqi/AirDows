# AirDows 1.2.0 release checklist

**Hold public binary distribution pending license review.** A successful local build verifies files and checksums. It cannot establish redistribution rights.

## Resolve before distribution

- [ ] Confirm written permission for the separate GPL-2.0-only engine to link the Apache-2.0 portions of `ring 0.17.14`, or replace the dependency with a compatible implementation and retest. The upstream exception concerns the GPUI 0.2.2 client and explicitly excludes separate programs. See the upstream project linked in [third-party notices](../THIRD-PARTY-NOTICES.md), under `docs/GPUI.md`. Check the direct TPM dependency as well as rustls, tokio-rustls and rcgen. Preserve any applicable permission with both source and installer.
- [ ] Verify the original version, notices, file changes and redistribution terms against the upstream sources. Review the separate AWDL daemon, Wintun API usage, firmware and radio licenses. Check each dependency again when changing a version. The generated inventory includes build and test packages.

## Build and verify

1. Run **Build Installer.cmd** locally. On the first build in the original workspace the script imports only the checksum-listed files into `Installer/runtime`. Keep that directory in the release commit. Never publish the private `Installer/Dependencies.zip`, `.work`, or archived builds. Check for previously tracked copies in any repository history before publishing.
2. Confirm the working tree matches the release tag. Check that the source includes the license and dated notices, all build scripts, runtime inputs, Cargo sources and QRCoder source. Run **Run Checks.cmd** and **Build Installer.cmd** from a clean extraction of the matching source archive. Avoid using any previous build cache for that test.
3. Test fresh setup, driver signing with and without the SDK, TAP download, native transfers, Safari sharing, Wi-Fi recovery and removal on supported Windows hardware. Verify the tray license menu and installed license files. Microsoft [does not permit bundling SignTool](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/installing-a-catalog-file-by-using-signtool).
4. Compare all assets with `SHA256SUMS.txt`. If you change or sign a binary after packaging, verify its contents and update the hashes before publishing.
5. Once the review is complete, attach **AirDows-Setup-x64.exe**, **AirDows-1.2.0-source.zip**, **AirDows-preview.png** and **SHA256SUMS.txt** to the same GitHub release. Use [RELEASE.md](../RELEASE.md) for the description. Verify public downloads and maintain equivalent access to the corresponding source for every distributed version.
