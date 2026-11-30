import React, { useEffect, useMemo } from "react";
import { View } from "react-native";
import { useLocalSearchParams } from "expo-router";
import { QueryClientProvider } from "@tanstack/react-query";
import { AccountScopeProvider, createQueryClient } from "@notrelix/query";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useThemeControls, type ThemePreference } from "@notrelix/ui-mobile";
import { WorkHostProvider } from "@notrelix/work-management-mobile";
import { InboxScreen } from "../inbox";
import {
  FAKE_ACCOUNT,
  FAKE_NOW,
  FAKE_VIEWER,
  FAKE_WORKSPACE,
  createFakeInbox,
  initialEntries,
} from "../inbox/fixtures/fake-inbox";

type PreviewParams = {
  state?: string;
  theme?: string;
  filter?: string;
  sheet?: string;
};

/**
 * `/dev/inbox?state=data|empty|error|loading&filter=unread|mentions&theme=dem&sheet=snooze`
 * renders the Inbox on fixture data (no backend) for screenshots.
 */
export function InboxPreview() {
  const params = useLocalSearchParams<PreviewParams>();
  const insets = useSafeAreaInsets();
  const { setPreference } = useThemeControls();
  const state = params.state ?? "data";

  useEffect(() => {
    if (params.theme) setPreference(params.theme as ThemePreference);
  }, [params.theme, setPreference]);

  const { fake, queryClient } = useMemo(() => {
    const inbox = createFakeInbox(
      state === "empty"
        ? initialEntries().map((entry) => ({ ...entry, unread: false }))
        : undefined,
    );
    if (state === "error") inbox.readsFail("server");
    if (state === "loading") inbox.holdReads();
    if (state === "data") inbox.otherUnread = 3;
    return { fake: inbox, queryClient: createQueryClient() };
  }, [state]);

  return (
    <QueryClientProvider client={queryClient}>
      <AccountScopeProvider accountId={FAKE_ACCOUNT}>
        <WorkHostProvider
          client={fake.client}
          workspaceId={FAKE_WORKSPACE}
          viewer={FAKE_VIEWER}
          now={() => FAKE_NOW}
        >
          <View style={{ flex: 1, paddingTop: insets.top }}>
            <InboxScreen
              onOpenTarget={() => {}}
              onOpenOtherWorkspaces={() => {}}
              initialFilter={
                params.filter === "unread" || params.filter === "mentions"
                  ? params.filter
                  : state === "empty"
                    ? "unread"
                    : "all"
              }
              initialSnoozeId={params.sheet === "snooze" ? "n-2" : undefined}
            />
          </View>
        </WorkHostProvider>
      </AccountScopeProvider>
    </QueryClientProvider>
  );
}
