//! Developer commands for the desktop workspace: `cargo xtask <command>`.
use anyhow::{Context, Result, bail};
use std::{fs, path::PathBuf};

fn repo_root() -> PathBuf {
    PathBuf::from(env!("CARGO_MANIFEST_DIR"))
        .join("../..")
        .canonicalize()
        .expect("repo root")
}

/// progenitor rejects `multipart/form-data` request bodies ("unexpected content type"). Those operations
/// (file uploads) are left out of the generated client; nx-api writes them by hand. Returns the operation ids.
fn drop_multipart_operations(doc: &mut serde_json::Value) -> Vec<String> {
    let mut skipped = Vec::new();
    let Some(paths) = doc.get_mut("paths").and_then(|p| p.as_object_mut()) else {
        return skipped;
    };
    for item in paths.values_mut() {
        let Some(item) = item.as_object_mut() else {
            continue;
        };
        item.retain(|_, op| {
            let multipart = op
                .pointer("/requestBody/content/multipart~1form-data")
                .is_some();
            if multipart {
                skipped.push(op["operationId"].as_str().unwrap_or("?").to_owned());
            }
            !multipart
        });
    }
    paths.retain(|_, item| {
        item.as_object()
            .is_some_and(|o| o.keys().any(|k| k != "parameters"))
    });
    skipped
}

/// progenitor asserts one response type per operation ("response_types.len() <= 1"), counted across the error
/// responses too. A documented error response would also come back as `Error::ErrorResponse` with its body
/// dropped, so every 4xx, 5xx and `default` response is removed: a non-2xx answer then surfaces as
/// `Error::UnexpectedResponse` with the body intact, and nx-api parses the problem document in one place. A success
/// response with several media types (user avatar: png, jpeg, webp) keeps the first.
fn simplify_responses(doc: &mut serde_json::Value) {
    let Some(paths) = doc.get_mut("paths").and_then(|p| p.as_object_mut()) else {
        return;
    };
    for item in paths.values_mut().filter_map(|i| i.as_object_mut()) {
        for op in item.values_mut().filter_map(|o| o.as_object_mut()) {
            let Some(responses) = op.get_mut("responses").and_then(|r| r.as_object_mut()) else {
                continue;
            };
            responses.retain(|code, _| !(code.starts_with(['4', '5']) || code == "default"));
            for (code, response) in responses.iter_mut() {
                let Some(response) = response.as_object_mut() else {
                    continue;
                };
                if !code.starts_with('2') {
                    response.remove("content");
                } else if let Some(content) =
                    response.get_mut("content").and_then(|c| c.as_object_mut())
                {
                    while content.len() > 1 {
                        let Some(last) = content.keys().next_back().cloned() else {
                            break;
                        };
                        content.remove(&last);
                    }
                }
            }
        }
    }
}

fn generate_client() -> Result<String> {
    let spec_path = repo_root().join("backend/contracts/openapi/notrelix.v1.json");
    let mut doc: serde_json::Value = serde_json::from_slice(
        &fs::read(&spec_path).with_context(|| spec_path.display().to_string())?,
    )
    .context("parse OpenAPI document")?;
    simplify_responses(&mut doc);
    let skipped = drop_multipart_operations(&mut doc);
    eprintln!("skipped (multipart/form-data, hand-written in nx-api): {skipped:?}");
    let spec: openapiv3::OpenAPI =
        serde_json::from_value(doc).context("read OpenAPI 3.0 document")?;
    let mut settings = progenitor::GenerationSettings::default();
    settings.with_interface(progenitor::InterfaceStyle::Builder);
    // The session rides in the client: nx-api implements `ClientHooks<Session>` to attach the bearer token and to
    // refresh and replay once on a 401, so every generated call is authenticated the same way.
    settings.with_inner_type(
        "crate::session::Session"
            .parse::<proc_macro2::TokenStream>()
            .map_err(|e| anyhow::anyhow!("inner type: {e}"))?,
    );
    settings.with_hooks(progenitor::HooksMode::Expected);
    let generator = progenitor::Generator::build(&settings, &spec).context("progenitor build")?;
    let tokens = generator.generate_sdk().into_stream();
    let file: syn::File = syn::parse2(tokens).context("parse generated tokens")?;
    Ok(prettyplease::unparse(&file))
}

/// `Info.plist` of the dev bundle. The only thing the app needs from a bundle today is the `notrelix://` scheme:
/// macOS hands a link to the app that registered it, and only a bundle can register.
const DEV_INFO_PLIST: &str = r#"<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleIdentifier</key><string>me.notrelix.desktop</string>
    <key>CFBundleName</key><string>Notrelix</string>
    <key>CFBundleDisplayName</key><string>Notrelix</string>
    <key>CFBundleExecutable</key><string>notrelix-desktop</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleShortVersionString</key><string>0.0.0</string>
    <key>CFBundleVersion</key><string>0</string>
    <key>LSMinimumSystemVersion</key><string>13.0</string>
    <key>NSHighResolutionCapable</key><true/>
    <key>CFBundleURLTypes</key>
    <array>
        <dict>
            <key>CFBundleURLName</key><string>me.notrelix.desktop</string>
            <key>CFBundleURLSchemes</key>
            <array><string>notrelix</string></array>
        </dict>
    </array>
</dict>
</plist>
"#;

/// Builds the app, wraps it in `target/bundle/Notrelix.app` with the URL scheme, signs it ad hoc and registers it
/// with LaunchServices, so `open notrelix://auth/callback?...` reaches it. Signing for distribution is a later phase.
fn bundle(release: bool) -> Result<PathBuf> {
    let desktop = repo_root().join("desktop");
    let mut build =
        std::process::Command::new(std::env::var("CARGO").unwrap_or_else(|_| "cargo".into()));
    build.args([
        "build",
        "--locked",
        "-p",
        "notrelix-desktop",
        "--bin",
        "notrelix-desktop",
    ]);
    if release {
        build.arg("--release");
    }
    if !build
        .current_dir(&desktop)
        .status()
        .context("cargo build")?
        .success()
    {
        bail!("the build failed");
    }
    let binary = desktop
        .join("target")
        .join(if release { "release" } else { "debug" })
        .join("notrelix-desktop");
    let app = desktop.join("target/bundle/Notrelix.app");
    let macos = app.join("Contents/MacOS");
    fs::create_dir_all(&macos)?;
    fs::write(app.join("Contents/Info.plist"), DEV_INFO_PLIST)?;
    fs::copy(&binary, macos.join("notrelix-desktop"))
        .with_context(|| binary.display().to_string())?;
    let sign = std::process::Command::new("codesign")
        .args(["--force", "--sign", "-"])
        .arg(&app)
        .status()
        .context("codesign")?;
    if !sign.success() {
        bail!("codesign failed");
    }
    let lsregister = "/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister";
    let registered = std::process::Command::new(lsregister)
        .arg("-f")
        .arg(&app)
        .status();
    if !registered.is_ok_and(|s| s.success()) {
        bail!("lsregister failed: the notrelix:// scheme is not registered");
    }
    Ok(app)
}

fn main() -> Result<()> {
    match std::env::args().nth(1).as_deref() {
        Some("openapi") => {
            let target = repo_root().join("desktop/nx-api/src/generated/client.rs");
            let next = generate_client()?;
            if std::env::args().any(|a| a == "--check") {
                if fs::read_to_string(&target).unwrap_or_default() != next {
                    bail!(
                        "{} is out of date. Run: cargo xtask openapi",
                        target.display()
                    );
                }
                println!("openapi client is up to date");
            } else {
                fs::create_dir_all(target.parent().expect("parent"))?;
                fs::write(&target, next)?;
                println!("wrote {}", target.display());
            }
            Ok(())
        }
        Some("shots") => {
            // The example needs gpui-kit's `test-support` (a dev-dependency), hence `--example`.
            let out = std::env::args()
                .nth(2)
                .unwrap_or_else(|| "target/shots".into());
            let status = std::process::Command::new(
                std::env::var("CARGO").unwrap_or_else(|_| "cargo".into()),
            )
            .args([
                "run",
                "--quiet",
                "-p",
                "notrelix-desktop",
                "--example",
                "shots",
                "--",
                &out,
            ])
            .current_dir(repo_root().join("desktop"))
            .status()
            .context("run the shots example")?;
            if !status.success() {
                bail!("shots failed: {status}");
            }
            Ok(())
        }
        Some("bundle") => {
            let app = bundle(std::env::args().any(|a| a == "--release"))?;
            println!("{}", app.display());
            println!(
                "registered the notrelix:// scheme; try: open 'notrelix://auth/callback?error=identity.oauth.denied'"
            );
            Ok(())
        }
        other => bail!(
            "unknown command {other:?}; expected: openapi [--check] | shots [out_dir] | bundle [--release]"
        ),
    }
}
