import React from "react";
import { describe, expect, it, vi } from "vitest";
import {
  hrefForBoard,
  hrefForChat,
  hrefForItem,
  TAB_BAR_HEIGHT,
} from "../work-navigation";
import { render } from "./render";

const mocks = vi.hoisted(() => ({
  push: vi.fn(),
  navigate: vi.fn(),
  props: {} as Record<
    string,
    Record<string, (...a: string[]) => void> & { fabBottomOffset?: number }
  >,
}));

vi.mock("expo-router", () => ({
  useRouter: () => ({ push: mocks.push, navigate: mocks.navigate }),
}));
vi.mock("../../chat", () => ({
  ChatListScreen: (props: never) => {
    mocks.props.chat = props;
    return null;
  },
}));
vi.mock("@notrelix/work-management-mobile", () => {
  const stub = (name: string) => (props: never) => {
    mocks.props[name] = props;
    return null;
  };
  return {
    HomeScreen: stub("home"),
    MyWorkScreen: stub("my-work"),
    SpacesScreen: stub("space"),
  };
});

import { ChatRoot } from "../roots/chat-root";
import { HomeRoot } from "../roots/home-root";
import { MyWorkRoot } from "../roots/my-work-root";
import { SpaceRoot } from "../roots/space-root";

describe("tab roots render the work screens and route their callbacks", () => {
  it("Home opens an item, My work, a board and Space", () => {
    render(<HomeRoot />);
    const p = mocks.props.home!;
    expect(p.fabBottomOffset).toBe(TAB_BAR_HEIGHT);
    p.onOpenItem!("it-1", "b-1");
    expect(mocks.push).toHaveBeenLastCalledWith({
      pathname: "/item/[id]",
      params: { id: "it-1" },
    });
    p.onOpenMyWork!();
    expect(mocks.navigate).toHaveBeenLastCalledWith("/my-work");
    p.onOpenBoard!("b-9");
    expect(mocks.push).toHaveBeenLastCalledWith({
      pathname: "/board/[id]",
      params: { id: "b-9" },
    });
    p.onOpenSpaces!();
    expect(mocks.navigate).toHaveBeenLastCalledWith("/space");
  });

  it("My work opens an item above the tab bar", () => {
    render(<MyWorkRoot />);
    const p = mocks.props["my-work"]!;
    expect(p.fabBottomOffset).toBe(TAB_BAR_HEIGHT);
    p.onOpenItem!("it-2");
    expect(mocks.push).toHaveBeenLastCalledWith(hrefForItem("it-2"));
  });

  it("Space opens a board", () => {
    render(<SpaceRoot />);
    mocks.props.space!.onOpenBoard!("b-3");
    expect(mocks.push).toHaveBeenLastCalledWith(hrefForBoard("b-3"));
  });

  it("Chat opens a channel or a conversation over the tabs", () => {
    render(<ChatRoot />);
    const p = mocks.props.chat!;
    p.onOpen!({ id: "c-1", kind: "channel" } as never);
    expect(mocks.push).toHaveBeenLastCalledWith(hrefForChat("c-1", "channel"));
    p.onOpen!({ id: "d-1", kind: "direct" } as never);
    expect(mocks.push).toHaveBeenLastCalledWith(
      hrefForChat("d-1", "conversation"),
    );
    expect(hrefForChat("c-1")).toEqual({
      pathname: "/chat/[spaceId]",
      params: { spaceId: "c-1" },
    });
  });
});
