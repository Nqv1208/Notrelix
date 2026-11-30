import { listen } from "@tauri-apps/api/event";

/** The Rust event that carries a validated `notrelix://` URL. */
export const DEEP_LINK_EVENT = "deep-link";

/** Subscribes to deep links; returns the unsubscribe function. */
export async function onDeepLink(
  handler: (url: string) => void,
): Promise<() => void> {
  return listen<string>(DEEP_LINK_EVENT, (event) => handler(event.payload));
}
