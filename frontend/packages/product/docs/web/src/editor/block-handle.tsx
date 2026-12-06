import {
  useCallback,
  useEffect,
  useRef,
  useState,
  type DragEvent,
  type KeyboardEvent,
  type RefObject,
} from "react";
import type { Editor } from "@tiptap/react";
import { NodeSelection } from "@tiptap/pm/state";
import { GripVertical } from "lucide-react";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@notrelix/ui-web";
import { fillDocCopy, type DocPageCopy } from "../components/doc-page.copy";
import { BLOCK_MOVE_META, moveBlock, type BlockMoveInfo } from "./block-move";
import { deleteBlockAt } from "./editor-commands";

/** Dispatched on the editor's DOM by the block-menu shortcut; the handle opens its menu for the caret's block. */
export const BLOCK_MENU_EVENT = "doc-block-menu";

interface Hovered {
  readonly index: number;
  /** Top of the block and its first line, relative to the editor surface. */
  readonly top: number;
}

function blockStart(editor: Editor, index: number): number {
  let start = 0;
  for (let at = 0; at < index; at += 1) {
    start += editor.state.doc.child(at).nodeSize;
  }
  return start;
}

function blockElement(editor: Editor, index: number): HTMLElement | null {
  const dom = editor.view.nodeDOM(blockStart(editor, index));
  return dom instanceof HTMLElement ? dom : null;
}

/**
 * A grip at the left of the block under the pointer: drag it to reorder the
 * page's blocks, or press Alt+Shift+Arrow Up/Down in the text (or on the grip)
 * to move the block with the keyboard. Each move is announced.
 */
export function BlockHandle({
  editor,
  copy,
  surface,
  onDeleted,
}: {
  editor: Editor;
  copy: DocPageCopy;
  /** The positioned element the grip is placed in. */
  surface: RefObject<HTMLElement | null>;
  /** A block was deleted from the menu; `undo` puts it back (the page shows the toast). */
  onDeleted?: (undo: () => void) => void;
}) {
  const t = copy.blockHandle;
  const [hovered, setHovered] = useState<Hovered | null>(null);
  const [menuOpen, setMenuOpen] = useState(false);
  // The grip stays on its block while its menu is open, wherever the pointer goes.
  const menuOpenRef = useRef(false);
  menuOpenRef.current = menuOpen;
  const [announcement, setAnnouncement] = useState("");
  const frame = useRef<number | null>(null);

  const locate = useCallback(
    (clientX: number, clientY: number) => {
      const root = surface.current;
      if (!root || editor.isDestroyed || !editor.isEditable) return;
      if (menuOpenRef.current) return;
      // A text selection owns the space above it (the bubble menu): no grip.
      if (
        !editor.state.selection.empty &&
        !(editor.state.selection instanceof NodeSelection)
      ) {
        return setHovered(null);
      }
      const box = editor.view.dom.getBoundingClientRect();
      const found = editor.view.posAtCoords({
        left: Math.min(Math.max(clientX, box.left + 1), box.right - 1),
        top: clientY,
      });
      if (!found) return setHovered(null);
      const { doc } = editor.state;
      const index = Math.min(
        doc.resolve(found.pos).index(0),
        doc.childCount - 1,
      );
      const element = blockElement(editor, index);
      if (!element) return setHovered(null);
      const top =
        element.getBoundingClientRect().top - root.getBoundingClientRect().top;
      setHovered((current) =>
        current && current.index === index && current.top === top
          ? current
          : { index, top },
      );
    },
    [editor, surface],
  );

  useEffect(() => {
    const root = surface.current;
    if (!root) return;
    const onMove = (event: MouseEvent) => {
      const { clientX, clientY } = event;
      if (frame.current !== null) cancelAnimationFrame(frame.current);
      frame.current = requestAnimationFrame(() => locate(clientX, clientY));
    };
    const onLeave = () => {
      if (!menuOpenRef.current) setHovered(null);
    };
    root.addEventListener("mousemove", onMove);
    root.addEventListener("mouseleave", onLeave);
    return () => {
      root.removeEventListener("mousemove", onMove);
      root.removeEventListener("mouseleave", onLeave);
      if (frame.current !== null) cancelAnimationFrame(frame.current);
    };
  }, [locate, surface]);

  // A move says where the block went; a change of the page drops the grip.
  useEffect(() => {
    const onTransaction = ({
      transaction,
    }: {
      transaction: { getMeta: (key: string) => unknown; docChanged: boolean };
    }) => {
      const moved = transaction.getMeta(BLOCK_MOVE_META) as
        BlockMoveInfo | undefined;
      if (moved) {
        setAnnouncement(
          fillDocCopy(t.moved, {
            position: moved.index + 1,
            total: moved.total,
          }),
        );
      }
      if (
        !menuOpenRef.current &&
        (transaction.docChanged ||
          (!editor.state.selection.empty &&
            !(editor.state.selection instanceof NodeSelection)))
      ) {
        setHovered(null);
      }
    };
    editor.on("transaction", onTransaction);
    return () => {
      editor.off("transaction", onTransaction);
    };
  }, [editor, t.moved]);

  const onDragStart = (event: DragEvent<HTMLButtonElement>) => {
    if (!hovered) return;
    const { view, state } = editor;
    const selection = NodeSelection.create(
      state.doc,
      blockStart(editor, hovered.index),
    );
    view.dispatch(state.tr.setSelection(selection));
    // The same hand-off ProseMirror makes for a node it drags itself.
    (view as unknown as { dragging: unknown }).dragging = {
      slice: selection.content(),
      move: true,
      node: selection,
    };
    event.dataTransfer.effectAllowed = "move";
    event.dataTransfer.setData("text/plain", " ");
    const element = blockElement(editor, hovered.index);
    if (element) event.dataTransfer.setDragImage(element, 0, 0);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLButtonElement>) => {
    if (!hovered) return;
    if (event.altKey && event.shiftKey && event.key === "ArrowUp") {
      event.preventDefault();
      moveBlock(editor, hovered.index, hovered.index - 1);
    } else if (event.altKey && event.shiftKey && event.key === "ArrowDown") {
      event.preventDefault();
      moveBlock(editor, hovered.index, hovered.index + 1);
    }
  };

  // A block this client does not know is not selected, deleted or menu-edited here.
  const known =
    hovered !== null &&
    editor.state.doc.maybeChild(hovered.index)?.type.name !==
      "unsupportedBlock";

  // The block-menu shortcut: open the menu for the block the caret is in.
  useEffect(() => {
    let detach: (() => void) | undefined;
    const onShortcut = () => {
      if (!editor.isEditable) return;
      const { doc, selection } = editor.state;
      const index = Math.min(selection.$from.index(0), doc.childCount - 1);
      const element = blockElement(editor, index);
      const root = surface.current;
      if (
        !element ||
        !root ||
        doc.child(index).type.name === "unsupportedBlock"
      ) {
        return;
      }
      setHovered({
        index,
        top:
          element.getBoundingClientRect().top -
          root.getBoundingClientRect().top,
      });
      setMenuOpen(true);
    };
    const attach = () => {
      if (detach || editor.isDestroyed) return;
      let dom: HTMLElement;
      try {
        dom = editor.view.dom;
      } catch {
        return; // not mounted yet: the create event attaches it
      }
      dom.addEventListener(BLOCK_MENU_EVENT, onShortcut);
      detach = () => dom.removeEventListener(BLOCK_MENU_EVENT, onShortcut);
    };
    editor.on("create", attach);
    attach();
    return () => {
      editor.off("create", attach);
      detach?.();
    };
  }, [editor, surface]);

  return (
    <>
      {hovered && editor.isEditable ? (
        <button
          type="button"
          draggable
          tabIndex={-1}
          aria-label={t.label}
          title={t.label}
          data-block-handle=""
          onDragStart={onDragStart}
          onKeyDown={onKeyDown}
          onClick={() => {
            if (!known) return;
            editor
              .chain()
              .focus()
              .setNodeSelection(blockStart(editor, hovered.index))
              .run();
            setMenuOpen(true);
          }}
          style={{ top: hovered.top }}
          className="absolute -left-7 z-dropdown grid size-6 cursor-grab place-items-center rounded-[6px] border-0 bg-transparent p-0 text-meta-foreground outline-none hover:bg-state-hover focus-visible:ring-2 focus-visible:ring-focus-ring active:cursor-grabbing"
        >
          <GripVertical aria-hidden="true" className="size-4" />
        </button>
      ) : null}
      {hovered && editor.isEditable && known ? (
        <DropdownMenu open={menuOpen} onOpenChange={setMenuOpen}>
          <DropdownMenuTrigger asChild>
            <span
              aria-hidden="true"
              style={{ top: hovered.top }}
              className="pointer-events-none absolute -left-7 size-6"
            />
          </DropdownMenuTrigger>
          <DropdownMenuContent
            aria-label={t.menu}
            className="w-auto min-w-40"
            onCloseAutoFocus={(event) => {
              event.preventDefault();
              if (!editor.isDestroyed) editor.commands.focus();
            }}
          >
            <DropdownMenuItem
              variant="destructive"
              onSelect={() =>
                deleteBlockAt(
                  editor,
                  blockStart(editor, hovered.index),
                  onDeleted,
                )
              }
            >
              {t.delete}
            </DropdownMenuItem>
          </DropdownMenuContent>
        </DropdownMenu>
      ) : null}
      <span role="status" aria-live="polite" className="sr-only">
        {announcement}
      </span>
    </>
  );
}
