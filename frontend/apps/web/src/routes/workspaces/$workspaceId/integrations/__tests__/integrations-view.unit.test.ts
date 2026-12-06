import { describe, expect, it } from "vitest";
import { integrationsCopy } from "@notrelix/features-workspace/web";
import type {
  DeliveryEntry,
  IntegrationConnection,
  IntegrationsOverview,
} from "../integrations-api";
import {
  accountChangeOf,
  deliveriesOf,
  authErrorMessage,
  detailOf,
  listOf,
  providerNameOf,
  settledResultOf,
} from "../integrations-view";

const copy = integrationsCopy("en");
const members = new Map<string, string>();
const now = new Date("2026-12-06T03:00:00Z");
const options = { now, locale: "en", members } as const;

const connection = (
  patch: Partial<IntegrationConnection> = {},
): IntegrationConnection => ({
  id: "c1",
  provider: "webhook",
  status: "active",
  connectedBy: "u1",
  connectedAt: "2026-12-05T03:00:00Z",
  lastSuccessAt: "2026-12-06T02:00:00Z",
  lastErrorAt: null,
  lastError: null,
  targetUrl: "https://hooks.example.com/in",
  syncHealth: "idle",
  version: 1,
  ...patch,
});

const entry = (patch: Partial<DeliveryEntry>): DeliveryEntry => ({
  id: "0f0f0f0f-1111-2222-3333-444444444444",
  eventType: "item.created",
  status: "Sent",
  attemptCount: 1,
  responseStatusCode: 200,
  failureClass: null,
  skipReason: null,
  createdAt: "2026-12-06T02:00:00Z",
  updatedAt: "2026-12-06T02:00:00Z",
  deliveredAt: "2026-12-06T02:00:00Z",
  ...patch,
});

const rowOf = (c: IntegrationConnection) => {
  const overview: IntegrationsOverview = { catalog: [], connections: [c] };
  return listOf(overview, copy, {
    workspaceName: "WS",
    now,
    locale: "en",
    members,
  }).rows[0]!;
};

describe("connection status and sync health", () => {
  it("shows an expired grant as needing re-authorization, not as a plain error", () => {
    const row = rowOf(
      connection({
        provider: "slack",
        status: "error",
        syncHealth: "reauthorization-required",
      }),
    );
    expect(row.conn.label).toBe(copy.real.reauthStatus);
    expect(row.sync.label).toBe(
      copy.real.syncHealth["reauthorization-required"],
    );
  });

  it("keeps a failed delivery Active with failed sync health and the last error", () => {
    const row = rowOf(
      connection({
        status: "active",
        syncHealth: "failed",
        lastError: "HTTP 503",
        lastErrorAt: "2026-12-06T02:30:00Z",
      }),
    );
    expect(row.conn.label).toBe(copy.real.status.active);
    expect(row.sync.label).toBe(copy.real.syncFailed);
    expect(row.lastSub).toContain("HTTP 503");
  });

  it("shows the last-delivery callout for a failing receiver whose connection is still Active", () => {
    const detail = detailOf(
      connection({
        status: "active",
        syncHealth: "failed",
        lastError: "HTTP 503",
      }),
      copy,
      options,
    );
    expect(detail.callout?.title).toBe(copy.real.errorTitle);
    expect(detail.callout?.cta).toBeNull();
  });

  it("reads sync health apart from the status: an active connection can have failed sync", () => {
    const row = rowOf(connection({ status: "active", syncHealth: "failed" }));
    expect(row.conn.label).toBe(copy.real.status.active);
    expect(row.sync.tone).toBe("warn");
  });

  it.each(["syncing", "degraded", "rate-limited", "resync-required"] as const)(
    "names the %s health",
    (health) => {
      expect(rowOf(connection({ syncHealth: health })).sync.label).toBe(
        copy.real.syncHealth[health],
      );
    },
  );

  it("falls back to the status when an older answer has no sync health", () => {
    const row = rowOf(connection({ status: "error", syncHealth: undefined }));
    expect(row.sync.label).toBe(copy.real.syncFailed);
  });
});

describe("the detail", () => {
  it("lists the granted scopes the detail endpoint reports, and no row when there are none", () => {
    const withScopes = detailOf(connection({ provider: "slack" }), copy, {
      ...options,
      scopes: ["chat:write", "channels:read"],
    });
    expect(withScopes.overview).toContainEqual({
      k: copy.real.scopes,
      v: "chat:write, channels:read",
    });
    const without = detailOf(connection(), copy, { ...options, scopes: [] });
    expect(without.overview.map((row) => row.k)).not.toContain(
      copy.real.scopes,
    );
  });

  it("explains an expired grant and offers re-authorization", () => {
    const detail = detailOf(
      connection({
        provider: "slack",
        status: "error",
        syncHealth: "reauthorization-required",
      }),
      copy,
      options,
    );
    expect(detail.callout?.title).toContain("Slack");
    expect(detail.callout?.cta).toBe(copy.reauthorize);
  });

  it("carries the delivery log for a webhook only", () => {
    const log = {
      rows: [entry({})],
      state: "ready",
      more: false,
      moreBusy: false,
    } as const;
    expect(
      detailOf(connection(), copy, { ...options, deliveries: log }).deliveries,
    ).not.toBeNull();
    expect(
      detailOf(connection({ provider: "slack" }), copy, {
        ...options,
        deliveries: log,
      }).deliveries,
    ).toBeNull();
  });
});

describe("the delivery log", () => {
  const draw = (rows: DeliveryEntry[]) =>
    deliveriesOf(
      { rows, state: "ready", more: false, moreBusy: false },
      copy,
      "en",
    );

  it("puts queued and retrying deliveries in waiting, the rest in settled", () => {
    const view = draw([
      entry({
        id: "a".repeat(32),
        status: "Pending",
        responseStatusCode: null,
      }),
      entry({
        id: "b".repeat(32),
        status: "Retrying",
        responseStatusCode: 503,
        attemptCount: 3,
        failureClass: "ReceiverError",
      }),
      entry({ id: "c".repeat(32), status: "Sent" }),
      entry({
        id: "d".repeat(32),
        status: "Failed",
        responseStatusCode: 404,
        failureClass: "ReceiverRejected",
      }),
      entry({
        id: "e".repeat(32),
        status: "Skipped",
        responseStatusCode: null,
        skipReason: "ConnectionPaused",
      }),
    ]);
    expect(view.waiting.map((row) => row.result)).toEqual([
      copy.real.delivery.queued,
      "503 · try 3",
    ]);
    expect(view.sent.map((row) => row.result)).toEqual([
      "200 · received",
      "404 · gave up",
      copy.real.delivery.skip.ConnectionPaused,
    ]);
    expect(view.sent.map((row) => row.tone)).toEqual([
      undefined,
      "warn",
      "off",
    ]);
    expect(view.sent[0]!.ref).toHaveLength(8);
    expect(view.live?.state).toBe("ready");
  });

  it("names the failure class when the receiver never answered", () => {
    expect(
      settledResultOf(
        entry({
          status: "Failed",
          responseStatusCode: null,
          failureClass: "Timeout",
        }),
        copy,
      ),
    ).toEqual({ text: "No answer in time · gave up", tone: "warn" });
  });

  it("says a delivery skipped for a reason the page does not know was not sent", () => {
    expect(
      settledResultOf(
        entry({ status: "Skipped", skipReason: "SomethingNew" }),
        copy,
      ).text,
    ).toBe(copy.real.delivery.notSent);
  });

  it("shows a loading or failed log with no rows", () => {
    expect(
      deliveriesOf(
        { rows: [], state: "loading", more: false, moreBusy: false },
        copy,
        "en",
      ).live?.state,
    ).toBe("loading");
    expect(
      deliveriesOf(
        { rows: [], state: "error", more: false, moreBusy: false },
        copy,
        "en",
      ).live?.state,
    ).toBe("error");
  });
});

describe("where the provider's redirect lands the member", () => {
  it("says a refused consent was refused, and any other failure did not complete", () => {
    expect(authErrorMessage("refused", copy)).toBe(copy.authRefused);
    expect(authErrorMessage("failed", copy)).toBe(copy.authFailed);
    expect(copy.authRefused).not.toBe(copy.authFailed);
  });

  it("names the provider that connected, and none it does not know", () => {
    expect(providerNameOf("google-calendar", copy)).toBe("Google Calendar");
    expect(providerNameOf("slack", copy)).toBe("Slack");
    expect(providerNameOf("unknown", copy)).toBe("");
  });
});

describe("the provider account", () => {
  it("shows the account a connection was made with, and no row when the provider named none", () => {
    const named = detailOf(
      connection({
        provider: "google-calendar",
        providerAccountName: "ketoan@minhan.vn",
      }),
      copy,
      options,
    );
    expect(named.overview).toContainEqual({
      k: copy.real.account,
      v: "ketoan@minhan.vn",
    });
    const unnamed = detailOf(connection({ provider: "slack" }), copy, options);
    expect(unnamed.overview.map((row) => row.k)).not.toContain(
      copy.real.account,
    );
  });

  it("tells the member which account to re-authorize with, when the connection names one", () => {
    const expired = {
      provider: "slack",
      status: "error",
      syncHealth: "reauthorization-required",
    } as const;
    expect(
      detailOf(
        connection({ ...expired, providerAccountName: "Minh An Workspace" }),
        copy,
        options,
      ).callout?.hint,
    ).toContain("Minh An Workspace");
    expect(
      detailOf(connection(expired), copy, options).callout?.hint,
    ).toBeNull();
  });

  it("asks to confirm only for the redirect that carries both accounts", () => {
    expect(
      accountChangeOf(
        {
          error: "account-changed",
          provider: "slack",
          previous: "Minh An",
          next: "Da Nang",
        },
        copy,
      ),
    ).toEqual({ provider: "Slack", previous: "Minh An", next: "Da Nang" });
    expect(accountChangeOf({ error: "failed" }, copy)).toBeNull();
    expect(
      accountChangeOf({ error: "account-changed", provider: "slack" }, copy),
    ).toBeNull();
    expect(accountChangeOf({ connected: "slack" }, copy)).toBeNull();
  });
});
