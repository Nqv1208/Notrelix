import { useCallback, useEffect, useMemo, useRef } from "react";
import { useEditor, type Editor } from "@tiptap/react";
import { draftEquals, type BlockDraft } from "@notrelix/docs-core";
import { TextSelection } from "@tiptap/pm/state";
import { Fragment, type Node as PmNode } from "@tiptap/pm/model";
import { UPLOAD_PLACEHOLDER, docToDrafts, draftsToDoc } from "./block-mapping";
import { completeUpload } from "./media-commands";
import {
  createDocExtensions,
  type ContextHolder,
  type DocEditorContext,
} from "./extensions";
import { liveExtensions } from "../collab/live-extensions";
import type { CollabSession } from "../collab/use-collab-session";

export interface UseDocRichEditorInput {
  /** The page the editor belongs to; another page builds another editor. */
  readonly pageId: string;
  /** False until the page's blocks have loaded. */
  readonly ready: boolean;
  /** The page's blocks, read once when the editor is built. */
  readonly initial: readonly BlockDraft[];
  readonly editable: boolean;
  readonly placeholder: string;
  readonly emptyPlaceholder: string;
  /** Changes when the facts the node views show (tasks, pages) change. */
  readonly contextKey?: unknown;
  /** The accessible name of the editing surface. */
  readonly label: string;
  readonly context: DocEditorContext;
  /** The editor's blocks after every change. */
  readonly onDrafts: (drafts: BlockDraft[]) => void;
  /** The shared document to edit; its content replaces `initial`. */
  readonly live?: CollabSession | null;
  /** This person changed the shared document. */
  readonly onTyping?: () => void;
}

export interface DocRichEditor {
  readonly editor: Editor | null;
  /**
   * Shows `drafts` in the editor, touching only the blocks that differ (the
   * selection and the member's undo history stay). Used when stored changes
   * merge in and when a stale block is replaced.
   */
  readonly applyDrafts: (drafts: readonly BlockDraft[]) => void;
  /** The editor's blocks now. */
  readonly currentDrafts: () => BlockDraft[];
  /** An upload is stored: its placeholder becomes the image or file block. */
  readonly completeUpload: (
    upload: Parameters<typeof completeUpload>[1],
    attachment: Parameters<typeof completeUpload>[2],
  ) => void;
  /** Sets properties of one top-level block node (page link, checklist...). */
  readonly updateBlockAttrs: (
    blockId: string,
    attrs: Record<string, unknown>,
  ) => void;
}

/**
 * One editor per page. The page's blocks are read when the editor is built;
 * later refetches never replace what the member is typing.
 */
export function useDocRichEditor(input: UseDocRichEditorInput): DocRichEditor {
  const holder = useMemo<ContextHolder>(
    () => ({ current: input.context, version: 0, listeners: new Set() }),
    // The holder is created once; its `current` follows the input each render.
    [],
  );
  holder.current = input.context;
  // The task and page facts changed: node views show the new ones.
  useEffect(() => {
    holder.version += 1;
    for (const listener of holder.listeners) listener();
  }, [holder, input.contextKey]);
  const editableRef = useRef(input.editable);
  editableRef.current = input.editable;
  const initialRef = useRef(input.initial);
  initialRef.current = input.initial;
  const onDraftsRef = useRef(input.onDrafts);
  onDraftsRef.current = input.onDrafts;

  const live = input.live ?? null;
  const onTypingRef = useRef(input.onTyping);
  onTypingRef.current = input.onTyping;
  const extensions = useMemo(() => {
    const options = {
      context: holder,
      placeholder: input.placeholder,
      emptyPlaceholder: input.emptyPlaceholder,
    };
    return live
      ? [
          ...createDocExtensions({ ...options, live: true }),
          ...liveExtensions(live),
        ]
      : createDocExtensions(options);
  }, [holder, input.placeholder, input.emptyPlaceholder, live]);

  const editor = useEditor(
    {
      extensions,
      content:
        input.ready && !live ? draftsToDoc(initialRef.current) : undefined,
      editable: input.editable,
      immediatelyRender: false,
      shouldRerenderOnTransaction: false,
      editorProps: {
        // A function, so setEditable re-reads it: a read-only page is announced as read-only.
        attributes: (): Record<string, string> => ({
          class: "outline-none [&.resize-cursor]:cursor-col-resize",
          role: "textbox",
          "aria-multiline": "true",
          "aria-label": input.label,
          spellcheck: "true",
          ...(editableRef.current ? {} : { "aria-readonly": "true" }),
        }),
      },
      onUpdate: ({ editor: current, transaction }) => {
        if (!transaction.docChanged) return;
        // The meta y-tiptap puts on a change that came from the shared document.
        if (live && !transaction.getMeta("y-sync$")) onTypingRef.current?.();
        onDraftsRef.current(docToDrafts(current.getJSON()));
      },
    },
    [input.pageId, input.ready, extensions],
  );

  useEffect(() => {
    editor?.setEditable(input.editable);
  }, [editor, input.editable]);

  const currentDrafts = useCallback(
    () => (editor && !editor.isDestroyed ? docToDrafts(editor.getJSON()) : []),
    [editor],
  );

  const applyDrafts = useCallback(
    (drafts: readonly BlockDraft[]) => {
      if (!editor || editor.isDestroyed) return;
      const { schema, doc } = editor.state;
      const current = docToDrafts(editor.getJSON());
      const nodes = draftsToDoc(drafts).content ?? [];
      // Upload placeholders are not blocks: they stay where they are.
      const stored: { offset: number; node: PmNode }[] = [];
      const waiting: PmNode[] = [];
      doc.forEach((node, offset) => {
        if (node.type.name === UPLOAD_PLACEHOLDER) waiting.push(node);
        else stored.push({ offset, node });
      });
      const sameOrder =
        current.length === drafts.length &&
        current.every((draft, index) => draft.id === drafts[index]?.id);
      const tr = editor.state.tr.setMeta("addToHistory", false);
      if (sameOrder) {
        // From the end, so earlier offsets stay valid.
        for (let index = current.length - 1; index >= 0; index -= 1) {
          if (
            draftEquals(
              current[index] as BlockDraft,
              drafts[index] as BlockDraft,
            )
          ) {
            continue;
          }
          const at = stored[index]?.offset as number;
          const old = stored[index]?.node as PmNode;
          tr.replaceWith(
            at,
            at + old.nodeSize,
            schema.nodeFromJSON(nodes[index]),
          );
        }
      } else {
        const { from } = editor.state.selection;
        const replacement = schema.nodeFromJSON(draftsToDoc(drafts)).content;
        tr.replaceWith(
          0,
          doc.content.size,
          waiting.length
            ? replacement.append(Fragment.from(waiting))
            : replacement,
        );
        const at = Math.min(from, tr.doc.content.size);
        tr.setSelection(TextSelection.near(tr.doc.resolve(at)));
      }
      if (tr.docChanged) editor.view.dispatch(tr);
    },
    [editor],
  );

  const updateBlockAttrs = useCallback(
    (blockId: string, attrs: Record<string, unknown>) => {
      if (!editor || editor.isDestroyed) return;
      editor.state.doc.forEach((node, offset) => {
        if (node.attrs.blockId !== blockId) return;
        editor.view.dispatch(
          editor.state.tr.setNodeMarkup(offset, undefined, {
            ...node.attrs,
            ...attrs,
          }),
        );
      });
    },
    [editor],
  );

  const finishUpload = useCallback<DocRichEditor["completeUpload"]>(
    (upload, attachment) => {
      if (editor) completeUpload(editor, upload, attachment);
    },
    [editor],
  );

  return {
    editor: input.ready ? editor : null,
    applyDrafts,
    completeUpload: finishUpload,
    currentDrafts,
    updateBlockAttrs,
  };
}
