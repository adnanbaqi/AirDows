// SPDX-License-Identifier: GPL-2.0-only
// Modified by the AirDows project on 2026-12-25 for the Windows release.
mod firmware;
mod download;
use std::process::ExitCode;

fn main() -> ExitCode {
    let mut args = std::env::args().skip(1);
    match args.next().as_deref() {
        Some("airdrop") => airdows_airdrop::cli::run_from_args(args.collect()),
        Some("service") => airdows_service::run_from_args(args.collect()),
        Some("cli") if args.next().as_deref() == Some("fetch-firmware") =>
            download::cmd_fetch_firmware(&args.collect::<Vec<_>>()),
        Some("--list") => {
            println!("airdrop\nservice\ncli fetch-firmware");
            ExitCode::SUCCESS
        }
        _ => {
            eprintln!("Usage: airdows-engine <airdrop | service | cli fetch-firmware> [arguments]");
            ExitCode::from(2)
        }
    }
}
