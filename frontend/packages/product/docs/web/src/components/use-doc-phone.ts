import { useSyncExternalStore } from "react";

/** Below the `md` breakpoint (767 px) the page chrome is the phone one (the side panel is a sheet there too). */
const QUERY = "(max-width: 767px)";

function subscribe(onChange: () => void): () => void {
  try {
    const media = window.matchMedia(QUERY);
    media.addEventListener("change", onChange);
    return () => media.removeEventListener("change", onChange);
  } catch {
    return () => undefined;
  }
}

function snapshot(): boolean {
  try {
    return window.matchMedia(QUERY).matches;
  } catch {
    return false;
  }
}

export function useDocPhone(): boolean {
  return useSyncExternalStore(subscribe, snapshot, () => false);
}
