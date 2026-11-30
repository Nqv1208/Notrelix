import type { SignInFailure } from "./sign-in-gateway";
import type { SignInStep } from "./sign-in-flow";

/** Vietnamese copy of the sign-in flow (Final-M-Auth). */
export const SIGN_IN_COPY = {
  tagline: "Công việc, tài liệu và trò chuyện — trong một nơi.",
  wordmark: "Notrelix",
  titles: {
    email: "Đăng nhập",
    password: "Đăng nhập",
    code: "Xác minh hai bước",
    workspaces: "Chọn workspace",
  } satisfies Record<SignInStep, string>,
  email: "Email",
  emailPlaceholder: "ban@congty.vn",
  password: "Mật khẩu",
  change: "Đổi",
  changeEmail: "Đổi email",
  forgot: "Quên mật khẩu?",
  codeLabel: "Mã xác minh",
  codeHelp: "Nhập mã 6 số từ ứng dụng xác thực của bạn.",
  recoveryLabel: "Mã khôi phục",
  recoveryHelp: "Nhập một trong các mã khôi phục bạn đã lưu.",
  useRecovery: "Dùng mã khôi phục",
  useCode: "Dùng mã xác thực",
  continue: "Tiếp tục",
  signIn: "Đăng nhập",
  verify: "Xác nhận",
  or: "hoặc",
  google: "Tiếp tục với Google",
  microsoft: "Tiếp tục với Microsoft",
  sso: "SSO công ty",
  noAccount: "Chưa có tài khoản?",
  signUp: "Đăng ký",
  terms: "Điều khoản",
  privacy: "Quyền riêng tư",
  workspaceHelp: "Bạn thuộc nhiều workspace. Chọn nơi muốn làm việc.",
  errors: {
    invalid_email: "Nhập một địa chỉ email hợp lệ.",
    invalid_credentials: "Email hoặc mật khẩu chưa đúng.",
    invalid_code: "Mã chưa đúng hoặc đã hết hạn.",
    network: "Không kết nối được. Kiểm tra mạng rồi thử lại.",
  } satisfies Record<SignInFailure, string>,
} as const;
