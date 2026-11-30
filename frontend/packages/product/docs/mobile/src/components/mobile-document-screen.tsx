import React from "react";
import { ScrollView, View } from "react-native";
import { Text, fontFamilyFor, useTheme } from "@notrelix/ui-mobile";
import type { Block } from "@notrelix/docs-core";
import {
  MobileDocRenderer,
  type MobileDocRendererProps,
} from "./mobile-doc-renderer";
import {
  MobileDocumentStatusView,
  type MobileDocumentStatus,
} from "./doc-status-view";
import { DEFAULT_DOC_LABELS, type MobileDocLabels } from "../render/doc-labels";
import { useDocColors } from "../render/doc-theme";

export type { MobileDocumentStatus } from "./doc-status-view";

/** The page title in the reader's display style (the title block of the page). */
export function DocTitle({ children }: { children: string }): React.ReactNode {
  const colors = useDocColors();
  return (
    <Text
      accessibilityRole="header"
      style={{
        color: colors.text,
        fontFamily: fontFamilyFor("sans", "700"),
        fontSize: 30,
        lineHeight: 38,
        letterSpacing: -0.6,
        marginTop: 8,
        marginBottom: 12,
      }}
    >
      {children}
    </Text>
  );
}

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
  const theme = useTheme();
  const labels: MobileDocLabels = { ...DEFAULT_DOC_LABELS, ...reader?.labels };
  if (status)
    return <MobileDocumentStatusView status={status} labels={labels} />;
  if (blocks) {
    return (
      <ScrollView
        style={{ flex: 1, backgroundColor: colors.surface }}
        contentContainerStyle={{
          paddingHorizontal: theme.spacing[5],
          paddingTop: theme.spacing[4],
        }}
      >
        <DocTitle>{title || labels.untitled}</DocTitle>
        <MobileDocRenderer blocks={blocks} {...reader} />
      </ScrollView>
    );
  }
  return (
    <View
      style={{
        flex: 1,
        backgroundColor: colors.surface,
        padding: theme.spacing[4],
      }}
    >
      <DocTitle>{labels.untitled}</DocTitle>
      <Text variant="body" tone="muted">
        {workspaceId}
      </Text>
      <Text variant="body" tone="muted">
        {documentId}
      </Text>
    </View>
  );
}
