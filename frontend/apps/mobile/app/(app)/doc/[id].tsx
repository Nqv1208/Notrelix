import React, { useCallback } from "react";
import { Linking } from "react-native";
import { Stack, useLocalSearchParams, useRouter } from "expo-router";
import { useMobileRuntime } from "@notrelix/runtime-mobile";
import { DocReaderScreen, DocsHostProvider } from "@notrelix/docs-mobile";
import { useSpaceTree, useWorkHost } from "@notrelix/work-management-mobile";

/** A page opened full screen (read-only); its own header, the page tree opens other pages in place. */
export default function DocRoute() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const router = useRouter();
  const { client, workspaceId } = useWorkHost();
  const { env } = useMobileRuntime();
  const spaces = useSpaceTree();
  const resolveSpaceName = useCallback(
    (spaceId: string | null) =>
      spaceId
        ? spaces.data?.find((space) => space.id === spaceId)?.name
        : undefined,
    [spaces.data],
  );
  return (
    <DocsHostProvider client={client} workspaceId={workspaceId}>
      <Stack.Screen options={{ headerShown: false }} />
      <DocReaderScreen
        pageId={id ?? ""}
        onBack={() => router.back()}
        onOpenPage={(pageId) =>
          router.push({ pathname: "/doc/[id]", params: { id: pageId } })
        }
        onOpenLink={(url) => void Linking.openURL(url)}
        onOpenOnWeb={
          env.appUrl
            ? (pageId) =>
                void Linking.openURL(
                  `${env.appUrl}/workspaces/${encodeURIComponent(workspaceId)}/docs/${encodeURIComponent(pageId)}`,
                )
            : undefined
        }
        resolveSpaceName={resolveSpaceName}
      />
    </DocsHostProvider>
  );
}
