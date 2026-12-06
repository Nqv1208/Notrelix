import { describe, expect, it } from "vitest";
import * as Y from "yjs";
import { yXmlFragmentToProseMirrorRootNode } from "@tiptap/y-tiptap";
import {
  draftEquals,
  richText,
  type BlockDraft,
  type BlockType,
} from "@notrelix/docs-core";
import {
  COLLAB_FRAGMENT,
  COLLAB_SCHEMA_VERSION,
  docToDrafts,
  getCollabSchema,
  seedUpdateFromDrafts,
  seedUpdateFromWire,
} from "./schema";

const rich = richText([
  { text: "plain ", marks: [] },
  { text: "bold", marks: [{ type: "bold" }] },
  { text: " link", marks: [{ type: "link", href: "https://example.com" }] },
  { text: " red", marks: [{ type: "color", token: "danger" }] },
  { text: " @Ann", marks: [{ type: "mention", userId: "u-1" }] },
]);
const d = (
  id: string,
  type: BlockType,
  properties: BlockDraft["properties"] = {},
  content = richText([{ text: id, marks: [] }]),
): BlockDraft => ({ id, type, content, properties });

const fixtures: BlockDraft[] = [
  d("p", "paragraph", {}, rich),
  d("p2", "paragraph", { align: "center" }),
  d("h1", "heading_1"),
  d("b", "bulleted_list", {}, rich),
  d("n", "numbered_list"),
  d("t", "todo", { checked: true }),
  d("q", "quote"),
  d("c", "callout", { icon: "💡", tone: "warning" }),
  d(
    "code",
    "code",
    { language: "ts" },
    richText([{ text: "a\nb", marks: [] }]),
  ),
  d("tg", "toggle", { collapsed: true }),
  d("dv", "divider", {}, richText()),
  {
    id: "tbl",
    type: "table",
    content: richText(),
    properties: {
      table: {
        headerRow: true,
        colWidths: [120, null],
        rows: [
          [
            { runs: [{ text: "Name", marks: [{ type: "bold" }] }] },
            { runs: [{ text: "Owner", marks: [] }] },
          ],
          [{ runs: [{ text: "a", marks: [] }] }, { runs: [] }],
        ],
      },
    },
  },
];

function roundTrip(update: Uint8Array): BlockDraft[] {
  const doc = new Y.Doc();
  Y.applyUpdate(doc, update);
  const node = yXmlFragmentToProseMirrorRootNode(
    doc.getXmlFragment(COLLAB_FRAGMENT),
    getCollabSchema(),
  );
  return docToDrafts(node.toJSON());
}

describe("sidecar schema in plain Node", () => {
  it("builds the editor schema from the real extension set without a DOM", () => {
    expect(typeof document).toBe("undefined");
    const schema = getCollabSchema();
    expect(Object.keys(schema.nodes).length).toBeGreaterThanOrEqual(20);
    expect(Object.keys(schema.marks).length).toBeGreaterThanOrEqual(10);
    expect(COLLAB_SCHEMA_VERSION).toBe(1);
  });

  it("drafts -> Y.XmlFragment -> ProseMirror JSON -> drafts is the identity", () => {
    const out = roundTrip(seedUpdateFromDrafts(fixtures));
    expect(out).toHaveLength(fixtures.length);
    fixtures.forEach((f, i) =>
      expect(draftEquals(out[i]!, f), `${f.id}`).toBe(true),
    );
  });

  it("seeds from the REST wire shape (Heading1, ToDo, ...)", () => {
    const wire = [
      {
        id: "a",
        pageId: "p",
        type: "Heading1",
        content: { v: 1, runs: [{ text: "Title", marks: [] }] },
        properties: {},
        version: 1,
        createdAt: "2026-01-01T00:00:00Z",
      },
      {
        id: "b",
        pageId: "p",
        type: "ToDo",
        content: { v: 1, runs: [{ text: "ship", marks: [] }] },
        properties: { checked: true },
        version: 2,
        createdAt: "2026-01-01T00:00:00Z",
      },
    ];
    const out = roundTrip(seedUpdateFromWire(wire));
    expect(out.map((x) => [x.id, x.type])).toEqual([
      ["a", "heading_1"],
      ["b", "todo"],
    ]);
    expect(out[1]!.properties).toMatchObject({ checked: true });
  });
});
