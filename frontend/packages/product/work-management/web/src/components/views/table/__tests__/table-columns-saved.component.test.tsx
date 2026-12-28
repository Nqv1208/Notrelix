import { afterEach, describe, expect, it, vi } from "vitest";
import { act, renderPureUi, waitFor } from "@notrelix/testing";
import {
  BoardViewSelectionProvider,
  useBoardTable,
  type BoardTable,
} from "@notrelix/work-management-state";
import { savedViewServer } from "../../../../verification/saved-view-server";

const NO_FILTER = {
  statusOptionIds: [],
  priorities: [],
  assigneeIds: [],
  labelIds: [],
  overdue: false,
};
const OWN = {
  hidden: ["checklist", "comments", "files"],
  order: ["priority", "status"],
  widths: { status: 300 },
};

/** Opens the table on a view; `table()` is what it last drew, so a call on it is a click on that drawing. */
function openTable(server: ReturnType<typeof savedViewServer>) {
  const seen: { table: BoardTable | null } = { table: null };
  function Table() {
    seen.table = useBoardTable(server.boardId, server.workspaceId, {
      filter: NO_FILTER,
      isOverdue: () => false,
    });
    return null;
  }
  const screen = (viewId: string) => (
    <server.Scope>
      <BoardViewSelectionProvider viewId={viewId} mode="table">
        <Table />
      </BoardViewSelectionProvider>
    </server.Scope>
  );
  const view = renderPureUi(screen("view-1"));
  return {
    table: () => seen.table!,
    showView: (viewId: string) => view.rerender(screen(viewId)),
    close: () => view.unmount(),
  };
}

/** The member turns to another tab, or comes back. */
function showTab(state: "visible" | "hidden") {
  Object.defineProperty(document, "visibilityState", {
    configurable: true,
    value: state,
  });
  window.dispatchEvent(new Event("visibilitychange"));
}
afterEach(() => showTab("visible"));

/** What the member sees of the columns, in the shape the server keeps. */
const drawn = (table: BoardTable) => ({
  hidden: table.hiddenColumnIds,
  order: table.columnOrder,
  widths: table.columnWidths,
});

describe("the member's own table columns", () => {
  it("keeps both of two changes made on the same drawing, sent in the order they were made", async () => {
    const server = savedViewServer({ columns: OWN });
    const { table } = openTable(server);
    await waitFor(() => expect(drawn(table())).toEqual(OWN));

    const clicked = table();
    await act(async () => {
      clicked.setColumnVisible("checklist", true);
      clicked.setColumnVisible("comments", true);
      clicked.setColumnWidth("title", 412.4);
    });

    const both = {
      hidden: ["files"],
      order: OWN.order,
      widths: { status: 300, title: 412 },
    };
    await waitFor(() => expect(server.columns()).toEqual(both));
    expect(drawn(table())).toEqual(both);
    expect(server.writes.at(-1)!.value).toEqual(both);
    expect(table().columnsSaveFailed).toBe(false);
  });

  it("never lets a slow first write be stored over the second one", async () => {
    const server = savedViewServer({ columns: OWN });
    const { table } = openTable(server);
    await waitFor(() => expect(drawn(table())).toEqual(OWN));

    const storeFirst = server.slowNextWrite();
    await act(async () => table().setColumnVisible("checklist", true));
    expect(server.writes).toHaveLength(1);
    // Changes made while a write is on its way show at once.
    await act(async () => table().setColumnVisible("comments", true));
    expect(table().hiddenColumnIds).toEqual(["files"]);
    await act(async () => table().setColumnWidth("title", 412));
    const all = {
      hidden: ["files"],
      order: OWN.order,
      widths: { status: 300, title: 412 },
    };
    expect(drawn(table())).toEqual(all);

    await act(async () => storeFirst());
    await waitFor(() => expect(server.columns()).toEqual(all));
    expect(drawn(table())).toEqual(all);
    expect(table().columnsSaveFailed).toBe(false);
  });

  it("stores both of two changes when the tab is hidden before the first is answered", async () => {
    const server = savedViewServer({ columns: OWN });
    const { table } = openTable(server);
    await waitFor(() => expect(drawn(table())).toEqual(OWN));

    const storeFirst = server.slowNextWrite();
    await act(async () => table().setColumnVisible("checklist", true));
    await act(async () => table().setColumnVisible("comments", true));
    showTab("hidden");
    await act(async () => storeFirst());

    await waitFor(() =>
      expect(server.columns()).toEqual({ ...OWN, hidden: ["files"] }),
    );
  });

  it("lays a change made before the saved columns were read over them", async () => {
    const server = savedViewServer({ columns: OWN });
    const answer = server.holdReads();
    const { table } = openTable(server);
    await waitFor(() => expect(table()?.isLoading).toBe(false));

    await act(async () => table().setColumnVisible("due", false));
    expect(table().hiddenColumnIds).toContain("due");
    expect(server.writes).toEqual([]);

    await act(async () => answer());
    const merged = { ...OWN, hidden: [...OWN.hidden, "due"] };
    await waitFor(() => expect(server.columns()).toEqual(merged));
    expect(drawn(table())).toEqual(merged);
  });

  it("does not write while the saved columns cannot be read, and saves on Thử lại", async () => {
    const server = savedViewServer({ columns: OWN });
    server.failReads(new Error("offline"));
    const { table } = openTable(server);
    await waitFor(() => expect(table()?.isLoading).toBe(false));

    await act(async () => table().setColumnVisible("due", false));
    await waitFor(() => expect(table().columnsSaveFailed).toBe(true));
    expect(server.writes).toEqual([]);
    expect(server.columns()).toEqual(OWN);

    server.failReads(undefined);
    await act(async () => table().retryColumnsSave());
    const merged = { ...OWN, hidden: [...OWN.hidden, "due"] };
    await waitFor(() => expect(server.columns()).toEqual(merged));
    expect(drawn(table())).toEqual(merged);
    expect(table().columnsSaveFailed).toBe(false);
  });

  it("keeps both changes when the first save fails and the second goes through", async () => {
    const server = savedViewServer({ columns: OWN });
    const { table } = openTable(server);
    await waitFor(() => expect(drawn(table())).toEqual(OWN));

    server.refuseNext();
    const clicked = table();
    await act(async () => {
      clicked.setColumnVisible("checklist", true);
      clicked.setColumnOrder(["due", "status"]);
    });

    const both = {
      ...OWN,
      hidden: ["comments", "files"],
      order: ["due", "status"],
    };
    await waitFor(() => expect(server.columns()).toEqual(both));
    await waitFor(() => expect(table().columnsSaveFailed).toBe(false));
    expect(drawn(table())).toEqual(both);
  });

  it("says a failed save and carries it with the next change", async () => {
    const server = savedViewServer({ columns: OWN });
    const { table } = openTable(server);
    await waitFor(() => expect(drawn(table())).toEqual(OWN));

    server.refuseNext();
    await act(async () => table().setColumnVisible("checklist", true));
    await waitFor(() => expect(table().columnsSaveFailed).toBe(true));
    expect(table().hiddenColumnIds).toEqual(["comments", "files"]);
    expect(server.columns()).toEqual(OWN);

    await act(async () => table().setColumnVisible("comments", true));
    await waitFor(() =>
      expect(server.columns()).toEqual({ ...OWN, hidden: ["files"] }),
    );
    expect(drawn(table())).toEqual(server.columns());
    expect(table().columnsSaveFailed).toBe(false);
  });

  it("sends a change to the view it was made on, also after another tab was opened", async () => {
    const server = savedViewServer({
      columns: OWN,
      viewIds: ["view-1", "view-2"],
    });
    const { table, showView } = openTable(server);
    await waitFor(() => expect(drawn(table())).toEqual(OWN));

    server.refuseNext();
    await act(async () => table().setColumnVisible("checklist", true));
    await waitFor(() => expect(table().columnsSaveFailed).toBe(true));

    showView("view-2");
    await waitFor(() => expect(drawn(table())).toEqual(OWN));
    expect(table().columnsSaveFailed).toBe(false);
    await act(async () => table().retryColumnsSave());
    expect(server.columns("view-2")).toEqual(OWN);
  });

  it("keeps a change made while the columns were being saved to the shared view", async () => {
    const server = savedViewServer({ columns: OWN });
    const { table } = openTable(server);
    await waitFor(() => expect(drawn(table())).toEqual(OWN));

    const answer = server.holdWrites();
    await act(async () => table().saveColumnsToView());
    await act(async () => table().setColumnVisible("files", true));
    await act(async () => answer());

    await waitFor(() => expect(table().columnsSavedToView).toBe(true));
    await waitFor(() =>
      expect(server.columns()).toEqual({ hidden: ["checklist", "comments"] }),
    );
    expect(server.config()).toMatchObject({
      hiddenFields: OWN.hidden,
      columnOrder: OWN.order,
      columnWidths: OWN.widths,
    });
    expect(drawn(table())).toEqual({
      ...OWN,
      hidden: ["checklist", "comments"],
    });
  });
});

describe("the shared settings of a view", () => {
  it("keeps both of two changes made on the same drawing", async () => {
    const server = savedViewServer({});
    const { table } = openTable(server);
    await waitFor(() => expect(table()?.isLoading).toBe(false));

    const clicked = table();
    await act(async () => {
      clicked.setDensity("compact");
      clicked.setSort({ key: "due", direction: "desc" });
    });

    const both = {
      density: "compact",
      sortBy: [{ fieldId: "due", direction: "desc" }],
    };
    await waitFor(() => expect(server.config()).toMatchObject(both));
    expect(server.writes).toHaveLength(2);
    expect(table().density).toBe("compact");
    expect(table().sort).toEqual({ key: "due", direction: "desc" });
  });

  it("keeps the second change when the first is refused because someone else saved", async () => {
    const server = savedViewServer({});
    const { table } = openTable(server);
    await waitFor(() => expect(table()?.isLoading).toBe(false));

    server.changeElsewhere("view-1", { columnOrder: ["theirs"] });
    const clicked = table();
    await act(async () => {
      clicked.setDensity("compact");
      clicked.setSort({ key: "due", direction: "desc" });
    });

    await waitFor(() =>
      expect(server.config()).toMatchObject({
        columnOrder: ["theirs"],
        sortBy: [{ fieldId: "due", direction: "desc" }],
      }),
    );
    await waitFor(() => expect(table().columnOrder).toEqual(["theirs"]));
    expect(table().density).toBe(server.config().density);
    expect(table().sort).toEqual({ key: "due", direction: "desc" });
  });

  it("stores both of two changes when the tab is hidden before the first is answered", async () => {
    const server = savedViewServer({});
    const { table } = openTable(server);
    await waitFor(() => expect(table()?.isLoading).toBe(false));

    const storeFirst = server.slowNextWrite();
    await act(async () => table().setDensity("compact"));
    await act(async () => table().setSort({ key: "due", direction: "desc" }));
    // The second one shows at once and waits for the first.
    await waitFor(() =>
      expect(table().sort).toEqual({ key: "due", direction: "desc" }),
    );
    expect(server.writes).toHaveLength(1);
    showTab("hidden");
    await act(async () => storeFirst());

    await waitFor(() =>
      expect(server.config()).toMatchObject({
        density: "compact",
        sortBy: [{ fieldId: "due", direction: "desc" }],
      }),
    );
  });

  it("sends the second change with both in it when the first gets no answer for 30 seconds", async () => {
    const server = savedViewServer({});
    const { table } = openTable(server);
    await waitFor(() => expect(table()?.isLoading).toBe(false));

    vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"] });
    try {
      server.slowNextWrite();
      await act(async () => table().setDensity("compact"));
      await act(async () => table().setSort({ key: "due", direction: "desc" }));
      await act(() => vi.advanceTimersByTimeAsync(29_999));
      expect(server.writes).toHaveLength(1);
      await act(() => vi.advanceTimersByTimeAsync(100));
    } finally {
      vi.useRealTimers();
    }

    const both = {
      density: "compact",
      sortBy: [{ fieldId: "due", direction: "desc" }],
    };
    expect(server.writes).toHaveLength(2);
    expect(server.config()).toMatchObject(both);
    expect(table().density).toBe("compact");
    expect(table().sort).toEqual({ key: "due", direction: "desc" });
  });

  it("reads again after a refused write, also when the board was closed meanwhile", async () => {
    const server = savedViewServer({});
    const { table, close } = openTable(server);
    await waitFor(() => expect(table()?.isLoading).toBe(false));

    server.changeElsewhere("view-1", { columnOrder: ["theirs"] });
    const refuseFirst = server.slowNextWrite();
    await act(async () => table().setDensity("compact"));
    await act(async () => table().setSort({ key: "due", direction: "desc" }));
    close();
    refuseFirst();

    await waitFor(() =>
      expect(server.config()).toMatchObject({
        columnOrder: ["theirs"],
        sortBy: [{ fieldId: "due", direction: "desc" }],
      }),
    );
  });

  it("makes one view for two first changes, with both in it", async () => {
    const server = savedViewServer({ viewIds: [] });
    const { table } = openTable(server);
    await waitFor(() => expect(table()?.isLoading).toBe(false));

    const clicked = table();
    await act(async () => {
      clicked.setDensity("compact");
      clicked.setSort({ key: "due", direction: "desc" });
    });

    await waitFor(() => expect(server.writes).toHaveLength(2));
    await waitFor(() =>
      expect(server.views()).toMatchObject([
        {
          viewConfig: {
            density: "compact",
            sortBy: [{ fieldId: "due", direction: "desc" }],
          },
        },
      ]),
    );
  });

  it("saves the second first change when making the view failed", async () => {
    const server = savedViewServer({ viewIds: [] });
    const { table } = openTable(server);
    await waitFor(() => expect(table()?.isLoading).toBe(false));

    server.refuseNext();
    const clicked = table();
    await act(async () => {
      clicked.setDensity("compact");
      clicked.setSort({ key: "due", direction: "desc" });
    });

    await waitFor(() =>
      expect(server.views()).toMatchObject([
        { viewConfig: { sortBy: [{ fieldId: "due", direction: "desc" }] } },
      ]),
    );
  });
});
