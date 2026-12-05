import React from "react";
import { View } from "react-native";
import { GestureDetector, usePanGesture } from "react-native-gesture-handler";
import { useDrawer } from "./drawer-context";
import { shouldOpenOnSwipe } from "./swipe-rules";

/** A thin strip on the left edge of a tab root; the swipe opens the workspace drawer. */
export function EdgeSwipe(): React.ReactNode {
  const { openDrawer } = useDrawer();
  const open = usePanGesture({
    runOnJS: true,
    activeOffsetX: 10,
    failOffsetY: [-20, 20],
    onDeactivate: (e) => {
      if (shouldOpenOnSwipe(e.translationX, e.velocityX)) openDrawer();
    },
  });
  return (
    <GestureDetector gesture={open}>
      <View
        accessible={false}
        importantForAccessibility="no"
        style={{ position: "absolute", top: 0, bottom: 0, left: 0, width: 20 }}
      />
    </GestureDetector>
  );
}
