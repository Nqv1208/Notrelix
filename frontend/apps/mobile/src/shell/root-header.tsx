import React from "react";
import { Pressable, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useRouter } from "expo-router";
import { Icon, IconButton, Text, useTheme } from "@notrelix/ui-mobile";
import { useDrawer } from "./drawer-context";
import { useInboxSummaryQuery } from "./shell-queries";
import { otherWorkspacesUnread } from "./workspace-model";
import { WorkspaceTile } from "./workspace-tile";
import { useWorkspaces } from "./workspace-store";

export interface RootHeaderViewProps {
  readonly workspaceId: string;
  readonly workspaceName: string;
  /** Another workspace has something new: the tile shows a red dot. */
  readonly otherHasNew: boolean;
  readonly onOpenDrawer: () => void;
  readonly onSearch: () => void;
  /** Distance from the top of the screen to the header row (the status bar inset). */
  readonly topInset?: number;
}

/** The header of every tab root: workspace tile and name (opens the drawer) and the search button. */
export function RootHeaderView({
  workspaceId,
  workspaceName,
  otherHasNew,
  onOpenDrawer,
  onSearch,
  topInset = 0,
}: RootHeaderViewProps): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={{
        paddingTop: topInset,
        paddingLeft: theme.spacing[4],
        paddingRight: theme.spacing[2],
        backgroundColor: theme.colors.canvas,
        flexDirection: "row",
        alignItems: "center",
        minHeight: theme.sizes.touchTarget + topInset + theme.spacing[2],
      }}
    >
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={`Workspace ${workspaceName}, đổi workspace`}
        accessibilityHint={
          otherHasNew ? "Có mục mới ở workspace khác" : undefined
        }
        onPress={onOpenDrawer}
        style={{
          flex: 1,
          minHeight: theme.sizes.touchTarget,
          flexDirection: "row",
          alignItems: "center",
          gap: theme.spacing[2],
        }}
      >
        <WorkspaceTile
          id={workspaceId}
          name={workspaceName}
          size={32}
          dot={otherHasNew}
        />
        <Text variant="subheading" numberOfLines={1} style={{ flexShrink: 1 }}>
          {workspaceName}
        </Text>
        <Icon name="ChevronDown" size={16} tone="muted" />
      </Pressable>
      <IconButton
        icon="Search"
        accessibilityLabel="Tìm kiếm"
        onPress={onSearch}
      />
    </View>
  );
}

/** The live header: the active workspace, the red dot from the inbox summary, and the two actions. */
export function RootHeader(): React.ReactNode {
  const { active } = useWorkspaces();
  const { openDrawer } = useDrawer();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const summary = useInboxSummaryQuery();
  if (!active) return <View style={{ height: insets.top }} />;
  return (
    <RootHeaderView
      workspaceId={active.id}
      workspaceName={active.name}
      otherHasNew={otherWorkspacesUnread(summary.data, active.id) > 0}
      onOpenDrawer={() => openDrawer()}
      onSearch={() => router.push("/search")}
      topInset={insets.top}
    />
  );
}
