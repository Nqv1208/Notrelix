import React, { useState } from "react";
import { useRouter } from "expo-router";
import { useThemeControls } from "@notrelix/ui-mobile";
import {
  effectivePreference,
  type PreferencesStore,
} from "../preferences-storage";
import { useShellPorts, useShellSession } from "../ports";
import { useMyRoleQuery } from "../shell-queries";
import { useDrawer } from "../drawer-context";
import { useWorkspaces } from "../workspace-store";
import { AccountView, themeSummary } from "./account-screen";
import {
  AppearanceView,
  reduceAppearance,
  type AppearanceChange,
} from "./appearance-screen";
import { NotificationsSettingsView } from "./notifications-screen";

export function AccountRoute({
  preferences,
}: {
  preferences: PreferencesStore;
}): React.ReactNode {
  const router = useRouter();
  const { session } = useShellPorts();
  const user = useShellSession().user;
  const { active } = useWorkspaces();
  const role = useMyRoleQuery(active?.id ?? null);
  const { openDrawer } = useDrawer();
  const prefs = preferences.read();
  return (
    <AccountView
      userName={user?.name ?? ""}
      email={user?.email ?? ""}
      workspace={active}
      role={role.data ?? null}
      themeValue={themeSummary(effectivePreference(prefs))}
      onClose={() => router.back()}
      onSwitchWorkspace={() => openDrawer()}
      onAppearance={() => router.push("/account/appearance")}
      onNotifications={() => router.push("/account/notifications")}
      onSignOut={() => void session.signOut()}
    />
  );
}

export function AppearanceRoute({
  preferences,
}: {
  preferences: PreferencesStore;
}): React.ReactNode {
  const router = useRouter();
  const { setPreference } = useThemeControls();
  const [state, setState] = useState(() => {
    const { theme, useCompanyDefault } = preferences.read();
    return { theme, useCompanyDefault };
  });
  const change = (next: AppearanceChange) => {
    const updated = reduceAppearance(state, next);
    setState(updated);
    preferences.write(updated);
    setPreference(effectivePreference(updated));
  };
  return (
    <AppearanceView
      state={state}
      onChange={change}
      onBack={() => router.back()}
    />
  );
}

export function NotificationsSettingsRoute(): React.ReactNode {
  const router = useRouter();
  return <NotificationsSettingsView onBack={() => router.back()} />;
}
