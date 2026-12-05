//! The refresh token's home: the macOS Keychain. Ported from the Tauri shell's `vault.rs`: the store sits behind a
//! trait so tests (and CI) never touch the real Keychain, and a value is checked before it reaches the store.
//!
//! Every call here blocks (the Keychain is a system service), so callers run them on the tokio bridge's blocking
//! pool, never on the UI thread.
use std::{
    fmt, fs, io,
    path::PathBuf,
    sync::{Arc, Mutex},
};

/// Same service name the Tauri shell used, so an existing item is found.
pub const SERVICE: &str = "me.notrelix.desktop";
const ACCOUNT: &str = "refresh-token";
/// A refresh token is an opaque string of a few hundred bytes; anything bigger is not one.
const MAX_TOKEN_BYTES: usize = 4096;

#[derive(Debug, PartialEq, Eq)]
pub enum VaultError {
    /// The value was refused before it reached the Keychain.
    Invalid(&'static str),
    /// The Keychain could not be reached or refused the call. Never carries the token.
    Unavailable(String),
}

impl fmt::Display for VaultError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::Invalid(why) => write!(f, "refused: {why}"),
            Self::Unavailable(why) => write!(f, "keychain unavailable: {why}"),
        }
    }
}

impl std::error::Error for VaultError {}

/// One secret slot. `get` is `Ok(None)` and `delete` is `Ok(())` when nothing is stored.
pub trait SecretStore: Send + Sync {
    fn get(&self) -> Result<Option<String>, VaultError>;
    fn set(&self, secret: &str) -> Result<(), VaultError>;
    fn delete(&self) -> Result<(), VaultError>;
}

/// The macOS Keychain item: a generic password under `service` and `account`.
pub struct KeyringStore {
    service: String,
    account: String,
}

impl KeyringStore {
    /// The app's own item.
    pub fn app() -> Self {
        Self::new(SERVICE, ACCOUNT)
    }

    pub fn new(service: &str, account: &str) -> Self {
        Self {
            service: service.to_owned(),
            account: account.to_owned(),
        }
    }

    fn entry(&self) -> Result<keyring::Entry, VaultError> {
        keyring::Entry::new(&self.service, &self.account).map_err(unavailable)
    }
}

fn unavailable(error: keyring::Error) -> VaultError {
    VaultError::Unavailable(error.to_string())
}

impl SecretStore for KeyringStore {
    fn get(&self) -> Result<Option<String>, VaultError> {
        match self.entry()?.get_password() {
            Ok(secret) => Ok(Some(secret)),
            Err(keyring::Error::NoEntry) => Ok(None),
            Err(error) => Err(unavailable(error)),
        }
    }

    fn set(&self, secret: &str) -> Result<(), VaultError> {
        self.entry()?.set_password(secret).map_err(unavailable)
    }

    fn delete(&self) -> Result<(), VaultError> {
        match self.entry()?.delete_credential() {
            Ok(()) | Err(keyring::Error::NoEntry) => Ok(()),
            Err(error) => Err(unavailable(error)),
        }
    }
}

/// An in-memory slot for tests and screenshots. It never touches the Keychain.
#[derive(Default, Clone)]
pub struct MemoryStore {
    slot: Arc<Mutex<Option<String>>>,
    broken: bool,
}

impl MemoryStore {
    /// A store whose every call fails, like a locked Keychain.
    pub fn locked() -> Self {
        Self {
            broken: true,
            ..Self::default()
        }
    }

    /// Puts a value in the slot, as an earlier run would have.
    pub fn set_for_test(&self, secret: &str) {
        if let Ok(mut slot) = self.slot.lock() {
            *slot = Some(secret.to_owned());
        }
    }

    /// What is stored right now, for assertions.
    pub fn peek(&self) -> Option<String> {
        self.slot.lock().ok().and_then(|slot| slot.clone())
    }

    fn slot(&self) -> Result<std::sync::MutexGuard<'_, Option<String>>, VaultError> {
        if self.broken {
            return Err(VaultError::Unavailable("locked".into()));
        }
        self.slot
            .lock()
            .map_err(|_| VaultError::Unavailable("poisoned".into()))
    }
}

impl SecretStore for MemoryStore {
    fn get(&self) -> Result<Option<String>, VaultError> {
        Ok(self.slot()?.clone())
    }
    fn set(&self, secret: &str) -> Result<(), VaultError> {
        *self.slot()? = Some(secret.to_owned());
        Ok(())
    }
    fn delete(&self) -> Result<(), VaultError> {
        *self.slot()? = None;
        Ok(())
    }
}

pub struct Vault(Box<dyn SecretStore>);

impl Vault {
    pub fn new(store: Box<dyn SecretStore>) -> Self {
        Self(store)
    }

    pub fn keychain() -> Self {
        Self::new(Box::new(KeyringStore::app()))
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
    if token.trim().is_empty() {
        return Err(VaultError::Invalid("the refresh token is empty"));
    }
    if token.len() > MAX_TOKEN_BYTES {
        return Err(VaultError::Invalid("the refresh token is too long"));
    }
    if token.chars().any(char::is_control) {
        return Err(VaultError::Invalid(
            "the refresh token holds control characters",
        ));
    }
    Ok(())
}

/// Tells a fresh install from a relaunch. The Keychain survives deleting the app, app support files do not, so
/// the marker lives in app support: when it is missing the vault is wiped before anything is read from it.
pub trait FirstLaunch: Send + Sync {
    fn is_first_launch(&self) -> bool;
    fn mark_launched(&self) -> io::Result<()>;
}

/// A marker file in the app support directory.
pub struct FileMarker(pub PathBuf);

impl FirstLaunch for FileMarker {
    fn is_first_launch(&self) -> bool {
        !self.0.exists()
    }

    fn mark_launched(&self) -> io::Result<()> {
        if let Some(dir) = self.0.parent() {
            fs::create_dir_all(dir)?;
        }
        fs::write(&self.0, b"1")
    }
}

/// For tests and screenshots: never a first launch.
pub struct AlwaysLaunched;

impl FirstLaunch for AlwaysLaunched {
    fn is_first_launch(&self) -> bool {
        false
    }
    fn mark_launched(&self) -> io::Result<()> {
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;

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
                matches!(vault.write(bad), Err(VaultError::Invalid(_))),
                "{bad:?}"
            );
        }
        assert_eq!(store.peek(), None);
    }

    #[test]
    fn accepts_a_token_of_exactly_the_maximum_length() {
        let (vault, _) = vault();
        assert!(vault.write(&"x".repeat(MAX_TOKEN_BYTES)).is_ok());
    }

    #[test]
    fn a_store_failure_is_reported_as_unavailable_and_never_echoes_the_token() {
        let vault = Vault::new(Box::new(MemoryStore::locked()));
        let error = vault.write("secret-token").unwrap_err();
        assert!(matches!(error, VaultError::Unavailable(_)));
        assert!(!format!("{error} {error:?}").contains("secret-token"));
        assert!(matches!(vault.read(), Err(VaultError::Unavailable(_))));
    }

    #[test]
    fn the_keychain_service_is_the_app_identifier() {
        assert_eq!(SERVICE, "me.notrelix.desktop");
    }

    /// Run by hand: `cargo test -p nx-api -- --ignored keychain`. It uses its own service name, never the app's item.
    #[test]
    #[ignore = "touches the real macOS Keychain"]
    fn keychain_round_trip() {
        let account = format!("test-{}", uuid::Uuid::new_v4());
        let vault = Vault::new(Box::new(KeyringStore::new(
            "me.notrelix.desktop.test",
            &account,
        )));
        assert_eq!(vault.read(), Ok(None));
        vault.write("refresh-1").unwrap();
        vault.write("refresh-2").unwrap();
        assert_eq!(vault.read(), Ok(Some("refresh-2".into())));
        vault.clear().unwrap();
        vault.clear().unwrap();
        assert_eq!(vault.read(), Ok(None));
    }

    #[test]
    fn the_file_marker_is_first_launch_once() {
        let dir = std::env::temp_dir().join(format!("nx-marker-{}", uuid::Uuid::new_v4()));
        let marker = FileMarker(dir.join("launched"));
        assert!(marker.is_first_launch());
        marker.mark_launched().unwrap();
        assert!(!marker.is_first_launch());
        let _ = fs::remove_dir_all(dir);
    }
}
