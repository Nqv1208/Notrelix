export interface AwarenessIdentity {
  userId: string;
  displayName: string;
  color: string;
  readOnly: boolean;
}

const MAX_FIELD_JSON = 2048;
const fieldOk = (v: unknown) =>
  v !== null &&
  typeof v === "object" &&
  JSON.stringify(v).length <= MAX_FIELD_JSON;

/**
 * Rewrites an inbound awareness update in place: identity comes from the
 * ticket, only cursor, selection and the typing flag survive, read-only connections publish
 * nothing, and a connection cannot speak for another user's client id.
 */
export function rewriteAwareness(input: {
  states: Map<number, Record<string, unknown>>;
  removedClients: Set<number>;
  identity: AwarenessIdentity | undefined;
  ownerOf: (clientId: number) => string | undefined;
}): void {
  const { states, removedClients, identity, ownerOf } = input;
  if (!identity || identity.readOnly) {
    states.clear();
    removedClients.clear();
    return;
  }
  for (const id of [...removedClients]) {
    const owner = ownerOf(id);
    if (owner && owner !== identity.userId) removedClients.delete(id);
  }
  for (const [clientId, state] of [...states]) {
    const owner = ownerOf(clientId);
    if (owner && owner !== identity.userId) {
      states.delete(clientId);
      continue;
    }
    const next: Record<string, unknown> = {
      user: { name: identity.displayName, color: identity.color },
    };
    if (fieldOk(state.cursor)) next.cursor = state.cursor;
    if (fieldOk(state.selection)) next.selection = state.selection;
    if (typeof state.typing === "boolean") next.typing = state.typing;
    states.set(clientId, next);
  }
}
