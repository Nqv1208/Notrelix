fn main() {
    println!("cargo:rerun-if-env-changed=NOTRELIX_BUILD_SHA");
    // Declaring the app commands makes them permission-gated: a window can call only what its capability lists.
    tauri_build::try_build(tauri_build::Attributes::new().app_manifest(
        tauri_build::AppManifest::new().commands(&[
            "app_info",
            "vault_read",
            "vault_write",
            "vault_clear",
            "open_external",
        ]),
    ))
    .expect("failed to run tauri-build");
}
