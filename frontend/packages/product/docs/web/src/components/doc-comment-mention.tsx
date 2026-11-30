import { cn } from "@notrelix/ui-web";
import type { DocPageCopy } from "./doc-page.copy";
import { fillDocCopy } from "./doc-page.copy";
import type {
  DocMentionPeople,
  DocMentionTeam,
  DocPerson,
} from "./doc-page-models";
import { DocAvatar } from "./doc-page-ui";

/** Two letters for a Team's mark: the first letters of its first two words. */
export function teamInitials(name: string): string {
  const words = name.trim().split(/\s+/).filter(Boolean);
  const letters = words.slice(0, 2).map((word) => word[0] ?? "");
  return (letters.join("") || "?").toUpperCase();
}

/** The "@name" the caret is in, when the "@" starts the text or follows a space. */
export function commentMentionToken(
  text: string,
  caret: number,
): { from: number; to: number; query: string } | null {
  const match = /(^|\s)@([^\s@]*)$/.exec(text.slice(0, caret));
  if (!match) return null;
  const query = match[2] ?? "";
  return { from: caret - query.length - 1, to: caret, query };
}

/** The ids to send: people whose "@name" is still in the text, once each. */
export function mentionIdsIn(
  text: string,
  mentions: readonly { readonly id: string; readonly name: string }[],
): string[] {
  return [
    ...new Set(
      mentions
        .filter((entry) => text.includes(`@${entry.name}`))
        .map((entry) => entry.id),
    ),
  ];
}

/** One row of the "@" list: a person, or a Team (UC-COL-B04). */
export type CommentMentionOption =
  | { readonly kind: "person"; readonly person: DocPerson }
  | { readonly kind: "team"; readonly team: DocMentionTeam };

/** The rows in list order: people first, then Teams; keys follow this order. */
export function commentMentionOptions(
  state: DocMentionPeople | undefined,
): CommentMentionOption[] {
  return [
    ...(state?.people ?? []).map((person): CommentMentionOption => ({
      kind: "person",
      person,
    })),
    ...(state?.teams ?? []).map((team): CommentMentionOption => ({
      kind: "team",
      team,
    })),
  ];
}

/**
 * The people the server offers for the text after "@" in a comment field (only
 * people who can view the page): loading, nobody, a failed read with a retry,
 * or the rows. The field keeps focus; keys are handled by the field.
 */
export function CommentMentionList({
  copy,
  people: state,
  activeIndex,
  onPick,
  onHover,
}: {
  copy: DocPageCopy;
  people: DocMentionPeople;
  activeIndex: number;
  onPick: (option: CommentMentionOption) => void;
  onHover: (index: number) => void;
}) {
  const m = copy.mention;
  const c = copy.comments;
  const options = commentMentionOptions(state);
  const hasTeams = options.some((option) => option.kind === "team");
  return (
    <div
      role="listbox"
      aria-label={m.people}
      aria-busy={state.status === "loading"}
      className="absolute bottom-full left-0 z-dropdown mb-1.5 w-full overflow-hidden rounded-[10px] border border-line-strong bg-popover p-1 shadow-popover"
    >
      {options.length === 0 ? (
        <span
          role={state.status === "error" ? "alert" : "status"}
          className="flex items-center justify-between gap-2 px-2 py-1.5 text-crumb leading-[1.45] text-meta-foreground"
        >
          {state.status === "loading" ? (
            m.peopleLoading
          ) : state.status === "error" ? (
            <>
              {m.peopleError}
              <button
                type="button"
                onMouseDown={(event) => event.preventDefault()}
                onClick={state.onRetry}
                className="rounded-[6px] px-2 py-0.5 font-semibold text-brand-subtle-foreground outline-none hover:bg-state-hover-strong focus-visible:ring-2 focus-visible:ring-focus-ring"
              >
                {m.peopleRetry}
              </button>
            </>
          ) : (
            m.peopleEmpty
          )}
        </span>
      ) : null}
      {options.map((option, index) => [
        // Headings only when Teams are offered: a list of people alone reads as before.
        hasTeams &&
        (index === 0 || options[index - 1]?.kind !== option.kind) ? (
          <div
            key={`heading-${option.kind}`}
            role="presentation"
            className="px-2 pt-1.5 pb-0.5 text-[11.5px] leading-[1.45] font-semibold text-meta-foreground"
          >
            {option.kind === "team"
              ? c.mentionTeamsGroup
              : c.mentionPeopleGroup}
          </div>
        ) : null,
        <button
          key={
            option.kind === "team" ? `team:${option.team.id}` : option.person.id
          }
          type="button"
          role="option"
          aria-selected={index === activeIndex}
          // The field keeps focus: a click must not blur it first.
          onMouseDown={(event) => event.preventDefault()}
          onMouseEnter={() => onHover(index)}
          onClick={() => onPick(option)}
          className={cn(
            "flex w-full items-center gap-2 rounded-[7px] border-0 bg-transparent px-2 py-1.5 text-left text-compact leading-[1.45] text-foreground outline-none",
            index === activeIndex && "bg-state-hover-strong",
          )}
        >
          {option.kind === "team" ? (
            <>
              <DocAvatar
                person={{
                  id: option.team.id,
                  name: option.team.name,
                  initials: teamInitials(option.team.name),
                  tone: option.team.tone,
                }}
                className="rounded-[6px]"
              />
              <span className="min-w-0 flex-1 truncate">
                {option.team.name}
              </span>
              <span className="shrink-0 text-metadata whitespace-nowrap text-meta-foreground">
                {fillDocCopy(c.mentionTeamMembers, {
                  count: option.team.memberCount,
                })}
              </span>
            </>
          ) : (
            <>
              <DocAvatar person={option.person} />
              <span className="min-w-0 truncate">{option.person.name}</span>
            </>
          )}
        </button>,
      ])}
    </div>
  );
}
