import React from "react";
import { act } from "react-test-renderer";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { describe, expect, it, vi } from "vitest";
import { useAccountId } from "@notrelix/query";
import { Gate } from "../shell-frame";
import {
  ShellPortsProvider,
  type ShellApi,
  type ShellSession,
  type ShellSessionSnapshot,
} from "../ports";
import {
  WorkspaceProvider,
  useWorkspaces,
  type WorkspaceContextValue,
} from "../workspace-store";
import { createPreferencesStore } from "../preferences-storage";
import { byLabel, press, render, textOf, type Node } from "./render";

vi.mock("expo-router", () => ({
  Redirect: ({ href }: { href: string }) =>
    React.createElement("redirect", { href }),
  Stack: () => React.createElement("stack"),
  usePathname: () => "/home",
}));
const workHost = vi.hoisted(() => ({
  props: undefined as Record<string, unknown> | undefined,
}));
vi.mock("@notrelix/work-management-mobile", () => ({
  WorkHostProvider: (
    props: Record<string, unknown> & { children: React.ReactNode },
  ) => {
    workHost.props = props;
    return props.children;
  },
}));
const inboxRealtime = vi.hoisted(() => ({
  mounted: 0,
  accountId: "" as string,
}));
vi.mock("../../inbox", () => ({
  useInboxRealtime: () => {
    inboxRealtime.mounted += 1;
    // The real hook reads the Account scope and throws without one.
    inboxRealtime.accountId = useAccountId();
  },
}));
const chatMount = vi.hoisted(() => ({
  props: undefined as Record<string, unknown> | undefined,
}));
vi.mock("../chat-mount", () => ({
  ChatMount: (
    props: Record<string, unknown> & { children: React.ReactNode },
  ) => {
    chatMount.props = props;
    return props.children;
  },
}));
vi.mock("../workspace-drawer", () => ({ WorkspaceDrawer: () => null }));
vi.mock("../edge-swipe", () => ({
  EdgeSwipe: () => React.createElement("edge-swipe"),
}));
vi.mock("@react-native-community/netinfo", () => ({
  default: { addEventListener: () => () => {} },
}));

function session(snapshot: ShellSessionSnapshot) {
  const signOut = vi.fn(async () => {});
  const value: ShellSession = {
    getSnapshot: () => snapshot,
    subscribe: () => () => {},
    signOut,
  };
  return { value, signOut };
}

function memoryPrefs() {
  let file: string | null = null;
  return createPreferencesStore({
    readText: () => file,
    writeText: (t) => void (file = t),
  });
}

const signedIn: ShellSessionSnapshot = {
  status: "signedIn",
  user: { id: "u", name: "Hà", email: "ha@x.vn" },
};

async function mountGate(
  snapshot: ShellSessionSnapshot,
  api: ShellApi,
  prefs = memoryPrefs(),
  bootstrap?: () => Promise<unknown>,
) {
  const s = session(snapshot);
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  const withBootstrap: ShellApi = {
    get: ((path: string, options?: never) =>
      path === "/auth/bootstrap" && !bootstrap
        ? Promise.resolve({ accountId: "acc-1" })
        : bootstrap && path === "/auth/bootstrap"
          ? bootstrap()
          : api.get(path, options)) as ShellApi["get"],
  };
  const ui = render(
    <QueryClientProvider client={client}>
      <ShellPortsProvider
        ports={{ api: withBootstrap, client: {} as never, session: s.value }}
      >
        <Gate preferences={prefs} />
      </ShellPortsProvider>
    </QueryClientProvider>,
  );
  await settle();
  return { ...ui, signOut: s.signOut };
}

/** Lets queued promises and TanStack's notifications run. */
const settle = async () => {
  for (let i = 0; i < 4; i++) {
    await act(async () => {
      await new Promise((r) => setTimeout(r, 5));
    });
  }
};

const hasTag = (root: Node, tag: string) => root.findAll((n) => n.type === tag);

describe("route guard", () => {
  it("sends a signed-out person to sign-in and reads nothing", async () => {
    const get = vi.fn();
    const ui = await mountGate({ status: "signedOut", user: null }, { get });
    expect(hasTag(ui.root, "redirect")[0]!.props.href).toBe("/sign-in");
    expect(get).not.toHaveBeenCalled();
  });

  it("shows the loader while the session restores", async () => {
    const get = vi.fn();
    const ui = await mountGate({ status: "restoring", user: null }, { get });
    expect(textOf(ui.root as never)).toContain("Đang mở Notrelix");
    expect(hasTag(ui.root, "redirect")).toHaveLength(0);
    expect(get).not.toHaveBeenCalled();
  });

  it("opens the app (stack and edge swipe) once signed in with a workspace", async () => {
    const get = vi.fn(async () => [
      { id: "a", name: "Minh An Group", memberCount: 1 },
    ]);
    const ui = await mountGate(signedIn, { get: get as never });
    expect(hasTag(ui.root, "stack")).toHaveLength(1);
    expect(hasTag(ui.root, "edge-swipe")).toHaveLength(1);
    expect(workHost.props).toMatchObject({
      workspaceId: "a",
      viewer: { id: "u", name: "Hà" },
    });
    expect(chatMount.props).toMatchObject({
      workspaceId: "a",
      viewer: { id: "u", name: "Hà" },
    });
    expect(get).toHaveBeenCalledWith("/workspaces", expect.anything());
    expect(inboxRealtime.mounted).toBeGreaterThan(0);
  });

  it("gives the app its own Account, read from the session bootstrap, before anything account-scoped renders", async () => {
    const get = vi.fn(async () => [{ id: "a", name: "A" }]);
    await mountGate(signedIn, { get: get as never });
    expect(inboxRealtime.accountId).toBe("acc-1");
  });

  it("keeps the app closed and offers retry when the Account cannot be read", async () => {
    let fail = true;
    const get = vi.fn(async () => [{ id: "a", name: "A" }]);
    const ui = await mountGate(
      signedIn,
      { get: get as never },
      memoryPrefs(),
      async () => {
        if (fail) throw new Error("offline");
        return { accountId: "acc-1" };
      },
    );
    expect(textOf(ui.root as never)).toContain("Không mở được tài khoản");
    expect(hasTag(ui.root, "stack")).toHaveLength(0);
    fail = false;
    await press(byLabel(ui.root, "Thử lại")[0]!);
    await settle();
    expect(hasTag(ui.root, "stack")).toHaveLength(1);
  });

  it("offers sign-out when the person belongs to no Account", async () => {
    const ui = await mountGate(
      signedIn,
      { get: (async () => []) as never },
      memoryPrefs(),
      async () => ({ accountId: null }),
    );
    expect(textOf(ui.root as never)).toContain(
      "Tài khoản của bạn chưa sẵn sàng",
    );
    await press(byLabel(ui.root, "Đăng xuất")[0]!);
    expect(ui.signOut).toHaveBeenCalled();
  });

  it("says so and retries when the workspaces cannot be loaded", async () => {
    let fail = true;
    const get = vi.fn(async () => {
      if (fail) throw new Error("offline");
      return [{ id: "a", name: "A" }];
    });
    const ui = await mountGate(signedIn, { get: get as never });
    expect(textOf(ui.root as never)).toContain("Không tải được workspace");
    fail = false;
    await press(byLabel(ui.root, "Thử lại")[0]!);
    await settle();
    expect(hasTag(ui.root, "stack")).toHaveLength(1);
  });

  it("offers sign-out when the person belongs to no workspace", async () => {
    const ui = await mountGate(signedIn, { get: (async () => []) as never });
    expect(textOf(ui.root as never)).toContain("Bạn chưa thuộc workspace nào");
    await press(byLabel(ui.root, "Đăng xuất")[0]!);
    expect(ui.signOut).toHaveBeenCalled();
  });
});

describe("active workspace", () => {
  it("switches workspace for all queries and returns to that workspace's last tab", async () => {
    const prefs = memoryPrefs();
    prefs.write({ lastTab: { b: "chat" } });
    const api = {
      get: (async () => [
        { id: "a", name: "A" },
        { id: "b", name: "B" },
      ]) as never,
    };
    let ctx!: WorkspaceContextValue;
    const Probe = () => {
      ctx = useWorkspaces();
      return null;
    };
    const client = new QueryClient();
    render(
      <QueryClientProvider client={client}>
        <ShellPortsProvider
          ports={{ api, client: {} as never, session: session(signedIn).value }}
        >
          <WorkspaceProvider preferences={prefs}>
            <Probe />
          </WorkspaceProvider>
        </ShellPortsProvider>
      </QueryClientProvider>,
    );
    await settle();
    expect(ctx.active?.id).toBe("a");

    let href = "";
    act(() => {
      href = ctx.switchTo("b");
    });
    expect(ctx.active?.id).toBe("b");
    expect(href).toBe("/chat");
    expect(prefs.read().activeWorkspaceId).toBe("b");

    act(() => ctx.rememberTab("inbox"));
    expect(prefs.read().lastTab.b).toBe("inbox");
    expect(ctx.switchTo("a")).toBe("/home");
  });
});
