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
  title: "Workspace/TokenPolicy",
  parameters: { layout: "fullscreen" },
};

export default meta;
type Story = StoryObj;

const noop = () => undefined;
const surface = (scenario: TokenPolicyScenario) => (
  <WorkspaceTokenPolicySurface {...scenario} onChange={noop} onRetry={noop} />
);
const tags = (state: string) => [
  "fui-surface--workspace.token-policy",
  `fui-state--${state}`,
];

export const Default: Story = {
  render: () => surface(tokenPolicyDefaultScenario()),
  tags: tags("Default"),
};
export const Loading: Story = {
  render: () => surface(tokenPolicyLoadingScenario()),
  tags: tags("Loading"),
};
export const ErrorState: Story = {
  name: "Error",
  render: () => surface(tokenPolicyErrorScenario()),
  tags: tags("Error"),
};
export const AdminReadOnly: Story = {
  render: () => surface(tokenPolicyAdminScenario()),
  tags: tags("ReadOnly"),
};
export const Conflict: Story = {
  render: () => surface(tokenPolicyConflictScenario()),
  tags: tags("Error"),
};
export const Saving: Story = {
  render: () => surface(tokenPolicySavingScenario()),
  tags: tags("Default"),
};
