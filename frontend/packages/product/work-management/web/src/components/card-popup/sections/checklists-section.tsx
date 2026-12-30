import { useEffect, useRef, useState } from "react";
import {
  ArrowDown,
  ArrowUp,
  ArrowUpRight,
  Check,
  MoreHorizontal,
  Trash2,
} from "lucide-react";
import {
  Button,
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
  cn,
} from "@notrelix/ui-web";
import {
  isPendingChecklistId,
  listProgress,
  personInitials,
  type Checklist,
} from "@notrelix/work-management-core";
import {
  SortableList,
  SortableRow,
} from "../../board-settings/board-settings-sortable";
import type { ItemChecklistsModel } from "../../checklists/item-checklists.model";
import { useChecklistCopy } from "../../checklists/use-checklist-copy";
import { fillSheetCopy } from "../../card-detail/item-sheet.copy";
import { fillPopupCopy } from "../card-popup.copy";
import { useCardPopup } from "../card-popup-context";
import {
  ItemAssignButton,
  ItemDueButton,
  itemDueText,
} from "./checklist-item-controls";
import { takeChecklistRequest } from "./checklist-focus";
import {
  IconBtn,
  PanelBtn,
  PersonMark,
  PopSection,
  SECTION_ICONS,
  SectionHead,
  SmallBtn,
} from "../popup-ui";

/** Failure with Retry, version conflict and the undo bar of the checklist writes. */
function Notices({ model }: { model: ItemChecklistsModel }) {
  const copy = useChecklistCopy();
  const { failure, conflict, pendingDelete } = model;
  if (!failure && !conflict && !pendingDelete) return null;
  const box =
    "flex items-center gap-2.5 rounded-[10px] px-3 py-2.5 text-[13.5px]";
  return (
    <div className="flex flex-col gap-2 pt-4 pr-6 pl-[60px]">
      {failure ? (
        <div
          role="alert"
          className={cn(box, "bg-danger-subtle text-foreground")}
        >
          <span className="flex-1">
            {failure.op.text
              ? fillSheetCopy(copy.failed, { name: failure.op.text })
              : copy.failedList}
          </span>
          <Button
            type="button"
            size="sm"
            variant="outline"
            onClick={model.retry}
          >
            {copy.retry}
          </Button>
          <Button
            type="button"
            size="sm"
            variant="ghost"
            onClick={model.discard}
          >
            {copy.discard}
          </Button>
        </div>
      ) : null}
      {conflict ? (
        <div
          role="status"
          className={cn(box, "bg-brand-subtle text-foreground")}
        >
          <span className="flex-1">{copy.conflict}</span>
          <Button
            type="button"
            size="sm"
            variant="ghost"
            onClick={model.dismissConflict}
          >
            {copy.dismiss}
          </Button>
        </div>
      ) : null}
      {pendingDelete ? (
        <div role="status" className={cn(box, "bg-foreground text-background")}>
          <span className="flex-1">
            {fillSheetCopy(copy.deleted, { name: pendingDelete.text })}
          </span>
          <button
            type="button"
            onClick={model.undo}
            className="cursor-pointer border-0 bg-transparent p-0 font-semibold text-inherit underline focus-visible:outline-2 focus-visible:outline-primary"
          >
            {copy.undo}
          </button>
        </div>
      ) : null}
    </div>
  );
}

/** A text box that grows in place: Enter saves, Escape closes, leaving saves typed text. */
function InlineText({
  label,
  placeholder,
  initial = "",
  keepOpen,
  onSubmit,
  onClose,
}: {
  label: string;
  placeholder?: string;
  initial?: string;
  keepOpen?: boolean;
  onSubmit: (text: string) => void;
  onClose: () => void;
}) {
  const [draft, setDraft] = useState(initial);
  const ref = useRef<HTMLInputElement>(null);
  const done = useRef(false);
  useEffect(() => {
    ref.current?.focus();
  }, []);
  const submit = () => {
    const text = draft.trim();
    if (!text) return false;
    if (text !== initial.trim()) onSubmit(text);
    return true;
  };
  return (
    <input
      ref={ref}
      type="text"
      data-popup-esc=""
      value={draft}
      maxLength={200}
      aria-label={label}
      placeholder={placeholder}
      onChange={(event) => setDraft(event.target.value)}
      onKeyDown={(event) => {
        if (event.key === "Escape") {
          event.preventDefault();
          event.stopPropagation();
          done.current = true;
          onClose();
        } else if (event.key === "Enter" && !event.nativeEvent.isComposing) {
          event.preventDefault();
          if (!submit()) return;
          if (keepOpen) setDraft("");
          else {
            done.current = true;
            onClose();
          }
        }
      }}
      onBlur={() => {
        if (done.current) return;
        done.current = true;
        submit();
        onClose();
      }}
      className="box-border h-8 min-w-0 flex-1 rounded-[8px] border border-primary bg-popover px-2.5 text-base md:text-sm text-foreground ring-[3px] ring-brand-subtle outline-none placeholder:text-meta-foreground"
    />
  );
}

/**
 * The new-item box: the text, Add and Cancel, and beside them who the item goes to and when it is due.
 * Enter adds and stays open for the next item; Escape and Cancel close it; leaving the box saves what was
 * typed, except when focus only moves to one of its own pickers.
 */
function ItemComposer({
  label,
  placeholder,
  addLabel,
  cancelLabel,
  withAssign,
  withDue,
  onSubmit,
  onClose,
}: {
  label: string;
  placeholder: string;
  addLabel: string;
  cancelLabel: string;
  withAssign: boolean;
  withDue: boolean;
  onSubmit: (
    text: string,
    extras: { assigneeId: string | null; dueAt: string | null },
  ) => void;
  onClose: () => void;
}) {
  const [draft, setDraft] = useState("");
  const [assigneeId, setAssigneeId] = useState<string | null>(null);
  const [dueAt, setDueAt] = useState<string | null>(null);
  const box = useRef<HTMLDivElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const done = useRef(false);
  useEffect(() => {
    input.current?.focus();
  }, []);
  const submit = () => {
    const text = draft.trim();
    if (!text) return false;
    onSubmit(text, { assigneeId, dueAt });
    setDraft("");
    setAssigneeId(null);
    setDueAt(null);
    return true;
  };
  const close = () => {
    done.current = true;
    onClose();
  };
  const shape = {
    title: draft,
    assigneeId: assigneeId ?? undefined,
    dueAt: dueAt ?? undefined,
  };
  return (
    <div
      ref={box}
      className="flex w-full flex-col gap-2"
      onBlur={(event) => {
        const next = event.relatedTarget as HTMLElement | null;
        // Focus moving to a button of the box or into one of its pickers is not leaving it.
        if (
          next &&
          (box.current?.contains(next) ||
            next.closest("[data-slot=popover-content],[role=dialog]"))
        )
          return;
        if (done.current) return;
        done.current = true;
        submit();
        onClose();
      }}
    >
      <input
        ref={input}
        type="text"
        data-popup-esc=""
        value={draft}
        maxLength={200}
        aria-label={label}
        placeholder={placeholder}
        onChange={(event) => setDraft(event.target.value)}
        onKeyDown={(event) => {
          if (event.key === "Escape") {
            event.preventDefault();
            event.stopPropagation();
            close();
          } else if (event.key === "Enter" && !event.nativeEvent.isComposing) {
            event.preventDefault();
            submit();
          }
        }}
        className="box-border h-9 w-full min-w-0 rounded-[8px] border border-primary bg-popover px-2.5 text-[14px] text-foreground ring-[3px] ring-brand-subtle outline-none placeholder:text-meta-foreground"
      />
      <div className="flex flex-wrap items-center gap-2">
        <PanelBtn
          variant="primary"
          small
          disabled={draft.trim() === ""}
          onClick={() => {
            if (submit()) input.current?.focus();
          }}
        >
          {addLabel}
        </PanelBtn>
        <SmallBtn className="max-md:h-11" onClick={close}>
          {cancelLabel}
        </SmallBtn>
        <span className="ml-auto flex items-center gap-1">
          {withAssign ? (
            <ItemAssignButton labelled item={shape} onAssign={setAssigneeId} />
          ) : null}
          {withDue ? (
            <ItemDueButton labelled item={shape} onDue={setDueAt} />
          ) : null}
        </span>
      </div>
    </div>
  );
}

/** Move up / Move down, for the keyboard and for touch; dragging does the same for items. */
function MoveMenu({
  label,
  index,
  count,
  onMove,
}: {
  label: string;
  index: number;
  count: number;
  onMove: (toIndex: number) => void;
}) {
  const t = useCardPopup().copy.related.checklists;
  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <IconBtn small aria-label={label} title={label}>
          <MoreHorizontal aria-hidden="true" className="size-4" />
        </IconBtn>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end">
        <DropdownMenuItem
          disabled={index === 0}
          onSelect={() => onMove(index - 1)}
        >
          <ArrowUp aria-hidden="true" />
          {t.moveUp}
        </DropdownMenuItem>
        <DropdownMenuItem
          disabled={index === count - 1}
          onSelect={() => onMove(index + 1)}
        >
          <ArrowDown aria-hidden="true" />
          {t.moveDown}
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}

function ChecklistBlock({
  list,
  model,
  writable,
  startAdding,
  index,
  count,
}: {
  list: Checklist;
  /** The place of this list among the card's lists. */
  index: number;
  count: number;
  model: ItemChecklistsModel;
  writable: boolean;
  /** The list this person has just created: its item box opens and takes focus. */
  startAdding: boolean;
}) {
  const { copy, board, card, data, timeZone } = useCardPopup();
  const t = copy.related.checklists;
  const people = [
    ...board.members,
    ...card.members,
    ...(data.people?.people ?? []),
  ].map((person) => ({
    userId: person.userId,
    name: person.name,
    initials: personInitials(person.name),
  }));
  const sheet = useChecklistCopy();
  const [hideDone, setHideDone] = useState(false);
  const [adding, setAdding] = useState(startAdding);
  // The section learns that this list is the requested one after the block has mounted.
  useEffect(() => {
    if (startAdding) setAdding(true);
  }, [startAdding]);
  const [editing, setEditing] = useState<string | null>(null);
  const { done, total } = listProgress(list);
  const percent = total > 0 ? Math.round((done / total) * 100) : 0;
  const listPending = isPendingChecklistId(list.id);
  const shown = hideDone
    ? list.items.filter((item) => !item.isDone)
    : list.items;
  const canWrite = writable && !listPending;
  // Positions are counted among the rows on screen; the write wants the place in the whole list.
  const moveShown = (itemId: string, shownIndex: number) => {
    const target = shown[shownIndex];
    if (!target) return;
    model.moveItem(
      list.id,
      itemId,
      list.items.findIndex((item) => item.id === target.id),
    );
  };

  return (
    <PopSection
      label={`Checklist ${list.title}`}
      icon={SECTION_ICONS.checklist}
    >
      <SectionHead title={list.title}>
        {done > 0 ? (
          <SmallBtn
            className="max-md:h-11"
            aria-pressed={hideDone}
            onClick={() => setHideDone((v) => !v)}
          >
            {hideDone ? t.showDone : t.hideDone}
          </SmallBtn>
        ) : null}
        {canWrite && count > 1 ? (
          <MoveMenu
            label={fillPopupCopy(t.moveList, { name: list.title })}
            index={index}
            count={count}
            onMove={(toIndex) => model.moveList(list.id, toIndex)}
          />
        ) : null}
        {canWrite ? (
          <SmallBtn
            className="max-md:h-11"
            aria-label={fillPopupCopy(t.deleteListLabel, { name: list.title })}
            onClick={() => model.deleteList(list.id)}
          >
            {t.deleteList}
          </SmallBtn>
        ) : null}
      </SectionHead>
      {total > 0 ? (
        <div className="mt-1.5 mb-1 flex items-center gap-2.5 md:mt-1 md:mb-0.5">
          <span className="w-9 text-[12px] leading-[1.45] text-meta-foreground tabular-nums">
            {`${percent}%`}
          </span>
          <span
            role="progressbar"
            aria-label={fillPopupCopy(t.progress, { name: list.title })}
            aria-valuemin={0}
            aria-valuemax={100}
            aria-valuenow={percent}
            className="block h-2 flex-1 overflow-hidden rounded-[4px] bg-state-hover-strong"
          >
            <span
              className={cn(
                "block h-full rounded-[4px]",
                percent === 100 ? "bg-work-status-done" : "bg-primary",
              )}
              style={{ width: `${percent}%` }}
            />
          </span>
        </div>
      ) : null}
      <div role="list">
        <SortableList
          ids={shown.map((item) => item.id)}
          onReorder={(ids, movedId) => moveShown(movedId, ids.indexOf(movedId))}
          announce={(id, position, total) =>
            fillPopupCopy(t.moved, {
              name: list.items.find((item) => item.id === id)?.title ?? "",
              position: String(position),
              total: String(total),
            })
          }
        >
          {(order) =>
            order.map((id) => {
              const item = shown.find((entry) => entry.id === id);
              if (!item) return null;
              const at = shown.indexOf(item);
              const pending = isPendingChecklistId(item.id) || listPending;
              const writableItem = writable && !pending;
              const assignee = item.assigneeId
                ? (people.find(
                    (person) => person.userId === item.assigneeId,
                  ) ?? {
                    userId: item.assigneeId,
                    name: "",
                    initials: "?",
                  })
                : null;
              return (
                <SortableRow
                  key={item.id}
                  id={item.id}
                  handleLabel={fillPopupCopy(t.dragItem, { name: item.title })}
                  role="listitem"
                  aria-busy={pending || undefined}
                  className={cn(
                    "group/cli relative box-border flex min-h-9 items-center gap-2.5 rounded-[8px] px-1.5 max-md:min-h-11 hover:bg-state-hover-strong focus-within:bg-state-hover-strong",
                    pending && "opacity-70",
                  )}
                >
                  {(handle) => (
                    <>
                      {writableItem && editing !== item.id ? (
                        <span className="-mx-1 flex opacity-0 group-focus-within/cli:opacity-100 group-hover/cli:opacity-100 pointer-coarse:opacity-100">
                          {handle}
                        </span>
                      ) : null}
                      <button
                        type="button"
                        role="checkbox"
                        aria-checked={item.isDone}
                        aria-label={fillSheetCopy(
                          item.isDone ? sheet.untick : sheet.tick,
                          { name: item.title },
                        )}
                        disabled={!writableItem}
                        onClick={() => model.toggleItem(list.id, item.id)}
                        className={cn(
                          "box-border grid size-[18px] shrink-0 place-items-center rounded-[5px] border-[1.5px] border-line-strong bg-popover p-0 text-primary-foreground focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary disabled:cursor-default",
                          item.isDone && "border-primary bg-primary",
                        )}
                      >
                        {item.isDone ? (
                          <Check
                            aria-hidden="true"
                            className="size-[13px]"
                            strokeWidth={3}
                          />
                        ) : null}
                      </button>
                      {editing === item.id ? (
                        <InlineText
                          label={t.editItem}
                          initial={item.title}
                          onSubmit={(text) =>
                            model.renameItem(list.id, item.id, text)
                          }
                          onClose={() => setEditing(null)}
                        />
                      ) : (
                        <span
                          className={cn(
                            "min-w-0 flex-1 text-[14px] leading-[1.45]",
                            item.isDone && "text-meta-foreground line-through",
                          )}
                          onDoubleClick={
                            writableItem ? () => setEditing(item.id) : undefined
                          }
                        >
                          {item.title}
                        </span>
                      )}
                      {item.dueAt && editing !== item.id ? (
                        <span className="shrink-0 text-[12.5px] text-meta-foreground tabular-nums">
                          {itemDueText(t.duePrefix, item.dueAt, timeZone)}
                        </span>
                      ) : null}
                      {assignee && editing !== item.id ? (
                        <PersonMark member={assignee} size={20} />
                      ) : null}
                      {writableItem && editing !== item.id ? (
                        <span className="invisible flex gap-0.5 group-focus-within/cli:visible group-hover/cli:visible has-data-[state=open]:visible pointer-coarse:visible">
                          {model.setItemAssignee ? (
                            <ItemAssignButton
                              item={item}
                              onAssign={(id) =>
                                model.setItemAssignee?.(list.id, item.id, id)
                              }
                            />
                          ) : null}
                          {model.setItemDue ? (
                            <ItemDueButton
                              item={item}
                              onDue={(due) =>
                                model.setItemDue?.(list.id, item.id, due)
                              }
                            />
                          ) : null}
                          {model.canConvert ? (
                            <IconBtn
                              small
                              aria-label={`${t.convert}: ${item.title}`}
                              title={t.convert}
                              onClick={() =>
                                void model
                                  .convertItem(list.id, item.id)
                                  .catch(() => undefined)
                              }
                            >
                              <ArrowUpRight
                                aria-hidden="true"
                                className="size-4"
                              />
                            </IconBtn>
                          ) : null}
                          <IconBtn
                            small
                            aria-label={`${t.deleteItem}: ${item.title}`}
                            title={t.deleteItem}
                            onClick={() => model.deleteItem(list.id, item.id)}
                          >
                            <Trash2 aria-hidden="true" className="size-4" />
                          </IconBtn>
                          {shown.length > 1 ? (
                            <MoveMenu
                              label={fillPopupCopy(t.moveItem, {
                                name: item.title,
                              })}
                              index={at}
                              count={shown.length}
                              onMove={(toIndex) => moveShown(item.id, toIndex)}
                            />
                          ) : null}
                        </span>
                      ) : null}
                    </>
                  )}
                </SortableRow>
              );
            })
          }
        </SortableList>
      </div>
      {canWrite ? (
        <div className="mt-2 flex">
          {adding ? (
            <ItemComposer
              label={fillPopupCopy(t.itemLabel, { name: list.title })}
              placeholder={t.itemPlaceholder}
              addLabel={t.add}
              cancelLabel={t.cancel}
              withAssign={model.setItemAssignee !== undefined}
              withDue={model.setItemDue !== undefined}
              onSubmit={(text, extras) => model.addItem(list.id, text, extras)}
              onClose={() => setAdding(false)}
            />
          ) : (
            <SmallBtn className="max-md:h-11" onClick={() => setAdding(true)}>
              {t.addItem}
            </SmallBtn>
          )}
        </div>
      ) : null}
    </PopSection>
  );
}

/** Every checklist of the card as its own section. */
export function ChecklistsSection() {
  const { data, readOnly, capabilities } = useCardPopup();
  const model = data.checklists;
  // The list this person has just asked for opens its item box; a list a colleague adds does not take their focus.
  const known = useRef<ReadonlySet<string> | null>(null);
  const [fresh, setFresh] = useState<string | null>(null);
  const ids = (model?.checklists ?? []).map((list) => list.id);
  const idsKey = ids.join("|");
  useEffect(() => {
    // The section itself mounts with the first list, so "nothing before" is an empty set.
    const before = known.current ?? new Set<string>();
    known.current = new Set(ids);
    const added = ids.filter((id) => !before.has(id));
    if (added.length === 0) return;
    // The list shows as a pending one first, then under its server id: the box follows it.
    const follows =
      fresh !== null && isPendingChecklistId(fresh) && !ids.includes(fresh);
    if (follows || takeChecklistRequest()) setFresh(added[added.length - 1]!);
  }, [idsKey]);
  if (
    !model ||
    (model.checklists.length === 0 && !model.failure && !model.pendingDelete)
  )
    return null;
  const writable =
    model.canEdit && readOnly === null && capabilities.canEditFields;
  return (
    <>
      <Notices model={model} />
      {model.checklists.map((list, index) => (
        <ChecklistBlock
          key={list.id}
          list={list}
          index={index}
          count={model.checklists.length}
          model={model}
          writable={writable}
          startAdding={list.id === fresh}
        />
      ))}
    </>
  );
}
