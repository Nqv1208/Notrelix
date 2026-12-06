import * as encoding from "lib0/encoding";
import * as syncProtocol from "y-protocols/sync";

/** Builds the Hocuspocus wire message for a document: [name][type]... */
export function syncMessage(
  docName: string,
  syncType: 0 | 1 | 2,
  payload: Uint8Array,
): Uint8Array {
  const e = encoding.createEncoder();
  encoding.writeVarString(e, docName);
  encoding.writeVarUint(e, 0);
  encoding.writeVarUint(e, syncType);
  encoding.writeVarUint8Array(e, payload);
  return encoding.toUint8Array(e);
}

export const updateMessage = (doc: string, update: Uint8Array) =>
  syncMessage(doc, syncProtocol.messageYjsUpdate as 2, update);

export function awarenessMessage(
  docName: string,
  body: Uint8Array,
): Uint8Array {
  const e = encoding.createEncoder();
  encoding.writeVarString(e, docName);
  encoding.writeVarUint(e, 1);
  encoding.writeVarUint8Array(e, body);
  return encoding.toUint8Array(e);
}
