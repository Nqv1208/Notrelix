import {
  memo,
  useCallback,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type ReactNode,
} from "react";
import { useSortable } from "@dnd-kit/sortable";
import { useSmoothHeight } from "./use-smooth-height";
import { CSS } from "@dnd-kit/utilities";
import {
  Archive,
  Ban,
  Calendar,
  Check,
  ListChecks,
  MessageCircle,
  Paperclip,
  SquareCheck,
  TriangleAlert,
} from "lucide-react";
import {
  cn,
  ContextMenu,
  ContextMenuContent,
  ContextMenuTrigger,
  useMediaQuery,
} from "@notrelix/ui-web";
import { ItemActionsMenuItems } from "../../item-actions/item-actions-menu";
import { itemActionsCopyFor } from "../../item-actions/use-item-actions-copy";
import { CardCover } from "../../card-popup/capabilities/card-cover";
import { ColourBlindLabelMark } from "../../card-popup/capabilities/colour-blind-label-mark";
import { useKanbanFace } from "../../card-popup/capabilities/face-context";
import { faceFieldsOf } from "../../card-popup/capabilities/face-fields";
import type { Card, CardMember } from "@notrelix/work-management-core";
import {
  fillCopy,
  kanbanCardCopy,
  pluralCopy,
  type KanbanCardCopy,
} from "./kanban-card.copy";
import {
  KanbanCardQuickActions,
  MORE_ALWAYS_QUERY,
  hasCardMenu,
  isAssignedTo,
  type KanbanCardActions,
  type KanbanCardFailure,
} from "./kanban-card-quick-actions";
import { prefersReducedMotion } from "./kanban-chrome";
import { KANBAN_CARD_TYPE } from "./kanban-collision";
import type { KanbanCardSelection } from "./kanban-selection";
import type { KanbanMoveDirection } from "./kanban-dnd";
import {
  PRIORITY_TONE_CLASS,
  PriorityGlyph,
} from "../../shared/priority-glyph";
import {
  ITEM_LABEL_TONE_CLASS,
  formatItemDate,
  identityMarkClass,
  itemDueState,
  itemLabelTone,
  type ItemDueState,
} from "../../shared/item-display";

const defaultCopy = kanbanCardCopy("en");

function markFor(member: CardMember): string {
  const initials = member.initials.trim() || Array.from(member.name)[0] || "?";
  return initials.toUpperCase();
}

const DUE_CLASS: Readonly<Record<ItemDueState["kind"], string>> = {
  overdue: "bg-danger-subtle font-semibold text-danger-subtle-foreground",
  today: "bg-warning-subtle font-semibold text-warning-subtle-foreground",
  date: "px-0 font-medium text-muted-foreground",
};

/** A count as shown on the face: 99+ above 99. */
function countText(count: number, copy: KanbanCardCopy): string {
  return count > 99 ? copy.overflowCount : String(count);
}

const ALT_ARROW: Readonly<Record<string, KanbanMoveDirection | undefined>> = {
  ArrowLeft: "left",
  ArrowRight: "right",
  ArrowUp: "up",
  ArrowDown: "down",
};

const CARD_CLASS =
  "relative flex flex-col gap-2 rounded-[11px] bg-popover px-3 pt-[11px] pb-2.5 dark:bg-card";

/** What a card shows, worked out once for its body and its open control. */
function cardParts(
  card: Card,
  copy: KanbanCardCopy,
  now: Date | undefined,
  timeZone: string | undefined,
  fallbackNow: Date,
) {
  const reference = now ?? fallbackNow;
  const isDone = card.statusCategory === "done" || Boolean(card.completedAt);
  const archivedChild = card.isArchived && Boolean(card.parentItemId);
  const due = isDone
    ? null
    : itemDueState(card.dueAt ?? card.dueDate, reference, timeZone);
  const dueText =
    due?.kind === "overdue"
      ? pluralCopy(
          { one: copy.overdueDays_one, other: copy.overdueDays_other },
          due.days,
        )
      : due?.kind === "today"
        ? copy.dueToday
        : (due?.text ?? null);

  // Up to two labels, then "+N"; the first one still names the card's tone.
  const allLabels = card.labels ?? [];
  const label = allLabels[0];
  const labelTone = label ? itemLabelTone(label) : null;
  const shownLabels = allLabels.slice(0, 2);
  const moreLabels = Math.max(allLabels.length - shownLabels.length, 0);
  // A board with a key shows "ERP-142"; one without shows its number as "#142".
  const rawKey = card.itemKey?.trim() || null;
  const itemKey = rawKey && /^\d+$/.test(rawKey) ? `#${rawKey}` : rawKey;
  const commentCount = Math.max(card._count?.comments ?? 0, 0);
  // UC-COL-G14 (artboard Col-Unread-Kanban-Board): comments by someone else the viewer has not read.
  const unreadCount = Math.min(
    Math.max(card._count?.unreadComments ?? 0, 0),
    commentCount,
  );
  const fileCount = Math.max(card._count?.attachments ?? 0, 0);
  const blockerCount = Math.max(card.openBlockerCount ?? 0, 0);
  const checklist =
    card.checklistProgress && card.checklistProgress.total > 0
      ? card.checklistProgress
      : null;

  const progress =
    card.childProgress && card.childProgress.total > 0
      ? card.childProgress
      : null;
  const progressPercent = progress
    ? Math.max(
        4,
        Math.min(100, Math.round((progress.done / progress.total) * 100)),
      )
    : 0;

  const priority = card.priority ?? null;

  // Row 2 never wraps. From four chips on it is crowded: only the due date,
  // no calendar icon, "Bị chặn" as an icon, and the avatars collapse to one
  // plus "+N". The start-to-due range needs three chips or fewer.
  const chipCount = [
    dueText,
    checklist,
    commentCount,
    fileCount,
    blockerCount,
  ].filter(Boolean).length;
  const crowded = chipCount >= 4;
  const startText = card.startDate
    ? formatItemDate(card.startDate, reference, timeZone)
    : null;
  const dueRange =
    !crowded && dueText && startText && due?.kind === "date"
      ? `${startText} → ${dueText}`
      : null;
  const dueLabel =
    dueText && startText && due
      ? fillCopy(copy.startAndDue, { start: startText, due: dueText })
      : null;

  const assignee = card.members?.[0];
  const shownAssignees = (card.members ?? []).slice(0, crowded ? 1 : 3);
  const moreAssignees = Math.max((card.members?.length ?? 0) - 1, 0);
  const hiddenAssignees = Math.max(
    (card.members?.length ?? 0) - shownAssignees.length,
    0,
  );
  const assigneeLabel = assignee
    ? moreAssignees > 0
      ? fillCopy(copy.assignedToMore, {
          name: assignee.name,
          count: moreAssignees,
        })
      : fillCopy(copy.assignedTo, { name: assignee.name })
    : "";

  return {
    isDone,
    archivedChild,
    due,
    dueText,
    label,
    labelTone,
    shownLabels,
    moreLabels,
    itemKey,
    progress,
    progressPercent,
    priority,
    assignee,
    shownAssignees,
    hiddenAssignees,
    assigneeLabel,
    commentCount,
    unreadCount,
    fileCount,
    blockerCount,
    checklist,
    crowded,
    dueRange,
    dueLabel,
    hasTop:
      shownLabels.length > 0 ||
      itemKey !== null ||
      priority !== null ||
      isDone ||
      archivedChild,
    hasMeta:
      dueText !== null ||
      checklist !== null ||
      commentCount > 0 ||
      fileCount > 0 ||
      blockerCount > 0 ||
      Boolean(assignee),
  };
}

/**
 * The inside of a card: label chip and key, title, child-item progress, due
 * wording, priority (urgent and high only) and the first assignee's avatar.
 * Shared by the card in its lane and by the copy that follows the pointer
 * while the card is dragged, so both look the same.
 */
function KanbanCardContent({
  card,
  copy,
  parts,
  idPrefix,
  reserveMore = false,
  reservePick = false,
  hoverLeft = false,
  pick = null,
  failure,
}: {
  card: Card;
  copy: KanbanCardCopy;
  parts: ReturnType<typeof cardParts>;
  idPrefix: string;
  /** The last move of this card was refused: the card is back, and says so with a retry (BC-Kanban kbf-3). */
  failure?: KanbanCardFailure;
  /** The options button is always on the card (touch): the top row stops short of it. */
  reserveMore?: boolean;
  /** Cards are being picked: the pick box sits at the start of the top row, which starts after it (BC-Bulk). */
  reservePick?: boolean;
  /** The pick box shows on hover at the start of the card: the first row slides right to leave it room. */
  hoverLeft?: boolean;
  /** The pick box: it sits on the title's line, and the title slides right of it. */
  pick?: ReactNode;
}) {
  const {
    isDone,
    archivedChild,
    due,
    dueText,
    shownLabels,
    moreLabels,
    itemKey,
    progress,
    progressPercent,
    priority,
    assignee,
    shownAssignees,
    hiddenAssignees,
    assigneeLabel,
    commentCount,
    unreadCount,
    fileCount,
    blockerCount,
    checklist,
    crowded,
    dueRange,
    dueLabel,
    hasTop,
    hasMeta,
  } = parts;
  const compactBlocked = crowded || due?.kind === "overdue";
  const face = useKanbanFace();
  const faceFields = faceFieldsOf(
    card,
    face.fields,
    face.cardFieldIds,
    face.cardHideEmpty,
  );
  const cover = card.cover ?? null;
  const fullCover = cover?.style === "full";
  // A card without labels (or a done / archived mark) has nothing for a row of its own: its priority and key
  // sit at the end of the title's line instead of leaving an empty band above it.
  const labelRow =
    shownLabels.length > 0 || moreLabels > 0 || isDone || archivedChild;
  const inlineTail = !labelRow && (priority !== null || itemKey !== null);
  const showTop = !inlineTail && (hasTop || reserveMore);
  // The title makes room for the pick box beside it with padding that moves with a short transition. The rows
  // above it (labels, priority, key) never move: the hover buttons sit over their right end.
  const titleRoom = pick
    ? cn(
        "transition-[padding] duration-150 ease-out motion-reduce:transition-none",
        reservePick
          ? "pl-[26px]"
          : hoverLeft &&
              "group-hover:pl-[26px] group-has-[:focus-visible]:pl-[26px]",
      )
    : undefined;
  // A row that appears on a card already drawn (a label was added) grows in, pushing the title down smoothly.
  // A card that mounts with its row (first paint, scrolling into the lane's window) does not animate.
  const wasShown = useRef(showTop);
  const [grow, setGrow] = useState(false);
  useLayoutEffect(() => {
    if (showTop && !wasShown.current) setGrow(true);
    wasShown.current = showTop;
  }, [showTop]);
  const priorityMark = priority ? (
    <span
      data-priority={priority}
      title={`${copy.priorityPrefix} ${copy.priority[priority]}`}
      className={cn("inline-flex shrink-0", PRIORITY_TONE_CLASS[priority])}
    >
      <PriorityGlyph level={priority} />
      <span className="sr-only">{copy.priorityPrefix} </span>
      <span className="sr-only">{copy.priority[priority]}</span>
    </span>
  ) : null;
  const keyMark = itemKey ? (
    <span className="shrink-0 font-mono text-metadata leading-[1.45]">
      {itemKey}
    </span>
  ) : null;
  const titleClass = cn(
    "line-clamp-3 break-words text-nav leading-[1.4]",
    fullCover
      ? "relative text-primary-foreground"
      : isDone || archivedChild
        ? "text-muted-foreground"
        : "text-foreground",
  );
  return (
    <>
      {cover ? (
        fullCover ? (
          <CardCover
            cover={cover}
            cardId={card.id}
            className="absolute inset-0 -z-10 rounded-[11px]"
          />
        ) : (
          <CardCover
            cover={cover}
            cardId={card.id}
            className="-mx-3 -mt-[11px] h-8 rounded-t-[11px]"
          />
        )
      ) : null}
      {showTop ? (
        <div
          id={`${idPrefix}-top`}
          onAnimationEnd={() => setGrow(false)}
          className={cn(
            "flex min-h-[22px] min-w-0 flex-wrap items-center gap-x-1.5 gap-y-1 text-metadata text-meta-foreground",
            reserveMore && "pr-[37px]",
            grow &&
              "overflow-hidden animate-[card-row-grow_220ms_ease-out] motion-reduce:animate-none",
          )}
        >
          {archivedChild ? (
            <span
              data-archived-with-parent=""
              className="inline-flex h-[22px] items-center gap-1 rounded-md bg-state-hover-strong px-2 text-metadata font-semibold whitespace-nowrap text-muted-foreground"
            >
              <Archive className="size-3.25" aria-hidden="true" />
              {copy.archivedWithParent}
            </span>
          ) : isDone ? (
            <span
              data-completed=""
              className="inline-flex h-5 shrink-0 items-center gap-1 rounded-[5px] bg-success-subtle px-[7px] text-micro font-semibold whitespace-nowrap text-success-subtle-foreground"
            >
              <SquareCheck className="size-3.25" aria-hidden="true" />
              {copy.completed}
            </span>
          ) : null}
          {shownLabels.map((label, index) => {
            const tone = itemLabelTone(label);
            return (
              <span key={label.id} className="inline-flex max-w-full min-w-0">
                {index === 0 ? (
                  <span className="sr-only">{copy.label} </span>
                ) : null}
                <span
                  data-label-tone={tone ?? undefined}
                  className={cn(
                    "inline-flex h-5 min-w-0 items-center truncate rounded-[5px] px-[7px] text-micro font-semibold",
                    tone
                      ? ITEM_LABEL_TONE_CLASS[tone]
                      : "bg-state-hover-strong text-muted-foreground",
                  )}
                >
                  <ColourBlindLabelMark label={label} />
                  {label.name}
                </span>
              </span>
            );
          })}
          {moreLabels > 0 ? (
            <span
              title={fillCopy(copy.moreLabels, { count: moreLabels })}
              className="inline-flex h-5 shrink-0 items-center rounded-[5px] bg-state-hover-strong px-[7px] text-micro font-semibold text-muted-foreground"
            >
              +{moreLabels}
            </span>
          ) : null}
          {priorityMark || keyMark ? (
            <span className="ml-auto flex shrink-0 items-center gap-1.5">
              {priorityMark}
              {keyMark}
            </span>
          ) : null}
        </div>
      ) : null}

      {inlineTail ? (
        <div className={cn("relative flex items-start gap-2", titleRoom)}>
          {pick}
          <h3 className={cn(titleClass, "min-w-0 flex-1")}>{card.title}</h3>
          <span
            id={`${idPrefix}-top`}
            className="flex h-[21px] shrink-0 items-center gap-1.5 text-metadata text-meta-foreground"
          >
            {priorityMark}
            {keyMark}
          </span>
        </div>
      ) : (
        <div className={cn("relative", titleRoom)}>
          {pick}
          <h3 className={titleClass}>{card.title}</h3>
        </div>
      )}

      {failure ? (
        <>
          <div
            role="alert"
            data-card-failure=""
            className="flex items-start gap-[5px] text-[12.5px] font-medium text-danger-text"
          >
            <TriangleAlert
              className="mt-0.5 size-3.25 shrink-0"
              aria-hidden="true"
            />
            {failure.message}
          </div>
          <div>
            <button
              type="button"
              onClick={failure.onRetry}
              className="relative z-20 inline-flex h-7 cursor-pointer items-center justify-center rounded-[7px] border border-line-strong bg-popover px-3 text-[13px] font-medium whitespace-nowrap text-foreground hover:bg-state-hover focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring dark:bg-card"
            >
              {copy.retry}
            </button>
          </div>
        </>
      ) : null}

      {faceFields.length > 0 ? (
        <div
          data-face-fields=""
          className={cn(
            "flex min-w-0 flex-wrap gap-1",
            fullCover && "relative",
          )}
        >
          {faceFields.map(({ field, text }) => (
            <span
              key={field.id}
              data-face-field={field.id}
              title={field.name}
              className="inline-flex h-5 max-w-full items-center truncate rounded-[5px] bg-state-hover-strong px-1.5 text-micro font-medium text-muted-foreground"
            >
              <span className="sr-only">{field.name}: </span>
              {text}
            </span>
          ))}
        </div>
      ) : null}

      {progress ? (
        <div
          data-child-progress=""
          className="flex items-center gap-[7px] text-micro tabular-nums text-meta-foreground"
        >
          <ListChecks className="size-3.25 shrink-0" aria-hidden="true" />
          <span
            aria-hidden="true"
            className="block h-1.25 flex-1 overflow-hidden rounded-[3px] bg-state-hover-strong"
          >
            <span
              data-progress-fill=""
              className="block h-full rounded-[3px] bg-primary"
              style={{ width: `${progressPercent}%` }}
            />
          </span>
          <span aria-hidden="true">
            {progress.done}/{progress.total}
          </span>
          <span id={`${idPrefix}-progress`} className="sr-only">
            {fillCopy(copy.childProgress, {
              done: progress.done,
              total: progress.total,
            })}
          </span>
        </div>
      ) : null}

      {checklist && !progress ? (
        <span
          data-checklist-bar=""
          aria-hidden="true"
          className="block h-1.25 w-full overflow-hidden rounded-[3px] bg-state-hover-strong"
        >
          <span
            className={cn(
              "block h-full rounded-[3px]",
              checklist.done >= checklist.total
                ? "bg-work-status-done"
                : "bg-primary",
            )}
            style={{
              width: `${Math.round((checklist.done / checklist.total) * 100)}%`,
            }}
          />
        </span>
      ) : null}

      {hasMeta ? (
        <div
          id={`${idPrefix}-meta`}
          data-crowded={crowded ? "" : undefined}
          className="flex min-h-6 min-w-0 flex-nowrap items-center gap-1 overflow-hidden text-micro text-meta-foreground"
        >
          {due && dueText ? (
            <span
              data-due={due.kind}
              title={dueLabel ?? undefined}
              className={cn(
                "inline-flex h-5.5 shrink-0 items-center gap-1 rounded-sm px-1 whitespace-nowrap",
                DUE_CLASS[due.kind],
              )}
            >
              {crowded || due.kind === "overdue" ? null : (
                <Calendar className="size-3.25" aria-hidden="true" />
              )}
              {due.kind === "overdue" ? null : (
                <span className="sr-only">{copy.due} </span>
              )}
              {dueRange ?? dueText}
              {dueLabel ? <span className="sr-only"> ({dueLabel})</span> : null}
            </span>
          ) : null}
          {checklist ? (
            <span
              data-checklist-progress=""
              title={fillCopy(copy.checklistProgress, checklist)}
              className={cn(
                "inline-flex h-5 shrink-0 items-center gap-0.75 rounded-[5px] font-semibold tabular-nums",
                crowded
                  ? "px-0.5"
                  : "bg-state-hover-strong px-0.5 text-muted-foreground",
              )}
            >
              <SquareCheck className="size-3.25" aria-hidden="true" />
              <span aria-hidden="true">
                {checklist.done}/{checklist.total}
              </span>
              <span className="sr-only">
                {fillCopy(copy.checklistProgress, checklist)}
              </span>
            </span>
          ) : null}
          {commentCount > 0 ? (
            <span
              data-comment-count={commentCount}
              data-unread-comments={unreadCount > 0 ? unreadCount : undefined}
              className={cn(
                "inline-flex shrink-0 items-center gap-0.75 tabular-nums",
                unreadCount > 0 && "font-semibold text-primary",
              )}
            >
              <span className="relative inline-flex">
                <MessageCircle aria-hidden="true" className="size-3.25" />
                {unreadCount > 0 ? (
                  <span
                    aria-hidden="true"
                    data-unread-dot=""
                    className="absolute -top-0.5 -right-0.75 size-1.75 rounded-full bg-primary ring-[1.5px] ring-card"
                  />
                ) : null}
              </span>
              <span aria-hidden="true">{countText(commentCount, copy)}</span>
              <span className="sr-only">
                {unreadCount > 0
                  ? fillCopy(copy.commentCountUnread, {
                      count: commentCount,
                      unread: unreadCount,
                    })
                  : fillCopy(copy.commentCount, { count: commentCount })}
              </span>
            </span>
          ) : null}
          {fileCount > 0 ? (
            <span
              data-file-count={fileCount}
              className="inline-flex shrink-0 items-center gap-0.75 tabular-nums"
            >
              <Paperclip aria-hidden="true" className="size-3.25" />
              <span aria-hidden="true">{countText(fileCount, copy)}</span>
              <span className="sr-only">
                {fillCopy(copy.fileCount, { count: fileCount })}
              </span>
            </span>
          ) : null}
          {blockerCount > 0 ? (
            <span
              data-blocked={blockerCount}
              title={fillCopy(copy.blockedBy, { count: blockerCount })}
              className={cn(
                "inline-flex h-5 min-w-5 shrink-0 items-center justify-center gap-1 rounded-[5px] bg-danger-subtle text-micro font-semibold text-danger-subtle-foreground",
                compactBlocked ? "px-0" : "px-1",
              )}
            >
              <Ban className="size-3.25" aria-hidden="true" />
              {compactBlocked ? null : (
                <span aria-hidden="true">{copy.blocked}</span>
              )}
              <span className="sr-only">
                {fillCopy(copy.blockedBy, { count: blockerCount })}
              </span>
            </span>
          ) : null}
          {assignee ? (
            <span
              role="group"
              aria-label={assigneeLabel}
              className="ml-auto flex shrink-0 items-center"
            >
              {shownAssignees.map((member, index) => (
                <span
                  key={member.id}
                  aria-hidden="true"
                  className={cn(
                    "flex size-5.5 items-center justify-center rounded-full text-mark-xs ring-2 ring-popover select-none dark:ring-card",
                    index > 0 && "-ml-1",
                    identityMarkClass(member.userId || member.id),
                  )}
                >
                  {markFor(member)}
                </span>
              ))}
              {hiddenAssignees > 0 ? (
                <span
                  aria-hidden="true"
                  className="-ml-1 flex size-5 items-center justify-center rounded-full bg-state-hover-strong text-mark-xs text-muted-foreground ring-2 ring-popover select-none dark:ring-card"
                >
                  +{hiddenAssignees}
                </span>
              ) : null}
            </span>
          ) : null}
        </div>
      ) : null}
    </>
  );
}

/**
 * The copy of a card that follows the pointer while it is dragged: the card
 * as it looks in its lane (same width, padding and radius), lifted by a
 * slight tilt and a stronger shadow. It is not interactive and hidden from
 * assistive technology; the card itself stays in its lane as the placeholder.
 */
export function KanbanCardOverlay({
  card,
  now,
  timeZone,
  copy = defaultCopy,
}: {
  card: Card;
  now?: Date;
  timeZone?: string;
  copy?: KanbanCardCopy;
}) {
  const [fallbackNow] = useState(() => new Date());
  const reducedMotion = prefersReducedMotion();
  const parts = cardParts(card, copy, now, timeZone, fallbackNow);
  return (
    <article
      aria-hidden="true"
      data-kanban-drag-overlay=""
      data-card-id={card.id}
      className={cn(
        CARD_CLASS,
        card.cover?.style === "full" && "isolate",
        "h-full cursor-grabbing shadow-popover ring-1 ring-primary/30",
        reducedMotion
          ? "scale-[1.02]"
          : "scale-[1.03] rotate-2 transition-transform duration-150 ease-out starting:scale-100 starting:rotate-0",
      )}
    >
      <KanbanCardContent
        card={card}
        copy={copy}
        parts={parts}
        idPrefix={`${card.id}-overlay`}
      />
    </article>
  );
}

/**
 * A Kanban card. The whole card opens the item (pointer, Enter, Space) and is
 * the drag handle: a mouse drag starts after a few pixels of movement, so a
 * plain click still opens, and a touch drag starts after a long press. While
 * it is dragged the card stays in its lane as a gap of its own height at the
 * place it would be dropped at; moving with the keyboard happens from the item
 * sheet. The hover actions (assign to me, due date, options) are a shortcut
 * to the commonest sheet actions.
 */
function KanbanCardView({
  card,
  dndId,
  laneKey,
  now,
  timeZone,
  copy = defaultCopy,
  selected = false,
  dragDisabled = false,
  onMoveKey,
  onOpenDetails,
  actions,
  selection,
}: {
  card: Card;
  /** The drag id when the same card shows in several cells (a card of several people in swimlanes); the card id when absent. */
  dndId?: string;
  /** The lane this card is shown in (the lane it is dragged over while dragging). */
  laneKey?: string;
  /** The reference time for the due wording; read once by the container. */
  now?: Date;
  /** IANA time zone for calendar days; the runtime zone when omitted. */
  timeZone?: string;
  copy?: KanbanCardCopy;
  /** The card whose item sheet is open. */
  selected?: boolean;
  /** No pointer drag (a read-only board); the card still opens. */
  dragDisabled?: boolean;
  /**
   * Alt+ArrowLeft/Right/Up/Down asks to move the card (to the adjacent lane,
   * or within its lane). Absent: those keys do nothing.
   */
  onMoveKey?: (cardId: string, direction: KanbanMoveDirection) => void;
  onOpenDetails: (cardId: string) => void;
  /** Hover and focus actions; absent: the card has none. */
  actions?: KanbanCardActions;
  /** Picking cards for the bulk bar (checkbox, Space, Shift+click); absent: the card cannot be picked. */
  selection?: KanbanCardSelection;
}) {
  const [dueOpen, setDueOpen] = useState(false);
  const touchMore = useMediaQuery(MORE_ALWAYS_QUERY);
  const itemActionsCopy = itemActionsCopyFor(copy.locale);
  const picked = selection?.selectedIds.has(card.id) ?? false;
  const picking = (selection?.selectedIds.size ?? 0) > 0;
  const smoothHeight = useSmoothHeight(true);
  const { listeners, setNodeRef, transform, transition, isDragging } =
    useSortable({
      id: dndId ?? card.id,
      data: { type: KANBAN_CARD_TYPE, card, laneKey },
      disabled: dragDisabled,
      // The sortable animation of the cards that make room is the smooth part
      // of the drag; reduced motion drops it.
      transition: prefersReducedMotion()
        ? null
        : { duration: 180, easing: "cubic-bezier(0.2, 0, 0, 1)" },
    });
  // One stable ref callback: a new one each render would reset the height the observer remembers.
  const setCardRef = useCallback(
    (node: HTMLElement | null) => {
      setNodeRef(node);
      smoothHeight(node);
    },
    [setNodeRef, smoothHeight],
  );
  // Pointer and touch only: Enter and Space belong to opening the card.
  const { onKeyDown: _keyboard, ...dragListeners } = (listeners ??
    {}) as Record<string, unknown>;
  void _keyboard;

  const [fallbackNow] = useState(() => new Date());
  const descriptionId = useId();
  const parts = cardParts(card, copy, now, timeZone, fallbackNow);
  const describedBy = [
    parts.hasTop ? `${descriptionId}-top` : null,
    parts.progress ? `${descriptionId}-progress` : null,
    parts.hasMeta ? `${descriptionId}-meta` : null,
  ]
    .filter(Boolean)
    .join(" ");

  const pickBox =
    selection && !isDragging ? (
      // BC-Bulk: an 18 px box, 5 px radius, on the title's line; it shows on hover or focus until a card is picked.
      <button
        type="button"
        role="checkbox"
        aria-checked={picked}
        aria-label={fillCopy(copy.selectCard, { title: card.title })}
        onClick={(event) => {
          event.stopPropagation();
          selection.onToggle(card.id, { range: event.shiftKey });
        }}
        className={cn(
          "absolute top-px left-0 z-20 grid size-[18px] cursor-pointer place-items-center rounded-[5px] border-0 p-0 text-primary-foreground before:absolute before:-inset-2 before:content-[''] focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring",
          picked
            ? "bg-primary"
            : "bg-popover shadow-[inset_0_0_0_1.5px_var(--color-line-strong)] dark:bg-card",
          !picked &&
            !picking &&
            "opacity-0 focus-visible:opacity-100 group-hover:opacity-100",
        )}
      >
        {picked ? (
          <Check aria-hidden="true" className="size-3" strokeWidth={3} />
        ) : null}
      </button>
    ) : null;
  const cardElement = (
    <article
      ref={setCardRef}
      style={{
        transform: CSS.Transform.toString(transform),
        transition,
      }}
      {...dragListeners}
      aria-current={selected ? "true" : undefined}
      data-picked={picked ? "" : undefined}
      data-dragging={isDragging ? "" : undefined}
      className={cn(
        CARD_CLASS,
        card.cover?.style === "full" && "isolate",
        "group cursor-pointer shadow-card transition-shadow hover:shadow-card-hover",
        !dragDisabled && "touch-manipulation",
        selected && "shadow-card-hover ring-2 ring-inset ring-primary",
        picked && "bg-state-selected ring-2 ring-inset ring-primary/60",
        // The slot the card leaves is the gap it will fill: an empty, tinted
        // box of the card's own height (its content stays, hidden).
        isDragging &&
          "z-dropdown bg-state-selected shadow-none ring-1 ring-inset ring-primary/40 hover:shadow-none dark:bg-state-selected [&>*]:invisible",
      )}
    >
      <button
        type="button"
        className="absolute inset-0 z-10 rounded-[11px] focus-visible:outline-hidden focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring"
        aria-label={card.title}
        aria-describedby={describedBy || undefined}
        data-card-id={card.id}
        aria-keyshortcuts={
          [
            onMoveKey
              ? "Alt+ArrowLeft Alt+ArrowRight Alt+ArrowUp Alt+ArrowDown"
              : null,
            actions?.onAssignMe ? "A" : null,
            actions?.onSetDue ? "D" : null,
          ]
            .filter(Boolean)
            .join(" ") || undefined
        }
        onClick={(event) => {
          if (selection && event.shiftKey) {
            selection.onToggle(card.id, { range: true });
            return;
          }
          if (selection && (event.metaKey || event.ctrlKey)) {
            selection.onToggle(card.id);
            return;
          }
          onOpenDetails(card.id);
        }}
        onKeyDown={(event) => {
          const direction = onMoveKey ? ALT_ARROW[event.key] : undefined;
          if (direction && event.altKey && !event.ctrlKey && !event.metaKey) {
            event.preventDefault();
            onMoveKey?.(card.id, direction);
            return;
          }
          const plain = !event.altKey && !event.ctrlKey && !event.metaKey;
          if (plain && actions && !event.shiftKey) {
            const key = event.key.toLowerCase();
            if (
              key === "a" &&
              actions.onAssignMe &&
              !isAssignedTo(card, actions.currentUserId)
            ) {
              event.preventDefault();
              actions.onAssignMe(card);
              return;
            }
            if (key === "d" && actions.onSetDue) {
              event.preventDefault();
              setDueOpen(true);
              return;
            }
          }
          // With picking on, Space picks the card and Enter opens it.
          if (selection && event.key === " ") {
            event.preventDefault();
            selection.onToggle(card.id, { range: event.shiftKey });
            return;
          }
          if (event.key === "Enter" || event.key === " ") {
            event.preventDefault();
            onOpenDetails(card.id);
          }
        }}
      />
      {actions && !isDragging ? (
        <KanbanCardQuickActions
          timeZone={timeZone}
          card={card}
          copy={copy}
          actions={actions}
          dueOpen={dueOpen}
          onDueOpenChange={setDueOpen}
        />
      ) : null}
      <KanbanCardContent
        card={card}
        copy={copy}
        parts={parts}
        idPrefix={descriptionId}
        reserveMore={touchMore && actions !== undefined && hasCardMenu(actions)}
        reservePick={picking && !isDragging}
        hoverLeft={selection !== undefined && !isDragging}
        pick={pickBox}
        failure={actions?.failureOf?.(card.id)}
      />
    </article>
  );
  if (!actions || !hasCardMenu(actions)) return cardElement;
  return (
    <ContextMenu>
      {/* A touch hold picks the card up to drag it; touch has the always-visible options button instead. */}
      <ContextMenuTrigger
        asChild
        disabled={isDragging || (touchMore && !dragDisabled)}
      >
        {cardElement}
      </ContextMenuTrigger>
      <ContextMenuContent className="w-72">
        <ItemActionsMenuItems
          kind="context"
          copy={itemActionsCopy}
          item={{
            itemId: card.id,
            itemKey: card.itemKey,
            archived: Boolean(card.isArchived),
            completed: Boolean(card.completedAt),
          }}
          can={{ edit: true, create: true, move: true, remove: true }}
          on={{
            copyLink: actions.onCopyLink,
            openFull: onOpenDetails,
            duplicate: actions.onDuplicate,
            moveBoard: actions.onMoveToBoard,
            archive: actions.onArchive,
            remove: actions.onDelete,
          }}
        />
      </ContextMenuContent>
    </ContextMenu>
  );
}

/** A card re-renders only when what it shows changes, not when the sheet of another card opens. */
export const KanbanCard = memo(KanbanCardView);
