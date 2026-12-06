import { useEffect, useState, type FormEvent, type ReactNode } from "react";
import {
  ChevronDown,
  ChevronLeft,
  ChevronRight,
  ChevronUp,
  X,
} from "lucide-react";
import {
  cn,
  Sheet,
  SheetClose,
  SheetContent,
  SheetTitle,
} from "@notrelix/ui-web";
import { initialsFor } from "../../core/model/navigation";
import {
  formatCopy,
  IDENTITY_MARK_CLASS,
  pluralCopy,
} from "../shell/shell-models";
import {
  type InboxActions,
  type InboxItemView,
  type InboxPerson,
  type InboxSegment,
  type InboxSnooze,
} from "./inbox-models";
import type { WorkspaceInboxCopy } from "./workspace-inbox.copy";

/**
 * The reading page of the Inbox on a phone (Mobile canvas `Inbox-Read`, 390 px): a pushed page with Back and
 * the previous / next / more buttons in a 44 px bar, the event, the item, the review card, a row that opens
 * the item, the latest comment and a pinned bar with "Đã xử lý" and "Nhắc lại sau". What the desktop pane has
 * and the board does not draw (mark read, mark unread, mute) is in the More sheet. A part without data behind
 * it is not drawn; an action without a write is drawn inert with the reason.
 */

const BAR_BUTTON_CLASS =
  "grid size-11 shrink-0 cursor-pointer place-items-center rounded-full border-0 bg-transparent p-0 text-foreground outline-none focus-visible:ring-2 focus-visible:ring-focus-ring aria-disabled:cursor-not-allowed aria-disabled:opacity-40";
const BIG_BUTTON_CLASS =
  "box-border inline-flex h-[52px] min-w-0 flex-1 cursor-pointer items-center justify-center rounded-[14px] border-0 px-3 text-(length:--type-scale-17) leading-[22px] font-semibold whitespace-nowrap no-underline outline-none focus-visible:ring-2 focus-visible:ring-focus-ring aria-disabled:cursor-not-allowed aria-disabled:opacity-60";
const PRIMARY_CLASS = "bg-primary text-primary-foreground";
const SECONDARY_CLASS = "bg-state-hover-strong text-foreground";
const SHEET_ROW_CLASS =
  "flex h-14 w-full cursor-pointer items-center rounded-none border-0 border-b border-border bg-transparent px-5 text-left text-(length:--type-scale-17) leading-[22px] text-foreground outline-none last:border-b-0 focus-visible:ring-2 focus-visible:ring-focus-ring focus-visible:ring-inset aria-disabled:cursor-not-allowed aria-disabled:opacity-60";

/** The words of a line: the strong parts in 600, the rest as the block's own text (so the line is one box). */
function Words({ segments }: { segments: readonly InboxSegment[] }) {
  return (
    <>
      {segments.map((segment, index) =>
        segment.strong ? (
          <b key={index} className="font-semibold">
            {segment.text}
          </b>
        ) : (
          segment.text
        ),
      )}
    </>
  );
}

function Mark({
  person,
  size,
  text,
}: {
  person: InboxPerson | null;
  size: 40 | 32;
  text?: string;
}) {
  return (
    <span
      aria-hidden="true"
      className={cn(
        "grid shrink-0 place-items-center rounded-full leading-none font-semibold",
        size === 40
          ? "size-10 text-(length:--type-scale-15)"
          : "size-8 text-(length:--type-scale-xs)",
        person
          ? IDENTITY_MARK_CLASS[person.tone]
          : "bg-meta-foreground text-primary-foreground",
      )}
    >
      {person ? initialsFor(person.name) : (text ?? "")}
    </span>
  );
}

function PhoneSheet({
  open,
  onOpenChange,
  title,
  closeLabel,
  children,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  closeLabel: string;
  children: ReactNode;
}) {
  return (
    <Sheet open={open} onOpenChange={onOpenChange}>
      <SheetContent
        side="bottom"
        showCloseButton={false}
        aria-describedby={undefined}
        className="gap-0 rounded-t-[22px] pb-[max(1rem,env(safe-area-inset-bottom))]"
      >
        <div className="flex min-h-[52px] items-center justify-between pr-2 pl-5">
          <SheetTitle className="text-xl leading-[26px] font-bold">
            {title}
          </SheetTitle>
          <SheetClose aria-label={closeLabel} className={BAR_BUTTON_CLASS}>
            <X aria-hidden="true" className="size-6" strokeWidth={1.8} />
          </SheetClose>
        </div>
        <div role="group" aria-label={title}>
          {children}
        </div>
      </SheetContent>
    </Sheet>
  );
}

export function InboxReadPhone({
  copy,
  item,
  timeLabel,
  position,
  total,
  onPrevious,
  onNext,
  onBack,
  onHandled,
  actions,
  snoozeOpen,
  onSnoozeOpen,
}: {
  copy: WorkspaceInboxCopy;
  item: InboxItemView;
  /** The row's time in words ("12 phút"). */
  timeLabel: string;
  /** 0-based position among the shown rows. */
  position: number;
  total: number;
  onPrevious: () => void;
  onNext: () => void;
  onBack: () => void;
  /** `null` draws "mark read" inert (no write). */
  onHandled: (() => void) | null;
  actions?: InboxActions;
  snoozeOpen: boolean;
  onSnoozeOpen: (open: boolean) => void;
}) {
  const [moreOpen, setMoreOpen] = useState(false);
  const [reply, setReply] = useState("");
  useEffect(() => setReply(""), [item.id]);
  const busy = actions?.pendingIds.has(item.id) ?? false;
  const submitReply = (event: FormEvent) => {
    event.preventDefault();
    const text = reply.trim();
    if (!text || busy || !actions) return;
    actions.onReply(item, text);
    setReply("");
  };
  const detail = item.detail;
  const card = detail?.card ?? null;
  const crumb = detail?.crumb ?? null;
  const dueAction = item.done ? actions?.onReopen : actions?.onDone;
  const dueEnabled = Boolean(dueAction) && !busy;
  const doneLabel = item.snoozed
    ? copy.read.unsnooze
    : item.done
      ? copy.read.reopen
      : copy.read.done;
  const facts = card
    ? [
        card.priority
          ? formatCopy(copy.read.priority, { value: card.priority })
          : null,
        card.due ? formatCopy(copy.read.due, { date: card.due }) : null,
        card.comments !== undefined
          ? pluralCopy(
              {
                one: copy.read.comments_one,
                other: copy.read.comments_other,
              },
              card.comments,
            )
          : null,
      ]
        .filter(Boolean)
        .join(" ")
    : "";
  const disabledHint = actions ? undefined : copy.read.actionUnavailable;
  return (
    <main
      data-f="read"
      aria-label={copy.read.label}
      className="flex h-full min-w-0 flex-1 flex-col bg-popover dark:bg-card"
    >
      <div
        data-f="rbar"
        className="grid h-11 flex-none grid-cols-[1fr_auto_1fr] items-center border-b border-border bg-popover px-1 dark:bg-card"
      >
        <div>
          <button
            data-f="back"
            type="button"
            aria-label={copy.read.back}
            onClick={onBack}
            className="inline-flex h-11 cursor-pointer items-center gap-0 rounded-[10px] border-0 bg-transparent pr-2 pl-0.5 text-(length:--type-scale-17) leading-[22px] whitespace-nowrap text-primary outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
          >
            <ChevronLeft
              aria-hidden="true"
              className="size-[26px]"
              strokeWidth={1.8}
            />
            {copy.title}
          </button>
        </div>
        <div />
        <div className="flex items-center justify-end">
          <button
            data-f="ib"
            type="button"
            aria-label={copy.read.previous}
            aria-disabled={position <= 0 ? true : undefined}
            onClick={position > 0 ? onPrevious : undefined}
            className={BAR_BUTTON_CLASS}
          >
            <ChevronUp
              aria-hidden="true"
              className="size-6"
              strokeWidth={1.8}
            />
          </button>
          <button
            data-f="ib"
            type="button"
            aria-label={copy.read.next}
            aria-disabled={position >= total - 1 ? true : undefined}
            onClick={position < total - 1 ? onNext : undefined}
            className={BAR_BUTTON_CLASS}
          >
            <ChevronDown
              aria-hidden="true"
              className="size-6"
              strokeWidth={1.8}
            />
          </button>
          <button
            data-f="ib"
            type="button"
            aria-label={copy.read.more}
            aria-haspopup="dialog"
            aria-expanded={moreOpen}
            onClick={() => setMoreOpen(true)}
            className={BAR_BUTTON_CLASS}
          >
            <svg
              aria-hidden="true"
              viewBox="0 0 24 24"
              className="size-6"
              fill="currentColor"
            >
              <circle cx="5.5" cy="12" r="1.3" />
              <circle cx="12" cy="12" r="1.3" />
              <circle cx="18.5" cy="12" r="1.3" />
            </svg>
          </button>
        </div>
      </div>

      <div
        data-f="rbody"
        className="min-h-0 flex-1 overflow-auto px-4 pt-4 pb-4"
      >
        {detail ? (
          <>
            <div data-f="event" className="flex items-center gap-2.5">
              <Mark
                person={detail.event.person}
                size={40}
                text={item.avatarText}
              />
              <div className="min-w-0 flex-1">
                <div className="text-(length:--type-scale-15) leading-[21px]">
                  <Words segments={detail.event.segments} />
                </div>
                <div className="text-(length:--type-scale-13) leading-[18px] text-muted-foreground">
                  {copy.kinds[item.kind]} · {timeLabel}
                </div>
              </div>
            </div>
            {card ? (
              <h1 className="mt-3 mb-1.5 text-2xl leading-8 font-bold tracking-[-0.015em]">
                {card.title}
              </h1>
            ) : null}
            {crumb ? (
              <nav
                data-f="crumb"
                aria-label={copy.read.crumb}
                className="text-(length:--type-scale-13) leading-[18px] text-muted-foreground"
              >
                {[crumb.department?.name, crumb.board]
                  .filter(Boolean)
                  .join(" · ")}
                {crumb.key ? (
                  <>
                    {" · "}
                    <span className="font-mono">{crumb.key}</span>
                  </>
                ) : null}
              </nav>
            ) : null}
            {facts ? (
              <div className="mt-0.5 text-sm leading-5 text-muted-foreground">
                {facts}
              </div>
            ) : card ? null : (
              <div className="mt-0.5 text-sm leading-5 text-muted-foreground">
                {detail.event.when}
              </div>
            )}

            {card && (card.approvable || card.changes.length > 0) ? (
              <div
                data-f="card"
                className="mt-4 rounded-2xl border border-border bg-popover p-4 dark:bg-card"
              >
                {card.approvable ? (
                  <div className="text-(length:--type-scale-15) leading-[21px]">
                    {detail.event.when}
                  </div>
                ) : null}
                {card.changes.length > 0 ? (
                  <dl className="m-0 grid grid-cols-[96px_minmax(0,1fr)] gap-x-3 gap-y-2 text-(length:--type-scale-15) leading-[21px]">
                    {card.changes.map((change) => (
                      <PhoneChange key={change.label} change={change} />
                    ))}
                  </dl>
                ) : null}
                {card.approvable ? (
                  <>
                    <div data-f="acts" className="mt-3 flex gap-2">
                      <button
                        type="button"
                        aria-disabled={!actions || busy ? true : undefined}
                        title={disabledHint}
                        onClick={
                          actions && !busy
                            ? () => actions.onApprove(item)
                            : undefined
                        }
                        className={cn(BIG_BUTTON_CLASS, PRIMARY_CLASS)}
                      >
                        {copy.read.approve}
                      </button>
                      <button
                        type="button"
                        aria-disabled={!actions || busy ? true : undefined}
                        title={disabledHint}
                        onClick={
                          actions && !busy
                            ? () => actions.onRequestChanges(item)
                            : undefined
                        }
                        className={cn(BIG_BUTTON_CLASS, SECONDARY_CLASS)}
                      >
                        {copy.read.requestChanges}
                      </button>
                    </div>
                    <div className="mt-2.5 text-(length:--type-scale-13) leading-[18px] text-muted-foreground">
                      {copy.read.approveNote}
                    </div>
                  </>
                ) : null}
              </div>
            ) : null}

            {detail.openHref ? (
              <a
                data-f="open"
                href={detail.openHref}
                className="mx-[-16px] mt-1 flex min-h-14 items-center gap-3 px-4 py-2 text-base leading-[22px] font-semibold text-primary no-underline outline-none focus-visible:ring-2 focus-visible:ring-focus-ring focus-visible:ring-inset"
              >
                <span className="min-w-0 flex-1">{copy.read.openItem}</span>
                <ChevronRight
                  aria-hidden="true"
                  className="size-[18px]"
                  strokeWidth={1.8}
                />
              </a>
            ) : (
              <button
                data-f="open"
                type="button"
                aria-disabled="true"
                title={copy.read.openUnavailable}
                className="mx-[-16px] mt-1 flex min-h-14 w-[calc(100%+32px)] cursor-not-allowed items-center gap-3 border-0 bg-transparent px-4 py-2 text-left text-base leading-[22px] font-semibold text-primary opacity-60 outline-none"
              >
                <span className="min-w-0 flex-1">{copy.read.openItem}</span>
              </button>
            )}

            {detail.comment ? (
              <section aria-label={copy.read.commentsLatest}>
                <h2 className="m-0 pt-2 pb-0.5 text-(length:--type-scale-17) leading-[22px] font-semibold">
                  {copy.read.commentsLatest}
                </h2>
                <div data-f="cm" className="flex gap-2.5 py-2.5">
                  <Mark person={detail.comment.person} size={32} />
                  <div className="min-w-0 flex-1">
                    <div className="flex items-baseline gap-2">
                      <b className="text-(length:--type-scale-15) leading-5 font-semibold">
                        {detail.comment.person.name}
                      </b>
                      <time className="text-(length:--type-scale-13) leading-[18px] text-muted-foreground">
                        {detail.comment.time}
                      </time>
                    </div>
                    <p className="m-0 mt-0.5 text-(length:--type-scale-15) leading-[21px]">
                      {detail.comment.text}
                    </p>
                  </div>
                </div>
              </section>
            ) : null}

            {detail.replyTo ? (
              <form
                data-f="reply"
                onSubmit={submitReply}
                className="mt-2 flex h-11 items-center gap-1 rounded-[22px] bg-state-hover-strong pr-1.5 pl-4"
              >
                <input
                  type="text"
                  value={reply}
                  disabled={!actions}
                  title={disabledHint}
                  aria-label={copy.read.replyLabel}
                  placeholder={formatCopy(copy.read.replyPlaceholder, {
                    name: detail.replyTo,
                  })}
                  onChange={(event) => setReply(event.target.value)}
                  className="h-11 min-w-0 flex-1 border-0 bg-transparent px-0 text-base leading-[22px] text-foreground outline-none placeholder:text-meta-foreground"
                />
                {reply.trim() ? (
                  <button
                    type="submit"
                    aria-disabled={busy ? true : undefined}
                    className="inline-flex h-9 cursor-pointer items-center rounded-[18px] border-0 bg-primary px-4 text-(length:--type-scale-15) font-semibold text-primary-foreground outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
                  >
                    {copy.read.send}
                  </button>
                ) : null}
              </form>
            ) : null}
          </>
        ) : null}
      </div>

      <div
        data-f="foot"
        className="flex flex-none gap-2 border-t border-border bg-popover px-4 pt-2 pb-[max(0.5rem,env(safe-area-inset-bottom))] dark:bg-card"
      >
        <button
          data-f="done"
          type="button"
          aria-disabled={dueEnabled ? undefined : true}
          title={disabledHint}
          onClick={
            dueEnabled
              ? () => (item.done ? actions?.onReopen : actions?.onDone)?.(item)
              : undefined
          }
          className={cn(BIG_BUTTON_CLASS, PRIMARY_CLASS)}
        >
          {doneLabel}
        </button>
        <button
          data-f="snooze"
          type="button"
          aria-haspopup="dialog"
          aria-expanded={snoozeOpen}
          aria-disabled={actions && !busy ? undefined : true}
          title={disabledHint}
          onClick={actions && !busy ? () => onSnoozeOpen(true) : undefined}
          className={cn(BIG_BUTTON_CLASS, SECONDARY_CLASS)}
        >
          {copy.read.snooze}
        </button>
      </div>

      <PhoneSheet
        open={snoozeOpen}
        onOpenChange={onSnoozeOpen}
        title={copy.read.snoozeMenu}
        closeLabel={copy.read.close}
      >
        {(["hour", "tomorrow", "next-week"] as const).map((id: InboxSnooze) => (
          <button
            key={id}
            type="button"
            onClick={() => {
              onSnoozeOpen(false);
              actions?.onSnooze(item, id);
            }}
            className={SHEET_ROW_CLASS}
          >
            {copy.read.snoozeOptions[id]}
          </button>
        ))}
      </PhoneSheet>
      <PhoneSheet
        open={moreOpen}
        onOpenChange={setMoreOpen}
        title={copy.read.more}
        closeLabel={copy.read.close}
      >
        <button
          type="button"
          aria-disabled={onHandled ? undefined : true}
          title={onHandled ? undefined : copy.read.handledUnavailable}
          onClick={
            onHandled
              ? () => {
                  setMoreOpen(false);
                  onHandled();
                }
              : undefined
          }
          className={SHEET_ROW_CLASS}
        >
          {copy.read.handled}
        </button>
        {!item.unread &&
        !item.done &&
        !item.snoozed &&
        actions?.onMarkUnread ? (
          <button
            data-f="mark-unread"
            type="button"
            aria-disabled={busy ? true : undefined}
            onClick={
              busy
                ? undefined
                : () => {
                    setMoreOpen(false);
                    actions.onMarkUnread?.(item);
                  }
            }
            className={SHEET_ROW_CLASS}
          >
            {copy.read.markUnread}
          </button>
        ) : null}
        <button
          type="button"
          aria-disabled={!actions || busy ? true : undefined}
          title={disabledHint}
          onClick={
            actions && !busy
              ? () => {
                  setMoreOpen(false);
                  actions.onMute(item);
                }
              : undefined
          }
          className={SHEET_ROW_CLASS}
        >
          {item.muted ? copy.read.unmute : copy.read.mute}
        </button>
      </PhoneSheet>
    </main>
  );
}

function PhoneChange({
  change,
}: {
  change: { label: string; value: string; changed?: string };
}) {
  const index = change.changed ? change.value.indexOf(change.changed) : -1;
  return (
    <>
      <dt className="text-muted-foreground">{change.label}</dt>
      <dd className="m-0">
        {change.changed && index >= 0 ? (
          <>
            {change.value.slice(0, index)}
            <ins className="rounded-[4px] bg-status-chip-done px-1 no-underline">
              {change.changed}
            </ins>
            {change.value.slice(index + change.changed.length)}
          </>
        ) : (
          change.value
        )}
      </dd>
    </>
  );
}
