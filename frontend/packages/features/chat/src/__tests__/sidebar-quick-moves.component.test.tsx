import type { ReactNode } from "react";
import { act, renderHook, waitFor } from "@notrelix/testing";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, describe, expect, it, vi } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import {
  MockStore,
  createMockFetch,
  defaultConfig,
  mockIds,
} from "@notrelix/dev-mock-backend";
import { createChatHooks } from "../state/query/create-chat-hooks";
import { chatFailureOf } from "../core/api/chat-failure";

const WORKSPACE = mockIds.workspaces.primary;

interface SentMove {
  readonly url: string;
  readonly body: {
    readonly placements?: readonly {
      readonly channelId: string;
      readonly expectedVersion: number;
    }[];
    readonly expectedVersion?: number;
  };
}

/** The sidebar over a server that keeps versions; a test can keep the answers of the moves back. */
async function openSidebar() {
  const store = new MockStore({ ...defaultConfig, persona: "owner" });
  const server = createMockFetch(store);
  const sent: SentMove[] = [];
  let answer: Promise<unknown> = Promise.resolve();
  let refusal: Response | null = null;
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: async (input, init) => {
      if (init?.method !== "PATCH") return server(input, init);
      sent.push({ url: String(input), body: JSON.parse(String(init.body)) });
      const release = answer;
      const refused = refusal;
      refusal = null;
      const response = refused ?? (await server(input, init));
      await release;
      return response;
    },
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
  const view = renderHook(
    () => ({
      channels: hooks.useChannels(WORKSPACE),
      groups: hooks.useChannelGroups(WORKSPACE),
      reorder: hooks.useReorderChannels(WORKSPACE),
      update: hooks.useUpdateChannelGroups(WORKSPACE),
    }),
    { wrapper },
  );
  const { result } = view;
  await waitFor(() => {
    expect(result.current.channels.isSuccess).toBe(true);
    expect(result.current.groups.isSuccess).toBe(true);
  });
  const channel = (id: string) =>
    result.current.channels.data!.find((one) => one.id === id)!;
  const category = (id: string) =>
    result.current.groups.data!.find((one) => one.id === id)!;
  const kindOf = (error: unknown) => chatFailureOf(error).kind;
  return {
    store,
    sent,
    channel,
    category,
    movable: result.current.channels
      .data!.filter((one) => one.role === "manager" && !one.isArchived)
      .map((one) => one.id),
    order: () => result.current.channels.data!.map((one) => one.id),
    /** Moves the channel as the screen shows it now; answers "sent" or the kind of the refusal. */
    move: (id: string, position: number, groupId = channel(id).groupId) =>
      result.current.reorder
        .mutateAsync([
          {
            channelId: id,
            groupId: groupId ?? null,
            position,
            expectedVersion: channel(id).version,
          },
        ])
        .then(() => "sent", kindOf),
    change: (id: string, next: { name?: string; position?: number }) =>
      result.current.update
        .mutateAsync([
          {
            group: category(id),
            name: next.name ?? category(id).name,
            position: next.position ?? category(id).position,
          },
        ])
        .then(() => "sent", kindOf),
    holdAnswers: () => {
      let release: () => void = () => undefined;
      answer = new Promise<void>((resolve) => (release = resolve));
      return () => {
        answer = Promise.resolve();
        release();
      };
    },
    /** The answers held back never come; the later ones do. */
    loseHeldAnswers: () => void (answer = Promise.resolve()),
    refuseNext: (status: number) => (refusal = new Response("{}", { status })),
  };
}

type Sidebar = Awaited<ReturnType<typeof openSidebar>>;

/** Starts a move and waits until the sidebar shows it. */
async function drag(
  sidebar: Sidebar,
  id: string,
  position: number,
): Promise<{ readonly outcome: Promise<string> }> {
  let outcome: Promise<string> = Promise.resolve("");
  await act(async () => {
    outcome = sidebar.move(id, position);
  });
  await waitFor(() => expect(sidebar.channel(id).position).toBe(position));
  return { outcome };
}

const versionsSent = (sidebar: Sidebar) =>
  sidebar.sent.map(
    (one) =>
      one.body.placements?.[0]?.expectedVersion ?? one.body.expectedVersion,
  );

/** The person turns to another tab, or comes back. */
function showTab(state: "visible" | "hidden") {
  Object.defineProperty(document, "visibilityState", {
    configurable: true,
    value: state,
  });
  window.dispatchEvent(new Event("visibilitychange"));
}
afterEach(() => showTab("visible"));

describe("a move with no answer and no error", () => {
  afterEach(() => vi.useRealTimers());

  it("is told after 30 seconds, and the next one is refused and told when the first arrived after all", async () => {
    const sidebar = await openSidebar();
    const [id] = sidebar.movable as [string];
    const { version } = sidebar.channel(id);

    vi.useFakeTimers({ shouldAdvanceTime: true });
    sidebar.holdAnswers();
    const first = await drag(sidebar, id, 5000);
    const second = await drag(sidebar, id, 6000);
    const third = await drag(sidebar, id, 7000);
    expect(versionsSent(sidebar)).toEqual([version]);
    // From here on the server answers at once; only the first answer is lost.
    sidebar.loseHeldAnswers();
    await act(() => vi.advanceTimersByTimeAsync(30_000));

    expect(await first.outcome).toBe("network");
    expect(await second.outcome).toBe("stale");
    expect(await third.outcome).toBe("stale");
    expect(versionsSent(sidebar)).toEqual([version, version, version]);
    await waitFor(() =>
      expect(sidebar.channel(id)).toMatchObject({
        position: 5000,
        version: version + 1,
      }),
    );
  });
});

describe("two quick moves of one channel (UC-CHT-A04)", () => {
  it("sends the second after the first is answered, with the version the first left", async () => {
    const sidebar = await openSidebar();
    const [id] = sidebar.movable as [string];
    const { version } = sidebar.channel(id);

    const answer = sidebar.holdAnswers();
    const first = await drag(sidebar, id, 5000);
    const second = await drag(sidebar, id, 6000);
    expect(versionsSent(sidebar)).toEqual([version]);

    await act(async () => answer());
    expect(await first.outcome).toBe("sent");
    expect(await second.outcome).toBe("sent");
    expect(versionsSent(sidebar)).toEqual([version, version + 1]);
    expect(sidebar.store.chat.spaces.get(id)).toMatchObject({
      position: 6000,
      version: version + 2,
    });
    await waitFor(() =>
      expect(sidebar.channel(id)).toMatchObject({
        position: 6000,
        version: version + 2,
      }),
    );
  });

  it("counts no new version for a move that changed nothing", async () => {
    const sidebar = await openSidebar();
    const [id] = sidebar.movable as [string];
    const { version, position } = sidebar.channel(id);

    const answer = sidebar.holdAnswers();
    const first = await drag(sidebar, id, position);
    const second = await drag(sidebar, id, 6000);
    await act(async () => answer());

    expect(await first.outcome).toBe("sent");
    expect(await second.outcome).toBe("sent");
    expect(versionsSent(sidebar)).toEqual([version, version]);
  });

  it("refuses both when someone else moved the channel first, and shows their order", async () => {
    const sidebar = await openSidebar();
    const [id] = sidebar.movable as [string];
    const { version } = sidebar.channel(id);
    Object.assign(sidebar.store.chat.spaces.get(id)!, {
      position: 700,
      version: version + 1,
    });

    const answer = sidebar.holdAnswers();
    const first = await drag(sidebar, id, 5000);
    const second = await drag(sidebar, id, 6000);
    await act(async () => answer());

    expect(await first.outcome).toBe("stale");
    expect(await second.outcome).toBe("stale");
    expect(versionsSent(sidebar)).toEqual([version, version]);
    expect(sidebar.store.chat.spaces.get(id)!.position).toBe(700);
    await waitFor(() => expect(sidebar.channel(id).position).toBe(700));
  });

  it("refuses the second when someone else moved the channel between the two", async () => {
    const sidebar = await openSidebar();
    const [id] = sidebar.movable as [string];

    const answer = sidebar.holdAnswers();
    const first = await drag(sidebar, id, 5000);
    const second = await drag(sidebar, id, 6000);
    const space = sidebar.store.chat.spaces.get(id)!;
    await waitFor(() => expect(space.position).toBe(5000));
    Object.assign(space, { position: 700, version: space.version + 1 });
    await act(async () => answer());

    expect(await first.outcome).toBe("sent");
    expect(await second.outcome).toBe("stale");
    expect(sidebar.store.chat.spaces.get(id)!.position).toBe(700);
    await waitFor(() => expect(sidebar.channel(id).position).toBe(700));
  });

  it("still makes the second move when the first failed for another reason", async () => {
    const sidebar = await openSidebar();
    const [id, other] = sidebar.movable as [string, string];
    const { version } = sidebar.channel(id);

    sidebar.refuseNext(500);
    const answer = sidebar.holdAnswers();
    const first = await drag(sidebar, id, 5000);
    const second = await drag(sidebar, id, 6000);
    const elsewhere = await drag(sidebar, other, 7000);
    await act(async () => answer());

    expect(await first.outcome).not.toBe("sent");
    // The later moves are still on the screen, in order.
    expect(sidebar.channel(id).position).toBe(6000);
    expect(sidebar.order().slice(-2)).toEqual([id, other]);
    expect(await second.outcome).toBe("sent");
    expect(await elsewhere.outcome).toBe("sent");
    expect(versionsSent(sidebar)[2]).toBe(version);
    expect(sidebar.store.chat.spaces.get(id)!.position).toBe(6000);
  });

  it("sends the second also when the tab was hidden before the first answer", async () => {
    const sidebar = await openSidebar();
    const [id] = sidebar.movable as [string];

    const answer = sidebar.holdAnswers();
    await drag(sidebar, id, 5000);
    const second = await drag(sidebar, id, 6000);
    await act(async () => showTab("hidden"));
    await act(async () => answer());

    expect(await second.outcome).toBe("sent");
    expect(sidebar.store.chat.spaces.get(id)!.position).toBe(6000);
  });

  it("does not hold up the move of another channel", async () => {
    const sidebar = await openSidebar();
    const [one, two] = sidebar.movable as [string, string];

    const answer = sidebar.holdAnswers();
    const first = await drag(sidebar, one, 5000);
    const second = await drag(sidebar, two, 6000);
    expect(
      sidebar.sent.map((move) => move.body.placements![0]!.channelId),
    ).toEqual([one, two]);

    await act(async () => answer());
    expect(await first.outcome).toBe("sent");
    expect(await second.outcome).toBe("sent");
  });
});

describe("two quick changes to one category (UC-CHT-A02)", () => {
  it("keeps a rename and the move made right after it", async () => {
    const sidebar = await openSidebar();
    const team = [...sidebar.store.chat.groups.values()].find(
      (group) => group.name === "Team",
    )!;
    const { version } = team;

    const answer = sidebar.holdAnswers();
    let outcomes: Promise<string>[] = [];
    await act(async () => {
      outcomes = [sidebar.change(team.id, { name: "Crew" })];
    });
    await waitFor(() => expect(sidebar.category(team.id).name).toBe("Crew"));
    await act(async () => {
      outcomes.push(sidebar.change(team.id, { position: 9000 }));
    });
    expect(versionsSent(sidebar)).toEqual([version]);

    await act(async () => answer());
    expect(await Promise.all(outcomes)).toEqual(["sent", "sent"]);
    expect(versionsSent(sidebar)).toEqual([version, version + 1]);
    expect(sidebar.store.chat.groups.get(team.id)).toMatchObject({
      name: "Crew",
      position: 9000,
    });
  });
});
