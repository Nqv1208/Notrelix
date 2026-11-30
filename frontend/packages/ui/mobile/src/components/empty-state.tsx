import React from "react";
import { View } from "react-native";
import type { IconName } from "../icons/icon-set";
import { useTheme } from "../theme/theme-provider";
import { Button } from "./button";
import { Icon } from "./icon";
import { Text } from "./text";

export interface EmptyStateProps {
  readonly title: string;
  readonly description?: string;
  readonly icon?: IconName;
  /** One action, per the spec: empty states offer a single next step. */
  readonly action?: { readonly label: string; readonly onPress: () => void };
}

export function EmptyState({
  title,
  description,
  icon = "Inbox",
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
      <View
        style={{
          width: 56,
          height: 56,
          borderRadius: theme.radius.xl,
          alignItems: "center",
          justifyContent: "center",
          backgroundColor: theme.colors.accentSoft,
        }}
      >
        <Icon name={icon} size={26} tone="accent" />
      </View>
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
