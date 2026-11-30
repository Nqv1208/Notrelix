import React, { useEffect, useMemo, useState } from "react";
import { View } from "react-native";
import { useLocalSearchParams, useRouter } from "expo-router";
import { QueryClientProvider } from "@tanstack/react-query";
import { createQueryClient } from "@notrelix/query";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useThemeControls, type ThemePreference } from "@notrelix/ui-mobile";
import {
  BoardScreen,
  HomeScreen,
  ItemDetailScreen,
  MyWorkScreen,
  SpacesScreen,
  WorkHostProvider,
} from "@notrelix/work-management-mobile";
import {
  FAKE_NOW,
  FAKE_VIEWER,
  FAKE_WORKSPACE,
  createFakeWork,
} from "@notrelix/work-management-mobile/fixtures";

type PreviewParams = {
  screen?: string;
  theme?: string;
  sheet?: string;
  view?: string;
};

/**
 * `/dev/work?screen=home|my-work|spaces|board|item|item-loading|item-offline|item-forbidden&theme=dem&sheet=status`
 * (`screen=board&view=list|kanban|calendar&sheet=options|share|members|quick-add`)
 * renders a work screen on fixture data (no backend) for screenshots.
 */
export function WorkPreview() {
  const params = useLocalSearchParams<PreviewParams>();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const { setPreference } = useThemeControls();
  const screen = params.screen ?? "home";
  const [ready, setReady] = useState(false);

  useEffect(() => {
    if (params.theme) setPreference(params.theme as ThemePreference);
  }, [params.theme, setPreference]);

  const { fake, queryClient } = useMemo(() => {
    const work = createFakeWork();
    if (screen === "item-forbidden") work.itemReadFails("forbidden");
    if (screen === "item-loading") work.holdReads();
    return {
      fake: work,
      queryClient: createQueryClient(),
    };
  }, [screen]);

  useEffect(() => {
    if (screen !== "item-offline") return setReady(true);
    // Read once, then lose the connection: the item stays with the offline banner.
    const timer = setTimeout(() => {
      fake.itemReadFails("network");
      void queryClient.invalidateQueries();
      setReady(true);
    }, 1500);
    return () => clearTimeout(timer);
  }, [fake, queryClient, screen]);

  if (!ready && screen === "item-offline") return null;
  const sheet = params.sheet as "status" | "assignee" | "due" | undefined;
  const noop = () => {};
  return (
    <QueryClientProvider client={queryClient}>
      <WorkHostProvider
        client={fake.client}
        services={fake.services}
        workspaceId={FAKE_WORKSPACE}
        viewer={FAKE_VIEWER}
        now={() => FAKE_NOW}
      >
        <View style={{ flex: 1, paddingTop: insets.top }}>
          {screen === "home" ? (
            <HomeScreen
              onOpenItem={noop}
              onOpenMyWork={() => router.setParams({ screen: "my-work" })}
              onOpenBoard={() => router.setParams({ screen: "board" })}
              onOpenSpaces={() => router.setParams({ screen: "spaces" })}
            />
          ) : screen === "my-work" ? (
            <MyWorkScreen
              onOpenItem={() => router.setParams({ screen: "item" })}
              initialQuickAdd={params.sheet === "quick-add"}
            />
          ) : screen === "spaces" ? (
            <SpacesScreen
              onOpenBoard={() => router.setParams({ screen: "board" })}
            />
          ) : screen === "board" ? (
            <BoardScreen
              boardId="b-erp"
              onBack={() => router.setParams({ screen: "spaces" })}
              onOpenItem={() => router.setParams({ screen: "item" })}
              onOpenOnWeb={noop}
              onCopyBoardLink={noop}
              onCopyItemLink={noop}
              initialView={
                (params.view as "list" | "kanban" | "calendar" | undefined) ??
                "list"
              }
              initialSheet={
                params.sheet as
                  "options" | "share" | "members" | "quick-add" | undefined
              }
            />
          ) : (
            <ItemDetailScreen
              itemId="it-142"
              onBack={() => router.setParams({ screen: "my-work" })}
              onOpenItem={noop}
              initialSheet={sheet}
            />
          )}
        </View>
      </WorkHostProvider>
    </QueryClientProvider>
  );
}
