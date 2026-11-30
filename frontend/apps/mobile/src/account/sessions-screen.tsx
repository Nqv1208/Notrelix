import React, { useState } from "react";
import { View } from "react-native";
import {
  ActionSheet,
  ErrorState,
  Pill,
  Skeleton,
  Text,
  useTheme,
  useToast,
} from "@notrelix/ui-mobile";
import { useQuery } from "@tanstack/react-query";
import type { AccountSession } from "@notrelix/features-account/core";
import { AccountPage, Group, Row } from "./account-ui";
import { useAccountServices } from "./account-services";
import { activeSessions, sessionSubtitle } from "./sessions-model";
import { StepUpSheet } from "./step-up-sheet";

export const sessionsKey = ["account", "sessions"] as const;

/** Thiết bị đã đăng nhập: this device and the others, sign one out, or all the others after a proof. */
export function SessionsScreen({
  onBack,
  onOpenWeb,
  now = () => Date.now(),
}: {
  readonly onBack: () => void;
  readonly onOpenWeb: () => void;
  readonly now?: () => number;
}): React.ReactNode {
  const theme = useTheme();
  const toast = useToast();
  const { account } = useAccountServices();
  const query = useQuery({
    queryKey: sessionsKey,
    queryFn: () => account.listSessions(),
  });
  const [picked, setPicked] = useState<AccountSession | null>(null);
  const [proving, setProving] = useState(false);
  const sessions = activeSessions(query.data ?? []);
  const others = sessions.filter((session) => !session.isCurrent);
  const stamp = now();

  const revokeOne = async (session: AccountSession) => {
    try {
      await account.revokeSession(session.id);
      toast.show({
        message: `Đã đăng xuất ${session.device}`,
        tone: "success",
      });
    } catch {
      toast.show({
        message: "Không đăng xuất được thiết bị. Thử lại.",
        tone: "danger",
      });
    }
    await query.refetch();
  };

  const revokeOthers = async (token: string) => {
    const count = await account.revokeOtherSessions(token);
    setProving(false);
    toast.show({
      message: `Đã đăng xuất ${count} thiết bị khác`,
      tone: "success",
    });
    await query.refetch();
  };

  return (
    <AccountPage
      title="Thiết bị đã đăng nhập"
      backLabel="Tài khoản"
      onBack={onBack}
    >
      {query.isPending ? (
        <View
          accessibilityRole="progressbar"
          accessibilityLabel="Đang tải thiết bị"
          style={{ gap: theme.spacing[3], paddingTop: theme.spacing[4] }}
        >
          <Skeleton height={64} radius={theme.radius.xl} />
          <Skeleton height={64} radius={theme.radius.xl} />
        </View>
      ) : query.isError ? (
        <ErrorState
          title="Không tải được danh sách thiết bị"
          onRetry={() => void query.refetch()}
        />
      ) : (
        <>
          <Group
            title={`${sessions.length} thiết bị đang đăng nhập`}
            note="Chạm vào một thiết bị khác để đăng xuất nó."
          >
            {sessions.map((session) => (
              <Row
                key={session.id}
                title={session.device}
                subtitle={sessionSubtitle(session, stamp)}
                chevron={false}
                onPress={
                  session.isCurrent ? undefined : () => setPicked(session)
                }
                trailing={
                  session.isCurrent ? (
                    <Pill label="Thiết bị này" tone="accent" />
                  ) : undefined
                }
              />
            ))}
          </Group>
          {others.length > 0 ? (
            <Group>
              <Row
                title="Đăng xuất các thiết bị khác"
                tone="danger"
                centered
                onPress={() => setProving(true)}
              />
            </Group>
          ) : (
            <Text
              variant="body"
              tone="muted"
              style={{ padding: theme.spacing[4] }}
            >
              Không có thiết bị nào khác đang đăng nhập.
            </Text>
          )}
        </>
      )}
      <ActionSheet
        visible={picked !== null}
        onClose={() => setPicked(null)}
        title={picked?.device}
        actions={[
          {
            key: "revoke",
            label: "Đăng xuất thiết bị này",
            icon: "LogOut",
            destructive: true,
            onPress: () => picked && void revokeOne(picked),
          },
        ]}
      />
      <StepUpSheet
        visible={proving}
        purpose="RevokeOtherSessions"
        title="Xác nhận để đăng xuất các thiết bị khác"
        onProof={revokeOthers}
        onClose={() => setProving(false)}
        onOpenWeb={onOpenWeb}
      />
    </AccountPage>
  );
}
