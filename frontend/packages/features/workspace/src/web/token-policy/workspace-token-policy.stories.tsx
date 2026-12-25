import type { Meta, StoryObj } from "@storybook/react";

import {
  tokenPolicyAdminScenario,
  tokenPolicyConflictScenario,
  tokenPolicyDefaultScenario,
  tokenPolicyErrorScenario,
  tokenPolicyLoadingScenario,
  tokenPolicySavingScenario,
  type TokenPolicyScenario,
} from "../../verification/workspace-token-policy-fixtures";
import { WorkspaceTokenPolicySurface } from "./workspace-token-policy-surface";

const meta: Meta = {
  title: "Workspace/Token policy",
  parameters: { layout: "fullscreen" },
};

export default meta;
type Story = StoryObj;

const noop = () => undefined;
const surface = (scenario: TokenPolicyScenario) => (
  <WorkspaceTokenPolicySurface {...scenario} onChange={noop} onRetry={noop} />
);

export const Default: Story = {
  render: () => surface(tokenPolicyDefaultScenario()),
  tags: ["fui-surface--workspace.token-policy", "fui-state--Default"],
};
export const Loading: Story = {
  render: () => surface(tokenPolicyLoadingScenario()),
  tags: ["fui-surface--workspace.token-policy", "fui-state--Loading"],
};
export const ErrorState: Story = {
  name: "Error",
  render: () => surface(tokenPolicyErrorScenario()),
  tags: ["fui-surface--workspace.token-policy", "fui-state--Error"],
};
export const AdminReadOnly: Story = {
  render: () => surface(tokenPolicyAdminScenario()),
  tags: ["fui-surface--workspace.token-policy", "fui-state--ReadOnly"],
};
export const Conflict: Story = {
  render: () => surface(tokenPolicyConflictScenario()),
  tags: ["fui-surface--workspace.token-policy", "fui-state--Error"],
};
export const Saving: Story = {
  render: () => surface(tokenPolicySavingScenario()),
  tags: ["fui-surface--workspace.token-policy", "fui-state--Default"],
};
