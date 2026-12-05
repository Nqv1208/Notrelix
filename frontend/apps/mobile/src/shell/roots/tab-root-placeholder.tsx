import React from "react";
import { Screen, Text } from "@notrelix/ui-mobile";
import { useWorkspaces } from "../workspace-store";

/** Stands in for a tab's screen until the feature lane that owns it lands; it shows the workspace it reads. */
export function TabRootPlaceholder({
  title,
}: {
  readonly title: string;
}): React.ReactNode {
  const { active } = useWorkspaces();
  return (
    <Screen>
      <Text variant="page-title">{title}</Text>
      <Text variant="body" tone="muted">
        {active?.name ?? ""}
      </Text>
    </Screen>
  );
}
