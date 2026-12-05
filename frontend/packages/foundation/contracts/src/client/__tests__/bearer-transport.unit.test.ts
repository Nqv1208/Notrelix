import { describe, it, expect, vi } from "vitest";
import { AppError } from "@notrelix/kernel";
import {
  createNotrelixClient,
  type BearerTransport,
  type SessionExpiredEvent,
} from "../api-client";

const ok = (body: unknown = { ok: true }) =>
  new Response(JSON.stringify(body), { status: 200 });
const unauthorized = () => new Response("{}", { status: 401 });

function tokenSource(initial: string | null = "access-1") {
  let access = initial;
  const refresh = vi.fn(async () => {
    await Promise.resolve();
    access = "access-2";
  });
  const bearer: BearerTransport = {
    getAccessToken: () => access,
    refresh,
    headers: { "X-Notrelix-Client": "mobile" },
  };
  return { bearer, refresh, set: (v: string | null) => (access = v) };
}

describe("bearer transport", () => {
  it("sends the access token and the client header, no CSRF and no cookie", async () => {
    const { bearer } = tokenSource();
    const fetchImpl = vi.fn().mockResolvedValue(ok());
    const client = createNotrelixClient({
      baseUrl: "http://api.test",
      transport: "bearer",
      bearer,
      fetchImpl: fetchImpl as unknown as typeof fetch,
    });

    await client.api.post("/things", { a: 1 });

    expect(fetchImpl).toHaveBeenCalledTimes(1);
    const [url, init] = fetchImpl.mock.calls[0]!;
    expect(url).toBe("http://api.test/things");
    expect(init.credentials).toBe("omit");
    expect(init.headers).toMatchObject({
      Authorization: "Bearer access-1",
      "X-Notrelix-Client": "mobile",
    });
    expect(init.headers).not.toHaveProperty("X-CSRF-Token");
  });

  it("sends no Authorization header before sign-in", async () => {
    const { bearer } = tokenSource(null);
    const fetchImpl = vi.fn().mockResolvedValue(ok());
    const client = createNotrelixClient({
      baseUrl: "http://api.test",
      transport: "bearer",
      bearer,
      fetchImpl: fetchImpl as unknown as typeof fetch,
    });

    await client.api.post("/auth/login", {});

    expect(fetchImpl.mock.calls[0]![1].headers).not.toHaveProperty(
      "Authorization",
    );
  });

  it("runs one refresh for concurrent 401s and retries each with the new token", async () => {
    const { bearer, refresh } = tokenSource();
    const seen: string[] = [];
    const fetchImpl = vi.fn(async (_url: string, init: RequestInit) => {
      const auth = (init.headers as Record<string, string>).Authorization!;
      seen.push(auth);
      return auth === "Bearer access-2" ? ok() : unauthorized();
    });
    const client = createNotrelixClient({
      baseUrl: "http://api.test",
      transport: "bearer",
      bearer,
      fetchImpl: fetchImpl as unknown as typeof fetch,
    });

    await Promise.all([
      client.api.get("/a"),
      client.api.get("/b"),
      client.api.get("/c"),
    ]);

    expect(refresh).toHaveBeenCalledTimes(1);
    expect(seen.filter((a) => a === "Bearer access-2")).toHaveLength(3);
  });

  it("reports session-expired once when the refresh token is refused", async () => {
    const refresh = vi.fn(async () => {
      throw new AppError({ kind: "auth", status: 401, message: "no" });
    });
    const events: SessionExpiredEvent[] = [];
    const client = createNotrelixClient({
      baseUrl: "http://api.test",
      transport: "bearer",
      bearer: { getAccessToken: () => "old", refresh },
      onSessionExpired: (e) => events.push(e),
      fetchImpl: vi.fn().mockResolvedValue(unauthorized()) as never,
    });

    await expect(
      Promise.all([client.api.get("/a"), client.api.get("/b")]),
    ).rejects.toMatchObject({ kind: "auth" });

    expect(refresh).toHaveBeenCalledTimes(1);
    expect(events).toHaveLength(1);
    expect(events[0]!.reason).toBe("refresh-rejected");
  });

  it("keeps the session when the refresh could not reach the server", async () => {
    const refresh = vi.fn(async () => {
      throw new AppError({ kind: "network", message: "offline" });
    });
    const onSessionExpired = vi.fn();
    const client = createNotrelixClient({
      baseUrl: "http://api.test",
      transport: "bearer",
      bearer: { getAccessToken: () => "old", refresh },
      onSessionExpired,
      fetchImpl: vi.fn().mockResolvedValue(unauthorized()) as never,
    });

    await expect(client.api.get("/a")).rejects.toMatchObject({
      kind: "network",
    });
    expect(onSessionExpired).not.toHaveBeenCalled();
  });

  it("does not refresh on a 401 from sign-in itself", async () => {
    const { bearer, refresh } = tokenSource(null);
    const client = createNotrelixClient({
      baseUrl: "http://api.test",
      transport: "bearer",
      bearer,
      fetchImpl: vi.fn().mockResolvedValue(unauthorized()) as never,
    });

    await expect(client.api.post("/auth/login", {})).rejects.toBeDefined();
    expect(refresh).not.toHaveBeenCalled();
  });

  it("refuses to start without a token source", () => {
    expect(() =>
      createNotrelixClient({ baseUrl: "http://api.test", transport: "bearer" }),
    ).toThrow(/bearer/);
  });

  it("keeps the cookie transport as the default", async () => {
    const fetchImpl = vi.fn().mockResolvedValue(ok());
    const client = createNotrelixClient({
      baseUrl: "http://api.test",
      fetchImpl: fetchImpl as unknown as typeof fetch,
    });
    await client.api.get("/x");
    expect(fetchImpl.mock.calls[0]![1].credentials).toBe("include");
    expect(fetchImpl.mock.calls[0]![1].headers).not.toHaveProperty(
      "Authorization",
    );
  });
});
