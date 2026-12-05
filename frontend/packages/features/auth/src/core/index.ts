/**
 * @notrelix/feature-auth — Auth core types, schemas, API contracts, and utilities.
 *
 * Framework-neutral: no React, no DOM, no Next.js.
 */

// Types
export type {
  User,
  LoginRequestApi,
  LoginResponseApi,
  LogoutRequest,
  RefreshRequest,
  ForgotPasswordRequest,
  ResetPasswordRequest,
} from "./types/auth";

// API
export { createAuthService } from "./api/auth.service";
export type {
  AuthApiClient,
  AuthEndpoints,
  BootstrapAccount,
} from "./api/auth.service";

// Schemas
export {
  loginSchema,
  forgotPasswordSchema,
  resetPasswordSchema,
  AUTH_ERROR_KEYS,
  PASSWORD_MIN_LENGTH,
} from "./schemas";
export type { LoginRequest } from "./schemas/login.schema";
export type { ForgotPasswordRequest as ForgotPasswordFormRequest } from "./schemas/forgot-password.schema";
export type { ResetPasswordRequest as ResetPasswordFormRequest } from "./schemas/reset-password.schema";

// Utils
export { parseAuthError, resolveErrorDisplay } from "./utils";
export type { ParsedAuthError } from "./utils/parse-auth-error";

// Sign-in flow (gap CTR-GAP-AUTH-FLOW)
export {
  createAuthFlowService,
  toLoginResult,
  AUTH_FLOW_PATHS,
} from "./api/auth-flow.service";
export type {
  AuthFlowApiClient,
  AuthFlowService,
  IdentifyResult,
  InviteAcceptResult,
  InvitePreview,
  InviteState,
  LoginResult,
  SessionResult,
} from "./api/auth-flow.service";
export {
  EMAIL_NOT_CONFIRMED_ERROR,
  IDENTITY_ERROR,
  PROVIDER_ERROR_KIND,
  RATE_LIMIT_ERROR_CODE,
  isThrottled,
  readFlowError,
  type FlowError,
} from "./utils/flow-error";
export {
  RETURN_PATH_MAX_LENGTH,
  isSafeReturnPath,
  safeReturnPath,
} from "./utils/safe-return-path";
