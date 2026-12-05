/** What the hooks need to know about the host: when the app stops being looked at. */
export interface ChatHostLifecycle {
  /** Calls `listener` each time the app leaves the foreground; returns the way to stop. */
  onHidden(listener: () => void): () => void;
}

/** The browser's tab events (blur, page hide, tab hidden); a host without a DOM supplies its own. */
export const browserHostLifecycle: ChatHostLifecycle = {
  onHidden(listener) {
    if (typeof window === "undefined" || !window.addEventListener) {
      return () => {};
    }
    const onHidden = () => {
      if (document.visibilityState === "hidden") listener();
    };
    window.addEventListener("blur", listener);
    window.addEventListener("pagehide", listener);
    document.addEventListener("visibilitychange", onHidden);
    return () => {
      window.removeEventListener("blur", listener);
      window.removeEventListener("pagehide", listener);
      document.removeEventListener("visibilitychange", onHidden);
    };
  },
};
