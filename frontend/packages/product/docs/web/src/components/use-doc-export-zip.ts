import { useCallback, useRef, useState } from "react";
import { buildPagesZip, safeName } from "@notrelix/docs-core/export-zip";
import {
  createBlockApi,
  createPageApi,
  type Block,
  type DocsApiClient,
  type PageApiEndpoints,
} from "@notrelix/docs-state";
import type { DocExportView } from "./doc-page-models";

type Scope = DocExportView["scope"];

const statusOf = (error: unknown) => (error as { status?: unknown }).status;

/**
 * The ZIP download of a subtree or a workspace: reads the page list (the pages the caller may view) and each
 * page's blocks with the caller's own access, so a page they cannot read never reaches the file. One run at a
 * time; closing the dialog stops it between two pages.
 */
export function createUseDocExportZip(
  api: DocsApiClient,
  endpoints: PageApiEndpoints,
) {
  const pageApi = createPageApi(api, endpoints);
  const blockApi = createBlockApi(api, endpoints);
  return function useDocExportZip(input: {
    readonly workspaceId: string;
    readonly pageId: string;
    /** The file name of the ZIP (the open page's or the workspace's). */
    readonly fileName: (scope: Scope) => string;
    readonly toMarkdown: (title: string, blocks: readonly Block[]) => string;
    readonly save: (name: string, blob: Blob) => void;
  }) {
    const [view, setView] = useState<DocExportView | null>(null);
    const run = useRef(0);
    const last = useRef<Scope | null>(null);
    const latest = useRef(input);
    latest.current = input;

    const start = useCallback(async (scope: Scope) => {
      const token = ++run.current;
      const current = () => run.current === token;
      const { workspaceId, pageId } = latest.current;
      last.current = scope;
      let total = 0;
      setView({ scope, status: "running", done: 0, total: 0 });
      try {
        const pages = (await pageApi.getList(workspaceId)).filter(
          (page) => page.status === "active",
        );
        const bytes = await buildPagesZip({
          pages,
          rootId: scope === "subtree" ? pageId : undefined,
          markdown: async (page) => {
            try {
              return latest.current.toMarkdown(
                page.title,
                await blockApi.getList(page.id),
              );
            } catch (error) {
              // A page that stopped being readable meanwhile is left out, not an export failure.
              if (statusOf(error) === 403 || statusOf(error) === 404)
                return null;
              throw error;
            }
          },
          onProgress: (done, count) => {
            total = count;
            if (current()) setView({ scope, status: "running", done, total });
          },
          cancelled: () => !current(),
        });
        if (!bytes || !current()) return;
        if (total === 0) {
          setView({ scope, status: "empty", done: 0, total: 0 });
          return;
        }
        latest.current.save(
          `${safeName(latest.current.fileName(scope))}.zip`,
          new Blob([new Uint8Array(bytes)], { type: "application/zip" }),
        );
        setView(null);
      } catch (error) {
        if (!current()) return;
        setView({
          scope,
          status: statusOf(error) === 403 ? "forbidden" : "failed",
          done: 0,
          total,
        });
      }
    }, []);

    const retry = useCallback(() => {
      if (last.current) void start(last.current);
    }, [start]);
    const cancel = useCallback(() => {
      run.current += 1;
      setView(null);
    }, []);
    return { view, start, retry, cancel };
  };
}
