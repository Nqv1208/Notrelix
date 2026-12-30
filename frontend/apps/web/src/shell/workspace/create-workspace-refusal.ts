import type { WorkspaceShellCopy } from "@notrelix/features-workspace/web";
import {
  BILLING_UNAVAILABLE_CODE,
  describeWorkspaceFailure,
  SEAT_UNAVAILABLE_RULE,
  SEATS_ON_HOLD_RULE,
  WORKSPACE_PLAN_LIMIT_CODE,
} from "@notrelix/features-workspace/core";

type Words = WorkspaceShellCopy["createWorkspace"];

/** The words the person sees for a refused create: what happened and what to do about it. */
export function createWorkspaceFailureText(
  error: unknown,
  words: Words,
): string {
  const failure = describeWorkspaceFailure(error);
  if (failure.reason === "email-not-confirmed")
    return words.errorEmailNotConfirmed;
  if (failure.errorCode === BILLING_UNAVAILABLE_CODE)
    return words.errorBillingUnavailable;
  if (failure.kind === "forbidden") return words.errorForbidden;
  if (failure.kind === "network") return words.errorOffline;
  if (failure.kind === "validation") return words.nameTooLong;
  return words.error;
}

/** What the plan refuses, in words that say who can change it; null when the plan is not the reason. */
export function createWorkspacePlanStop(
  error: unknown,
  words: Words,
): { title: string; description: string } | null {
  const failure = describeWorkspaceFailure(error);
  if (failure.errorCode === WORKSPACE_PLAN_LIMIT_CODE)
    return {
      title: words.planLimitTitle,
      description: words.planLimitDescription,
    };
  // The creator is the first member of the new workspace, so a create can also run out of seats.
  if (failure.ruleCode === SEAT_UNAVAILABLE_RULE)
    return {
      title: words.seatLimitTitle,
      description: words.seatLimitDescription,
    };
  if (failure.ruleCode === SEATS_ON_HOLD_RULE)
    return {
      title: words.seatsOnHoldTitle,
      description: words.seatsOnHoldDescription,
    };
  return null;
}
