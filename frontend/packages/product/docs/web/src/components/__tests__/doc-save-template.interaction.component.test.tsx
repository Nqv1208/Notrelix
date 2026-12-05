import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";

import { docsCopy } from "../../verification/docs-ui-fixtures";
import { DocSaveTemplateDialogSurface } from "../doc-history-dialogs-surface";
import type { DocPageCallbacks } from "../doc-page-models";

const d = docsCopy.template;

function open(
  action: { saving: boolean; failed: boolean; forbidden?: boolean },
  callbacks: DocPageCallbacks = {},
) {
  renderPureUi(
    <DocSaveTemplateDialogSurface
      copy={docsCopy}
      action={action}
      callbacks={callbacks}
    />,
  );
}

describe("DocSaveTemplateDialogSurface", () => {
  it("says before saving that everyone in the workspace sees the template", () => {
    open({ saving: false, failed: false });
    expect(screen.getByText(d.visibility)).toBeTruthy();
  });

  it("refuses an empty name, then saves the trimmed name", () => {
    const onSaveTemplate = vi.fn();
    open({ saving: false, failed: false }, { onSaveTemplate });
    fireEvent.click(screen.getByRole("button", { name: d.save }));
    expect(screen.getByRole("alert").textContent).toBe(d.required);
    expect(onSaveTemplate).not.toHaveBeenCalled();
    fireEvent.change(screen.getByLabelText(d.nameLabel), {
      target: { value: "  Weekly notes " },
    });
    fireEvent.click(screen.getByRole("button", { name: d.save }));
    expect(onSaveTemplate).toHaveBeenCalledWith("Weekly notes", "");
  });

  it("is pending while it saves", () => {
    open({ saving: true, failed: false });
    const button = screen.getByRole("button", { name: d.saving });
    expect((button as HTMLButtonElement).disabled).toBe(true);
  });

  it("says permission denied and disables saving", () => {
    open({ saving: false, failed: false, forbidden: true });
    expect(screen.getByRole("alert").textContent).toBe(d.forbidden);
    expect(
      (screen.getByRole("button", { name: d.save }) as HTMLButtonElement)
        .disabled,
    ).toBe(true);
  });

  it("says it failed, and offline blocks the save", () => {
    const view = renderPureUi(
      <DocSaveTemplateDialogSurface
        copy={docsCopy}
        action={{ saving: false, failed: true }}
      />,
    );
    expect(screen.getByRole("alert").textContent).toBe(d.failed);
    view.unmount();
    const onSaveTemplate = vi.fn();
    open({ saving: false, failed: false }, { offline: true, onSaveTemplate });
    expect(screen.getByRole("alert").textContent).toBe(d.offline);
    fireEvent.change(screen.getByLabelText(d.nameLabel), {
      target: { value: "Notes" },
    });
    fireEvent.click(screen.getByRole("button", { name: d.save }));
    expect(onSaveTemplate).not.toHaveBeenCalled();
  });
});
