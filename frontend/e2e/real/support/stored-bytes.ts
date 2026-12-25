import { execFileSync } from "node:child_process";

/**
 * Stores a file row of `bytes` for an account in the stack's own database. A plan holds gigabytes, which no journey can
 * upload; the limit reads the size of the row and never the object behind it.
 */
export function storeBytesInDatabase(
  accountId: string,
  workspaceId: string,
  bytes: number,
) {
  for (const id of [accountId, workspaceId])
    if (!/^[0-9a-f-]{36}$/i.test(id)) throw new Error("not an id");
  execFileSync("docker", [
    "exec",
    "notrelix-fe-real-e2e-postgres",
    "psql",
    "-U",
    "postgres",
    "-d",
    "notrelix_real_e2e",
    "-v",
    "ON_ERROR_STOP=1",
    "-c",
    `INSERT INTO collab.attachments (id, account_id, workspace_id, type, resource_type, resource_id, file_name, file_size, mime_type, storage_key, created_at)
     VALUES (gen_random_uuid(), '${accountId}', '${workspaceId}', 'Document', 'documents.page', gen_random_uuid(), 'archive.zip', ${Math.trunc(bytes)}, 'application/zip', 'real-e2e/' || gen_random_uuid(), now())`,
  ]);
}
