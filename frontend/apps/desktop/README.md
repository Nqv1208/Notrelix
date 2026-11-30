# @notrelix/app-desktop

Tauri 2 shell for Notrelix. The Rust core (`src-tauri/`, crate `notrelix-desktop`) owns native concerns; the UI is the existing
`@notrelix/app-web` bundle in the system webview (WKWebView on macOS). Status: native plumbing (D1-core), no new screens.

## Prerequisites

- Rust stable (1.77+; developed on 1.94) with `cargo`, `rustfmt` and `clippy`
- Node 22+ and pnpm 10 (`pnpm install` in `frontend/`)
- macOS: Xcode command line tools. Linux: `libwebkit2gtk-4.1-dev libgtk-3-dev librsvg2-dev libayatana-appindicator3-dev libdbus-1-dev`

## Commands (run from `frontend/`)

| Command                                                                 | What it does                                                                                           |
| ----------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------ |
| `pnpm --filter @notrelix/app-desktop tauri:dev`                         | Starts the `app-web` Vite dev server (port 5173) and opens the window on it                            |
| `pnpm --filter @notrelix/app-desktop tauri:build --debug --bundles app` | Builds `app-web`, bundles it, produces an unsigned `.app` under `src-tauri/target/debug/bundle/macos/` |
| `pnpm --filter @notrelix/app-desktop check`                             | `cargo fmt --check`, `cargo clippy --all-targets -- -D warnings`, `cargo test`                         |

The scripts are named `tauri:dev` / `tauri:build` on purpose: the repo-root `turbo dev` / `turbo build` only run tasks named `dev` /
`build`, so web and mobile CI never need Rust. `typecheck` and `lint` cover the TS side only. Set `NOTRELIX_BUILD_SHA` at build time
to stamp `app_info().buildSha` (default `dev`).

## Decisions

- **Tauri 2** (pinned `tauri` 2.13.0, `tauri-build` 2.8.0, `@tauri-apps/cli` and `@tauri-apps/api` 2.13.0). Electron rejected (not Rust,
  heavy); pure-Rust UI toolkits rejected (full UI rewrite, no reuse).
- **Bundled web build**: `frontendDist` is `apps/web/dist`; no remote code is loaded. In dev the window loads the Vite dev server.
- **Minimal capabilities**: one `default` capability for the `main` window: `core:default` plus the app's own commands, each listed by name (`build.rs` declares them, so an unlisted command is refused). No plugin command is exposed to the page.
- **Strict CSP** in `src-tauri/tauri.conf.json`: only `'self'` plus the API and realtime origins in `connect-src`
  (`http://localhost:8000` / `ws://localhost:8000` as the dev default). To target another API, override at build time, e.g.
  `TAURI_CONFIG='{"app":{"security":{"csp":"default-src '\''self'\''; ... connect-src '\''self'\'' ipc: http://ipc.localhost https://api.example.com wss://api.example.com"}}}'`
  (or `tauri build --config <file.json>`); keep every other directive from the default.
- **One typed command**, `app_info` returning `{ version, buildSha }`, with the TS wrapper in `src/app-info.ts`. `apps/web` does not
  import it yet; web stays browser-safe and will only call a host port that is a no-op in the browser.
- **Architecture manifest**: `@notrelix/app-desktop` is registered with no internal imports (the web bundle is consumed as build output).

## Native plumbing (D1-core)

| Piece                         | Where                                                | What it does                                                                                                                                                                                                                                                                          |
| ----------------------------- | ---------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Refresh-token vault           | `src-tauri/src/vault.rs`, `src/vault.ts`             | `vault_read` / `vault_write` / `vault_clear` over the OS keychain (`keyring`, service `me.notrelix.desktop`). The store sits behind a trait, so the tests never touch the real keychain. Tokens are validated (non-empty, 4 KiB, no control characters) and never appear in an error. |
| Desktop session               | `src/session.ts`                                     | The shared single-flight session store (`@notrelix/platform/session`) with the keychain vault and `X-Notrelix-Client: desktop`; `bearer` plugs into `createNotrelixClient` or `createAppRuntime({ bearer })`. The access token stays in memory.                                       |
| External links                | `src-tauri/src/external.rs`, `src/external-links.ts` | `open_external` opens http(s) URLs in the system browser; every other scheme, credentials in the URL and oversized URLs are refused.                                                                                                                                                  |
| Deep links                    | `src-tauri/src/deep_link.rs`, `src/deep-links.ts`    | `notrelix://` URLs (also from a second launch) are validated and sent to the page as the `deep-link` event; the shell never acts on their content.                                                                                                                                    |
| Single instance, window state | `src-tauri/src/lib.rs`                               | A second launch focuses the running window; size and position are restored.                                                                                                                                                                                                           |

The web app does not call any of this yet. `createAppRuntime` in `@notrelix/runtime-web` takes an optional `bearer` host port (absent on the web, which keeps cookies and CSRF). Loading the desktop bridge into the bundled web app and the desktop sign-in screen are the next step.

## Deferred

- Sign-in screen and the choice of the bearer transport in the bundled web app (needs the UI design).
- Tray and unread badge, native notifications, global quick-add shortcut, menu bar, signed auto-update.
- Code signing and notarization, Windows and Linux builds, distribution.
