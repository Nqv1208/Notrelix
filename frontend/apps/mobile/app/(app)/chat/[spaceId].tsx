import React from "react";
import { useLocalSearchParams, useRouter } from "expo-router";
import { ConversationScreen } from "../../../src/chat";

/** One channel or conversation. `kind` says which when the list opened it. */
export default function ConversationRoute() {
  const { spaceId, kind } = useLocalSearchParams<{
    spaceId: string;
    kind?: string;
  }>();
  const router = useRouter();
  return (
    <ConversationScreen
      spaceId={spaceId ?? ""}
      kind={kind === "channel" || kind === "conversation" ? kind : undefined}
      onBack={() => router.back()}
      onOpenThread={(rootId) =>
        router.push({ pathname: "/chat/thread/[rootId]", params: { rootId } })
      }
    />
  );
}
