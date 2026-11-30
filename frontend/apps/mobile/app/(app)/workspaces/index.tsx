import { Redirect, useRouter } from "expo-router";
import { View } from "react-native";
import { useQuery } from "@tanstack/react-query";
import { useMobileRuntime } from "@notrelix/runtime-mobile";
import {
  EmptyState,
  ErrorState,
  PressableScale,
  Text,
  useTheme,
} from "@notrelix/ui-mobile";
import { SIGN_IN_COPY as copy } from "../../../src/auth/sign-in-copy";
import { fetchWorkspaces } from "../../../src/auth/workspaces-api";
import { WorkspaceList } from "../../../src/auth/workspace-list";
import { LoadingScreen } from "../../../src/session/loading-screen";

/** Where a restored session lands: the one workspace opens at once, several ask which. */
export default function WorkspacesRoute() {
  const router = useRouter();
  const theme = useTheme();
  const runtime = useMobileRuntime();
  const workspaces = useQuery({
    queryKey: ["mobile", "workspaces"],
    queryFn: () => fetchWorkspaces(runtime.client),
  });

  if (workspaces.isPending) return <LoadingScreen label="Đang mở Notrelix" />;
  if (workspaces.isError)
    return (
      <ErrorState
        title="Không tải được workspace"
        description={copy.errors.network}
        onRetry={() => void workspaces.refetch()}
      />
    );
  const rows = workspaces.data;
  if (rows.length === 1)
    return <Redirect href={`/workspaces/${rows[0]!.id}`} />;
  if (rows.length === 0)
    return (
      <EmptyState
        title="Bạn chưa thuộc workspace nào"
        description="Nhờ quản trị viên mời bạn, hoặc tạo workspace trên web."
      />
    );

  return (
    <View
      style={{
        flex: 1,
        backgroundColor: theme.colors.panel,
        padding: theme.spacing[6],
        paddingTop: theme.spacing[12],
      }}
    >
      <Text variant="display" style={{ marginBottom: theme.spacing[6] }}>
        {copy.titles.workspaces}
      </Text>
      <WorkspaceList
        workspaces={rows}
        onPick={(w) => router.replace(`/workspaces/${w.id}`)}
      />
      <View style={{ alignItems: "center", marginTop: theme.spacing[4] }}>
        <PressableScale
          accessibilityRole="button"
          accessibilityLabel={copy.anotherAccount}
          scaleTo={0.96}
          onPress={() => void runtime.session.signOut()}
          style={{
            minHeight: theme.sizes.touchTarget,
            justifyContent: "center",
            paddingHorizontal: theme.spacing[3],
          }}
        >
          <Text variant="label" tone="accent">
            {copy.anotherAccount}
          </Text>
        </PressableScale>
      </View>
    </View>
  );
}
