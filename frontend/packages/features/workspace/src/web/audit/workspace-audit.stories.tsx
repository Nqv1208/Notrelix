import type { Meta, StoryObj } from "@storybook/react";

import {
  auditAdminScenario,
  auditDefaultScenario,
  auditEmptyScenario,
  auditErrorScenario,
  auditExportTooLargeScenario,
  auditForbiddenScenario,
  auditLoadingScenario,
  auditMoreErrorScenario,
  auditNoMatchScenario,
  type AuditScenario,
} from "../../verification/workspace-audit-fixtures";
import { WorkspaceAuditSurface } from "./workspace-audit-surface";

const meta: Meta = {
  title: "Workspace/Audit",
  parameters: { layout: "fullscreen" },
};

export default meta;
type Story = StoryObj;

const noop = () => undefined;
const surface = (scenario: AuditScenario) => (
  <WorkspaceAuditSurface
    {...scenario}
    onFilter={noop}
    onMore={noop}
    onRetry={noop}
    onExport={noop}
  />
);

export const Default: Story = {
  render: () => surface(auditDefaultScenario()),
  tags: ["fui-surface--workspace.audit", "fui-state--Default"],
};
export const Loading: Story = {
  render: () => surface(auditLoadingScenario()),
  tags: ["fui-surface--workspace.audit", "fui-state--Loading"],
};
export const Empty: Story = {
  render: () => surface(auditEmptyScenario()),
  tags: ["fui-surface--workspace.audit", "fui-state--Empty"],
};
export const NoMatch: Story = {
  render: () => surface(auditNoMatchScenario()),
  tags: ["fui-surface--workspace.audit", "fui-state--Empty"],
};
export const ErrorState: Story = {
  name: "Error",
  render: () => surface(auditErrorScenario()),
  tags: ["fui-surface--workspace.audit", "fui-state--Error"],
};
export const Forbidden: Story = {
  render: () => surface(auditForbiddenScenario()),
  tags: ["fui-surface--workspace.audit", "fui-state--PermissionLimited"],
};
export const AdminReadOnly: Story = {
  render: () => surface(auditAdminScenario()),
  tags: ["fui-surface--workspace.audit", "fui-state--ReadOnly"],
};
export const ExportTooLarge: Story = {
  render: () => surface(auditExportTooLargeScenario()),
  tags: ["fui-surface--workspace.audit", "fui-state--Error"],
};
export const MoreFailed: Story = {
  render: () => surface(auditMoreErrorScenario()),
  tags: ["fui-surface--workspace.audit", "fui-state--Error"],
};
