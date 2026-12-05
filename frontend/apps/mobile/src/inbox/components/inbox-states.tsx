import React from "react";
import { View } from "react-native";
import { Button, Skeleton, Text, useTheme } from "@notrelix/ui-mobile";
import { copy } from "../copy";

/** Gray rows while the first read is on its way. */
export function InboxSkeleton({
  rows = 5,
}: {
  readonly rows?: number;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      accessibilityLabel={copy.loading}
      accessibilityRole="progressbar"
      style={{ padding: theme.spacing[4], gap: theme.spacing[5] }}
    >
      {Array.from({ length: rows }, (_, i) => (
        <View key={i} style={{ flexDirection: "row", gap: theme.spacing[3] }}>
          <Skeleton width={40} height={40} radius={20} />
          <View style={{ flex: 1, gap: theme.spacing[2] }}>
            <Skeleton width="90%" height={16} />
            <Skeleton width="60%" height={16} />
            <Skeleton width="35%" height={12} />
          </View>
        </View>
      ))}
    </View>
  );
}

/** Centered title, hint and at most one action, as the board draws it (no icon tile). */
export function InboxEmpty({
  title,
  hint,
  action,
}: {
  readonly title: string;
  readonly hint: string;
  readonly action?: { readonly label: string; readonly onPress: () => void };
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={{
        flex: 1,
        alignItems: "center",
        justifyContent: "center",
        paddingHorizontal: theme.spacing[8] + theme.spacing[2],
        paddingBottom: theme.spacing[8],
      }}
    >
      <Text
        variant="empty-title"
        style={{ textAlign: "center", marginBottom: theme.spacing[2] }}
      >
        {title}
      </Text>
      <Text variant="body" tone="muted" style={{ textAlign: "center" }}>
        {hint}
      </Text>
      {action ? (
        <View style={{ marginTop: theme.spacing[6] }}>
          <Button
            title={action.label}
            variant="secondary"
            fullWidth={false}
            onPress={action.onPress}
          />
        </View>
      ) : null}
    </View>
  );
}
