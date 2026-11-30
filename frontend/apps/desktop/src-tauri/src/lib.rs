use serde::Serialize;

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
        .invoke_handler(tauri::generate_handler![app_info])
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
