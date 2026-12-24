import {
  Button,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@notrelix/ui-web";
import { operatorApi, type Projection, type ProjectionCheck } from "../api";
import {
  ErrorNote,
  Loading,
  Page,
  Panel,
  StatusBadge,
  dateTime,
  useLoad,
} from "../parts";

const TITLES: Record<string, string> = {
  "work-item-placements": "Work item placements",
  "daily-usage": "Daily usage",
};

/** The lag in the largest unit that says something: an operator compares it with minutes and hours, not seconds. */
function age(seconds: number): string {
  if (seconds < 60) return "under a minute";
  const units: [number, string][] = [
    [86_400, "day"],
    [3_600, "hour"],
    [60, "minute"],
  ];
  const [size, unit] = units.find(([s]) => seconds >= s)!;
  const count = Math.floor(seconds / size);
  return `${count} ${unit}${count === 1 ? "" : "s"}`;
}

function lagText(projection: Projection): string {
  const facts = projection.facts.reduce(
    (sum, f) => sum + f.waiting + f.deadLettered + f.notApplied,
    0,
  );
  return facts === 0
    ? "Every fact of the last 7 days is applied."
    : `${facts} ${facts === 1 ? "fact is" : "facts are"} not applied. The oldest was stored ${age(projection.lagSeconds)} ago.`;
}

function checkText(check: ProjectionCheck | null): string {
  if (!check) return "Not compared with its source yet.";
  const found =
    check.drifted === 0
      ? "no difference"
      : `${check.missing} missing, ${check.extra} extra and ${check.stale} misplaced rows in ${check.drifted} workspaces`;
  const repaired = check.repaired > 0 ? `, ${check.repaired} repaired` : "";
  const failed =
    check.failed > 0 ? `. ${check.failed} workspaces could not be compared` : "";
  return `Compared with the boards of ${check.workspaces} workspaces on ${dateTime(check.checkedAt)}: ${found}${repaired}${failed}.`;
}

/**
 * Whether the figures of Analytics can be trusted now. A projection is fed by facts from other contexts; this shows
 * which facts have not reached it and what the last comparison with the source found. Names, counts and times only.
 */
export function Projections() {
  const { data, error, loading, reload } = useLoad(
    () => operatorApi.projections(),
    "all",
  );

  return (
    <Page
      title="Projections"
      lede="Analytics figures are counted from copies that events keep current. A copy is lagging when a fact waits more than 5 minutes, stalled after an hour or when a fact is dead-lettered, and drifted when the daily comparison found rows that differ."
      actions={
        <Button variant="outline" size="sm" onClick={() => void reload()}>
          Refresh
        </Button>
      }
    >
      <ErrorNote message={error} />
      {loading && !data ? <Loading /> : null}
      {data?.map((projection) => (
        <Panel
          key={projection.name}
          title={TITLES[projection.name] ?? projection.name}
        >
          <div className="flex flex-wrap items-center gap-3">
            <StatusBadge status={projection.state} />
            <p className="m-0 text-body">{lagText(projection)}</p>
          </div>
          {projection.name === "work-item-placements" ? (
            <p className="m-0 text-compact text-muted-foreground">
              {checkText(projection.lastCheck)}
            </p>
          ) : null}
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>Fact</TableHead>
                <TableHead>Waiting</TableHead>
                <TableHead>Dead-lettered</TableHead>
                <TableHead>Sent, not applied</TableHead>
                <TableHead>Discarded</TableHead>
                <TableHead>Oldest</TableHead>
                <TableHead>Last applied</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {projection.facts.map((fact) => (
                <TableRow key={fact.messageName}>
                  <TableCell>{fact.messageName}</TableCell>
                  <TableCell>{fact.waiting}</TableCell>
                  <TableCell>
                    {fact.deadLettered > 0 ? (
                      <a className="underline" href="#/dead-letters">
                        {fact.deadLettered}
                      </a>
                    ) : (
                      0
                    )}
                  </TableCell>
                  <TableCell>{fact.notApplied}</TableCell>
                  <TableCell>{fact.discarded}</TableCell>
                  <TableCell>{dateTime(fact.oldestAt)}</TableCell>
                  <TableCell>{dateTime(fact.lastAppliedAt)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Panel>
      ))}
    </Page>
  );
}
