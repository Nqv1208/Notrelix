import { useEffect, useState } from "react";

/** The part of the screen the on-screen keyboard leaves free, and how far the keyboard lifts the bottom edge. */
export interface VisualViewportBox {
  readonly height: number;
  readonly inset: number;
}

/** The keyboard inset of a visual viewport inside the layout viewport (iOS keeps the layout height when the keyboard opens). */
export function visualViewportBox(
  layoutHeight: number,
  viewport: Pick<VisualViewport, "height" | "offsetTop">,
): VisualViewportBox {
  return {
    height: viewport.height,
    inset: Math.max(0, layoutHeight - viewport.height - viewport.offsetTop),
  };
}

/**
 * Tracks the visual viewport while `enabled`, so a bottom sheet can sit above the
 * keyboard. Null when the browser has no visual viewport or the sheet is closed.
 */
export function useVisualViewportBox(
  enabled: boolean,
): VisualViewportBox | null {
  const [box, setBox] = useState<VisualViewportBox | null>(null);
  useEffect(() => {
    const viewport = window.visualViewport;
    if (!enabled || !viewport) {
      setBox(null);
      return;
    }
    const update = () =>
      setBox(visualViewportBox(window.innerHeight, viewport));
    update();
    viewport.addEventListener("resize", update);
    viewport.addEventListener("scroll", update);
    return () => {
      viewport.removeEventListener("resize", update);
      viewport.removeEventListener("scroll", update);
    };
  }, [enabled]);
  return box;
}
