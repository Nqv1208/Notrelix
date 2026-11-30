import { invoke } from "@tauri-apps/api/core";
import type { InvokeFn } from "./vault";

/** Opens an http(s) link in the system browser. The Rust command refuses every other scheme. */
export function openExternal(
  url: string,
  invokeImpl: InvokeFn = invoke,
): Promise<void> {
  return invokeImpl<void>("open_external", { url });
}
