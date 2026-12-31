import { Collaboration } from "@tiptap/extension-collaboration";
import { CollaborationCaret } from "@tiptap/extension-collaboration-caret";
import { renderLiveCaret, renderLiveSelection } from "./live-cursors";
import type { CollabSession } from "./use-collab-session";

/** The name of the shared fragment; `COLLAB_FRAGMENT` of the sidecar's schema. */
export const FRAGMENT = "blocks";

/** Binds an editor to a shared document with the others' cursors on it. */
export function liveExtensions({ doc, provider }: CollabSession) {
  return [
    Collaboration.configure({ document: doc, field: FRAGMENT }),
    CollaborationCaret.configure({
      provider,
      render: renderLiveCaret,
      selectionRender: renderLiveSelection,
    }),
  ];
}
