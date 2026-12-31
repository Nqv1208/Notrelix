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

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;
const NIL = "00000000-0000-0000-0000-000000000000";

/**
 * Gives a new id to every top-level node whose id repeats (two people split one
 * block at the same place) or was refused (another page holds it). Answers the
 * updates made, which the caller stores so every copy keeps the same ids.
 */
export function renameBlockIds(
  doc: Y.Doc,
  refused: ReadonlySet<string>,
  origin: unknown,
): Uint8Array[] {
  const banned = new Set([...refused].map((id) => id.toLowerCase()));
  const seen = new Set<string>();
  const stale: Y.XmlElement[] = [];
  for (const node of doc.getXmlFragment(COLLAB_FRAGMENT).toArray()) {
    if (!(node instanceof Y.XmlElement)) continue;
    // The API reads ids without regard to case and takes only GUIDs.
    const raw = node.getAttribute("blockId");
    const id = typeof raw === "string" ? raw.toLowerCase() : "";
    if (GUID.test(id) && id !== NIL && !seen.has(id) && !banned.has(id))
      seen.add(id);
    else stale.push(node);
  }
  const updates: Uint8Array[] = [];
  if (!stale.length) return updates;
  const keep = (update: Uint8Array) => updates.push(update);
  doc.on("update", keep);
  doc.transact(() => {
    for (const node of stale) node.setAttribute("blockId", crypto.randomUUID());
  }, origin);
  doc.off("update", keep);
  return updates;
}

/** The blocks of the shared document as the projection sends them. */
export const wireBlocksOf = (doc: Y.Doc) =>
  docToWireBlocks(
    yXmlFragmentToProsemirrorJSON(doc.getXmlFragment(COLLAB_FRAGMENT)),
  );
