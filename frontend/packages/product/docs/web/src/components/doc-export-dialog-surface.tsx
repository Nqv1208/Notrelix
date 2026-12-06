import { DialogFrame, OUTLINE, PRIMARY } from "./doc-dialogs-surface";
import { fillDocCopy, type DocPageCopy } from "./doc-page.copy";
import type { DocExportView, DocPageCallbacks } from "./doc-page-models";

export interface DocExportDialogSurfaceProps {
  readonly copy: DocPageCopy;
  readonly view: DocExportView;
  readonly callbacks?: DocPageCallbacks;
}

/**
 * The ZIP download of a page with its subpages or of the whole workspace: it counts the pages while it runs
 * and, when it cannot finish, says why with a way to try again. The dialog closes itself once the file is saved.
 */
export function DocExportDialogSurface({
  copy,
  view,
  callbacks,
}: DocExportDialogSurfaceProps) {
  const d = copy.exportZip;
  const running = view.status === "running";
  const message =
    view.status === "failed"
      ? d.failed
      : view.status === "forbidden"
        ? d.forbidden
        : view.status === "empty"
          ? d.empty
          : null;
  return (
    <DialogFrame
      title={view.scope === "workspace" ? d.titleWorkspace : d.titleSubtree}
      closeLabel={d.close}
      width={460}
      onClose={callbacks?.onExportCancel}
    >
      <div className="flex flex-col gap-3 px-5 pt-1 pb-5">
        <p className="m-0 text-crumb leading-[1.5] text-meta-foreground">
          {d.note}
        </p>
        {running ? (
          <>
            <p
              role="status"
              className="m-0 text-compact font-semibold text-foreground"
            >
              {view.total === 0
                ? d.listing
                : fillDocCopy(d.progress, {
                    done: view.done,
                    total: view.total,
                  })}
            </p>
            <progress
              aria-hidden="true"
              max={Math.max(view.total, 1)}
              value={view.done}
              className="h-1.5 w-full"
            />
          </>
        ) : message ? (
          <p
            role="alert"
            className="m-0 text-compact font-semibold text-danger-text"
          >
            {message}
          </p>
        ) : null}
        <div className="flex justify-end gap-2">
          <button
            type="button"
            onClick={callbacks?.onExportCancel}
            className={OUTLINE}
          >
            {d.cancel}
          </button>
          {view.status === "failed" ? (
            <button
              type="button"
              onClick={callbacks?.onExportRetry}
              className={PRIMARY}
            >
              {d.retry}
            </button>
          ) : null}
        </div>
      </div>
    </DialogFrame>
  );
}
