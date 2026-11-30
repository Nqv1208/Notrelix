import React from "react";
import { useRouter } from "expo-router";
import { MyWorkScreen } from "@notrelix/work-management-mobile";
import { TAB_BAR_HEIGHT, hrefForItem } from "../work-navigation";

export function MyWorkRoot(): React.ReactNode {
  const router = useRouter();
  return (
    <MyWorkScreen
      fabBottomOffset={TAB_BAR_HEIGHT}
      onOpenItem={(id) => router.push(hrefForItem(id))}
    />
  );
}
