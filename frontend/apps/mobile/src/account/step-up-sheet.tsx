import React, { useEffect, useState } from "react";
import { View } from "react-native";
import {
  Button,
  CodeField,
  Sheet,
  Skeleton,
  Text,
  TextField,
  useTheme,
} from "@notrelix/ui-mobile";
import {
  passwordChangeFailureOf,
  type StepUpPurpose,
  type StepUpRequirement,
} from "@notrelix/features-account/core";
import { useAccountServices } from "./account-services";

type Stage =
  | { kind: "loading" }
  | { kind: "ready"; requirement: StepUpRequirement }
  | { kind: "failed" };

/** What a refused proof says, in the person's words. */
export function proofProblem(error: unknown): string {
  const failure = passwordChangeFailureOf(error, "proof");
  switch (failure.kind) {
    case "wrong-current":
      return "Mật khẩu chưa đúng.";
    case "wrong-code":
      return "Mã chưa đúng.";
    case "wait":
      return `Thử lại sau ${failure.seconds} giây.`;
    default:
      return "Không xác nhận được. Thử lại.";
  }
}

/**
 * Asks the person to prove it is them before a sensitive change: the password, or the code of their
 * second factor. A sign-in through a provider cannot be proved here; the sheet sends them to the web.
 */
export function StepUpSheet({
  visible,
  purpose,
  title,
  onProof,
  onClose,
  onOpenWeb,
}: {
  readonly visible: boolean;
  readonly purpose: StepUpPurpose;
  readonly title: string;
  /** Called with the single-use proof; the caller spends it. */
  readonly onProof: (token: string) => Promise<void>;
  readonly onClose: () => void;
  readonly onOpenWeb: () => void;
}): React.ReactNode {
  const theme = useTheme();
  const { account } = useAccountServices();
  const [stage, setStage] = useState<Stage>({ kind: "loading" });
  const [secret, setSecret] = useState("");
  const [problem, setProblem] = useState<string | undefined>();
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!visible) return;
    let live = true;
    setStage({ kind: "loading" });
    setSecret("");
    setProblem(undefined);
    account
      .getStepUpRequirement(purpose)
      .then((requirement) => live && setStage({ kind: "ready", requirement }))
      .catch(() => live && setStage({ kind: "failed" }));
    return () => {
      live = false;
    };
  }, [visible, purpose, account]);

  const submit = async (code?: string) => {
    if (stage.kind !== "ready" || busy) return;
    const { requirement } = stage;
    setBusy(true);
    setProblem(undefined);
    try {
      const token =
        requirement.factor === "mfa"
          ? await account.completeStepUpWithCode(
              purpose,
              requirement.challengeToken ?? "",
              code ?? secret,
            )
          : await account.completeStepUpWithPassword(purpose, secret);
      await onProof(token);
    } catch (error) {
      setProblem(proofProblem(error));
      setSecret("");
    } finally {
      setBusy(false);
    }
  };

  return (
    <Sheet visible={visible} onClose={onClose} title={title}>
      <View style={{ padding: theme.spacing[4], gap: theme.spacing[3] }}>
        {stage.kind === "loading" ? (
          <Skeleton height={52} />
        ) : stage.kind === "failed" ? (
          <>
            <Text variant="body" tone="danger" accessibilityRole="alert">
              Không bắt đầu được bước xác nhận. Thử lại sau.
            </Text>
            <Button title="Đóng" variant="secondary" onPress={onClose} />
          </>
        ) : stage.requirement.factor === "oauth" ? (
          <>
            <Text variant="body">
              Tài khoản của bạn xác nhận qua nhà cung cấp đăng nhập. Bước này
              làm trên web.
            </Text>
            <Button title="Mở trên web" onPress={onOpenWeb} />
          </>
        ) : stage.requirement.factor === "mfa" ? (
          <>
            <Text variant="body" tone="muted">
              Nhập mã 6 số từ ứng dụng xác thực của bạn.
            </Text>
            <CodeField
              label="Mã xác thực"
              value={secret}
              onChange={setSecret}
              onComplete={(code) => void submit(code)}
              error={problem}
              disabled={busy}
              autoFocus
            />
          </>
        ) : (
          <>
            <TextField
              label="Mật khẩu hiện tại"
              value={secret}
              onChangeText={setSecret}
              secureTextEntry
              autoCapitalize="none"
              autoCorrect={false}
              textContentType="password"
              error={problem}
              editable={!busy}
              onSubmitEditing={() => void submit()}
            />
            <Button
              title="Xác nhận"
              loading={busy}
              disabled={secret.length === 0}
              onPress={() => void submit()}
            />
          </>
        )}
      </View>
    </Sheet>
  );
}
