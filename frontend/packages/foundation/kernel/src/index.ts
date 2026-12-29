/**
 * @notrelix/kernel — Core utilities and types
 *
 * Foundation layer providing essential utilities used across all packages.
 * Zero dependencies on other Notrelix packages.
 */

// Result types and error handling
export { AppError, type AppErrorKind } from "./result/app-error";
export { errorMap, getErrorMessage, mapStatusToKind } from "./result/error-map";
export { getFormErrorMessage } from "./result/get-form-error-message";
export {
  type NormalizedAppError,
  isAppError,
  getUserFacingErrorMessage,
} from "./errors/app-error";

// The Account in use
export {
  getActiveAccountId,
  setActiveAccountId,
} from "./account/active-account";

// Environment configuration
export {
  parseEnv,
  envSchema,
  envSchemaDefinition,
  type Env,
  type ResolvedRuntimeEnvironment as ResolvedEnv,
  type RuntimeMode,
  type RuntimeEnvironmentInput,
  type ResolvedRuntimeEnvironment,
} from "./env/env-schema";

// ID generation
export { generateCorrelationId } from "./ids/correlation-id";

// Assertions
export { invariant, assertNonNull } from "./assertions/invariant";
