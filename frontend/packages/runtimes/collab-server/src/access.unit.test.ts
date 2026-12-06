import { describe, expect, it, vi } from "vitest";
import {
  AccessController,
  downgradeConnection,
  parseAccessSignal,
  revokeConnection,
} from "./access";
import { createMetrics } from "./metrics";

const log = { info() {}, warn() {}, error() {} };
function conn(
  userId: string,
  workspaceId = "ws-1",
  mode: "edit" | "view" = "edit",
) {
  const calls: string[] = [];
  return {
    calls,
    readOnly: mode === "view",
    context: { userId, workspaceId, mode },
    close: vi.fn((e: { code?: number; reason?: string }) =>
      calls.push(
        `doc-close:${e.reason}:readOnly=${(conn as unknown as { readOnly: boolean }).readOnly}`,
      ),
    ),
    webSocket: {
      close: vi.fn((code: number, reason: string) =>
        calls.push(`ws-close:${code}:${reason}`),
      ),
    },
  };
}
function setup(result: { revoked: string[]; downgraded: string[] }) {
  const a = conn("alice"),
    b = conn("bob"),
    c = conn("alice");
  const doc = {
    name: "p1",
    connections: new Map([
      [a, { clients: new Set([1]) }],
      [b, { clients: new Set([2]) }],
      [c, { clients: new Set([3]) }],
    ]),
  };
  const other = {
    name: "p2",
    connections: new Map([[conn("zed", "ws-2"), { clients: new Set([9]) }]]),
  };
  const recheck = vi.fn(async () => result);
  const access = new AccessController({
    documents: () =>
      new Map([
        ["p1", doc],
        ["p2", other],
      ]) as never,
    api: { recheck } as never,
    metrics: createMetrics(),
    log,
  });
  return { a, b, c, recheck, access };
}

describe("revocation primitive", () => {
  it("sets readOnly first, then closes the document connection, then the socket with 4403", () => {
    const order: string[] = [];
    const c = {
      _ro: false,
      get readOnly() {
        return this._ro;
      },
      set readOnly(v: boolean) {
        this._ro = v;
        order.push("readOnly");
      },
      context: { userId: "u" },
      close: () => order.push("doc-close"),
      webSocket: {
        close: (code: number, reason: string) =>
          order.push(`ws:${code}:${reason}`),
      },
    };
    revokeConnection(c as never);
    expect(order).toEqual(["readOnly", "doc-close", "ws:4403:no-access"]);
  });

  it("a downgrade only sets readOnly and does not close", () => {
    const c = conn("u");
    downgradeConnection(c as never, undefined);
    expect(c.readOnly).toBe(true);
    expect(c.close).not.toHaveBeenCalled();
    expect(c.webSocket.close).not.toHaveBeenCalled();
  });
});

describe("AccessController", () => {
  it("makes one recheck call per page with the unique user ids", async () => {
    const { access, recheck } = setup({ revoked: [], downgraded: [] });
    await access.recheckAll();
    expect(recheck).toHaveBeenCalledTimes(2); // p1 and p2, not one per connection
    expect(recheck).toHaveBeenCalledWith("p1", ["alice", "bob"]);
  });

  it("revokes every connection of a revoked user and downgrades the downgraded one", async () => {
    const { access, a, b, c } = setup({
      revoked: ["alice"],
      downgraded: ["bob"],
    });
    await access.recheckPage("p1");
    expect(a.webSocket.close).toHaveBeenCalledWith(4403, "no-access");
    expect(c.webSocket.close).toHaveBeenCalledWith(4403, "no-access");
    expect(b.readOnly).toBe(true);
    expect(b.close).not.toHaveBeenCalled();
  });

  it("a Page signal with a subject rechecks only that user on that page", async () => {
    const { access, recheck } = setup({ revoked: [], downgraded: [] });
    await access.handleSignal({
      resourceKind: "Page",
      resourceId: "p1",
      workspaceId: "ws-1",
      subjectUserId: "bob",
    });
    expect(recheck).toHaveBeenCalledOnce();
    expect(recheck).toHaveBeenCalledWith("p1", ["bob"]);
  });

  it("a Page signal without subject rechecks everyone on that page, other pages untouched", async () => {
    const { access, recheck } = setup({ revoked: [], downgraded: [] });
    await access.handleSignal({
      resourceKind: "Page",
      resourceId: "P1",
      workspaceId: "ws-1",
      subjectUserId: null,
    });
    expect(recheck).toHaveBeenCalledWith("p1", ["alice", "bob"]);
    expect(recheck).toHaveBeenCalledTimes(1);
  });

  it("a Workspace signal rechecks the pages of that workspace only; unknown kinds are ignored", async () => {
    const { access, recheck } = setup({ revoked: [], downgraded: [] });
    await access.handleSignal({
      resourceKind: "Workspace",
      resourceId: "ws-2",
      workspaceId: "ws-2",
      subjectUserId: null,
    });
    expect(recheck).toHaveBeenCalledWith("p2", ["zed"]);
    await access.handleSignal({
      resourceKind: "Board",
      resourceId: "p1",
      workspaceId: "ws-1",
      subjectUserId: null,
    });
    expect(recheck).toHaveBeenCalledTimes(1);
  });

  it("a failing recheck does not revoke anyone", async () => {
    const { access, a } = setup({ revoked: [], downgraded: [] });
    (access as unknown as { api: { recheck: unknown } }).api.recheck =
      async () => {
        throw new Error("down");
      };
    await access.recheckPage("p1");
    expect(a.webSocket.close).not.toHaveBeenCalled();
  });
});

describe("parseAccessSignal", () => {
  it("parses camelCase JSON and rejects junk", () => {
    expect(
      parseAccessSignal(
        '{"resourceKind":"Page","resourceId":"x","workspaceId":"w","subjectUserId":null}',
      ),
    ).toMatchObject({ resourceKind: "Page", subjectUserId: null });
    expect(parseAccessSignal("nope")).toBeNull();
    expect(parseAccessSignal('{"a":1}')).toBeNull();
  });
});
