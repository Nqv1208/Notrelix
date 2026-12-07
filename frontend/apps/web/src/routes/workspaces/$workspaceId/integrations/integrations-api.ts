import type { OperationResponse } from "@notrelix/contracts";

/**
 * The calls behind the Integrations pages: the producer's `Integrations.*`
 * contract. Every call is quiet: the pages say what went wrong themselves.
 */
export interface IntegrationsApiClient {
  get<T>(url: string, options?: { skipGlobalErrorToast?: boolean }): Promise<T>;
  post<T>(
    url: string,
    body?: unknown,
    options?: { skipGlobalErrorToast?: boolean; idempotencyKey?: string },
  ): Promise<T>;
  delete<T>(
    url: string,
    options?: { skipGlobalErrorToast?: boolean },
  ): Promise<T>;
}

export type IntegrationsOverview = NonNullable<
  OperationResponse<"Integrations.Connections.List">
>;
export type IntegrationConnection = NonNullable<
  IntegrationsOverview["connections"]
>[number];

export type IntegrationDetail = NonNullable<
  OperationResponse<"Integrations.Connections.Get">
>;
export type DeliveryPage = NonNullable<
  OperationResponse<"Integrations.Connections.ListDeliveries">
>;
export type DeliveryEntry = NonNullable<DeliveryPage["items"]>[number];

export type ActivityPage = NonNullable<
  OperationResponse<"Integrations.Connections.ListActivity">
>;
export type ActivityEntry = NonNullable<ActivityPage["items"]>[number];
export type UsedByDto = NonNullable<
  OperationResponse<"Integrations.Connections.UsedBy">
>;
export type UsedByRule = NonNullable<UsedByDto["rules"]>[number];
export type DisconnectImpactDto = NonNullable<
  OperationResponse<"Integrations.Connections.DisconnectImpact">
>;

/** A new webhook and its signing secret, known only in this answer. */
export interface CreatedWebhook {
  readonly connection: IntegrationConnection;
  readonly signingSecret: string;
}

/** A regenerated webhook secret and the connection after it, known only in this answer. */
export type RegeneratedSecret = CreatedWebhook;

const QUIET = { skipGlobalErrorToast: true } as const;
const root = (workspaceId: string) =>
  `/workspaces/${encodeURIComponent(workspaceId)}/integrations`;
const one = (workspaceId: string, connectionId: string) =>
  `${root(workspaceId)}/${encodeURIComponent(connectionId)}`;

export function createIntegrationsApi(api: IntegrationsApiClient) {
  const act = (workspaceId: string, connectionId: string, verb: string) =>
    api.post<IntegrationConnection>(
      `${one(workspaceId, connectionId)}/${verb}`,
      {},
      { ...QUIET, idempotencyKey: crypto.randomUUID() },
    );
  return {
    list(workspaceId: string) {
      return api.get<IntegrationsOverview>(root(workspaceId), QUIET);
    },
    /** One connection in detail: its granted scopes beside the list's fields. */
    get(workspaceId: string, connectionId: string) {
      return api.get<IntegrationDetail>(one(workspaceId, connectionId), QUIET);
    },
    /** The delivery log of an outgoing webhook, newest first, one cursor page. */
    deliveries(workspaceId: string, connectionId: string, cursor?: string) {
      const query = cursor ? `?cursor=${encodeURIComponent(cursor)}` : "";
      return api.get<DeliveryPage>(
        `${one(workspaceId, connectionId)}/deliveries${query}`,
        QUIET,
      );
    },
    /** The provider's authorization page the member's browser goes to. */
    authorize(
      workspaceId: string,
      provider: string,
      acceptAccountChange = false,
    ) {
      return api.get<{ authorizeUrl: string }>(
        `${root(workspaceId)}/${encodeURIComponent(provider)}/authorize${
          acceptAccountChange ? "?acceptAccountChange=true" : ""
        }`,
        QUIET,
      );
    },
    connectWebhook(workspaceId: string, url: string) {
      return api.post<CreatedWebhook>(
        `${root(workspaceId)}/webhooks`,
        { url },
        { ...QUIET, idempotencyKey: crypto.randomUUID() },
      );
    },
    pause: (workspaceId: string, connectionId: string) =>
      act(workspaceId, connectionId, "pause"),
    resume: (workspaceId: string, connectionId: string) =>
      act(workspaceId, connectionId, "resume"),
    test(workspaceId: string, connectionId: string) {
      return api.post<{ deliveryId: string }>(
        `${one(workspaceId, connectionId)}/test`,
        {},
        { ...QUIET, idempotencyKey: crypto.randomUUID() },
      );
    },
    /**
     * No idempotency key on purpose: the answer holds the one-time secret, which no result store may keep. The version
     * the caller read makes a repeat with a stale version a 412, so a lost answer cannot rotate twice.
     */
    regenerateSecret(
      workspaceId: string,
      connectionId: string,
      expectedVersion: number,
    ) {
      return api.post<RegeneratedSecret>(
        `${one(workspaceId, connectionId)}/secret`,
        { expectedVersion },
        QUIET,
      );
    },
    /** The connection's activity, newest first: the first page (the list does not page yet). */
    activity(workspaceId: string, connectionId: string) {
      return api.get<ActivityPage>(
        `${one(workspaceId, connectionId)}/activity`,
        QUIET,
      );
    },
    /** The Automation rules that use the connection. */
    usedBy(workspaceId: string, connectionId: string) {
      return api.get<UsedByDto>(
        `${one(workspaceId, connectionId)}/used-by`,
        QUIET,
      );
    },
    /** What a disconnect would stop and keep, read before the member confirms. */
    disconnectImpact(workspaceId: string, connectionId: string) {
      return api.get<DisconnectImpactDto>(
        `${one(workspaceId, connectionId)}/disconnect-impact`,
        QUIET,
      );
    },
    disconnect(workspaceId: string, connectionId: string) {
      return api.delete<void>(one(workspaceId, connectionId), QUIET);
    },
  };
}
