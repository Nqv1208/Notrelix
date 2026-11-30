import React, {
  useCallback,
  useEffect,
  useRef,
  useState,
  type ComponentRef,
} from "react";
import {
  AccessibilityInfo,
  Linking,
  Modal,
  Pressable,
  View,
  findNodeHandle,
} from "react-native";
import Animated, {
  useAnimatedStyle,
  useReducedMotion,
  useSharedValue,
  withTiming,
} from "react-native-reanimated";
import { GestureDetector, usePanGesture } from "react-native-gesture-handler";
import { usePathname, useRouter } from "expo-router";
import { useQueries } from "@tanstack/react-query";
import { useTheme } from "@notrelix/ui-mobile";
import { env } from "../config/env";
import { useDrawer } from "./drawer-context";
import { useShellPorts, useShellSession } from "./ports";
import { fetchAttention } from "./shell-api";
import {
  shellKeys,
  useInboxSummaryQuery,
  useMyRoleQuery,
  useSpacesQuery,
} from "./shell-queries";
import { shouldCloseOnSwipe } from "./swipe-rules";
import { tabForPath } from "./tabs-model";
import {
  DRAWER_WIDTH,
  WorkspaceDrawerView,
  type DrawerMode,
} from "./workspace-drawer-view";
import type { WorkspaceAttention } from "./workspace-model";
import { useWorkspaces } from "./workspace-store";

const OPEN_MS = 240;
const CLOSE_MS = 200;

/**
 * The workspace drawer: a modal over the app that slides in from the left. It is a modal so a screen
 * reader stays inside it, and it closes on the scrim, a left swipe, the system back action, or a choice.
 */
export function WorkspaceDrawer(): React.ReactNode {
  const theme = useTheme();
  const reduceMotion = useReducedMotion();
  const router = useRouter();
  const pathname = usePathname();
  const { isOpen, panel, closeDrawer } = useDrawer();
  const { api } = useShellPorts();
  const session = useShellSession();
  const { workspaces, active, switchTo } = useWorkspaces();
  const [mounted, setMounted] = useState(false);
  const [mode, setMode] = useState<DrawerMode>("workspace");
  const progress = useSharedValue(0);
  const titleRef = useRef<ComponentRef<typeof View>>(null);

  const summary = useInboxSummaryQuery(isOpen || mounted);
  const spaces = useSpacesQuery(mounted ? (active?.id ?? null) : null);
  const role = useMyRoleQuery(mounted ? (active?.id ?? null) : null);
  const attentionQueries = useQueries({
    queries: workspaces.map((w) => ({
      queryKey: shellKeys.attention(w.id),
      queryFn: () => fetchAttention(api, w.id, new Date()),
      enabled: mounted && mode === "all",
    })),
  });
  const attention: Record<string, WorkspaceAttention | undefined> = {};
  workspaces.forEach((w, i) => {
    attention[w.id] = attentionQueries[i]?.data;
  });

  useEffect(() => {
    if (isOpen) {
      setMounted(true);
      setMode(panel);
      progress.value = withTiming(1, { duration: reduceMotion ? 0 : OPEN_MS });
      const focus = setTimeout(() => {
        const node = titleRef.current ? findNodeHandle(titleRef.current) : null;
        if (node) AccessibilityInfo.setAccessibilityFocus(node);
      }, OPEN_MS + 60);
      return () => clearTimeout(focus);
    }
    progress.value = withTiming(0, { duration: reduceMotion ? 0 : CLOSE_MS });
    const unmount = setTimeout(
      () => setMounted(false),
      reduceMotion ? 0 : CLOSE_MS,
    );
    return () => clearTimeout(unmount);
  }, [isOpen, panel, progress, reduceMotion]);

  const panelStyle = useAnimatedStyle(() => ({
    transform: [{ translateX: (progress.value - 1) * DRAWER_WIDTH }],
  }));
  const scrimStyle = useAnimatedStyle(() => ({ opacity: progress.value }));

  const closeSwipe = usePanGesture({
    runOnJS: true,
    activeOffsetX: [-12, 12],
    onDeactivate: (e) => {
      if (shouldCloseOnSwipe(e.translationX, e.velocityX)) closeDrawer();
    },
  });

  const go = useCallback(
    (href: Parameters<typeof router.navigate>[0]) => {
      closeDrawer();
      router.navigate(href);
    },
    [closeDrawer, router],
  );

  const openWeb = useCallback(
    (path: string) => {
      closeDrawer();
      void Linking.openURL(`${env.appUrl}${path}`);
    },
    [closeDrawer],
  );

  if (!mounted) return null;
  return (
    <Modal
      transparent
      visible
      animationType="none"
      onRequestClose={closeDrawer}
      statusBarTranslucent
    >
      <View style={{ flex: 1 }}>
        <Animated.View
          pointerEvents="none"
          style={[
            {
              position: "absolute",
              top: 0,
              right: 0,
              bottom: 0,
              left: 0,
              backgroundColor: theme.colors.scrim,
            },
            scrimStyle,
          ]}
        />
        <Pressable
          accessibilityRole="button"
          accessibilityLabel="Đóng danh sách workspace"
          onPress={closeDrawer}
          style={{ position: "absolute", top: 0, right: 0, bottom: 0, left: 0 }}
        />
        <GestureDetector gesture={closeSwipe}>
          <Animated.View style={[{ width: DRAWER_WIDTH, flex: 1 }, panelStyle]}>
            <WorkspaceDrawerView
              workspaces={workspaces}
              activeId={active?.id ?? null}
              mode={mode}
              summary={summary.data}
              attention={attention}
              spaces={spaces.data ?? []}
              role={role.data ?? null}
              userName={session.user?.name ?? ""}
              currentTab={tabForPath(pathname)}
              titleRef={titleRef}
              onSelectAll={() => setMode("all")}
              onSelectWorkspace={(id) => {
                setMode("workspace");
                if (id !== active?.id) go(switchTo(id));
              }}
              onAddWorkspace={() => openWeb("/")}
              onHome={() => go("/home")}
              onInbox={() => go("/inbox")}
              onSpace={(spaceId) =>
                go(
                  spaceId
                    ? { pathname: "/space", params: { spaceId } }
                    : "/space",
                )
              }
              onInvite={() => openWeb("/")}
              onAccount={() => go("/account")}
              onSharedInbox={() => go("/inbox")}
            />
          </Animated.View>
        </GestureDetector>
      </View>
    </Modal>
  );
}
