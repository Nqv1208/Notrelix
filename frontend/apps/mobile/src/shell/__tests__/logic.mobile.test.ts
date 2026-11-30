import { describe, expect, it } from "vitest";
import {
  attentionLine,
  dueCounts,
  otherWorkspacesUnread,
  roleLabel,
  unreadOf,
  workspaceInitials,
  workspaceTone,
  type InboxSummary,
} from "../workspace-model";
import {
  TABS,
  badgeText,
  tabBadges,
  hrefForTab,
  isTabRoot,
  routeForShell,
  tabForPath,
} from "../tabs-model";
import { shouldCloseOnSwipe, shouldOpenOnSwipe } from "../swipe-rules";
import {
  DEFAULT_PREFERENCES,
  createPreferencesStore,
  effectivePreference,
  parsePreferences,
} from "../preferences-storage";
import { reduceAppearance } from "../screens/appearance-screen";
import { highlightParts, withRecent } from "../search-model";
import { pickActiveWorkspace } from "../workspace-store";

const summary: InboxSummary = {
  total: 8,
  perWorkspace: [
    { workspaceId: "a", unread: 5, hasMention: false },
    { workspaceId: "b", unread: 2, hasMention: true },
    { workspaceId: "c", unread: 1, hasMention: false },
  ],
};

describe("workspace rail model", () => {
  it("draws two initials per workspace", () => {
    expect(workspaceInitials("Minh An Group")).toBe("MA");
    expect(workspaceInitials("Bình")).toBe("BÌ");
    expect(workspaceInitials("  ")).toBe("?");
  });

  it("gives a workspace the same tone every time", () => {
    expect(workspaceTone("ws-1")).toBe(workspaceTone("ws-1"));
  });

  it("counts unread only in the other workspaces for the header dot", () => {
    expect(otherWorkspacesUnread(summary, "a")).toBe(3);
    expect(otherWorkspacesUnread(summary, "zzz")).toBe(8);
    expect(otherWorkspacesUnread(undefined, "a")).toBe(0);
  });

  it("reads one workspace's unread and mention flag, zero when it is absent", () => {
    expect(unreadOf(summary, "b")).toMatchObject({
      unread: 2,
      hasMention: true,
    });
    expect(unreadOf(summary, "none").unread).toBe(0);
  });

  it("counts overdue before today and due today by the calendar day", () => {
    const now = new Date(2026, 9, 12, 15, 0);
    const items = [
      { dueAt: new Date(2026, 9, 11, 9, 0).toISOString() },
      { dueAt: new Date(2026, 9, 12, 8, 0).toISOString() },
      { dueAt: new Date(2026, 9, 12, 23, 0).toISOString() },
      { dueAt: new Date(2026, 9, 13, 0, 0).toISOString() },
      { dueAt: null },
    ];
    expect(dueCounts(items, now)).toEqual({ overdue: 1, today: 2 });
  });

  it("words what needs the person in a workspace, work first", () => {
    const none = { overdue: 0, today: 0, approvals: 0, mentionedBy: null };
    expect(attentionLine({ ...none, today: 3, overdue: 1 })).toBe(
      "3 việc hôm nay · 1 quá hạn",
    );
    expect(attentionLine({ ...none, approvals: 1 })).toBe(
      "1 việc chờ bạn duyệt",
    );
    expect(attentionLine({ ...none, mentionedBy: "Lê Văn Bình" })).toBe(
      "Lê Văn Bình nhắc đến bạn",
    );
    expect(attentionLine(none)).toBe("Không có gì cần bạn");
    expect(attentionLine(undefined)).toBe("");
  });

  it("names roles in Vietnamese", () => {
    expect(roleLabel("Admin")).toBe("Quản trị viên");
    expect(roleLabel("weird")).toBeNull();
  });

  it("opens the remembered workspace while the person still belongs to it, else the first", () => {
    const list = [
      { id: "a", name: "A", memberCount: 1 },
      { id: "b", name: "B", memberCount: 1 },
    ];
    expect(pickActiveWorkspace(list, "b")?.id).toBe("b");
    expect(pickActiveWorkspace(list, "gone")?.id).toBe("a");
    expect(pickActiveWorkspace([], "a")).toBeNull();
  });
});

describe("tabs and guard", () => {
  it("has the five tabs in order with their paths", () => {
    expect(TABS.map((t) => t.label)).toEqual([
      "Trang chủ",
      "Việc của tôi",
      "Chat",
      "Hộp thư",
      "Space",
    ]);
    expect(TABS.map((t) => t.href)).toEqual([
      "/",
      "/my-work",
      "/chat",
      "/inbox",
      "/space",
    ]);
    expect(hrefForTab("inbox")).toBe("/inbox");
    expect(tabForPath("/chat")).toBe("chat");
    expect(isTabRoot("/space")).toBe(true);
    expect(isTabRoot("/search")).toBe(false);
  });

  it("shows nothing for zero and caps the badge at 99+", () => {
    expect(badgeText(0)).toBeUndefined();
    expect(badgeText(undefined)).toBeUndefined();
    expect(badgeText(7)).toBe("7");
    expect(badgeText(100)).toBe("99+");
  });

  it("badges My Work with open tasks, Chat with unread conversations and Hộp thư with unread, hiding empty ones", () => {
    expect(
      tabBadges({ openWork: 7, chatConversations: 2, inboxUnread: 3 }),
    ).toEqual({
      "my-work": "7",
      chat: "2",
      inbox: "3",
    });
    expect(
      tabBadges({
        openWork: 0,
        chatConversations: undefined,
        inboxUnread: 120,
      }),
    ).toEqual({ inbox: "99+" });
  });

  it("waits while the session restores, sends a signed-out person to sign-in, opens the app when signed in", () => {
    expect(routeForShell("restoring")).toBe("bootstrap");
    expect(routeForShell("signedOut")).toBe("sign-in");
    expect(routeForShell("signedIn")).toBe("app");
  });
});

describe("drawer swipes", () => {
  it("opens from the edge on a long or fast right swipe only", () => {
    expect(shouldOpenOnSwipe(60, 0)).toBe(true);
    expect(shouldOpenOnSwipe(10, 900)).toBe(true);
    expect(shouldOpenOnSwipe(10, 100)).toBe(false);
  });
  it("closes on a long or fast left swipe only", () => {
    expect(shouldCloseOnSwipe(-80, 0)).toBe(true);
    expect(shouldCloseOnSwipe(-10, -800)).toBe(true);
    expect(shouldCloseOnSwipe(-10, -100)).toBe(false);
    expect(shouldCloseOnSwipe(80, 0)).toBe(false);
  });
});

describe("saved preferences and the theme switch", () => {
  it("falls back to defaults for missing or broken files", () => {
    expect(parsePreferences(null)).toEqual(DEFAULT_PREFERENCES);
    expect(parsePreferences("{nope")).toEqual(DEFAULT_PREFERENCES);
    expect(
      parsePreferences(
        JSON.stringify({ theme: "purple", lastTab: { a: "nowhere" } }),
      ),
    ).toEqual(DEFAULT_PREFERENCES);
  });

  it("keeps the choice across a relaunch", () => {
    let file: string | null = null;
    const slot = {
      readText: () => file,
      writeText: (t: string) => void (file = t),
    };
    createPreferencesStore(slot).write({
      theme: "dem",
      useCompanyDefault: false,
      lastTab: { a: "chat" },
    });
    const reopened = createPreferencesStore(slot).read();
    expect(reopened).toMatchObject({
      theme: "dem",
      useCompanyDefault: false,
      lastTab: { a: "chat" },
    });
  });

  it("still works for this launch when the file cannot be written", () => {
    const store = createPreferencesStore({
      readText: () => null,
      writeText: () => {
        throw new Error("disk full");
      },
    });
    expect(store.write({ theme: "xo-thom" }).theme).toBe("xo-thom");
  });

  it("uses the company default until the person turns it off and picks a colour set", () => {
    const start = DEFAULT_PREFERENCES;
    expect(effectivePreference(start)).toBe("system");
    const picked = reduceAppearance(start, { kind: "pick", theme: "dem" });
    expect(picked).toEqual({ theme: "dem", useCompanyDefault: false });
    expect(effectivePreference(picked)).toBe("dem");
    expect(
      effectivePreference(
        reduceAppearance(picked, { kind: "follow-system", on: true }),
      ),
    ).toBe("system");
    expect(
      reduceAppearance(picked, { kind: "follow-system", on: false }).theme,
    ).toBe("lam");
    expect(
      effectivePreference(
        reduceAppearance(picked, { kind: "company-default", on: true }),
      ),
    ).toBe("system");
  });
});

describe("search helpers", () => {
  it("marks the matching part of a title, ignoring case", () => {
    expect(highlightParts("Đối chiếu sao kê", "ĐỐI")).toEqual([
      { text: "Đối", match: true },
      { text: " chiếu sao kê", match: false },
    ]);
    expect(highlightParts("abc", "zz")).toEqual([
      { text: "abc", match: false },
    ]);
  });

  it("keeps the newest search first without repeats, at most eight", () => {
    expect(withRecent(["a", "b"], "B")).toEqual(["B", "a"]);
    expect(withRecent(["a"], "  ")).toEqual(["a"]);
    const many = Array.from({ length: 8 }, (_, i) => `q${i}`);
    expect(withRecent(many, "new")).toHaveLength(8);
  });
});
