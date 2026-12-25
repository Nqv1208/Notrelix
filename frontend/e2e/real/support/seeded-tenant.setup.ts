import { execFileSync } from "node:child_process";

/**
 * The seeded tenant is on Pro and already holds the five workspaces Pro allows, while many journeys make a workspace of
 * their own in it. This gives that one account an unlimited workspace count, the same override an operator grants. The plan
 * catalog is not touched: the limit of five is proven on a new Pro account in `workspace-create.real.e2e.spec.ts`.
 */
export default function giveTheSeededTenantRoom() {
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
    `INSERT INTO billing.entitlements (id, account_id, target_scope, feature_code, is_unlimited, limit_value, source, status, created_at)
     SELECT gen_random_uuid(), w.account_id, 'Account', 'WORKSPACE_COUNT', true, 0, 'Manual', 'Active', now()
       FROM workspace.workspaces w
      WHERE w.slug = 'workspace-1'
        AND NOT EXISTS (SELECT 1 FROM billing.entitlements e
                         WHERE e.account_id = w.account_id AND e.feature_code = 'WORKSPACE_COUNT')`,
  ]);
}
