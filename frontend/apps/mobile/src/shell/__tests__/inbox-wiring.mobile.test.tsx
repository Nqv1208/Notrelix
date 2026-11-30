import React from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { destinationForInboxTarget } from "../work-navigation";
import { render } from "./render";

const mocks = vi.hoisted(() => ({
  push: vi.fn(),
  openURL: vi.fn(),
  openDrawer: vi.fn(),
  props: undefined as
    | {
        onOpenTarget: (t: unknown) => void;
        onOpenOtherWorkspaces: () => void;
        header?: unknown;
      }
    | undefined,
}));

vi.mock("expo-router", () => ({ useRouter: () => ({ push: mocks.push }) }));
vi.mock("react-native", async (importOriginal) => ({
  ...(await importOriginal<typeof import("react-native")>()),
  Linking: { openURL: mocks.openURL },
}));
vi.mock("@notrelix/work-management-mobile", () => ({
  useWorkHost: () => ({ workspaceId: "ws 1" }),
}));
vi.mock("../drawer-context", () => ({
  useDrawer: () => ({ openDrawer: mocks.openDrawer }),
}));
vi.mock("../../config/env", () => ({
  env: { appUrl: "https://app.notrelix.test/" },
}));
vi.mock("../../inbox", () => ({
  InboxScreen: (props: NonNullable<typeof mocks.props>) => {
    mocks.props = props;
    return null;
  },
}));

import { InboxRoot } from "../roots/inbox-root";

const APP = "https://app.notrelix.test";

describe("where a notification opens", () => {
  it("opens an item, a board and a doc in the app, a chat on the web, and nothing for none", () => {
    expect(
      destinationForInboxTarget(
        { kind: "item", itemId: "i-1", boardId: "b-1" },
        APP,
        "ws 1",
      ),
    ).toEqual({
      kind: "route",
      href: { pathname: "/item/[id]", params: { id: "i-1" } },
    });
    expect(
      destinationForInboxTarget({ kind: "board", boardId: "b-2" }, APP, "ws 1"),
    ).toEqual({
      kind: "route",
      href: { pathname: "/board/[id]", params: { id: "b-2" } },
    });
    expect(
      destinationForInboxTarget({ kind: "doc", docId: "d-1" }, APP, "ws 1"),
    ).toEqual({
      kind: "route",
      href: { pathname: "/doc/[id]", params: { id: "d-1" } },
    });
    expect(
      destinationForInboxTarget(
        { kind: "chat", channelId: "c-1" },
        APP,
        "ws 1",
      ),
    ).toEqual({ kind: "web", url: `${APP}/workspaces/ws%201/chat/c-1` });
    expect(destinationForInboxTarget({ kind: "none" }, APP, "ws 1")).toBeNull();
  });
});

describe("Inbox tab root", () => {
  beforeEach(() => vi.clearAllMocks());

  it("routes a row, opens the drawer for other workspaces, and leaves the header to the tab stack", () => {
    render(<InboxRoot />);
    const p = mocks.props!;
    expect(p.header).toBeUndefined();
    p.onOpenTarget({ kind: "item", itemId: "i-1", boardId: null });
    expect(mocks.push).toHaveBeenLastCalledWith({
      pathname: "/item/[id]",
      params: { id: "i-1" },
    });
    p.onOpenTarget({ kind: "doc", docId: "d-1" });
    expect(mocks.push).toHaveBeenLastCalledWith({
      pathname: "/doc/[id]",
      params: { id: "d-1" },
    });
    p.onOpenTarget({ kind: "chat", channelId: "c-1" });
    expect(mocks.openURL).toHaveBeenLastCalledWith(
      `${APP}/workspaces/ws%201/chat/c-1`,
    );
    p.onOpenTarget({ kind: "none" });
    expect(mocks.push).toHaveBeenCalledTimes(2);
    p.onOpenOtherWorkspaces();
    expect(mocks.openDrawer).toHaveBeenCalledTimes(1);
  });
});
