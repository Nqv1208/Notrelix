import { useRef, useState } from "react";
import {
  Button,
  Input,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@notrelix/ui-web";
import { operatorApi, type InvoiceDto } from "../api";
import {
  ErrorNote,
  Field,
  Panel,
  ReasonDialog,
  StatusBadge,
  dateTime,
  useLoad,
} from "../parts";

type Asked = { kind: "void" | "credit"; invoice: InvoiceDto };

const money = (amount: number, currency: string) =>
  new Intl.NumberFormat(undefined, { style: "currency", currency }).format(
    amount,
  );

/** The account's invoices, with the two corrections an operator may make: void an unpaid one, credit a paid one. */
export function Invoices({
  accountId,
  onChanged,
}: {
  accountId: string;
  onChanged: () => Promise<void>;
}) {
  const invoices = useLoad(() => operatorApi.invoices(accountId), accountId);
  const [asked, setAsked] = useState<Asked | null>(null);
  const [amount, setAmount] = useState("");
  // One id per correction asked: a second try after a lost answer repeats it instead of crediting twice.
  const operation = useRef<{ asked: string; id: string } | null>(null);

  const confirm = async (reason: string) => {
    if (!asked) return;
    const { kind, invoice } = asked;
    const key = `${kind}:${invoice.id}:${invoice.version}:${amount}:${reason}`;
    if (operation.current?.asked !== key)
      operation.current = { asked: key, id: crypto.randomUUID() };
    if (kind === "void") {
      await operatorApi.voidInvoice(
        accountId,
        invoice.id,
        reason,
        invoice.version,
        operation.current.id,
      );
    } else {
      await operatorApi.creditInvoice(
        accountId,
        invoice.id,
        Number(amount),
        reason,
        invoice.version,
        operation.current.id,
      );
    }
    await Promise.all([invoices.reload(), onChanged()]);
  };

  return (
    <Panel title="Invoices">
      <ErrorNote message={invoices.error} />
      <Table>
        <TableHeader>
          <TableRow>
            <TableHead>Number</TableHead>
            <TableHead>Issued</TableHead>
            <TableHead>Total</TableHead>
            <TableHead>Credited</TableHead>
            <TableHead>Status</TableHead>
            <TableHead />
          </TableRow>
        </TableHeader>
        <TableBody>
          {(invoices.data ?? []).map((i) => (
            <TableRow key={i.id}>
              <TableCell className="font-mono">{i.number}</TableCell>
              <TableCell>{dateTime(i.issuedAt)}</TableCell>
              <TableCell>{money(i.total, i.currency)}</TableCell>
              <TableCell>
                {i.credited > 0 ? money(i.credited, i.currency) : ""}
              </TableCell>
              <TableCell>
                <StatusBadge status={i.status} />
              </TableCell>
              <TableCell>
                {i.status === "Open" || i.status === "Uncollectible" ? (
                  <Button
                    variant="outline"
                    size="sm"
                    onClick={() => setAsked({ kind: "void", invoice: i })}
                  >
                    Void
                  </Button>
                ) : i.status === "Paid" && i.credited < i.total ? (
                  <Button
                    variant="outline"
                    size="sm"
                    onClick={() => {
                      setAmount("");
                      setAsked({ kind: "credit", invoice: i });
                    }}
                  >
                    Credit
                  </Button>
                ) : null}
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
      {invoices.data?.length === 0 ? (
        <p className="m-0 text-compact text-muted-foreground">No invoice.</p>
      ) : null}
      <ReasonDialog
        open={asked?.kind === "void"}
        title={`Void invoice ${asked?.invoice.number ?? ""}`}
        description="The invoice can no longer be paid. It stays in the tenant's list, marked void. This cannot be undone."
        confirmLabel="Void invoice"
        destructive
        onClose={() => setAsked(null)}
        onConfirm={confirm}
      />
      <ReasonDialog
        open={asked?.kind === "credit"}
        title={`Credit invoice ${asked?.invoice.number ?? ""}`}
        description={
          asked ? (
            <div className="flex flex-col gap-3">
              <p className="m-0">
                The amount goes to the customer's balance and their next invoice
                uses it. It is not refunded to the card and cannot be undone. At
                most{" "}
                {money(
                  asked.invoice.total - asked.invoice.credited,
                  asked.invoice.currency,
                )}
                .
              </p>
              <Field
                label={`Amount (${asked.invoice.currency})`}
                htmlFor="credit-amount"
              >
                <Input
                  id="credit-amount"
                  type="number"
                  min={0}
                  step="any"
                  max={asked.invoice.total - asked.invoice.credited}
                  value={amount}
                  onChange={(e) => setAmount(e.target.value)}
                />
              </Field>
            </div>
          ) : null
        }
        confirmLabel="Credit invoice"
        destructive
        onClose={() => setAsked(null)}
        onConfirm={confirm}
      />
    </Panel>
  );
}
