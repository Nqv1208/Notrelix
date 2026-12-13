import { useState } from "react";
import { PopoverTrigger } from "@notrelix/ui-web";
import type { ManualAutomationRunResult } from "@notrelix/work-management-core";
import { useManualAutomations } from "@notrelix/work-management-state";
import { useCardPopup, useCanEdit } from "./card-popup-context";
import { PanelBtn, PanelPopover, QuickBtn } from "./popup-ui";
import { PickerHead } from "./pickers/picker-bits";

/** The words of a press on Run, by what the server answered. */
function outcome(
  t: {
    readonly started: string;
    readonly skipped: string;
    readonly failures: Readonly<Record<string, string>>;
  },
  result: ManualAutomationRunResult,
): string {
  if (result.ok) return result.run.status === "skipped" ? t.skipped : t.started;
  return t.failures[result.reason] ?? t.failures.failed ?? "";
}

/**
 * Run automation: the manual rules of the card's board, one press runs one on this card as the person who presses it.
 * The button is absent when the board has no active manual rule or the card cannot be edited.
 */
export function PopupRunAutomation() {
  const { board, card, copy, readOnly } = useCardPopup();
  const canEdit = useCanEdit();
  const t = copy.shell.runAutomation;
  const [open, setOpen] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const manual = useManualAutomations(
    board.workspaceId,
    board.id,
    card.id,
    canEdit && readOnly === null,
  );
  if (!canEdit || manual.rules.length === 0) return null;

  const run = async (ruleId: string) => {
    setMessage(null);
    setMessage(outcome(t, await manual.run(ruleId)));
  };
  const close = () => {
    setOpen(false);
    setMessage(null);
  };

  return (
    <PanelPopover
      open={open}
      anchor={null}
      onOpenChange={(next) => (next ? setOpen(true) : close())}
      width={312}
      label={t.title}
      trigger={
        <PopoverTrigger asChild>
          <QuickBtn on={open} title={t.title} aria-haspopup="dialog">
            {t.button}
          </QuickBtn>
        </PopoverTrigger>
      }
    >
      <PickerHead title={t.title} onClose={close} />
      <ul className="m-0 flex list-none flex-col gap-1.5 p-0 pt-2">
        {manual.rules.map((rule) => (
          <li key={rule.id}>
            <PanelBtn
              className="w-full justify-start"
              disabled={manual.isRunning}
              onClick={() => void run(rule.id)}
            >
              {rule.name}
            </PanelBtn>
          </li>
        ))}
      </ul>
      {message ? (
        <p role="status" className="m-0 pt-2 text-[13px] text-muted-foreground">
          {message}
        </p>
      ) : null}
    </PanelPopover>
  );
}
