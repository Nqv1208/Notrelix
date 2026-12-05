import React from "react";
import { Screen, Text } from "@notrelix/ui-mobile";

export interface MobileWorkspaceHomeProps {
  workspaceId: string;
}

export function MobileWorkspaceHome({ workspaceId }: MobileWorkspaceHomeProps) {
  return (
    <Screen>
      <Text variant="page-title">Workspace Home</Text>
      <Text variant="body" tone="muted">
        Workspace: {workspaceId}
      </Text>
      {/* TODO: Implement mobile workspace home with board list */}
    </Screen>
  );
}
