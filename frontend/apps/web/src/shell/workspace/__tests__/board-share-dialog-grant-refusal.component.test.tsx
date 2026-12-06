import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Board } from "@notrelix/work-management-core";

(
  globalThis as typeof globalThis & { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

const state = vi.hoisted(() => ({
  locale: "vi" as "vi" | "en",
  invite: vi.fn(),
  onInvite: null as
    | null
    | ((
        id: string,
        level: "view" | "comment" | "edit" | "manage",
      ) => Promise<boolean>),
  toastError: vi.fn(),
}));

vi.mock("sonner", () => ({
  toast: { error: state.toastError, success: vi.fn() },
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
  createUseWorkspaceSettings: () => () => ({ data: undefined }),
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
    onInvite?: (
      id: string,
      level: "view" | "comment" | "edit" | "manage",
    ) => Promise<boolean>;
  }) => {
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
      canManage: true,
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
    invite: state.invite,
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

const BOARD_ID = "board-1";

async function grantRefusedWith(failure: unknown, locale: "vi" | "en") {
  state.locale = locale;
  state.invite.mockRejectedValue(failure);
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
  await act(async () => {
    root!.render(
      <BoardShareDialog
        workspaceId="ws-1"
        boardId={BOARD_ID}
        board={BOARD}
        open
        onClose={vi.fn()}
      />,
    );
  });
  expect(state.onInvite).not.toBeNull();
  let given = true;
  await act(async () => {
    given = await state.onInvite!("person-1", "edit");
  });
  expect(given).toBe(false);
  const [title, options] = state.toastError.mock.calls[0]!;
  return { title: title as string, description: options.description as string };
}

const rule = (ruleCode: string) => ({
  kind: "unknown",
  status: 422,
  details: {
    errorCode: "business_rule.violation",
    ruleCode,
    detail: "The producer's English sentence.",
  },
});

beforeEach(() => {
  state.toastError.mockReset();
  state.onInvite = null;
});

afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  root = null;
  host = null;
});

describe("BoardShareDialog grant refused (UC-GOV-D06)", () => {
  it("says a level above the granter's own is not allowed, in English", async () => {
    const toast = await grantRefusedWith(
      { kind: "forbidden", status: 403, details: {} },
      "en",
    );
    expect(toast.title).toBe("Couldn't change the permission.");
    expect(toast.description).toContain("You can't give this access");
  });

  it("says the board is gone", async () => {
    const toast = await grantRefusedWith(
      { kind: "not_found", status: 404, details: {} },
      "en",
    );
    expect(toast.description).toBe("This board is no longer available to you.");
  });

  it("names a person who left the workspace, in Vietnamese, not the producer's English", async () => {
    const toast = await grantRefusedWith(
      rule("PermissionSubjectMustBelongToWorkspace"),
      "vi",
    );
    expect(toast.description).toContain("không còn trong workspace");
  });

  it("explains a viewer's cap", async () => {
    const toast = await grantRefusedWith(
      rule("Governance_ResourcePermission_ViewerRoleCapsGrant"),
      "en",
    );
    expect(toast.description).toContain("can only view");
  });

  it("keeps the producer's own sentence for a rule it does not name", async () => {
    const toast = await grantRefusedWith(rule("Some_Other_Rule"), "en");
    expect(toast.description).toBe("The producer's English sentence.");
  });
});
