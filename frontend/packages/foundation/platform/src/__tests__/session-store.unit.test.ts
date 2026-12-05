import { describe, expect, it, vi } from "vitest";
import { AppError } from "@notrelix/kernel";
import {
  createMemoryVault,
  createSessionStore,
  type RefreshExecutor,
  type SessionTokens,
} from "../session/session-store";

const tokens = (n: number): SessionTokens => ({
  accessToken: `access-${n}`,
  refreshToken: `refresh-${n}`,
  user: { id: "u1", email: "a@b.vn", name: "An", avatarUrl: null },
});
const refused = () =>
  new AppError({ kind: "auth", status: 401, message: "no" });
const offline = () => new AppError({ kind: "network", message: "offline" });

function setup(
  options: {
    stored?: string | null;
    first?: boolean;
    refresh?: RefreshExecutor;
  } = {},
) {
  const vault = createMemoryVault();
  const written: string[] = [];
  const write = vault.write;
  vault.write = async (t) => {
    written.push(t);
    await write(t);
  };
  if (options.stored) void write(options.stored);
  let launchedMarked = false;
  const refresh = vi.fn<RefreshExecutor>(
    options.refresh ?? (async () => tokens(2)),
  );
  const revoke = vi.fn(async () => {});
  const store = createSessionStore({
    vault,
    firstLaunch: {
      isFirstLaunch: async () => options.first ?? false,
      markLaunched: async () => {
        launchedMarked = true;
      },
    },
    refresh,
    revoke,
  });
  return {
    store,
    vault,
    refresh,
    revoke,
    written,
    launched: () => launchedMarked,
  };
}

describe("session store: launch", () => {
  it("starts restoring, then signed out when the vault is empty", async () => {
    const { store, refresh } = setup();
    expect(store.getSnapshot().status).toBe("restoring");
    await store.restore();
    expect(store.getSnapshot()).toMatchObject({
      status: "signedOut",
      reason: null,
    });
    expect(refresh).not.toHaveBeenCalled();
  });

  it("restores a stored session by rotating its refresh token", async () => {
    const { store, refresh, vault } = setup({ stored: "refresh-1" });
    await store.restore();
    expect(refresh).toHaveBeenCalledWith("refresh-1");
    expect(store.getSnapshot()).toMatchObject({ status: "signedIn" });
    expect(store.getSnapshot().user?.id).toBe("u1");
    expect(store.getAccessToken()).toBe("access-2");
    expect(await vault.read()).toBe("refresh-2");
  });

  it("wipes a Keychain left by a previous install before reading it", async () => {
    const { store, refresh, vault, launched } = setup({
      stored: "left-by-old-install",
      first: true,
    });
    await store.restore();
    expect(refresh).not.toHaveBeenCalled();
    expect(await vault.read()).toBeNull();
    expect(store.getSnapshot().status).toBe("signedOut");
    expect(launched()).toBe(true);
  });

  it("signs out with an expiry notice when the server refuses the stored token", async () => {
    const { store, vault } = setup({
      stored: "refresh-1",
      refresh: async () => {
        throw refused();
      },
    });
    await store.restore();
    expect(store.getSnapshot()).toMatchObject({
      status: "signedOut",
      reason: "expired",
    });
    expect(await vault.read()).toBeNull();
  });

  it("keeps the session when the server cannot be reached at launch", async () => {
    const { store, vault } = setup({
      stored: "refresh-1",
      refresh: async () => {
        throw offline();
      },
    });
    await store.restore();
    expect(store.getSnapshot().status).toBe("signedIn");
    expect(await vault.read()).toBe("refresh-1");
  });
});

describe("session store: refresh", () => {
  it("runs one network refresh for concurrent callers", async () => {
    const { store, refresh } = setup({ stored: "refresh-1" });
    await store.restore();
    refresh.mockClear();
    await Promise.all([store.refresh(), store.refresh(), store.refresh()]);
    expect(refresh).toHaveBeenCalledTimes(1);
  });

  it("stores the rotated refresh token before the access token is used", async () => {
    const { store, written } = setup({ stored: "refresh-1" });
    await store.restore();
    expect(written).toContain("refresh-2");
  });

  it("a refresh token reused or expired signs the person out and wipes the vault", async () => {
    let call = 0;
    const { store, vault } = setup({
      stored: "refresh-1",
      refresh: async () => {
        if (++call === 1) return tokens(2);
        throw refused();
      },
    });
    await store.restore();
    await expect(store.refresh()).rejects.toMatchObject({ kind: "auth" });
    expect(store.getSnapshot()).toMatchObject({
      status: "signedOut",
      reason: "expired",
    });
    expect(store.getAccessToken()).toBeNull();
    expect(await vault.read()).toBeNull();
  });

  it("an unreachable server leaves the session as it is", async () => {
    let fail = false;
    const { store } = setup({
      stored: "refresh-1",
      refresh: async () => {
        if (fail) throw offline();
        return tokens(2);
      },
    });
    await store.restore();
    fail = true;
    await expect(store.refresh()).rejects.toMatchObject({ kind: "network" });
    expect(store.getSnapshot().status).toBe("signedIn");
    expect(store.getAccessToken()).toBe("access-2");
  });

  it("a refresh answer that lands after sign-out does not bring the session back", async () => {
    let release!: () => void;
    let started!: () => void;
    const gate = new Promise<void>((r) => (release = r));
    const inFlight = new Promise<void>((r) => (started = r));
    const { store, vault } = setup({
      stored: "refresh-1",
      refresh: async () => {
        started();
        await gate;
        return tokens(9);
      },
    });
    const restoring = store.restore();
    await inFlight;
    await store.signOut();
    release();
    await restoring.catch(() => {});
    expect(store.getAccessToken()).toBeNull();
    expect(await vault.read()).toBeNull();
  });
});

describe("session store: sign-in and sign-out", () => {
  it("start keeps the tokens, opens the session and changes the generation", async () => {
    const { store, vault } = setup();
    await store.restore();
    const before = store.getSnapshot().generation;
    await store.start(tokens(1));
    expect(store.getSnapshot().status).toBe("signedIn");
    expect(store.getSnapshot().generation).not.toBe(before);
    expect(store.getAccessToken()).toBe("access-1");
    expect(await vault.read()).toBe("refresh-1");
  });

  it("sign-out clears memory and vault first, then tells the server", async () => {
    const { store, vault, revoke } = setup();
    await store.start(tokens(1));
    await store.signOut();
    expect(store.getSnapshot()).toMatchObject({
      status: "signedOut",
      reason: "signed-out",
    });
    expect(store.getAccessToken()).toBeNull();
    expect(await vault.read()).toBeNull();
    expect(revoke).toHaveBeenCalledWith({
      accessToken: "access-1",
      refreshToken: "refresh-1",
    });
  });

  it("sign-out still signs out when the server cannot be told", async () => {
    const vault = createMemoryVault();
    const store = createSessionStore({
      vault,
      firstLaunch: {
        isFirstLaunch: async () => false,
        markLaunched: async () => {},
      },
      refresh: async () => tokens(2),
      revoke: async () => {
        throw offline();
      },
    });
    await store.start(tokens(1));
    await expect(store.signOut()).resolves.toBeUndefined();
    expect(store.getSnapshot().status).toBe("signedOut");
  });

  it("notifies subscribers and offers the client its token source", async () => {
    const { store } = setup();
    const listener = vi.fn();
    const off = store.subscribe(listener);
    await store.start(tokens(1));
    expect(listener).toHaveBeenCalled();
    const bearer = store.bearerTransport({ "X-Notrelix-Client": "mobile" });
    expect(bearer.getAccessToken()).toBe("access-1");
    expect(bearer.headers).toEqual({ "X-Notrelix-Client": "mobile" });
    off();
  });
});
