import {
  Button,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@notrelix/ui-web";
import { operatorApi, type AutomationCount } from "../api";
import {
  ErrorNote,
  Loading,
  Page,
  Panel,
  StatusBadge,
  age,
  useLoad,
} from "../parts";

const FAILURES: Record<string, string> = {
  target_gone: "Item, group or board is gone",
  permission_revoked: "Runner lost its permission",
  invalid_configuration: "Rule cannot run as written",
  rule_inactive: "Rule was switched off",
  target_rejected: "Target refused the action",
  outcome_unknown: "Outcome unknown",
  transient: "Technical failure, attempts used up",
  unclassified: "Not classified",
};

const STOPS: Record<string, string> = {
  runner_gone: "Runner left or was suspended",
  runner_not_permitted: "Runner lost its permission",
  target_gone: "Item, group or board is gone",
  board_archived: "Board was archived",
  repeated_failures: "Failed too many times in a row",
  other: "Other reason",
};

const runs = (count: number) => (count === 1 ? "1 run" : `${count} runs`);

function Counts({
  label,
  names,
  counts,
}: {
  label: string;
  names: Record<string, string>;
  counts: readonly AutomationCount[];
}) {
  if (counts.length === 0) return null;
  return (
    <Table tabIndex={0} aria-label={label}>
      <TableHeader>
        <TableRow>
          <TableHead>Reason</TableHead>
          <TableHead>Count</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {counts.map(({ code, count }) => (
          <TableRow key={code}>
            <TableCell className="whitespace-normal">
              {names[code] ?? code}
            </TableCell>
            <TableCell>{count}</TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
  );
}

/** Whether the rules of all tenants run in time, why runs fail and why rules were stopped. Counts and ages only. */
export function Automation() {
  const { data, error, loading, reload } = useLoad(
    () => operatorApi.automationHealth(),
    "all",
  );
  const finished = data ? data.succeeded + data.failed : 0;

  return (
    <Page
      title="Automation"
      lede="A rule that fires adds a run to the queue. The queue is lagging when a run waits or stays unfinished for more than 5 minutes and stalled after an hour. The worker writes the same change to its log, where your monitoring can pick it up."
      actions={
        <Button variant="outline" size="sm" onClick={() => void reload()}>
          Refresh
        </Button>
      }
    >
      <ErrorNote message={error} />
      {loading && !data ? <Loading /> : null}
      {data ? (
        <>
          <Panel title="Queue">
            <div className="flex flex-wrap items-center gap-3">
              <StatusBadge status={data.state} />
              <p className="m-0 text-body">
                {data.queued === 0
                  ? "No run waits."
                  : `${runs(data.queued)} waiting, the oldest for ${age(data.queuedSeconds)}.`}{" "}
                {data.running === 0
                  ? "No run is in progress."
                  : `${runs(data.running)} in progress, the oldest for ${age(data.runningSeconds)}.`}
              </p>
            </div>
          </Panel>
          <Panel title="Failures in the last 24 hours">
            <p className="m-0 text-body">
              {finished === 0
                ? "No run has finished."
                : `${data.failed} of ${runs(finished)} failed (${Math.round((100 * data.failed) / finished)}%).`}
            </p>
            <Counts
              label="Failed runs by reason"
              names={FAILURES}
              counts={data.failures}
            />
          </Panel>
          <Panel title="Rules stopped by the platform">
            {data.stoppedRules.length === 0 ? (
              <p className="m-0 text-body">No rule is stopped.</p>
            ) : (
              <p className="m-0 text-compact text-muted-foreground">
                Each owner sees the reason on the rule and can switch it on
                again.
              </p>
            )}
            <Counts
              label="Stopped rules by reason"
              names={STOPS}
              counts={data.stoppedRules}
            />
          </Panel>
        </>
      ) : null}
    </Page>
  );
}
