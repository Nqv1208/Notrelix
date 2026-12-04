//! Developer commands for the desktop workspace: `cargo xtask <command>`.
use anyhow::{Context, Result, bail};
use std::{fs, path::PathBuf};

fn repo_root() -> PathBuf {
    PathBuf::from(env!("CARGO_MANIFEST_DIR"))
        .join("../..")
        .canonicalize()
        .expect("repo root")
}

/// progenitor panics ("media type encoding, no schema") on a `content` entry without a `schema`. The backend
/// declares about 60 such responses (`application/json` with no schema, mostly Chat). An empty schema keeps the
/// operation and types its body as `serde_json::Value`; the spec file itself is not changed.
fn give_untyped_bodies_a_schema(doc: &mut serde_json::Value) {
    match doc {
        serde_json::Value::Object(map) => {
            if let Some(serde_json::Value::Object(content)) = map.get_mut("content") {
                for media in content.values_mut() {
                    if let serde_json::Value::Object(media) = media {
                        media
                            .entry("schema")
                            .or_insert_with(|| serde_json::json!({}));
                    }
                }
            }
            map.values_mut().for_each(give_untyped_bodies_a_schema);
        }
        serde_json::Value::Array(items) => items.iter_mut().for_each(give_untyped_bodies_a_schema),
        _ => {}
    }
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

/// A few operations use `{name}` in the path without declaring it as a path parameter; progenitor panics with
/// "missing path name mapping". Declare each as a required string in memory. Returns "operationId:name" pairs.
fn declare_missing_path_parameters(doc: &mut serde_json::Value) -> Vec<String> {
    let mut patched = Vec::new();
    let Some(paths) = doc.get_mut("paths").and_then(|p| p.as_object_mut()) else {
        return patched;
    };
    for (path, item) in paths.iter_mut() {
        let Some(item) = item.as_object_mut() else {
            continue;
        };
        let shared: Vec<String> = item
            .get("parameters")
            .and_then(|p| p.as_array())
            .map(|a| {
                a.iter()
                    .filter_map(|p| p["name"].as_str().map(str::to_owned))
                    .collect()
            })
            .unwrap_or_default();
        let placeholders: Vec<&str> = path
            .split('{')
            .skip(1)
            .filter_map(|rest| rest.split('}').next())
            .collect();
        for (key, op) in item.iter_mut() {
            if key == "parameters" || key == "summary" || key == "description" || key == "servers" {
                continue;
            }
            let Some(op) = op.as_object_mut() else {
                continue;
            };
            let declared: Vec<String> = op
                .get("parameters")
                .and_then(|p| p.as_array())
                .map(|a| {
                    a.iter()
                        .filter_map(|p| p["name"].as_str().map(str::to_owned))
                        .collect()
                })
                .unwrap_or_default();
            for name in &placeholders {
                if shared.iter().chain(&declared).any(|d| d == name) {
                    continue;
                }
                let id = op
                    .get("operationId")
                    .and_then(|v| v.as_str())
                    .unwrap_or("?")
                    .to_owned();
                patched.push(format!("{id}:{name}"));
                let params = op
                    .entry("parameters")
                    .or_insert_with(|| serde_json::json!([]));
                if let Some(params) = params.as_array_mut() {
                    params.push(serde_json::json!({"name": name, "in": "path", "required": true, "schema": {"type": "string"}}));
                }
            }
        }
    }
    patched
}

/// progenitor asserts one response type per operation ("response_types.len() <= 1"), counted across the error
/// responses too, and the backend mixes typed problem+json with empty 401/403 bodies. A documented error response
/// would also come back as `Error::ErrorResponse` with its body dropped, so every 4xx, 5xx and `default` response
/// is removed: a non-2xx answer then surfaces as `Error::UnexpectedResponse` with the body intact, and nx-api
/// parses the problem document in one place. A success response with several media types (user avatar: png,
/// jpeg, webp) keeps the first.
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
    give_untyped_bodies_a_schema(&mut doc);
    let patched = declare_missing_path_parameters(&mut doc);
    eprintln!("operations missing a declared path parameter (patched in memory): {patched:?}");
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
        other => bail!("unknown command {other:?}; expected: openapi [--check] | shots [out_dir]"),
    }
}
