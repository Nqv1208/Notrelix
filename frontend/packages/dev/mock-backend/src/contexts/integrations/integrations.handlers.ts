/**
 * Integrations — the producer's contract:
 *
 *   Integrations.Connections.List       — GET    /workspaces/:workspaceId/integrations
 *   Integrations.Connections.Get        — GET    /workspaces/:workspaceId/integrations/:connectionId
 *   Integrations.Connections.ListDeliveries — GET /workspaces/:workspaceId/integrations/:connectionId/deliveries
 *   Integrations.Connections.ListActivity — GET /workspaces/:workspaceId/integrations/:connectionId/activity
 *   Integrations.Connections.UsedBy     — GET    /workspaces/:workspaceId/integrations/:connectionId/used-by
 *   Integrations.Connections.DisconnectImpact — GET /workspaces/:workspaceId/integrations/:connectionId/disconnect-impact
 *   Integrations.Connections.Authorize  — GET    /workspaces/:workspaceId/integrations/:provider/authorize
 *   Integrations.Webhooks.Connect       — POST   /workspaces/:workspaceId/integrations/webhooks
 *   Integrations.Connections.Pause      — POST   /workspaces/:workspaceId/integrations/:connectionId/pause
 *   Integrations.Connections.Resume     — POST   /workspaces/:workspaceId/integrations/:connectionId/resume
 *   Integrations.Connections.Test       — POST   /workspaces/:workspaceId/integrations/:connectionId/test
 *   Integrations.Webhooks.RegenerateSecret — POST /workspaces/:workspaceId/integrations/:connectionId/secret
 *   Integrations.Webhooks.ChangeAddress — PUT    /workspaces/:workspaceId/integrations/:connectionId/webhook-address
 *   Integrations.Connections.Disconnect — DELETE /workspaces/:workspaceId/integrations/:connectionId
 *   Integrations.Calendar.List          — GET    /workspaces/:workspaceId/calendar/integrations
 *   Integrations.Calendar.ListItemLinks — GET    /workspaces/:workspaceId/calendar/items/:itemId/links
 *   Integrations.Calendar.PushItem      — POST   /workspaces/:workspaceId/calendar/items/:itemId/push
 *   Integrations.Calendar.ListProviderCalendars — GET /workspaces/:workspaceId/calendar/connections/:connectionId/calendars
 *   Integrations.Calendar.Connect       — POST   /workspaces/:workspaceId/calendar/connections
 *   Integrations.Calendar.TriggerSync   — POST   /calendar-integrations/:integrationId/sync
 *   Integrations.Calendar.Disconnect    — DELETE /calendar-integrations/:integrationId
 *
 * Who manages: workspace Owners and Admins (`ManageIntegrations`).
 */
import { defineMockOperation } from "../../operations/types";
import {
  created,
  forbidden,
  noContent,
  notFound,
  ok,
  validationError,
} from "../../transport/create-response";
import {
  INTEGRATION_CATALOG,
  type StoredConnection,
} from "../../state/mock-integrations";
import { BILLING_PLAN_CATALOG } from "../../state/mock-billing";
import type { MockStore } from "../../state/mock-store";
import type { MockHttpResult } from "../../transport/create-response";

const canManage = (store: MockStore, workspaceId: string): boolean => {
  const role = store.getCurrentMemberRole(workspaceId);
  return role === "owner" || role === "admin";
};

/** The plan's connection cap, as the producer asks Billing before a new connection: 422 `plan.limit_reached` when full. */
const planLimitRefusal = (store: MockStore): MockHttpResult<unknown> | null => {
  const cap = (
    BILLING_PLAN_CATALOG.find((p) => p.code === store.billing.planCode) ??
    BILLING_PLAN_CATALOG[0]
  ).limits.CONNECTION_COUNT;
  if (cap === null || store.integrations.list().length < cap) return null;
  return {
    status: 422,
    body: {
      type: "https://docs.notrelix.com/problems/unprocessable",
      title: "Unprocessable",
      status: 422,
      detail: `Your plan allows ${cap} connections in a workspace. Upgrade the plan to connect another.`,
      errorCode: "plan.limit_reached",
    },
  };
};

const dto = (connection: StoredConnection) => ({
  id: connection.id,
  provider: connection.provider,
  status: connection.status,
  connectedBy: connection.connectedBy,
  connectedAt: connection.connectedAt,
  lastSuccessAt: connection.lastSuccessAt,
  lastErrorAt: connection.lastErrorAt,
  lastError: connection.lastError,
  targetUrl: connection.targetUrl,
  syncHealth: connection.status === "error" ? "failed" : "idle",
  version: connection.version,
  providerAccountName: connection.providerAccountName,
});

const PAGE = 50;

type Ws = { workspaceId: string };
type WithProvider = { workspaceId: string; provider: string };
type WithConnection = { workspaceId: string; connectionId: string };

export const integrationsOperations = [
  defineMockOperation<Ws, never, unknown>({
    id: "integrations.list",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Connections.List",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/integrations",
    async handle({ params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      return ok({
        catalog: INTEGRATION_CATALOG,
        connections: store.integrations.list().map(dto),
        hasRoom: planLimitRefusal(store) === null,
      });
    },
  }),
  defineMockOperation<WithConnection, never, unknown>({
    id: "integrations.get",
    contract: { kind: "openapi", operationId: "Integrations.Connections.Get" },
    method: "GET",
    route: "/workspaces/:workspaceId/integrations/:connectionId",
    async handle({ params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      const connection = store.integrations.find(params.connectionId);
      if (!connection) return notFound();
      return ok({
        connection: dto(connection),
        scopes: connection.scopes,
        missingPermissions: [],
      });
    },
  }),
  defineMockOperation<WithConnection, never, unknown>({
    id: "integrations.listDeliveries",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Connections.ListDeliveries",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/integrations/:connectionId/deliveries",
    async handle({ params, query, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      if (!store.integrations.find(params.connectionId)) return notFound();
      const all = store.integrations.deliveriesOf(params.connectionId);
      const start = Number(query.cursor ?? 0) || 0;
      const items = all.slice(start, start + PAGE);
      const next = start + PAGE < all.length ? String(start + PAGE) : null;
      return ok({ items, nextCursor: next, hasNextPage: next !== null });
    },
  }),
  // The mock keeps no audit rows and no automation rules that reference a connection, so these answer empty.
  defineMockOperation<WithConnection, never, unknown>({
    id: "integrations.activity",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Connections.ListActivity",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/integrations/:connectionId/activity",
    async handle({ params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      if (!store.integrations.find(params.connectionId)) return notFound();
      return ok({ items: [], nextCursor: null, hasNextPage: false });
    },
  }),
  defineMockOperation<WithConnection, never, unknown>({
    id: "integrations.usedBy",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Connections.UsedBy",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/integrations/:connectionId/used-by",
    async handle({ params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      if (!store.integrations.find(params.connectionId)) return notFound();
      return ok({ rules: [] });
    },
  }),
  defineMockOperation<WithConnection, never, unknown>({
    id: "integrations.disconnectImpact",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Connections.DisconnectImpact",
    },
    method: "GET",
    route:
      "/workspaces/:workspaceId/integrations/:connectionId/disconnect-impact",
    async handle({ params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      if (!store.integrations.find(params.connectionId)) return notFound();
      return ok({
        rulesThatStop: 0,
        boardsAffected: 0,
        queuedRunsThatStop: 0,
        heldDeliveries: 0,
        linksThatStay: 0,
        rules: [],
      });
    },
  }),
  defineMockOperation<WithProvider, never, unknown>({
    id: "integrations.authorize",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Connections.Authorize",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/integrations/:provider/authorize",
    async handle({ params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      const entry = INTEGRATION_CATALOG.find(
        (item) => item.provider === params.provider,
      );
      if (!entry || entry.provider === "webhook") return notFound();
      if ("comingSoon" in entry) {
        return {
          status: 422,
          body: {
            message: "The provider is not available yet.",
            code: "integrations.provider.coming-soon",
          },
        };
      }
      if (!entry.configured) {
        return {
          status: 422,
          body: {
            message: "The provider is not configured.",
            code: "integrations.provider.not-configured",
          },
        };
      }
      // A provider already connected is reauthorized and keeps its slot.
      if (
        !store.integrations.list().some((c) => c.provider === entry.provider)
      ) {
        const refusal = planLimitRefusal(store);
        if (refusal) return refusal;
      }
      // The mock has no provider page: the member comes straight back connected.
      store.integrations.add(
        entry.provider,
        store.getCurrentUser().id,
        store.getClock().isoNow(),
        null,
      );
      return ok({
        authorizeUrl: `/workspaces/${params.workspaceId}/integrations?connected=${entry.provider}`,
      });
    },
  }),
  defineMockOperation<Ws, { url?: string }, unknown>({
    id: "integrations.connectWebhook",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Webhooks.Connect",
    },
    method: "POST",
    route: "/workspaces/:workspaceId/integrations/webhooks",
    async handle({ body, params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      const url = body?.url?.trim() ?? "";
      if (!/^https:\/\/[^/\s]+/.test(url)) {
        return validationError({ url: ["The address must use https."] });
      }
      const refusal = planLimitRefusal(store);
      if (refusal) return refusal;
      const connection = store.integrations.add(
        "webhook",
        store.getCurrentUser().id,
        store.getClock().isoNow(),
        url,
      );
      return created({
        connection: dto(connection),
        signingSecret: "whsec_mock_0000000000000000000000000000",
      });
    },
  }),
  ...(["pause", "resume"] as const).map((verb) =>
    defineMockOperation<WithConnection, never, unknown>({
      id: `integrations.${verb}`,
      contract: {
        kind: "openapi",
        operationId:
          verb === "pause"
            ? "Integrations.Connections.Pause"
            : "Integrations.Connections.Resume",
      },
      method: "POST",
      route: `/workspaces/:workspaceId/integrations/:connectionId/${verb}`,
      async handle({ params, store }) {
        if (!canManage(store, params.workspaceId)) return forbidden();
        const connection = store.integrations.find(params.connectionId);
        if (!connection) return notFound();
        if (verb === "pause") connection.status = "paused";
        else if (connection.status === "paused") connection.status = "active";
        return ok(dto(connection));
      },
    }),
  ),
  defineMockOperation<WithConnection, never, unknown>({
    id: "integrations.test",
    contract: { kind: "openapi", operationId: "Integrations.Connections.Test" },
    method: "POST",
    route: "/workspaces/:workspaceId/integrations/:connectionId/test",
    async handle({ params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      const connection = store.integrations.find(params.connectionId);
      if (!connection) return notFound();
      if (connection.provider !== "webhook") {
        return {
          status: 422,
          body: {
            message: "Only an outgoing webhook has a test delivery.",
            code: "integrations.test.unsupported",
          },
        };
      }
      connection.lastSuccessAt = store.getClock().isoNow();
      if (connection.status === "error") connection.status = "active";
      return ok({
        deliveryId: store.integrations.logTestDelivery(
          connection.id,
          store.getClock().isoNow(),
        ),
      });
    },
  }),
  defineMockOperation<WithConnection, { expectedVersion?: number }, unknown>({
    id: "integrations.regenerateSecret",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Webhooks.RegenerateSecret",
    },
    method: "POST",
    route: "/workspaces/:workspaceId/integrations/:connectionId/secret",
    async handle({ body, params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      const connection = store.integrations.find(params.connectionId);
      if (!connection) return notFound();
      if (connection.provider !== "webhook" || connection.status === "error") {
        return {
          status: 422,
          body: {
            message:
              "The signing secret can be regenerated only for an active or paused outgoing webhook.",
            code: "integrations.webhook.secret.connection-state",
          },
        };
      }
      if (body?.expectedVersion !== connection.version) {
        return {
          status: 412,
          body: {
            message: "The connection changed.",
            code: "precondition-failed",
          },
        };
      }
      connection.version += 1;
      return ok({
        connection: dto(connection),
        signingSecret: `whsec_mock_regenerated_${connection.version}`,
      });
    },
  }),
  defineMockOperation<
    WithConnection,
    { url?: string; expectedVersion?: number },
    unknown
  >({
    id: "integrations.changeWebhookAddress",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Webhooks.ChangeAddress",
    },
    method: "PUT",
    route:
      "/workspaces/:workspaceId/integrations/:connectionId/webhook-address",
    async handle({ body, params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      const connection = store.integrations.find(params.connectionId);
      if (!connection) return notFound();
      if (
        connection.provider !== "webhook" ||
        (connection.status !== "active" && connection.status !== "paused")
      ) {
        return {
          status: 422,
          body: {
            message:
              "The address can be changed only for an active or paused outgoing webhook.",
            code: "integrations.webhook.address.connection-state",
          },
        };
      }
      if (body?.expectedVersion !== connection.version) {
        return {
          status: 412,
          body: {
            message: "The connection changed.",
            code: "precondition-failed",
          },
        };
      }
      const url = body?.url?.trim() ?? "";
      if (!/^https:\/\/[^/\s]+/.test(url)) {
        return validationError({ url: ["The address must use https."] });
      }
      if (url === connection.targetUrl) return ok(dto(connection));
      if (
        store.integrations
          .list()
          .some(
            (other) => other.id !== connection.id && other.targetUrl === url,
          )
      ) {
        return {
          status: 409,
          body: {
            message: "This address is already connected in the workspace.",
            code: "integrations.webhook.already-connected",
          },
        };
      }
      connection.targetUrl = url;
      connection.version += 1;
      return ok(dto(connection));
    },
  }),
  defineMockOperation<WithConnection, never, unknown>({
    id: "integrations.disconnect",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Connections.Disconnect",
    },
    method: "DELETE",
    route: "/workspaces/:workspaceId/integrations/:connectionId",
    async handle({ params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      return store.integrations.remove(params.connectionId)
        ? noContent()
        : notFound();
    },
  }),
  defineMockOperation<Ws, never, unknown>({
    id: "integrations.calendar.list",
    contract: { kind: "openapi", operationId: "Integrations.Calendar.List" },
    method: "GET",
    route: "/workspaces/:workspaceId/calendar/integrations",
    async handle({ params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      return ok(
        store.integrations.calendarBindings().map(({ links, ...binding }) => ({
          ...binding,
          isActive: true,
          syncErrorCode: null,
          retryAfter: null,
          conflicts: links.flatMap((link) =>
            link.conflict
              ? [
                  {
                    linkId: `${binding.id}:${link.itemId}`,
                    itemId: link.itemId,
                    itemKind: "work-management.board-item",
                    externalEventId: link.itemId,
                    providerTitle: link.conflict.providerTitle,
                    providerDueDate: link.conflict.providerDueDate,
                    detectedAt: link.conflict.detectedAt,
                  },
                ]
              : [],
          ),
        })),
      );
    },
  }),
  defineMockOperation<Ws & { itemId: string }, never, unknown>({
    id: "integrations.calendar.listItemLinks",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Calendar.ListItemLinks",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/calendar/items/:itemId/links",
    async handle({ params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      return ok(
        store.integrations.calendarBindings().flatMap((binding) => {
          const link = binding.links.find(
            (entry) => entry.itemId === params.itemId,
          );
          // A binding that holds the item, or could take it (Push or Both), is listed.
          if (!link && binding.syncDirection === "Pull") return [];
          return [
            {
              integrationId: binding.id,
              provider: binding.provider,
              calendarId: binding.calendarId,
              syncDirection: binding.syncDirection,
              linked: Boolean(link),
              providerDeleted: link?.providerDeleted ?? false,
              conflict: link?.conflict && {
                linkId: `${binding.id}:${link.itemId}`,
                itemId: link.itemId,
                itemKind: "work-management.board-item",
                externalEventId: link.itemId,
                ...link.conflict,
              },
            },
          ];
        }),
      );
    },
  }),
  defineMockOperation<
    Ws & { itemId: string },
    { integrationId?: string },
    unknown
  >({
    id: "integrations.calendar.pushItem",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Calendar.PushItem",
    },
    method: "POST",
    route: "/workspaces/:workspaceId/calendar/items/:itemId/push",
    async handle({ params, body, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      const binding = store.integrations.findBinding(body?.integrationId ?? "");
      if (!binding) return notFound();
      if (binding.syncDirection === "Pull") {
        return {
          status: 422,
          body: {
            message:
              "Adding to the calendar writes to the provider, so the binding must push.",
            ruleCode: "Integrations_Calendar_PushNeedsPush",
          },
        };
      }
      const card = store.getCard(params.itemId);
      if (!card) return notFound();
      if (!card.dueAt) {
        return {
          status: 422,
          body: {
            message: "Give the item a due date before adding it to a calendar.",
            ruleCode: "Integrations_Calendar_ItemNeedsDate",
          },
        };
      }
      // Writing the Notrelix value makes the link and settles any difference the provider copy held.
      store.integrations.holdItem(binding.id, params.itemId, null);
      const link = binding.links.find(
        (entry) => entry.itemId === params.itemId,
      )!;
      link.providerDeleted = false;
      binding.linkedEventCount = binding.links.filter(
        (entry) => !entry.providerDeleted,
      ).length;
      return ok({
        integrationId: binding.id,
        provider: binding.provider,
        calendarId: binding.calendarId,
        syncDirection: binding.syncDirection,
        linked: true,
        providerDeleted: false,
        conflict: null,
      });
    },
  }),
  defineMockOperation<WithConnection, never, unknown>({
    id: "integrations.calendar.listProviderCalendars",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Calendar.ListProviderCalendars",
    },
    method: "GET",
    route:
      "/workspaces/:workspaceId/calendar/connections/:connectionId/calendars",
    async handle({ params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      if (!store.integrations.find(params.connectionId)) return notFound();
      return ok(store.integrations.providerCalendars);
    },
  }),
  defineMockOperation<
    Ws,
    { connectionId?: string; calendarId?: string; syncDirection?: string },
    unknown
  >({
    id: "integrations.calendar.connect",
    contract: { kind: "openapi", operationId: "Integrations.Calendar.Connect" },
    method: "POST",
    route: "/workspaces/:workspaceId/calendar/connections",
    async handle({ body, params, store }) {
      if (!canManage(store, params.workspaceId)) return forbidden();
      const connection = store.integrations.find(body?.connectionId ?? "");
      if (!connection || connection.provider !== "google-calendar") {
        return notFound();
      }
      const direction = ["Push", "Pull", "Both"].find(
        (d) => d === body?.syncDirection,
      ) as "Push" | "Pull" | "Both" | undefined;
      if (!body?.calendarId || !direction) {
        return validationError({
          calendarId: ["Choose a calendar and a direction."],
        });
      }
      return created(
        store.integrations.bindCalendar(
          connection.id,
          body.calendarId,
          direction,
        ).id,
      );
    },
  }),
  defineMockOperation<{ integrationId: string }, never, unknown>({
    id: "integrations.calendar.triggerSync",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Calendar.TriggerSync",
    },
    method: "POST",
    route: "/calendar-integrations/:integrationId/sync",
    async handle({ params, store }) {
      const binding = store.integrations.findBinding(params.integrationId);
      if (!binding) return notFound();
      if (binding.syncDirection === "Push") {
        return {
          status: 422,
          body: {
            message:
              "Sync now reads the provider calendar, so the binding must pull.",
            code: "Integrations_Calendar_SyncNeedsPull",
          },
        };
      }
      // The mock run settles at once: it ends idle with the time it ran.
      binding.syncStatus = "idle";
      binding.lastSyncedAt = store.getClock().isoNow();
      return {
        status: 202,
        body: {
          integrationId: binding.id,
          runId: `${binding.id}-run`,
          syncStatus: "syncing",
          startedAt: binding.lastSyncedAt,
        },
      };
    },
  }),
  defineMockOperation<{ integrationId: string }, never, unknown>({
    id: "integrations.calendar.disconnect",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Calendar.Disconnect",
    },
    method: "DELETE",
    route: "/calendar-integrations/:integrationId",
    async handle({ params, store }) {
      return store.integrations.unlinkCalendar(params.integrationId)
        ? noContent()
        : notFound();
    },
  }),
  defineMockOperation<{ workspaceId: string }, never, unknown>({
    id: "integrations.repositories.list",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Repositories.List",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/integrations/repositories",
    async handle({ params, store }) {
      // The mock has no GitHub connection, so no repository is linked.
      return canManage(store, params.workspaceId) ? ok([]) : forbidden();
    },
  }),
  defineMockOperation<{ workspaceId: string }, never, unknown>({
    id: "integrations.repositories.link",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Repositories.Link",
    },
    method: "POST",
    route: "/workspaces/:workspaceId/integrations/repositories",
    async handle({ params, store }) {
      return canManage(store, params.workspaceId) ? notFound() : forbidden();
    },
  }),
  defineMockOperation<
    { workspaceId: string; repositoryId: string },
    never,
    unknown
  >({
    id: "integrations.repositories.unlink",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Repositories.Unlink",
    },
    method: "DELETE",
    route: "/workspaces/:workspaceId/integrations/repositories/:repositoryId",
    async handle({ params, store }) {
      return canManage(store, params.workspaceId) ? notFound() : forbidden();
    },
  }),
  defineMockOperation<
    { workspaceId: string; repositoryId: string },
    never,
    unknown
  >({
    id: "integrations.repositories.import",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Repositories.Import",
    },
    method: "POST",
    route:
      "/workspaces/:workspaceId/integrations/repositories/:repositoryId/import",
    async handle({ params, store }) {
      return canManage(store, params.workspaceId) ? notFound() : forbidden();
    },
  }),
  defineMockOperation<
    { workspaceId: string; repositoryId: string },
    never,
    unknown
  >({
    id: "integrations.repositories.set-sync",
    contract: {
      kind: "openapi",
      operationId: "Integrations.Repositories.SetSync",
    },
    method: "PUT",
    route:
      "/workspaces/:workspaceId/integrations/repositories/:repositoryId/sync",
    async handle({ params, store }) {
      return canManage(store, params.workspaceId) ? notFound() : forbidden();
    },
  }),
];
