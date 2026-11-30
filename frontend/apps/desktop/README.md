# @notrelix/app-desktop

Tauri 2 shell for Notrelix. The Rust core (`src-tauri/`, crate `notrelix-desktop`) owns native concerns; the UI is the existing
`@notrelix/app-web` bundle in the system webview (WKWebView on macOS). Status: scaffold only (D0), no product features.

## Prerequisites

- Rust stable (1.77+; developed on 1.94) with `cargo`, `rustfmt` and `clippy`
- Node 22+ and pnpm 10 (`pnpm install` in `frontend/`)
- macOS: Xcode command line tools. Linux: `libwebkit2gtk-4.1-dev libgtk-3-dev librsvg2-dev libayatana-appindicator3-dev`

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
- **Minimal capabilities**: one `default` capability for the `main` window with `core:default` only.
- **Strict CSP** in `src-tauri/tauri.conf.json`: only `'self'` plus the API and realtime origins in `connect-src`
  (`http://localhost:8000` / `ws://localhost:8000` as the dev default). To target another API, override at build time, e.g.
  `TAURI_CONFIG='{"app":{"security":{"csp":"default-src '\''self'\''; ... connect-src '\''self'\'' ipc: http://ipc.localhost https://api.example.com wss://api.example.com"}}}'`
  (or `tauri build --config <file.json>`); keep every other directive from the default.
- **One typed command**, `app_info` returning `{ version, buildSha }`, with the TS wrapper in `src/app-info.ts`. `apps/web` does not
  import it yet; web stays browser-safe and will only call a host port that is a no-op in the browser.
- **Architecture manifest**: `@notrelix/app-desktop` is registered with no internal imports (the web bundle is consumed as build output).

## Deferred (not in D0)

- Auth: bundled assets run on a `tauri://` / `https://tauri.localhost` origin, so cookie + CSRF does not fit. Plan: bearer tokens with
  `X-Notrelix-Client: desktop` (a new client kind), refresh token in the OS keychain via the Rust `keyring` crate behind a Tauri
  command, access token in memory. Until then the bundled app shows the sign-in page, and relative `/api` calls have no host.
- Tray and unread badge, native notifications, `notrelix://` deep links with single-instance, window state, global quick-add shortcut,
  menu bar, external links in the system browser, signed auto-update.
- Code signing and notarization, Windows and Linux builds, distribution.
