import type { DocsApiClient, PageApiEndpoints } from "./page.api";

/** What `Documents.Collab.IssueTicket` answers: one socket, one page, one person. */
export interface CollabTicket {
  readonly ticket: string;
  readonly webSocketUrl: string;
  readonly mode: "edit" | "view";
  readonly epoch: number;
}

export function createCollabApi(
  api: DocsApiClient,
  endpoints: PageApiEndpoints,
) {
  const page = (pageId: string) => endpoints.pages.detail(pageId);
  // Live editing being off is an ordinary answer, never a toast.
  const quiet = { skipGlobalErrorToast: true };
  return {
    /** Hands the page to live editing; refused when the deployment has it off. */
    async enable(pageId: string): Promise<void> {
      await api.post(`${page(pageId)}/collab/enable`, {}, quiet);
    },
    async ticket(pageId: string): Promise<CollabTicket> {
      return api.post<CollabTicket>(
        `${page(pageId)}/collab-ticket`,
        {},
        quiet,
      );
    },
  };
}

export type CollabApi = ReturnType<typeof createCollabApi>;
