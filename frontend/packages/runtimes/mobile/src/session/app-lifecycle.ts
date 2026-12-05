import { focusManager, onlineManager } from "@tanstack/react-query";
import type { RealtimeTransport } from "@notrelix/realtime";
import type { SessionStore } from "./session-store";

/** The part of React Native's `AppState` this needs. */
export interface AppStatePort {
  addEventListener(
    type: "change",
    listener: (state: string) => void,
  ): { remove(): void };
}
/** The part of `@react-native-community/netinfo` this needs. */
export interface NetInfoPort {
  addEventListener(
    listener: (state: {
      isConnected: boolean | null;
      isInternetReachable: boolean | null;
    }) => void,
  ): () => void;
}

/**
 * The app coming to the foreground refetches stale queries; the phone going offline pauses them and coming
 * back resumes them. Returns the function that detaches both.
 */
export function bindAppLifecycle(ports: {
  readonly appState: AppStatePort;
  readonly netInfo: NetInfoPort;
}): () => void {
  const appState = ports.appState.addEventListener("change", (state) =>
    focusManager.setFocused(state === "active"),
  );
  const netInfo = ports.netInfo.addEventListener((state) =>
    onlineManager.setOnline(
      state.isConnected !== false && state.isInternetReachable !== false,
    ),
  );
  return () => {
    appState.remove();
    netInfo();
  };
}

/**
 * The socket follows the session: it opens for a signed-in person (a new generation reconnects, so a socket opened
 * for the previous person is never reused) and closes at sign-out. Expired credentials on a live socket are
 * refreshed through the store by the realtime client itself.
 */
export function bindRealtimeToSession(
  session: SessionStore,
  realtime: RealtimeTransport,
): () => void {
  let last: string | null = null;
  const sync = () => {
    const { status, generation } = session.getSnapshot();
    if (status === "signedIn") {
      if (generation === last) return;
      last = generation;
      void realtime.connect({ sessionGeneration: generation });
    } else if (status === "signedOut" && last !== null) {
      last = null;
      realtime.disconnect("signed-out");
    }
  };
  sync();
  return session.subscribe(sync);
}
