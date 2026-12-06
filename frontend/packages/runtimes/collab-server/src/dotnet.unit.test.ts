import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { createDotnetClient } from "./dotnet";
import { StubDotnet } from "./testing/stub-dotnet";

let stub: StubDotnet;
beforeEach(async () => {
  stub = new StubDotnet();
  await stub.start();
});
afterEach(() => stub.stop());
const client = (over: Partial<Parameters<typeof createDotnetClient>[0]> = {}) =>
  createDotnetClient({
    baseUrl: stub.url,
    serviceToken: stub.token,
    timeoutMs: 300,
    ...over,
  });

describe("authorize fails closed", () => {
  it("returns the authorization on 200 and sends the bearer token", async () => {
    stub.page("p1");
    const t = stub.ticket({ pageId: "p1", userId: "u1" });
    const auth = await client().authorize(t);
    expect(auth?.userId).toBe("u1");
    expect(stub.calls[0]?.headers.authorization).toBe(`Bearer ${stub.token}`);
  });
  it("null on a non-200", async () => {
    expect(await client().authorize("unknown")).toBeNull();
  });
  it("null when the service token is wrong (401)", async () => {
    expect(await client({ serviceToken: "bad" }).authorize("x")).toBeNull();
  });
  it("null on timeout", async () => {
    stub.authorizeDelayMs = 1000;
    stub.page("p1");
    expect(
      await client().authorize(stub.ticket({ pageId: "p1", userId: "u1" })),
    ).toBeNull();
  });
  it("null on a network error", async () => {
    expect(
      await createDotnetClient({
        baseUrl: "http://127.0.0.1:1",
        serviceToken: "x",
        timeoutMs: 300,
      }).authorize("x"),
    ).toBeNull();
  });
  it("null on a malformed body", async () => {
    const api = createDotnetClient({
      baseUrl: stub.url,
      serviceToken: stub.token,
      fetch: async () => new Response("not json", { status: 200 }),
    });
    expect(await api.authorize("x")).toBeNull();
  });
});

describe("contract calls", () => {
  it("sends X-Collab-User and X-Collab-Actors and decodes frames", async () => {
    stub.page("p1");
    const api = client();
    const { seq } = await api.postUpdates(
      "p1",
      1,
      new Uint8Array([1, 2, 3]),
      "u2",
      ["u1", "u2"],
    );
    expect(seq).toBe(1);
    const post = stub.callsTo("POST", "/updates")[0]!;
    expect(post.headers["x-collab-user"]).toBe("u2");
    expect(post.headers["x-collab-actors"]).toBe("u1,u2");
    const got = await api.getUpdates("p1", 1, 0, "u2");
    expect(got.lastSeq).toBe(1);
    expect(got.frames.map((f) => [...f])).toEqual([[1, 2, 3]]);
  });
  it("surfaces 409 as an error with status", async () => {
    stub.page("p1");
    await expect(
      client().postUpdates("p1", 99, new Uint8Array([1]), "u1", ["u1"]),
    ).rejects.toMatchObject({ status: 409 });
  });
});
