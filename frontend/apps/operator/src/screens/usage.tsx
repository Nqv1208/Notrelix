import { useRef, useState } from "react";
import { Button, Input } from "@notrelix/ui-web";
import { operatorApi } from "../api";
import { Field, Panel, ReasonDialog } from "../parts";

/**
 * The account's metered usage: recompute the totals from their sources, or correct one counted automation run. Both
 * only append to the usage ledger.
 */
export function Usage({
  accountId,
  onChanged,
}: {
  accountId: string;
  onChanged: () => Promise<void>;
}) {
  const [asked, setAsked] = useState<"repair" | "correct" | null>(null);
  const [execution, setExecution] = useState("");
  const [quantity, setQuantity] = useState("0");
  const [result, setResult] = useState("");
  // One id per correction asked: a second try after a lost answer repeats it instead of correcting twice.
  const operation = useRef<{ asked: string; id: string } | null>(null);

  const confirm = async (reason: string) => {
    if (asked === "repair") {
      const differences = await operatorApi.repairUsage(accountId, reason);
      setResult(
        differences.length === 0
          ? "Every total matches its source."
          : `${differences.length} total(s) corrected.`,
      );
    } else {
      const key = `${execution}:${quantity}:${reason}`;
      if (operation.current?.asked !== key)
        operation.current = { asked: key, id: crypto.randomUUID() };
      const correction = await operatorApi.correctUsage(
        accountId,
        execution.trim(),
        Number(quantity),
        reason,
        operation.current.id,
      );
      setResult(
        correction.outcome === "Unchanged"
          ? "That run already counts this quantity."
          : // "Repeated" is the same correction asked again: it is done.
            `The run counted ${correction.quantityBefore}, now ${correction.quantityAfter}.`,
      );
    }
    await onChanged();
  };

  return (
    <Panel title="Usage">
      <div className="flex gap-2">
        <Button variant="outline" size="sm" onClick={() => setAsked("repair")}>
          Recompute totals
        </Button>
        <Button variant="outline" size="sm" onClick={() => setAsked("correct")}>
          Correct a run
        </Button>
      </div>
      <p role="status" className="m-0 text-compact text-muted-foreground">
        {result}
      </p>
      <ReasonDialog
        open={asked === "repair"}
        title="Recompute usage totals"
        description="Monthly totals are set to the sum of the ledger and rule capacity to the rules that hold a slot. Nothing is deleted."
        confirmLabel="Recompute"
        onClose={() => setAsked(null)}
        onConfirm={confirm}
      />
      <ReasonDialog
        open={asked === "correct"}
        title="Correct a counted run"
        description={
          <div className="flex flex-col gap-3">
            <Field label="Execution id" htmlFor="usage-execution">
              <Input
                id="usage-execution"
                value={execution}
                onChange={(e) => setExecution(e.target.value)}
              />
            </Field>
            <Field label="Runs it should count" htmlFor="usage-quantity">
              <Input
                id="usage-quantity"
                type="number"
                min={0}
                step={1}
                value={quantity}
                onChange={(e) => setQuantity(e.target.value)}
              />
            </Field>
          </div>
        }
        confirmLabel="Correct run"
        onClose={() => setAsked(null)}
        onConfirm={confirm}
      />
    </Panel>
  );
}
