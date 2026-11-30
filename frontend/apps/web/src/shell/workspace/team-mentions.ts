import type { Team } from "@notrelix/features-workspace/core";

/** The most Teams one "@" offers (people come first and are capped by the server). */
export const TEAM_MENTION_LIMIT = 5;

export interface TeamMentionOption {
  readonly teamId: string;
  readonly name: string;
  readonly memberCount: number;
}

/** No case, no marks, đ as d, anything but letters and digits a word break: how the server folds names. */
function fold(text: string): string {
  return text
    .replace(/[đĐ]/g, "d")
    .normalize("NFD")
    .replace(/\p{Mn}/gu, "")
    .toLowerCase()
    .replace(/[^\p{L}\p{N}]+/gu, " ")
    .trim();
}

/**
 * The active Teams of the Workspace an "@" may name (UC-COL-B04): the typed
 * text matches the start of any word of the Team's name, the same rule the
 * server uses for people. The server still tells only members who can open
 * the item or page.
 */
export function matchTeamMentions(
  teams: readonly Team[] | undefined,
  query: string | null,
): TeamMentionOption[] {
  if (query === null || !teams) return [];
  const needle = fold(query);
  return teams
    .filter((team) => team.status === "Active" && team.id)
    .map((team) => ({ team, folded: fold(team.name) }))
    .filter(
      ({ folded }) => needle === "" || ` ${folded}`.includes(` ${needle}`),
    )
    .sort((a, b) => a.folded.localeCompare(b.folded))
    .slice(0, TEAM_MENTION_LIMIT)
    .map(({ team }) => ({
      teamId: team.id,
      name: team.name,
      memberCount: team.memberCount,
    }));
}
