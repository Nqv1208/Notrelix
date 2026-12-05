import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";

import { homeCopyFixture } from "../../../verification/workspace-home-fixtures";
import {
  CreateResourceDialog,
  type CreateResourceDialogProps,
} from "../create-resource-dialog";

const copy = homeCopyFixture();

function open(props: Partial<CreateResourceDialogProps>) {
  return renderPureUi(
    <CreateResourceDialog
      copy={copy}
      kind="doc"
      pending={false}
      error={null}
      onOpenChange={vi.fn()}
      onSubmit={vi.fn()}
      {...props}
    />,
  );
}

describe("CreateResourceDialog: a page from a template", () => {
  it("says the page templates are loading", () => {
    open({ templatesStatus: "loading" });
    expect(screen.getByRole("status").textContent).toBe(
      copy.create.docTemplatesLoading,
    );
  });

  it("says the read failed, keeps a blank page possible and retries", () => {
    const onRetryTemplates = vi.fn();
    const onSubmit = vi.fn();
    open({ templatesStatus: "error", onRetryTemplates, onSubmit });
    expect(screen.getByRole("alert").textContent).toContain(
      copy.create.docTemplatesFailed,
    );
    fireEvent.click(
      screen.getByRole("button", { name: copy.create.templatesRetry }),
    );
    expect(onRetryTemplates).toHaveBeenCalledTimes(1);
    fireEvent.change(screen.getByLabelText(copy.create.docLabel), {
      target: { value: "Plan" },
    });
    fireEvent.click(
      screen.getByRole("button", { name: copy.create.submitDoc }),
    );
    expect(onSubmit).toHaveBeenCalledWith("doc", "Plan");
  });

  it("explains the empty state: no templates, a blank page", () => {
    open({ templates: [], templatesStatus: "ready" });
    expect(screen.getByText(copy.create.noDocTemplates)).toBeTruthy();
    expect(screen.queryByText(copy.create.templateLabel)).toBeNull();
  });

  it("shows no template state for a Board", () => {
    open({ kind: "board", templates: [], templatesStatus: "loading" });
    expect(screen.queryByText(copy.create.docTemplatesLoading)).toBeNull();
    expect(screen.queryByText(copy.create.noDocTemplates)).toBeNull();
  });

  it("shows the permission-denied message the host passes as the error", () => {
    open({ error: copy.create.forbidden });
    expect(screen.getByText(copy.create.forbidden)).toBeTruthy();
  });
});
