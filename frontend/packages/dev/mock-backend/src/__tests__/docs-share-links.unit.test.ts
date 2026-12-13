import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { defaultConfig } from "../config/mock-config";
import { INVOICE_DOC_ID } from "../state/mock-docs-invoice";
import { MockStore } from "../state/mock-store";
import { createMockFetch } from "../transport/create-mock-fetch";

const LINKS = (id: string) => `/resources/documents.page/${id}/share-links`;
const DAY = 86_400_000;

function setup() {
  const store = new MockStore({ ...defaultConfig });
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  });
  const workspaceId = store.getPage(INVOICE_DOC_ID)!.workspaceId;
  store.getWorkspaceSettings(workspaceId).allowPublicSharing = true;
  const inDays = (days: number) =>
    new Date(store.getClock().now().getTime() + days * DAY).toISOString();
  const create = (body: Record<string, unknown>) =>
    client.api.post<{
      shareLink: { id: string; accessMode: string; isEnabled: boolean };
      rawToken: string;
    }>(LINKS(INVOICE_DOC_ID), body, {
      headers: { "Idempotency-Key": crypto.randomUUID() },
    });
  const list = () =>
    client.api.get<
      { id: string; accessMode: string; expiresAt: string; createdAt: string }[]
    >(LINKS(INVOICE_DOC_ID));
  return { store, client, workspaceId, inDays, create, list };
}

describe("Page share links in the mock world (Governance.ShareLinks.*)", () => {
  it("lists nothing at first, then a made link with its expiry and never its token", async () => {
    const { inDays, create, list } = setup();
    expect(await list()).toEqual([]);
    const expiresAt = inDays(7);
    const made = await create({
      level: "Viewer",
      accessMode: "Public",
      expiresAt,
    });
    expect(made.rawToken).not.toBe("");
    const [row] = await list();
    expect(row).toMatchObject({ id: made.shareLink.id, accessMode: "Public" });
    expect(JSON.stringify(await list())).not.toContain(made.rawToken);
    expect(row!.expiresAt).toBe(expiresAt);
  });

  it("lists every open link", async () => {
    const { inDays, create, list } = setup();
    const first = await create({ accessMode: "Public", expiresAt: inDays(7) });
    const second = await create({
      accessMode: "Public",
      expiresAt: inDays(30),
    });
    const ids = (await list()).map((link) => link.id);
    expect(new Set(ids)).toEqual(
      new Set([first.shareLink.id, second.shareLink.id]),
    );
  });

  it("refuses a link without an expiry or with one in the past, and a link while the workspace switch is off", async () => {
    const { store, workspaceId, create, list } = setup();
    await expect(create({ accessMode: "Public" })).rejects.toMatchObject({
      status: 422,
    });
    await expect(
      create({
        accessMode: "Public",
        expiresAt: new Date(
          store.getClock().now().getTime() - DAY,
        ).toISOString(),
      }),
    ).rejects.toMatchObject({ status: 422 });
    store.getWorkspaceSettings(workspaceId).allowPublicSharing = false;
    await expect(
      create({
        accessMode: "Public",
        expiresAt: new Date(
          store.getClock().now().getTime() + DAY,
        ).toISOString(),
      }),
    ).rejects.toMatchObject({ status: 422 });
    expect(await list()).toEqual([]);
  });

  it("turns a link off at once, treats a repeat as a no-op and answers another page's link as unknown", async () => {
    const { client, inDays, create, list } = setup();
    const made = await create({ accessMode: "Public", expiresAt: inDays(7) });
    const url = `${LINKS(INVOICE_DOC_ID)}/${made.shareLink.id}`;
    await client.api.delete(url);
    expect(await list()).toEqual([]);
    await client.api.delete(url);
    await expect(
      client.api.delete(`${LINKS("no-such-page")}/${made.shareLink.id}`),
    ).rejects.toMatchObject({ status: 404 });
    await expect(
      client.api.delete(`${LINKS(INVOICE_DOC_ID)}/unknown-link`),
    ).rejects.toMatchObject({ status: 404 });
  });

  it("rotates an open link: a new token, the same link and expiry, and refuses what the server refuses", async () => {
    const { client, inDays, create, list } = setup();
    const expiresAt = inDays(7);
    const made = await create({ accessMode: "Public", expiresAt });
    const url = `${LINKS(INVOICE_DOC_ID)}/${made.shareLink.id}/rotate`;
    const rotated = await client.api.post<{
      shareLink: { id: string; expiresAt: string };
      rawToken: string;
    }>(url, {}, { headers: { "Idempotency-Key": crypto.randomUUID() } });
    expect(rotated.rawToken).not.toBe(made.rawToken);
    expect(rotated.shareLink).toMatchObject({
      id: made.shareLink.id,
      expiresAt,
    });
    expect(await list()).toHaveLength(1);
    const again = await client.api.post<{ rawToken: string }>(
      url,
      {},
      { headers: { "Idempotency-Key": crypto.randomUUID() } },
    );
    expect(again.rawToken).not.toBe(rotated.rawToken);

    await expect(
      client.api.post(
        `${LINKS("no-such-page")}/${made.shareLink.id}/rotate`,
        {},
        { headers: { "Idempotency-Key": crypto.randomUUID() } },
      ),
    ).rejects.toMatchObject({ status: 404 });
    await client.api.delete(`${LINKS(INVOICE_DOC_ID)}/${made.shareLink.id}`);
    await expect(
      client.api.post(
        url,
        {},
        { headers: { "Idempotency-Key": crypto.randomUUID() } },
      ),
    ).rejects.toMatchObject({ status: 404 });
  });

  it("refuses an expiry beyond 90 days and accepts exactly 90", async () => {
    const { inDays, create, list } = setup();
    await expect(
      create({ accessMode: "Public", expiresAt: inDays(91) }),
    ).rejects.toMatchObject({ status: 422 });
    await create({ accessMode: "Public", expiresAt: inDays(90) });
    expect(await list()).toHaveLength(1);
  });

  it("serves only pages: another kind is not found", async () => {
    const { client } = setup();
    await expect(
      client.api.get(`/resources/work-management.board/x/share-links`),
    ).rejects.toMatchObject({ status: 404 });
  });
});
