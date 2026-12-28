import type { ReactNode } from "react";
import {
  WorkManagementTestScope,
  createCardApi,
  type WorkManagementServices,
} from "@notrelix/work-management-state";
import type {
  Card,
  CardDetail,
  FieldDefinition,
} from "@notrelix/work-management-core";
import {
  erpBoardScenario,
  erpOwnerAccess,
} from "@notrelix/work-management-testing";

type ItemTransport = Parameters<typeof createCardApi>[0];

/** One item write that reached the server, taken or refused; in the order they arrived. */
export interface ItemWrite {
  readonly itemId: string;
  readonly what: "title" | "due" | "status" | "assign" | "unassign" | string;
  readonly value: unknown;
  /** The version the write named. */
  readonly named: number;
}

export const TAGS_FIELD = "field-tags";
export const ASSIGNEE_FIELD = "field-assignee";

const field = (over: Partial<FieldDefinition>) =>
  ({
    boardId: "board-erp",
    position: 9,
    isHidden: false,
    isSystemField: false,
    options: [],
    ...over,
  }) as unknown as FieldDefinition;

/**
 * A server that holds the items of the ERP board. The writes reach it through
 * the real API client. Like the real one it refuses a write that names an old
 * version, says who changed the item first, and answers the new version. A
 * test can keep the answers back.
 */
export function itemServer() {
  const board = erpBoardScenario();
  const fields = [
    field({ id: TAGS_FIELD, name: "Nhãn việc", fieldType: "multi_select" }),
    field({
      id: ASSIGNEE_FIELD,
      name: "Người phụ trách",
      fieldType: "person",
      isSystemField: true,
    }),
  ];
  board.board.fieldDefinitions = [...board.board.fieldDefinitions, ...fields];
  const items = new Map<string, Card>();
  for (const group of board.groups)
    for (const card of group.cards) items.set(card.id, card);
  const changedBy = new Map<string, string>();
  const writes: ItemWrite[] = [];
  const failures: unknown[] = [];
  let unanswered: "request" | "answer" | undefined;
  let answer: Promise<unknown> = Promise.resolve();

  const change = (id: string, next: Partial<Card>, by: string, bumps = 1) => {
    const item = items.get(id)!;
    items.set(id, { ...item, ...next, version: (item.version ?? 0) + bumps });
    changedBy.set(id, by);
  };

  /** Takes or refuses one write; the answer is held back while the test holds it. */
  const take = async (
    itemId: string,
    what: ItemWrite["what"],
    value: unknown,
    named: number,
    next: (item: Card) => Partial<Card>,
    bumps = 1,
  ) => {
    const lost = unanswered;
    unanswered = undefined;
    if (lost === "request") return new Promise<never>(() => undefined);
    writes.push({ itemId, what, value, named });
    const failure = failures.shift();
    const release = answer;
    let refusal = failure;
    if (!refusal && items.get(itemId)!.version !== named)
      refusal = Object.assign(new Error("The item changed."), {
        status: 412,
        kind: "conflict",
        details: { changedByName: changedBy.get(itemId) ?? null },
      });
    if (!refusal) change(itemId, next(items.get(itemId)!), "me", bumps);
    const version = items.get(itemId)!.version;
    if (lost) return new Promise<never>(() => undefined);
    await release;
    if (refusal) throw refusal;
    return { version };
  };

  const members = (ids: readonly string[]) =>
    board.board.members.filter((member) =>
      ids.includes(member.userId),
    ) as unknown as Card["members"];
  const memberIds = (item: Card) =>
    (item.members ?? []).map((member) => member.userId as string);

  const transport = {
    api: {
      patch: (url: string, body: Record<string, unknown>) => {
        const [id, part, fieldId] = url.split("/board-items/")[1]!.split("/");
        const named = body.expectedVersion as number;
        if (part === "values")
          return take(id!, fieldId!, body.value, named, (item) => ({
            fieldValues: { ...item.fieldValues, [fieldId!]: body.value },
          }));
        if (part === "status")
          return take(id!, "status", body.status, named, () => ({
            statusOptionId: body.status as string,
          }));
        // The real server moves the version once for each part it changes.
        const title = body.title as string | undefined;
        const due = body.dueDate as string | undefined;
        return take(
          id!,
          title === undefined ? "due" : "title",
          title ?? due,
          named,
          () => ({
            ...(title ? { title } : {}),
            ...(due ? { dueAt: due } : {}),
          }),
          2,
        );
      },
      post: (url: string, body: Record<string, unknown>) => {
        const [id] = url.split("/board-items/")[1]!.split("/");
        return take(
          id!,
          "assign",
          body.userId,
          body.expectedVersion as number,
          (item) => ({
            members: members([...memberIds(item), body.userId as string]),
          }),
        );
      },
      delete: (url: string) => {
        const [path, query] = url.split("/board-items/")[1]!.split("?");
        const [id, , userId] = path!.split("/");
        return take(
          id!,
          "unassign",
          userId,
          Number(new URLSearchParams(query).get("expectedVersion")),
          (item) => ({
            members: members(memberIds(item).filter((one) => one !== userId)),
          }),
        );
      },
    },
  } as unknown as ItemTransport;

  const services = {
    boards: {
      getFullBoard: async () => ({
        ...board,
        groups: board.groups.map((group) => ({
          ...group,
          cards: group.cards.map((card) => items.get(card.id)!),
        })),
      }),
      listSavedViews: async () => [],
    },
    access: { getBoardAccess: async () => erpOwnerAccess() },
    cards: {
      ...createCardApi(transport),
      getCard: async (id: string) =>
        ({ ...items.get(id)!, checklists: [] }) as unknown as CardDetail,
    },
  } as unknown as WorkManagementServices;

  return {
    boardId: board.board.id,
    workspaceId: board.board.workspaceId,
    itemIds: [...items.keys()],
    people: board.board.members.map((member) => member.userId),
    writes,
    item: (id: string) => items.get(id)!,
    assignees: (id: string) => memberIds(items.get(id)!),
    /** The next write is refused with this error and changes nothing. */
    refuseNext: (error: unknown) => void failures.push(error),
    /** The next write gets no answer and no error: its request is lost on the way, or only the answer is. */
    loseNext: (what: "request" | "answer") => void (unanswered = what),
    /** The server takes the writes, and its answers wait until the returned function runs. */
    holdAnswers: () => {
      let release: () => void = () => undefined;
      answer = new Promise<void>((resolve) => (release = resolve));
      return () => {
        answer = Promise.resolve();
        release();
      };
    },
    /** The write of "complete", which the screen sends without the item command. */
    complete: (id: string, named: number) =>
      take(id, "complete", true, named, () => ({
        completedAt: "2026-10-12T02:00:00.000Z",
      })),
    /** Another member saves the item. */
    changeElsewhere: (id: string, next: Partial<Card>, by: string) =>
      change(id, next, by),
    Scope: ({ children }: { readonly children: ReactNode }) => (
      <WorkManagementTestScope services={services}>
        {children}
      </WorkManagementTestScope>
    ),
  };
}
