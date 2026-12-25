import type { Page } from "@playwright/test";

/** The height a finger needs: the 44 px rule of the phone layouts. */
const TAP = 44;

/**
 * The visible controls that take a tap on less than 44 px of height, each named with the height it does take.
 *
 * A control may be drawn smaller than its tap area: a 20 px switch carries an invisible area around it. So its
 * drawn box is not the measure. A small control is asked the way a finger asks: which element answers above and
 * below its centre, half a target each way. An area that is missing, or that a neighbour covers, does not count.
 */
export async function shortTapAreas(
  page: Page,
  selector: string,
): Promise<string[]> {
  return page.evaluate(
    ({ selector, tap }) => {
      const short: string[] = [];
      const scrolled = window.scrollY;
      for (const control of document.querySelectorAll<HTMLElement>(selector)) {
        if (control.closest("[aria-hidden=true], [inert]")) continue;
        // A checkbox or radio inside a label is hit through its label.
        const label =
          control instanceof HTMLInputElement &&
          ["checkbox", "radio"].includes(control.type)
            ? control.closest("label")
            : null;
        const target = label ?? control;
        if (!target.checkVisibility({ visibilityProperty: true })) continue;
        const drawn = target.getBoundingClientRect();
        if (drawn.width === 0 || drawn.height === 0) continue;
        if (drawn.height >= tap - 0.5) continue;
        target.scrollIntoView({ block: "center", behavior: "instant" });
        const box = target.getBoundingClientRect();
        const x = box.x + box.width / 2;
        const y = box.y + box.height / 2;
        const reach = (direction: 1 | -1) => {
          let far = 0;
          for (let at = 0.5; at < tap / 2; at += 0.5) {
            const hit = document.elementFromPoint(x, y + direction * at);
            if (!hit || !target.contains(hit)) break;
            far = at;
          }
          return far;
        };
        // The last half pixel on each side belongs to the edge itself.
        const height = reach(-1) + reach(1) + 1;
        if (height < tap)
          short.push(
            `${control.tagName.toLowerCase()} "${(control.getAttribute("aria-label") ?? control.textContent ?? "").trim().slice(0, 40)}" ${Math.round(height)} px`,
          );
      }
      window.scrollTo({ top: scrolled, behavior: "instant" });
      return short;
    },
    { selector, tap: TAP },
  );
}
