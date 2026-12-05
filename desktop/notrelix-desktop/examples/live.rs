//! The whole app, real windows and real system-wide shortcuts, signed in from a token kept in a file instead of the
//! Keychain: `NOTRELIX_VAULT_FILE=<path> live`. Used to press the system-wide shortcut while another app is in front.
use nx_api::vault::{SecretStore, Vault, VaultError};
use std::path::PathBuf;

struct FileStore(PathBuf);

impl SecretStore for FileStore {
    fn get(&self) -> Result<Option<String>, VaultError> {
        Ok(std::fs::read_to_string(&self.0).ok())
    }
    fn set(&self, secret: &str) -> Result<(), VaultError> {
        std::fs::write(&self.0, secret).map_err(|e| VaultError::Unavailable(e.to_string()))
    }
    fn delete(&self) -> Result<(), VaultError> {
        let _ = std::fs::remove_file(&self.0);
        Ok(())
    }
}

fn main() {
    let path = std::env::var("NOTRELIX_VAULT_FILE").expect("NOTRELIX_VAULT_FILE");
    notrelix_desktop::run_with(Vault::new(Box::new(FileStore(PathBuf::from(path)))));
}
