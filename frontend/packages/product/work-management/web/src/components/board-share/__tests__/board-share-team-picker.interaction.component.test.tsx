import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, waitFor } from "@notrelix/testing";
import { shareDefaultScenario } from "../../../verification/board-share-fixtures";
import { vi as copy } from "../board-share.copy";
import {
  shownCandidates,
  type ShareCandidate,
} from "../board-share-candidates";
import {
  BoardShareDialogSurface,
  type BoardShareDialogSurfaceProps,
} from "../board-share-dialog-surface";
import { BoardShareSheet } from "../board-share-sheet";

const PERSON: ShareCandidate = {
  id: "user-ha",
  name: "Hà Thu",
  person: { id: "user-ha", name: "Hà Thu", initials: "HT", tone: "blue" },
};
const TEAM: ShareCandidate = {
  id: "team-erp",
  name: "Kỹ sư ERP",
  kind: "team",
};

function props(
  overrides: Partial<BoardShareDialogSurfaceProps> = {},
): BoardShareDialogSurfaceProps {
  return {
    ...shareDefaultScenario(),
    onClose: vi.fn(),
    onCopyLink: vi.fn(),
    candidates: [PERSON, TEAM],
    onInvite: vi.fn(async () => true),
    ...overrides,
  };
}

describe("Team picker in the Board share dialog", () => {
  it("UC-GOV-D02 lists a Team in the same picker as people, marked as a Team and with no icon", () => {
    renderPureUi(<BoardShareDialogSurface {...props()} />);
    fireEvent.focus(screen.getByRole("combobox"));

    const [person, team] = screen.getAllByRole("option");
    expect(person?.textContent).toContain("Hà Thu");
    expect(person?.textContent).not.toContain(copy.people.teamName);
    expect(team?.textContent).toBe(`Kỹ sư ERP${copy.people.teamName}`);
    expect(team?.querySelector("svg, img")).toBeNull();
    expect(person?.className).toBe(team?.className);
    expect(person?.querySelector("button")?.className).toBe(
      team?.querySelector("button")?.className,
    );
  });

  it("UC-GOV-D02 gives the picked Team the chosen level and tells the host it is a Team", async () => {
    const onInvite = vi.fn(async () => true);
    renderPureUi(<BoardShareDialogSurface {...props({ onInvite })} />);
    const field = screen.getByRole("combobox");
    fireEvent.change(field, { target: { value: "erp" } });
    fireEvent.click(
      screen
        .getByRole("option", { name: /Kỹ sư ERP/ })
        .querySelector("button")!,
    );
    fireEvent.click(screen.getByRole("button", { name: copy.add.invite }));

    expect(onInvite).toHaveBeenCalledWith("team-erp", "edit", "team");
    await waitFor(() => expect((field as HTMLInputElement).value).toBe(""));
  });

  it("UC-GOV-D02 still gives a person a permission as a person", () => {
    const onInvite = vi.fn(async () => true);
    renderPureUi(<BoardShareDialogSurface {...props({ onInvite })} />);
    fireEvent.change(screen.getByRole("combobox"), {
      target: { value: "hà" },
    });
    fireEvent.click(
      screen.getByRole("option", { name: /Hà Thu/ }).querySelector("button")!,
    );
    fireEvent.click(screen.getByRole("button", { name: copy.add.invite }));

    expect(onInvite).toHaveBeenCalledWith("user-ha", "edit", "person");
  });

  it("UC-GOV-D02 names Teams in the field only when a Team can be added", () => {
    const view = renderPureUi(<BoardShareDialogSurface {...props()} />);
    expect(screen.getByRole("combobox").getAttribute("placeholder")).toBe(
      copy.add.placeholderTeams,
    );
    view.rerender(
      <BoardShareDialogSurface {...props({ candidates: [PERSON] })} />,
    );
    expect(screen.getByRole("combobox").getAttribute("placeholder")).toBe(
      copy.add.placeholder,
    );
    view.rerender(
      <BoardShareDialogSurface
        {...props({ onInviteGuest: vi.fn(async () => true) })}
      />,
    );
    expect(screen.getByRole("combobox").getAttribute("placeholder")).toBe(
      copy.add.placeholderGuestTeams,
    );
  });

  it("UC-GOV-D02 offers no add field to a reader who may not manage sharing, so no Team either", () => {
    renderPureUi(
      <BoardShareDialogSurface
        {...props({ candidates: undefined, onInvite: undefined })}
      />,
    );
    expect(screen.queryByRole("combobox")).toBeNull();
    expect(screen.queryByText("Kỹ sư ERP")).toBeNull();
  });
});

describe("Team picker on the phone share sheet", () => {
  it("UC-GOV-D02 lists a Team beside people with its Team label and adds it as a Team", async () => {
    const onInvite = vi.fn(async () => true);
    renderPureUi(<BoardShareSheet {...props({ onInvite })} />);
    fireEvent.change(screen.getByRole("combobox"), {
      target: { value: "erp" },
    });

    const option = screen.getByRole("option", { name: /Kỹ sư ERP/ });
    expect(option.textContent).toBe(`Kỹ sư ERP${copy.people.teamName}`);
    expect(option.querySelector("svg, img")).toBeNull();
    fireEvent.click(option.querySelector("button")!);

    await waitFor(() =>
      expect(onInvite).toHaveBeenCalledWith(
        "team-erp",
        expect.any(String),
        "team",
      ),
    );
  });

  it("UC-GOV-D02 names Teams in the phone field only when a Team can be added", () => {
    renderPureUi(<BoardShareSheet {...props()} />);
    expect(screen.getByRole("combobox").getAttribute("placeholder")).toBe(
      copy.add.placeholderTeams,
    );
  });
});

describe("shownCandidates", () => {
  const people = Array.from({ length: 8 }, (_, i) => ({
    id: `p${i}`,
    name: `Person ${i}`,
  }));
  const teams = Array.from({ length: 3 }, (_, i) => ({
    id: `t${i}`,
    name: `Team ${i}`,
    kind: "team" as const,
  }));

  it("shows six people when there is no Team", () => {
    expect(shownCandidates(people).map((c) => c.id)).toEqual([
      "p0",
      "p1",
      "p2",
      "p3",
      "p4",
      "p5",
    ]);
  });

  it("keeps up to two Teams among six options so they are found without typing", () => {
    expect(shownCandidates([...people, ...teams]).map((c) => c.id)).toEqual([
      "p0",
      "p1",
      "p2",
      "p3",
      "t0",
      "t1",
    ]);
  });

  it("shows a lone Team and the five people before it", () => {
    expect(shownCandidates([...people, teams[0]!]).map((c) => c.id)).toEqual([
      "p0",
      "p1",
      "p2",
      "p3",
      "p4",
      "t0",
    ]);
  });
});
