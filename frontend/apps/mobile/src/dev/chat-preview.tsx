import React, { useEffect, useMemo, useState } from "react";
import { QueryClientProvider } from "@tanstack/react-query";
import { useLocalSearchParams } from "expo-router";
import { createQueryClient } from "@notrelix/query";
import { useThemeControls, type ThemePreference } from "@notrelix/ui-mobile";
import {
  ChatHostProvider,
  ChatListScreen,
  ConversationScreen,
  ThreadScreen,
} from "../chat";
import {
  FAKE_NOW,
  FAKE_VIEWER,
  FAKE_WORKSPACE,
  PEOPLE,
  SPACE,
  createFakeChat,
} from "../chat/fixtures/fake-chat";

type PreviewParams = { screen?: string; theme?: string };

/**
 * `/dev/chat?screen=list|channel|thread|loading&theme=dem` renders a Chat screen
 * on fixture data (no backend) for screenshots.
 */
export function ChatPreview() {
  const params = useLocalSearchParams<PreviewParams>();
  const { setPreference } = useThemeControls();
  const screen = params.screen ?? "list";
  const [open, setOpen] = useState<string | null>(null);
  useEffect(() => {
    if (params.theme) setPreference(params.theme as ThemePreference);
  }, [params.theme, setPreference]);
  const { fake, queryClient } = useMemo(() => {
    const chat = createFakeChat();
    if (screen === "loading") chat.hold();
    return { fake: chat, queryClient: createQueryClient() };
  }, [screen]);
  return (
    <QueryClientProvider client={queryClient}>
      <ChatHostProvider
        client={{ api: fake.api, endpoints: fake.endpoints }}
        workspaceId={FAKE_WORKSPACE}
        viewer={FAKE_VIEWER}
        people={PEOPLE}
        now={() => FAKE_NOW}
      >
        {screen === "thread" || open === "thread" ? (
          <ThreadScreen rootId="m2" onBack={() => setOpen(null)} />
        ) : screen === "channel" ||
          screen === "loading" ||
          open === "channel" ? (
          <ConversationScreen
            spaceId={SPACE}
            kind="channel"
            onBack={() => setOpen(null)}
            onOpenThread={() => setOpen("thread")}
          />
        ) : (
          <ChatListScreen onOpen={() => setOpen("channel")} />
        )}
      </ChatHostProvider>
    </QueryClientProvider>
  );
}
