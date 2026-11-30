import React from "react";
import { View } from "react-native";
import { useQuery } from "@tanstack/react-query";
import { ErrorState, Skeleton, useTheme } from "@notrelix/ui-mobile";
import { AccountPage, Group, Row } from "./account-ui";
import { useAccountServices } from "./account-services";
import { whenVi } from "./sessions-model";

/** Bảo mật và đăng nhập: the summary and the ways in to the password and devices; deleting the account is a web flow. */
export function SecurityScreen({
  onBack,
  onPassword,
  onSessions,
  onDeleteAccount,
  now = () => Date.now(),
}: {
  readonly onBack: () => void;
  readonly onPassword: () => void;
  readonly onSessions: () => void;
  /** Opens the web flow in the in-app browser (store rule: deleting an account is offered in the app). */
  readonly onDeleteAccount: () => void;
  readonly now?: () => number;
}): React.ReactNode {
  const theme = useTheme();
  const { account } = useAccountServices();
  const summary = useQuery({
    queryKey: ["account", "security-summary"],
    queryFn: () => account.getSecuritySummary(),
  });
  const data = summary.data;
  return (
    <AccountPage
      title="Bảo mật và đăng nhập"
      backLabel="Tài khoản"
      onBack={onBack}
    >
      {summary.isPending ? (
        <View
          accessibilityRole="progressbar"
          accessibilityLabel="Đang tải"
          style={{ gap: theme.spacing[3], paddingTop: theme.spacing[4] }}
        >
          <Skeleton height={104} radius={theme.radius.xl} />
          <Skeleton height={104} radius={theme.radius.xl} />
        </View>
      ) : summary.isError || !data ? (
        <ErrorState
          title="Không tải được thông tin bảo mật"
          onRetry={() => void summary.refetch()}
        />
      ) : (
        <>
          <Group>
            <Row
              title="Đổi mật khẩu"
              value={
                data.passwordChangedAt
                  ? `đổi ${whenVi(data.passwordChangedAt, now())}`
                  : data.hasPassword
                    ? undefined
                    : "Chưa đặt"
              }
              onPress={onPassword}
            />
            <Row
              title="Thiết bị đã đăng nhập"
              value={String(data.activeSessionCount)}
              onPress={onSessions}
            />
          </Group>
          <Group
            title="Xác thực hai bước"
            note="Bật hoặc tắt xác thực hai bước trên web."
          >
            <Row
              title="Xác thực hai bước"
              value={data.twoFactorEnabled ? "Đang bật" : "Đang tắt"}
            />
            {data.linkedProviders.length > 0 ? (
              <Row
                title="Đăng nhập bằng"
                value={data.linkedProviders.join(", ")}
              />
            ) : null}
          </Group>
          <Group note="Xoá tài khoản làm trên web và không thể hoàn tác.">
            <Row
              title="Xoá tài khoản"
              tone="danger"
              centered
              onPress={onDeleteAccount}
            />
          </Group>
        </>
      )}
    </AccountPage>
  );
}
