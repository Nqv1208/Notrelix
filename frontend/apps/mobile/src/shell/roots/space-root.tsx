import React from "react";
import { useRouter } from "expo-router";
import { SpacesScreen } from "@notrelix/work-management-mobile";
import { hrefForBoard } from "../work-navigation";

export function SpaceRoot(): React.ReactNode {
  const router = useRouter();
  return <SpacesScreen onOpenBoard={(id) => router.push(hrefForBoard(id))} />;
}
