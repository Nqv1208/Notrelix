import {
  checkNewPassword,
  passwordChangeFailureOf,
  type NewPasswordProblem,
} from "@notrelix/features-account/core";

const NEW_PASSWORD_TEXT: Record<NewPasswordProblem, string> = {
  "too-short": "Mật khẩu mới cần ít nhất 8 ký tự.",
  "same-as-current": "Mật khẩu mới phải khác mật khẩu hiện tại.",
  mismatch: "Mật khẩu nhập lại chưa khớp.",
};

export interface PasswordForm {
  readonly current: string;
  readonly next: string;
  readonly confirm: string;
}

export interface PasswordProblem {
  readonly field: "current" | "next" | "confirm" | "form";
  readonly message: string;
}

/** What is wrong with the form before it is sent; null when it can go. */
export function checkPasswordForm(form: PasswordForm): PasswordProblem | null {
  if (!form.current)
    return { field: "current", message: "Nhập mật khẩu hiện tại." };
  const problem = checkNewPassword(form);
  if (!problem) return null;
  return {
    field: problem === "mismatch" ? "confirm" : "next",
    message: NEW_PASSWORD_TEXT[problem],
  };
}

/** What a refused change says and which field it belongs to. */
export function changeProblem(error: unknown): PasswordProblem {
  const failure = passwordChangeFailureOf(error, "change");
  switch (failure.kind) {
    case "wrong-current":
      return { field: "current", message: "Mật khẩu hiện tại chưa đúng." };
    case "rejected":
      return { field: "next", message: "Mật khẩu mới chưa được chấp nhận." };
    case "wait":
      return { field: "form", message: `Thử lại sau ${failure.seconds} giây.` };
    case "wrong-code":
      return { field: "form", message: "Mã xác thực chưa đúng." };
    default:
      return { field: "form", message: "Không đổi được mật khẩu. Thử lại." };
  }
}
