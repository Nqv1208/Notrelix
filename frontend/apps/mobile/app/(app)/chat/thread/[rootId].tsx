import React from "react";
import { useLocalSearchParams, useRouter } from "expo-router";
import { ThreadScreen } from "../../../../src/chat";

/** A thread: the parent message and its replies. */
export default function ThreadRoute() {
  const { rootId } = useLocalSearchParams<{ rootId: string }>();
  const router = useRouter();
  return <ThreadScreen rootId={rootId ?? ""} onBack={() => router.back()} />;
}
