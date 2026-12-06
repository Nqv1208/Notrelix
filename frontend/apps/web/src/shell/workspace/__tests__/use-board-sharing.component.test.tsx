import { act, type ReactNode } from "react";
import { createRoot, type Root } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, describe, expect, it, vi } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import {
  MockStore,
  createMockFetch,
  defaultConfig,
  mockIds,
} from "@notrelix/dev-mock-backend";
import { useBoardSharing } from "../use-board-sharing";

(
  globalThis as typeof globalThis & { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

const runtime = vi.hoisted(() => ({ api: null as unknown }));
vi.mock("@notrelix/runtime-web", () => ({
  useAppRuntime: () => ({ api: runtime.api }),
}));

const BOARD = mockIds.boards.erp;
const WORKSPACE = "mock-workspace-primary";

let root: Root | null = null;
let host: HTMLDivElement | null = null;

afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  root = null;
  host = null;
});

const INVITATIONS = [
  {
    id: "inv-own",
    email: "khach@doitac-erp.vn",
    level: "Viewer",
    invitedBy: "me",
    invitedByName: "Nguyễn Thu Hà",
    expiresAt: "2026-11-26T00:00:00Z",
    issuedByYou: true,
    canManage: true,
  },
  {
    id: "inv-other",
    email: "ketoan@doitac-erp.vn",
    level: "Viewer",
    invitedBy: "phuc",
    invitedByName: "Lê Hoàng Phúc",
    expiresAt: "2026-11-24T00:00:00Z",
    issuedByYou: false,
    canManage: true,
  },
  {
    id: "inv-locked",
    email: "ke@doitac-erp.vn",
    level: "Viewer",
    invitedBy: "phuc",
    invitedByName: "Lê Hoàng Phúc",
    expiresAt: "2026-11-24T00:00:00Z",
    issuedByYou: false,
    canManage: false,
  },
];

function renderSharing(options: { failFirstRead?: boolean } = {}) {
  const store = new MockStore({ ...defaultConfig });
  const requests: string[] = [];
  const bodies: Record<string, unknown> = {};
  const mockFetch = createMockFetch(store);
  let failures = options.failFirstRead ? 1 : 0;
  runtime.api = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: async (input, init) => {
      const path = new URL(String(input instanceof Request ? input.url : input))
        .pathname;
      if (failures > 0 && path.endsWith(`/boards/${BOARD}/sharing`)) {
        failures -= 1;
        return new Response(null, { status: 500 });
      }
      const method = init?.method ?? "GET";
      requests.push(`${method} ${path}`);
      if (typeof init?.body === "string")
        bodies[`${method} ${path}`] = JSON.parse(init.body);
      // The mock backend has no resource-invitation operations: this read and its writes are answered here.
      if (path.includes("/invitations")) {
        return method === "GET" && path.endsWith("/invitations")
          ? new Response(JSON.stringify(INVITATIONS), {
              status: 200,
              headers: { "Content-Type": "application/json" },
            })
          : new Response(null, { status: 204 });
      }
      return mockFetch(input, init);
    },
  });
  const result: { current: ReturnType<typeof useBoardSharing> } = {
    current: undefined as never,
  };
  function Probe() {
    result.current = useBoardSharing(WORKSPACE, BOARD, true);
    return null;
  }
  const queries = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  const wrap = (children: ReactNode) => (
    <QueryClientProvider client={queries}>{children}</QueryClientProvider>
  );
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
  act(() => root!.render(wrap(<Probe />)));
  return { result, requests, bodies, store };
}

async function settled(check: () => boolean) {
  for (let attempt = 0; attempt < 50 && !check(); attempt += 1)
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 10));
    });
  expect(check()).toBe(true);
}

describe("useBoardSharing", () => {
  it("is loading until the read answers, then ready", async () => {
    const { result } = renderSharing();
    expect(result.current.loading).toBe(true);
    await settled(() => result.current.data !== null);
    expect(result.current.loading).toBe(false);
    expect(result.current.failed).toBe(false);
  });

  it("reports a failed read and recovers when it is read again", async () => {
    const { result } = renderSharing({ failFirstRead: true });
    await settled(() => result.current.failed);
    expect(result.current.data).toBeNull();
    act(() => result.current.reload());
    await settled(() => result.current.data !== null);
    expect(result.current.failed).toBe(false);
  });

  it("reads the Board's sharing from the producer and maps it", async () => {
    const { result } = renderSharing();
    await settled(() => result.current.data !== null);
    const data = result.current.data!;
    expect(data).toMatchObject({
      canManage: true,
      entriesDisclosed: true,
      visibility: "Workspace",
    });
    expect(data.entries.map((entry) => entry.name)).toContain("Đặng Minh Tuấn");
    expect(data.entries.find((entry) => entry.kind === "guest")).toMatchObject({
      level: "viewer",
      levelCapped: false,
    });
  });

  it("changes a Team's level with the grant operation and reads it back", async () => {
    const { result, requests } = renderSharing();
    await settled(() => result.current.data !== null);
    await act(async () => {
      await result.current.changeLevel("mock-team-erp-accounting", "editor");
    });
    expect(requests).toContain(
      `POST /api/v1/resources/work-management.board/${BOARD}/permissions`,
    );
    await settled(
      () =>
        result.current.data?.entries.find(
          (entry) => entry.id === "mock-team-erp-accounting",
        )?.level === "editor",
    );
  });

  it("UC-GOV-D02 gives a Team a level with the grant operation as a Team subject and reads it back", async () => {
    const { result, requests } = renderSharing();
    await settled(() => result.current.data !== null);
    await act(async () => {
      await result.current.inviteTeam("mock-team-erp-engineers", "editor");
    });
    expect(requests).toContain(
      `POST /api/v1/resources/work-management.board/${BOARD}/permissions`,
    );
    await settled(
      () =>
        result.current.data?.entries.find(
          (entry) => entry.id === "mock-team-erp-engineers",
        )?.kind === "team",
    );
  });

  it("removes a grant with Revoke and a membership with RemoveMember", async () => {
    const { result, requests } = renderSharing();
    await settled(() => result.current.data !== null);
    await act(async () => {
      await result.current.remove("mock-user-erp-tuan");
    });
    expect(
      requests.some((request) =>
        request.startsWith(
          `DELETE /api/v1/resources/work-management.board/${BOARD}/permissions/`,
        ),
      ),
    ).toBe(true);
    await act(async () => {
      await result.current.makePrivate(["mock-user-erp-quan"], false);
    });
    await settled(
      () =>
        result.current.data?.entries.some(
          (entry) => entry.id === "mock-user-erp-quan",
        ) ?? false,
    );
    await act(async () => {
      await result.current.remove("mock-user-erp-quan");
    });
    expect(requests).toContain(
      `DELETE /api/v1/boards/${BOARD}/members/mock-user-erp-quan`,
    );
    await settled(
      () =>
        !(
          result.current.data?.entries.some(
            (entry) => entry.id === "mock-user-erp-quan",
          ) ?? true
        ),
    );
  });

  it("makes the Board Private in one call with the chosen people", async () => {
    const { result, requests } = renderSharing();
    await settled(() => result.current.data !== null);
    await act(async () => {
      await result.current.makePrivate(["mock-user-erp-quan"], false);
    });
    expect(requests).toContain(`POST /api/v1/boards/${BOARD}/sharing/private`);
    await settled(() => result.current.data?.visibility === "Private");
  });

  it("UC-WM-A19 invites a guest by email at Viewer with the resource endpoint and reads the pending list again", async () => {
    const { result, requests, bodies } = renderSharing();
    await settled(() => result.current.pendingInvitations.length === 3);
    const reads = () =>
      requests.filter(
        (request) =>
          request ===
          `GET /api/v1/resources/work-management.board/${BOARD}/invitations`,
      ).length;
    const before = reads();
    await act(async () => {
      await result.current.inviteGuest("moi@doitac-erp.vn");
    });
    const post = `POST /api/v1/resources/work-management.board/${BOARD}/invitations`;
    expect(requests).toContain(post);
    expect(bodies[post]).toEqual({
      email: "moi@doitac-erp.vn",
      level: "Viewer",
    });
    await settled(() => reads() > before);
  });

  it("UC-WM-A20 maps who may manage each pending invitation", async () => {
    const { result } = renderSharing();
    await settled(() => result.current.pendingInvitations.length === 3);
    expect(
      result.current.pendingInvitations.map((row) => [
        row.id,
        row.issuedByYou,
        row.canManage,
      ]),
    ).toEqual([
      ["inv-own", true, true],
      ["inv-other", false, true],
      ["inv-locked", false, false],
    ]);
  });

  it("UC-WM-A20 resends and revokes the issuer's own invitation with the resource endpoints", async () => {
    const { result, requests } = renderSharing();
    await settled(() => result.current.pendingInvitations.length === 3);
    await act(async () => {
      await result.current.resendInvitation("inv-own");
      await result.current.revokeInvitation("inv-own");
    });
    expect(requests).toContain(
      `POST /api/v1/resources/work-management.board/${BOARD}/invitations/inv-own/resend`,
    );
    expect(requests).toContain(
      `DELETE /api/v1/resources/work-management.board/${BOARD}/invitations/inv-own`,
    );
  });

  it("UC-WM-A20 resends and cancels another person's invitation with the workspace endpoints", async () => {
    const { result, requests } = renderSharing();
    await settled(() => result.current.pendingInvitations.length === 3);
    await act(async () => {
      await result.current.resendInvitation("inv-other");
      await result.current.revokeInvitation("inv-other");
    });
    expect(requests).toContain(
      `POST /api/v1/workspaces/${WORKSPACE}/invitations/inv-other/resend`,
    );
    expect(requests).toContain(
      `DELETE /api/v1/workspaces/${WORKSPACE}/invitations/inv-other`,
    );
    expect(
      requests.some(
        (request) =>
          request.includes(`/invitations/inv-other`) &&
          request.includes("/resources/"),
      ),
    ).toBe(false);
  });
});
