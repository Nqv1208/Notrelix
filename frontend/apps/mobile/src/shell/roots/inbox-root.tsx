import React from "react";
import { useRouter } from "expo-router";
import { InboxScreen, type InboxOpenTarget } from "../../inbox";
import { useDrawer } from "../drawer-context";
import { destinationForInboxTarget } from "../work-navigation";

/** "Hộp thư": the shell header comes from the tab stack; a row opens its item, board, doc or chat. */
export function InboxRoot(): React.ReactNode {
  const router = useRouter();
  const { openDrawer } = useDrawer();
  const open = (target: InboxOpenTarget) => {
    const to = destinationForInboxTarget(target);
    if (to) router.push(to.href);
  };
  return (
    <InboxScreen
      onOpenTarget={open}
      onOpenOtherWorkspaces={() => openDrawer()}
    />
  );
}
