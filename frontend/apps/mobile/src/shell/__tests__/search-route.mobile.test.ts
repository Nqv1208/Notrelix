import { describe, expect, it, vi } from "vitest";

vi.mock("expo-router", () => ({ useRouter: () => ({}) }));

import { hrefForHit } from "../screens/search-route";

const hit = (kind: "work" | "doc" | "board") => ({
  id: "x-1",
  kind,
  title: "T",
  subtitle: "",
  boardId: "b-1",
});

describe("where a search hit opens", () => {
  it("opens a work item, a Board and a doc on the screens that exist", () => {
    expect(hrefForHit(hit("work"))).toEqual({
      pathname: "/item/[id]",
      params: { id: "x-1" },
    });
    expect(hrefForHit(hit("board"))).toEqual({
      pathname: "/board/[id]",
      params: { id: "x-1" },
    });
    expect(hrefForHit(hit("doc"))).toEqual({
      pathname: "/doc/[id]",
      params: { id: "x-1" },
    });
  });
});
