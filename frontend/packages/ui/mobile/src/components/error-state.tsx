import React from "react";
import { View } from "react-native";
import { useTheme } from "../theme/theme-provider";
import { Button } from "./button";
import { Icon } from "./icon";
import { Text } from "./text";

export interface ErrorStateProps {
  readonly title: string;
  readonly description?: string;
  readonly onRetry?: () => void;
  readonly retryLabel?: string;
}

export function ErrorState({
  title,
  description,
  onRetry,
  retryLabel = "Thử lại",
}: ErrorStateProps): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      accessibilityRole="alert"
      style={{
        alignItems: "center",
        gap: theme.spacing[3],
        padding: theme.spacing[8],
      }}
    >
      <Icon name="AlertCircle" size={32} tone="danger" />
      <Text variant="empty-title" style={{ textAlign: "center" }}>
        {title}
      </Text>
      {description ? (
        <Text variant="body" tone="muted" style={{ textAlign: "center" }}>
          {description}
        </Text>
      ) : null}
      {onRetry ? (
        <Button
          title={retryLabel}
          variant="secondary"
          icon="RefreshCw"
          onPress={onRetry}
          fullWidth={false}
        />
      ) : null}
    </View>
  );
}
