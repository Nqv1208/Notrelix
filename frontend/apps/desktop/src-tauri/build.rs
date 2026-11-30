fn main() {
    println!("cargo:rerun-if-env-changed=NOTRELIX_BUILD_SHA");
    tauri_build::build()
}
