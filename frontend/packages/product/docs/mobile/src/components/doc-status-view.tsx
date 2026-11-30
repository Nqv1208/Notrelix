import React from "react";
import { View } from "react-native";
import {
  EmptyState,
  ErrorState,
  Skeleton,
  useTheme,
} from "@notrelix/ui-mobile";
import type { MobileDocLabels } from "../render/doc-labels";

/**
 * Where the host's read of the page stands. `forbidden` covers both a page the
 * viewer may not see and a page that does not exist: the screen never says
 * which (the producer answers both the same way).
 */
export type MobileDocumentStatus =
  | { readonly kind: "loading" }
  | { readonly kind: "forbidden" }
  | { readonly kind: "error"; readonly onRetry?: () => void };

export function MobileDocumentStatusView({
  status,
  labels,
}: {
  status: MobileDocumentStatus;
  labels: MobileDocLabels;
}): React.ReactNode {
  const theme = useTheme();
  const base = {
    flex: 1,
    backgroundColor: theme.colors.panel,
    justifyContent: "center" as const,
  };
  if (status.kind === "loading") {
    return (
      <View
        style={[
          base,
          {
            justifyContent: "flex-start",
            padding: theme.spacing[5],
            gap: theme.spacing[3],
          },
        ]}
        accessibilityRole="progressbar"
        accessibilityLabel={labels.loading}
      >
        <Skeleton width="85%" height={32} />
        <Skeleton width="45%" height={16} />
        <View style={{ height: theme.spacing[3] }} />
        <Skeleton height={18} />
        <Skeleton height={18} />
        <Skeleton width="70%" height={18} />
      </View>
    );
  }
  if (status.kind === "forbidden") {
    return (
      <View style={base} accessibilityRole="alert">
        <EmptyState icon="Lock" title={labels.noAccess} />
      </View>
    );
  }
  return (
    <View style={base}>
      <ErrorState
        title={labels.loadError}
        onRetry={status.onRetry}
        retryLabel={labels.retry}
      />
    </View>
  );
}
