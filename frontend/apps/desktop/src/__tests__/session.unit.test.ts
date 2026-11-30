import { describe, expect, it, vi } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import {
  createDesktopSession,
  DESKTOP_CLIENT_HEADER,
  DESKTOP_DEVICE_HEADER,
} from "../session";
import type { InvokeFn } from "../vault";

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status });
const tokens = (n: number) => ({
  accessToken: `access-${n}`,
  refreshToken: `refresh-${n}`,
  user: { id: "u1", email: "a@b.vn", name: "An", avatarUrl: null },
});

/** An in-memory stand-in for the three keychain commands. */
function keychain(initial: string | null = null) {
  let slot = initial;
  const invoke = vi.fn(
    async (command: string, args?: Record<string, unknown>) => {
      if (command === "vault_read") return slot;
      if (command === "vault_write") slot = args?.refreshToken as string;
      if (command === "vault_clear") slot = null;
      return undefined;
    },
  );
  return {
    invoke: invoke as unknown as InvokeFn,
    calls: invoke,
    get: () => slot,
  };
}

const bodyOf = (init: RequestInit) => JSON.parse(String(init.body));

describe("desktop session", () => {
  it("sends the desktop client header and the bearer token, never a cookie or CSRF token", async () => {
    const vault = keychain();
    const fetchImpl = vi.fn().mockResolvedValue(json({ ok: true }));
    const session = createDesktopSession({
      baseUrl: "http://api.test",
      deviceName: "Vinh's MacBook",
      fetchImpl: fetchImpl as unknown as typeof fetch,
      invokeImpl: vault.invoke,
    });
    await session.store.start(tokens(1));
    const client = createNotrelixClient({
      baseUrl: "http://api.test",
      transport: "bearer",
      bearer: session.bearer,
      fetchImpl: fetchImpl as unknown as typeof fetch,
    });

    await client.api.post("/things", { a: 1 });

    const [, init] = fetchImpl.mock.calls[0]!;
    expect(init.credentials).toBe("omit");
    expect(init.headers).toMatchObject({
      Authorization: "Bearer access-1",
      [DESKTOP_CLIENT_HEADER]: "desktop",
      [DESKTOP_DEVICE_HEADER]: "Vinh's MacBook",
    });
    expect(init.headers).not.toHaveProperty("X-CSRF-Token");
    expect(vault.get()).toBe("refresh-1");
  });

  it("omits the device header when no name is given", () => {
    const session = createDesktopSession({
      baseUrl: "http://api.test",
      invokeImpl: keychain().invoke,
    });

    expect(session.bearer.headers).toEqual({
      [DESKTOP_CLIENT_HEADER]: "desktop",
    });
  });

  it("restores a signed-in session from the keychain by rotating the stored token with the body", async () => {
    const vault = keychain("refresh-stored");
    const fetchImpl = vi.fn().mockResolvedValue(json(tokens(2)));
    const session = createDesktopSession({
      baseUrl: "http://api.test",
      fetchImpl: fetchImpl as unknown as typeof fetch,
      invokeImpl: vault.invoke,
    });

    await session.store.restore();

    const [url, init] = fetchImpl.mock.calls[0]!;
    expect(url).toBe("http://api.test/auth/refresh");
    expect(bodyOf(init)).toEqual({ refreshToken: "refresh-stored" });
    expect(init.headers).toMatchObject({ [DESKTOP_CLIENT_HEADER]: "desktop" });
    expect(session.store.getSnapshot().status).toBe("signedIn");
    expect(session.store.getAccessToken()).toBe("access-2");
    expect(vault.get()).toBe("refresh-2");
  });

  it("starts signed out when the keychain is empty", async () => {
    const fetchImpl = vi.fn();
    const session = createDesktopSession({
      baseUrl: "http://api.test",
      fetchImpl: fetchImpl as unknown as typeof fetch,
      invokeImpl: keychain().invoke,
    });

    await session.store.restore();

    expect(session.store.getSnapshot().status).toBe("signedOut");
    expect(fetchImpl).not.toHaveBeenCalled();
  });

  it("wipes the keychain when the server refuses the refresh token", async () => {
    const vault = keychain("refresh-replayed");
    const fetchImpl = vi.fn().mockResolvedValue(json({}, 401));
    const session = createDesktopSession({
      baseUrl: "http://api.test",
      fetchImpl: fetchImpl as unknown as typeof fetch,
      invokeImpl: vault.invoke,
    });

    await session.store.restore();

    expect(session.store.getSnapshot()).toMatchObject({
      status: "signedOut",
      reason: "expired",
    });
    expect(vault.get()).toBeNull();
  });

  it("keeps the session when the server is unreachable", async () => {
    const vault = keychain("refresh-stored");
    const fetchImpl = vi.fn().mockRejectedValue(new TypeError("offline"));
    const session = createDesktopSession({
      baseUrl: "http://api.test",
      fetchImpl: fetchImpl as unknown as typeof fetch,
      invokeImpl: vault.invoke,
    });

    await session.store.restore();

    expect(session.store.getSnapshot().status).toBe("signedIn");
    expect(vault.get()).toBe("refresh-stored");
  });

  it("refreshes once for concurrent 401s and retries with the rotated access token", async () => {
    const vault = keychain();
    const calls: { url: string; init: RequestInit }[] = [];
    const fetchImpl = vi.fn(async (url: string, init: RequestInit) => {
      calls.push({ url, init });
      if (url.endsWith("/auth/refresh")) return json(tokens(2));
      const auth = (init.headers as Record<string, string>).Authorization;
      return auth === "Bearer access-2" ? json({ ok: true }) : json({}, 401);
    });
    const session = createDesktopSession({
      baseUrl: "http://api.test",
      fetchImpl: fetchImpl as unknown as typeof fetch,
      invokeImpl: vault.invoke,
    });
    await session.store.start(tokens(1));
    const client = createNotrelixClient({
      baseUrl: "http://api.test",
      transport: "bearer",
      bearer: session.bearer,
      fetchImpl: fetchImpl as unknown as typeof fetch,
    });

    await Promise.all([client.api.get("/a"), client.api.get("/b")]);

    expect(calls.filter((c) => c.url.endsWith("/auth/refresh"))).toHaveLength(
      1,
    );
    expect(vault.get()).toBe("refresh-2");
  });

  it("signs out locally first, clears the keychain and revokes with the held tokens", async () => {
    const vault = keychain();
    const fetchImpl = vi.fn().mockResolvedValue(json({}));
    const session = createDesktopSession({
      baseUrl: "http://api.test",
      fetchImpl: fetchImpl as unknown as typeof fetch,
      invokeImpl: vault.invoke,
    });
    await session.store.start(tokens(1));

    await session.store.signOut();

    expect(session.store.getSnapshot().status).toBe("signedOut");
    expect(vault.get()).toBeNull();
    const [url, init] = fetchImpl.mock.calls[0]!;
    expect(url).toBe("http://api.test/auth/logout");
    expect(init.headers).toMatchObject({
      Authorization: "Bearer access-1",
      [DESKTOP_CLIENT_HEADER]: "desktop",
    });
    expect(bodyOf(init)).toEqual({ refreshToken: "refresh-1" });
  });
});
