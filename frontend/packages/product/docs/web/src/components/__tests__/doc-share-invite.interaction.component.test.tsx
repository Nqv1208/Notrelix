import { describe, expect, it, vi } from "vitest";
import { act } from "react";
import {
  fireEvent,
  renderPureUi,
  screen,
  waitFor,
  within,
} from "@notrelix/testing";

import { SHARE, docsCopy } from "../../verification/docs-ui-fixtures";
import type { DocPerson } from "../doc-page-models";
import { shareRefusalKey } from "../doc-share-dialog-surface";
import { DocShareDialogSurface } from "../doc-share-dialog-surface";

const s = docsCopy.share;
const BAO: DocPerson = {
  id: "u-bao",
  name: "Lê Bảo",
  initials: "LB",
} as DocPerson;

function open(onShareInvite: (id: string, level: string) => Promise<void>) {
  renderPureUi(
    <DocShareDialogSurface
      copy={docsCopy}
      pageTitle="Roadmap"
      share={{ ...SHARE, candidates: [BAO] }}
      callbacks={{ onShareInvite }}
    />,
  );
  const dialog = screen.getByRole("dialog");
  fireEvent.change(within(dialog).getByPlaceholderText(s.addPlaceholder), {
    target: { value: "Lê" },
  });
  fireEvent.click(within(dialog).getByRole("option", { name: /Lê Bảo/ }));
  return dialog;
}

describe("inviting to a page from the Share dialog (UC-GOV-D15, UC-GOV-D06)", () => {
  it("gives view unless the manager picks a higher level", async () => {
    const onShareInvite = vi.fn().mockResolvedValue(undefined);
    const dialog = open(onShareInvite);
    expect(within(dialog).getByLabelText(s.levelPick).textContent).toBe(
      s.levelView,
    );
    fireEvent.click(within(dialog).getByRole("button", { name: s.invite }));
    await waitFor(() =>
      expect(onShareInvite).toHaveBeenCalledWith("u-bao", "view"),
    );
  });

  it("gives comment when the manager picks it", async () => {
    const onShareInvite = vi.fn().mockResolvedValue(undefined);
    const dialog = open(onShareInvite);
    fireEvent.keyDown(within(dialog).getByLabelText(s.levelPick), {
      key: "Enter",
    });
    fireEvent.click(screen.getByRole("option", { name: s.levelComment }));
    fireEvent.click(within(dialog).getByRole("button", { name: s.invite }));
    await waitFor(() =>
      expect(onShareInvite).toHaveBeenCalledWith("u-bao", "comment"),
    );
  });

  it("offers view, comment and edit, never manage", () => {
    const dialog = open(vi.fn().mockResolvedValue(undefined));
    fireEvent.keyDown(within(dialog).getByLabelText(s.levelPick), {
      key: "Enter",
    });
    expect(
      screen.getAllByRole("option").map((option) => option.textContent),
    ).toEqual([s.levelView, s.levelComment, s.levelEdit]);
  });

  it.each([
    [{ status: 403 }, s.refusal.forbidden],
    [{ status: 404 }, s.refusal.gone],
    [{ status: 422 }, s.refusal.invalid],
    [{ status: 0 }, s.refusal.network],
    [
      {
        status: 400,
        details: { ruleCode: "PermissionSubjectMustBelongToWorkspace" },
      },
      s.refusal.notInWorkspace,
    ],
    [{ status: 500 }, s.inviteFailed],
  ])("names a refused invite %j in the dialog", async (failure, sentence) => {
    const dialog = open(vi.fn().mockRejectedValue(failure));
    await act(async () => {
      fireEvent.click(within(dialog).getByRole("button", { name: s.invite }));
    });
    await waitFor(() =>
      expect(within(dialog).getByRole("alert").textContent).toBe(sentence),
    );
  });

  it("classifies a refusal from its status and rule code", () => {
    expect(shareRefusalKey({ status: 403 })).toBe("forbidden");
    expect(shareRefusalKey(undefined)).toBe("network");
    expect(shareRefusalKey({ status: 500 })).toBeNull();
  });
});
