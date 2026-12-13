import { useState } from "react";
import { PopoverTrigger } from "@notrelix/ui-web";
import {
  useItemCalendarLinks,
  usePushItemToCalendar,
} from "@notrelix/work-management-state";
import { useCardPopup, useCanEdit } from "./card-popup-context";
import { PanelBtn, PanelPopover, QuickBtn } from "./popup-ui";
import { PickerHead } from "./pickers/picker-bits";

/**
 * Calendar: which calendar bindings hold the card and which could take it. A press writes the card's title and due date to a
 * binding, which makes its event (or changes the one it has) and settles a conflict. Present only for a person the server tells
 * about bindings (who manages integrations) and who can edit the card; absent while the workspace has no binding that takes it.
 */
export function PopupCalendar() {
  const { board, card, copy, readOnly } = useCardPopup();
  const canEdit = useCanEdit();
  const t = copy.shell.calendar;
  const links = useItemCalendarLinks(card.id, board.workspaceId);
  const push = usePushItemToCalendar(card.id, board.workspaceId);
  const [open, setOpen] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const offered = links.filter(
    (link) => link.linked || link.direction !== "Pull",
  );
  if (!canEdit || readOnly !== null || offered.length === 0) return null;

  const holds = offered.some((link) => link.linked && !link.providerDeleted);
  const press = async (integrationId: string) => {
    setMessage(null);
    const result = await push.mutateAsync(integrationId);
    setMessage(
      result.ok
        ? t.done
        : (t.failures[result.reason as keyof typeof t.failures] ??
            t.failures.failed),
    );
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
      width={328}
      label={t.title}
      trigger={
        <PopoverTrigger asChild>
          <QuickBtn on={open} title={t.title} aria-haspopup="dialog">
            {holds ? t.linked : t.button}
          </QuickBtn>
        </PopoverTrigger>
      }
    >
      <PickerHead title={t.title} onClose={close} />
      <ul className="m-0 flex list-none flex-col gap-1.5 p-0 pt-2">
        {offered.map((link) => (
          <li
            key={link.integrationId}
            className="flex items-center justify-between gap-2"
          >
            <span className="min-w-0 truncate text-[13px]">
              {link.calendarId ?? t.title}
              {link.linked && link.providerDeleted ? (
                <span className="block text-[12px] text-muted-foreground">
                  {t.removed}
                </span>
              ) : null}
            </span>
            <PanelBtn
              disabled={push.isPending}
              onClick={() => void press(link.integrationId)}
            >
              {!link.linked ? t.add : link.providerDeleted ? t.again : t.update}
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
