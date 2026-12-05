import React from "react";
import { Screen, Text } from "@notrelix/ui-mobile";

export interface MobileBoardScreenProps {
  boardId: string;
  workspaceId: string;
}

export function MobileBoardScreen({
  boardId,
  workspaceId,
}: MobileBoardScreenProps) {
  return (
    <Screen>
      <Text variant="section-heading">Board: {boardId}</Text>
      <Text variant="body" tone="muted">
        Workspace: {workspaceId}
      </Text>
      {/* TODO: Implement mobile board list view */}
    </Screen>
  );
}
