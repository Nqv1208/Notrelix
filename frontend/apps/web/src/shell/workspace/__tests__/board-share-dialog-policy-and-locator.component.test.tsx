import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Board } from "@notrelix/work-management-core";

(
  globalThis as typeof globalThis & { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

const state = vi.hoisted(() => ({
  locale: "vi" as "vi" | "en",
  inviteGuest: vi.fn(),
  onCopyLink: null as null | (() => Promise<boolean>),
  view: null as null | { policy: string; canManage: boolean },
  canManage: true,
  onInvite: undefined as unknown,
  onChangeLevel: undefined as unknown,
  settings: undefined as undefined | { allowPublicSharing: boolean },
  toastError: vi.fn(),
  toastSuccess: vi.fn(),
}));

vi.mock("sonner", () => ({
  toast: { error: state.toastError, success: state.toastSuccess },
}));
vi.mock("@notrelix/i18n", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@notrelix/i18n")>()),
  useLocale: () => ({ locale: state.locale, setLocale: vi.fn(), locales: [] }),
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
  createUseWorkspaceSettings: () => () => ({ data: state.settings }),
  createUseWorkspaceMembers: () => () => ({ data: [] }),
}));
vi.mock("@notrelix/work-management-state", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@notrelix/work-management-state")>()),
  useBoardAccess: () => ({ access: { sources: [], myLevel: "manager" } }),
}));
vi.mock("@notrelix/work-management-web", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@notrelix/work-management-web")>()),
  // The surface is covered by its own interaction tests; here it only hands the host's callback over.
  BoardShareDialogSurface: (props: {
    view: { policy: string; canManage: boolean };
    onCopyLink: () => Promise<boolean>;
    onInvite?: unknown;
    onChangeLevel?: unknown;
  }) => {
    state.view = props.view;
    state.onInvite = props.onInvite;
    state.onChangeLevel = props.onChangeLevel;
    state.onCopyLink = props.onCopyLink;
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
    useWorkspaceTeams: () => ({ data: [] }),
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
      entries: [],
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
    inviteGuest: state.inviteGuest,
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

async function openDialog() {
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
  await act(async () => {
    root!.render(
      <BoardShareDialog
        workspaceId="ws 1"
        boardId="board-1"
        board={BOARD}
        open
        onClose={vi.fn()}
      />,
    );
  });
}

beforeEach(() => {
  state.toastError.mockReset();
  state.toastSuccess.mockReset();
  state.settings = undefined;
  state.canManage = true;
  state.onInvite = undefined;
  state.onChangeLevel = undefined;
  state.view = null;
  state.onCopyLink = null;
});

afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  root = null;
  host = null;
  vi.unstubAllGlobals();
});

describe("BoardShareDialog sharing policy", () => {
  it("UC-GOV-G07 hands the surface off while the workspace turned share links off", async () => {
    state.settings = { allowPublicSharing: false };
    await openDialog();
    expect(state.view?.policy).toBe("off");
  });

  it("UC-GOV-G07 hands the surface on once the workspace allows share links", async () => {
    state.settings = { allowPublicSharing: true };
    await openDialog();
    expect(state.view?.policy).toBe("on");
  });

  it("UC-GOV-G07 states no policy before the settings are read", async () => {
    await openDialog();
    expect(state.view?.policy).toBe("unknown");
  });
});

describe("BoardShareDialog copy link", () => {
  it("UC-GOV-G08 copies the app address of the Board, never a share link", async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    vi.stubGlobal("navigator", { clipboard: { writeText } });
    await openDialog();
    let copied = false;
    await act(async () => {
      copied = await state.onCopyLink!();
    });
    expect(copied).toBe(true);
    expect(writeText).toHaveBeenCalledWith(
      `${window.location.origin}/workspaces/ws%201/boards/board-1`,
    );
    expect(state.toastSuccess).toHaveBeenCalledTimes(1);
  });

  it("UC-GOV-G08 says so when the clipboard refuses", async () => {
    const writeText = vi.fn().mockRejectedValue(new Error("denied"));
    vi.stubGlobal("navigator", { clipboard: { writeText } });
    await openDialog();
    let copied = true;
    await act(async () => {
      copied = await state.onCopyLink!();
    });
    expect(copied).toBe(false);
    expect(state.toastError).toHaveBeenCalledTimes(1);
    expect(state.toastSuccess).not.toHaveBeenCalled();
  });
});

describe("BoardShareDialog projects the server", () => {
  it("UC-GOV-E12 gives the controls to a manager the server read says so for", async () => {
    await openDialog();
    expect(state.view?.canManage).toBe(true);
    expect(state.onInvite).toBeTypeOf("function");
    expect(state.onChangeLevel).toBeTypeOf("function");
  });

  it("UC-GOV-E12 lets the server's sharing read win over the local Manager level: no write is offered", async () => {
    // useBoardAccess above says the person is a manager; the sharing read says they are not.
    state.canManage = false;
    await openDialog();
    expect(state.view?.canManage).toBe(false);
    expect(state.onInvite).toBeUndefined();
    expect(state.onChangeLevel).toBeUndefined();
  });
});
