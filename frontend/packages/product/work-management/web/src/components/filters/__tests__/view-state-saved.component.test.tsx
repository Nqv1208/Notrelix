import { useState } from "react";
import { describe, expect, it } from "vitest";
import { act, renderPureUi, waitFor } from "@notrelix/testing";
import {
  serializeCompoundFilter,
  type CompoundFilter,
} from "@notrelix/work-management-core";
import { savedViewServer } from "../../../verification/saved-view-server";
import { useViewState } from "../use-view-state";
import type { ViewStateControl } from "../view-state-control";

const contains = (text: string): CompoundFilter => ({
  join: "and",
  conditions: [{ fieldId: "$title", operator: "contains", values: [text] }],
});
const SAVED = {
  filter: serializeCompoundFilter(contains("hợp đồng")),
  sort: "due.asc",
  groupBy: "field-owner",
};

/** The bar's state with the route kept as the page keeps it. */
function openBar(server: ReturnType<typeof savedViewServer>) {
  const seen: { view: ViewStateControl | null } = { view: null };
  function Bar() {
    const [filter, setFilter] = useState<string | undefined>();
    const [groupBy, setGroupBy] = useState<string | undefined>();
    seen.view = useViewState({
      boardId: server.boardId,
      workspaceId: server.workspaceId,
      routeFilter: filter,
      onRouteFilterChange: setFilter,
      routeGroupBy: groupBy,
      onRouteGroupByChange: setGroupBy,
      fieldDefinitions: [],
    });
    return null;
  }
  const { unmount } = renderPureUi(
    <server.Scope>
      <Bar />
    </server.Scope>,
  );
  return { view: () => seen.view!, unmount };
}

describe("the member's own filter, sort and grouping", () => {
  it("lays a sort picked before the saved state was read over the saved filter and grouping", async () => {
    const server = savedViewServer({ criteria: SAVED });
    const answer = server.holdReads();
    const { view } = openBar(server);
    await act(async () => undefined);

    const sorts = [{ fieldId: "status", direction: "desc" as const }];
    await act(async () => view().setSorts(sorts));
    expect(view().state.sorts).toEqual(sorts);

    await act(async () => answer());
    await waitFor(() =>
      expect(server.criteria()).toEqual({ ...SAVED, sort: "status.desc" }),
    );
    expect(view().state).toEqual({
      filter: contains("hợp đồng"),
      sorts,
      group: { fieldId: "field-owner" },
    });
    expect(view().restored).toBe(false);
  });

  it("sends a change made right before the bar goes away, laid over the saved state", async () => {
    const server = savedViewServer({ criteria: SAVED });
    const answer = server.holdReads();
    const { view, unmount } = openBar(server);
    await waitFor(() => expect(view().persistent).toBe(true));

    await act(async () => view().setGroup(undefined));
    unmount();
    expect(server.writes).toEqual([]);

    await act(async () => answer());
    const { groupBy: _dropped, ...rest } = SAVED;
    await waitFor(() => expect(server.criteria()).toEqual(rest));
  });

  it("does not write while the saved state cannot be read, and says so", async () => {
    const server = savedViewServer({ criteria: SAVED });
    server.failReads(new Error("offline"));
    const { view } = openBar(server);
    await waitFor(() => expect(view().persistent).toBe(true));
    await waitFor(() => expect(view().loaded).toBe(true));

    await act(async () => view().setSorts([]));
    await waitFor(() => expect(view().saveFailed).toBe(true));
    expect(server.writes).toEqual([]);

    server.failReads(undefined);
    await act(async () => view().retrySave());
    const { sort: _dropped, ...rest } = SAVED;
    await waitFor(() => expect(server.criteria()).toEqual(rest));
    expect(view().state.filter).toEqual(contains("hợp đồng"));
    expect(view().saveFailed).toBe(false);
  });
});
