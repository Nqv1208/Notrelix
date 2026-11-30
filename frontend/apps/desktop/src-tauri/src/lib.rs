mod deep_link;
mod external;
mod vault;

use serde::Serialize;
use tauri_plugin_deep_link::DeepLinkExt;

#[derive(Debug, PartialEq, Eq, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct AppInfo {
    pub version: String,
    pub build_sha: String,
}

fn build_info(version: &str, build_sha: Option<&str>) -> AppInfo {
    AppInfo {
        version: version.to_owned(),
        build_sha: build_sha.unwrap_or("dev").to_owned(),
    }
}

#[tauri::command]
fn app_info(app: tauri::AppHandle) -> AppInfo {
    build_info(
        &app.package_info().version.to_string(),
        option_env!("NOTRELIX_BUILD_SHA"),
    )
}

pub fn run() {
    tauri::Builder::default()
        // First on purpose: a second launch must be caught before any other plugin starts. It forwards a
        // `notrelix://` argument through the deep-link plugin and brings the running window forward.
        .plugin(tauri_plugin_single_instance::init(|app, _argv, _cwd| {
            deep_link::focus_main_window(app);
        }))
        .plugin(tauri_plugin_deep_link::init())
        .plugin(tauri_plugin_window_state::Builder::default().build())
        // Registered for the Rust side only: the capability does not expose its commands to the page.
        .plugin(tauri_plugin_opener::init())
        .manage(vault::Vault::keychain())
        .setup(|app| {
            let handle = app.handle().clone();
            app.deep_link().on_open_url(move |event| {
                for url in event.urls() {
                    deep_link::forward(&handle, url.as_str());
                }
            });
            // The bundle registers the scheme on macOS; Windows and Linux need it at runtime in dev builds.
            #[cfg(all(debug_assertions, any(windows, target_os = "linux")))]
            app.deep_link().register_all()?;
            Ok(())
        })
        .invoke_handler(tauri::generate_handler![
            app_info,
            vault::vault_read,
            vault::vault_write,
            vault::vault_clear,
            external::open_external
        ])
        .run(tauri::generate_context!())
        .expect("error while running the Notrelix desktop app");
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn build_sha_defaults_to_dev() {
        let info = build_info("0.1.0", None);
        assert_eq!(info.version, "0.1.0");
        assert_eq!(info.build_sha, "dev");
    }

    #[test]
    fn build_sha_uses_the_compile_time_value() {
        assert_eq!(build_info("0.1.0", Some("abc1234")).build_sha, "abc1234");
    }

    #[test]
    fn serializes_with_camel_case_keys() {
        let json = serde_json::to_string(&build_info("0.1.0", Some("abc"))).unwrap();
        assert_eq!(json, r#"{"version":"0.1.0","buildSha":"abc"}"#);
    }
}
