import { authCopy, fillAuthCopy } from "@notrelix/features-auth/copy";
import type { ProviderFailure, SignInFailure } from "./sign-in-gateway";
import type { SignInStep } from "./sign-in-flow";

/** Vietnamese copy of the sign-in flow (Login-Pro and the Auth-* boards). */
export const SIGN_IN_COPY = {
  wordmark: "Notrelix",
  titles: {
    email: "Đăng nhập vào Notrelix",
    password: "Nhập mật khẩu",
    code: "Nhập mã xác minh",
    forgot: "Quên mật khẩu?",
    workspaces: "Chọn workspace",
  } satisfies Record<SignInStep, string>,
  /** The line under the title; the password step names the email, the workspace step is built from the count. */
  subtitles: {
    email: "Dùng email công việc để vào workspace của bạn.",
    code: "Mở ứng dụng xác thực và nhập mã 6 chữ số của Notrelix.",
    forgot:
      "Nhập email công việc, chúng tôi sẽ gửi liên kết để bạn đặt lại mật khẩu.",
  },
  recoverySubtitle: "Nhập một trong các mã khôi phục bạn đã lưu.",
  workspacesOf: (email: string, count: number) =>
    `${email} thuộc ${count} workspace.`,
  members: (count: number) => `${count} thành viên`,
  /** Back link of each step: the name of the step it returns to. */
  back: {
    password: "Email",
    code: "Mật khẩu",
    forgot: "Đăng nhập",
  },
  email: "Email công việc",
  emailPlaceholder: "ten@congty.vn",
  forgotEmail: "Email",
  password: "Mật khẩu",
  showPassword: "Hiện mật khẩu",
  hidePassword: "Ẩn mật khẩu",
  forgot: "Quên mật khẩu?",
  codeLabel: "Mã xác minh",
  codeAuto: "Mã tự động gửi khi nhập đủ 6 chữ số.",
  recoveryLabel: "Mã khôi phục",
  useRecovery: "Dùng mã khôi phục",
  useCode: "Dùng mã xác thực",
  continue: "Tiếp tục",
  signIn: "Đăng nhập",
  signingIn: "Đang đăng nhập",
  verify: "Tiếp tục",
  sendReset: "Gửi liên kết đặt lại",
  forgotNote:
    "Nếu email có trong hệ thống, bạn sẽ nhận được thư trong vài phút.",
  forgotSent:
    "Đã gửi. Nếu email có trong hệ thống, bạn sẽ nhận được thư trong vài phút.",
  backToSignIn: "Quay lại đăng nhập",
  anotherAccount: "Đăng nhập bằng tài khoản khác",
  or: "hoặc",
  github: "GitHub",
  google: "Google",
  microsoft: "Microsoft",
  sso: "SSO công ty",
  noAccount: "Chưa có tài khoản?",
  signUp: "Đăng ký",
  agree: "Khi tiếp tục, bạn đồng ý với",
  and: "và",
  terms: "Điều khoản",
  privacy: "Quyền riêng tư",
  sessionExpired: "Phiên đăng nhập đã hết hạn. Hãy đăng nhập lại.",
  errors: {
    invalid_email: "Nhập một địa chỉ email hợp lệ.",
    invalid_credentials: "Email hoặc mật khẩu chưa đúng.",
    invalid_code: "Mã chưa đúng hoặc đã hết hạn.",
    locked: "Quá nhiều lần thử. Thử lại sau ít phút.",
    email_unconfirmed: "Hãy xác nhận email trước, rồi đăng nhập lại.",
    sso_required: "Email này đăng nhập bằng SSO công ty. Chọn “SSO công ty”.",
    enroll_required:
      "Tài khoản yêu cầu xác minh hai bước. Hãy thiết lập trên web, rồi quay lại.",
    challenge_expired: "Phiên xác minh đã hết hạn. Nhập lại mật khẩu.",
    network: "Không kết nối được. Kiểm tra mạng rồi thử lại.",
    server: "Có lỗi ở máy chủ. Thử lại sau ít phút.",
  } satisfies Record<Exclude<SignInFailure, ProviderFailure>, string>,
} as const;

const webCopy = authCopy("vi").email;

/** The sentence for a failure: the sign-in copy above, or the web catalog's for a provider or company sign-in. */
export function failureText(failure: SignInFailure): string {
  return failure.startsWith("provider:")
    ? webCopy[failure.slice("provider:".length) as keyof typeof webCopy]
    : SIGN_IN_COPY.errors[failure as Exclude<SignInFailure, ProviderFailure>];
}

/** "Đang chuyển đến GitHub…" while the browser opens. */
export const redirectingText = (provider: string) =>
  fillAuthCopy(webCopy.redirecting, { provider });
