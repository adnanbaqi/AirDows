// SPDX-License-Identifier: GPL-2.0-only
use crate::{storage::wide, tap_net::string, wlan::value};
use std::{
    collections::BTreeMap,
    ptr::{null, null_mut},
};
use uuid::Uuid;
use windows_sys::Win32::{
    Foundation::{CloseHandle, LocalFree, HANDLE},
    Security::{Authorization::ConvertSidToStringSidW, GetTokenInformation, TokenUser, TOKEN_USER},
    System::Registry::*,
};
pub fn is_enterprise_profile(xml: &str) -> bool {
    value(xml, "useOneX").is_some_and(|v| v.trim().eq_ignore_ascii_case("true"))
}
#[repr(C)]
struct Session {
    id: u32,
    name: *const u16,
    state: i32,
}
#[link(name = "wtsapi32")]
extern "system" {
    fn WTSEnumerateSessionsW(
        server: usize,
        reserved: u32,
        version: u32,
        list: *mut *mut Session,
        count: *mut u32,
    ) -> i32;
    fn WTSQueryUserToken(id: u32, token: *mut HANDLE) -> i32;
    fn WTSFreeMemory(p: *mut Session);
}
#[link(name = "advapi32")]
extern "system" {
    fn ImpersonateLoggedOnUser(h: HANDLE) -> i32;
    fn RevertToSelf() -> i32;
}
struct Impersonation;
impl Drop for Impersonation {
    fn drop(&mut self) {
        if unsafe { RevertToSelf() } == 0 {
            std::process::abort()
        }
    }
}
type Values = BTreeMap<Vec<u16>, (u32, Vec<u8>)>;
trait Store {
    fn read(&self, id: Uuid) -> Option<Values>;
    fn write_empty(&mut self, id: Uuid, v: &Values) -> bool;
    fn delete(&mut self, id: Uuid) -> bool;
}
fn move_key(s: &mut dyn Store, from: Uuid, to: Uuid) -> bool {
    let Some(data) = s.read(from) else {
        return false;
    };
    from != to
        && !data.is_empty()
        && s.write_empty(to, &data)
        && s.read(to).as_ref() == Some(&data)
        && s.read(from).as_ref() == Some(&data)
        && s.delete(from)
}
struct Key(HKEY);
impl Drop for Key {
    fn drop(&mut self) {
        unsafe {
            RegCloseKey(self.0);
        }
    }
}
fn open(root: HKEY, name: &str, access: u32) -> Option<Key> {
    let mut h = null_mut();
    if unsafe { RegOpenKeyExW(root, wide(name).as_ptr(), 0, access, &mut h) } == 0 {
        Some(Key(h))
    } else {
        None
    }
}
impl Store for Key {
    fn read(&self, id: Uuid) -> Option<Values> {
        let k = open(self.0, &id.braced().to_string(), KEY_READ)?;
        let mut out = Values::new();
        for i in 0.. {
            let mut n = 16384;
            let mut name = vec![0u16; n as usize];
            let mut kind = 0;
            let mut len = 0;
            unsafe {
                match RegEnumValueW(
                    k.0,
                    i,
                    name.as_mut_ptr(),
                    &mut n,
                    null(),
                    &mut kind,
                    null_mut(),
                    &mut len,
                ) {
                    259 => return Some(out),
                    0 => {}
                    _ => return None,
                }
                if len > 16 * 1024 * 1024 {
                    return None;
                }
                name.truncate(n as usize);
                name.push(0);
                let mut data = vec![0; len as usize];
                if RegQueryValueExW(
                    k.0,
                    name.as_ptr(),
                    null(),
                    &mut kind,
                    data.as_mut_ptr(),
                    &mut len,
                ) != 0
                {
                    return None;
                }
                data.truncate(len as usize);
                out.insert(name, (kind, data));
            }
        }
        None
    }
    fn write_empty(&mut self, id: Uuid, v: &Values) -> bool {
        unsafe {
            let mut h = null_mut();
            let mut disposition = 0;
            if RegCreateKeyExW(
                self.0,
                wide(&id.braced().to_string()).as_ptr(),
                0,
                null(),
                0,
                KEY_READ | KEY_WRITE,
                null(),
                &mut h,
                &mut disposition,
            ) != 0
            {
                return false;
            }
            let k = Key(h);
            if disposition != REG_CREATED_NEW_KEY && !self.read(id).is_some_and(|d| d.is_empty()) {
                return false;
            }
            v.iter().all(|(name, (t, b))| {
                RegSetValueExW(k.0, name.as_ptr(), 0, *t, b.as_ptr(), b.len() as u32) == 0
            })
        }
    }
    fn delete(&mut self, id: Uuid) -> bool {
        unsafe { RegDeleteKeyW(self.0, wide(&id.braced().to_string()).as_ptr()) == 0 }
    }
}
unsafe fn migrate(token: HANDLE, from: Uuid, to: Uuid) -> bool {
    let mut buf = [0u64; 128];
    if GetTokenInformation(token, TokenUser, buf.as_mut_ptr().cast(), 1024, &mut 0) == 0 {
        return false;
    }
    let mut p = null_mut();
    if ConvertSidToStringSidW((*buf.as_ptr().cast::<TOKEN_USER>()).User.Sid, &mut p) == 0 {
        return false;
    }
    let sid = string(p);
    LocalFree(p.cast());
    // HKU is user writable. Never follow keys there with SYSTEM privileges.
    if ImpersonateLoggedOnUser(token) == 0 {
        return false;
    }
    let _guard = Impersonation;
    open(
        HKEY_USERS,
        &format!(r"{sid}\Software\Microsoft\Wlansvc\UserData\Profiles"),
        KEY_READ | KEY_WRITE,
    )
    .is_some_and(|mut k| move_key(&mut k, from, to))
}
pub fn move_user_data(from: Uuid, to: Uuid) -> usize {
    unsafe {
        let mut p = null_mut();
        let mut n = 0;
        let mut moved = 0;
        if WTSEnumerateSessionsW(0, 0, 1, &mut p, &mut n) == 0 {
            return 0;
        }
        for i in 0..n {
            let mut token = null_mut();
            if WTSQueryUserToken((*p.add(i as usize)).id, &mut token) != 0 {
                moved += migrate(token, from, to) as usize;
                CloseHandle(token);
            }
        }
        WTSFreeMemory(p);
        moved
    }
}
#[cfg_attr(test, test)]
pub fn selftest() {
    assert!(is_enterprise_profile("<x:useOneX> TRUE </x:useOneX>"));
    assert!(!is_enterprise_profile("not xml"));
    assert!(!is_enterprise_profile("<useOneX>false</useOneX>"));
    struct Mock(BTreeMap<Uuid, Values>, bool);
    impl Store for Mock {
        fn read(&self, id: Uuid) -> Option<Values> {
            self.0.get(&id).cloned()
        }
        fn write_empty(&mut self, id: Uuid, v: &Values) -> bool {
            if self.0.contains_key(&id) {
                return false;
            }
            self.0
                .insert(id, if self.1 { Values::new() } else { v.clone() });
            true
        }
        fn delete(&mut self, id: Uuid) -> bool {
            self.0.remove(&id).is_some()
        }
    }
    let [a, b, c, d] = std::array::from_fn(|_| Uuid::new_v4());
    let val = |v| Values::from([(wide("MSMUserData"), (REG_BINARY, v))]);
    let mut s = Mock(
        BTreeMap::from([(a, val(vec![1, 2, 3])), (c, val(vec![9]))]),
        false,
    );
    assert!(move_key(&mut s, a, b));
    assert!(!move_key(&mut s, a, b));
    assert!(!move_key(&mut s, b, c));
    assert_eq!(s.read(c), Some(val(vec![9])));
    s.1 = true;
    assert!(!move_key(&mut s, b, d));
    assert_eq!(s.read(b), Some(val(vec![1, 2, 3])));
}
