import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, waitFor } from "@notrelix/testing";

import { docsCopy } from "../../verification/docs-ui-fixtures";
import { DocPageIconSurface } from "../doc-page-icon-surface";
import type { DocIconOutcome } from "../doc-page-models";

const c = docsCopy.icon;

function setup(
  icon: string | null,
  onIconChange?: (icon: string | null) => Promise<DocIconOutcome>,
  offline = false,
) {
  renderPureUi(
    <DocPageIconSurface
      copy={docsCopy}
      icon={icon}
      callbacks={{ onIconChange, offline }}
    />,
  );
}

describe("DocPageIconSurface", () => {
  it("offers Add icon to an Editor of a page with no icon, and picks one", async () => {
    const onIconChange = vi.fn().mockResolvedValue("saved");
    // The producer's default icon reads as no icon.
    setup("📄", onIconChange);
    fireEvent.click(screen.getByRole("button", { name: c.add }));
    fireEvent.click(screen.getByRole("button", { name: "🚀" }));
    expect(onIconChange).toHaveBeenCalledWith("🚀");
    // Saved: the picker closes.
    await waitFor(() => expect(screen.queryByRole("group")).toBeNull());
  });

  it("changes and clears the icon (clear sends null)", async () => {
    const onIconChange = vi.fn().mockResolvedValue("saved");
    setup("🚀", onIconChange);
    fireEvent.click(screen.getByRole("button", { name: c.change }));
    expect(
      screen.getByRole("button", { name: "🚀" }).getAttribute("aria-pressed"),
    ).toBe("true");
    fireEvent.click(screen.getByRole("button", { name: c.remove }));
    expect(onIconChange).toHaveBeenCalledWith(null);
  });

  it("shows the pending state and disables the choices while the write runs", async () => {
    let finish: (outcome: DocIconOutcome) => void = () => {};
    const onIconChange = vi.fn(
      () => new Promise<DocIconOutcome>((resolve) => (finish = resolve)),
    );
    setup(null, onIconChange);
    fireEvent.click(screen.getByRole("button", { name: c.add }));
    fireEvent.click(screen.getByRole("button", { name: "🔥" }));
    expect((await screen.findByRole("status")).textContent).toBe(c.saving);
    expect(
      (screen.getByRole("button", { name: "🎯" }) as HTMLButtonElement)
        .disabled,
    ).toBe(true);
    finish("saved");
    await waitFor(() => expect(screen.queryByRole("status")).toBeNull());
  });

  it.each([
    ["conflict", c.conflict],
    ["invalid", c.invalid],
    ["forbidden", c.forbidden],
    ["gone", c.gone],
    ["failed", c.failed],
  ] as const)(
    "keeps the picker open and says why on %s",
    async (outcome, text) => {
      setup(null, vi.fn().mockResolvedValue(outcome));
      fireEvent.click(screen.getByRole("button", { name: c.add }));
      fireEvent.click(screen.getByRole("button", { name: "💡" }));
      expect((await screen.findByRole("alert")).textContent).toBe(text);
      expect(screen.getByRole("button", { name: "🎯" })).toBeTruthy();
    },
  );

  it("is read-only for a Viewer: the icon shows, no picker", () => {
    setup("🚀", undefined);
    expect(screen.getByRole("img", { name: c.shown }).textContent).toBe("🚀");
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("draws nothing for a Viewer when the page has no icon", () => {
    setup("📄", undefined);
    expect(screen.queryByRole("img")).toBeNull();
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("does not write while offline and says so", () => {
    const onIconChange = vi.fn();
    setup(null, onIconChange, true);
    fireEvent.click(screen.getByRole("button", { name: c.add }));
    expect(screen.getByRole("alert").textContent).toBe(c.offline);
    fireEvent.click(screen.getByRole("button", { name: "🎯" }));
    expect(onIconChange).not.toHaveBeenCalled();
  });
});
