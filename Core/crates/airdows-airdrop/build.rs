// SPDX-License-Identifier: GPL-2.0-only
// Modified by the AirDows project on 2026-12-25 for the Windows release.
// Bluetooth activation uses COM both directly and through windows-core.
// Resolve those imports only if the beacon is actually started.
fn main() {
    if std::env::var("CARGO_CFG_TARGET_ENV").as_deref() == Ok("msvc") {
        println!("cargo:rustc-link-arg-bin=airdows-airdrop=/DELAYLOAD:ole32.dll");
        println!("cargo:rustc-link-arg-bin=airdows-airdrop=delayimp.lib");
    }
}
