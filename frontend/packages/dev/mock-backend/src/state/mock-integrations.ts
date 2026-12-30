/**
 * The workspace's integration connections as the producer serves them
 * (`Integrations.Connections.*`, `Integrations.Webhooks.Connect`): the catalog
 * with whether each provider is configured, the connections with their status,
 * the member who connected them and the last success and error, and the
 * actions on them. Google Calendar is "not configured" here, the way a backend
 * without a client id and secret reports it; Slack is configured.
 */
export type ConnectionStatus = "active" | "paused" | "error";

export interface StoredConnection {
  readonly id: string;
  readonly provider: "google-calendar" | "slack" | "webhook";
  status: ConnectionStatus;
  readonly connectedBy: string;
  readonly connectedAt: string;
  lastSuccessAt: string | null;
  lastErrorAt: string | null;
  lastError: string | null;
  targetUrl: string | null;
  /** The account the provider reported (a Slack workspace name); null for a webhook. */
  providerAccountName: string | null;
  /** The scopes the provider granted: a Slack connection posts only with chat:write. */
  scopes: readonly string[];
  /** The aggregate version: it moves with every change, and a secret regeneration must state the one it read. */
  version: number;
}

/** One row of a webhook's delivery log, as `Integrations.Connections.ListDeliveries` serves it. */
export interface StoredDelivery {
  readonly id: string;
  readonly eventType: string;
  readonly status: "Pending" | "Retrying" | "Sent" | "Failed" | "Skipped";
  readonly attemptCount: number;
  readonly responseStatusCode: number | null;
  readonly failureClass: string | null;
  readonly skipReason: string | null;
  readonly createdAt: string;
  readonly updatedAt: string;
  readonly deliveredAt: string | null;
}

/** How a binding holds one item: the link, a provider removal, and the provider copy while it differs from Notrelix. */
export interface StoredCalendarLink {
  readonly itemId: string;
  providerDeleted: boolean;
  conflict: {
    readonly providerTitle: string | null;
    readonly providerDueDate: string | null;
    readonly detectedAt: string;
  } | null;
}

/** A calendar binding as `Integrations.Calendar.List` serves it. */
export interface StoredCalendarBinding {
  readonly id: string;
  readonly connectionId: string;
  readonly provider: "Google";
  calendarId: string;
  syncDirection: "Push" | "Pull" | "Both";
  syncStatus: "idle" | "syncing" | "failed" | "rate-limited";
  lastSyncedAt: string | null;
  linkedEventCount: number;
  version: number;
  /** The items the binding holds; a sync makes them, a test or a story seeds them. */
  links: StoredCalendarLink[];
}

export const INTEGRATION_CATALOG = [
  { provider: "google-calendar", configured: false },
  { provider: "slack", configured: true },
  { provider: "webhook", configured: true },
  // UC-INT-A02: announced, not connectable.
  {
    provider: "microsoft-onedrive-sharepoint",
    configured: false,
    comingSoon: true,
  },
  { provider: "microsoft-teams", configured: false, comingSoon: true },
  { provider: "power-bi", configured: false, comingSoon: true },
] as const;

export class MockIntegrations {
  private connections: StoredConnection[] = [];
  private sequence = 0;
  private deliverySequence = 0;
  private deliveries = new Map<string, StoredDelivery[]>();
  private bindings: StoredCalendarBinding[] = [];

  /** The calendars the mock provider account offers the picker. */
  readonly providerCalendars = [
    {
      id: "ketoan@minhan.vn",
      name: "ketoan@minhan.vn · Lịch chính",
      primary: true,
    },
    { id: "du-an-erp@minhan.vn", name: "du-an-erp@minhan.vn", primary: false },
  ] as const;

  calendarBindings(): readonly StoredCalendarBinding[] {
    return this.bindings;
  }

  findBinding(id: string): StoredCalendarBinding | undefined {
    return this.bindings.find((binding) => binding.id === id);
  }

  /** Binds once per connection; a repeat applies the calendar and direction and keeps the binding. */
  bindCalendar(
    connectionId: string,
    calendarId: string,
    syncDirection: StoredCalendarBinding["syncDirection"],
  ): StoredCalendarBinding {
    const existing = this.bindings.find(
      (binding) => binding.connectionId === connectionId,
    );
    if (existing) {
      existing.calendarId = calendarId;
      existing.syncDirection = syncDirection;
      existing.version += 1;
      return existing;
    }
    const binding: StoredCalendarBinding = {
      id: `00000000-0000-7000-8000-${String(this.bindings.length + 1).padStart(8, "0")}ca1d`,
      connectionId,
      provider: "Google",
      calendarId,
      syncDirection,
      syncStatus: "idle",
      lastSyncedAt: null,
      linkedEventCount: 0,
      version: 1,
      links: [],
    };
    this.bindings.push(binding);
    return binding;
  }

  /** The binding holds the item (a sync made the link); a repeat keeps the link and replaces what the provider copy holds. */
  holdItem(
    bindingId: string,
    itemId: string,
    conflict: StoredCalendarLink["conflict"] = null,
  ): StoredCalendarLink | undefined {
    const binding = this.findBinding(bindingId);
    if (!binding) return undefined;
    let link = binding.links.find((entry) => entry.itemId === itemId);
    if (!link) {
      link = { itemId, providerDeleted: false, conflict: null };
      binding.links.push(link);
      binding.linkedEventCount = binding.links.filter(
        (entry) => !entry.providerDeleted,
      ).length;
    }
    link.conflict = conflict;
    return link;
  }

  /** Unlinking the last binding of a connection revokes the connection, as the producer does. */
  unlinkCalendar(id: string): boolean {
    const binding = this.findBinding(id);
    if (!binding) return false;
    this.bindings = this.bindings.filter((entry) => entry.id !== id);
    this.remove(binding.connectionId);
    return true;
  }

  reset(): void {
    this.bindings = [];
    this.connections = [];
    this.sequence = 0;
    this.deliverySequence = 0;
    this.deliveries.clear();
  }

  /** Newest first, the way the producer serves the log. */
  deliveriesOf(connectionId: string): readonly StoredDelivery[] {
    return this.deliveries.get(connectionId) ?? [];
  }

  /** A test delivery the receiver answered 200 to. */
  logTestDelivery(connectionId: string, at: string): string {
    this.deliverySequence += 1;
    const id = `00000000-0000-7000-8000-${String(this.deliverySequence).padStart(8, "0")}d001`;
    this.deliveries.set(connectionId, [
      {
        id,
        eventType: "notrelix.test",
        status: "Sent",
        attemptCount: 1,
        responseStatusCode: 200,
        failureClass: null,
        skipReason: null,
        createdAt: at,
        updatedAt: at,
        deliveredAt: at,
      },
      ...this.deliveriesOf(connectionId),
    ]);
    return id;
  }

  list(): readonly StoredConnection[] {
    return this.connections;
  }

  find(id: string): StoredConnection | undefined {
    return this.connections.find((connection) => connection.id === id);
  }

  add(
    provider: StoredConnection["provider"],
    connectedBy: string,
    connectedAt: string,
    targetUrl: string | null,
  ): StoredConnection {
    this.sequence += 1;
    const connection: StoredConnection = {
      id: `00000000-0000-7000-8000-${String(this.sequence).padStart(12, "0")}`,
      provider,
      status: "active",
      connectedBy,
      connectedAt,
      lastSuccessAt: null,
      lastErrorAt: null,
      lastError: null,
      targetUrl,
      providerAccountName: provider === "slack" ? "Acme Slack" : null,
      scopes: provider === "slack" ? ["chat:write", "channels:read"] : [],
      version: 1,
    };
    this.connections.push(connection);
    return connection;
  }

  remove(id: string): boolean {
    this.deliveries.delete(id);
    const before = this.connections.length;
    this.connections = this.connections.filter(
      (connection) => connection.id !== id,
    );
    return this.connections.length < before;
  }
}
