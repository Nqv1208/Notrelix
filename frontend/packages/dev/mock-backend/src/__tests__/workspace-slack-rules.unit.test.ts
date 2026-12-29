import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { createWorkspaceAutomationsApi } from "../../../../product/work-management/state/src/api/workspace-automations.api";
import { automationWriteFailure } from "../../../../product/work-management/state/src/queries/use-workspace-automations";
import { defaultConfig, type MockPersona } from "../config/mock-config";
import { MockStore } from "../state/mock-store";
import { mockIds } from "../state/mock-ids";
import { createMockFetch } from "../transport/create-mock-fetch";

const workspaceId = mockIds.workspaces.primary;

function setup(persona: MockPersona = "owner") {
  const store = new MockStore({ ...defaultConfig, persona });
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  });
  return { store, api: createWorkspaceAutomationsApi(client) };
}

const rule = (connectionId: string, over: Record<string, string> = {}) => ({
  name: "Tell the team",
  trigger: "ItemCreated" as const,
  connectionId,
  channel: "#general",
  text: "A new item arrived",
  ...over,
});

/** The rules this test could have saved: the mock starts with rules of its own. */
const slackRules = async (
  api: ReturnType<typeof createWorkspaceAutomationsApi>,
) =>
  (await api.listAll(workspaceId)).filter((r) =>
    r.actionTypes.includes("SlackMessage"),
  );

const area = (error: unknown) => {
  const result = automationWriteFailure(error);
  return result.ok ? null : (result as { invalidArea?: string }).invalidArea;
};

describe("Slack rules in the mock world, refused as the producer refuses them", () => {
  it("offers only the active Slack connections by name and never a token", async () => {
    const { store, api } = setup();
    const live = store.integrations.add(
      "slack",
      "u-1",
      "2026-12-01T00:00:00Z",
      null,
    );
    const paused = store.integrations.add(
      "slack",
      "u-1",
      "2026-12-01T00:00:00Z",
      null,
    );
    paused.status = "paused";
    store.integrations.add(
      "webhook",
      "u-1",
      "2026-12-01T00:00:00Z",
      "https://example.test/h",
    );
    const offered = await api.slackConnections(workspaceId);
    expect(offered).toEqual([{ id: live.id, name: "Acme Slack" }]);
    expect(JSON.stringify(offered)).not.toMatch(/token|secret/i);
  });

  it("saves a Slack rule of no board off, and lists it with its channel and identity only", async () => {
    const { store, api } = setup();
    const connection = store.integrations.add(
      "slack",
      "u-1",
      "2026-12-01T00:00:00Z",
      null,
    );
    const id = await api.createSlackRule(workspaceId, rule(connection.id));
    const saved = (await api.listAll(workspaceId)).find((r) => r.id === id);
    expect(saved).toMatchObject({
      id,
      enabled: false,
      boardId: null,
      actionTypes: ["SlackMessage"],
      slackChannel: "#general",
    });
  });

  it.each([
    ["is not a Slack connection", "webhook", "active", "slack-not-found"],
    ["is not active", "slack", "paused", "slack-not-active"],
    ["is in error", "slack", "error", "slack-not-active"],
  ] as const)(
    "refuses a connection that %s with its own code",
    async (_name, provider, status, expected) => {
      const { store, api } = setup();
      const connection = store.integrations.add(
        provider,
        "u-1",
        "2026-12-01T00:00:00Z",
        null,
      );
      connection.status = status;
      const refused = await api
        .createSlackRule(workspaceId, rule(connection.id))
        .catch((e) => e);
      expect(area(refused)).toBe(expected);
      expect(await slackRules(api)).toEqual([]);
    },
  );

  it("refuses a made-up connection and one that was not granted chat:write", async () => {
    const { store, api } = setup();
    expect(
      area(
        await api
          .createSlackRule(
            workspaceId,
            rule("0f0f0f0f-1111-2222-3333-444444444444"),
          )
          .catch((e) => e),
      ),
    ).toBe("slack-not-found");
    const connection = store.integrations.add(
      "slack",
      "u-1",
      "2026-12-01T00:00:00Z",
      null,
    );
    connection.scopes = ["channels:read"];
    expect(
      area(
        await api
          .createSlackRule(workspaceId, rule(connection.id))
          .catch((e) => e),
      ),
    ).toBe("slack-not-granted");
  });

  it.each([
    ["a channel the server does not accept", { channel: "Not A Channel" }],
    ["an empty message", { text: "  " }],
    ["a message over 3000 characters", { text: "x".repeat(3001) }],
    ["a connection that is not an identity", { connectionId: "not-a-guid" }],
  ])("refuses %s as a Slack message problem", async (_name, over) => {
    const { store, api } = setup();
    const connection = store.integrations.add(
      "slack",
      "u-1",
      "2026-12-01T00:00:00Z",
      null,
    );
    const refused = await api
      .createSlackRule(workspaceId, rule(connection.id, over))
      .catch((e) => e);
    expect(area(refused)).toBe("slack-message");
  });

  it("closes the Slack rule to a person who does not manage the workspace", async () => {
    const { store, api } = setup("viewer");
    const connection = store.integrations.add(
      "slack",
      "u-1",
      "2026-12-01T00:00:00Z",
      null,
    );
    await expect(
      api.createSlackRule(workspaceId, rule(connection.id)),
    ).rejects.toMatchObject({
      kind: "forbidden",
    });
    await expect(api.slackConnections(workspaceId)).rejects.toMatchObject({
      kind: "forbidden",
    });
  });
});
