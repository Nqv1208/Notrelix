import React from "react";
import {
  View,
  Text,
  ScrollView,
  StyleSheet,
  TouchableOpacity,
} from "react-native";
import type { Block } from "@notrelix/docs-core";
import {
  MobileDocRenderer,
  type MobileDocRendererProps,
} from "./mobile-doc-renderer";
import { DEFAULT_DOC_LABELS, type MobileDocLabels } from "../render/doc-labels";
import { useDocColors } from "../render/doc-theme";

/**
 * Where the host's read of the page stands. `forbidden` covers both a page the
 * viewer may not see and a page that does not exist: the screen never says
 * which (the producer answers both the same way).
 */
export type MobileDocumentStatus =
  | { readonly kind: "loading" }
  | { readonly kind: "forbidden" }
  | { readonly kind: "error"; readonly onRetry?: () => void };

export interface MobileDocumentScreenProps {
  readonly workspaceId: string;
  readonly documentId: string;
  /**
   * The page's blocks, read by the host (this package does not own server
   * state). When given the page is shown read-only; without them the screen
   * only names the document.
   */
  readonly blocks?: readonly Block[];
  readonly title?: string;
  readonly reader?: Omit<MobileDocRendererProps, "blocks">;
  /** A read that is not finished or failed; wins over `blocks`. */
  readonly status?: MobileDocumentStatus;
}

export function MobileDocumentScreen({
  workspaceId,
  documentId,
  blocks,
  title,
  reader,
  status,
}: MobileDocumentScreenProps): React.ReactNode {
  const colors = useDocColors();
  const labels: MobileDocLabels = { ...DEFAULT_DOC_LABELS, ...reader?.labels };
  if (status)
    return <MobileDocumentStatusView status={status} labels={labels} />;
  if (blocks) {
    return (
      <ScrollView
        style={[styles.container, { backgroundColor: colors.surface }]}
      >
        <Text
          style={[styles.title, { color: colors.text }]}
          accessibilityRole="header"
        >
          {title || labels.untitled}
        </Text>
        <MobileDocRenderer blocks={blocks} {...reader} />
      </ScrollView>
    );
  }
  return (
    <View style={[styles.container, { backgroundColor: colors.surface }]}>
      <Text style={[styles.title, { color: colors.text }]}>Document View</Text>
      <Text style={[styles.detail, { color: colors.muted }]}>
        Workspace: {workspaceId}
      </Text>
      <Text style={[styles.detail, { color: colors.muted }]}>
        Document: {documentId}
      </Text>
    </View>
  );
}

function MobileDocumentStatusView({
  status,
  labels,
}: {
  status: MobileDocumentStatus;
  labels: MobileDocLabels;
}): React.ReactNode {
  const colors = useDocColors();
  const centered = [styles.centered, { backgroundColor: colors.surface }];
  const detail = [styles.detail, { color: colors.muted }];
  if (status.kind === "loading") {
    return (
      <View
        style={centered}
        accessibilityRole="progressbar"
        accessibilityLabel={labels.loading}
      >
        <Text style={detail}>{labels.loading}</Text>
      </View>
    );
  }
  if (status.kind === "forbidden") {
    return (
      <View style={centered}>
        <Text style={detail} accessibilityRole="alert">
          {labels.noAccess}
        </Text>
      </View>
    );
  }
  return (
    <View style={centered}>
      <Text style={detail} accessibilityRole="alert">
        {labels.loadError}
      </Text>
      {status.onRetry ? (
        <TouchableOpacity
          style={[styles.retry, { borderColor: colors.line }]}
          onPress={status.onRetry}
          accessibilityRole="button"
        >
          <Text style={[styles.retryText, { color: colors.link }]}>
            {labels.retry}
          </Text>
        </TouchableOpacity>
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  container: {
    flex: 1,
    padding: 16,
  },
  centered: {
    flex: 1,
    padding: 16,
    alignItems: "center",
    justifyContent: "center",
  },
  title: {
    fontSize: 20,
    fontWeight: "bold",
    marginBottom: 8,
  },
  detail: {
    fontSize: 14,
    marginTop: 4,
    textAlign: "center",
  },
  retry: {
    marginTop: 12,
    paddingVertical: 8,
    paddingHorizontal: 16,
    borderRadius: 8,
    borderWidth: 1,
  },
  retryText: {
    fontSize: 14,
  },
});
