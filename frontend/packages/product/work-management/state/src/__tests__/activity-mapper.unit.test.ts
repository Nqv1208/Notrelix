import { describe, expect, it } from "vitest";
import type { ActivityLogResponseApi } from "@notrelix/work-management-core";
import { mapActivityResponse } from "../api/board-api-mappers";

function response(
  data: ActivityLogResponseApi["data"],
): ActivityLogResponseApi {
  return { data, total: data.length, page: 1, pageSize: 20 };
}

describe("mapActivityResponse", () => {
  it("carries the stable type and the change of a history line", () => {
    const [line] = mapActivityResponse(
      response([
        {
          id: "a1",
          actorId: "u1",
          actorName: "An",
          action: "changed the status from To do to Doing",
          resourceType: "work-management.board-item",
          resourceId: "c1",
          createdAt: "2026-10-27T08:30:00Z",
          type: "work.item-status-changed",
          change: { fieldName: "Status", from: "To do", to: "Doing" },
        },
      ]),
      "c1",
    );

    expect(line).toMatchObject({
      id: "a1",
      cardId: "c1",
      actor: "An",
      code: "work.item-status-changed",
      change: { fieldName: "Status", from: "To do", to: "Doing" },
    });
  });

  it("carries the rule that made a change, so the history can say it", () => {
    const [line] = mapActivityResponse(
      response([
        {
          id: "a3",
          actorId: "u1",
          actorName: "An",
          action: "moved this item from To do to Done",
          resourceType: "work-management.board-item",
          resourceId: "c1",
          createdAt: "2026-10-28T08:30:00Z",
          type: "work.item-moved",
          change: { from: "To do", to: "Done", ruleName: "Close done items" },
        },
      ]),
      "c1",
    );

    expect(line?.actor).toBe("An");
    expect(line?.change).toEqual({
      from: "To do",
      to: "Done",
      ruleName: "Close done items",
    });
  });

  it("reads a side the API sends as null as absent", () => {
    const [line] = mapActivityResponse(
      response([
        {
          id: "a2",
          actorId: "u1",
          actorName: "An",
          action: "added the label Bug",
          resourceType: "work-management.board-item",
          resourceId: "c1",
          createdAt: "2026-10-28T08:30:00Z",
          type: "work.item-label-added",
          change: { fieldName: null, from: null, to: "Bug" },
        },
      ]),
      "c1",
    );

    expect(line?.change).toEqual({ to: "Bug" });
  });

  it("marks the creation line and names an unknown actor", () => {
    const [line] = mapActivityResponse(
      response([
        {
          id: "a0",
          actorId: "00000000-0000-0000-0000-000000000000",
          actorName: null,
          action: "created this item",
          resourceType: "work-management.board-item",
          resourceId: "c1",
          createdAt: "2026-10-26T08:30:00Z",
          kind: "created",
          type: "work.item-created",
        },
      ]),
      "c1",
    );

    expect(line?.type).toBe("created");
    expect(line?.actor).toBe("Unknown");
    expect(line?.change).toBeUndefined();
  });

  it("keeps the order the server sent (newest first)", () => {
    const lines = mapActivityResponse(
      response(
        ["b", "a"].map((id) => ({
          id,
          actorId: "u1",
          action: "archived this item",
          resourceType: "work-management.board-item",
          resourceId: "c1",
          createdAt: "2026-10-27T08:30:00Z",
        })),
      ),
      "c1",
    );

    expect(lines.map((line) => line.id)).toEqual(["b", "a"]);
  });
});
