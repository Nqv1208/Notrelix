import type { SharePersonView } from "./board-share-models";

/** Who an add-field option stands for: a workspace member (default) or a Team of the workspace. */
export type ShareCandidateKind = "person" | "team";

/** An option of the add field: a person or a Team the Board is not shared with yet. */
export interface ShareCandidate {
  readonly id: string;
  readonly name: string;
  /** A person's avatar; a Team option has none. */
  readonly person?: SharePersonView;
  readonly kind?: ShareCandidateKind;
}

/** At most six options; Teams keep up to two of them so they are found without typing their name. */
export function shownCandidates(
  found: readonly ShareCandidate[],
): ShareCandidate[] {
  const teams = found.filter((candidate) => candidate.kind === "team");
  const people = found.filter((candidate) => candidate.kind !== "team");
  const keptTeams = teams.slice(0, 2);
  return [...people.slice(0, 6 - keptTeams.length), ...keptTeams];
}
