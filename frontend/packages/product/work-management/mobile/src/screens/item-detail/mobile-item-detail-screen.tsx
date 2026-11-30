import React from "react";
import { Screen, Text } from "@notrelix/ui-mobile";

export interface MobileItemDetailScreenProps {
  itemId: string;
  boardId: string;
}

export function MobileItemDetailScreen({
  itemId,
  boardId,
}: MobileItemDetailScreenProps) {
  return (
    <Screen>
      <Text variant="section-heading">Item: {itemId}</Text>
      <Text variant="body" tone="muted">
        Board: {boardId}
      </Text>
      {/* TODO: Implement mobile item detail with bottom-sheet editors */}
    </Screen>
  );
}
