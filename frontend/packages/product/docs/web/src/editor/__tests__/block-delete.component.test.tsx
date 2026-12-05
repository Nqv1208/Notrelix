import { afterEach, beforeAll, describe, expect, it, vi } from "vitest";
import { act, fireEvent, renderPureUi, screen } from "@notrelix/testing";
import { planBlockWrites } from "@notrelix/docs-state";
import type { Editor } from "@tiptap/core";
import { TextSelection } from "@tiptap/pm/state";
import { richText, type BlockDraft } from "@notrelix/docs-core";
import { docsCopy } from "../../verification/docs-ui-fixtures";
import { BLOCK_MENU_EVENT, BlockHandle } from "../block-handle";
import { docToDrafts } from "../block-mapping";
import { headlessEditor, paragraph, stubLayout } from "./headless-editor";

beforeAll(stubLayout);
afterEach(() => vi.unstubAllGlobals());

const blocks = (): BlockDraft[] => [
  { ...paragraph("a", "First"), version: 1 },
  { ...paragraph("b", "Second"), version: 2 },
  { ...paragraph("c", "Third"), version: 3 },
];
const drafts = (editor: Editor) => docToDrafts(editor.getJSON());
const texts = (editor: Editor) =>
  drafts(editor).map((draft) => draft.content.runs.map((r) => r.text).join(""));
const ids = (editor: Editor) => drafts(editor).map((draft) => draft.id);

function mount(initial: BlockDraft[], onDeleted = vi.fn()) {
  vi.stubGlobal("requestAnimationFrame", (run: () => void) => {
    run();
    return 1;
  });
  const editor = headlessEditor(initial);
  const surface = document.createElement("div");
  surface.append(editor.options.element as HTMLElement);
  document.body.append(surface);
  // jsdom has no layout: the pointer is "over" the second block (pos 10).
  editor.view.posAtCoords = () => ({ pos: 10, inside: 7 });
  renderPureUi(
    <BlockHandle
      editor={editor}
      copy={docsCopy}
      surface={{ current: surface }}
      onDeleted={onDeleted}
    />,
  );
  return { editor, surface, onDeleted };
}

async function openMenu(surface: HTMLElement) {
  await act(async () => {
    fireEvent.mouseMove(surface, { clientX: 5, clientY: 5 });
  });
  await act(async () => {
    fireEvent.click(
      screen.getByRole("button", { name: docsCopy.blockHandle.label }),
    );
  });
}

describe("block menu: Delete", () => {
  it("deletes the block from the grip's menu and Undo puts a copy back in the same place", async () => {
    const { editor, surface, onDeleted } = mount(blocks());
    await openMenu(surface);
    const item = await screen.findByRole("menuitem", {
      name: docsCopy.blockHandle.delete,
    });
    await act(async () => {
      fireEvent.click(item);
    });
    expect(texts(editor)).toEqual(["First", "Third"]);
    expect(onDeleted).toHaveBeenCalledTimes(1);

    // The saver turns it into one version-checked delete of the stored block.
    const stored = blocks();
    expect(planBlockWrites(stored, drafts(editor))).toEqual([
      { op: "delete", id: "b", expectedVersion: 2 },
    ]);

    await act(async () => {
      (onDeleted.mock.calls[0]![0] as () => void)();
    });
    expect(texts(editor)).toEqual(["First", "Second", "Third"]);
    // The producer cannot reuse a deleted id: the copy is a new block with the same content.
    expect(ids(editor)[1]).not.toBe("b");
    expect(ids(editor)[0]).toBe("a");
    expect(ids(editor)[2]).toBe("c");
    const writes = planBlockWrites(stored, drafts(editor));
    expect(
      writes.map((write) => `${write.op} ${write.id === "b" ? "b" : "new"}`),
    ).toEqual(["delete b", "upsert new"]);
    surface.remove();
  });

  it("empties the only block instead of leaving the page without one, and Undo restores it", async () => {
    const { editor, surface, onDeleted } = mount([
      { ...paragraph("a", "Only"), version: 1 },
    ]);
    editor.view.posAtCoords = () => ({ pos: 2, inside: 0 });
    await openMenu(surface);
    await act(async () => {
      fireEvent.click(
        await screen.findByRole("menuitem", {
          name: docsCopy.blockHandle.delete,
        }),
      );
    });
    expect(texts(editor)).toEqual([""]);
    await act(async () => {
      (onDeleted.mock.calls[0]![0] as () => void)();
    });
    expect(texts(editor)).toEqual(["Only"]);
    surface.remove();
  });

  it("opens from the keyboard for the block holding the caret", async () => {
    const { editor, surface, onDeleted } = mount(blocks());
    editor.view.dispatch(
      editor.state.tr.setSelection(TextSelection.create(editor.state.doc, 3)),
    );
    // jsdom has no layout, so give the block a box for the grip to sit at.
    await act(async () => {
      editor.view.dom.dispatchEvent(new CustomEvent(BLOCK_MENU_EVENT));
    });
    const item = await screen.findByRole("menuitem", {
      name: docsCopy.blockHandle.delete,
    });
    await act(async () => {
      fireEvent.click(item);
    });
    expect(texts(editor)).toEqual(["Second", "Third"]);
    expect(onDeleted).toHaveBeenCalledTimes(1);
    surface.remove();
  });

  it("offers a viewer no grip and no menu", async () => {
    const { editor, surface } = mount(blocks());
    editor.setEditable(false);
    await act(async () => {
      fireEvent.mouseMove(surface, { clientX: 5, clientY: 5 });
    });
    expect(
      screen.queryByRole("button", { name: docsCopy.blockHandle.label }),
    ).toBeNull();
    await act(async () => {
      editor.view.dom.dispatchEvent(new CustomEvent(BLOCK_MENU_EVENT));
    });
    expect(screen.queryByRole("menuitem")).toBeNull();
    expect(texts(editor)).toEqual(["First", "Second", "Third"]);
    surface.remove();
  });

  it("offers no Delete on a block type this client does not know", async () => {
    const unknown: BlockDraft = {
      id: "wb",
      type: "unsupported",
      content: richText(),
      properties: {
        unsupported: { type: "Whiteboard", content: {}, properties: {} },
      },
      version: 4,
    };
    const { editor, surface } = mount([
      { ...paragraph("a", "First"), version: 1 },
      unknown,
    ]);
    editor.view.posAtCoords = () => ({ pos: 8, inside: 7 });
    await openMenu(surface);
    expect(screen.queryByRole("menuitem")).toBeNull();
    expect(ids(editor)).toEqual(["a", "wb"]);
    surface.remove();
  });
});
