import { getSchema } from "@tiptap/core";
import {
  blocksFromWire,
  draftOfBlock,
  encodeContent,
  encodeProperties,
  type BlockDraft,
  type BlockWireDto,
} from "@notrelix/docs-core";
import { toProducerBlockType } from "@notrelix/docs-state/block-mapper";
import { docPageCopy } from "../components/doc-page.copy";
import { docToDrafts, draftsToDoc } from "../editor/block-mapping";
import {
  createDocExtensions,
  type ContextHolder,
  type DocEditorContext,
} from "../editor/extensions";

/**
 * Headless entry of the document schema for the live co-editing sidecar (and,
 * next slice, the editor binding). It builds the schema from the real editor
 * extensions without an editor, a DOM or React rendering: node views are never
 * instantiated. The editor itself does not import this file.
 *
 * Bump `COLLAB_SCHEMA_VERSION` whenever the schema changes in a way an older
 * bundle cannot represent. The sidecar refuses any ticket whose version is not
 * exactly equal (a mismatch would delete nodes from the shared document).
 */
export const COLLAB_SCHEMA_VERSION = 1;

/** Name of the Y.XmlFragment that holds the page's blocks. */
export const COLLAB_FRAGMENT = "blocks";

const holder: ContextHolder = {
  current: {
    copy: docPageCopy("en"),
    readOnly: false,
    // Node views are never rendered here, so these are never called.
    resolveTask: (() =>
      undefined) as unknown as DocEditorContext["resolveTask"],
    viewOf: () => undefined,
  },
  version: 0,
  listeners: new Set(),
};

let schema: ReturnType<typeof getSchema> | undefined;

export function getCollabSchema() {
  schema ??= getSchema(
    createDocExtensions({
      context: holder,
      placeholder: "",
      emptyPlaceholder: "",
    }),
  );
  return schema;
}

/** Editor JSON of the page's blocks as the REST blocks list sends them. */
export function wireBlocksToDoc(dtos: readonly BlockWireDto[]) {
  return draftsToDoc(blocksFromWire(dtos).map(draftOfBlock));
}

/**
 * The page's blocks in the wire shape of a block write, in document order. A
 * block this schema cannot represent carries its id only, so the server keeps
 * the stored one.
 */
export function docToWireBlocks(doc: Parameters<typeof docToDrafts>[0]) {
  return docToDrafts(doc).map((draft) =>
    draft.type === "unsupported"
      ? { id: draft.id }
      : {
          id: draft.id,
          type: toProducerBlockType(draft.type),
          content: encodeContent(draft),
          properties: encodeProperties(draft),
        },
  );
}

export { docToDrafts, draftsToDoc };
export type { BlockDraft, BlockWireDto };
