import React, { type ComponentRef, type Ref } from "react";
import { Pressable, ScrollView, View } from "react-native";
import { Avatar, Badge, Icon, Text, useTheme } from "@notrelix/ui-mobile";
import type { ShellSpace } from "./shell-api";
import {
  attentionLine,
  roleLabel,
  unreadOf,
  type InboxSummary,
  type ShellWorkspace,
  type WorkspaceAttention,
} from "./workspace-model";
import { WorkspaceTile } from "./workspace-tile";

export const DRAWER_RAIL_WIDTH = 76;
export const DRAWER_WIDTH = 332;

export type DrawerMode = "all" | "workspace";

export interface WorkspaceDrawerViewProps {
  readonly workspaces: readonly ShellWorkspace[];
  readonly activeId: string | null;
  readonly mode: DrawerMode;
  readonly summary: InboxSummary | undefined;
  readonly attention: Readonly<Record<string, WorkspaceAttention | undefined>>;
  readonly spaces: readonly ShellSpace[];
  readonly role: string | null;
  readonly userName: string;
  readonly currentTab: string | null;
  readonly titleRef?: Ref<ComponentRef<typeof View>>;
  readonly onSelectAll: () => void;
  readonly onSelectWorkspace: (workspaceId: string) => void;
  readonly onAddWorkspace: () => void;
  readonly onHome: () => void;
  readonly onInbox: () => void;
  readonly onSpace: (spaceId: string | null) => void;
  readonly onInvite: () => void;
  readonly onAccount: () => void;
  readonly onSharedInbox: () => void;
}

function RailItem({
  label,
  selected,
  onPress,
  children,
}: {
  label: string;
  selected: boolean;
  onPress: () => void;
  children: React.ReactNode;
}) {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={label}
      accessibilityState={{ selected }}
      onPress={onPress}
      style={{
        width: DRAWER_RAIL_WIDTH,
        minHeight: theme.sizes.touchTarget + 8,
        alignItems: "center",
        justifyContent: "center",
      }}
    >
      {children}
    </Pressable>
  );
}

function PanelRow({
  title,
  trailing,
  selected = false,
  onPress,
  accessibilityLabel,
}: {
  title: string;
  trailing?: string | number;
  selected?: boolean;
  onPress: () => void;
  accessibilityLabel?: string;
}) {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={
        accessibilityLabel ??
        (trailing !== undefined ? `${title}, ${trailing}` : title)
      }
      accessibilityState={{ selected }}
      onPress={onPress}
      style={({ pressed }) => ({
        minHeight: theme.sizes.touchTarget + 4,
        flexDirection: "row",
        alignItems: "center",
        paddingHorizontal: theme.spacing[4],
        backgroundColor: selected
          ? theme.colors.accentSoft
          : pressed
            ? theme.colors.hover
            : "transparent",
      })}
    >
      <Text
        variant="subheading"
        tone={selected ? "accent" : "default"}
        numberOfLines={1}
        style={{ flex: 1 }}
      >
        {title}
      </Text>
      {trailing !== undefined ? (
        <Text variant="metadata" tone="meta">
          {trailing}
        </Text>
      ) : null}
    </Pressable>
  );
}

/** The left drawer: the workspace rail and the panel of the selected workspace (or of all of them). */
export function WorkspaceDrawerView(
  props: WorkspaceDrawerViewProps,
): React.ReactNode {
  const theme = useTheme();
  const { workspaces, activeId, mode, summary } = props;
  const selected = workspaces.find((w) => w.id === activeId) ?? null;
  const total = summary?.total ?? 0;
  const lineStyle = {
    height: theme.borderWidth.hairline,
    backgroundColor: theme.colors.line,
  };

  return (
    <View
      accessibilityViewIsModal
      style={{
        width: DRAWER_WIDTH,
        flex: 1,
        flexDirection: "row",
        backgroundColor: theme.colors.panel,
      }}
    >
      <View
        style={{
          width: DRAWER_RAIL_WIDTH,
          backgroundColor: theme.colors.sidebar,
          paddingTop: 64,
          alignItems: "center",
        }}
      >
        <ScrollView
          showsVerticalScrollIndicator={false}
          contentContainerStyle={{ alignItems: "center" }}
        >
          <RailItem
            label={
              total > 0
                ? `Tất cả workspace, ${total} chưa đọc`
                : "Tất cả workspace"
            }
            selected={mode === "all"}
            onPress={props.onSelectAll}
          >
            <View
              style={{
                width: 44,
                height: 44,
                borderRadius: theme.radius.lg,
                backgroundColor: theme.colors.panel,
                alignItems: "center",
                justifyContent: "center",
                borderWidth: mode === "all" ? 2 : 0,
                borderColor: theme.colors.accent,
              }}
            >
              <Icon name="Inbox" size={22} tone="default" />
              {total > 0 ? (
                <View style={{ position: "absolute", top: -6, right: -8 }}>
                  <Badge count={total} tone="danger" />
                </View>
              ) : null}
            </View>
          </RailItem>
          <View
            style={[lineStyle, { width: 28, marginVertical: theme.spacing[1] }]}
          />
          {workspaces.map((w) => {
            const unread = unreadOf(summary, w.id);
            const state =
              unread.unread > 0
                ? `, ${unread.unread} chưa đọc${unread.hasMention ? ", có người nhắc đến bạn" : ""}`
                : "";
            return (
              <RailItem
                key={w.id}
                label={`${w.name}${state}`}
                selected={mode === "workspace" && w.id === activeId}
                onPress={() => props.onSelectWorkspace(w.id)}
              >
                <WorkspaceTile
                  id={w.id}
                  name={w.name}
                  selected={mode === "workspace" && w.id === activeId}
                  {...(unread.hasMention
                    ? { dot: true }
                    : { badge: unread.unread })}
                />
              </RailItem>
            );
          })}
          <RailItem
            label="Thêm workspace"
            selected={false}
            onPress={props.onAddWorkspace}
          >
            <View
              style={{
                width: 44,
                height: 44,
                borderRadius: 22,
                borderWidth: 1.5,
                borderStyle: "dashed",
                borderColor: theme.colors.lineStrong,
                alignItems: "center",
                justifyContent: "center",
              }}
            >
              <Icon name="Plus" size={20} tone="muted" />
            </View>
          </RailItem>
        </ScrollView>
      </View>

      <View style={{ flex: 1, paddingTop: 64 }}>
        {mode === "all" ? (
          <>
            <View
              ref={props.titleRef}
              accessible
              accessibilityRole="header"
              style={{
                paddingHorizontal: theme.spacing[4],
                paddingBottom: theme.spacing[3],
              }}
            >
              <Text variant="page-title">Tất cả workspace</Text>
              <Text variant="body" tone="muted">
                Việc cần bạn ở mọi workspace
              </Text>
            </View>
            <ScrollView style={{ flex: 1 }}>
              {workspaces.map((w) => {
                const unread = unreadOf(summary, w.id).unread;
                const line = attentionLine(props.attention[w.id]);
                return (
                  <Pressable
                    key={w.id}
                    accessibilityRole="button"
                    accessibilityLabel={`${w.name}${line ? `, ${line}` : ""}${unread > 0 ? `, ${unread} chưa đọc` : ""}`}
                    onPress={() => props.onSelectWorkspace(w.id)}
                    style={{
                      minHeight: 64,
                      flexDirection: "row",
                      alignItems: "center",
                      gap: theme.spacing[3],
                      paddingHorizontal: theme.spacing[4],
                      paddingVertical: theme.spacing[2],
                    }}
                  >
                    <WorkspaceTile id={w.id} name={w.name} size={36} />
                    <View style={{ flex: 1 }}>
                      <Text variant="subheading" numberOfLines={1}>
                        {w.name}
                      </Text>
                      {line ? (
                        <Text variant="metadata" tone="muted" numberOfLines={2}>
                          {line}
                        </Text>
                      ) : null}
                    </View>
                    <Badge count={unread} tone="accent" />
                  </Pressable>
                );
              })}
              <Pressable
                accessibilityRole="link"
                accessibilityLabel="Mở Hộp thư chung"
                onPress={props.onSharedInbox}
                style={{
                  minHeight: theme.sizes.touchTarget,
                  justifyContent: "center",
                  paddingHorizontal: theme.spacing[4],
                }}
              >
                <Text variant="subheading" tone="accent">
                  Mở Hộp thư chung
                </Text>
              </Pressable>
            </ScrollView>
          </>
        ) : (
          <>
            <View
              ref={props.titleRef}
              accessible
              accessibilityRole="header"
              style={{
                paddingHorizontal: theme.spacing[4],
                paddingBottom: theme.spacing[3],
              }}
            >
              <Text variant="page-title" numberOfLines={2}>
                {selected?.name ?? ""}
              </Text>
              <Text variant="body" tone="muted">
                {[
                  selected?.memberCount != null
                    ? `${selected.memberCount} thành viên`
                    : null,
                  roleLabel(props.role),
                ]
                  .filter(Boolean)
                  .join(" · ")}
              </Text>
            </View>
            <ScrollView style={{ flex: 1 }}>
              <PanelRow
                title="Trang chủ"
                selected={props.currentTab === "index"}
                onPress={props.onHome}
              />
              <PanelRow
                title="Hộp thư"
                {...(unreadOf(summary, activeId).unread > 0
                  ? { trailing: unreadOf(summary, activeId).unread }
                  : {})}
                onPress={props.onInbox}
              />
              <View
                style={{
                  paddingHorizontal: theme.spacing[4],
                  paddingTop: theme.spacing[4],
                  paddingBottom: theme.spacing[1],
                }}
              >
                <Text variant="label" tone="muted" accessibilityRole="header">
                  Space
                </Text>
              </View>
              {props.spaces.map((s) => (
                <PanelRow
                  key={s.id}
                  title={s.name}
                  onPress={() => props.onSpace(s.id)}
                />
              ))}
              <Pressable
                accessibilityRole="link"
                accessibilityLabel="Tất cả Space"
                onPress={() => props.onSpace(null)}
                style={{
                  minHeight: theme.sizes.touchTarget,
                  justifyContent: "center",
                  paddingHorizontal: theme.spacing[4],
                }}
              >
                <Text variant="subheading" tone="accent">
                  Tất cả Space
                </Text>
              </Pressable>
            </ScrollView>
          </>
        )}
        <View style={lineStyle} />
        <PanelRow title="Mời thành viên" onPress={props.onInvite} />
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={`Tài khoản, ${props.userName}`}
          onPress={props.onAccount}
          style={{
            minHeight: theme.sizes.touchTarget + 12,
            flexDirection: "row",
            alignItems: "center",
            gap: theme.spacing[3],
            paddingHorizontal: theme.spacing[4],
            marginBottom: 24,
          }}
        >
          <Avatar name={props.userName || "?"} size={32} />
          <Text variant="subheading">Tài khoản</Text>
        </Pressable>
      </View>
    </View>
  );
}
