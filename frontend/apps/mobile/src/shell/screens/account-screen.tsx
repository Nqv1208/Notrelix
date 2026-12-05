import React from "react";
import { View } from "react-native";
import Constants from "expo-constants";
import { Avatar, Icon, Text, useTheme } from "@notrelix/ui-mobile";
import { THEME_SPECS, type ThemePreference } from "@notrelix/ui-mobile";
import { roleLabel, type ShellWorkspace } from "../workspace-model";
import { ShellIcon } from "../shell-icon";
import { WorkspaceTile } from "../workspace-tile";
import { SettingsGroup, SettingsPage, SettingsRow } from "./settings-ui";

export function themeSummary(preference: ThemePreference): string {
  return preference === "system"
    ? "Theo hệ thống"
    : THEME_SPECS[preference].name;
}

export interface AccountViewProps {
  readonly userName: string;
  readonly email: string;
  readonly workspace: ShellWorkspace | null;
  readonly role: string | null;
  readonly themeValue: string;
  readonly onClose: () => void;
  readonly onSwitchWorkspace: () => void;
  readonly onAppearance: () => void;
  readonly onNotifications: () => void;
  readonly onSecurity: () => void;
  readonly onSessions: () => void;
  readonly onSignOut: () => void;
}

/** Account (Account board): who is signed in, the workspace, the settings that exist, and sign-out. */
export function AccountView(props: AccountViewProps): React.ReactNode {
  const theme = useTheme();
  const version = Constants.expoConfig?.version ?? "";
  const role = roleLabel(props.role);
  return (
    <SettingsPage title="Tài khoản" done={props.onClose}>
      <View
        accessible
        accessibilityLabel={`${props.userName}, ${props.email}${role ? `, ${role}` : ""}`}
        style={{
          flexDirection: "row",
          alignItems: "center",
          gap: theme.spacing[4],
          padding: theme.spacing[4],
          borderRadius: theme.radius.xl,
          backgroundColor: theme.colors.panel,
        }}
      >
        <Avatar name={props.userName || "?"} size={56} />
        <View style={{ flex: 1, gap: 2 }}>
          <Text variant="section-heading" numberOfLines={1}>
            {props.userName}
          </Text>
          <Text variant="body" tone="muted" numberOfLines={1}>
            {props.email}
          </Text>
          {role ? (
            <View
              style={{
                alignSelf: "flex-start",
                marginTop: theme.spacing[1],
                paddingHorizontal: theme.spacing[2],
                paddingVertical: 2,
                borderRadius: theme.radius.md,
                backgroundColor: theme.colors.accentSoft,
              }}
            >
              <Text variant="metadata" tone="accent">
                {role}
              </Text>
            </View>
          ) : null}
        </View>
      </View>

      {props.workspace ? (
        <SettingsGroup title="Workspace">
          <View
            accessible
            accessibilityLabel={`${props.workspace.name}, đang dùng`}
            style={{
              minHeight: 72,
              flexDirection: "row",
              alignItems: "center",
              gap: theme.spacing[3],
              paddingHorizontal: theme.spacing[4],
            }}
          >
            <WorkspaceTile
              id={props.workspace.id}
              name={props.workspace.name}
              size={40}
            />
            <View style={{ flex: 1 }}>
              <Text variant="subheading" numberOfLines={1}>
                {props.workspace.name}
              </Text>
              {props.workspace.memberCount != null ? (
                <Text variant="metadata" tone="muted">
                  {props.workspace.memberCount} thành viên
                </Text>
              ) : null}
            </View>
            <Icon name="Check" size={20} tone="accent" />
          </View>
          <SettingsRow
            title="Chuyển workspace"
            leading={<ShellIcon name="ArrowLeftRight" />}
            onPress={props.onSwitchWorkspace}
          />
        </SettingsGroup>
      ) : null}

      <SettingsGroup title="Cài đặt">
        <SettingsRow
          title="Giao diện"
          value={props.themeValue}
          leading={<ShellIcon name="Palette" />}
          onPress={props.onAppearance}
        />
        <SettingsRow
          title="Thông báo"
          leading={<Icon name="Bell" size={20} tone="muted" />}
          onPress={props.onNotifications}
        />
        <SettingsRow
          title="Bảo mật và đăng nhập"
          leading={<Icon name="Shield" size={20} tone="muted" />}
          onPress={props.onSecurity}
        />
        <SettingsRow
          title="Thiết bị đã đăng nhập"
          leading={<ShellIcon name="Smartphone" />}
          onPress={props.onSessions}
        />
      </SettingsGroup>

      <SettingsGroup>
        <SettingsRow
          title="Đăng xuất"
          tone="danger"
          centered
          onPress={props.onSignOut}
        />
      </SettingsGroup>

      {version ? (
        <Text variant="metadata" tone="meta" style={{ textAlign: "center" }}>
          Notrelix {version}
        </Text>
      ) : null}
    </SettingsPage>
  );
}
