import React, { useEffect, useMemo } from "react";
import { ActivityIndicator, View } from "react-native";
import { Redirect, Stack, usePathname } from "expo-router";
import { WorkHostProvider } from "@notrelix/work-management-mobile";
import { EmptyState, ErrorState, Text, useTheme } from "@notrelix/ui-mobile";
import { ChatMount } from "./chat-mount";
import { DrawerProvider } from "./drawer-context";
import { EdgeSwipe } from "./edge-swipe";
import { OfflineBanner, useOfflineSince } from "./offline-banner";
import {
  ShellPortsProvider,
  useRuntimeShellPorts,
  useShellPorts,
  useShellSession,
} from "./ports";
import type { PreferencesStore } from "./preferences-storage";
import { useInboxRealtime } from "../inbox";
import { LoadingScreen } from "../session/loading-screen";
import { routeForSession } from "../session/session-gate";
import { isTabRoot, tabForPath } from "./tabs-model";
import { WorkspaceDrawer } from "./workspace-drawer";
import { WorkspaceProvider, useWorkspaces } from "./workspace-store";

function Centered({ children }: { children: React.ReactNode }) {
  const theme = useTheme();
  return (
    <View
      style={{
        flex: 1,
        alignItems: "center",
        justifyContent: "center",
        gap: theme.spacing[3],
        backgroundColor: theme.colors.canvas,
      }}
    >
      {children}
    </View>
  );
}

function Loading({ label }: { label: string }) {
  const theme = useTheme();
  return (
    <Centered>
      <ActivityIndicator color={theme.colors.accent} />
      <Text variant="body" tone="muted" accessibilityLiveRegion="polite">
        {label}
      </Text>
    </Centered>
  );
}

/** Keeps the Inbox reads fresh while a workspace is open. */
function InboxLive(): null {
  useInboxRealtime();
  return null;
}

/** Inside the signed-in app: the workspace list decides what the person sees, and the drawer and edge swipe sit over the stack. */
function ShellContent(): React.ReactNode {
  const { session, client } = useShellPorts();
  const user = useShellSession().user;
  const viewer = useMemo(
    () => ({ id: user?.id ?? "", name: user?.name ?? "" }),
    [user?.id, user?.name],
  );
  const { status, active, refetch } = useWorkspaces();
  const pathname = usePathname();
  const { rememberTab } = useWorkspaces();
  const offlineSince = useOfflineSince();

  useEffect(() => {
    const tab = tabForPath(pathname);
    if (tab) rememberTab(tab);
  }, [pathname, rememberTab]);

  if (status === "loading") return <Loading label="Đang tải workspace" />;
  if (status === "error") {
    return (
      <ErrorState
        title="Không tải được workspace"
        description="Kiểm tra kết nối rồi thử lại."
        onRetry={refetch}
      />
    );
  }
  if (!active) {
    return (
      <EmptyState
        title="Bạn chưa thuộc workspace nào"
        description="Nhờ quản trị viên mời bạn, hoặc tạo workspace trên web."
        action={{ label: "Đăng xuất", onPress: () => void session.signOut() }}
      />
    );
  }
  return (
    <View style={{ flex: 1 }}>
      <OfflineBanner since={offlineSince} />
      <WorkHostProvider client={client} workspaceId={active.id} viewer={viewer}>
        <ChatMount workspaceId={active.id} viewer={viewer}>
          <View style={{ flex: 1 }}>
            <InboxLive />
            <Stack screenOptions={{ headerShown: false }} />
            {isTabRoot(pathname) ? <EdgeSwipe /> : null}
          </View>
        </ChatMount>
      </WorkHostProvider>
      <WorkspaceDrawer />
    </View>
  );
}

/**
 * Everything behind the sign-in. The session decides: restoring shows a loader, signed out goes to sign-in,
 * signed in opens the shell with its workspace state, drawer and offline banner.
 */
export function ShellFrame({
  preferences,
}: {
  preferences: PreferencesStore;
}): React.ReactNode {
  return (
    <ShellPortsProvider ports={useRuntimeShellPorts()}>
      <Gate preferences={preferences} />
    </ShellPortsProvider>
  );
}

export function Gate({
  preferences,
}: {
  preferences: PreferencesStore;
}): React.ReactNode {
  const route = routeForSession(useShellSession());
  if (route === "bootstrap") return <LoadingScreen label="Đang mở Notrelix" />;
  if (route === "auth") return <Redirect href="/sign-in" />;
  return (
    <WorkspaceProvider preferences={preferences}>
      <DrawerProvider>
        <ShellContent />
      </DrawerProvider>
    </WorkspaceProvider>
  );
}
