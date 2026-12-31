import { Editor } from "@tiptap/core";
import { Collaboration } from "@tiptap/extension-collaboration";
import { describe, expect, it } from "vitest";
import * as Y from "yjs";
import { docPageCopy } from "../../components/doc-page.copy";
import { docToDrafts, draftsToDoc } from "../block-mapping";
import { createDocExtensions } from "../extensions";

const context = {
  current: {
    copy: docPageCopy("en"),
    readOnly: false,
    resolveTask: (() => undefined) as never,
    viewOf: () => undefined,
  },
  version: 0,
  listeners: new Set<() => void>(),
};

const editorOn = (document: Y.Doc) =>
  new Editor({
    extensions: [
      ...createDocExtensions({
        context,
        placeholder: "",
        emptyPlaceholder: "",
        live: true,
      }),
      Collaboration.configure({ document, field: "blocks" }),
    ],
  });

const sync = (from: Y.Doc, to: Y.Doc) =>
  Y.applyUpdate(to, Y.encodeStateAsUpdate(from, Y.encodeStateVector(to)));

describe("the editor bound to a shared document", () => {
  it("merges offline typing of two people in one block and keeps its id", () => {
    const a = new Y.Doc();
    const b = new Y.Doc();
    // Seeded elsewhere, as the sidecar does: not part of anyone's undo.
    const seed = new Y.Doc();
    const seeder = editorOn(seed);
    seeder.commands.setContent(
      draftsToDoc([
        {
          id: "block-1",
          type: "paragraph",
          content: { v: 1, runs: [{ text: "seed", marks: [] }] },
          properties: {},
        },
      ]),
    );
    sync(seed, a);
    sync(seed, b);
    seeder.destroy();
    const first = editorOn(a);
    const second = editorOn(b);

    first.commands.insertContentAt(1, "A-");
    second.commands.insertContentAt(5, "-B");
    sync(a, b);
    sync(b, a);

    for (const editor of [first, second]) {
      const drafts = docToDrafts(editor.getJSON());
      expect(drafts.map((draft) => draft.id)).toEqual(["block-1"]);
      expect(drafts[0]?.content.runs[0]?.text).toBe("A-seed-B");
    }

    // Undo takes back only the caller's own typing.
    first.commands.undo();
    sync(a, b);
    expect(docToDrafts(second.getJSON())[0]?.content.runs[0]?.text).toBe(
      "seed-B",
    );
    first.destroy();
    second.destroy();
  });
});
