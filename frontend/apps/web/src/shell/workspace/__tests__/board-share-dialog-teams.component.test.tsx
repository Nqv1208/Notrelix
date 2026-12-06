import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Board } from "@notrelix/work-management-core";

(
  globalThis as typeof globalThis & { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

type Candidate = { id: string; name: string; kind?: "person" | "team" };

const state = vi.hoisted(() => ({
  canManage: true,
  entries: [] as Record<string, unknown>[],
  teamsEnabled: [] as boolean[],
  candidates: undefined as undefined | Candidate[],
  onInvite: null as
    | null
    | ((
        id: string,
        level: "view" | "comment" | "edit" | "manage",
        kind?: "person" | "team",
      ) => Promise<boolean>),
  invite: vi.fn(),
  inviteTeam: vi.fn(),
  toastError: vi.fn(),
}));

vi.mock("sonner", () => ({
  toast: { error: state.toastError, success: vi.fn() },
}));
vi.mock("@notrelix/i18n", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@notrelix/i18n")>()),
  useLocale: () => ({ locale: "vi", setLocale: vi.fn(), locales: [] }),
}));
vi.mock("@notrelix/features-auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@notrelix/features-auth")>()),
  useCurrentUser: () => ({ id: "me" }),
}));
vi.mock("@notrelix/runtime-web", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@notrelix/runtime-web")>()),
  useAppRuntime: () => ({
    api: { api: {}, endpoints: { workspaces: {}, accounts: {} } },
  }),
}));
vi.mock("@notrelix/features-workspace/web", async (importOriginal) => ({
  ...(await importOriginal<
    typeof import("@notrelix/features-workspace/web")
  >()),
  createUseWorkspaceSettings: () => () => ({ data: undefined }),
  createUseWorkspaceMembers: () => () => ({
    data: [{ id: "u1", name: "Hà Thu", membership: "active" }],
  }),
}));
vi.mock("@notrelix/work-management-state", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@notrelix/work-management-state")>()),
  useBoardAccess: () => ({ access: { sources: [], myLevel: "manager" } }),
}));
vi.mock("@notrelix/work-management-web", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@notrelix/work-management-web")>()),
  // The surface is covered by its own interaction tests; here it only hands the host's props over.
  BoardShareDialogSurface: (props: {
    candidates?: Candidate[];
    onInvite?: typeof state.onInvite;
  }) => {
    state.candidates = props.candidates;
    state.onInvite = props.onInvite ?? null;
    return null;
  },
}));
vi.mock("@/providers/workspace-provider", () => ({
  useWorkspaceContext: () => ({ workspace: { name: "Notrelix" } }),
}));
vi.mock("../board-placement-bridge", () => ({
  useBoardPlacements: () => ({ data: [] }),
}));
vi.mock("../use-workspace-spaces", () => ({
  useSpaceHooks: () => ({
    useSpaceTree: () => ({ data: [] }),
    useWorkspaceTeams: (_workspaceId: string, enabled: boolean) => {
      state.teamsEnabled.push(enabled);
      return {
        data: [
          { id: "team-erp", name: "Kỹ sư ERP", memberCount: 4 },
          { id: "team-fin", name: "Kế toán", memberCount: 2 },
        ],
      };
    },
  }),
}));
vi.mock("../use-workspace-viewer", () => ({
  useWorkspaceViewer: () => ({ role: "member" }),
}));
vi.mock("@notrelix/features-governance/web", () => ({
  createUseWorkspaceCustomRoles: () => () => ({ roles: null }),
}));
vi.mock("../use-board-sharing", () => ({
  useBoardSharing: () => ({
    data: {
      canManage: state.canManage,
      entriesDisclosed: true,
      entries: state.entries,
      version: 1,
      visibility: "Workspace",
      peopleCount: 0,
      guestCount: 0,
      log: [],
      privateImpact: null,
      spaceName: null,
      spacePeople: null,
    },
    loading: false,
    failed: false,
    reload: vi.fn(),
    pendingInvitations: [],
    readPendingInvitations: () => [],
    invite: state.invite,
    inviteTeam: state.inviteTeam,
  }),
}));

import { BoardShareDialog } from "../board-share-dialog";

const BOARD = {
  id: "board-1",
  title: "ERP",
  visibility: "workspace",
  isArchived: false,
  members: [],
} as unknown as Board;

let root: Root | null = null;
let host: HTMLDivElement | null = null;

async function mount(open = true) {
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
  await act(async () => {
    root!.render(
      <BoardShareDialog
        workspaceId="ws-1"
        boardId="board-1"
        board={BOARD}
        open={open}
        onClose={vi.fn()}
      />,
    );
  });
}

beforeEach(() => {
  state.canManage = true;
  state.entries = [];
  state.teamsEnabled = [];
  state.candidates = undefined;
  state.onInvite = null;
  state.invite.mockReset().mockResolvedValue(undefined);
  state.inviteTeam.mockReset().mockResolvedValue(undefined);
  state.toastError.mockReset();
});

afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  root = null;
  host = null;
});

describe("BoardShareDialog Teams", () => {
  it("UC-GOV-D02 offers the workspace's Teams beside its people, as Teams", async () => {
    await mount();
    expect(state.candidates?.map((c) => [c.id, c.kind ?? "person"])).toEqual([
      ["u1", "person"],
      ["team-erp", "team"],
      ["team-fin", "team"],
    ]);
    expect(state.teamsEnabled.at(-1)).toBe(true);
  });

  it("UC-GOV-D02 does not offer a Team the Board is already shared with", async () => {
    state.entries = [
      {
        id: "team-fin",
        kind: "team",
        name: "Kế toán",
        email: null,
        you: false,
        owner: false,
        level: "viewer",
        levelCapped: false,
        source: "grant",
        permissionId: "perm-1",
        memberRole: null,
        spaceRole: null,
        teamPeople: 2,
        outsideSpace: false,
      },
    ];
    await mount();
    expect(state.candidates?.map((c) => c.id)).toEqual(["u1", "team-erp"]);
  });

  it("UC-GOV-D02 grants a picked Team with its own write and a picked person with the person write", async () => {
    await mount();
    await act(async () => {
      expect(await state.onInvite!("team-erp", "edit", "team")).toBe(true);
    });
    expect(state.inviteTeam).toHaveBeenCalledWith("team-erp", "editor");
    expect(state.invite).not.toHaveBeenCalled();

    await act(async () => {
      await state.onInvite!("u1", "view");
    });
    expect(state.invite).toHaveBeenCalledWith("u1", "viewer");
  });

  it("UC-GOV-D02 says so, keeps the field and offers nothing when the producer refuses the Team", async () => {
    state.inviteTeam.mockRejectedValue({ kind: "validation", status: 422 });
    await mount();
    let done = true;
    await act(async () => {
      done = await state.onInvite!("team-erp", "edit", "team");
    });
    expect(done).toBe(false);
    expect(state.toastError).toHaveBeenCalledTimes(1);
  });

  it("UC-GOV-D02 reads no Teams for a reader who may not manage sharing, and offers no add field", async () => {
    state.canManage = false;
    await mount();
    expect(state.teamsEnabled.every((enabled) => !enabled)).toBe(true);
    expect(state.onInvite).toBeNull();
  });
});
