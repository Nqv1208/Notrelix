import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { defaultConfig } from "../config/mock-config";
import { INVOICE_DOC_ID } from "../state/mock-docs-invoice";
import { MockStore } from "../state/mock-store";
import { createMockFetch } from "../transport/create-mock-fetch";

const PERMISSIONS = (id: string) =>
  `/resources/documents.page/${id}/permissions`;

function setup() {
  const store = new MockStore({ ...defaultConfig });
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  });
  const grant = (body: Record<string, unknown>) =>
    client.api.post<unknown>(PERMISSIONS(INVOICE_DOC_ID), body, {
      headers: { "Idempotency-Key": crypto.randomUUID() },
    });
  const list = () =>
    client.api.get<
      { id: string; subjectType: string; subjectId: string; level: string }[]
    >(PERMISSIONS(INVOICE_DOC_ID));
  return { store, grant, list };
}

describe("Page grants in the mock world (Governance.ResourcePermissions.Grant)", () => {
  it("keeps the grant at the level the body names and lists it", async () => {
    const { grant, list } = setup();
    await grant({
      subjectType: "User",
      subjectId: "user-new",
      level: "Commenter",
    });
    expect(await list()).toContainEqual(
      expect.objectContaining({ subjectId: "user-new", level: "Commenter" }),
    );
  });

  it("changes the level of a second grant to the same person instead of adding a row", async () => {
    const { grant, list } = setup();
    await grant({
      subjectType: "User",
      subjectId: "user-new",
      level: "Viewer",
    });
    await grant({
      subjectType: "User",
      subjectId: "user-new",
      level: "Editor",
    });
    const rows = (await list()).filter((row) => row.subjectId === "user-new");
    expect(rows).toEqual([expect.objectContaining({ level: "Editor" })]);
  });

  it("refuses an unknown level and a subject that is not a person", async () => {
    const { grant } = setup();
    await expect(
      grant({ subjectType: "User", subjectId: "user-new", level: "Owner" }),
    ).rejects.toMatchObject({ status: 422 });
    await expect(
      grant({ subjectType: "Team", subjectId: "team-1", level: "Viewer" }),
    ).rejects.toMatchObject({ status: 422 });
  });

  it("answers the same on every run (no clock or random in the grant)", async () => {
    const a = setup();
    const b = setup();
    const body = {
      subjectType: "User",
      subjectId: "user-new",
      level: "Viewer",
    };
    await a.grant(body);
    await b.grant(body);
    expect(await a.list()).toEqual(await b.list());
  });
});
