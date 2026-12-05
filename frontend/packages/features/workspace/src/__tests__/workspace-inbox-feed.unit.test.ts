import { describe, expect, it } from "vitest";
import { inboxListUrl, inboxPath, toInboxDto, toInboxSummary } from "../core";
import {
  inboxChangedInvalidation,
  inboxQueryKey,
  inboxSummaryQueryKey,
} from "../query/keys";

describe("inbox read model", () => {
  it("maps the producer's notifications and counts them", () => {
    const dto = toInboxDto("ws-1", {
      items: [
        {
          id: "a",
          type: "approval.requested",
          unread: true,
          createdAt: "2026-10-12T04:00:00Z",
          actor: { id: "u1", name: "Quân" },
          approval: { requestId: "r1", status: "Pending" },
          target: {
            kind: "item",
            id: "i1",
            key: "ERP-1",
            title: "T",
            boardId: "b",
          },
        },
        {
          id: "b",
          type: "mention.created",
          unread: false,
          needsReply: true,
          createdAt: "2026-10-12T03:00:00Z",
        },
        {
          id: "c",
          type: "future.kind",
          unread: true,
          createdAt: "2026-10-12T02:00:00Z",
        },
      ],
    } as never);
    expect(dto.items.map((e) => [e.type, e.need])).toEqual([
      ["approval_requested", "approve"],
      ["mention", "reply"],
      ["system", null],
    ]);
    expect(dto.counts).toMatchObject({
      all: 3,
      unread: 2,
      need: 2,
      mention: 1,
    });
  });

  it("marks the list view on every entry", () => {
    const dto = toInboxDto(
      "ws-1",
      { items: [{ id: "a", type: "mention.created" }] } as never,
      "snoozed",
    );
    expect(dto.items[0]).toMatchObject({ done: true, snoozed: true });
  });

  it("sums the badge counts per workspace and drops rows without a workspace", () => {
    expect(
      toInboxSummary({
        perWorkspace: [{ workspaceId: "w1", unread: 2 }, { unread: 9 }],
        total: 11,
      } as never),
    ).toEqual({ perWorkspace: [{ workspaceId: "w1", unread: 2 }], total: 11 });
    expect(toInboxSummary(null)).toEqual({ perWorkspace: [], total: 0 });
  });

  it("builds the paths and the list url", () => {
    expect(inboxPath.entry("w", "n", "snooze")).toBe(
      "/workspaces/w/inbox/n/snooze",
    );
    expect(inboxListUrl("w", "inbox", "")).toBe("/workspaces/w/inbox?limit=30");
    expect(inboxListUrl("w", "snoozed", "a b")).toBe(
      "/workspaces/w/inbox?limit=30&state=snoozed&cursor=a%20b",
    );
  });

  it("invalidates the badge counts always and the lists only of the open workspace", () => {
    const summary = [...inboxSummaryQueryKey("acc")];
    expect(
      inboxChangedInvalidation({
        accountId: "acc",
        frameWorkspaceId: "w2",
        openWorkspaceId: "w1",
      }),
    ).toEqual([summary]);
    expect(
      inboxChangedInvalidation({
        accountId: "acc",
        frameWorkspaceId: "w1",
        openWorkspaceId: "w1",
      }),
    ).toEqual([summary, [...inboxQueryKey("w1")]]);
    expect(
      inboxChangedInvalidation({
        accountId: null,
        frameWorkspaceId: "w1",
        openWorkspaceId: "w1",
      }),
    ).toEqual([]);
  });
});
