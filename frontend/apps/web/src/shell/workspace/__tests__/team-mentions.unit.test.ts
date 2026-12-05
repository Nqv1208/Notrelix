import { describe, expect, it } from "vitest";
import type { Team } from "@notrelix/features-workspace/core";
import { TEAM_MENTION_LIMIT, matchTeamMentions } from "../team-mentions";

function team(
  id: string,
  name: string,
  status: Team["status"] = "Active",
): Team {
  return {
    id,
    name,
    description: null,
    status,
    memberCount: 3,
    version: 1,
    createdAt: "2026-11-01T00:00:00Z",
  };
}

const TEAMS = [
  team("t1", "Nhóm Công nợ"),
  team("t2", "Công nghệ thông tin"),
  team("t3", "Đối soát"),
  team("t4", "Kho cũ", "Archived"),
];

describe("Team mentions (UC-COL-B04)", () => {
  it("matches the start of any word, ignoring case and marks", () => {
    expect(matchTeamMentions(TEAMS, "cong").map((t) => t.teamId)).toEqual([
      "t2",
      "t1",
    ]);
    expect(matchTeamMentions(TEAMS, "doi").map((t) => t.teamId)).toEqual([
      "t3",
    ]);
    expect(matchTeamMentions(TEAMS, "ong")).toEqual([]);
  });

  it("never offers an archived Team", () => {
    expect(matchTeamMentions(TEAMS, "kho")).toEqual([]);
  });

  it("offers nothing while no @ is open, and at most the limit for an empty query", () => {
    expect(matchTeamMentions(TEAMS, null)).toEqual([]);
    const many = Array.from({ length: 9 }, (_, i) =>
      team(`m${i}`, `Team ${i}`),
    );
    expect(matchTeamMentions(many, "")).toHaveLength(TEAM_MENTION_LIMIT);
  });

  it("carries the member count", () => {
    expect(matchTeamMentions(TEAMS, "doi")[0]).toEqual({
      teamId: "t3",
      name: "Đối soát",
      memberCount: 3,
    });
  });
});
