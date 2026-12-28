import { describe, expect, it, vi } from "vitest";
import { I18nProvider } from "@notrelix/i18n";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";
import { en } from "../../card-popup.copy";
import {
  CardPopupProvider,
  type CardPopupModel,
} from "../../card-popup-context";
import { CommentsColumn } from "../comments-column";

const author = {
  userId: "user-a",
  name: "Ada Lovelace",
  initials: "AL",
};

const comment = {
  id: "c-1",
  body: "Ship it",
  createdAt: "2026-11-01T09:00:00.000Z",
  author,
  reactions: [],
  version: 4,
};

function show({
  canModerateComments,
  updatesError = false,
  updates = [comment],
  onRefreshUpdates = vi.fn(),
  onDeleteUpdate = vi.fn(),
  canComment = true,
  readOnly = null,
  frozen = false,
  updatesLoading = false,
  viewerUserId = "user-b",
  onCreateUpdate = vi.fn(),
  activity = [],
  activityError = false,
  activityLoading = false,
  onRefreshActivity = vi.fn(),
  updatesMore,
}: {
  updatesMore?: { loading: boolean; onMore: () => void };
  activity?: unknown[];
  activityError?: boolean;
  activityLoading?: boolean;
  onRefreshActivity?: () => void;
  canComment?: boolean;
  readOnly?: string | null;
  frozen?: boolean;
  updatesLoading?: boolean;
  viewerUserId?: string;
  onCreateUpdate?: (...args: unknown[]) => void;
  canModerateComments?: boolean;
  updatesError?: boolean;
  updates?: unknown[];
  onRefreshUpdates?: () => void;
  onDeleteUpdate?: (id: string) => void;
}) {
  const model = {
    mode: "view",
    copy: en,
    readOnly,
    now: new Date("2026-11-08T10:00:00.000Z"),
    timeZone: "UTC",
    capabilities: {
      canEditFields: true,
      canComment,
      frozen,
      canModerateComments,
    },
    card: {
      id: "item-1",
      workspaceId: "ws-1",
      title: "Card",
      members: [],
      watchers: [],
    },
    data: {
      updates,
      updatesLoading,
      updatesError,
      updatesMore,
      activity,
      activityError,
      activityLoading,
      activityFetching: false,
      files: [],
      filesLoading: false,
      viewerUserId,
      people: undefined,
    },
    callbacks: {
      onRefreshUpdates,
      onDeleteUpdate,
      onCreateUpdate,
      onUpdateUpdate: vi.fn(),
      onToggleReaction: vi.fn(),
      onRefreshActivity,
    },
  } as unknown as CardPopupModel;
  renderPureUi(
    <I18nProvider catalogs={[]} initialLocale="en">
      <CardPopupProvider value={model}>
        <CommentsColumn />
      </CardPopupProvider>
    </I18nProvider>,
  );
  return { onRefreshUpdates, onDeleteUpdate, onRefreshActivity };
}

describe("comments read failure", () => {
  it("shows the error with a retry that reads the comments again", () => {
    const { onRefreshUpdates } = show({ updatesError: true, updates: [] });
    const alert = screen.getByRole("alert");
    expect(alert.textContent).toContain(en.related.comments.updatesErrorTitle);
    expect(screen.queryByText(en.related.comments.emptyTitle)).toBeNull();
    fireEvent.click(
      within(alert).getByRole("button", { name: en.related.comments.retry }),
    );
    expect(onRefreshUpdates).toHaveBeenCalledTimes(1);
  });

  it("shows no error when the comments read", () => {
    show({ updates: [comment] });
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.getByText("Ship it")).toBeTruthy();
  });
});

describe("moderator delete", () => {
  it("lets a Board manager delete another person's comment after a confirm", () => {
    const { onDeleteUpdate } = show({ canModerateComments: true });
    const row = document.querySelector('[data-comment="c-1"]') as HTMLElement;
    fireEvent.click(
      within(row).getByRole("button", { name: en.related.comments.delete }),
    );
    const confirm = row.querySelector("[data-comment-confirm]") as HTMLElement;
    expect(onDeleteUpdate).not.toHaveBeenCalled();
    fireEvent.click(
      within(confirm).getByRole("button", {
        name: en.related.comments.deleteConfirm,
      }),
    );
    // The delete quotes the version the list returned.
    expect(onDeleteUpdate).toHaveBeenCalledWith("c-1", 4);
  });

  it("lets a workspace Owner or Admin delete it too, as the server says (canDelete), but not on a read-only item", () => {
    const { onDeleteUpdate } = show({
      updates: [{ ...comment, canDelete: true }],
    });
    const row = document.querySelector('[data-comment="c-1"]') as HTMLElement;
    fireEvent.click(
      within(row).getByRole("button", { name: en.related.comments.delete }),
    );
    fireEvent.click(
      within(
        row.querySelector("[data-comment-confirm]") as HTMLElement,
      ).getByRole("button", { name: en.related.comments.deleteConfirm }),
    );
    expect(onDeleteUpdate).toHaveBeenCalledWith("c-1", 4);

    document.body.innerHTML = "";
    show({
      updates: [{ ...comment, canDelete: true }],
      canComment: false,
    });
    const readOnly = document.querySelector(
      '[data-comment="c-1"]',
    ) as HTMLElement;
    expect(
      within(readOnly).queryByRole("button", {
        name: en.related.comments.delete,
      }),
    ).toBeNull();
  });

  it("keeps a deleted comment's replies under a placeholder with no author or text", () => {
    show({
      updates: [
        { ...comment, id: "c-9", body: "", deleted: true },
        { ...comment, id: "r-1", body: "a reply", parentId: "c-9" },
      ],
    });
    const placeholder = document.querySelector("[data-comment-deleted]");
    expect(placeholder).not.toBeNull();
    expect(placeholder?.textContent).not.toContain("Ship it");
    expect(document.body.textContent).toContain("a reply");
  });

  it("hides delete on another person's comment from a commenter, and offers no Edit", () => {
    show({ canModerateComments: false });
    const row = document.querySelector('[data-comment="c-1"]') as HTMLElement;
    expect(
      within(row).queryByRole("button", { name: en.related.comments.delete }),
    ).toBeNull();
    expect(
      within(row).queryByRole("button", { name: en.related.comments.edit }),
    ).toBeNull();
  });
});

describe("comment body is text, never markup (UC-COL-H04)", () => {
  const hostile =
    '<script>alert(1)</script> [go](javascript:alert(1)) <img src=x onerror="alert(1)"> <a href="javascript:alert(1)">x</a>';

  it("shows markup and script as text, with no element or link made from it", () => {
    show({ updates: [{ ...comment, id: "c-x", body: hostile }] });
    const row = document.querySelector('[data-comment="c-x"]') as HTMLElement;
    expect(row.querySelector("script")).toBeNull();
    expect(row.querySelector("img")).toBeNull();
    expect(row.querySelector("a")).toBeNull();
    expect(row.querySelector('[href^="javascript"]')).toBeNull();
    expect(row.textContent).toContain("<script>alert(1)</script>");
  });
});

describe("comment on an item (R01)", () => {
  it("disables the composer for a viewer and names the reason", () => {
    show({ canComment: false });
    const note = screen.getByText(en.related.comments.readOnlyPermission);
    expect(note.closest('[aria-disabled="true"]')).not.toBeNull();
    expect(screen.queryByRole("textbox")).toBeNull();
  });

  it("disables the composer on an archived board with its own reason", () => {
    show({ canComment: false, frozen: true });
    expect(screen.getByText(en.related.comments.readOnlyArchived)).toBeTruthy();
    expect(screen.queryByRole("textbox")).toBeNull();
  });

  it.each([
    ["archived", "item-archived", en.related.comments.readOnlyItemArchived],
    ["deleted while open", "gone", en.related.comments.readOnlyGone],
  ])(
    "takes no comment, reply or reaction on a card that is %s, and says why",
    (_, readOnly, reason) => {
      show({
        readOnly,
        updates: [
          {
            ...comment,
            reactions: [
              { emoji: "👍", count: 1, reactedByMe: false, users: [] },
            ],
          },
        ],
      });
      expect(
        screen.getByText(reason).closest('[aria-disabled="true"]'),
      ).not.toBeNull();
      expect(
        screen.queryByRole("button", {
          name: en.related.comments.composerPlaceholder,
        }),
      ).toBeNull();
      const row = within(
        document.querySelector('[data-comment="c-1"]') as HTMLElement,
      );
      expect(
        row.queryByRole("button", { name: en.related.comments.reply }),
      ).toBeNull();
      // The reaction stays readable and is no longer a control.
      const reaction = row.getByText("👍").closest("button");
      expect(reaction?.getAttribute("aria-disabled")).toBe("true");
    },
  );

  it("keeps Edit and Delete on the author's own comment of an archived card, which the server allows", () => {
    show({ readOnly: "item-archived", viewerUserId: "user-a" });
    const row = within(
      document.querySelector('[data-comment="c-1"]') as HTMLElement,
    );
    for (const name of [en.related.comments.edit, en.related.comments.delete])
      expect(row.getByRole("button", { name })).toBeTruthy();
  });

  it("shows the empty state when there is no comment", () => {
    show({ updates: [] });
    expect(screen.getByText(en.related.comments.emptyTitle)).toBeTruthy();
  });

  it("opens the composer for a commenter, keeps Post off while empty, and posts the text", () => {
    const onCreateUpdate = vi.fn();
    show({ updates: [], onCreateUpdate });
    fireEvent.click(
      screen.getByRole("button", {
        name: en.related.comments.composerPlaceholder,
      }),
    );
    const box = screen.getByRole("textbox", {
      name: en.related.comments.composerLabel,
    });
    const send = screen.getByRole("button", { name: en.related.comments.send });
    expect((send as HTMLButtonElement).disabled).toBe(true);
    fireEvent.change(box, { target: { value: "Looks good" } });
    expect((send as HTMLButtonElement).disabled).toBe(false);
    fireEvent.click(send);
    expect(onCreateUpdate).toHaveBeenCalledTimes(1);
    expect(JSON.stringify(onCreateUpdate.mock.calls[0])).toContain(
      "Looks good",
    );
  });
});

describe("reply, edit or delete a comment (R02)", () => {
  it("offers Edit and Delete to the author and not to another member", () => {
    show({ viewerUserId: "user-a" });
    const row = document.querySelector('[data-comment="c-1"]') as HTMLElement;
    expect(
      within(row).getByRole("button", { name: en.related.comments.edit }),
    ).toBeTruthy();
    expect(
      within(row).getByRole("button", { name: en.related.comments.delete }),
    ).toBeTruthy();
  });

  it("attaches a reply written under a reply to the top-level comment", () => {
    const onCreateUpdate = vi.fn();
    show({
      updates: [
        comment,
        { ...comment, id: "r-1", body: "first reply", parentId: "c-1" },
      ],
      onCreateUpdate,
    });
    const reply = document.querySelector('[data-comment="r-1"]') as HTMLElement;
    fireEvent.click(
      within(reply).getByRole("button", { name: en.related.comments.reply }),
    );
    const box = screen.getByRole("textbox");
    fireEvent.change(box, { target: { value: "answer" } });
    fireEvent.keyDown(box, { key: "Enter", ctrlKey: true });
    expect(JSON.stringify(onCreateUpdate.mock.calls[0])).toContain(
      '"parentCommentId":"c-1"',
    );
  });
});

// UC-COL-D01: the item's history sits in the same feed as its comments, newest first.
describe("item activity history", () => {
  const renamed = {
    id: "a-1",
    cardId: "item-1",
    actor: "Grace Hopper",
    action: "renamed the card",
    createdAt: "2026-11-02T09:00:00.000Z",
  };
  const older = {
    id: "a-0",
    cardId: "item-1",
    actor: "Linus",
    action: "created the card",
    createdAt: "2026-10-30T09:00:00.000Z",
  };

  it("lists each recorded change with its actor, newest first among the comments", () => {
    show({ activity: [older, renamed] });
    const feed = document.querySelector("[data-comment-feed]")!;
    const text = feed.textContent ?? "";
    expect(text).toContain("Grace Hopper");
    expect(text).toContain("renamed the card");
    // The rename (Nov 2) comes before the comment (Nov 1), which comes before the creation (Oct 30).
    expect(text.indexOf("renamed the card")).toBeLessThan(
      text.indexOf("Ship it"),
    );
    expect(text.indexOf("Ship it")).toBeLessThan(
      text.indexOf("created the card"),
    );
  });

  it("shows the history failure with a retry that reads the activity again, and keeps the comments", () => {
    const { onRefreshActivity } = show({ activityError: true });
    const alert = screen.getByRole("alert");
    expect(alert.textContent).toContain(en.related.comments.errorTitle);
    fireEvent.click(
      within(alert).getByRole("button", { name: en.related.comments.retry }),
    );
    expect(onRefreshActivity).toHaveBeenCalledTimes(1);
    expect(screen.getByText("Ship it")).toBeTruthy();
  });

  it("says nothing happened yet when there is no history and no comment", () => {
    show({ updates: [], activity: [] });
    expect(screen.getByText(en.related.comments.emptyTitle)).toBeTruthy();
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("reads the next page of the history with Show more, and holds the button while it loads", () => {
    const onMore = vi.fn();
    show({ activity: [renamed], updatesMore: { loading: false, onMore } });
    fireEvent.click(
      screen.getByRole("button", { name: en.related.comments.more }),
    );
    expect(onMore).toHaveBeenCalledTimes(1);
  });

  it("disables Show more while the next page is loading", () => {
    show({
      activity: [renamed],
      updatesMore: { loading: true, onMore: vi.fn() },
    });
    const button = screen.getByRole("button", {
      name: en.related.comments.loading,
    }) as HTMLButtonElement;
    expect(button.disabled).toBe(true);
  });

  it("shows the loading state while neither comments nor history have arrived", () => {
    show({ updates: [], activityLoading: true });
    expect(screen.getByLabelText(en.related.comments.loading)).toBeTruthy();
    expect(screen.queryByText(en.related.comments.emptyTitle)).toBeNull();
  });
});
