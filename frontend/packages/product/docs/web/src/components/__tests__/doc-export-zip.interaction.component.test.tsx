import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";

import { docsCopy } from "../../verification/docs-ui-fixtures";
import { DocExportDialogSurface } from "../doc-export-dialog-surface";
import { DocFileMenuSurface } from "../doc-file-menu-surface";
import type { DocPageCallbacks } from "../doc-page-models";

const f = docsCopy.fileMenu;
const d = docsCopy.exportZip;

function menu(callbacks: DocPageCallbacks) {
  renderPureUi(
    <DocFileMenuSurface
      copy={docsCopy}
      downloadOpen
      canShare
      callbacks={callbacks}
    />,
  );
}

describe("Download scope choice", () => {
  it("offers this page and its subpages, but not the workspace, to a non-admin", () => {
    const onExportZip = vi.fn();
    menu({ onExportZip, canExportWorkspace: false });
    expect(
      screen.queryByRole("menuitem", {
        name: new RegExp(f.downloadWorkspace.slice(0, 12)),
      }),
    ).toBeNull();
    fireEvent.click(
      screen.getByRole("menuitem", {
        name: new RegExp(f.downloadSubtree.slice(0, 12)),
      }),
    );
    expect(onExportZip).toHaveBeenCalledWith("subtree");
    // The single-page formats stay.
    expect(screen.getByRole("menuitem", { name: f.markdown })).toBeTruthy();
  });

  it("offers the whole workspace to a Workspace Admin", () => {
    const onExportZip = vi.fn();
    menu({ onExportZip, canExportWorkspace: true });
    fireEvent.click(
      screen.getByRole("menuitem", {
        name: new RegExp(f.downloadWorkspace.slice(0, 12)),
      }),
    );
    expect(onExportZip).toHaveBeenCalledWith("workspace");
  });

  it("disables the ZIP entries while offline and says why", () => {
    menu({ offline: true, canExportWorkspace: true });
    const item = screen.getByRole("menuitem", {
      name: new RegExp(f.downloadSubtree.slice(0, 12)),
    });
    expect(item.getAttribute("aria-disabled")).toBe("true");
    expect(item.getAttribute("title")).toBe(f.offline);
  });
});

describe("DocExportDialogSurface", () => {
  const base = { scope: "workspace", done: 0, total: 0 } as const;

  it("counts the pages while it runs", () => {
    const view = renderPureUi(
      <DocExportDialogSurface
        copy={docsCopy}
        view={{ ...base, status: "running" }}
      />,
    );
    expect(screen.getByRole("status").textContent).toBe(d.listing);
    view.unmount();
    renderPureUi(
      <DocExportDialogSurface
        copy={docsCopy}
        view={{ ...base, status: "running", done: 12, total: 40 }}
      />,
    );
    expect(screen.getByRole("status").textContent).toBe(
      d.progress.replace("{{done}}", "12").replace("{{total}}", "40"),
    );
  });

  it("FUI[docs.page.screen:export] says it failed with a retry, and cancels", () => {
    const onExportRetry = vi.fn();
    const onExportCancel = vi.fn();
    renderPureUi(
      <DocExportDialogSurface
        copy={docsCopy}
        view={{ ...base, status: "failed" }}
        callbacks={{ onExportRetry, onExportCancel }}
      />,
    );
    expect(screen.getByRole("alert").textContent).toBe(d.failed);
    fireEvent.click(screen.getByRole("button", { name: d.retry }));
    expect(onExportRetry).toHaveBeenCalledTimes(1);
    fireEvent.click(screen.getByRole("button", { name: d.cancel }));
    expect(onExportCancel).toHaveBeenCalledTimes(1);
  });

  it("says permission denied and the empty case without a retry", () => {
    const denied = renderPureUi(
      <DocExportDialogSurface
        copy={docsCopy}
        view={{ ...base, status: "forbidden" }}
      />,
    );
    expect(screen.getByRole("alert").textContent).toBe(d.forbidden);
    expect(screen.queryByRole("button", { name: d.retry })).toBeNull();
    denied.unmount();
    renderPureUi(
      <DocExportDialogSurface
        copy={docsCopy}
        view={{ ...base, scope: "subtree", status: "empty" }}
      />,
    );
    expect(screen.getByRole("alert").textContent).toBe(d.empty);
  });
});
