import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";
import { docsCopy } from "../../verification/docs-ui-fixtures";
import { DocAccessNoticeSurface } from "../doc-access-notice-surface";

const n = docsCopy.notice;

function show(trashed: {
  canRestore: boolean;
  busy?: boolean;
  failed?: boolean;
}) {
  const onRestoreOpenPage = vi.fn();
  renderPureUi(
    <DocAccessNoticeSurface
      copy={docsCopy}
      readOnly
      trashed={{
        when: "16:40 12/11",
        busy: false,
        failed: false,
        ...trashed,
      }}
      callbacks={{ onRestoreOpenPage }}
    />,
  );
  return onRestoreOpenPage;
}

// UC-DCT-I06: a trashed page stays readable and says so; only who may restore it gets the button.
describe("the trashed page notice", () => {
  it("names the trash date and offers Restore to a person who may restore", () => {
    const onRestore = show({ canRestore: true });
    expect(screen.getByText(n.trashedTitle)).toBeTruthy();
    expect(screen.getByText(/16:40 12\/11/)).toBeTruthy();
    expect(screen.queryByText(n.readOnlyTitle)).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: n.restore }));
    expect(onRestore).toHaveBeenCalledTimes(1);
  });

  it("shows a viewer the note and no button", () => {
    show({ canRestore: false });
    expect(screen.getByText(n.trashedTitle)).toBeTruthy();
    expect(screen.queryByRole("button", { name: n.restore })).toBeNull();
  });

  it("holds Restore while it runs and says when it failed", () => {
    show({ canRestore: true, busy: true, failed: true });
    expect(
      (screen.getByRole("button", { name: n.restore }) as HTMLButtonElement)
        .disabled,
    ).toBe(true);
    expect(screen.getByRole("alert").textContent).toBe(n.restoreFailed);
  });
});
