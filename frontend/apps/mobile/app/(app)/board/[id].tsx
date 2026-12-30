import React from "react";
import { Linking, View } from "react-native";
import * as Clipboard from "expo-clipboard";
import { useLocalSearchParams, useRouter } from "expo-router";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useTheme } from "@notrelix/ui-mobile";
import { BoardScreen, useWorkHost } from "@notrelix/work-management-mobile";
import { env } from "../../../src/config/env";
import {
  boardWebUrl,
  itemWebUrl,
  type BoardWebTarget,
} from "../../../src/navigation/board-links";

/** A board: List, Kanban lanes or Calendar. Rules open their phone screen; setup and sharing changes open the web app. */
export default function BoardRoute() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const theme = useTheme();
  const { workspaceId } = useWorkHost();
  const boardId = id ?? "";
  const web = (target: BoardWebTarget) =>
    boardWebUrl(env.appUrl, workspaceId, boardId, target);
  return (
    <View
      style={{
        flex: 1,
        paddingTop: insets.top,
        backgroundColor: theme.colors.canvas,
      }}
    >
      <BoardScreen
        boardId={boardId}
        onBack={() => router.back()}
        onOpenItem={(itemId) =>
          router.push({ pathname: "/item/[id]", params: { id: itemId } })
        }
        onCopyBoardLink={() => void Clipboard.setStringAsync(web("board"))}
        onCopyItemLink={(itemId) =>
          void Clipboard.setStringAsync(
            itemWebUrl(env.appUrl, workspaceId, boardId, itemId),
          )
        }
        onOpenOnWeb={(target) =>
          target === "automation"
            ? router.push({
                pathname: "/automation/[boardId]",
                params: { boardId },
              })
            : void Linking.openURL(web(target))
        }
        fabBottomOffset={insets.bottom}
      />
    </View>
  );
}
