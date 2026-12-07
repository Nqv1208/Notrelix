import { toast } from "sonner";
import {
  describeWorkspaceFailure,
  type WorkspaceFailure,
} from "@notrelix/features-workspace/core";
import { currentEmailConfirmationRecovery } from "./email-confirmation-recovery";

/**
 * A precise failure toast (DESIGN.md §30.2, §34): the title says what did
 * not happen; the description is the producer's own rule or validation
 * message when it sent one, otherwise the copy's recovery hint.
 */
export function toastFailure(
  title: string,
  error: unknown,
  hint: string | ((failure: WorkspaceFailure) => string),
): WorkspaceFailure {
  const failure = describeWorkspaceFailure(error);
  // The Account is suspended: `AccountSuspensionBridge` already says so once for every refused write.
  if (failure.reason === "account-suspended") return failure;
  // Refused because the email is not confirmed: say so, whatever the page's
  // own "ask an owner" hint is, and offer to send the link again.
  const recovery =
    failure.reason === "email-not-confirmed"
      ? currentEmailConfirmationRecovery()
      : null;
  if (recovery) {
    toast.error(title, {
      description: recovery.description,
      action: { label: recovery.actionLabel, onClick: recovery.resend },
    });
    return failure;
  }
  const fieldMessage = Object.values(failure.fieldErrors).flat()[0] ?? null;
  const producerMessage =
    failure.kind === "rule" || failure.kind === "validation"
      ? ((failure.detail && failure.kind === "rule" ? failure.detail : null) ??
        fieldMessage ??
        failure.detail)
      : null;
  toast.error(title, {
    description:
      producerMessage ?? (typeof hint === "function" ? hint(failure) : hint),
  });
  return failure;
}

/**
 * A failure toast for a screen that names its refusals: `named` gives the fixed sentence of a refusal it knows
 * (the producer's English text is not shown for those), and any other failure, or one that carries a reason of
 * its own (email not confirmed, account suspended), takes the standard path.
 */
export function toastNamedFailure(
  title: string,
  error: unknown,
  named: (failure: WorkspaceFailure) => string | null,
  hint: string | ((failure: WorkspaceFailure) => string),
): WorkspaceFailure {
  const failure = describeWorkspaceFailure(error);
  const message = failure.reason ? null : named(failure);
  if (message) {
    toast.error(title, { description: message });
    return failure;
  }
  return toastFailure(title, error, hint);
}
