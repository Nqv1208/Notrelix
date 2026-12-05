import React from "react";
import { View } from "react-native";
import {
  Icon,
  PressableScale,
  Text,
  fontFamilyFor,
  useTheme,
} from "@notrelix/ui-mobile";
import { SIGN_IN_COPY as copy } from "./sign-in-copy";
import type { Workspace } from "./sign-in-gateway";
import { WorkspaceTile } from "./workspace-tile";

/** The bordered list of workspaces to pick from (Auth-Workspace). */
export function WorkspaceList({
  workspaces,
  onPick,
}: {
  readonly workspaces: readonly Workspace[];
  readonly onPick: (workspace: Workspace) => void;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={{
        borderRadius: theme.radius.xl,
        borderWidth: theme.borderWidth.control,
        borderColor: theme.colors.line,
        backgroundColor: theme.colors.panel,
        overflow: "hidden",
      }}
    >
      {workspaces.map((workspace, index) => (
        <PressableScale
          key={workspace.id}
          accessibilityRole="button"
          accessibilityLabel={workspace.name}
          scaleTo={0.98}
          onPress={() => onPick(workspace)}
          style={{
            minHeight: 72,
            flexDirection: "row",
            alignItems: "center",
            gap: theme.spacing[3],
            paddingHorizontal: theme.spacing[4],
            borderTopWidth: index === 0 ? 0 : theme.borderWidth.hairline,
            borderTopColor: theme.colors.line,
          }}
        >
          <WorkspaceTile name={workspace.name} size={44} />
          <View style={{ flex: 1 }}>
            <Text
              variant="subheading"
              numberOfLines={1}
              style={{ fontFamily: fontFamilyFor("sans", "600") }}
            >
              {workspace.name}
            </Text>
            {workspace.memberCount !== null ? (
              <Text variant="body" tone="muted" numberOfLines={1}>
                {copy.members(workspace.memberCount)}
              </Text>
            ) : null}
          </View>
          <Icon name="ChevronRight" size={20} tone="meta" />
        </PressableScale>
      ))}
    </View>
  );
}
