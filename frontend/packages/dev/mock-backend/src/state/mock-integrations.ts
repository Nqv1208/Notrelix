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
  readonly targetUrl: string | null;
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

export const INTEGRATION_CATALOG = [
  { provider: "google-calendar", configured: false },
  { provider: "slack", configured: true },
  { provider: "webhook", configured: true },
] as const;

export class MockIntegrations {
  private connections: StoredConnection[] = [];
  private sequence = 0;
  private deliverySequence = 0;
  private deliveries = new Map<string, StoredDelivery[]>();

  reset(): void {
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
