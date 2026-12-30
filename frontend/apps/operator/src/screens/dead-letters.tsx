import { useState } from "react";
import {
  Button,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@notrelix/ui-web";
import { operatorApi, type DeadLetter } from "../api";
import {
  ErrorNote,
  Loading,
  Page,
  ReasonDialog,
  dateTime,
  useLoad,
} from "../parts";

type Pending = { row: DeadLetter; action: "requeue" | "discard" } | null;

/**
 * Outbox messages whose retry budget is spent. The operator sees metadata and the masked failure text, never the
 * payload. A requeue keeps the event id, so a consumer that already took the effect does not repeat it; a discard keeps
 * the row as evidence. Both ask for a reason and are written to the audit trail.
 */
export function DeadLetters() {
  const { data, error, loading, reload } = useLoad(
    () => operatorApi.deadLetters(100),
    "all",
  );
  const [pending, setPending] = useState<Pending>(null);

  return (
    <Page
      title="Dead letters"
      lede="Outbox messages that ran out of retries, oldest first. Requeue gives one a fresh retry budget; discard settles it without delivering. Payloads are never shown."
    >
      <ErrorNote message={error} />
      {loading && !data ? <Loading /> : null}
      {data && data.length === 0 ? (
        <p className="m-0 text-body text-muted-foreground">
          No dead letters. Every outbox message is delivered or still retrying.
        </p>
      ) : null}
      {data && data.length > 0 ? (
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>Message</TableHead>
              <TableHead>Source</TableHead>
              <TableHead>Created</TableHead>
              <TableHead>Attempts</TableHead>
              <TableHead>Error</TableHead>
              <TableHead>Event</TableHead>
              <TableHead>
                <span className="sr-only">Actions</span>
              </TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {data.map((row) => (
              <TableRow key={row.id}>
                <TableCell>{row.messageName}</TableCell>
                <TableCell>{row.sourceContext}</TableCell>
                <TableCell>{dateTime(row.createdAt)}</TableCell>
                <TableCell>
                  {row.retryCount} of {row.maxRetries}
                </TableCell>
                <TableCell className="max-w-[280px] truncate">
                  {row.errorCode ? `${row.errorCode}: ` : ""}
                  {row.error}
                </TableCell>
                <TableCell className="font-mono">
                  {row.eventId.slice(0, 8)}
                </TableCell>
                <TableCell>
                  <div className="flex gap-2">
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() => setPending({ row, action: "requeue" })}
                    >
                      Requeue
                    </Button>
                    <Button
                      size="sm"
                      variant="destructive"
                      onClick={() => setPending({ row, action: "discard" })}
                    >
                      Discard
                    </Button>
                  </div>
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      ) : null}

      <ReasonDialog
        open={pending?.action === "requeue"}
        title={`Requeue ${pending?.row.messageName ?? ""}`}
        description="The message is delivered again with a fresh retry budget and the same event id. A consumer that already took the effect skips it."
        confirmLabel="Requeue"
        onClose={() => setPending(null)}
        onConfirm={async (reason) => {
          if (!pending) return;
          await operatorApi.requeueDeadLetter(pending.row.id, reason);
          await reload();
        }}
      />
      <ReasonDialog
        open={pending?.action === "discard"}
        title={`Discard ${pending?.row.messageName ?? ""}`}
        description="The message is settled without being delivered and stays as evidence. An ordered stream it blocked moves on."
        confirmLabel="Discard"
        destructive
        onClose={() => setPending(null)}
        onConfirm={async (reason) => {
          if (!pending) return;
          await operatorApi.discardDeadLetter(pending.row.id, reason);
          await reload();
        }}
      />
    </Page>
  );
}
