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
const tags = (state: string) => [
  "fui-surface--workspace.audit",
  `fui-state--${state}`,
];

export const Default: Story = {
  render: () => surface(auditDefaultScenario()),
  tags: tags("Default"),
};
export const Loading: Story = {
  render: () => surface(auditLoadingScenario()),
  tags: tags("Loading"),
};
export const Empty: Story = {
  render: () => surface(auditEmptyScenario()),
  tags: tags("Empty"),
};
export const NoMatch: Story = {
  render: () => surface(auditNoMatchScenario()),
  tags: tags("Empty"),
};
export const ErrorState: Story = {
  name: "Error",
  render: () => surface(auditErrorScenario()),
  tags: tags("Error"),
};
export const Forbidden: Story = {
  render: () => surface(auditForbiddenScenario()),
  tags: tags("PermissionLimited"),
};
export const AdminReadOnly: Story = {
  render: () => surface(auditAdminScenario()),
  tags: tags("ReadOnly"),
};
export const ExportTooLarge: Story = {
  render: () => surface(auditExportTooLargeScenario()),
  tags: tags("Error"),
};
export const MoreFailed: Story = {
  render: () => surface(auditMoreErrorScenario()),
  tags: tags("Error"),
};
