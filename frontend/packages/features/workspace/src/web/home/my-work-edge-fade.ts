import { useCallback, useEffect, useRef, useState } from "react";

const FADE = {
  none: "",
  start: "[mask-image:linear-gradient(to_right,transparent,#000_24px)]",
  end: "[mask-image:linear-gradient(to_right,#000_calc(100%-24px),transparent)]",
  both: "[mask-image:linear-gradient(to_right,transparent,#000_24px,#000_calc(100%-24px),transparent)]",
} as const;

/**
 * A sideways tab or chip strip: the class that fades the edge that has more behind it, and `reveal`, which
 * scrolls the strip so the chosen tab (`[aria-selected="true"]`) sits inside it. The strip must be `relative`.
 */
export function useEdgeFade<T extends HTMLElement>(reveal: unknown) {
  const ref = useRef<T>(null);
  const [edge, setEdge] = useState<keyof typeof FADE>("none");
  const measure = useCallback(() => {
    const strip = ref.current;
    if (!strip) return;
    const more = strip.scrollWidth - strip.clientWidth > 1;
    const atStart = strip.scrollLeft <= 1;
    const atEnd = strip.scrollLeft + strip.clientWidth >= strip.scrollWidth - 1;
    setEdge(
      !more ? "none" : atStart ? "end" : atEnd ? "start" : "both",
    );
  }, []);
  useEffect(() => {
    const strip = ref.current;
    const active = strip?.querySelector<HTMLElement>('[aria-selected="true"]');
    if (strip && active) {
      const want =
        active.offsetLeft - (strip.clientWidth - active.offsetWidth) / 2;
      strip.scrollLeft = Math.max(0, want);
    }
    measure();
  }, [measure, reveal]);
  useEffect(() => {
    window.addEventListener("resize", measure);
    return () => window.removeEventListener("resize", measure);
  }, [measure]);
  return { ref, onScroll: measure, fadeClass: FADE[edge] };
}
