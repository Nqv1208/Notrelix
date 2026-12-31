/** What the collab server says about a person: identity from their ticket. */
export interface LiveUser {
  readonly name?: string;
  /** A stable slot, `c0` to `c11`. */
  readonly color?: string;
}

const slotHue = (color: string | undefined) =>
  (Number(color?.slice(1)) || 0) * 30;

/** A person's caret: a bar with their name on it, so colour is never the only cue. */
export function renderLiveCaret(user: LiveUser): HTMLElement {
  const tone = `oklch(0.5 0.14 ${slotHue(user.color)})`;
  const caret = document.createElement("span");
  caret.className = "relative -mx-px border-x";
  caret.style.borderColor = tone;
  const label = document.createElement("span");
  label.className =
    "pointer-events-none absolute -top-[1.35em] -left-px select-none whitespace-nowrap rounded-[4px] px-1 text-[11px] font-semibold leading-[1.35] text-white";
  label.style.backgroundColor = tone;
  label.textContent = user.name ?? "";
  caret.append(label);
  return caret;
}

export function renderLiveSelection(user: LiveUser) {
  return {
    nodeName: "span",
    style: `background-color: oklch(0.7 0.12 ${slotHue(user.color)} / 0.28)`,
  };
}
