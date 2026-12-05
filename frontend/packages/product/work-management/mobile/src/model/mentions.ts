import type { PersonChoice } from "./item-model";

export interface MentionToken {
  /** Characters after the "@" typed so far. */
  readonly query: string;
  /** Index of the "@" in the text. */
  readonly start: number;
}

/** The "@name" being typed at the end of the draft, when there is one. */
export function activeMention(text: string): MentionToken | null {
  const match = /(^|\s)@([^\s@]*)$/.exec(text);
  return match
    ? { query: match[2]!, start: text.length - match[2]!.length - 1 }
    : null;
}

function fold(value: string): string {
  return value
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .replace(/đ/g, "d")
    .toLowerCase();
}

/** People matching what was typed after "@" (accent- and case-insensitive), at most `limit`. */
export function mentionSuggestions(
  people: readonly PersonChoice[],
  query: string,
  limit = 5,
): PersonChoice[] {
  const needle = fold(query);
  return people.filter((p) => fold(p.name).includes(needle)).slice(0, limit);
}

/** Replaces the typed "@que" with "@Full Name " and remembers the person. */
export function insertMention(
  text: string,
  token: MentionToken,
  person: PersonChoice,
): string {
  return `${text.slice(0, token.start)}@${person.name} `;
}

/** The people still named in the draft (a mention deleted from the text is not sent). */
export function mentionedIn(
  text: string,
  picked: readonly PersonChoice[],
): string[] {
  return [
    ...new Set(
      picked.filter((p) => text.includes(`@${p.name}`)).map((p) => p.userId),
    ),
  ];
}

/** A comment body split so the mentions of known people can be drawn in the accent. */
export function splitMentions(
  body: string,
  names: readonly string[],
): { text: string; mention: boolean }[] {
  const known = [...names].sort((a, b) => b.length - a.length);
  const out: { text: string; mention: boolean }[] = [];
  let rest = body;
  while (rest.length > 0) {
    let next = -1;
    let hit = "";
    for (const name of known) {
      const at = rest.indexOf(`@${name}`);
      if (at >= 0 && (next < 0 || at < next)) {
        next = at;
        hit = `@${name}`;
      }
    }
    if (next < 0) {
      out.push({ text: rest, mention: false });
      break;
    }
    if (next > 0) out.push({ text: rest.slice(0, next), mention: false });
    out.push({ text: hit, mention: true });
    rest = rest.slice(next + hit.length);
  }
  return out;
}
