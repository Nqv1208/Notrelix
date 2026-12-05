import {
  CHAT_LIMITS,
  activeTrigger,
  buildMentionInputs,
  checkMessageContent,
  filterByQuery,
  insertMention,
  type ActiveTrigger,
  type ChatMentionInput,
  type ChatMentionables,
  type TrackedMention,
} from "@notrelix/features-chat/core";

/** A person the workspace knows by name (the host supplies the list). */
export interface ChatPerson {
  readonly userId: string;
  readonly name: string;
  readonly jobTitle?: string | null;
}

export interface MentionSuggestion {
  readonly person: ChatPerson;
  /** False when the person is not in the channel: they would not be notified. */
  readonly inSpace: boolean;
}

export const MAX_SUGGESTIONS = 5;

/** The "@" the caret is in, when it starts a mention; `#` (channel links) is not offered on the phone. */
export function mentionTrigger(
  text: string,
  caret: number,
): ActiveTrigger | null {
  const active = activeTrigger(text, caret);
  return active?.trigger === "@" ? active : null;
}

/** People of the channel matching what is typed after "@", the channel's own members first. */
export function mentionSuggestions(
  active: ActiveTrigger | null,
  mentionables: ChatMentionables | undefined,
  people: ReadonlyMap<string, ChatPerson>,
  viewerId: string,
): MentionSuggestion[] {
  if (!active || !mentionables) return [];
  const entries = mentionables.people.flatMap((entry) => {
    const person = people.get(entry.userId);
    return person && person.userId !== viewerId
      ? [{ person, inSpace: entry.inSpace }]
      : [];
  });
  const matches = filterByQuery(entries, active.query, (e) => e.person.name);
  return [
    ...matches.filter((e) => e.inSpace),
    ...matches.filter((e) => !e.inSpace),
  ].slice(0, MAX_SUGGESTIONS);
}

export interface Draft {
  readonly text: string;
  readonly tracked: readonly TrackedMention[];
}

export const EMPTY_DRAFT: Draft = { text: "", tracked: [] };

/** Puts the picked person into the draft where the "@" was typed, and remembers the mention. */
export function pickMention(
  draft: Draft,
  active: ActiveTrigger,
  caret: number,
  person: ChatPerson,
): { readonly draft: Draft; readonly caret: number } {
  const label = `@${person.name}`;
  const inserted = insertMention(draft.text, active, caret, label);
  return {
    draft: {
      text: inserted.text,
      tracked: [
        ...draft.tracked.filter((entry) => entry.targetId !== person.userId),
        { kind: "user", label, targetId: person.userId },
      ],
    },
    caret: inserted.caret,
  };
}

export type SendCheck =
  | {
      readonly ok: true;
      readonly content: string;
      readonly mentions: ChatMentionInput[];
    }
  | { readonly ok: false; readonly reason: "empty" | "too-long" };

/** What a send carries: the trimmed text and the mentions that still stand in it. */
export function prepareSend(draft: Draft): SendCheck {
  const check = checkMessageContent(draft.text);
  if (!check.ok) return { ok: false, reason: check.reason };
  return {
    ok: true,
    content: check.content,
    mentions: buildMentionInputs(check.content, draft.tracked, {
      canBroadcast: false,
    }),
  };
}

export const MESSAGE_LIMIT = CHAT_LIMITS.messageMaxLength;
