import { describe, expect, it, vi } from "vitest";
import {
  boardRealtimeQueryKeys,
  workManagementRealtimeAdapter,
} from "../realtime/work-management-realtime-adapter";
import { workspaceQueryKey } from "@notrelix/query";
import { wmQueryKeys } from "../queries/keys";
import {
  holdRealtimeRefetch,
  isRealtimeRefetchHeld,
  onRealtimeRefetchRelease,
} from "../realtime/refetch-hold";

const frame = (
  over: Partial<{ resourceId: string; workspaceId: string }> = {},
) => ({
  eventType: "board.board",
  resourceKind: "board",
  resourceId: "board-1",
  workspaceId: "ws-1",
  ...over,
});

describe("workManagementRealtimeAdapter", () => {
  it("handles only the board topic", () => {
    expect(workManagementRealtimeAdapter.supports(frame())).toBe(true);
    expect(
      workManagementRealtimeAdapter.supports({
        ...frame(),
        eventType: "docs.page",
      }),
    ).toBe(false);
  });

  it("a frame of the open board refetches the board's reads and the item families", async () => {
    const invalidateQueries = vi.fn();
    await workManagementRealtimeAdapter.validateAndHandle(frame(), {
      workspaceId: "ws-1",
      boardId: "board-1",
      invalidateQueries,
    });
    expect(invalidateQueries).toHaveBeenCalledTimes(1);
    const keys = invalidateQueries.mock.calls[0]![0] as unknown[][];
    expect(keys).toEqual(boardRealtimeQueryKeys("ws-1", "board-1"));
    // Every key is scoped to the workspace: nothing of another scope is marked stale.
    expect(keys.every((key) => key.includes("ws-1"))).toBe(true);
    expect(keys.length).toBeGreaterThan(10);
  });

  it("a board frame marks an open card's comments, files and activity stale (UC-COL-E01)", () => {
    const stale = boardRealtimeQueryKeys("ws-1", "board-1");
    const covers = (key: readonly unknown[]) =>
      stale.some((prefix) => prefix.every((part, i) => key[i] === part));
    expect(covers(wmQueryKeys.cardComments("ws-1", "card-1"))).toBe(true);
    expect(covers(wmQueryKeys.cardFiles("ws-1", "card-1"))).toBe(true);
    expect(covers(wmQueryKeys.cardActivity("ws-1", "card-1"))).toBe(true);
    // A card of another workspace is not touched.
    expect(covers(wmQueryKeys.cardComments("ws-2", "card-1"))).toBe(false);
  });

  it("ignores a frame of another board, of another workspace, or with no open board", async () => {
    const invalidateQueries = vi.fn();
    const adapter = workManagementRealtimeAdapter;
    await adapter.validateAndHandle(frame({ resourceId: "board-2" }), {
      workspaceId: "ws-1",
      boardId: "board-1",
      invalidateQueries,
    });
    await adapter.validateAndHandle(frame({ workspaceId: "ws-0" }), {
      workspaceId: "ws-1",
      boardId: "board-1",
      invalidateQueries,
    });
    await adapter.validateAndHandle(frame(), {
      workspaceId: "ws-1",
      invalidateQueries,
    });
    expect(invalidateQueries).not.toHaveBeenCalled();
  });

  it("a duplicate or out-of-order frame only asks for the same refetch again and patches nothing", async () => {
    const invalidateQueries = vi.fn();
    const context = {
      workspaceId: "ws-1",
      boardId: "board-1",
      invalidateQueries,
    };
    await workManagementRealtimeAdapter.validateAndHandle(frame(), context);
    await workManagementRealtimeAdapter.validateAndHandle(frame(), context);
    expect(invalidateQueries.mock.calls[1]).toEqual(
      invalidateQueries.mock.calls[0],
    );
  });
});

describe("refetch hold", () => {
  it("holds while a drag is in flight and tells the listener once when the last hold is released", () => {
    const listener = vi.fn();
    const off = onRealtimeRefetchRelease(listener);
    const first = holdRealtimeRefetch();
    const second = holdRealtimeRefetch();
    expect(isRealtimeRefetchHeld()).toBe(true);
    first();
    first();
    expect(listener).not.toHaveBeenCalled();
    second();
    expect(isRealtimeRefetchHeld()).toBe(false);
    expect(listener).toHaveBeenCalledTimes(1);
    off();
  });

  describe("a run of an Automation rule changed (UC-AUT-L01, UC-AUT-L02)", () => {
    const run = (type: string, over = {}) =>
      frame({ ...over, eventType: type } as never);

    it("takes the four run events of the Board stream and nothing else of the same prefix family", () => {
      for (const type of ["started", "step-updated", "completed", "failed"])
        expect(
          workManagementRealtimeAdapter.supports(
            run(`automation.execution.${type}`),
          ),
        ).toBe(true);
      expect(
        workManagementRealtimeAdapter.supports(run("automation.rule.changed")),
      ).toBe(false);
    });

    it("marks only the Automation reads of the workspace stale, which are the keys the run log reads", async () => {
      const invalidateQueries = vi.fn();
      await workManagementRealtimeAdapter.validateAndHandle(
        run("automation.execution.completed"),
        { workspaceId: "ws-1", boardId: "board-1", invalidateQueries },
      );
      expect(invalidateQueries).toHaveBeenCalledTimes(1);
      const [prefix] = (invalidateQueries.mock.calls[0]![0] as unknown[][])!;
      expect(invalidateQueries.mock.calls[0]![0]).toHaveLength(1);
      // The run log (runs of a rule) and the rule cards sit under this prefix; a board read does not.
      for (const key of [
        workspaceQueryKey("ws-1", "automation", "runs", "rule-1"),
        workspaceQueryKey("ws-1", "automation", "rules", "board-1"),
      ])
        expect((prefix as unknown[]).every((part, i) => key[i] === part)).toBe(
          true,
        );
      expect(
        (prefix as unknown[]).every(
          (part, i) => wmQueryKeys.fullBoard("ws-1", "board-1")[i] === part,
        ),
      ).toBe(false);
    });

    it("a late run frame of another workspace or another board never touches the open scope", async () => {
      const invalidateQueries = vi.fn();
      const context = {
        workspaceId: "ws-1",
        boardId: "board-1",
        invalidateQueries,
      };
      await workManagementRealtimeAdapter.validateAndHandle(
        run("automation.execution.failed", { workspaceId: "ws-2" }),
        context,
      );
      await workManagementRealtimeAdapter.validateAndHandle(
        run("automation.execution.failed", { resourceId: "board-2" }),
        context,
      );
      await workManagementRealtimeAdapter.validateAndHandle(
        run("automation.execution.failed"),
        { workspaceId: "ws-1", invalidateQueries },
      );
      expect(invalidateQueries).not.toHaveBeenCalled();
    });
  });
});
