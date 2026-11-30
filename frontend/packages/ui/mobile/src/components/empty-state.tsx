import React from "react";
import { View } from "react-native";
import { useTheme } from "../theme/theme-provider";
import { Button } from "./button";
import { Text } from "./text";

export interface EmptyStateProps {
  readonly title: string;
  readonly description?: string;
  /** One action, per the spec: empty states offer a single next step. */
  readonly action?: { readonly label: string; readonly onPress: () => void };
}

export function EmptyState({
  title,
  description,
  action,
}: EmptyStateProps): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={{
        alignItems: "center",
        gap: theme.spacing[3],
        padding: theme.spacing[8],
      }}
    >
      <Text variant="empty-title" style={{ textAlign: "center" }}>
        {title}
      </Text>
      {description ? (
        <Text variant="body" tone="muted" style={{ textAlign: "center" }}>
          {description}
        </Text>
      ) : null}
      {action ? (
        <Button
          title={action.label}
          onPress={action.onPress}
          fullWidth={false}
        />
      ) : null}
    </View>
  );
}
