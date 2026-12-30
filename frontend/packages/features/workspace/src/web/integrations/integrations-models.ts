import type { BillingLink } from "../billing/billing-models";

/** What the Integrations surfaces read (the producer's `Integrations.*` contract is composed into them by the web app). Free-text lines arrive composed; time labels are Hanoi time. */
export type IntegrationTone = "ok" | "warn" | "off";
export interface IntegrationStatus {
  readonly tone: IntegrationTone;
  readonly label: string;
  readonly note?: string;
}
export interface IntegrationRowDto {
  readonly key: string;
  readonly mono: string;
  readonly name: string;
  readonly sub: string;
  readonly scope: {
    readonly kind: "workspace" | "board";
    readonly name: string;
  };
  readonly conn: IntegrationStatus;
  readonly sync: IntegrationStatus;
  readonly last: string;
  readonly lastSub: string;
}
export interface IntegrationCatalogDto {
  readonly key: string;
  readonly mono: string;
  readonly name: string;
  readonly desc: string;
  readonly enterprise: boolean;
  readonly provider: string;
  readonly will: readonly string[];
  readonly wont: readonly string[];
  readonly gate: { can: readonly string[]; alsoHas: readonly string[] } | null;
  /** False when the provider has no client id and secret in configuration: it cannot be connected. Absent means connectable. */
  readonly configured?: boolean;
  /** True for a provider that is announced and has no adapter yet: its card has no Connect button. */
  readonly comingSoon?: boolean;
  /** A new connection of this provider has no room; one already connected is reauthorized and is not blocked. */
  readonly blocked?: boolean;
}
export interface IntegrationsListDto {
  readonly serverTime: string;
  readonly updatedAt: string;
  readonly canManage: boolean;
  readonly workspaceName: string;
  readonly admins: readonly string[];
  readonly rows: readonly IntegrationRowDto[];
  readonly catalog: readonly IntegrationCatalogDto[];
  readonly plan: {
    name: "free" | "pro" | "business" | "enterprise";
    account: string;
    workspaces: readonly string[];
  };
  /** The workspace holds as many connections as its plan allows. `plansLink`: this person may see billing. */
  readonly full?: { readonly plansLink: boolean };
}
export interface IntegrationDetailDto {
  readonly key: string;
  readonly mono: string;
  readonly name: string;
  readonly subtitle: string;
  readonly kind: "storage" | "chat" | "webhook";
  readonly updatedAt: string;
  readonly actions: {
    readonly reauthorize: boolean;
    readonly disconnect: boolean;
    readonly test: boolean;
    readonly pause: boolean;
    readonly paused: boolean;
  };
  readonly health: {
    readonly conn: IntegrationStatus;
    readonly sync: IntegrationStatus;
  };
  readonly overview: readonly { k: string; v: string; sub?: string }[];
  readonly activity: readonly { t: string; text: string; ref: string | null }[];
  readonly callout: {
    title: string;
    body: string;
    hint: string | null;
    cta: string | null;
  } | null;
  readonly pending: {
    title: string;
    sub: string;
    note: string;
    boardId: string;
  } | null;
  readonly who: string | null;
  readonly usedIn: readonly { title: string; sub: string }[];
  readonly perms: readonly { t: string; sub?: string }[];
  readonly nots: readonly { t: string }[];
  readonly permNote: string | null;
  readonly notNote: string | null;
  readonly deliveries: {
    readonly retryAt: string;
    readonly waiting: readonly {
      t: string;
      ref: string;
      result: string;
      next: string;
      event?: string;
    }[];
    readonly sent: readonly {
      t: string;
      ref: string;
      result: string;
      /** Sent rows read as success; a failed or skipped delivery says otherwise. */
      tone?: IntegrationTone;
      event?: string;
      next?: string;
    }[];
    /** Only the live delivery log sets this (a drawn fixture leaves it out): whether the log is loading, failed to load, or has older rows. */
    readonly live?: {
      readonly state: "ready" | "loading" | "error";
      readonly more: boolean;
      readonly moreBusy: boolean;
    };
  } | null;
  readonly config: {
    url: string;
    event: string;
    scope: string;
    secret: string;
  } | null;
  readonly dedupe: readonly string[];
  readonly disconnect: {
    intro: string;
    stops: readonly string[];
    keeps: readonly string[];
    note: string;
    foot: string;
    /** The live impact of a disconnect, when the impact read has answered or is still running. Absent on a drawn fixture. */
    readonly impact?: DisconnectImpactState;
  } | null;
  /** The live reads behind the Activity list, the Used-in list and the runs-as box. Absent on a drawn fixture. */
  readonly live?: DetailLiveReads;
}

/** A live panel's read: still loading, failed, refused to this member, or answered. */
export type LiveState = "loading" | "ready" | "error" | "denied";

/** The disconnect impact: what stops and what stays, as the dialog says it. Counts are already composed into lines. */
export interface DisconnectImpactState {
  readonly state: LiveState;
  /** What stops, one line per count that is not zero. */
  readonly stops: readonly string[];
  /** What stays, one line per kind that is not zero. */
  readonly keeps: readonly string[];
}

export interface DetailLiveReads {
  readonly activity: LiveState;
  readonly usedBy: LiveState;
  /** The people the rules run as, one line each: the name and the rules that run as them. */
  readonly runsAs: readonly { readonly who: string; readonly rules: string }[];
}

export interface IntegrationsLinks {
  readonly list: BillingLink;
  readonly detail: (key: string) => BillingLink;
  readonly billing: BillingLink;
  /** The automation settings of a board (where a held run is reopened). */
  readonly automation: ((boardId: string) => BillingLink) | null;
}

/**
 * The banner a member sees: who to ask. The admin names are joined with the language's own "or" (so no hard-coded
 * joiner); with no name to give, the line asks "a workspace admin" instead of leaving a hole.
 */
export function memberInfoText(
  copy: { memberInfo: string; memberInfoNoAdmin: string },
  admins: readonly string[],
  locale = "en",
): string {
  const names = admins.filter((name) => name.trim() !== "");
  if (names.length === 0) return copy.memberInfoNoAdmin;
  const list = new Intl.ListFormat(locale, {
    style: "long",
    type: "disjunction",
  }).format(names);
  return copy.memberInfo.replace("{{names}}", list);
}
