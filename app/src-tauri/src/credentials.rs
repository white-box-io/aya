// Keys the user pastes, kept in Windows Credential Manager. The page can save, delete and check a key
// but never read one back; pc-control and the voice program read them by name (Secrets.cs).

use std::ptr::{null, null_mut};

use windows_sys::Win32::Security::Credentials::{
    CredDeleteW, CredFree, CredReadW, CredWriteW, CREDENTIALW, CRED_PERSIST_LOCAL_MACHINE, CRED_TYPE_GENERIC,
};

const LONGEST_KEY: usize = 1000;

fn wide(text: &str) -> Vec<u16> {
    text.encode_utf16().chain(Some(0)).collect()
}

// Only Aya's own entries can be touched from the settings window.
pub fn is_allowed(name: &str) -> bool {
    ["Aya/voice/", "Aya/api/"].iter().any(|prefix| {
        name.strip_prefix(prefix).is_some_and(|id| {
            !id.is_empty() && id.len() <= 40 && id.chars().all(|letter| letter.is_ascii_alphanumeric() || letter == '-')
        })
    })
}

pub fn write(name: &str, key: &str) -> Result<(), String> {
    let key = key.trim();
    if key.is_empty() || key.len() > LONGEST_KEY {
        return Err("Paste the key first.".into());
    }
    let mut target = wide(name);
    let mut user = wide("aya");
    let mut blob: Vec<u8> = key.encode_utf16().flat_map(u16::to_le_bytes).collect();
    let mut credential: CREDENTIALW = unsafe { std::mem::zeroed() };
    credential.Type = CRED_TYPE_GENERIC;
    credential.TargetName = target.as_mut_ptr();
    credential.UserName = user.as_mut_ptr();
    credential.CredentialBlob = blob.as_mut_ptr();
    credential.CredentialBlobSize = blob.len() as u32;
    credential.Persist = CRED_PERSIST_LOCAL_MACHINE;
    if unsafe { CredWriteW(&credential, 0) } == 0 {
        return Err("Windows could not save the key.".into());
    }
    Ok(())
}

pub fn read(name: &str) -> Option<String> {
    let target = wide(name);
    let mut found: *mut CREDENTIALW = null_mut();
    unsafe {
        if CredReadW(target.as_ptr(), CRED_TYPE_GENERIC, 0, &mut found) == 0 {
            return None;
        }
        let credential = &*found;
        let bytes = if credential.CredentialBlob.is_null() {
            &[]
        } else {
            std::slice::from_raw_parts(credential.CredentialBlob, credential.CredentialBlobSize as usize)
        };
        let letters: Vec<u16> = bytes.chunks_exact(2).map(|pair| u16::from_le_bytes([pair[0], pair[1]])).collect();
        CredFree(found as *const _);
        String::from_utf16(&letters).ok()
    }
}

pub fn delete(name: &str) {
    let target = wide(name);
    unsafe { CredDeleteW(target.as_ptr(), CRED_TYPE_GENERIC, 0) };
}

pub fn random_key() -> Result<String, String> {
    use windows_sys::Win32::Security::Cryptography::{BCryptGenRandom, BCRYPT_USE_SYSTEM_PREFERRED_RNG};
    let mut bytes = [0u8; 24];
    let status = unsafe { BCryptGenRandom(null::<core::ffi::c_void>() as _, bytes.as_mut_ptr(), bytes.len() as u32, BCRYPT_USE_SYSTEM_PREFERRED_RNG) };
    if status != 0 {
        return Err("Windows could not make a key.".into());
    }
    Ok(format!("aya_{}", bytes.iter().map(|byte| format!("{byte:02x}")).collect::<String>()))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn keys_are_saved_read_and_deleted() {
        let name = "Aya/voice/rust-test";
        write(name, " secret ").unwrap();
        assert_eq!(read(name).as_deref(), Some("secret"));
        delete(name);
        assert_eq!(read(name), None);
    }

    #[test]
    fn only_ayas_entries_are_allowed() {
        assert!(is_allowed("Aya/api/a1-b2"));
        assert!(!is_allowed("Aya/mcp"));
        assert!(!is_allowed("git:https://github.com"));
        assert!(!is_allowed("Aya/voice/../x"));
    }
}
