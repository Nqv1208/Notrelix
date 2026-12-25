import { afterEach, describe, expect, it, vi } from "vitest";
import { act, renderPureUi, waitFor } from "@notrelix/testing";
import {
  useBoardKanban,
  useFullBoard,
  useItemConflict,
  useItemLineWrite,
  useMoveCard,
  useUpdateCard,
  useUpdateFieldValue,
  useUpdateItemStatus,
  type KanbanWriteFailure,
} from "@notrelix/work-management-state";
import {
  ASSIGNEE_FIELD,
  TAGS_FIELD,
  itemServer,
} from "../../../../verification/item-server";

type Server = ReturnType<typeof itemServer>;
const NO_FILTER = {
  statusOptionIds: [],
  priorities: [],
  assigneeIds: [],
  labelIds: [],
  overdue: false,
};

/** Opens the board; `screen()` is what it last drew, so a call on it is a click on that drawing. */
function openBoard(server: Server, watched = server.itemIds[0]!) {
  const { boardId, workspaceId } = server;
  const failed = vi.fn();
  const seen: { current: ReturnType<typeof useScreen> | null } = {
    current: null,
  };
  const told = { onError: (error: unknown) => failed(error) };
  function useScreen() {
    const { groups } = useFullBoard(boardId, workspaceId);
    const value = useUpdateFieldValue(boardId, workspaceId, told);
    const status = useUpdateItemStatus(boardId, workspaceId, told);
    const move = useMoveCard(boardId, workspaceId, told);
    const item = useUpdateCard(boardId, workspaceId);
    const conflict = useItemConflict(workspaceId, watched);
    const inLine = useItemLineWrite(boardId, workspaceId);
    return {
      cards: groups.flatMap((group) => group.cards),
      conflict,
      complete: (cardId: string, seen: number | null | undefined) =>
        inLine(cardId, seen, (version) => server.complete(cardId, version)),
      setTags: (cardId: string, tags: string[]) =>
        value.mutate({ cardId, fieldDefinitionId: TAGS_FIELD, value: tags }),
      setPeople: (cardId: string, people: string[]) =>
        value.mutate({
          cardId,
          fieldDefinitionId: ASSIGNEE_FIELD,
          value: people,
        }),
      setStatus: (cardId: string, statusOptionId: string) =>
        status.mutate({ cardId, statusOptionId } as never),
      setItem: (cardId: string, patch: { title?: string; dueDate?: string }) =>
        item.mutate({ cardId, patch }, { onError: told.onError }),
      moveTo: (cardId: string, position: number, listId: string) =>
        move.mutate({ cardId, listId, position }),
    };
  }
  function Screen() {
    seen.current = useScreen();
    return null;
  }
  const view = renderPureUi(
    <server.Scope>
      <Screen />
    </server.Scope>,
  );
  const screen = () => seen.current!;
  return {
    screen,
    failed,
    card: (id: string) => screen().cards.find((card) => card.id === id)!,
    ready: () =>
      waitFor(() => expect(screen().cards.length).toBeGreaterThan(0)),
    close: () => view.unmount(),
  };
}

/** The person turns to another tab, or comes back. */
function showTab(state: "visible" | "hidden") {
  Object.defineProperty(document, "visibilityState", {
    configurable: true,
    value: state,
  });
  window.dispatchEvent(new Event("visibilitychange"));
}
afterEach(() => showTab("visible"));

const named = (server: Server) =>
  server.writes.map((write) => [write.what, write.value, write.named]);

describe("two quick changes to one item", () => {
  it("sends the second after the first is answered, with the version of that answer", async () => {
    const server = itemServer();
    const [id] = server.itemIds as [string];
    const board = openBoard(server);
    await board.ready();

    const answer = server.holdAnswers();
    await act(async () => board.screen().setTags(id, ["a"]));
    // The list on the screen already holds the first choice.
    await waitFor(() =>
      expect(board.card(id).fieldValues[TAGS_FIELD]).toEqual(["a"]),
    );
    await act(async () => board.screen().setTags(id, ["a", "b"]));
    await waitFor(() =>
      expect(board.card(id).fieldValues[TAGS_FIELD]).toEqual(["a", "b"]),
    );
    expect(named(server)).toEqual([[TAGS_FIELD, ["a"], 3]]);

    await act(async () => answer());
    await waitFor(() =>
      expect(server.item(id).fieldValues[TAGS_FIELD]).toEqual(["a", "b"]),
    );
    expect(named(server)).toEqual([
      [TAGS_FIELD, ["a"], 3],
      [TAGS_FIELD, ["a", "b"], 4],
    ]);
    expect(board.card(id).fieldValues[TAGS_FIELD]).toEqual(["a", "b"]);
    expect(board.failed).not.toHaveBeenCalled();
    expect(board.screen().conflict.conflict).toBe(false);
  });

  it("keeps two people chosen one right after the other", async () => {
    const server = itemServer();
    const [id] = server.itemIds as [string];
    const [first, second] = server.people as [string, string];
    server.changeElsewhere(id, { members: [] }, "seed");
    const board = openBoard(server);
    await board.ready();

    const answer = server.holdAnswers();
    await act(async () => board.screen().setPeople(id, [first]));
    await act(async () => board.screen().setPeople(id, [first, second]));
    await act(async () => answer());

    await waitFor(() => expect(server.assignees(id)).toEqual([first, second]));
    expect(server.writes.map((write) => write.what)).toEqual([
      "assign",
      "assign",
    ]);
    expect(board.failed).not.toHaveBeenCalled();
  });

  it("follows a title, whose write moves the version by more than one, with a status and a move", async () => {
    const server = itemServer();
    const [id] = server.itemIds as [string];
    const board = openBoard(server);
    await board.ready();
    const { listId, statusOptionId } = board.card(id);

    const answer = server.holdAnswers();
    await act(async () => {
      const drawn = board.screen();
      drawn.setItem(id, { title: "Tên mới" });
      drawn.setTags(id, ["a"]);
      drawn.setItem(id, { dueDate: "2026-11-02T00:00:00.000Z" });
      drawn.setStatus(id, statusOptionId!);
    });
    await act(async () => answer());

    await waitFor(() => expect(server.writes).toHaveLength(4));
    expect(server.writes.map((write) => [write.what, write.named])).toEqual([
      ["title", 3],
      [TAGS_FIELD, 5],
      ["due", 6],
      ["status", 8],
    ]);
    await waitFor(() => expect(board.card(id).version).toBe(9));
    expect(board.card(id).title).toBe("Tên mới");
    expect(board.card(id).listId).toBe(listId);
    expect(board.failed).not.toHaveBeenCalled();
  });

  it("names the new version when the next change is made before the board is read again", async () => {
    const server = itemServer();
    const [id] = server.itemIds as [string];
    const board = openBoard(server);
    await board.ready();

    await act(async () => board.screen().setTags(id, ["a"]));
    await waitFor(() => expect(board.card(id).version).toBe(4));
    await act(async () => board.screen().setTags(id, ["a", "b"]));

    await waitFor(() => expect(server.writes).toHaveLength(2));
    expect(server.writes[1]!.named).toBe(4);
    expect(board.failed).not.toHaveBeenCalled();
  });
});

describe("completing an item right after a change to it", () => {
  it("waits for the change and names the version it left, and so does the next change", async () => {
    const server = itemServer();
    const [id] = server.itemIds as [string];
    const board = openBoard(server);
    await board.ready();

    const answer = server.holdAnswers();
    await act(async () => board.screen().setItem(id, { title: "Tên mới" }));
    let completed: Promise<unknown> = Promise.resolve();
    await act(async () => {
      completed = board.screen().complete(id, board.card(id).version);
      board.screen().setTags(id, ["a"]);
    });
    expect(server.writes.map((write) => write.what)).toEqual(["title"]);
    await act(async () => answer());

    await completed;
    await waitFor(() => expect(server.writes).toHaveLength(3));
    expect(server.writes.map((write) => [write.what, write.named])).toEqual([
      ["title", 3],
      ["complete", 5],
      [TAGS_FIELD, 6],
    ]);
    expect(board.failed).not.toHaveBeenCalled();
  });
});

describe("another person's change", () => {
  it("refuses both waiting changes, says so for each, and keeps what the other person saved", async () => {
    const server = itemServer();
    const [id] = server.itemIds as [string];
    const board = openBoard(server);
    await board.ready();
    server.changeElsewhere(
      id,
      { fieldValues: { [TAGS_FIELD]: ["theirs"] } },
      "Nguyễn Văn Bình",
    );

    const answer = server.holdAnswers();
    await act(async () => board.screen().setTags(id, ["a"]));
    await act(async () => board.screen().setItem(id, { title: "Của tôi" }));
    await act(async () => answer());

    await waitFor(() => expect(board.failed).toHaveBeenCalledTimes(2));
    // Neither was sent with the other person's version.
    expect(server.writes.map((write) => write.named)).toEqual([3, 3]);
    expect(server.item(id).fieldValues[TAGS_FIELD]).toEqual(["theirs"]);
    for (const [error] of board.failed.mock.calls)
      expect(error).toMatchObject({
        status: 412,
        details: { changedByName: "Nguyễn Văn Bình" },
      });
    expect(board.screen().conflict).toMatchObject({
      conflict: true,
      changedBy: "Nguyễn Văn Bình",
    });
    // The screen shows the item as it is saved now.
    await waitFor(() =>
      expect(board.card(id).fieldValues[TAGS_FIELD]).toEqual(["theirs"]),
    );
    expect(board.card(id).title).toBe(server.item(id).title);
  });

  it("has read the item again by the time a Kanban board tells each refusal", async () => {
    const server = itemServer();
    const [id] = server.itemIds as [string];
    const seen: { current: ReturnType<typeof useBoardKanban> | null } = {
      current: null,
    };
    const told: (string | undefined)[] = [];
    const options = {
      filter: NO_FILTER,
      isOverdue: () => false,
      onWriteError: (failure: KanbanWriteFailure) =>
        void told.push(failure.conflict?.card.title),
    };
    function Kanban() {
      seen.current = useBoardKanban(
        server.boardId,
        server.workspaceId,
        options,
      );
      return null;
    }
    renderPureUi(
      <server.Scope>
        <Kanban />
      </server.Scope>,
    );
    await waitFor(() => expect(seen.current!.groups.length).toBeGreaterThan(0));
    server.changeElsewhere(id, { title: "Của người khác" }, "Bình");

    await act(async () => {
      const { updateFieldValue } = seen.current!;
      for (const value of [["a"], ["a", "b"]])
        updateFieldValue.mutate({
          cardId: id,
          fieldDefinitionId: TAGS_FIELD,
          value,
        });
    });

    await waitFor(() => expect(told).toHaveLength(2));
    expect(told).toEqual(["Của người khác", "Của người khác"]);
  });

  it("refuses the second change when the other person saved between the two", async () => {
    const server = itemServer();
    const [id] = server.itemIds as [string];
    const board = openBoard(server);
    await board.ready();

    const answer = server.holdAnswers();
    await act(async () => board.screen().setTags(id, ["a"]));
    await act(async () => board.screen().setItem(id, { title: "Của tôi" }));
    server.changeElsewhere(id, { title: "Của Bình" }, "Bình");
    await act(async () => answer());

    await waitFor(() => expect(board.failed).toHaveBeenCalledTimes(1));
    expect(server.writes[1]).toMatchObject({ what: "title", named: 4 });
    expect(server.item(id)).toMatchObject({ title: "Của Bình" });
    expect(server.item(id).fieldValues[TAGS_FIELD]).toEqual(["a"]);
    expect(board.screen().conflict.changedBy).toBe("Bình");
    await waitFor(() => expect(board.card(id).title).toBe("Của Bình"));
  });
});

describe("a change that waits", () => {
  it("is sent after the first one failed for another reason, and stays on the screen", async () => {
    const server = itemServer();
    const [id] = server.itemIds as [string];
    const before = server.item(id).title;
    const board = openBoard(server);
    await board.ready();

    server.refuseNext(Object.assign(new Error("Too long"), { status: 422 }));
    const answer = server.holdAnswers();
    await act(async () => board.screen().setItem(id, { title: "Quá dài" }));
    await act(async () => board.screen().setTags(id, ["a"]));
    const answerSecond = () => answer();
    await act(async () => answerSecond());

    await waitFor(() =>
      expect(server.item(id).fieldValues[TAGS_FIELD]).toEqual(["a"]),
    );
    expect(server.writes.map((write) => write.named)).toEqual([3, 3]);
    await waitFor(() => expect(board.failed).toHaveBeenCalledTimes(1));
    expect(board.card(id).title).toBe(before);
    expect(board.card(id).fieldValues[TAGS_FIELD]).toEqual(["a"]);
    expect(board.screen().conflict.conflict).toBe(false);
  });

  it("does not hold up a change to another item", async () => {
    const server = itemServer();
    const [one, two] = server.itemIds as [string, string];
    const board = openBoard(server);
    await board.ready();

    const answer = server.holdAnswers();
    await act(async () => {
      board.screen().setTags(one, ["a"]);
      board.screen().setTags(two, ["b"]);
    });
    // Both reached the server although neither is answered.
    expect(server.writes.map((write) => write.itemId)).toEqual([one, two]);
    await act(async () => answer());
    await waitFor(() => expect(board.card(two).version).toBe(4));
  });

  it("is still sent when the tab was hidden before the first answer", async () => {
    const server = itemServer();
    const [id] = server.itemIds as [string];
    const board = openBoard(server);
    await board.ready();

    const answer = server.holdAnswers();
    await act(async () => board.screen().setTags(id, ["a"]));
    await act(async () => board.screen().setTags(id, ["a", "b"]));
    await act(async () => showTab("hidden"));
    await act(async () => answer());

    await waitFor(() =>
      expect(server.item(id).fieldValues[TAGS_FIELD]).toEqual(["a", "b"]),
    );
  });

  it("is still sent, and a refusal still told, when the board was left before the first answer", async () => {
    const server = itemServer();
    const [id] = server.itemIds as [string];
    const board = openBoard(server);
    await board.ready();

    const answer = server.holdAnswers();
    await act(async () => board.screen().setTags(id, ["a"]));
    await act(async () => board.screen().setTags(id, ["a", "b"]));
    await act(async () => board.screen().setTags(id, ["a", "b", "c"]));
    board.close();
    await act(async () => answer());

    await waitFor(() =>
      expect(server.item(id).fieldValues[TAGS_FIELD]).toEqual(["a", "b", "c"]),
    );
    expect(board.failed).not.toHaveBeenCalled();
  });

  it("fails and is told, like the first one, when the network is gone", async () => {
    const server = itemServer();
    const [id] = server.itemIds as [string];
    const board = openBoard(server);
    await board.ready();

    server.refuseNext(new TypeError("Failed to fetch"));
    server.refuseNext(new TypeError("Failed to fetch"));
    await act(async () => {
      board.screen().setTags(id, ["a"]);
      board.screen().setItem(id, { title: "Của tôi" });
    });

    await waitFor(() => expect(board.failed).toHaveBeenCalledTimes(2));
    await waitFor(() =>
      expect(board.card(id).title).toBe(server.item(id).title),
    );
    expect(board.card(id).fieldValues[TAGS_FIELD]).toBeUndefined();
    expect(board.screen().conflict.conflict).toBe(false);
  });
});

describe("a change with no answer and no error", () => {
  afterEach(() => vi.useRealTimers());

  /** Three quick changes of which the first gets no answer, up to just before the 30 seconds are over. */
  async function changeWithoutAnswer(lost: "request" | "answer") {
    const server = itemServer();
    const [id] = server.itemIds as [string];
    const board = openBoard(server);
    await board.ready();
    vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"] });
    server.loseNext(lost);
    await act(async () => board.screen().setTags(id, ["a"]));
    await act(async () => board.screen().setItem(id, { title: "Của tôi" }));
    await act(async () => board.screen().setStatus(id, "status-done"));
    const reached = lost === "answer" ? [[TAGS_FIELD, ["a"], 3]] : [];
    await act(() => vi.advanceTimersByTimeAsync(29_999));
    expect(named(server)).toEqual(reached);
    expect(board.failed).not.toHaveBeenCalled();
    // The last millisecond, and a moment for the answers and the screen.
    await act(() => vi.advanceTimersByTimeAsync(100));
    return { server, id, board, reached };
  }

  it("is told and taken back, and the next ones go out without waiting for it again", async () => {
    const { server, id, board } = await changeWithoutAnswer("request");

    // Both went out then: the third waited only for the answer to the second.
    expect(named(server)).toEqual([
      ["title", "Của tôi", 3],
      ["status", "status-done", 5],
    ]);
    expect(board.failed).toHaveBeenCalledTimes(1);
    expect(board.failed.mock.calls[0]![0]).toMatchObject({
      name: "WriteUnansweredError",
    });
    expect(board.card(id)).toMatchObject({
      title: "Của tôi",
      statusOptionId: "status-done",
      version: 6,
    });
    expect(board.card(id).fieldValues[TAGS_FIELD]).toBeUndefined();
  });

  it("is on the item after all: the next ones are refused, each is told, and the item is read again", async () => {
    const { server, id, board, reached } = await changeWithoutAnswer("answer");

    expect(named(server)).toEqual([
      ...reached,
      ["title", "Của tôi", 3],
      ["status", "status-done", 3],
    ]);
    expect(board.failed).toHaveBeenCalledTimes(3);
    expect(board.card(id)).toEqual(server.item(id));
    expect(board.card(id).fieldValues[TAGS_FIELD]).toEqual(["a"]);

    await act(async () => board.screen().setItem(id, { title: "Lần nữa" }));
    await act(() => vi.advanceTimersByTimeAsync(100));
    expect(server.item(id).title).toBe("Lần nữa");
  });
});
