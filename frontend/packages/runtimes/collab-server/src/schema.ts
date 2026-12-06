import * as Y from "yjs";
import { prosemirrorJSONToYXmlFragment } from "@tiptap/y-tiptap";
import {
  COLLAB_FRAGMENT,
  COLLAB_SCHEMA_VERSION,
  docToDrafts,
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
