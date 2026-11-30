import React, { useMemo, type ReactNode } from "react";
import { useMobileRuntime } from "@notrelix/runtime-mobile";
import { ChatHostProvider, type ChatViewer } from "../chat";
import { copyText, pickFiles } from "../chat/platform";
import { useShellPorts } from "./ports";
import { useMembersQuery } from "./shell-queries";

/** Chat for the open workspace, mounted once under the shell so the unread counters stay live on every tab. */
export function ChatMount({
  workspaceId,
  viewer,
  children,
}: {
  readonly workspaceId: string;
  readonly viewer: ChatViewer;
  readonly children: ReactNode;
}): React.ReactNode {
  const { client } = useShellPorts();
  const { realtime } = useMobileRuntime();
  const members = useMembersQuery(workspaceId);
  const people = useMemo(() => members.data ?? [], [members.data]);
  return (
    <ChatHostProvider
      client={client}
      workspaceId={workspaceId}
      viewer={viewer}
      people={people}
      realtime={realtime}
      copyText={copyText}
      pickFiles={pickFiles}
    >
      {children}
    </ChatHostProvider>
  );
}
