import * as Y from "yjs";
import {
  prosemirrorJSONToYXmlFragment,
  yXmlFragmentToProsemirrorJSON,
} from "@tiptap/y-tiptap";
import {
  COLLAB_FRAGMENT,
  COLLAB_SCHEMA_VERSION,
  docToDrafts,
  docToWireBlocks,
  draftsToDoc,
  getCollabSchema,
  wireBlocksToDoc,
  type BlockDraft,
  type BlockWireDto,
} from "@notrelix/docs-web/collab-schema";

export { COLLAB_FRAGMENT, COLLAB_SCHEMA_VERSION, docToDrafts, getCollabSchema };

function encodeDoc(json: ReturnType<typeof draftsToDoc>): Uint8Array {
  const doc = new Y.Doc();
  prosemirrorJSONToYXmlFragment(
    getCollabSchema(),
    json,
    doc.getXmlFragment(COLLAB_FRAGMENT),
  );
  const update = Y.encodeStateAsUpdate(doc);
  doc.destroy();
  return update;
}

export const seedUpdateFromDrafts = (drafts: readonly BlockDraft[]) =>
  encodeDoc(draftsToDoc(drafts));

/** The seed of a page: its blocks as the REST blocks list sends them. */
export const seedUpdateFromWire = (blocks: readonly BlockWireDto[]) =>
  encodeDoc(wireBlocksToDoc(blocks));

/**
 * Gives every top-level node its own block id. Two people splitting one block
 * at the same place leave the same id twice, and the rows need one per block.
 */
export function uniqueBlockIds(doc: Y.Doc, origin: unknown): void {
  const seen = new Set<string>();
  const repeated: Y.XmlElement[] = [];
  for (const node of doc.getXmlFragment(COLLAB_FRAGMENT).toArray()) {
    if (!(node instanceof Y.XmlElement)) continue;
    const id = node.getAttribute("blockId");
    if (typeof id === "string" && id && !seen.has(id)) seen.add(id);
    else repeated.push(node);
  }
  if (repeated.length)
    doc.transact(() => {
      for (const node of repeated)
        node.setAttribute("blockId", crypto.randomUUID());
    }, origin);
}

/** The blocks of the shared document as the projection sends them. */
export const wireBlocksOf = (doc: Y.Doc) =>
  docToWireBlocks(
    yXmlFragmentToProsemirrorJSON(doc.getXmlFragment(COLLAB_FRAGMENT)),
  );
