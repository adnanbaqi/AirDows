// SPDX-License-Identifier: GPL-2.0-only
// Modified by the AirDows project on 2026-12-25 for the Windows release.
use std::os::windows::{ffi::OsStrExt, fs::MetadataExt};
use std::{
    fs, io,
    io::Write,
    path::{Path, PathBuf},
};
use windows_sys::Win32::{
    Foundation::LocalFree,
    Security::Authorization::ConvertStringSecurityDescriptorToSecurityDescriptorW,
    Storage::FileSystem::*,
};
pub fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain([0]).collect()
}
pub fn check(p: &Path) -> io::Result<()> {
    match fs::symlink_metadata(p) {
        Ok(m) if m.file_attributes() & FILE_ATTRIBUTE_REPARSE_POINT != 0 => {
            Err(io::ErrorKind::PermissionDenied.into())
        }
        Err(e) if e.kind() != io::ErrorKind::NotFound => Err(e),
        _ => Ok(()),
    }
}
pub fn secure_dir(p: &Path) -> io::Result<()> {
    check(p)?;
    if !p.exists() {
        fs::create_dir_all(p)?;
    }
    check(p)?;
    let path: Vec<_> = p.as_os_str().encode_wide().chain([0]).collect();
    unsafe {
        let mut sd = std::ptr::null_mut();
        if ConvertStringSecurityDescriptorToSecurityDescriptorW(
            wide("D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)").as_ptr(),
            1,
            &mut sd,
            std::ptr::null_mut(),
        ) == 0
        {
            return Err(io::Error::last_os_error());
        }
        let result = windows_sys::Win32::Security::SetFileSecurityW(path.as_ptr(), 0x80000004, sd);
        let error = io::Error::last_os_error();
        LocalFree(sd);
        if result == 0 {
            return Err(error);
        }
    }
    Ok(())
}
pub fn atomic(p: &Path, data: &[u8]) -> io::Result<()> {
    let dir = p.parent().unwrap();
    check(dir)?;
    check(p)?;
    let tmp = dir.join(uuid::Uuid::new_v4().to_string());
    let mut f = fs::OpenOptions::new()
        .write(true)
        .create_new(true)
        .open(&tmp)?;
    let result = (|| {
        f.write_all(data)?;
        f.sync_all()?;
        drop(f);
        fs::rename(&tmp, p)
    })();
    if result.is_err() {
        let _ = fs::remove_file(tmp);
    }
    result
}
pub struct Scratch(pub PathBuf);
impl Scratch {
    #[cfg(test)]
    pub fn new() -> Self {
        let root = PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("../../target/test-tmp");
        let p = root.join(format!("selftest-{}", uuid::Uuid::new_v4()));
        fs::create_dir_all(&p).unwrap();
        Self(p)
    }

    #[cfg(not(test))]
    pub fn new() -> Self {
        let create = |root: &Path| -> io::Result<Self> {
            let path = root.join(format!("airdows-selftest-{}", uuid::Uuid::new_v4()));
            fs::create_dir(&path)?;
            Ok(Self(path))
        };
        create(&std::env::temp_dir())
            .or_else(|err| {
                let exe = std::env::current_exe()?;
                create(exe.parent().ok_or(err)?)
            })
            .or_else(|_| create(&std::env::current_dir()?))
            .expect("could not create a selftest scratch directory")
    }
}
impl Drop for Scratch {
    fn drop(&mut self) {
        let _ = fs::remove_dir_all(&self.0);
    }
}
pub fn reg(path: &str, key: &str) -> Option<String> {
    use windows_sys::Win32::System::Registry::*;
    unsafe {
        let mut buf = [0u16; 8192];
        let mut n = 16384;
        let mut kind = 0;
        if RegGetValueW(
            HKEY_LOCAL_MACHINE,
            wide(path).as_ptr(),
            wide(key).as_ptr(),
            RRF_RT_ANY,
            &mut kind,
            buf.as_mut_ptr().cast(),
            &mut n,
        ) != 0
        {
            return None;
        }
        match kind {
            REG_DWORD => Some(((buf[0] as u32) | ((buf[1] as u32) << 16)).to_string()),
            REG_SZ | REG_MULTI_SZ | REG_EXPAND_SZ => Some(
                String::from_utf16_lossy(&buf[..n as usize / 2])
                    .trim_end_matches('\0')
                    .replace('\0', " "),
            ),
            _ => None,
        }
    }
}
pub fn run(mut cmd: std::process::Command, secs: u64) -> io::Result<String> {
    use std::{io::Read, os::windows::process::CommandExt, process::Stdio, time::*};
    let mut child = cmd
        .creation_flags(0x08000000)
        .stdin(Stdio::null())
        .stdout(Stdio::piped())
        .stderr(Stdio::null())
        .spawn()?;
    let mut out = child.stdout.take().unwrap();
    let reader = std::thread::spawn(move || {
        let mut bytes = vec![];
        out.read_to_end(&mut bytes)
            .map(|_| String::from_utf8_lossy(&bytes).into_owned())
    });
    let start = Instant::now();
    loop {
        if let Some(status) = child.try_wait()? {
            return if status.success() {
                reader.join().unwrap()
            } else {
                Err(io::Error::other(status.to_string()))
            };
        }
        if start.elapsed() >= Duration::from_secs(secs) {
            let _ = child.kill();
            let _ = child.wait();
            return Err(io::ErrorKind::TimedOut.into());
        }
        std::thread::sleep(Duration::from_millis(50));
    }
}
