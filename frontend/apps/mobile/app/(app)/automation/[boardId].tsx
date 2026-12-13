import React from "react";
import { Linking, View } from "react-native";
import { useLocalSearchParams, useRouter } from "expo-router";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useTheme } from "@notrelix/ui-mobile";
import {
  AutomationScreen,
  useWorkHost,
} from "@notrelix/work-management-mobile";
import { env } from "../../../src/config/env";
import { boardWebUrl } from "../../../src/navigation/board-links";

/** The rules of a board and their run log: read, switch on and off. Editing a rule opens the web app. */
export default function BoardAutomationRoute() {
  const { boardId } = useLocalSearchParams<{ boardId: string }>();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const theme = useTheme();
  const { workspaceId } = useWorkHost();
  const id = boardId ?? "";
  return (
    <View
      style={{
        flex: 1,
        paddingTop: insets.top,
        backgroundColor: theme.colors.canvas,
      }}
    >
      <AutomationScreen
        boardId={id}
        onBack={() => router.back()}
        onOpenOnWeb={() =>
          void Linking.openURL(
            boardWebUrl(env.appUrl, workspaceId, id, "automation"),
          )
        }
      />
    </View>
  );
}
