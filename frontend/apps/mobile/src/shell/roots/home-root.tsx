import React from "react";
import { useRouter } from "expo-router";
import { HomeScreen } from "@notrelix/work-management-mobile";
import { TAB_BAR_HEIGHT, hrefForBoard, hrefForItem } from "../work-navigation";

export function HomeRoot(): React.ReactNode {
  const router = useRouter();
  return (
    <HomeScreen
      fabBottomOffset={TAB_BAR_HEIGHT}
      onOpenItem={(id) => router.push(hrefForItem(id))}
      onOpenMyWork={() => router.navigate("/my-work")}
      onOpenBoard={(id) => router.push(hrefForBoard(id))}
      onOpenSpaces={() => router.navigate("/space")}
    />
  );
}
