import {
  messageActionGrants,
  mentionsViewer,
  splitByMentions,
  type ChatChannelCapabilities,
  type ChatMessage,
  type MentionSegment,
  type PendingMessage,
} from "@notrelix/features-chat/core";
import { copy } from "../copy";

/** The list counts as "at the end" while the newest message is within this many points of the bottom. */
export const AT_END_THRESHOLD = 96;

export interface ScrollMetrics {
  readonly contentOffset: { readonly y: number };
  readonly contentSize: { readonly height: number };
  readonly layoutMeasurement: { readonly height: number };
}

/** Points between the bottom of the visible area and the end of the content. */
export function distanceFromEnd(metrics: ScrollMetrics): number {
  return Math.max(
    0,
    metrics.contentSize.height -
      (metrics.contentOffset.y + metrics.layoutMeasurement.height),
  );
}

/** How many messages from other people arrived after `afterSequence` (the "N tin mới" of the jump pill). */
export function countNewFromOthers(
  messages: readonly ChatMessage[],
  afterSequence: number,
  viewerId: string,
): number {
  return messages.filter(
    (message) =>
      message.sequence > afterSequence &&
      message.authorId !== viewerId &&
      message.kind === "user" &&
      !message.deleted,
  ).length;
}

/** The text a message shows: its content, or the notice that replaces a deleted one. */
export function displayText(message: ChatMessage): string {
  if (message.deleted) {
    return message.removedByModerator
      ? copy.message.deletedByModerator
      : copy.message.deleted;
  }
  return message.content ?? "";
}

export interface MessageActionContext {
  readonly viewerId: string;
  readonly archived: boolean;
  readonly capabilities: ChatChannelCapabilities | undefined;
  /** False inside a thread, where "reply" would nest a thread in a thread. */
  readonly allowReply: boolean;
  readonly pinned: boolean;
}

export interface MessageActions {
  readonly react: boolean;
  readonly reply: boolean;
  readonly copy: boolean;
  readonly pin: boolean;
  readonly unpin: boolean;
  readonly edit: boolean;
  readonly remove: boolean;
}

/** What the long-press menu offers for one message: the server's grants, and edit/delete for the viewer's own live messages. */
export function messageActionsFor(
  message: ChatMessage,
  context: MessageActionContext,
): MessageActions {
  const live = !message.deleted && message.kind === "user";
  const grants = messageActionGrants({
    archived: context.archived,
    postRefused: context.capabilities?.canPost === false,
    canReact: context.capabilities?.canReact,
    canPin: context.capabilities?.canPin,
    canModerate: context.capabilities?.canModerate,
  });
  const own = message.authorId === context.viewerId;
  return {
    react: live && grants.react,
    reply: live && grants.reply && context.allowReply,
    copy: live && (message.content ?? "").length > 0,
    pin: live && grants.pin && !context.pinned,
    unpin: live && grants.pin && context.pinned,
    edit: live && own && grants.editOwn && !message.stickerId,
    remove: live && own && grants.deleteOwn,
  };
}

/** Whether any action is offered (a tombstone or a system line opens no menu). */
export const hasActions = (actions: MessageActions): boolean =>
  Object.values(actions).some(Boolean);

/** A pending send as a displayable line: its status, and the sentence for a failure. */
export function pendingStatus(pending: PendingMessage): {
  readonly sending: boolean;
  readonly failed: boolean;
  readonly retryable: boolean;
  readonly note: string | null;
} {
  if (pending.status === "sending")
    return {
      sending: true,
      failed: false,
      retryable: false,
      note: copy.message.sending,
    };
  const limited = pending.limit !== null && pending.limit !== undefined;
  return {
    sending: false,
    failed: true,
    retryable: pending.failure !== "refused",
    note: limited ? copy.message.failedRateLimited : copy.message.failed,
  };
}

/** The content split at its mentions, flagged when the viewer is the one mentioned. */
export function contentSegments(
  message: ChatMessage,
  viewerId: string,
): { readonly segments: MentionSegment[]; readonly mentionsMe: boolean } {
  return {
    segments: splitByMentions(displayText(message), message.mentions),
    mentionsMe: mentionsViewer(message, viewerId),
  };
}

/** The reaction toggle a tap makes: add when the viewer has not reacted with that emoji, else remove. */
export function reactionChange(
  message: ChatMessage,
  emoji: string,
): {
  readonly messageId: string;
  readonly kind: string;
  readonly add: boolean;
} {
  const mine =
    message.reactions?.some((r) => r.emoji === emoji && r.reactedByMe) ?? false;
  return { messageId: message.id, kind: emoji, add: !mine };
}
