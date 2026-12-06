import { createElement } from "react";
import { describe, expect, it, vi } from "vitest";
import { act, render, waitFor } from "@notrelix/testing";
import type { WorkspaceAutomationRuleDto } from "@notrelix/work-management-core";
import {
  WorkManagementTestScope,
  useWorkspaceAutomations,
  type WorkManagementServices,
} from "@notrelix/work-management-state";

const rule = (id: string, name: string): WorkspaceAutomationRuleDto => ({
  id,
  name,
  trigger: "ItemCreated",
  actions: [],
  conditions: [],
  boardId: null,
  triggerGroupId: null,
  enabled: false,
  disabledReason: null,
  version: 1,
  createdAt: "2026-10-12T03:40:00.000Z",
  changedAt: null,
});

function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((done) => (resolve = done));
  return { promise, resolve };
}

type Props = { workspaceId: string; boardId: string; allowed: boolean };

function setup(
  list: (workspaceId: string, boardId: string) => Promise<unknown>,
) {
  const automations = {
    list: vi.fn(list),
    runs: vi.fn(),
    listDeleted: vi.fn(),
  };
  const services = {
    workspaceAutomations: automations,
  } as unknown as WorkManagementServices;
  const seen: { current: ReturnType<typeof useWorkspaceAutomations> | null } = {
    current: null,
  };
  function Probe(props: Props) {
    seen.current = useWorkspaceAutomations(
      props.workspaceId,
      props.boardId,
      props.allowed,
    );
    return null;
  }
  const mount = (props: Props) =>
    createElement(WorkManagementTestScope, {
      services,
      children: createElement(Probe, props),
    });
  const view = render(
    mount({ workspaceId: "ws-1", boardId: "b-1", allowed: true }),
  );
  return {
    automations,
    rerender: (props: Props) => view.rerender(mount(props)),
    result: () => seen.current!,
  };
}

describe("The rules of a board when the board or the workspace changes", () => {
  it("shows no rule of the old board while the new board loads, and drops a late answer of the old scope", async () => {
    const boardA = deferred<WorkspaceAutomationRuleDto[]>();
    const boardB = deferred<WorkspaceAutomationRuleDto[]>();
    const { rerender, result } = setup((_workspace, board) =>
      board === "b-1" ? boardA.promise : boardB.promise,
    );
    rerender({ workspaceId: "ws-1", boardId: "b-2", allowed: true });
    expect(result().rules).toEqual([]);
    expect(result().isLoading).toBe(true);

    await act(async () => {
      boardB.resolve([rule("r-b", "Rule of board B")]);
    });
    await waitFor(() =>
      expect(result().rules.map((r) => r.name)).toEqual(["Rule of board B"]),
    );

    await act(async () => {
      boardA.resolve([rule("r-a", "Rule of board A")]);
    });
    expect(result().rules.map((r) => r.name)).toEqual(["Rule of board B"]);
  });

  it("keeps the rules of one workspace out of another's view", async () => {
    const { rerender, result, automations } = setup(async (workspaceId) => [
      rule(`r-${workspaceId}`, `Rule of ${workspaceId}`),
    ]);
    await waitFor(() =>
      expect(result().rules.map((r) => r.name)).toEqual(["Rule of ws-1"]),
    );
    rerender({ workspaceId: "ws-2", boardId: "b-1", allowed: true });
    expect(result().rules).toEqual([]);
    await waitFor(() =>
      expect(result().rules.map((r) => r.name)).toEqual(["Rule of ws-2"]),
    );
    expect(automations.list).toHaveBeenCalledWith("ws-2", "b-1");
  });

  it("reads nothing for a person who does not manage the board", async () => {
    const { rerender, result, automations } = setup(async () => [
      rule("r", "Hidden"),
    ]);
    rerender({ workspaceId: "ws-1", boardId: "b-1", allowed: false });
    await act(async () => undefined);
    expect(result().rules).toEqual([]);
    expect(automations.list).toHaveBeenCalledTimes(1);
  });
});
