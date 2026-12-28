/**
 * Assembles the global operation registry from all context handler modules.
 *
 * Each context registers its own operations independently.
 * The registry enforces the closed-world rule on dispatch.
 *
 * Plan: 06-HANDLERS-PROJECTIONS.md §Context layout, 01-FREEZE-SPEC.md §FZ-S06
 */

import { MockOperationRegistry } from "./operation-registry";
import { identityOperations } from "../contexts/identity/identity.handlers";
import { workspaceOperations } from "../contexts/workspace/workspace.handlers";
import { accountOperations } from "../contexts/account/account.handlers";
import { notificationsOperations } from "../contexts/notifications/notifications.handlers";
import { workManagementOperations } from "../contexts/work-management";
import { documentsOperations } from "../contexts/documents";
import { dashboardSnapshotsOperations } from "../contexts/analytics/dashboard-snapshots.handlers";
import { dashboardsOperations } from "../contexts/analytics/dashboards.handlers";
import { metricsOperations } from "../contexts/analytics/metrics.handlers";
import { activityReportOperations } from "../contexts/analytics/activity-report.handlers";
import { workReportOperations } from "../contexts/analytics/work-report.handlers";
import { billingOperations } from "../contexts/billing/billing.handlers";
import { integrationsOperations } from "../contexts/integrations/integrations.handlers";
import { workFeedOperations } from "../contexts/work-feed/work-feed.handlers";
import { chatOperations } from "../contexts/chat";

export function buildOperationRegistry(): MockOperationRegistry {
  const registry = new MockOperationRegistry();

  registry.registerMany([
    // Core identity
    ...identityOperations,
    // Workspace (includes COMPATIBILITY-GAP legacy views/members)
    ...workspaceOperations,
    // Account (COMPATIBILITY-GAP)
    ...accountOperations,
    // Notifications
    ...notificationsOperations,
    // Work Management (boards, lists, cards)
    ...workManagementOperations,
    // Documents (pages)
    ...documentsOperations,
    // Work feed (CTR-GAP-WS-*): Home, My work and Inbox beyond the contract
    ...workFeedOperations,
    // Analytics: the read-only work reports the producer serves
    ...workReportOperations,
    ...activityReportOperations,
    // Analytics: the released Metric catalog the producer serves
    ...metricsOperations,
    // Analytics: the dashboards the producer serves
    ...dashboardsOperations,
    ...dashboardSnapshotsOperations,
    // Billing (CTR-GAP-BILLING): the Plans and billing pages
    ...billingOperations,
    // Integrations: the connections, the OAuth redirect and the outgoing webhook
    ...integrationsOperations,
    // Chat (S1.6): channels, groups, members, messages, read state (the Chat contract, no consumer yet)
    ...chatOperations,
    // Note: Search is CONTRACT-BLOCKED (CTR-GAP-SEARCH) until authoritative producer contract lands.
  ]);

  return registry;
}
