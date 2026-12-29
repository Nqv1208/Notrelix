/**
 * Why the account's plan refused a request: the `planReason` member of the problem response, the same word on every
 * route. A refusal without it is not about the plan: "you are not allowed" carries none, so a page never offers an
 * upgrade for a missing permission.
 */
export type PlanRefusal =
  /** The plan does not include this at all. */
  | "not_included"
  /** The plan includes it and all of it is in use. */
  | "limit_reached"
  /** The account takes no new people for now. */
  | "on_hold"
  /** Billing could not say what the plan allows; the same request may work in a moment. */
  | "unavailable";

const PLAN_REFUSALS: readonly string[] = [
  "not_included",
  "limit_reached",
  "on_hold",
  "unavailable",
] satisfies readonly PlanRefusal[];

/** Reads the plan's reason from any thrown value (usually an `AppError`); null for every other failure. */
export function planRefusalOf(error: unknown): PlanRefusal | null {
  const details = (error as { details?: unknown } | null | undefined)?.details;
  if (!details || typeof details !== "object") return null;
  const reason = (details as { planReason?: unknown }).planReason;
  return typeof reason === "string" && PLAN_REFUSALS.includes(reason)
    ? (reason as PlanRefusal)
    : null;
}
