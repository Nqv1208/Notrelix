/**
 * @notrelix/ui-web — useIsMobile hook
 *
 * Detects mobile viewport using matchMedia.
 * Extracted from apps/app/hooks/use-mobile.ts for package independence.
 */
import * as React from "react";

/** The one phone breakpoint: widths up to this (767 px) are a phone. Docs, popovers and the shell all read it. */
export const PHONE_MAX_WIDTH = 767;
export const PHONE_MEDIA_QUERY = `(max-width: ${PHONE_MAX_WIDTH}px)`;

export function useIsMobile() {
  return React.useSyncExternalStore(
    (callback) => {
      const mql = window.matchMedia(PHONE_MEDIA_QUERY);
      mql.addEventListener("change", callback);
      return () => mql.removeEventListener("change", callback);
    },
    () => window.innerWidth <= PHONE_MAX_WIDTH,
    () => false,
  );
}
