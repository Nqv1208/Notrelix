import React from "react";
import { useLocalSearchParams, useRouter } from "expo-router";
import { ItemDetailScreen } from "@notrelix/work-management-mobile";

/** Item detail: a full-screen push (decision L-M4); the pickers are sheets inside it. */
export default function ItemRoute() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const router = useRouter();
  return (
    <ItemDetailScreen
      itemId={id ?? ""}
      onBack={() => router.back()}
      onOpenItem={(itemId) =>
        router.push({ pathname: "/item/[id]", params: { id: itemId } })
      }
    />
  );
}
