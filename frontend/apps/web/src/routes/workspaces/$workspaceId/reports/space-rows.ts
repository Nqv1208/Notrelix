/** One Space of `GET /workspaces/{id}/spaces/tree`, the fields the report pickers read. */
export interface SpaceRow {
  readonly id?: string;
  readonly name?: string | null;
  readonly spaceType?: string | null;
  readonly isArchived?: boolean;
}

interface SpaceTreePage {
  readonly items?: readonly SpaceRow[] | null;
  readonly nextCursor?: string | null;
}

/** Every Space of the tree: the endpoint answers a page `{ items, nextCursor }`, 200 at most, never a bare list. */
export async function readSpaceRows(
  api: {
    get<T>(
      url: string,
      options?: { skipGlobalErrorToast?: boolean },
    ): Promise<T>;
  },
  workspaceId: string,
): Promise<SpaceRow[]> {
  const rows: SpaceRow[] = [];
  let cursor: string | null = null;
  do {
    const page: SpaceTreePage | null = await api.get<SpaceTreePage | null>(
      `/workspaces/${encodeURIComponent(workspaceId)}/spaces/tree?limit=200${cursor ? `&cursor=${encodeURIComponent(cursor)}` : ""}`,
      { skipGlobalErrorToast: true },
    );
    rows.push(...(page?.items ?? []));
    cursor = page?.nextCursor ?? null;
  } while (cursor);
  return rows;
}
