// SPDX-License-Identifier: GPL-2.0-only
use crate::firmware::{self,FetchOptions};
use std::{path::PathBuf,process::ExitCode};

pub fn cmd_fetch_firmware(args: &[String]) -> ExitCode {
    let mut devices = Vec::new();
    let mut dest: Option<PathBuf> = None;
    let mut cache_dir: Option<PathBuf> = None;
    let mut mirror_base: Option<String> = None;
    let mut dry_run = false;
    let mut as_json = false;
    let mut i = 0;
    while i < args.len() {
        match args[i].as_str() {
            "--device" | "-d" if i + 1 < args.len() => {
                devices.push(args[i + 1].clone());
                i += 2;
            }
            "--dest" | "-o" if i + 1 < args.len() => {
                dest = Some(PathBuf::from(&args[i + 1]));
                i += 2;
            }
            "--cache" if i + 1 < args.len() => {
                cache_dir = Some(PathBuf::from(&args[i + 1]));
                i += 2;
            }
            "--mirror" if i + 1 < args.len() => {
                mirror_base = Some(args[i + 1].clone());
                i += 2;
            }
            "--dry-run" => {
                dry_run = true;
                i += 1;
            }
            "--json" => {
                as_json = true;
                i += 1;
            }
            other => {
                eprintln!("fetch-firmware: unknown argument: {other}");
                return ExitCode::from(2);
            }
        }
    }
    let Some(dest) = dest else {
        eprintln!("Usage: airdows-engine cli fetch-firmware --device <VID:PID|InstanceId> --dest <dir> [--cache <dir>] [--mirror <url>] [--dry-run] [--json]");
        return ExitCode::from(2);
    };
    if devices.is_empty() {
        eprintln!("fetch-firmware: at least one --device is required");
        return ExitCode::from(2);
    }
    let opts = FetchOptions {
        cache_dir,
        mirror_base,
        dry_run,
    };
    match firmware::ensure_firmware(&devices, &dest, &opts) {
        Ok(report) => {
            if as_json {
                println!(
                    "{}",
                    serde_json::to_string(&report).unwrap_or_else(|_| "{}".into())
                );
            } else if report.entries.is_empty() {
                println!("firmware: embedded in radio daemon (0 external files needed)");
            } else {
                for entry in &report.entries {
                    println!("firmware [{}]: {}", entry.status, entry.name);
                }
            }
            ExitCode::SUCCESS
        }
        Err(e) => {
            eprintln!("fetch-firmware failed: {e}");
            ExitCode::FAILURE
        }
    }
}

