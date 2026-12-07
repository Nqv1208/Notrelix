import type {
  IntegrationCatalogDto,
  IntegrationDetailDto,
  IntegrationRowDto,
  IntegrationStatus,
  IntegrationsCopy,
  IntegrationsListDto,
} from "@notrelix/features-workspace/web";
import { formatCopy } from "@notrelix/features-workspace/web";
import type {
  DeliveryEntry,
  IntegrationConnection,
  IntegrationsOverview,
} from "./integrations-api";

/** The providers in the order the catalog lists them. */
const PROVIDERS = ["google-calendar", "slack", "webhook"] as const;
type ProviderKey = (typeof PROVIDERS)[number];

const isProvider = (value: string | null | undefined): value is ProviderKey =>
  PROVIDERS.includes(value as ProviderKey);

/** Time labels are Hanoi time, the way the rest of the page shows them. */
function timeLabel(iso: string | null | undefined, locale: string): string {
  if (!iso) return "";
  return new Intl.DateTimeFormat(locale, {
    timeZone: "Asia/Ho_Chi_Minh",
    day: "2-digit",
    month: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    hour12: false,
  }).format(new Date(iso));
}

const needsReauthorization = (connection: IntegrationConnection) =>
  connection.syncHealth === "reauthorization-required";

function connStatus(
  connection: IntegrationConnection,
  copy: IntegrationsCopy,
): IntegrationStatus {
  switch (connection.status) {
    case "paused":
      return { tone: "off", label: copy.real.status.paused };
    case "error":
      // An expired grant is not a failure of the connection itself: it needs a new authorization.
      return {
        tone: "warn",
        label: needsReauthorization(connection)
          ? copy.real.reauthStatus
          : copy.real.status.error,
      };
    default:
      return { tone: "ok", label: copy.real.status.active };
  }
}

/** Sync health is its own field, apart from the connection status: a valid grant can have a failing sync. */
function syncStatus(
  connection: IntegrationConnection,
  copy: IntegrationsCopy,
): IntegrationStatus {
  const health =
    connection.syncHealth ??
    (connection.status === "error" ? "failed" : "idle");
  switch (health) {
    case "failed":
      return { tone: "warn", label: copy.real.syncFailed };
    case "syncing":
      return { tone: "ok", label: copy.real.syncHealth.syncing };
    case "degraded":
    case "rate-limited":
    case "reauthorization-required":
    case "resync-required":
      return { tone: "warn", label: copy.real.syncHealth[health] };
  }
  if (connection.provider !== "webhook") {
    return { tone: "ok", label: copy.real.syncOauth };
  }
  return connection.lastSuccessAt
    ? { tone: "ok", label: copy.real.syncOk }
    : { tone: "off", label: copy.real.syncNever };
}

/** The product name of a provider key, or "" for one the page does not know. */
export function providerNameOf(
  provider: string | null | undefined,
  copy: IntegrationsCopy,
): string {
  return isProvider(provider) ? copy.real.providers[provider].name : "";
}

/** What the member reads when the provider's redirect lands back with `error`: refused consent or a failed exchange. */
export function authErrorMessage(
  error: string,
  copy: IntegrationsCopy,
): string {
  return error === "refused" ? copy.authRefused : copy.authFailed;
}

/** The redirect that asks the member to confirm another provider account: the provider and the two account names, or null for any other landing. */
export function accountChangeOf(
  search: {
    readonly error?: string | undefined;
    readonly provider?: string | undefined;
    readonly previous?: string | undefined;
    readonly next?: string | undefined;
  },
  copy: IntegrationsCopy,
): { provider: string; previous: string; next: string } | null {
  return search.error === "account-changed" &&
    search.provider &&
    search.previous &&
    search.next
    ? {
        provider: providerNameOf(search.provider, copy),
        previous: search.previous,
        next: search.next,
      }
    : null;
}

function rowOf(
  connection: IntegrationConnection,
  copy: IntegrationsCopy,
  locale: string,
  members: ReadonlyMap<string, string>,
): IntegrationRowDto {
  const provider = isProvider(connection.provider) ? connection.provider : null;
  const who =
    members.get(connection.connectedBy ?? "") ?? copy.real.unknownMember;
  return {
    key: connection.id ?? "",
    mono: provider ? copy.real.providers[provider].mono : "?",
    name: providerNameOf(connection.provider, copy),
    sub: `${copy.real.connectedBy} ${who} · ${timeLabel(connection.connectedAt, locale)}`,
    scope: { kind: "workspace", name: "" },
    conn: connStatus(connection, copy),
    sync: syncStatus(connection, copy),
    last: connection.lastSuccessAt
      ? timeLabel(connection.lastSuccessAt, locale)
      : copy.real.lastNever,
    lastSub: connection.lastError
      ? formatCopy(copy.real.lastError, {
          time: timeLabel(connection.lastErrorAt, locale),
        }) + ` · ${connection.lastError}`
      : "",
  };
}

function catalogOf(
  entry: { provider?: string | null; configured?: boolean },
  copy: IntegrationsCopy,
): IntegrationCatalogDto | null {
  if (!isProvider(entry.provider)) return null;
  const text = copy.real.providers[entry.provider];
  return {
    key: entry.provider,
    mono: text.mono,
    name: text.name,
    desc: text.desc,
    enterprise: false,
    provider: text.name,
    will: text.will.split("|"),
    wont: text.wont.split("|"),
    gate: null,
    configured: entry.configured === true,
  };
}

/** What a member who may not manage integrations sees: the page, no list. */
export function memberListOf(
  workspaceName: string,
  now: Date,
  locale: string,
): IntegrationsListDto {
  return {
    serverTime: now.toISOString(),
    updatedAt: timeLabel(now.toISOString(), locale),
    canManage: false,
    workspaceName,
    admins: [],
    rows: [],
    catalog: [],
    plan: { name: "free", account: "", workspaces: [] },
  };
}

export function listOf(
  overview: IntegrationsOverview,
  copy: IntegrationsCopy,
  options: {
    readonly workspaceName: string;
    readonly now: Date;
    readonly locale: string;
    readonly members: ReadonlyMap<string, string>;
  },
): IntegrationsListDto {
  return {
    serverTime: options.now.toISOString(),
    updatedAt: timeLabel(options.now.toISOString(), options.locale),
    canManage: true,
    workspaceName: options.workspaceName,
    admins: [],
    rows: (overview.connections ?? []).map((connection) =>
      rowOf(connection, copy, options.locale, options.members),
    ),
    catalog: (overview.catalog ?? [])
      .map((entry) => catalogOf(entry, copy))
      .filter((entry): entry is IntegrationCatalogDto => entry !== null),
    plan: { name: "free", account: "", workspaces: [] },
  };
}

/** What the detail page knows about a webhook's delivery log. */
export interface DeliveryLogInput {
  readonly rows: readonly DeliveryEntry[];
  readonly state: "ready" | "loading" | "error";
  readonly more: boolean;
  readonly moreBusy: boolean;
}

const failureClassLabel = (entry: DeliveryEntry, copy: IntegrationsCopy) =>
  (copy.real.delivery.failureClass as Record<string, string>)[
    entry.failureClass ?? ""
  ] ?? "";
const statusWhat = (entry: DeliveryEntry, copy: IntegrationsCopy) =>
  entry.responseStatusCode != null
    ? String(entry.responseStatusCode)
    : failureClassLabel(entry, copy);

/** How a delivery that is no longer waiting ended: received, never sent, or given up. */
export function settledResultOf(
  entry: DeliveryEntry,
  copy: IntegrationsCopy,
): { readonly text: string; readonly tone: "ok" | "warn" | "off" } {
  const text = copy.real.delivery;
  switch (entry.status) {
    case "Sent":
      return {
        text: formatCopy(text.received, { code: statusWhat(entry, copy) }),
        tone: "ok",
      };
    case "Skipped":
      return {
        text:
          (text.skip as Record<string, string>)[entry.skipReason ?? ""] ??
          text.notSent,
        tone: "off",
      };
    default:
      return {
        text: formatCopy(text.gaveUp, { what: statusWhat(entry, copy) }),
        tone: "warn",
      };
  }
}

type DeliveriesDto = NonNullable<IntegrationDetailDto["deliveries"]>;

/** The log's rows as the detail screen draws them: waiting (queued, retrying) apart from settled (sent, failed, skipped). */
export function deliveriesOf(
  log: DeliveryLogInput,
  copy: IntegrationsCopy,
  locale: string,
): DeliveriesDto {
  const text = copy.real.delivery;
  const waiting: DeliveriesDto["waiting"][number][] = [];
  const sent: DeliveriesDto["sent"][number][] = [];
  for (const entry of log.rows) {
    const base = {
      t: timeLabel(entry.createdAt, locale),
      ref: (entry.id ?? "").slice(0, 8),
      event: entry.eventType ?? "",
    };
    switch (entry.status) {
      case "Pending":
        waiting.push({ ...base, result: text.queued, next: "" });
        break;
      case "Retrying":
        waiting.push({
          ...base,
          result: formatCopy(text.attempt, {
            what: statusWhat(entry, copy),
            n: String(entry.attemptCount ?? 0),
          }),
          next: text.retrying,
        });
        break;
      default: {
        const settled = settledResultOf(entry, copy);
        sent.push({
          ...base,
          result: settled.text,
          ...(settled.tone === "ok"
            ? {}
            : {
                tone: settled.tone,
                next: settled.tone === "off" ? text.notSent : text.stopped,
              }),
        });
      }
    }
  }
  return {
    retryAt: "",
    waiting,
    sent,
    live: { state: log.state, more: log.more, moreBusy: log.moreBusy },
  };
}

export function detailOf(
  connection: IntegrationConnection,
  copy: IntegrationsCopy,
  options: {
    readonly now: Date;
    readonly locale: string;
    readonly members: ReadonlyMap<string, string>;
    /** The scopes the detail endpoint reports, when it has answered. */
    readonly scopes?: readonly string[];
    /** The webhook's delivery log, when this is a webhook. */
    readonly deliveries?: DeliveryLogInput;
  },
): IntegrationDetailDto {
  const provider = isProvider(connection.provider) ? connection.provider : null;
  const text = provider ? copy.real.providers[provider] : null;
  const name = text?.name ?? "";
  const who =
    options.members.get(connection.connectedBy ?? "") ??
    copy.real.unknownMember;
  const webhook = connection.provider === "webhook";
  const overview = [
    { k: copy.real.connectedBy, v: who },
    {
      k: copy.real.connectedAt,
      v: timeLabel(connection.connectedAt, options.locale),
    },
    ...(connection.providerAccountName
      ? [{ k: copy.real.account, v: connection.providerAccountName }]
      : []),
    ...(connection.targetUrl
      ? [{ k: copy.real.receivingAddress, v: connection.targetUrl }]
      : []),
    {
      k: copy.real.lastSuccess.replace("{{time}}", "").trim(),
      v: connection.lastSuccessAt
        ? timeLabel(connection.lastSuccessAt, options.locale)
        : copy.real.lastNever,
    },
    ...(options.scopes && options.scopes.length > 0
      ? [{ k: copy.real.scopes, v: options.scopes.join(", ") }]
      : []),
  ];
  return {
    key: connection.id ?? "",
    mono: text?.mono ?? "?",
    name,
    subtitle: text?.subtitle ?? "",
    kind: webhook ? "webhook" : "chat",
    updatedAt: timeLabel(options.now.toISOString(), options.locale),
    actions: {
      reauthorize: !webhook,
      disconnect: true,
      test: webhook,
      pause: true,
      paused: connection.status === "paused",
    },
    health: {
      conn: connStatus(connection, copy),
      sync: syncStatus(connection, copy),
    },
    overview,
    activity: [],
    callout: needsReauthorization(connection)
      ? {
          title: formatCopy(copy.real.reauthTitle, { name }),
          body: copy.real.reauthBody,
          hint: connection.providerAccountName
            ? formatCopy(copy.real.reauthHint, {
                account: connection.providerAccountName,
              })
            : null,
          cta: webhook ? null : copy.reauthorize,
        }
      : (connection.status === "error" || connection.syncHealth === "failed") &&
          connection.lastError
        ? {
            title: copy.real.errorTitle,
            body: formatCopy(copy.real.errorBody, {
              error: connection.lastError,
            }),
            hint: null,
            cta: webhook ? null : copy.reauthorize,
          }
        : null,
    pending: null,
    who: null,
    usedIn: [],
    perms: (text?.will.split("|") ?? []).map((t) => ({ t })),
    nots: (text?.wont.split("|") ?? []).map((t) => ({ t })),
    permNote: null,
    notNote: null,
    deliveries:
      webhook && options.deliveries
        ? deliveriesOf(options.deliveries, copy, options.locale)
        : null,
    config:
      webhook && connection.targetUrl
        ? {
            url: connection.targetUrl,
            event: copy.real.webhookEvents,
            scope: copy.real.webhookScope,
            secret: "••••••••••••",
          }
        : null,
    dedupe: [],
    disconnect: {
      intro: formatCopy(copy.real.disconnect.intro, { name }),
      stops: copy.real.disconnect.stops.split("|"),
      keeps: copy.real.disconnect.keeps.split("|"),
      note: copy.real.disconnect.note,
      foot: copy.real.disconnect.foot,
    },
  };
}
