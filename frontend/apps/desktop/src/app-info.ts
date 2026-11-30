import { invoke } from "@tauri-apps/api/core";

export interface AppInfo {
  readonly version: string;
  readonly buildSha: string;
}

/** Typed wrapper over the `app_info` Tauri command. Only callable inside the desktop shell. */
export function getAppInfo(): Promise<AppInfo> {
  return invoke<AppInfo>("app_info");
}
