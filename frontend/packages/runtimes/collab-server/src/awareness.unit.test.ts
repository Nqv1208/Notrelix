import { describe, expect, it } from "vitest";
import { rewriteAwareness } from "./awareness";

const editor = {
  userId: "u1",
  displayName: "Ann",
  color: "#111",
  readOnly: false,
};

describe("rewriteAwareness", () => {
  it("replaces the user with ticket values and keeps only cursor and selection", () => {
    const states = new Map<number, Record<string, unknown>>([
      [
        1,
        {
          user: { name: "ROOT", color: "#000" },
          cursor: { anchor: 1, head: 2 },
          selection: { a: 1 },
          evil: "x",
          __proto__x: 1,
        },
      ],
    ]);
    rewriteAwareness({
      states,
      removedClients: new Set(),
      identity: editor,
      ownerOf: () => undefined,
    });
    expect(states.get(1)).toEqual({
      user: { name: "Ann", color: "#111" },
      cursor: { anchor: 1, head: 2 },
      selection: { a: 1 },
    });
  });

  it("publishes nothing for a read-only connection", () => {
    const states = new Map<number, Record<string, unknown>>([
      [1, { cursor: {} }],
    ]);
    const removed = new Set([2]);
    rewriteAwareness({
      states,
      removedClients: removed,
      identity: { ...editor, readOnly: true },
      ownerOf: () => undefined,
    });
    expect(states.size).toBe(0);
    expect(removed.size).toBe(0);
  });

  it("drops entries that belong to another user's client id", () => {
    const states = new Map<number, Record<string, unknown>>([
      [7, { cursor: {} }],
    ]);
    rewriteAwareness({
      states,
      removedClients: new Set(),
      identity: editor,
      ownerOf: () => "someone-else",
    });
    expect(states.size).toBe(0);
  });

  it("drops an oversized cursor", () => {
    const states = new Map<number, Record<string, unknown>>([
      [1, { cursor: { blob: "x".repeat(5000) } }],
    ]);
    rewriteAwareness({
      states,
      removedClients: new Set(),
      identity: editor,
      ownerOf: () => undefined,
    });
    expect(states.get(1)).toEqual({ user: { name: "Ann", color: "#111" } });
  });
});
