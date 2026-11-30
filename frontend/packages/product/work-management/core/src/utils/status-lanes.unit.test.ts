import { describe, expect, it } from "vitest";
import type { BoardPaging } from "../types/board-types";
import { laneSizes, withLoadedBeside } from "./status-lanes";

// A calendar window read: the server counts 60 items in the lane, the window read held 1 of them, and the
// tray of undated items then added 59 more cards to the same lane.
const paging: BoardPaging = {
  lanes: {
    todo: {
      total: 60,
      filteredTotal: 1,
      nextCursor: null,
      baseLoaded: 1,
    },
  },
  totalItems: 60,
  filteredTotal: 1,
  criteria: { filter: "", sort: "" },
};

describe("lane sizes under a date window with a tray of undated items", () => {
  it("counts the tray cards twice without the correction", () => {
    expect(laneSizes(paging, "todo", 60).total).toBe(119);
  });

  it("keeps the lane at the server's size once the tray cards count as already loaded", () => {
    const beside = withLoadedBeside(paging, new Map([["todo", 59]]));
    expect(laneSizes(beside, "todo", 60).total).toBe(60);
    expect(laneSizes(beside, "todo", 61).total).toBe(61);
  });
});
