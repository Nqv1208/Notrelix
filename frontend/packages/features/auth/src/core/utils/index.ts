export { parseAuthError } from "./parse-auth-error";
export type { ParsedAuthError } from "./parse-auth-error";
export { resolveErrorDisplay } from "./resolve-error-display";
export {
  EMAIL_NOT_CONFIRMED_ERROR,
  IDENTITY_ERROR,
  PROVIDER_ERROR_KIND,
  RATE_LIMIT_ERROR_CODE,
  isThrottled,
  readFlowError,
  type FlowError,
} from "./flow-error";
export {
  RETURN_PATH_MAX_LENGTH,
  isSafeReturnPath,
  safeReturnPath,
} from "./safe-return-path";
