import { fillCopy } from "./board-settings-format";
import type { WorkspaceRulesCopy } from "./workspace-rules.copy";

/**
 * The backend records why it turned a rule off as a fixed English sentence. The page words the ones it knows
 * in the person's language, with the next step, and shows any other reason as the backend sent it.
 */
const KNOWN: Readonly<
  Record<string, keyof WorkspaceRulesCopy["disabledReasons"]>
> = {
  "The rule's executor was removed from the workspace.": "executorRemoved",
  "The rule's executor was suspended in the workspace.": "executorSuspended",
  "The rule's executor was demoted in the workspace.": "executorDemoted",
  "The rule's executor no longer has permission to perform the action.":
    "executorForbidden",
  "The rule's target no longer exists or is not visible to its executor.":
    "targetGone",
  "The rule has no executor and cannot run; recreate it.": "noExecutor",
  "The rule's board was archived.": "boardArchived",
};

const REPEATED = /^Disabled after (\d+) consecutive failed executions\.$/;

export function disabledReasonText(
  copy: WorkspaceRulesCopy,
  reason: string,
): string {
  const known = KNOWN[reason];
  if (known) return copy.disabledReasons[known];
  const repeated = REPEATED.exec(reason);
  if (repeated)
    return fillCopy(copy.disabledReasons.repeatedFailures, {
      count: repeated[1] ?? "",
    });
  return reason;
}
