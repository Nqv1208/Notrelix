import { act, renderHook } from "@notrelix/testing";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import * as Y from "yjs";
import type { BlockDraft } from "@notrelix/docs-core";
import { useCollabSession } from "../use-collab-session";

interface FakeConfig {
  document: Y.Doc;
  token: () => Promise<string>;
  onSynced: () => void;
  onAuthenticationFailed: () => void;
}

const { FakeProvider } = vi.hoisted(() => {
  class FakeProvider {
    static all: FakeProvider[] = [];
    destroyed = false;
    reconnects = 0;
    unsyncedChanges = 0;
    isSynced = false;
    awareness = null;
    private acks: ((e: { number: number }) => void)[] = [];
    constructor(readonly config: FakeConfig) {
      FakeProvider.all.push(this);
    }
    on(name: string, listener: (e: { number: number }) => void) {
      if (name === "unsyncedChanges") this.acks.push(listener);
    }
    count(number: number) {
      this.unsyncedChanges = number;
      for (const listener of this.acks) listener({ number });
    }
    /** What the real provider does on every open. */
    async connectOnce() {
      try {
        const token = await this.config.token();
        this.isSynced = true;
        this.config.onSynced();
        return token;
      } catch {
        this.config.onAuthenticationFailed();
        return null;
      }
    }
    disconnect() {}
    async connect() {
      this.reconnects += 1;
    }
    destroy() {
      this.destroyed = true;
    }
  }
  return { FakeProvider };
});
vi.mock("@hocuspocus/provider", () => ({ HocuspocusProvider: FakeProvider }));

const ticket = (epoch: number) => ({
  ticket: `t${epoch}`,
  webSocketUrl: "ws://collab",
  mode: "edit" as const,
  epoch,
});

function type(doc: Y.Doc, id: string, words: string) {
  const node = new Y.XmlElement("paragraph");
  node.setAttribute("blockId", id);
  node.insert(0, [new Y.XmlText(words)]);
  doc.getXmlFragment("blocks").push([node]);
}

const settle = (ms = 0) => act(() => vi.advanceTimersByTimeAsync(ms));

function open(answer: () => Promise<ReturnType<typeof ticket>>) {
  const onEnded = vi.fn<(unsent: readonly BlockDraft[]) => void>();
  const api = { enable: vi.fn(async () => undefined), ticket: vi.fn(answer) };
  const view = renderHook(() =>
    useCollabSession({
      api,
      pageId: "p",
      ready: true,
      canEdit: true,
      isLive: true,
      onEnded,
    }),
  );
  return { ...view, api, onEnded };
}

beforeEach(() => {
  vi.useFakeTimers();
  FakeProvider.all = [];
});
afterEach(() => vi.useRealTimers());

describe("a live session that reconnects", () => {
  it("never syncs its copy into a new generation, and hands back only what was not sent", async () => {
    let epoch = 1;
    const { result, onEnded } = open(async () => ticket(epoch));
    await settle();
    const old = FakeProvider.all[0]!;
    await act(() => old.connectOnce());
    expect(result.current.status).toBe("live");

    type(old.config.document, "sent", "stored");
    old.count(0);
    type(old.config.document, "unsent", "typed offline");
    old.count(1);
    epoch = 2; // somebody restored a version

    expect(await act(() => old.connectOnce())).toBeNull();
    expect(old.destroyed).toBe(true);
    expect(onEnded).toHaveBeenCalledTimes(1);
    expect(onEnded.mock.calls[0]![0].map((draft) => draft.id)).toEqual([
      "unsent",
    ]);

    await settle(1_000);
    const next = FakeProvider.all[1]!;
    expect(next.config.document).not.toBe(old.config.document);
    expect(await act(() => next.connectOnce())).toBe("t2");
    expect(result.current.status).toBe("live");
  });

  it("keeps the session through an outage of the ticket service", async () => {
    let down = false;
    const { onEnded } = open(async () => {
      if (down) throw Object.assign(new Error("down"), { status: 503 });
      return ticket(1);
    });
    await settle();
    const provider = FakeProvider.all[0]!;
    await act(() => provider.connectOnce());
    down = true;
    await act(() => provider.connectOnce());
    await settle(1_000);

    expect(provider.destroyed).toBe(false);
    expect(provider.reconnects).toBe(1);
    expect(onEnded).not.toHaveBeenCalled();
  });

  it("asks again, more and more slowly, while a live page cannot be joined", async () => {
    const { result, api } = open(async () => {
      throw Object.assign(new Error("down"), { status: 503 });
    });
    await settle();
    expect(result.current.status).toBe("unavailable");
    for (let second = 0; second < 60; second++) await settle(1_000);
    expect(api.ticket.mock.calls.length).toBeGreaterThan(4);
    expect(api.ticket.mock.calls.length).toBeLessThan(10);
    expect(result.current.status).toBe("unavailable");
  });
});
