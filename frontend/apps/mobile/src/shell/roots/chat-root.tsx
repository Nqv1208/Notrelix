import React from "react";
import { useRouter } from "expo-router";
import { ChatListScreen } from "../../chat";
import { hrefForChat } from "../work-navigation";

/** The Chat tab: the list under the shell header; a channel or conversation opens over the tabs. */
export function ChatRoot(): React.ReactNode {
  const router = useRouter();
  return (
    <ChatListScreen
      onOpen={(row) =>
        router.push(
          hrefForChat(
            row.id,
            row.kind === "channel" ? "channel" : "conversation",
          ),
        )
      }
    />
  );
}
