import { describe, expect, it, vi } from "vitest";
import { I18nProvider } from "@notrelix/i18n";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";
import { en } from "../card-popup.copy";
import type { CardPopupModel } from "../card-popup-context";
import { ChecklistsSection } from "../sections/checklists-section";

const state = vi.hoisted(() => ({ model: null as unknown }));

vi.mock("../card-popup-context", () => ({
  useCardPopup: () => state.model,
}));

const item = (id: string, isDone = false) => ({
  id,
  title: `Item ${id}`,
  isDone,
  position: 1,
});

function show() {
  const model = {
    checklists: [
      {
        id: "l1",
        title: "First",
        items: [item("a"), item("b", true), item("c")],
      },
      { id: "l2", title: "Second", items: [] },
    ],
    canEdit: true,
    canConvert: false,
    moveItem: vi.fn(),
    moveList: vi.fn(),
  };
  state.model = {
    copy: en,
    board: { members: [] },
    card: { members: [] },
    data: { checklists: model, people: null },
    readOnly: null,
    capabilities: { canEditFields: true },
    timeZone: "UTC",
  } as unknown as CardPopupModel;
  renderPureUi(
    <I18nProvider catalogs={[]} initialLocale="en">
      <ChecklistsSection />
    </I18nProvider>,
  );
  return model;
}

const openMenu = (name: string) =>
  fireEvent.keyDown(screen.getByRole("button", { name }), { key: "Enter" });
const choose = (name: string) =>
  fireEvent.click(screen.getByRole("menuitem", { name }));

describe("Reordering checklists on a card", () => {
  it("moves an item from its menu, and not past the end", () => {
    const model = show();
    openMenu("Move Item a");
    expect(screen.getByRole("menuitem", { name: "Move up" })).toHaveProperty(
      "ariaDisabled",
      "true",
    );
    choose("Move down");
    expect(model.moveItem).toHaveBeenCalledWith("l1", "a", 1);
  });

  it("places an item among the whole list when done items are hidden", () => {
    const model = show();
    fireEvent.click(screen.getByRole("button", { name: "Hide done items" }));
    openMenu("Move Item c");
    choose("Move up");
    expect(model.moveItem).toHaveBeenCalledWith("l1", "c", 0);
  });

  it("moves an item with Alt and an arrow on its handle", () => {
    const model = show();
    fireEvent.keyDown(
      screen.getByRole("button", { name: "Drag to reorder Item b" }),
      { key: "ArrowUp", altKey: true },
    );
    expect(model.moveItem).toHaveBeenCalledWith("l1", "b", 0);
  });

  it("moves a whole checklist", () => {
    const model = show();
    openMenu("Move checklist Second");
    choose("Move up");
    expect(model.moveList).toHaveBeenCalledWith("l2", 0);
  });
});
