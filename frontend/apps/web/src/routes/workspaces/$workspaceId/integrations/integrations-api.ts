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
  put<T>(
    url: string,
    body?: unknown,
    options?: { skipGlobalErrorToast?: boolean },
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

export type CalendarBindings = NonNullable<
  OperationResponse<"Integrations.Calendar.List">
>;
export type CalendarBinding = CalendarBindings[number];
export type ProviderCalendars = NonNullable<
  OperationResponse<"Integrations.Calendar.ListProviderCalendars">
>;
export type CalendarSyncRun = NonNullable<
  OperationResponse<"Integrations.Calendar.TriggerSync">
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
const calendarRoot = (workspaceId: string) =>
  `/workspaces/${encodeURIComponent(workspaceId)}/calendar`;
const binding = (integrationId: string) =>
  `/calendar-integrations/${encodeURIComponent(integrationId)}`;

export interface RepositoryLink {
  readonly id: string;
  readonly connectionId: string;
  readonly repository: string;
  /** False when the connection behind it can no longer run. */
  readonly listening: boolean;
  readonly events: readonly string[];
  readonly boardId: string | null;
  readonly syncStoppedReason: string | null;
  readonly importing: boolean;
  readonly importedCount: number;
  readonly importError: string | null;
  readonly importFinishedAt: string | null;
}

const repositories = (workspaceId: string) =>
  `/api/v1/workspaces/${encodeURIComponent(workspaceId)}/integrations/repositories`;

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
    /**
     * Moves an outgoing webhook to another address. The answer is the connection: the signing secret is unchanged and not
     * in it. The version the caller read makes a stale repeat a 412.
     */
    changeWebhookAddress(
      workspaceId: string,
      connectionId: string,
      url: string,
      expectedVersion: number,
    ) {
      return api.put<IntegrationConnection>(
        `${one(workspaceId, connectionId)}/webhook-address`,
        { url, expectedVersion },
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
    /** The workspace's calendar bindings with their sync health and conflicts. */
    calendarBindings(workspaceId: string) {
      return api.get<CalendarBindings>(
        `${calendarRoot(workspaceId)}/integrations`,
        QUIET,
      );
    },
    /** The calendars of the provider account behind a connection (the picker). */
    providerCalendars(workspaceId: string, connectionId: string) {
      return api.get<ProviderCalendars>(
        `${calendarRoot(workspaceId)}/connections/${encodeURIComponent(connectionId)}/calendars`,
        QUIET,
      );
    },
    /** Binds (or re-binds) a calendar to the connection: no token travels, the connection holds the grant. */
    linkCalendar(
      workspaceId: string,
      input: {
        connectionId: string;
        calendarId: string;
        syncDirection: string;
      },
    ) {
      return api.post<string>(
        `${calendarRoot(workspaceId)}/connections`,
        input,
        { ...QUIET, idempotencyKey: crypto.randomUUID() },
      );
    },
    /** Sync now: queues one run; a press while one runs answers that run. */
    syncCalendar(integrationId: string) {
      return api.post<CalendarSyncRun>(
        `${binding(integrationId)}/sync`,
        {},
        { ...QUIET, idempotencyKey: crypto.randomUUID() },
      );
    },
    unlinkCalendar(integrationId: string) {
      return api.delete<void>(binding(integrationId), QUIET);
    },
    /** The linked GitHub repositories and the event types each one delivers. */
    listRepositories(workspaceId: string) {
      return api.get<RepositoryLink[]>(repositories(workspaceId), QUIET);
    },
    linkRepository(
      workspaceId: string,
      input: { connectionId: string; repository: string },
    ) {
      return api.post<RepositoryLink>(repositories(workspaceId), input, {
        ...QUIET,
        idempotencyKey: crypto.randomUUID(),
      });
    },
    /** Null turns issue sync off. */
    setRepositorySync(
      workspaceId: string,
      repositoryId: string,
      boardId: string | null,
    ) {
      return api.put<RepositoryLink>(
        `${repositories(workspaceId)}/${encodeURIComponent(repositoryId)}/sync`,
        { boardId },
        QUIET,
      );
    },
    /** Imports the repository's issues into its board, in the background. */
    importRepositoryIssues(workspaceId: string, repositoryId: string) {
      return api.post<RepositoryLink>(
        `${repositories(workspaceId)}/${encodeURIComponent(repositoryId)}/import`,
        {},
        { ...QUIET, idempotencyKey: crypto.randomUUID() },
      );
    },
    unlinkRepository(workspaceId: string, repositoryId: string) {
      return api.delete<void>(
        `${repositories(workspaceId)}/${encodeURIComponent(repositoryId)}`,
        QUIET,
      );
    },
  };
}
