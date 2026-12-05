import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { act, fireEvent, render, screen, waitFor } from "@notrelix/testing";
import {
  ChatMessageList,
  type ChatMessageListProps,
} from "../web/components/chat-message-list";
import { buildChatRows, type PendingMessage } from "../core/model/chat-model";
import type { ChatMessage } from "../core/types/chat";
import { en } from "../web/components/chat.copy";

const ME = "user-me";
const TZ = "UTC";

function message(
  sequence: number,
  overrides: Partial<ChatMessage> = {},
): ChatMessage {
  return {
    id: `m-${sequence}`,
    spaceId: "space-1",
    sequence,
    kind: "user",
    authorId: "user-other",
    content: `text ${sequence}`,
    clientMessageId: null,
    replyToId: null,
    edited: false,
    deleted: false,
    createdAt: "2026-11-10T09:00:00.000Z",
    editedAt: null,
    deletedAt: null,
    version: 1,
    ...overrides,
  };
}

function props(
  messages: ChatMessage[],
  pending: PendingMessage[] = [],
  rest: Partial<ChatMessageListProps> = {},
): ChatMessageListProps {
  return {
    channelName: "general",
    rows: buildChatRows({ messages, pending, firstUnread: null, timeZone: TZ }),
    status: "ready",
    hasOlder: false,
    isLoadingOlder: false,
    hasNewer: false,
    isLoadingNewer: false,
    scrollRequest: null,
    editing: null,
    staleNotice: null,
    viewerId: ME,
    authorName: (id) => (id === ME ? "Me" : "Other person"),
    locale: "en",
    timeZone: TZ,
    copy: en,
    onRetryLoad: vi.fn(),
    onOlderNeeded: vi.fn(),
    onNewerNeeded: vi.fn(),
    onAtBottomChange: vi.fn(),
    onJumpLatest: vi.fn(),
    onEditDraftChange: vi.fn(),
    onEditSave: vi.fn(),
    onEditCancel: vi.fn(),
    onRetryPending: vi.fn(),
    onDiscardPending: vi.fn(),
    pendingEntries: pending,
    ...rest,
  };
}

function sending(clientMessageId: string): PendingMessage {
  return {
    clientMessageId,
    spaceId: "space-1",
    content: "mine",
    authorId: ME,
    createdAt: "2026-11-10T09:05:00.000Z",
    status: "sending",
    failure: null,
  };
}

describe("ChatMessageList: stable rows", () => {
  it("keeps the same row element when a pending send is confirmed", () => {
    const { rerender } = render(
      <ChatMessageList {...props([message(1)], [sending("c-1")])} />,
    );
    const before = screen.getByText("mine").closest("li");
    expect(before).not.toBeNull();
    rerender(
      <ChatMessageList
        {...props([
          message(1),
          message(2, {
            authorId: ME,
            content: "mine",
            clientMessageId: "c-1",
            createdAt: "2026-11-10T09:05:00.000Z",
          }),
        ])}
      />,
    );
    expect(screen.getByText("mine").closest("li")).toBe(before);
  });
});

describe("ChatMessageList: a long history with layout", () => {
  beforeEach(() => {
    vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockImplementation(
      function (this: HTMLElement) {
        const height = this.tagName === "LI" ? 50 : 600;
        return {
          x: 0,
          y: 0,
          top: 0,
          left: 0,
          right: 760,
          bottom: height,
          width: 760,
          height,
          toJSON: () => ({}),
        };
      },
    );
    vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockReturnValue(600);
    vi.spyOn(HTMLElement.prototype, "offsetWidth", "get").mockReturnValue(760);
    // jsdom has no scrolling methods; the list scrolls to keep its place.
    HTMLElement.prototype.scrollBy = vi.fn();
    HTMLElement.prototype.scrollTo = vi.fn();
  });
  afterEach(() => {
    vi.restoreAllMocks();
  });

  const wrap = (node: React.ReactNode) => node;
  const many = (from: number, to: number) =>
    Array.from({ length: to - from + 1 }, (_, i) => message(from + i));

  it("grows in a new message's row, not the history", async () => {
    const animate = vi.fn();
    HTMLElement.prototype.animate = animate;
    HTMLElement.prototype.getAnimations = () => [];
    const { rerender } = render(<ChatMessageList {...props(many(1, 30))} />);
    await waitFor(() =>
      expect(
        screen.getByRole("log").querySelectorAll("li").length,
      ).toBeGreaterThan(0),
    );
    expect(animate).not.toHaveBeenCalled();
    rerender(<ChatMessageList {...props(many(1, 31))} />);
    const log = screen.getByRole("log");
    await waitFor(() =>
      expect(log.querySelector("#message-m-31")).not.toBeNull(),
    );
    expect(animate).toHaveBeenCalledTimes(1);
    expect(animate.mock.contexts[0]).toBe(log.querySelector("#message-m-31"));
    expect(animate.mock.calls[0]![0][0]).toMatchObject({
      height: "0px",
      opacity: 0,
    });
    delete (HTMLElement.prototype as Partial<HTMLElement>).animate;
    delete (HTMLElement.prototype as Partial<HTMLElement>).getAnimations;
  });

  it("keeps the rows already drawn when an older page is added above", async () => {
    const { rerender } = render(
      wrap(
        <ChatMessageList {...props(many(21, 60), [], { hasOlder: true })} />,
      ),
    );
    const log = screen.getByRole("log");
    await waitFor(() =>
      expect(log.querySelector("#message-m-60")).not.toBeNull(),
    );
    const before = log.querySelector("#message-m-60");
    rerender(
      wrap(<ChatMessageList {...props(many(1, 60), [], { hasOlder: true })} />),
    );
    expect(screen.getByRole("log").querySelector("#message-m-60")).toBe(before);
  });

  it("shows the older-page placeholder in a strip of fixed height above the rows", async () => {
    const { rerender } = render(
      wrap(<ChatMessageList {...props(many(1, 40), [], { hasOlder: true })} />),
    );
    const log = screen.getByRole("log");
    await waitFor(() => expect(log.querySelector("li")).not.toBeNull());
    const strip = () =>
      log.querySelector<HTMLElement>('[style*="height: 36px"]')!;
    const before = strip().style.height;
    expect(before).toBe("36px");
    rerender(
      wrap(
        <ChatMessageList
          {...props(many(1, 40), [], { hasOlder: true, isLoadingOlder: true })}
        />,
      ),
    );
    expect(strip().style.height).toBe(before);
    expect(screen.getByText(en.list.loadingOlder)).toBeTruthy();
  });
});

describe("ChatMessageList: the jump to the newest", () => {
  function scrolledUp() {
    const log = screen.getByRole("log");
    Object.defineProperty(log, "scrollHeight", {
      configurable: true,
      value: 5000,
    });
    Object.defineProperty(log, "clientHeight", {
      configurable: true,
      value: 500,
    });
    log.scrollTop = -4500;
    fireEvent.scroll(log);
    return log;
  }

  it("jumps at once when the reader prefers reduced motion", () => {
    vi.stubGlobal("matchMedia", (query: string) => ({
      matches: query.includes("reduce"),
      media: query,
      addEventListener: () => undefined,
      removeEventListener: () => undefined,
    }));
    render(<ChatMessageList {...props([message(1)])} />);
    const log = scrolledUp();
    fireEvent.click(screen.getByRole("button", { name: en.list.jumpLatest }));
    expect(log.scrollTop).toBe(0);
    vi.unstubAllGlobals();
  });
});

describe("ChatMessageList: under a floating composer", () => {
  it("leaves room equal to the composer under the last row, with a fade and the pill above it", () => {
    render(<ChatMessageList {...props([message(1)])} bottomInset={96} />);
    const log = screen.getByRole("log");
    // The strip under the rows is the composer's height plus the list's own end padding.
    expect(log.querySelector('[style*="height: 120px"]')).not.toBeNull();
    const fade = screen.getByTestId("chat-list-fade");
    expect(fade.className).toContain("from-background");
    expect(fade.className).toContain("pointer-events-none");
    expect(fade.style.height).toBe("136px");
    expect(screen.getByTestId("chat-jump-latest-layer").style.bottom).toBe(
      "108px",
    );
  });

  it("lifts the jump pill 2 px on hover with a light overshoot, never scales it, and does not move under reduced motion", () => {
    render(<ChatMessageList {...props([message(1)])} />);
    const pill = screen
      .getByTestId("chat-jump-latest-layer")
      .querySelector("button")!;
    expect(pill.className).toContain("hover:-translate-y-0.5");
    expect(pill.className).toContain("active:translate-y-0");
    expect(pill.className).toContain("duration-200");
    expect(pill.className).toContain("ease-[cubic-bezier(.34,1.56,.64,1)]");
    expect(pill.className).not.toContain("scale-");
    expect(pill.className).toContain("motion-reduce:hover:translate-y-0");
  });
});

// jsdom has no layout, so the geometry of a bottom-anchored scroller is modelled here: 500 px view, 50 px rows, the end
// of the content at the bottom edge when `scrollTop` is 0 and `-scrollTop` px lower when the reader is above it.
describe("ChatMessageList: anchored to the end", () => {
  const VIEW_PX = 500;
  const ROW_PX = 50;
  const many = (to: number) =>
    Array.from({ length: to }, (_, i) => message(i + 1));
  let writes: number[];
  let animate: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    vi.useFakeTimers();
    animate = vi.fn();
    HTMLElement.prototype.animate = animate as never;
    HTMLElement.prototype.getAnimations = () => [];
    vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockReturnValue(
      ROW_PX,
    );
    vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockImplementation(
      function (this: HTMLElement) {
        const log = document.querySelector<HTMLElement>("[role=log]")!;
        const lis = Array.from(log.querySelectorAll(":scope li[data-row-key]"));
        const at = lis.indexOf(this);
        const endY = VIEW_PX - log.scrollTop;
        const top = this === log ? 0 : endY - (lis.length - at) * ROW_PX;
        const height = this === log ? VIEW_PX : ROW_PX;
        return {
          x: 0,
          y: top,
          top,
          left: 0,
          right: 760,
          bottom: top + height,
          width: 760,
          height,
          toJSON: () => ({}),
        };
      },
    );
    // jsdom has no scrolling methods; the list must never need them.
    HTMLElement.prototype.scrollTo = vi.fn();
  });
  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    delete (HTMLElement.prototype as Partial<HTMLElement>).animate;
    delete (HTMLElement.prototype as Partial<HTMLElement>).getAnimations;
  });

  function open(scrollTop = 0) {
    const view = render(<ChatMessageList {...props(many(30))} />);
    const log = screen.getByRole("log");
    let top = scrollTop;
    writes = [];
    Object.defineProperties(log, {
      clientHeight: { configurable: true, value: VIEW_PX },
      scrollHeight: {
        configurable: true,
        get: () => ROW_PX * log.querySelectorAll("li").length,
      },
      scrollTop: {
        configurable: true,
        get: () => top,
        set: (value: number) => {
          writes.push(value);
          top = value;
        },
      },
    });
    fireEvent.scroll(log);
    act(() => void vi.advanceTimersByTime(1000));
    writes.length = 0;
    const rerender = (
      messages: ChatMessage[],
      more: Partial<ChatMessageListProps> = {},
      pending: PendingMessage[] = [],
    ) => view.rerender(<ChatMessageList {...props(messages, pending, more)} />);
    const settle = () => act(() => void vi.advanceTimersByTime(1000));
    return { log, rerender, settle };
  }
  const pill = () =>
    screen.getByTestId("chat-jump-latest-layer").querySelector("button")!
      .dataset.visible;

  it("appends my own row without touching the scroll offset, and shows it", () => {
    const { log, rerender, settle } = open();
    rerender(many(30), {}, [sending("c-1")]);
    settle();
    expect(screen.getByText("mine")).toBeTruthy();
    expect(writes).toEqual([]);
    expect(log.scrollTop).toBe(0);
    expect(animate).toHaveBeenCalledTimes(1);
    expect(pill()).toBe("false");
  });

  it("appends a received row without touching the scroll offset", () => {
    const { log, rerender, settle } = open();
    rerender(many(31));
    settle();
    expect(log.querySelector("#message-m-31")).not.toBeNull();
    expect(writes).toEqual([]);
    expect(log.scrollTop).toBe(0);
    expect(animate).toHaveBeenCalledTimes(1);
    expect(pill()).toBe("false");
  });

  it("opens and closes the typing bubble with earlier rows kept and no scroll", () => {
    const { log, rerender, settle } = open();
    const before = Array.from(log.querySelectorAll("li[data-row-key]"));
    rerender(many(30), { typingIds: ["user-other"] });
    settle();
    expect(
      log.querySelector('[data-testid="chat-typing-bubble"]'),
    ).not.toBeNull();
    expect(writes).toEqual([]);
    rerender(many(30), { typingIds: [] });
    settle();
    expect(log.querySelector('[data-testid="chat-typing-bubble"]')).toBeNull();
    expect(Array.from(log.querySelectorAll("li[data-row-key]"))).toEqual(
      before,
    );
    expect(writes).toEqual([]);
    expect(log.scrollTop).toBe(0);
    expect(pill()).toBe("false");
  });

  it("keeps the first visible row of a reader in the history when a row arrives, and offers the pill", () => {
    const { log, rerender, settle } = open(-300);
    const firstVisible = () =>
      Array.from(log.querySelectorAll<HTMLElement>("li[data-row-key]")).find(
        (li) => li.getBoundingClientRect().bottom > 0,
      )!;
    const row = firstVisible();
    const top = row.getBoundingClientRect().top;
    rerender(many(31));
    settle();
    expect(firstVisible()).toBe(row);
    expect(row.getBoundingClientRect().top).toBe(top);
    expect(pill()).toBe("true");
    // A reader away from the end sees the row at once, not growing.
    expect(animate).not.toHaveBeenCalled();
  });
});
