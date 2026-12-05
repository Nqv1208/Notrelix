import type { ReactNode } from "react";
import {
  fireEvent,
  render,
  renderHook,
  screen,
  waitFor,
} from "@notrelix/testing";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { beforeAll, describe, expect, it, vi } from "vitest";
import type { ChatVoiceRecorder } from "../core/api/chat-voice-recorder";
import { voiceFactsOf } from "../core/model/voice-model";
import { createNotrelixClient } from "@notrelix/contracts";
import {
  MockStore,
  createMockFetch,
  defaultConfig,
  mockIds,
} from "@notrelix/dev-mock-backend";
import { ChatThreadPanel } from "../web/components/chat-thread-panel";
import {
  createChatHooks,
  flattenPages,
} from "../state/query/create-chat-hooks";
import { en } from "../web/components/chat.copy";
import type { ChatMessage } from "../core/types/chat";

const WORKSPACE = mockIds.workspaces.primary;

function setup() {
  const store = new MockStore({ ...defaultConfig });
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: (input, init) => createMockFetch(store)(input, init),
  });
  const hooks = createChatHooks({
    api: client.api,
    endpoints: client.endpoints,
  });
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  const wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  );
  return { store, hooks, queryClient, wrapper };
}

/** The first plain message of the general channel: a thread can start from it. */
async function rootOfGeneral(
  hooks: ReturnType<typeof setup>["hooks"],
): Promise<ChatMessage> {
  const channels = await hooks.service.listChannels(WORKSPACE);
  const general = channels.find((channel) => channel.name === "general")!;
  const page = await hooks.service.listMessages(WORKSPACE, general.id, {}, 50);
  const root = flattenPages({ pageParams: [{}], pages: [page] }).find(
    (message) =>
      message.kind === "user" &&
      !message.deleted &&
      message.threadRootId == null,
  );
  if (!root) throw new Error("no root in the mock");
  return root;
}

beforeAll(() => {
  URL.createObjectURL = vi.fn(() => "blob:thread-voice");
  URL.revokeObjectURL = vi.fn();
});

describe("ChatThreadPanel", () => {
  it("records from the microphone and replies in the thread with the recording as a voice message (UC-CHT-I04)", async () => {
    const { hooks, wrapper } = setup();
    const root = await rootOfGeneral(hooks);
    const mutate = vi.fn();
    const stubbed = {
      ...hooks,
      useReplyInThread: () => ({ mutate, isPending: false }),
    } as unknown as typeof hooks;
    const recorder: ChatVoiceRecorder = {
      isSupported: () => true,
      start: vi.fn(async () => undefined),
      pause: vi.fn(),
      resume: vi.fn(),
      stop: vi.fn(async () => ({
        blob: new Blob(["voice"], { type: "audio/webm" }),
        durationMs: 4000,
        waveform: [5, 250, 120],
      })),
      cancel: vi.fn(),
    };
    render(
      <ChatThreadPanel
        hooks={stubbed}
        workspaceId={WORKSPACE}
        rootId={root.id}
        viewerId="someone"
        authorName={() => "Author"}
        copy={en}
        locale="en"
        timeZone="UTC"
        spaceLabel="# general"
        pinnedIds={new Set<string>()}
        voiceRecorder={recorder}
        onClose={vi.fn()}
        onReact={vi.fn()}
        onTogglePin={vi.fn()}
      />,
      { wrapper },
    );

    fireEvent.click(
      await screen.findByRole("button", { name: en.voice.record }),
    );
    fireEvent.click(await screen.findByRole("button", { name: en.voice.stop }));
    fireEvent.click(await screen.findByRole("button", { name: en.voice.send }));

    expect(mutate).toHaveBeenCalledTimes(1);
    const input = mutate.mock.calls[0]![0] as {
      content: string;
      files: File[];
    };
    expect(input.content).toBe("");
    expect(input.files).toHaveLength(1);
    expect(voiceFactsOf(input.files[0]!)).toEqual({
      durationMs: 4000,
      waveform: [5, 250, 120],
    });
  });

  it("shows the root and its replies, and sends a reply that can also go to the channel", async () => {
    const { hooks, wrapper } = setup();
    const root = await rootOfGeneral(hooks);
    const onClose = vi.fn();
    const pinnedIds = new Set<string>();
    const view = render(
      <ChatThreadPanel
        hooks={hooks}
        workspaceId={WORKSPACE}
        rootId={root.id}
        viewerId="someone"
        authorName={() => "Author"}
        copy={en}
        locale="en"
        timeZone="UTC"
        spaceLabel="# general"
        pinnedIds={pinnedIds}
        onClose={onClose}
        onReact={vi.fn()}
        onTogglePin={vi.fn()}
      />,
      { wrapper },
    );
    await waitFor(() =>
      expect(screen.getByTestId("chat-thread-replies")).toBeTruthy(),
    );
    expect(screen.getByRole("region", { name: "Thread" })).toBeTruthy();

    const box = screen.getByRole("textbox", { name: "Reply in thread" });
    fireEvent.change(box, { target: { value: "Đã kiểm tra xong" } });
    fireEvent.click(
      screen.getByRole("checkbox", { name: "Also send to channel" }),
    );
    fireEvent.click(screen.getByRole("button", { name: "Send" }));
    await waitFor(() =>
      expect(screen.getByText("Đã kiểm tra xong")).toBeTruthy(),
    );
    // The choice stays on for the next reply.
    expect(
      (
        screen.getByRole("checkbox", {
          name: "Also send to channel",
        }) as HTMLInputElement
      ).checked,
    ).toBe(true);

    expect(screen.getByTestId("chat-thread-follow-state").textContent).toBe(
      "Not following",
    );
    fireEvent.keyDown(screen.getByRole("button", { name: "Thread options" }), {
      key: "Enter",
    });
    fireEvent.click(
      await screen.findByRole("menuitem", { name: "Follow thread" }),
    );
    await waitFor(() =>
      expect(screen.getByTestId("chat-thread-follow-state").textContent).toBe(
        "Following",
      ),
    );
    fireEvent.click(screen.getByRole("button", { name: "Close thread" }));
    expect(onClose).toHaveBeenCalledTimes(1);
    view.unmount();
  });

  it("keeps the caller's text when the reply cannot be sent", async () => {
    const { hooks, wrapper } = setup();
    const root = await rootOfGeneral(hooks);
    const failing = {
      ...hooks,
      useReplyInThread: () => ({
        mutate: (_input: unknown, options?: { onError?: () => void }) =>
          options?.onError?.(),
        isPending: false,
      }),
    } as unknown as typeof hooks;
    render(
      <ChatThreadPanel
        hooks={failing}
        workspaceId={WORKSPACE}
        rootId={root.id}
        viewerId="someone"
        authorName={() => "Author"}
        copy={en}
        locale="en"
        timeZone="UTC"
        spaceLabel="# general"
        pinnedIds={new Set()}
        onClose={vi.fn()}
        onReact={vi.fn()}
        onTogglePin={vi.fn()}
      />,
      { wrapper },
    );
    await waitFor(() =>
      expect(screen.getByTestId("chat-thread-replies")).toBeTruthy(),
    );
    const box = screen.getByRole("textbox", { name: "Reply in thread" });
    fireEvent.change(box, { target: { value: "keep me" } });
    fireEvent.click(screen.getByRole("button", { name: "Send" }));
    expect((await screen.findByRole("alert")).textContent).toContain(
      "The reply did not send. Your text is kept.",
    );
    expect((box as HTMLTextAreaElement).value).toBe("keep me");
  });

  it("keeps the caller's text and says to wait when the reply is rate limited", async () => {
    const { hooks, wrapper } = setup();
    const root = await rootOfGeneral(hooks);
    const failing = {
      ...hooks,
      useReplyInThread: () => ({
        mutate: (
          _input: unknown,
          options?: { onError?: (error: unknown) => void },
        ) => options?.onError?.({ status: 429 }),
        isPending: false,
      }),
    } as unknown as typeof hooks;
    render(
      <ChatThreadPanel
        hooks={failing}
        workspaceId={WORKSPACE}
        rootId={root.id}
        viewerId="someone"
        authorName={() => "Author"}
        copy={en}
        locale="en"
        timeZone="UTC"
        spaceLabel="# general"
        pinnedIds={new Set()}
        onClose={vi.fn()}
        onReact={vi.fn()}
        onTogglePin={vi.fn()}
      />,
      { wrapper },
    );
    await waitFor(() =>
      expect(screen.getByTestId("chat-thread-replies")).toBeTruthy(),
    );
    const box = screen.getByRole("textbox", { name: "Reply in thread" });
    fireEvent.change(box, { target: { value: "keep me too" } });
    fireEvent.click(screen.getByRole("button", { name: "Send" }));
    expect((await screen.findByRole("alert")).textContent).toContain(
      en.feedback.rateLimited,
    );
    expect((box as HTMLTextAreaElement).value).toBe("keep me too");
  });
});

describe("an archived thread", () => {
  it("says it was archived and offers a reply that reopens it", async () => {
    const { hooks, wrapper } = setup();
    const root = await rootOfGeneral(hooks);
    const archivedHooks = {
      ...hooks,
      useThreadReplies: (workspaceId: string, rootId: string) => {
        const query = hooks.useThreadReplies(workspaceId, rootId);
        return {
          ...query,
          data: query.data && {
            ...query.data,
            pages: query.data.pages.map((page) => ({
              ...page,
              thread: { ...page.thread, archived: true },
            })),
          },
        };
      },
    } as unknown as typeof hooks;
    render(
      <ChatThreadPanel
        hooks={archivedHooks}
        workspaceId={WORKSPACE}
        rootId={root.id}
        viewerId="someone"
        authorName={() => "Author"}
        copy={en}
        locale="en"
        timeZone="UTC"
        spaceLabel="# general"
        pinnedIds={new Set()}
        onClose={vi.fn()}
      />,
      { wrapper },
    );
    expect(
      (await screen.findByTestId("chat-thread-archived")).textContent,
    ).toBe(en.thread.archivedBanner);
    expect(
      screen.getByRole("textbox", { name: en.thread.reopenLabel }),
    ).toBeTruthy();
  });
});

describe("a thread inactive for 7 days", () => {
  it("shows the archived banner, and a reply reopens it: the banner goes at once", async () => {
    const { hooks, wrapper, store } = setup();
    const root = await rootOfGeneral(hooks);
    await hooks.service.replyInThread(WORKSPACE, root.id, {
      content: "Phản hồi đầu",
      clientMessageId: crypto.randomUUID(),
      alsoSendToChannel: false,
    });
    store.chat.threads.get(root.id)!.lastReplyAt = new Date(
      store.getClock().now().getTime() - 8 * 24 * 60 * 60 * 1000,
    ).toISOString();
    render(
      <ChatThreadPanel
        hooks={hooks}
        workspaceId={WORKSPACE}
        rootId={root.id}
        viewerId="someone"
        authorName={() => "Author"}
        copy={en}
        locale="en"
        timeZone="UTC"
        spaceLabel="# general"
        pinnedIds={new Set()}
        onClose={vi.fn()}
      />,
      { wrapper },
    );
    expect(
      (await screen.findByTestId("chat-thread-archived")).textContent,
    ).toBe(en.thread.archivedBanner);
    fireEvent.change(
      screen.getByRole("textbox", { name: en.thread.reopenLabel }),
      { target: { value: "Mở lại nhé" } },
    );
    fireEvent.click(screen.getByRole("button", { name: "Send" }));
    await waitFor(() => expect(screen.getByText("Mở lại nhé")).toBeTruthy());
    await waitFor(() =>
      expect(screen.queryByTestId("chat-thread-archived")).toBeNull(),
    );
    expect(
      screen.getByRole("textbox", { name: en.thread.composerLabel }),
    ).toBeTruthy();
  });

  it("shows no banner on a thread with a recent reply", async () => {
    const { hooks, wrapper } = setup();
    const root = await rootOfGeneral(hooks);
    await hooks.service.replyInThread(WORKSPACE, root.id, {
      content: "Phản hồi mới",
      clientMessageId: crypto.randomUUID(),
      alsoSendToChannel: false,
    });
    render(
      <ChatThreadPanel
        hooks={hooks}
        workspaceId={WORKSPACE}
        rootId={root.id}
        viewerId="someone"
        authorName={() => "Author"}
        copy={en}
        locale="en"
        timeZone="UTC"
        spaceLabel="# general"
        pinnedIds={new Set()}
        onClose={vi.fn()}
      />,
      { wrapper },
    );
    await screen.findByTestId("chat-thread-replies");
    expect(screen.queryByTestId("chat-thread-archived")).toBeNull();
  });
});

describe("threads I follow", () => {
  it("lists the followed threads through the hook (the empty state when none)", async () => {
    const { hooks, wrapper } = setup();
    const { result } = renderHook(
      () => hooks.useFollowedThreads(WORKSPACE, true),
      { wrapper },
    );
    await waitFor(() => expect(result.current.isSuccess).toBe(true));
    expect(Array.isArray(result.current.data?.pages[0]?.items)).toBe(true);
  });
});
