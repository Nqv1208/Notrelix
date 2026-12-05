import type { MobileRuntime } from "@notrelix/runtime-mobile";
import type { Workspace } from "./sign-in-gateway";

interface WorkspaceRow {
  readonly id?: string;
  readonly name?: string;
  readonly memberCount?: number;
}

/** The workspaces the signed-in person belongs to (`GET /workspaces`), in natural name order ("2" before "10"). */
export async function fetchWorkspaces(
  client: MobileRuntime["client"],
): Promise<readonly Workspace[]> {
  const rows = await client.api.get<readonly WorkspaceRow[] | null>(
    "/workspaces",
    { skipGlobalErrorToast: true },
  );
  return (Array.isArray(rows) ? rows : [])
    .flatMap((row) =>
      row.id
        ? [
            {
              id: row.id,
              name: row.name ?? "",
              memberCount:
                typeof row.memberCount === "number" ? row.memberCount : null,
            },
          ]
        : [],
    )
    .sort((a, b) => a.name.localeCompare(b.name, "vi", { numeric: true }));
}
