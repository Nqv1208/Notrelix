import React from "react";
import { Linking } from "react-native";
import { useRouter } from "expo-router";
import { useWorkHost } from "@notrelix/work-management-mobile";
import { InboxScreen, type InboxOpenTarget } from "../../inbox";
import { env } from "../../config/env";
import { useDrawer } from "../drawer-context";
import { destinationForInboxTarget } from "../work-navigation";

/** "Hộp thư": the shell header comes from the tab stack; a row opens its item, board, doc or chat. */
export function InboxRoot(): React.ReactNode {
  const router = useRouter();
  const { openDrawer } = useDrawer();
  const { workspaceId } = useWorkHost();
  const open = (target: InboxOpenTarget) => {
    const to = destinationForInboxTarget(target, env.appUrl, workspaceId);
    if (to?.kind === "route") router.push(to.href);
    else if (to?.kind === "web") void Linking.openURL(to.url);
  };
  return (
    <InboxScreen
      onOpenTarget={open}
      onOpenOtherWorkspaces={() => openDrawer()}
    />
  );
}
