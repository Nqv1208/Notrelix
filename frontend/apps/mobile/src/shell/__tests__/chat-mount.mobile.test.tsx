import React from "react";
import { act } from "react-test-renderer";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { describe, expect, it, vi } from "vitest";
import { ShellPortsProvider, type ShellSession } from "../ports";
import { render } from "./render";

const mocks = vi.hoisted(() => ({
  props: undefined as Record<string, unknown> | undefined,
}));
vi.mock("../../chat", () => ({
  ChatHostProvider: (
    props: Record<string, unknown> & { children: React.ReactNode },
  ) => {
    mocks.props = props;
    return props.children;
  },
}));
vi.mock("../../chat/platform", () => ({
  copyText: async () => {},
  pickFiles: async () => [],
}));
const realtime = { subscribe: vi.fn() };
vi.mock("@notrelix/runtime-mobile", () => ({
  useMobileRuntime: () => ({ realtime }),
}));

import { ChatMount } from "../chat-mount";
import { fetchMembers } from "../shell-api";

const members = {
  items: [
    { userId: "u-1", name: "Hà", role: "member", jobTitle: "Thiết kế" },
    { userId: "u-2", name: "Minh", role: "admin" },
  ],
};

describe("Chat under the shell", () => {
  it("hands the session client, viewer, realtime, workspace members and platform helpers to Chat", async () => {
    const get = vi.fn(async () => members);
    const api = { get } as never;
    const client = { api: { get }, endpoints: {} } as never;
    const session = {
      getSnapshot: () => ({ status: "signedIn", user: null }),
      subscribe: () => () => {},
      signOut: async () => {},
    } as unknown as ShellSession;
    render(
      <QueryClientProvider client={new QueryClient()}>
        <ShellPortsProvider ports={{ api, client, session }}>
          <ChatMount workspaceId="w-1" viewer={{ id: "u-1", name: "Hà" }}>
            {null}
          </ChatMount>
        </ShellPortsProvider>
      </QueryClientProvider>,
    );
    await act(async () => {
      await new Promise((r) => setTimeout(r, 10));
    });
    expect(mocks.props).toMatchObject({
      client,
      workspaceId: "w-1",
      viewer: { id: "u-1", name: "Hà" },
      realtime,
      people: [
        { userId: "u-1", name: "Hà", jobTitle: "Thiết kế" },
        { userId: "u-2", name: "Minh" },
      ],
    });
    expect(mocks.props!.copyText).toBeTypeOf("function");
    expect(mocks.props!.pickFiles).toBeTypeOf("function");
    expect(get).toHaveBeenCalledWith(
      expect.stringContaining("/workspaces/w-1/members"),
    );
  });

  it("reads the roster as small person rows", async () => {
    const api = { get: async () => members } as never;
    expect(await fetchMembers(api, "w-1")).toEqual([
      { userId: "u-1", name: "Hà", jobTitle: "Thiết kế" },
      { userId: "u-2", name: "Minh" },
    ]);
  });
});
