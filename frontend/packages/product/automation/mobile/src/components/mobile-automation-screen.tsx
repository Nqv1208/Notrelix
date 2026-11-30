import React from "react";
import { Screen, Text } from "@notrelix/ui-mobile";

export interface MobileAutomationScreenProps {
  readonly workspaceId: string;
}

export function MobileAutomationScreen({
  workspaceId,
}: MobileAutomationScreenProps): React.ReactNode {
  return (
    <Screen>
      <Text variant="section-heading">Automation Rules</Text>
      <Text variant="body" tone="muted">
        Workspace: {workspaceId}
      </Text>
    </Screen>
  );
}
