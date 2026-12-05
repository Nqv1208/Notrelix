import { describe, expect, it, vi } from "vitest";
import {
  createRefreshExecutor,
  createRevokeExecutor,
  toSessionTokens,
} from "../session/session-store";
import {
  bindAppLifecycle,
  bindRealtimeToSession,
} from "../session/app-lifecycle";
import {
  createMemoryVault,
  createSessionStore,
} from "../session/session-store";
import { focusManager, onlineManager } from "@tanstack/react-query";
import type { RealtimeTransport } from "@notrelix/realtime";

const headers = { "X-Notrelix-Client": "mobile" };
const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status });

describe("refresh executor", () => {
  it("posts the refresh token in the body with the mobile header and no cookie", async () => {
    const fetchImpl = vi.fn().mockResolvedValue(
      json({
        accessToken: "a2",
        refreshToken: "r2",
        user: { id: "u1", email: "x@y.vn", name: "X" },
      }),
    );
    const refresh = createRefreshExecutor({
      baseUrl: "http://api.test",
      headers,
      fetchImpl,
    });
    const tokens = await refresh("r1");
    const [url, init] = fetchImpl.mock.calls[0]!;
    expect(url).toBe("http://api.test/auth/refresh");
    expect(init.credentials).toBe("omit");
    expect(init.headers).toMatchObject(headers);
    expect(JSON.parse(init.body)).toEqual({ refreshToken: "r1" });
    expect(tokens).toMatchObject({ accessToken: "a2", refreshToken: "r2" });
  });

  it("only a 401 is an auth failure", async () => {
    const run = (status: number) =>
      createRefreshExecutor({
        baseUrl: "http://api.test",
        headers,
        fetchImpl: vi.fn().mockResolvedValue(json({}, status)),
      })("r1");
    await expect(run(401)).rejects.toMatchObject({ kind: "auth" });
    await expect(run(429)).rejects.toMatchObject({ kind: "server" });
    await expect(run(503)).rejects.toMatchObject({ kind: "server" });
  });

  it("a dropped connection is a network failure, not an expiry", async () => {
    const refresh = createRefreshExecutor({
      baseUrl: "http://api.test",
      headers,
      fetchImpl: vi
        .fn()
        .mockRejectedValue(new TypeError("Network request failed")),
    });
    await expect(refresh("r1")).rejects.toMatchObject({ kind: "network" });
  });

  it("an answer without both tokens is refused rather than half-adopted", async () => {
    const refresh = createRefreshExecutor({
      baseUrl: "http://api.test",
      headers,
      fetchImpl: vi.fn().mockResolvedValue(json({ accessToken: "a" })),
    });
    await expect(refresh("r1")).rejects.toMatchObject({ kind: "server" });
    expect(toSessionTokens({ accessToken: "a" })).toBeNull();
  });
});

describe("revoke executor", () => {
  it("sends the bearer and the refresh token to log out", async () => {
    const fetchImpl = vi
      .fn()
      .mockResolvedValue(new Response(null, { status: 204 }));
    await createRevokeExecutor({
      baseUrl: "http://api.test",
      headers,
      fetchImpl,
    })({
      accessToken: "a1",
      refreshToken: "r1",
    });
    const [url, init] = fetchImpl.mock.calls[0]!;
    expect(url).toBe("http://api.test/auth/logout");
    expect(init.headers).toMatchObject({
      Authorization: "Bearer a1",
      ...headers,
    });
    expect(JSON.parse(init.body)).toEqual({ refreshToken: "r1" });
  });
});

describe("app lifecycle", () => {
  it("foreground drives the focus manager and the network drives the online manager", () => {
    let appChange!: (state: string) => void;
    let net!: (s: {
      isConnected: boolean | null;
      isInternetReachable: boolean | null;
    }) => void;
    const remove = vi.fn();
    const stopNet = vi.fn();
    const detach = bindAppLifecycle({
      appState: {
        addEventListener: (_t, l) => {
          appChange = l;
          return { remove };
        },
      },
      netInfo: {
        addEventListener: (l) => {
          net = l;
          return stopNet;
        },
      },
    });
    appChange("background");
    expect(focusManager.isFocused()).toBe(false);
    appChange("active");
    expect(focusManager.isFocused()).toBe(true);
    net({ isConnected: false, isInternetReachable: false });
    expect(onlineManager.isOnline()).toBe(false);
    net({ isConnected: true, isInternetReachable: null });
    expect(onlineManager.isOnline()).toBe(true);
    detach();
    expect(remove).toHaveBeenCalled();
    expect(stopNet).toHaveBeenCalled();
  });
});

describe("realtime follows the session", () => {
  it("connects per sign-in generation and disconnects at sign-out", async () => {
    const store = createSessionStore({
      vault: createMemoryVault(),
      firstLaunch: {
        isFirstLaunch: async () => false,
        markLaunched: async () => {},
      },
      refresh: async () => ({ accessToken: "a", refreshToken: "r" }),
    });
    const realtime = {
      connect: vi.fn(async (_context: { sessionGeneration: string }) => {}),
      disconnect: vi.fn(),
    };
    const detach = bindRealtimeToSession(
      store,
      realtime as unknown as RealtimeTransport,
    );
    expect(realtime.connect).not.toHaveBeenCalled();

    await store.start({ accessToken: "a1", refreshToken: "r1" });
    expect(realtime.connect).toHaveBeenCalledTimes(1);
    const first = realtime.connect.mock.calls[0]![0];

    await store.start({ accessToken: "a2", refreshToken: "r2" });
    const second = realtime.connect.mock.calls[1]![0];
    expect(second.sessionGeneration).not.toBe(first.sessionGeneration);

    await store.signOut();
    expect(realtime.disconnect).toHaveBeenCalledWith("signed-out");
    detach();
  });
});
