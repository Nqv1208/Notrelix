import React from "react";
import { useRouter } from "expo-router";
import { ChatListScreen } from "../../../src/chat";

/** Chat list: a channel or a conversation opens its own screen, pushed over the tabs. */
export default function ChatRoute() {
  const router = useRouter();
  return (
    <ChatListScreen
      onOpen={(row) =>
        router.push({
          pathname: "/chat/[spaceId]",
          params: {
            spaceId: row.id,
            kind: row.kind === "channel" ? "channel" : "conversation",
          },
        })
      }
    />
  );
}
