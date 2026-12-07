import {
  Fragment,
  useEffect,
  useRef,
  useState,
  type KeyboardEvent,
} from "react";
import {
  Check,
  CheckSquare,
  Eye,
  FileText,
  Lock,
  MessageSquare,
  X,
} from "lucide-react";
import { ScrollTabs, cn } from "@notrelix/ui-web";
import { fillDocCopy, type DocPageCopy } from "./doc-page.copy";
import {
  isRestrictedTask,
  type DocCommentView,
  type DocActivityPanel,
  type DocFilesPanel,
  type DocMentionPeople,
  type DocPageCallbacks,
  type DocPanelTab,
  type DocRelatedDoc,
  type DocTaskRef,
  type DocTaskResolution,
  type DocTocEntry,
} from "./doc-page-models";
import { DocAvatar, DocStatusDot } from "./doc-page-ui";
import { useDocPhone } from "./use-doc-phone";
import { DocReactionBar } from "./doc-reaction-bar";
import { DocFilesPanelSurface } from "./doc-files-panel-surface";
import { DocActivityPanelSurface } from "./doc-activity-panel-surface";
import {
  CommentMentionList,
  commentMentionOptions,
  commentMentionToken,
  mentionIdsIn,
  type CommentMentionOption,
} from "./doc-comment-mention";

export interface DocSidePanelSurfaceProps {
  readonly copy: DocPageCopy;
  readonly tab: DocPanelTab;
  /** Tasks the page mentions, in reading order. */
  readonly tasks: readonly DocTaskResolution[];
  readonly relatedDocs: readonly DocRelatedDoc[];
  readonly toc: readonly DocTocEntry[];
  readonly comments: readonly DocCommentView[];
  /** The selected text a comment is being written on, when there is one. */
  readonly pendingQuote?: string | null;
  readonly canComment?: boolean;
  /** The page's attachments; without it the panel has no Files tab. */
  readonly files?: DocFilesPanel;
  /** The page's activity feed (UC-DCT-J08); without it the panel has no Activity tab. */
  readonly activity?: DocActivityPanel;
  /** The people "@" offers in a comment field (the host's server read; only people who can view the page); omitted offers none. */
  readonly mentionPeople?: DocMentionPeople;
  /**
   * Where the viewer had read the comments when the page opened (UC-COL-G14):
   * the "read up to here" line goes above the first thread with something new
   * from someone else. `null` or absent draws no line.
   */
  readonly commentsReadBoundary?: string | null;
  /** New comments from someone else wait in the Comments tab: its label gets a dot. */
  readonly commentsUnread?: boolean;
  readonly callbacks?: DocPageCallbacks;
}

/**
 * Where the "read up to here" line goes in the oldest-first threads
 * (UC-COL-G14, artboard Col-Unread-Page-Comments): above the first thread
 * whose starter or a reply by someone else came after the boundary, with the
 * number of such comments from there on. Nothing read before, or nothing new:
 * no line.
 */
export function pageReadUpToHere(
  threads: readonly DocCommentView[],
  boundary: string | null | undefined,
): { index: number; unread: number } | null {
  if (!boundary) return null;
  const readAt = Date.parse(boundary);
  const isNew = (comment: DocCommentView) =>
    !comment.mine && !!comment.at && Date.parse(comment.at) > readAt;
  let index = -1;
  let unread = 0;
  threads.forEach((thread, at) => {
    const fresh = [thread, ...(thread.replies ?? [])].filter(isNew).length;
    if (fresh === 0) return;
    if (index < 0) index = at;
    unread += fresh;
  });
  return index < 0 ? null : { index, unread };
}

const ITEM =
  "-mx-2 flex items-start gap-[9px] rounded-[8px] p-2 no-underline hover:bg-state-hover";

const SECTION_TITLE =
  "mb-2 flex items-center gap-1.5 text-crumb leading-[1.45] font-semibold text-muted-foreground";

function dueDetail(task: DocTaskRef, copy: DocPageCopy) {
  const b = copy.blocks.due;
  const due = task.due;
  if (!due) return null;
  switch (due.kind) {
    case "overdue":
      return (
        <span className="font-semibold text-danger-text">
          {fillDocCopy(due.days === 1 ? b.overdue_one : b.overdue_other, {
            count: due.days,
          })}
        </span>
      );
    case "today":
      return <span className="font-semibold text-warning-text">{b.today}</span>;
    default:
      return <span>{due.label}</span>;
  }
}

function TaskItem({
  task,
  copy,
}: {
  task: DocTaskResolution;
  copy: DocPageCopy;
}) {
  if (isRestrictedTask(task)) {
    return (
      <div className={ITEM}>
        <Lock
          aria-hidden="true"
          className="mt-0.5 size-3.5 shrink-0 stroke-[1.8]"
        />
        <span>
          <b className="block text-compact leading-[1.4] font-normal text-meta-foreground italic">
            {copy.panel.restrictedTask}
          </b>
          <small className="mt-0.5 flex flex-wrap items-center gap-1.5 text-metadata leading-[1.45] text-meta-foreground tracking-normal">
            {copy.panel.restrictedHint}
          </small>
        </span>
      </div>
    );
  }
  const done = task.status === "done";
  return (
    <a href={task.href} className={ITEM}>
      <DocStatusDot status={task.status} className="mt-[5px]" />
      <span className="min-w-0">
        <b className="block text-compact leading-[1.4] font-medium text-foreground">
          {task.title}
        </b>
        <small className="mt-0.5 flex flex-wrap items-center gap-1.5 text-metadata leading-[1.45] text-meta-foreground tracking-normal">
          <span className="font-mono">{task.key}</span>
          {done && task.due?.kind === "done" ? (
            fillDocCopy(copy.panel.completedOn, { date: task.due.label })
          ) : (
            <>
              {task.assignee ? `${task.assignee.name} ·` : null}
              {dueDetail(task, copy)}
            </>
          )}
        </small>
      </span>
    </a>
  );
}

function LinksPanel({
  copy,
  tasks,
  relatedDocs,
}: Pick<DocSidePanelSurfaceProps, "copy" | "tasks" | "relatedDocs">) {
  const p = copy.panel;
  return (
    <>
      <section>
        <h3 className={SECTION_TITLE}>
          {p.mentionedTasks}
          <span className="font-normal text-meta-foreground">
            {tasks.length}
          </span>
        </h3>
        {tasks.length === 0 ? (
          <p className="text-compact leading-[1.45] text-meta-foreground">
            {p.linksEmpty}
          </p>
        ) : (
          tasks.map((task) => (
            <TaskItem key={task.id} task={task} copy={copy} />
          ))
        )}
      </section>
      {relatedDocs.length > 0 ? (
        <section>
          <h3 className={SECTION_TITLE}>{p.mentionedIn}</h3>
          {relatedDocs.map((item) => {
            const Icon = item.kind === "doc" ? FileText : CheckSquare;
            return (
              <a key={item.id} href={item.href} className={ITEM}>
                <Icon
                  aria-hidden="true"
                  className="mt-0.5 size-3.5 shrink-0 stroke-[1.8]"
                />
                <span className="min-w-0">
                  <b className="block text-compact leading-[1.4] font-medium text-foreground">
                    {item.title}
                  </b>
                  <small className="mt-0.5 flex flex-wrap items-center gap-1.5 text-metadata leading-[1.45] text-meta-foreground tracking-normal">
                    {item.detail}
                  </small>
                </span>
              </a>
            );
          })}
        </section>
      ) : null}
    </>
  );
}

function TocPanel({
  copy,
  toc,
  callbacks,
}: Pick<DocSidePanelSurfaceProps, "copy" | "toc" | "callbacks">) {
  const p = copy.panel;
  return (
    <nav aria-label={p.tocNav} className="flex flex-col gap-px">
      {toc.length === 0 ? (
        <small className="text-metadata text-meta-foreground leading-[1.45] tracking-normal">
          {p.tocEmpty}
        </small>
      ) : (
        toc.map((entry) => (
          <a
            key={entry.id}
            href={`#${entry.id}`}
            aria-current={entry.active ? "location" : undefined}
            onClick={(event) => {
              event.preventDefault();
              callbacks?.onTocSelect?.(entry.id);
            }}
            className={cn(
              "-mx-2 block rounded-[7px] px-2 py-1.5 text-compact leading-[1.4] text-muted-foreground no-underline",
              !entry.active && "hover:bg-state-hover hover:text-foreground",
              entry.level === 1 && "font-semibold text-foreground",
              entry.level === 2 && "pl-5",
              entry.level === 3 && "pl-8",
              entry.level === 4 && "pl-11",
              entry.active &&
                "bg-state-selected font-semibold text-state-selected-foreground",
            )}
          >
            {entry.text}
          </a>
        ))
      )}
      {toc.length > 0 ? (
        <small className="mt-1.5 block text-metadata text-meta-foreground leading-[1.45] tracking-normal">
          {p.tocNote}
        </small>
      ) : null}
    </nav>
  );
}

const ACTION =
  "inline-flex h-6.5 items-center gap-1 rounded-[6px] border-0 bg-transparent px-[7px] text-crumb leading-none font-medium text-meta-foreground outline-none hover:bg-state-hover hover:text-foreground focus-visible:ring-2 focus-visible:ring-focus-ring";
/** The longest comment the producer stores (Comment.MaxContentLength). */
export const COMMENT_MAX_LENGTH = 10_000;

function Quote({
  comment,
  copy,
  callbacks,
}: Pick<DocSidePanelSurfaceProps, "copy" | "callbacks"> & {
  comment: DocCommentView;
}) {
  const c = copy.comments;
  if (!comment.quote) return null;
  const base =
    "block w-full rounded-[5px] border-0 bg-doc-highlight px-[7px] py-1 text-left text-crumb leading-[1.45] text-doc-body";
  if (comment.anchored && !comment.detached)
    return (
      <button
        type="button"
        title={c.showInPage}
        onClick={() => callbacks?.onCommentSelect?.(comment.id)}
        className={cn(
          base,
          "mb-2 outline-none focus-visible:ring-2 focus-visible:ring-focus-ring",
        )}
      >
        {comment.quote}
      </button>
    );
  return (
    <>
      <div
        className={cn(
          base,
          comment.detached ? "mb-1.5 line-through opacity-80" : "mb-2",
        )}
      >
        {comment.quote}
      </div>
      {comment.detached ? (
        <span className="mb-2 inline-flex h-5.5 items-center rounded-full bg-warning-subtle px-2 text-metadata leading-none font-semibold text-foreground">
          {c.detached}
        </span>
      ) : null}
    </>
  );
}

function CommentRow({
  comment,
  copy,
  canComment,
  callbacks,
  confirmingId,
  setConfirmingId,
  onReply,
}: Pick<DocSidePanelSurfaceProps, "copy" | "canComment" | "callbacks"> & {
  comment: DocCommentView;
  confirmingId: string | null;
  setConfirmingId: (id: string | null) => void;
  /** Present on a thread starter only: replies join the thread. */
  onReply?: () => void;
}) {
  const c = copy.comments;
  return (
    <div
      id={`comment-${comment.id}`}
      aria-current={comment.active ? "true" : undefined}
      className={cn(
        "group flex gap-2.5 rounded-[8px]",
        comment.active && "-mx-1.5 bg-state-selected px-1.5 py-1",
        comment.resolved && "opacity-70",
      )}
    >
      <DocAvatar
        person={comment.author}
        className="size-7 text-mark-sm leading-none"
      />
      <div className="min-w-0 flex-1">
        <div className="flex items-center gap-1.5 text-compact leading-[1.45]">
          <b className="font-semibold">{comment.author.name}</b>
          <time className="text-metadata leading-[1.45] text-meta-foreground">
            {comment.when}
          </time>
        </div>
        <p className="mt-0.5 text-nav leading-[1.55] font-normal text-doc-body">
          {comment.body}
        </p>
        <DocReactionBar
          copy={copy}
          reactions={comment.reactions ?? []}
          onToggle={
            canComment && callbacks?.onCommentReact
              ? (emoji, on) => callbacks.onCommentReact?.(comment.id, emoji, on)
              : undefined
          }
        />
        {comment.resolved && onReply ? (
          <span className="mt-1 inline-flex items-center gap-1 text-micro leading-[1.45] font-semibold text-meta-foreground">
            <Check aria-hidden="true" className="size-3" />
            {c.resolve}
          </span>
        ) : null}
        {confirmingId === comment.id ? (
          <div
            role="group"
            aria-label={c.deleteConfirm}
            className="mt-1.5 flex flex-wrap items-center gap-1.5"
          >
            <span className="text-crumb leading-[1.45] text-foreground">
              {c.deleteConfirm}
            </span>
            <button
              type="button"
              onClick={() => {
                setConfirmingId(null);
                callbacks?.onCommentDelete?.(comment.id);
              }}
              className="h-6 rounded-[6px] border-0 bg-danger-subtle px-2 text-crumb font-medium text-danger-text outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
            >
              {c.delete}
            </button>
            <button
              type="button"
              onClick={() => setConfirmingId(null)}
              className="h-6 rounded-[6px] border border-line-strong bg-transparent px-2 text-crumb text-foreground outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
            >
              {c.deleteKeep}
            </button>
          </div>
        ) : (
          <div className="mt-1 flex flex-wrap items-center gap-0.5">
            {onReply && canComment && !comment.resolved ? (
              <button type="button" onClick={onReply} className={ACTION}>
                {c.replyAction}
              </button>
            ) : null}
            {onReply &&
            !comment.resolved &&
            canComment &&
            comment.canResolve ? (
              <button
                type="button"
                onClick={() => callbacks?.onCommentResolve?.(comment.id)}
                className={ACTION}
              >
                {c.resolveAction}
              </button>
            ) : null}
            {onReply && comment.resolved && canComment && comment.canResolve ? (
              <button
                type="button"
                onClick={() => callbacks?.onCommentReopen?.(comment.id)}
                className={ACTION}
              >
                {c.reopenAction}
              </button>
            ) : null}
            {comment.mine || comment.canDelete ? (
              <button
                type="button"
                aria-label={c.delete}
                title={c.delete}
                onClick={() => setConfirmingId(comment.id)}
                className={ACTION}
              >
                {c.deleteAction}
              </button>
            ) : null}
          </div>
        )}
      </div>
    </div>
  );
}

function CommentsPanel({
  copy,
  comments,
  canComment,
  mentionPeople,
  commentsReadBoundary,
  callbacks,
}: Pick<
  DocSidePanelSurfaceProps,
  | "copy"
  | "comments"
  | "canComment"
  | "mentionPeople"
  | "commentsReadBoundary"
  | "callbacks"
>) {
  const c = copy.comments;
  const [showResolved, setShowResolved] = useState(false);
  const [confirmingId, setConfirmingId] = useState<string | null>(null);
  const [replyingId, setReplyingId] = useState<string | null>(null);
  const resolvedCount = comments.filter((comment) => comment.resolved).length;
  const shown = showResolved
    ? comments
    : comments.filter((comment) => !comment.resolved);
  const readLine = pageReadUpToHere(shown, commentsReadBoundary);

  return (
    <div className="flex flex-col gap-3">
      {resolvedCount > 0 ? (
        <label className="flex items-center gap-1.5 text-crumb leading-[1.45] text-muted-foreground">
          <input
            type="checkbox"
            checked={showResolved}
            onChange={(event) => setShowResolved(event.target.checked)}
            className="size-3.5 accent-primary"
          />
          {c.showResolved} ({resolvedCount})
        </label>
      ) : null}
      {shown.length === 0 ? (
        <div className="flex flex-col items-center gap-2.5 px-2 py-10 text-center">
          <span className="grid size-14 place-items-center rounded-[16px] bg-state-hover text-muted-foreground">
            <MessageSquare aria-hidden="true" className="size-6" />
          </span>
          <b className="text-subheading font-semibold text-foreground">
            {c.emptyTitle}
          </b>
          <p className="m-0 max-w-[44ch] text-compact leading-[1.55] text-muted-foreground">
            {c.empty}
          </p>
        </div>
      ) : null}
      {shown.map((comment, index) => (
        <Fragment key={comment.id}>
          {index === readLine?.index ? (
            <div
              role="separator"
              aria-label={fillDocCopy(c.readUpToHereLabel, {
                count: readLine.unread,
              })}
              data-read-up-to-here=""
              className="flex items-center gap-2.5 text-metadata leading-[1.45] font-semibold text-primary before:h-px before:flex-1 before:bg-primary/45 after:h-px after:flex-1 after:bg-primary/45"
            >
              {c.readUpToHere}
            </div>
          ) : null}
          <div>
            <Quote comment={comment} copy={copy} callbacks={callbacks} />
            <CommentRow
              comment={comment}
              copy={copy}
              canComment={canComment}
              callbacks={callbacks}
              confirmingId={confirmingId}
              setConfirmingId={setConfirmingId}
              onReply={() => setReplyingId(comment.id)}
            />
            {comment.replies?.map((reply) => (
              <div key={reply.id} className="mt-2 pl-[38px]">
                <CommentRow
                  comment={reply}
                  copy={copy}
                  canComment={canComment}
                  callbacks={callbacks}
                  confirmingId={confirmingId}
                  setConfirmingId={setConfirmingId}
                />
              </div>
            ))}
            {replyingId === comment.id && canComment ? (
              <div className="mt-2 pl-[38px]">
                <CommentField
                  copy={copy}
                  label={c.reply}
                  placeholder={c.replyPlaceholder}
                  autoFocus
                  people={mentionPeople}
                  onMentionQuery={callbacks?.onCommentMentionQuery}
                  onSend={(body, mentionIds, mentionTeamIds) => {
                    if (mentionTeamIds.length > 0)
                      callbacks?.onCommentCreate?.(
                        body,
                        comment.id,
                        mentionIds,
                        mentionTeamIds,
                      );
                    else if (mentionIds.length > 0)
                      callbacks?.onCommentCreate?.(
                        body,
                        comment.id,
                        mentionIds,
                      );
                    else callbacks?.onCommentCreate?.(body, comment.id);
                    setReplyingId(null);
                  }}
                  onCancel={() => setReplyingId(null)}
                />
              </div>
            ) : null}
          </div>
        </Fragment>
      ))}
    </div>
  );
}

/** A text field with its Send button and the length check (the page composer and a reply). */
function CommentField({
  copy,
  label,
  placeholder,
  autoFocus,
  focusKey,
  people,
  onMentionQuery,
  onSend,
  onCancel,
}: Pick<DocSidePanelSurfaceProps, "copy"> & {
  label: string;
  placeholder: string;
  autoFocus?: boolean;
  /** A change moves the focus into the field. */
  focusKey?: unknown;
  /** Who "@" offers; omitted keeps the field plain. */
  people?: DocMentionPeople;
  /** The text after "@" while the list is open, else `null` (the host reads the people for it). */
  onMentionQuery?: (query: string | null) => void;
  onSend: (
    body: string,
    mentionIds: readonly string[],
    mentionTeamIds: readonly string[],
  ) => void;
  onCancel?: () => void;
}) {
  const c = copy.comments;
  const [draft, setDraft] = useState("");
  const field = useRef<HTMLTextAreaElement | null>(null);
  useEffect(() => {
    if (autoFocus || focusKey) field.current?.focus();
  }, [autoFocus, focusKey]);
  const [token, setToken] = useState<ReturnType<
    typeof commentMentionToken
  > | null>(null);
  const [active, setActive] = useState(0);
  const [mentions, setMentions] = useState<{ id: string; name: string }[]>([]);
  const [teamMentions, setTeamMentions] = useState<
    { id: string; name: string }[]
  >([]);
  const query = people && token ? token.query : null;
  // The host's callback may change every render: only a change of the query reports.
  const report = useRef(onMentionQuery);
  report.current = onMentionQuery;
  useEffect(() => {
    report.current?.(query);
  }, [query]);
  useEffect(() => () => report.current?.(null), []);
  const listOpen = people !== undefined && token !== null;
  const candidates = commentMentionOptions(people);
  const activeIndex = Math.min(active, candidates.length - 1);
  const pick = (option: CommentMentionOption) => {
    if (!token) return;
    const picked = option.kind === "team" ? option.team : option.person;
    setDraft(
      (current) =>
        `${current.slice(0, token.from)}@${picked.name} ${current.slice(token.to)}`,
    );
    (option.kind === "team" ? setTeamMentions : setMentions)((current) => [
      ...current,
      { id: picked.id, name: picked.name },
    ]);
    setToken(null);
    const caret = token.from + picked.name.length + 2;
    requestAnimationFrame(() => {
      field.current?.focus();
      field.current?.setSelectionRange(caret, caret);
    });
  };
  const over = draft.length - COMMENT_MAX_LENGTH;
  const send = () => {
    const body = draft.trim();
    if (!body || over > 0) return;
    onSend(
      body,
      mentionIdsIn(body, mentions),
      mentionIdsIn(body, teamMentions),
    );
    setDraft("");
    setMentions([]);
    setTeamMentions([]);
    setToken(null);
  };
  return (
    <div className="relative flex flex-col gap-1.5">
      {listOpen && people ? (
        <CommentMentionList
          copy={copy}
          people={people}
          activeIndex={activeIndex}
          onPick={pick}
          onHover={setActive}
        />
      ) : null}
      <textarea
        ref={field}
        rows={2}
        value={draft}
        aria-label={label}
        aria-invalid={over > 0 ? true : undefined}
        placeholder={placeholder}
        onChange={(event) => {
          setDraft(event.target.value);
          setToken(
            commentMentionToken(
              event.target.value,
              event.target.selectionStart ?? event.target.value.length,
            ),
          );
          setActive(0);
        }}
        onBlur={() => setToken(null)}
        onKeyDown={(event: KeyboardEvent<HTMLTextAreaElement>) => {
          if (listOpen) {
            if (
              candidates.length > 0 &&
              (event.key === "ArrowDown" || event.key === "ArrowUp")
            ) {
              event.preventDefault();
              const step = event.key === "ArrowDown" ? 1 : -1;
              setActive(
                (current) =>
                  (current + step + candidates.length) % candidates.length,
              );
              return;
            }
            if (
              candidates.length > 0 &&
              ((event.key === "Enter" && !event.shiftKey) ||
                event.key === "Tab")
            ) {
              event.preventDefault();
              const chosen = candidates[activeIndex];
              if (chosen) pick(chosen);
              return;
            }
            if (event.key === "Escape") {
              event.preventDefault();
              event.stopPropagation();
              setToken(null);
              return;
            }
          }
          if (event.key === "Enter" && !event.shiftKey) {
            event.preventDefault();
            send();
          }
        }}
        className={cn(
          "box-border w-full resize-none rounded-[8px] border bg-doc-panel px-2.5 py-2 text-nav leading-[1.5] font-normal text-foreground outline-none placeholder:text-meta-foreground focus-visible:ring-2 focus-visible:ring-focus-ring",
          over > 0 ? "border-danger" : "border-line-strong",
        )}
      />
      <div className="flex items-center gap-2.5">
        {over > 0 ? (
          <span role="alert" className="text-crumb text-danger-text">
            {fillDocCopy(c.tooLong, { max: COMMENT_MAX_LENGTH, over })}
          </span>
        ) : null}
        <span className="flex-1" />
        {onCancel ? (
          <button type="button" onClick={onCancel} className={ACTION}>
            {c.cancel}
          </button>
        ) : null}
        <button
          type="button"
          onClick={send}
          disabled={over > 0 || draft.trim() === ""}
          className="inline-flex h-11 items-center rounded-[7px] border border-primary bg-primary px-4 text-compact leading-none font-semibold text-primary-foreground outline-none focus-visible:ring-2 focus-visible:ring-focus-ring disabled:opacity-50 md:h-8 md:px-3"
        >
          {c.send}
        </button>
      </div>
    </div>
  );
}

/** The panel footer (Final-Docs `.rp` composer): the page comment field, or the read-only note. */
function CommentComposer({
  copy,
  pendingQuote,
  canComment,
  mentionPeople,
  callbacks,
}: Pick<
  DocSidePanelSurfaceProps,
  "copy" | "pendingQuote" | "canComment" | "mentionPeople" | "callbacks"
>) {
  const c = copy.comments;
  return (
    <div className="flex shrink-0 flex-col gap-1.5 border-t border-border px-4 py-3">
      {!canComment ? (
        <div className="flex items-start gap-[9px] rounded-[9px] bg-info-subtle px-3 py-2.5 text-crumb leading-normal text-doc-body">
          <Eye
            aria-hidden="true"
            className="mt-px size-[15px] shrink-0 text-info-text"
          />
          {c.denied}
        </div>
      ) : (
        <>
          {pendingQuote ? (
            <div className="flex items-start gap-1.5 rounded-[8px] border border-line-strong p-1.5">
              <div className="min-w-0 flex-1">
                <span className="block text-micro leading-[1.45] font-semibold text-meta-foreground">
                  {c.onSelection}
                </span>
                <div className="mt-0.5 rounded-[5px] bg-doc-highlight px-[7px] py-1 text-crumb leading-[1.45] text-doc-body">
                  {pendingQuote}
                </div>
              </div>
              <button
                type="button"
                aria-label={c.cancelSelection}
                title={c.cancelSelection}
                onClick={callbacks?.onCommentCancel}
                className="grid size-11 shrink-0 place-items-center rounded-[6px] border-0 bg-transparent text-meta-foreground outline-none hover:bg-state-hover focus-visible:ring-2 focus-visible:ring-focus-ring md:size-6"
              >
                <X aria-hidden="true" className="size-3.5" />
              </button>
            </div>
          ) : null}
          <CommentField
            copy={copy}
            label={c.compose}
            placeholder={
              pendingQuote ? c.composeOnSelection : c.composePlaceholder
            }
            focusKey={pendingQuote}
            people={mentionPeople}
            onMentionQuery={callbacks?.onCommentMentionQuery}
            onSend={(body, mentionIds, mentionTeamIds) =>
              mentionTeamIds.length > 0
                ? callbacks?.onCommentCreate?.(
                    body,
                    undefined,
                    mentionIds,
                    mentionTeamIds,
                  )
                : mentionIds.length > 0
                  ? callbacks?.onCommentCreate?.(body, undefined, mentionIds)
                  : callbacks?.onCommentCreate?.(body)
            }
          />
        </>
      )}
    </div>
  );
}

/**
 * The document side panel (Final-Docs `.rp`): Links, Contents and Comments
 * tabs over a scrolling body, 308 px with its left border.
 */
export function DocSidePanelSurface({
  copy,
  tab,
  tasks,
  relatedDocs,
  toc,
  comments,
  pendingQuote,
  canComment = false,
  files,
  activity,
  mentionPeople,
  commentsReadBoundary,
  commentsUnread = false,
  callbacks,
}: DocSidePanelSurfaceProps) {
  const p = copy.panel;
  const tabs: ReadonlyArray<{
    id: DocPanelTab;
    label: string;
    unread?: boolean;
  }> = [
    {
      id: "links",
      label: `${p.links} ${tasks.length}`,
    },
    ...(files
      ? [
          {
            id: "files" as const,
            label:
              files.status === "ready"
                ? `${p.files} ${files.entries.length}`
                : p.files,
          },
        ]
      : []),
    { id: "toc", label: p.toc },
    {
      id: "comments",
      label: `${p.comments} ${comments.filter((comment) => !comment.resolved).length}`,
      unread: commentsUnread,
    },
    ...(activity ? [{ id: "activity" as const, label: p.activity }] : []),
  ];

  // On a phone the panel is a bottom sheet over the page: a scrim behind it closes it.
  const phone = useDocPhone();
  return (
    <>
      {phone && callbacks?.onPanelOpenChange ? (
        <div
          aria-hidden="true"
          className="fixed inset-0 z-backdrop bg-scrim md:hidden"
          onClick={() => callbacks.onPanelOpenChange?.(false)}
        />
      ) : null}
      <aside
        aria-label={p.label}
        className="box-content flex w-[308px] shrink-0 flex-col border-l border-border bg-doc-panel max-md:fixed max-md:inset-x-0 max-md:bottom-0 max-md:z-dropdown max-md:h-[72%] max-md:w-auto max-md:rounded-t-[16px] max-md:border-t max-md:border-l-0 max-md:shadow-popover"
      >
        <div
          aria-hidden="true"
          className="mx-auto mt-2 mb-1 hidden h-1 w-9 shrink-0 rounded-[2px] bg-line-strong max-md:block"
        />
        <div className="relative shrink-0">
          <ScrollTabs
            aria-label={p.tabs}
            items={tabs.map((entry) => ({
              id: entry.id,
              label: (
                <>
                  {entry.unread ? (
                    // The name says the tab has new comments; the visible label and dot are hidden from it.
                    <span className="sr-only">
                      {fillDocCopy(copy.comments.unreadTab, {
                        label: entry.label,
                      })}
                    </span>
                  ) : null}
                  <span aria-hidden={entry.unread || undefined}>
                    {entry.label}
                  </span>
                  {entry.unread ? (
                    <span
                      aria-hidden="true"
                      data-unread-dot=""
                      className="ml-[5px] inline-block size-[7px] rounded-full bg-primary align-[1px]"
                    />
                  ) : null}
                </>
              ),
            }))}
            value={tab}
            onValueChange={(id) =>
              callbacks?.onPanelTab?.(id as (typeof tabs)[number]["id"])
            }
            className="border-b border-border pr-11 pl-3 max-md:pr-12"
          />
          {callbacks?.onPanelOpenChange ? (
            <button
              type="button"
              aria-label={p.close}
              title={p.close}
              onClick={() => callbacks.onPanelOpenChange?.(false)}
              className="absolute top-1/2 right-3 grid size-7 max-md:size-11 max-md:right-0 max-md:rounded-none max-md:bg-doc-panel -translate-y-1/2 shrink-0 place-items-center rounded-[7px] text-meta-foreground outline-none hover:bg-state-hover hover:text-foreground focus-visible:ring-2 focus-visible:ring-focus-ring"
            >
              <X aria-hidden="true" className="size-4 stroke-[1.8]" />
            </button>
          ) : null}
        </div>
        <div
          role="tabpanel"
          aria-label={tabs.find((entry) => entry.id === tab)?.label}
          className="flex min-h-0 flex-1 flex-col gap-[18px] overflow-auto px-4 py-3.5"
        >
          {tab === "links" ? (
            <LinksPanel copy={copy} tasks={tasks} relatedDocs={relatedDocs} />
          ) : null}
          {tab === "files" && files ? (
            <DocFilesPanelSurface copy={copy} files={files} />
          ) : null}
          {tab === "activity" && activity ? (
            <DocActivityPanelSurface copy={copy} activity={activity} />
          ) : null}
          {tab === "toc" ? (
            <TocPanel copy={copy} toc={toc} callbacks={callbacks} />
          ) : null}
          {tab === "comments" ? (
            <CommentsPanel
              copy={copy}
              comments={comments}
              canComment={canComment}
              mentionPeople={mentionPeople}
              commentsReadBoundary={commentsReadBoundary}
              callbacks={callbacks}
            />
          ) : null}
        </div>
        {tab === "comments" ? (
          <CommentComposer
            copy={copy}
            pendingQuote={pendingQuote}
            canComment={canComment}
            mentionPeople={mentionPeople}
            callbacks={callbacks}
          />
        ) : null}
      </aside>
    </>
  );
}
