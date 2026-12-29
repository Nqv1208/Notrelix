import type { SectionState } from "../home/home-models";

/** One audit row as the screen draws it; the host resolves the actor's name and the time text. */
export interface AuditViewRow {
  readonly id: string;
  /** "10/12 · 09:41". */
  readonly time: string;
  readonly actor: string;
  /** The audit action name, for example `MemberRoleChanged`. */
  readonly action: string;
  /** What the row is about, for example "Workspace member"; `null` leaves it out. */
  readonly target: string | null;
  /** A second line under the action, for example the rule's name and the reason the platform stopped it; `null` leaves it out. */
  readonly detail?: string | null;
  readonly outcome: "succeeded" | "denied" | "other";
  /** The producer's outcome word, drawn when it is neither of the two known ones. */
  readonly outcomeText: string;
}

export interface AuditData {
  readonly rows: readonly AuditViewRow[];
  readonly hasMore: boolean;
  readonly isFetchingMore: boolean;
  readonly isMoreError: boolean;
}

export type AuditPeriod = "all" | "7d" | "30d" | "90d";
export type AuditOutcomeFilter = "all" | "Succeeded" | "Denied";

export interface AuditFilterState {
  /** A member's user id; `""` = everyone. */
  readonly actor: string;
  readonly outcome: AuditOutcomeFilter;
  readonly period: AuditPeriod;
}

export const NO_AUDIT_FILTER: AuditFilterState = {
  actor: "",
  outcome: "all",
  period: "all",
};

export function isAuditFiltered(filter: AuditFilterState): boolean {
  return (
    filter.actor !== "" || filter.outcome !== "all" || filter.period !== "all"
  );
}

export interface AuditActorOption {
  readonly userId: string;
  readonly name: string;
}

/** What the Owner's export is doing: nothing, running, or refused. */
export type AuditExportState =
  "idle" | "pending" | "failed" | "too-large" | "forbidden";

export type AuditState = SectionState<AuditData>;

/** "MemberRoleChanged" -> "Member role changed": the audit vocabulary is technical, so it is spelled out, not translated. */
export function humanizeAuditAction(action: string): string {
  const words = action
    .replace(/([a-z0-9])([A-Z])/g, "$1 $2")
    .replace(/([A-Z]+)([A-Z][a-z])/g, "$1 $2")
    .trim()
    .toLowerCase();
  return words.charAt(0).toUpperCase() + words.slice(1);
}

/** The days a period reaches back; `null` = no start. */
export function periodDays(period: AuditPeriod): number | null {
  return period === "7d"
    ? 7
    : period === "30d"
      ? 30
      : period === "90d"
        ? 90
        : null;
}
