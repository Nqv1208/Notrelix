import { describe, expect, it } from "vitest";
import { integrationsCopy } from "@notrelix/features-workspace/web";
import type {
  ActivityEntry,
  CalendarBinding,
  DeliveryEntry,
  DisconnectImpactDto,
  IntegrationConnection,
  IntegrationsOverview,
  UsedByRule,
} from "../integrations-api";
import {
  accountChangeOf,
  deliveriesOf,
  authErrorMessage,
  calendarBindingOf,
  detailOf,
  listOf,
  providerNameOf,
  settledResultOf,
  type DetailReads,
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

  it("asks for a permission the connection lacks, in words, and offers the consent (UC-INT-C05)", () => {
    const callout = detailOf(
      connection({ provider: "google-calendar" }),
      copy,
      {
        ...options,
        missingPermissions: ["list-calendars"],
      },
    ).callout;
    expect(callout?.body).toContain(
      copy.real.permission.names["list-calendars"],
    );
    expect(callout?.cta).toBe(copy.real.permission.cta);
  });

  it("asks to re-authorize first when the grant has ended, because that consent asks for everything", () => {
    const detail = detailOf(
      connection({
        provider: "google-calendar",
        syncHealth: "reauthorization-required",
      }),
      copy,
      { ...options, missingPermissions: ["list-calendars"] },
    );
    expect(detail.callout?.cta).toBe(copy.reauthorize);
  });

  it("does not say that a Slack message was tried again", () => {
    const detail = detailOf(
      connection({
        provider: "slack",
        syncHealth: "failed",
        lastError: "Slack gave no answer",
      }),
      copy,
      options,
    );
    expect(detail.callout?.body).toBe("Slack gave no answer");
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
    expect(accountChangeOf({}, copy)).toBeNull();
  });
});

describe("the live reads of the detail", () => {
  const activityRow: ActivityEntry = {
    id: "0f0f0f0f-1111-2222-3333-555555555555",
    action: "IntegrationProviderGrantRevoked",
    outcome: "Succeeded",
    severity: "Info",
    occurredAt: "2026-12-06T02:00:00Z",
  };
  const rule = (patch: Partial<UsedByRule> = {}): UsedByRule => ({
    ruleId: "r1",
    name: "Notify sales",
    scope: "workspace",
    boardId: null,
    status: "enabled",
    runnerUserId: "u1",
    queuedRuns: 0,
    ...patch,
  });
  const impact = (
    patch: Partial<DisconnectImpactDto> = {},
  ): DisconnectImpactDto => ({
    rulesThatStop: 0,
    boardsAffected: 0,
    queuedRunsThatStop: 0,
    heldDeliveries: 0,
    linksThatStay: 0,
    rules: [],
    ...patch,
  });
  const reads = (patch: Partial<DetailReads> = {}): DetailReads => ({
    activity: { state: "ready", rows: [] },
    usedBy: { state: "ready", rows: [] },
    impact: { state: "ready", impact: null },
    ...patch,
  });

  it("names a revoke result in words and keeps an unknown action code as it is", () => {
    const detail = detailOf(connection(), copy, {
      ...options,
      reads: reads({
        activity: {
          state: "ready",
          rows: [
            activityRow,
            { ...activityRow, id: "x", action: "SomethingNew" },
          ],
        },
      }),
    });

    expect(detail.activity.map((row) => row.text)).toEqual([
      copy.real.live.revoked,
      "SomethingNew",
    ]);
  });

  it("names each lifecycle action the backend records in words", () => {
    const actions: [string, keyof typeof copy.real.live][] = [
      ["IntegrationConnected", "connected"],
      ["IntegrationReauthorized", "reauthorized"],
      ["IntegrationPaused", "paused"],
      ["IntegrationResumed", "resumed"],
      ["IntegrationDisconnected", "disconnected"],
      ["RegenerateWebhookSecret", "secretRegenerated"],
      ["IntegrationAddressChanged", "addressChanged"],
    ];
    const detail = detailOf(connection(), copy, {
      ...options,
      reads: reads({
        activity: {
          state: "ready",
          rows: actions.map(([action], index) => ({
            ...activityRow,
            id: `row-${index}`,
            action,
          })),
        },
      }),
    });

    expect(detail.activity.map((row) => row.text)).toEqual(
      actions.map(([, label]) => copy.real.live[label]),
    );
  });

  it("shows no rows while the activity is loading, failed or refused", () => {
    for (const state of ["loading", "error", "denied"] as const) {
      const detail = detailOf(connection(), copy, {
        ...options,
        reads: reads({ activity: { state, rows: [activityRow] } }),
      });
      expect(detail.activity).toEqual([]);
      expect(detail.live?.activity).toBe(state);
    }
  });

  it("lists the rules that use the connection and the people they run as", () => {
    const detail = detailOf(connection(), copy, {
      ...options,
      members: new Map([["u1", "Lan"]]),
      reads: reads({
        usedBy: {
          state: "ready",
          rows: [
            rule({ queuedRuns: 2 }),
            rule({
              ruleId: "r2",
              name: "Board hook",
              scope: "board",
              boardId: "b1",
              status: "disabled",
              runnerUserId: "u2",
            }),
          ],
        },
      }),
    });

    expect(detail.usedIn.map((row) => row.title)).toEqual([
      "Notify sales",
      "Board hook",
    ]);
    expect(detail.usedIn[0]!.sub).toContain(
      copy.real.live.queued.replace("{{count}}", "2"),
    );
    expect(detail.live?.runsAs.map((line) => line.who)).toEqual([
      "Lan",
      copy.real.unknownMember,
    ]);
  });

  it("names what a disconnect stops and keeps, and says nothing for a zero count", () => {
    const detail = detailOf(connection(), copy, {
      ...options,
      reads: reads({
        impact: {
          state: "ready",
          impact: impact({
            rulesThatStop: 2,
            boardsAffected: 1,
            linksThatStay: 3,
          }),
        },
      }),
    });

    expect(detail.disconnect?.impact?.stops).toEqual([
      copy.real.live.rulesStop.replace("{{count}}", "2"),
      copy.real.live.boardsAffected.replace("{{count}}", "1"),
    ]);
    expect(detail.disconnect?.impact?.keeps).toEqual([
      copy.real.live.linksStay.replace("{{count}}", "3"),
    ]);
  });

  it("leaves the live block out of a drawn fixture that has no reads", () => {
    const detail = detailOf(connection(), copy, options);

    expect(detail.live).toBeUndefined();
    expect(detail.disconnect?.impact).toBeUndefined();
  });
});

describe("the catalog", () => {
  it("lists a planned provider as coming soon and never as connectable", () => {
    const overview: IntegrationsOverview = {
      catalog: [
        { provider: "slack", configured: true },
        { provider: "power-bi", configured: false, comingSoon: true },
        { provider: "unknown-thing", configured: true },
      ],
      connections: [],
    };
    const catalog = listOf(overview, copy, {
      workspaceName: "WS",
      now,
      locale: "en",
      members,
    }).catalog;
    expect(catalog.map((item) => item.key)).toEqual(["slack", "power-bi"]);
    expect(catalog[1]).toMatchObject({
      name: copy.real.providers["power-bi"].name,
      comingSoon: true,
      configured: false,
    });
    expect(catalog[0]!.comingSoon).toBeUndefined();
  });
});

describe("the calendar binding the section shows", () => {
  const binding = (patch: Partial<CalendarBinding> = {}): CalendarBinding => ({
    id: "b1",
    connectionId: "c1",
    provider: "Google",
    calendarId: "team@example.com",
    syncDirection: "Both",
    isActive: true,
    syncStatus: "idle",
    lastSyncedAt: "2026-12-06T03:38:00Z",
    linkedEventCount: 42,
    syncErrorCode: null,
    retryAfter: null,
    conflicts: [],
    version: 1,
    ...patch,
  });

  it("reads an idle binding with its last sync and the number of linked events", () => {
    const view = calendarBindingOf(binding(), "en");
    expect(view).toMatchObject({
      calendarId: "team@example.com",
      direction: "Both",
      status: "idle",
      linkedCount: 42,
      errorCode: null,
      time: null,
    });
    expect(view.lastSyncedAt).toBe("12/06, 10:38");
  });

  it("carries the failure code, never text, and the wait of a rate limit as a time", () => {
    expect(
      calendarBindingOf(
        binding({
          syncStatus: "failed",
          syncErrorCode: "provider_unavailable",
        }),
        "en",
      ),
    ).toMatchObject({ status: "failed", errorCode: "provider_unavailable" });
    const limited = calendarBindingOf(
      binding({
        syncStatus: "rate-limited",
        retryAfter: "2026-12-06T04:02:00Z",
      }),
      "en",
    );
    expect(limited.status).toBe("rate-limited");
    expect(limited.time).toBe("12/06, 11:02");
  });

  it("shows the calendar copy of a conflict as the provider holds it", () => {
    const view = calendarBindingOf(
      binding({
        conflicts: [
          {
            linkId: "l1",
            itemId: "i1",
            itemKind: "work-management.board-item",
            externalEventId: "e1",
            providerTitle: "Close books",
            providerDueDate: "2026-11-20T00:00:00Z",
            detectedAt: "2026-12-06T03:00:00Z",
          },
        ],
      }),
      "en",
    );
    expect(view.conflicts).toEqual([
      {
        linkId: "l1",
        providerTitle: "Close books",
        providerDueDate: "11/20/2026",
      },
    ]);
  });

  it("treats a status it does not know as idle and a direction it does not know as both ways", () => {
    expect(
      calendarBindingOf(
        binding({ syncStatus: "weird", syncDirection: "?" }),
        "en",
      ),
    ).toMatchObject({ status: "idle", direction: "Both" });
  });
});

describe("a full plan in the catalog", () => {
  const overview = (hasRoom: boolean | null): IntegrationsOverview => ({
    catalog: [
      { provider: "google-calendar", configured: true },
      { provider: "slack", configured: true },
      { provider: "webhook", configured: true },
    ],
    connections: [
      connection({ provider: "slack" }),
      connection({ id: "c2", provider: "webhook" }),
    ],
    hasRoom,
  });
  const list = (hasRoom: boolean | null) =>
    listOf(overview(hasRoom), copy, { ...options, workspaceName: "W" });

  it("blocks what needs a new slot and leaves a connected provider to be reauthorized", () => {
    const blocked = list(false)
      .catalog.filter((item) => item.blocked)
      .map((item) => item.key);
    expect(blocked).toEqual(["google-calendar", "webhook"]);
  });

  it.each([true, null])("blocks nothing when room is %s", (hasRoom) => {
    expect(list(hasRoom).full).toBeUndefined();
    expect(list(hasRoom).catalog.some((item) => item.blocked)).toBe(false);
  });
});
