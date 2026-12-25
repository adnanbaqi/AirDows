// SPDX-License-Identifier: GPL-2.0-only
fn main() {
    println!("cargo:rerun-if-env-changed=AIRDOWS_MINGW_LIB");
    if let Ok(path) = std::env::var("AIRDOWS_MINGW_LIB") {
        println!("cargo:rustc-link-search=native={path}");
    }
}
