//! The refresh token's home: the OS keychain (macOS Keychain, Windows Credential Manager, Secret Service).
//! The page never sees the keychain, only three typed commands; the store sits behind a trait so tests never touch it.

use serde::Serialize;

pub const SERVICE: &str = "me.notrelix.desktop";
const ACCOUNT: &str = "refresh-token";
/// A refresh token is an opaque string of a few hundred bytes; anything bigger is not one.
const MAX_TOKEN_BYTES: usize = 4096;

#[derive(Debug, PartialEq, Eq, Serialize)]
#[serde(rename_all = "camelCase", tag = "kind")]
pub enum VaultError {
    /// The value was refused before it reached the keychain.
    Invalid { message: String },
    /// The keychain could not be reached or refused the call. Never carries the token.
    Unavailable { message: String },
}

/// One secret slot. `get` is `Ok(None)` and `delete` is `Ok(())` when nothing is stored.
pub trait SecretStore: Send + Sync {
    fn get(&self) -> Result<Option<String>, VaultError>;
    fn set(&self, secret: &str) -> Result<(), VaultError>;
    fn delete(&self) -> Result<(), VaultError>;
}

pub struct KeyringStore;

impl KeyringStore {
    fn entry() -> Result<keyring::Entry, VaultError> {
        keyring::Entry::new(SERVICE, ACCOUNT).map_err(unavailable)
    }
}

fn unavailable(error: keyring::Error) -> VaultError {
    VaultError::Unavailable {
        message: error.to_string(),
    }
}

impl SecretStore for KeyringStore {
    fn get(&self) -> Result<Option<String>, VaultError> {
        match Self::entry()?.get_password() {
            Ok(secret) => Ok(Some(secret)),
            Err(keyring::Error::NoEntry) => Ok(None),
            Err(error) => Err(unavailable(error)),
        }
    }

    fn set(&self, secret: &str) -> Result<(), VaultError> {
        Self::entry()?.set_password(secret).map_err(unavailable)
    }

    fn delete(&self) -> Result<(), VaultError> {
        match Self::entry()?.delete_credential() {
            Ok(()) | Err(keyring::Error::NoEntry) => Ok(()),
            Err(error) => Err(unavailable(error)),
        }
    }
}

pub struct Vault(Box<dyn SecretStore>);

impl Vault {
    pub fn new(store: Box<dyn SecretStore>) -> Self {
        Self(store)
    }

    pub fn keychain() -> Self {
        Self::new(Box::new(KeyringStore))
    }

    pub fn read(&self) -> Result<Option<String>, VaultError> {
        self.0.get()
    }

    pub fn write(&self, token: &str) -> Result<(), VaultError> {
        validate_token(token)?;
        self.0.set(token)
    }

    pub fn clear(&self) -> Result<(), VaultError> {
        self.0.delete()
    }
}

fn validate_token(token: &str) -> Result<(), VaultError> {
    let invalid = |message: &str| VaultError::Invalid {
        message: message.to_owned(),
    };
    if token.trim().is_empty() {
        return Err(invalid("The refresh token is empty."));
    }
    if token.len() > MAX_TOKEN_BYTES {
        return Err(invalid("The refresh token is too long."));
    }
    if token.chars().any(char::is_control) {
        return Err(invalid("The refresh token holds control characters."));
    }
    Ok(())
}

#[tauri::command]
pub fn vault_read(vault: tauri::State<'_, Vault>) -> Result<Option<String>, VaultError> {
    vault.read()
}

#[tauri::command]
pub fn vault_write(
    vault: tauri::State<'_, Vault>,
    refresh_token: String,
) -> Result<(), VaultError> {
    vault.write(&refresh_token)
}

#[tauri::command]
pub fn vault_clear(vault: tauri::State<'_, Vault>) -> Result<(), VaultError> {
    vault.clear()
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::{Arc, Mutex};

    #[derive(Default, Clone)]
    struct MemoryStore {
        slot: Arc<Mutex<Option<String>>>,
        broken: bool,
    }

    impl SecretStore for MemoryStore {
        fn get(&self) -> Result<Option<String>, VaultError> {
            if self.broken {
                return Err(VaultError::Unavailable {
                    message: "locked".into(),
                });
            }
            Ok(self.slot.lock().unwrap().clone())
        }
        fn set(&self, secret: &str) -> Result<(), VaultError> {
            if self.broken {
                return Err(VaultError::Unavailable {
                    message: "locked".into(),
                });
            }
            *self.slot.lock().unwrap() = Some(secret.to_owned());
            Ok(())
        }
        fn delete(&self) -> Result<(), VaultError> {
            *self.slot.lock().unwrap() = None;
            Ok(())
        }
    }

    fn vault() -> (Vault, MemoryStore) {
        let store = MemoryStore::default();
        (Vault::new(Box::new(store.clone())), store)
    }

    #[test]
    fn reads_nothing_before_a_write() {
        assert_eq!(vault().0.read(), Ok(None));
    }

    #[test]
    fn writes_then_reads_back_the_token() {
        let (vault, _) = vault();
        vault.write("refresh-1").unwrap();
        assert_eq!(vault.read(), Ok(Some("refresh-1".into())));
    }

    #[test]
    fn a_second_write_replaces_the_first() {
        let (vault, _) = vault();
        vault.write("refresh-1").unwrap();
        vault.write("refresh-2").unwrap();
        assert_eq!(vault.read(), Ok(Some("refresh-2".into())));
    }

    #[test]
    fn clear_empties_the_slot_and_is_safe_when_already_empty() {
        let (vault, _) = vault();
        vault.write("refresh-1").unwrap();
        vault.clear().unwrap();
        vault.clear().unwrap();
        assert_eq!(vault.read(), Ok(None));
    }

    #[test]
    fn refuses_empty_oversized_and_control_character_tokens_without_storing_them() {
        let (vault, store) = vault();
        for bad in [
            "",
            "   ",
            "a\nb",
            "a\u{0}b",
            &"x".repeat(MAX_TOKEN_BYTES + 1),
        ] {
            assert!(
                matches!(vault.write(bad), Err(VaultError::Invalid { .. })),
                "{bad:?}"
            );
        }
        assert_eq!(*store.slot.lock().unwrap(), None);
    }

    #[test]
    fn accepts_a_token_of_exactly_the_maximum_length() {
        let (vault, _) = vault();
        assert!(vault.write(&"x".repeat(MAX_TOKEN_BYTES)).is_ok());
    }

    #[test]
    fn a_store_failure_is_reported_as_unavailable_and_never_echoes_the_token() {
        let vault = Vault::new(Box::new(MemoryStore {
            broken: true,
            ..Default::default()
        }));
        let error = vault.write("secret-token").unwrap_err();
        assert!(matches!(error, VaultError::Unavailable { .. }));
        assert!(!serde_json::to_string(&error)
            .unwrap()
            .contains("secret-token"));
        assert!(matches!(vault.read(), Err(VaultError::Unavailable { .. })));
    }

    #[test]
    fn errors_serialize_with_a_kind_tag() {
        let json = serde_json::to_string(&VaultError::Invalid {
            message: "m".into(),
        })
        .unwrap();
        assert_eq!(json, r#"{"kind":"invalid","message":"m"}"#);
    }

    #[test]
    fn the_keychain_service_is_the_app_identifier() {
        assert_eq!(SERVICE, "me.notrelix.desktop");
    }
}
