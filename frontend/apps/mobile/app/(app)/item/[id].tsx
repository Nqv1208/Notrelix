import React from "react";
import { View } from "react-native";
import { useLocalSearchParams, useRouter } from "expo-router";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useTheme } from "@notrelix/ui-mobile";
import { ItemDetailScreen } from "@notrelix/work-management-mobile";

/** Item detail: a full-screen push (decision L-M4); the pickers are sheets inside it. */
export default function ItemRoute() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const theme = useTheme();
  return (
    <View
      style={{
        flex: 1,
        paddingTop: insets.top,
        backgroundColor: theme.colors.canvas,
      }}
    >
      <ItemDetailScreen
        itemId={id ?? ""}
        onBack={() => router.back()}
        onOpenItem={(itemId) =>
          router.push({ pathname: "/item/[id]", params: { id: itemId } })
        }
      />
    </View>
  );
}
