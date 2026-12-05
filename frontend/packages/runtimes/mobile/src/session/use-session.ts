import { useSyncExternalStore } from "react";
import type { SessionSnapshot, SessionStore } from "./session-store";

/** The session as React sees it; re-renders on sign-in, sign-out and expiry. */
export function useSessionSnapshot(store: SessionStore): SessionSnapshot {
  return useSyncExternalStore(
    store.subscribe,
    store.getSnapshot,
    store.getSnapshot,
  );
}
