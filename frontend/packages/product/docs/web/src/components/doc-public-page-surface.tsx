import { useEffect, type ReactNode } from "react";
import {
  draftOfBlock,
  isSafeHref,
  normalizeMarks,
  orderedBlocks,
  plainTextOfRuns,
  type Block,
  type Run,
} from "@notrelix/docs-core";
import type { DocPageCopy } from "./doc-page.copy";
import { renderMarked } from "./doc-marks";

/** A page as a visitor with no sign-in reads it. */
export interface DocPublicPageView {
  readonly title: string;
  readonly icon: string;
  readonly blocks: readonly Block[];
}

export interface DocPublicPageSurfaceProps {
  readonly copy: DocPageCopy;
  readonly status: "loading" | "ready" | "unavailable" | "error";
  readonly page: DocPublicPageView | null;
  readonly onRetry?: () => void;
}

/** The page is for people, not crawlers, and its address is a secret that must not travel in a Referer header. */
function useQuietDocument(title: string | null): void {
  useEffect(() => {
    const added: HTMLMetaElement[] = [];
    for (const [name, content] of [
      ["robots", "noindex, nofollow"],
      ["referrer", "no-referrer"],
    ] as const) {
      const meta = document.createElement("meta");
      meta.name = name;
      meta.content = content;
      document.head.appendChild(meta);
      added.push(meta);
    }
    const previous = document.title;
    if (title) document.title = title;
    return () => {
      for (const meta of added) meta.remove();
      document.title = previous;
    };
  }, [title]);
}

/** Runs as inline text; a link survives only with an address that is safe to follow. A mention never reaches here. */
function Inline({ runs }: { readonly runs: readonly Run[] }): ReactNode {
  return runs.map((run, index) => {
    const marks = normalizeMarks(run.marks).filter(
      (mark) => mark.type !== "link" || isSafeHref(mark.href),
    );
    return <span key={index}>{renderMarked(run.text, marks)}</span>;
  });
}

const BODY = "m-0 text-doc-body leading-[1.7]";

function BlockView({ block }: { readonly block: Block }): ReactNode {
  const draft = draftOfBlock(block);
  const runs = draft.content.runs;
  switch (block.type) {
    case "heading_1":
      return (
        <h2 className="mt-8 mb-0 text-[1.6rem] leading-[1.3] font-semibold">
          <Inline runs={runs} />
        </h2>
      );
    case "heading_2":
      return (
        <h3 className="mt-6 mb-0 text-[1.3rem] leading-[1.35] font-semibold">
          <Inline runs={runs} />
        </h3>
      );
    case "heading_3":
      return (
        <h4 className="mt-5 mb-0 text-[1.1rem] leading-[1.4] font-semibold">
          <Inline runs={runs} />
        </h4>
      );
    case "quote":
      return (
        <blockquote className="m-0 border-l-[3px] border-line-strong pl-4 text-meta-foreground">
          <Inline runs={runs} />
        </blockquote>
      );
    case "callout":
      return (
        <div className="rounded-[9px] bg-doc-notice px-4 py-3 text-doc-body">
          <Inline runs={runs} />
        </div>
      );
    case "code":
      return (
        <pre className="m-0 overflow-auto rounded-[9px] bg-state-hover p-3 font-mono text-compact">
          <code>{plainTextOfRuns(runs)}</code>
        </pre>
      );
    case "divider":
      return <hr className="my-2 border-border" />;
    case "table": {
      const table = block.properties.table;
      if (!table || table.rows.length === 0) return null;
      return (
        <div className="overflow-x-auto">
          <table className="border-collapse text-compact">
            <tbody>
              {table.rows.map((row, rowIndex) => (
                <tr key={rowIndex}>
                  {row.map((cell, cellIndex) => {
                    const Cell =
                      table.headerRow && rowIndex === 0 ? "th" : "td";
                    return (
                      <Cell
                        key={cellIndex}
                        colSpan={cell.colSpan}
                        rowSpan={cell.rowSpan}
                        className="border border-line-strong px-2.5 py-1.5 text-left align-top"
                      >
                        <Inline runs={cell.runs} />
                      </Cell>
                    );
                  })}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      );
    }
    default:
      return runs.length === 0 ? null : (
        <p className={BODY}>
          <Inline runs={runs} />
        </p>
      );
  }
}

function ListLine({
  block,
  copy,
}: {
  readonly block: Block;
  readonly copy: DocPageCopy;
}): ReactNode {
  const runs = draftOfBlock(block).content.runs;
  if (block.type === "todo") {
    const done = block.properties.checked === true;
    return (
      <li className="flex list-none items-baseline gap-2">
        <input
          type="checkbox"
          checked={done}
          readOnly
          disabled
          aria-label={
            done ? copy.publicPage.todoDone : copy.publicPage.todoOpen
          }
        />
        <span
          className={done ? "text-meta-foreground line-through" : undefined}
        >
          <Inline runs={runs} />
        </span>
      </li>
    );
  }
  return (
    <li>
      <Inline runs={runs} />
    </li>
  );
}

const LIST_TYPES = new Set<Block["type"]>([
  "bulleted_list",
  "numbered_list",
  "todo",
]);

function PageBody({
  blocks,
  copy,
}: {
  readonly blocks: readonly Block[];
  readonly copy: DocPageCopy;
}): ReactNode {
  const items = orderedBlocks(blocks);
  const out: ReactNode[] = [];
  for (let at = 0; at < items.length;) {
    const { block, depth } = items[at]!;
    const indent = { paddingLeft: `${depth * 1.5}rem` };
    if (LIST_TYPES.has(block.type)) {
      const kind = block.type === "numbered_list" ? "ol" : "ul";
      const run: Block[] = [];
      while (at < items.length) {
        const next = items[at]!;
        const same =
          next.depth === depth &&
          (kind === "ol"
            ? next.block.type === "numbered_list"
            : next.block.type === "bulleted_list" ||
              next.block.type === "todo");
        if (!same) break;
        run.push(next.block);
        at += 1;
      }
      const List = kind;
      out.push(
        <List
          key={run[0]!.id}
          style={indent}
          className={`m-0 flex flex-col gap-1 ${kind === "ol" ? "list-decimal pl-6" : "list-disc pl-6"} text-doc-body leading-[1.7]`}
        >
          {run.map((line) => (
            <ListLine key={line.id} block={line} copy={copy} />
          ))}
        </List>,
      );
      continue;
    }
    out.push(
      <div key={block.id} style={indent}>
        <BlockView block={block} />
      </div>,
    );
    at += 1;
  }
  return <div className="flex flex-col gap-3">{out}</div>;
}

/**
 * A page opened from its public link by someone with no account: a clean sheet with no app chrome, no comments, no people
 * and no edit controls, and the footer "Made with Notrelix". Every state is drawn.
 */
export function DocPublicPageSurface({
  copy,
  status,
  page,
  onRetry,
}: DocPublicPageSurfaceProps): ReactNode {
  const t = copy.publicPage;
  useQuietDocument(status === "ready" && page ? page.title : null);

  let content: ReactNode;
  if (status === "loading") {
    content = (
      <p role="status" className="m-0 text-meta-foreground">
        {t.loading}
      </p>
    );
  } else if (status === "unavailable") {
    content = (
      <div role="alert" className="flex flex-col gap-1.5">
        <h1 className="m-0 text-[1.4rem] font-semibold">
          {t.unavailableTitle}
        </h1>
        <p className={BODY}>{t.unavailableBody}</p>
      </div>
    );
  } else if (status === "error" || !page) {
    content = (
      <div role="alert" className="flex flex-col items-start gap-2">
        <h1 className="m-0 text-[1.4rem] font-semibold">{t.errorTitle}</h1>
        <p className={BODY}>{t.errorBody}</p>
        {onRetry ? (
          <button
            type="button"
            onClick={onRetry}
            className="inline-flex h-8 items-center rounded-[7px] border border-line-strong bg-doc-panel px-3 text-compact font-medium outline-none hover:bg-state-hover-strong focus-visible:ring-2 focus-visible:ring-focus-ring"
          >
            {t.retry}
          </button>
        ) : null}
      </div>
    );
  } else {
    content = (
      <article className="flex flex-col gap-4">
        <h1 className="m-0 text-[2.1rem] leading-[1.25] font-bold">
          <span aria-hidden="true" className="mr-2">
            {page.icon}
          </span>
          {page.title}
        </h1>
        <PageBody blocks={page.blocks} copy={copy} />
      </article>
    );
  }

  return (
    <div className="flex min-h-dvh flex-col bg-doc-panel text-foreground">
      <main className="mx-auto w-full max-w-[46rem] flex-1 px-5 py-12">
        {content}
      </main>
      <footer className="border-t border-border px-5 py-4 text-center text-crumb text-meta-foreground">
        {t.madeWith}
      </footer>
    </div>
  );
}
