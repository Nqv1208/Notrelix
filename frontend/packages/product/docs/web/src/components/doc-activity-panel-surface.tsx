import { History, RotateCw } from "lucide-react";
import type { DocPageCopy } from "./doc-page.copy";
import type { DocActivityPanel } from "./doc-page-models";

const SECTION_TITLE =
  "mb-2 flex items-center gap-1.5 text-crumb leading-[1.45] font-semibold text-muted-foreground";
const TEXT_ACTION =
  "inline-flex h-8 items-center gap-1.5 rounded-[6px] border border-line-strong bg-transparent px-2.5 text-crumb font-medium text-foreground outline-none focus-visible:ring-2 focus-visible:ring-focus-ring max-sm:h-11";

/** The Activity tab (UC-DCT-J08, UC-COL-D09): who renamed, moved, trashed or restored the page. */
export function DocActivityPanelSurface({
  copy,
  activity,
}: {
  copy: DocPageCopy;
  activity: DocActivityPanel;
}) {
  const a = copy.activity;
  return (
    <section aria-label={a.heading}>
      <h3 className={SECTION_TITLE}>
        <History aria-hidden="true" className="size-3.5 stroke-[1.8]" />
        {a.heading}
      </h3>
      {activity.status === "loading" ? (
        <p role="status" className="m-0 text-compact text-meta-foreground">
          {a.loading}
        </p>
      ) : activity.status === "error" ? (
        <div role="alert" className="flex flex-col items-start gap-2">
          <p className="m-0 text-compact text-foreground">{a.error}</p>
          <button
            type="button"
            className={TEXT_ACTION}
            onClick={activity.onRetry}
          >
            <RotateCw aria-hidden="true" className="size-3.5" />
            {a.retry}
          </button>
        </div>
      ) : activity.entries.length === 0 ? (
        <p className="m-0 text-compact text-meta-foreground">{a.empty}</p>
      ) : (
        <ol className="m-0 flex list-none flex-col gap-2.5 p-0">
          {activity.entries.map((entry) => (
            <li
              key={entry.id}
              className="min-w-0 text-compact leading-[1.45] text-muted-foreground"
            >
              <b className="font-semibold text-foreground">{entry.actor}</b>{" "}
              <span className="break-words">{entry.phrase}</span>
              {entry.when ? (
                <time
                  dateTime={entry.at}
                  className="block text-metadata text-meta-foreground"
                >
                  {entry.when}
                </time>
              ) : null}
            </li>
          ))}
        </ol>
      )}
      <p className="mt-3 mb-0 text-metadata text-meta-foreground">{a.note}</p>
    </section>
  );
}
