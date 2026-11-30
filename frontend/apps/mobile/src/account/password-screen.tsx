import React, { useState } from "react";
import { View } from "react-native";
import { useQuery } from "@tanstack/react-query";
import {
  Banner,
  Button,
  ErrorState,
  Skeleton,
  Text,
  TextField,
  useTheme,
} from "@notrelix/ui-mobile";
import { AccountPage } from "./account-ui";
import { useAccountServices } from "./account-services";
import {
  changeProblem,
  checkPasswordForm,
  type PasswordProblem,
} from "./password-model";
import { StepUpSheet } from "./step-up-sheet";

/**
 * Đổi mật khẩu: the producer ends every session once the password changes, so a change
 * ends on a notice and one button back to sign-in.
 */
export function ChangePasswordScreen({
  onBack,
  onSignedOut,
  onOpenWeb,
}: {
  readonly onBack: () => void;
  /** The password changed and every session ended: drop the local session and show sign-in. */
  readonly onSignedOut: () => void;
  readonly onOpenWeb: () => void;
}): React.ReactNode {
  const theme = useTheme();
  const { account } = useAccountServices();
  const summary = useQuery({
    queryKey: ["account", "security-summary"],
    queryFn: () => account.getSecuritySummary(),
  });
  const [form, setForm] = useState({ current: "", next: "", confirm: "" });
  const [problem, setProblem] = useState<PasswordProblem | null>(null);
  const [busy, setBusy] = useState(false);
  const [proving, setProving] = useState(false);
  const [done, setDone] = useState(false);

  const send = async (stepUpToken?: string) => {
    setBusy(true);
    setProblem(null);
    try {
      await account.changePassword({
        currentPassword: form.current,
        newPassword: form.next,
        ...(stepUpToken ? { stepUpToken } : {}),
      });
      setDone(true);
    } catch (error) {
      setProblem(changeProblem(error));
    } finally {
      setBusy(false);
      setProving(false);
    }
  };

  const submit = () => {
    const found = checkPasswordForm(form);
    setProblem(found);
    if (found) return;
    if (summary.data?.twoFactorEnabled) setProving(true);
    else void send();
  };

  const field = (name: PasswordProblem["field"]) =>
    problem?.field === name ? problem.message : undefined;

  return (
    <AccountPage title="Đổi mật khẩu" backLabel="Bảo mật" onBack={onBack}>
      {summary.isPending ? (
        <View
          accessibilityRole="progressbar"
          accessibilityLabel="Đang tải"
          style={{ gap: theme.spacing[3], paddingTop: theme.spacing[4] }}
        >
          <Skeleton height={52} />
          <Skeleton height={52} />
        </View>
      ) : summary.isError ? (
        <ErrorState
          title="Không tải được thông tin bảo mật"
          onRetry={() => void summary.refetch()}
        />
      ) : done ? (
        <View style={{ gap: theme.spacing[4], paddingTop: theme.spacing[4] }}>
          <Banner tone="info" message="Đã đổi mật khẩu." />
          <Text variant="body" tone="muted">
            Vì an toàn, mọi thiết bị đã đăng xuất. Đăng nhập lại bằng mật khẩu
            mới để tiếp tục.
          </Text>
          <Button title="Đăng nhập lại" onPress={onSignedOut} />
        </View>
      ) : !summary.data.hasPassword ? (
        <View style={{ gap: theme.spacing[4], paddingTop: theme.spacing[4] }}>
          <Text variant="body">
            Bạn đăng nhập bằng nhà cung cấp nên chưa có mật khẩu. Đặt mật khẩu
            đầu tiên trên web.
          </Text>
          <Button title="Mở trên web" onPress={onOpenWeb} />
        </View>
      ) : (
        <View style={{ gap: theme.spacing[4], paddingTop: theme.spacing[4] }}>
          <TextField
            label="Mật khẩu hiện tại"
            value={form.current}
            onChangeText={(current) => setForm({ ...form, current })}
            secureTextEntry
            autoCapitalize="none"
            autoCorrect={false}
            textContentType="password"
            error={field("current")}
          />
          <TextField
            label="Mật khẩu mới"
            helper="Ít nhất 8 ký tự."
            value={form.next}
            onChangeText={(next) => setForm({ ...form, next })}
            secureTextEntry
            autoCapitalize="none"
            autoCorrect={false}
            textContentType="newPassword"
            error={field("next")}
          />
          <TextField
            label="Nhập lại mật khẩu mới"
            value={form.confirm}
            onChangeText={(confirm) => setForm({ ...form, confirm })}
            secureTextEntry
            autoCapitalize="none"
            autoCorrect={false}
            textContentType="newPassword"
            error={field("confirm")}
            onSubmitEditing={submit}
          />
          {problem?.field === "form" ? (
            <Banner tone="danger" message={problem.message} />
          ) : null}
          <Button title="Đổi mật khẩu" loading={busy} onPress={submit} />
        </View>
      )}
      <StepUpSheet
        visible={proving}
        purpose="ChangePassword"
        title="Xác nhận bằng mã xác thực"
        onProof={send}
        onClose={() => setProving(false)}
        onOpenWeb={onOpenWeb}
      />
    </AccountPage>
  );
}
