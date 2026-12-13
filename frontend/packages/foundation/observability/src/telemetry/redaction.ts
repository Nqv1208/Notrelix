const sensitiveKeyPattern =
  /token|secret|password|authorization|cookie|email|body|content|payload/i;

export const REDACTED = "[redacted]";

/**
 * Secrets that travel inside a string value: a bearer credential, a JWT, an email address, or a `key=value` pair
 * whose key names a secret (a URL query, a log line, an error message). Key-based masking alone misses these.
 */
const valuePatterns: readonly RegExp[] = [
  /\bBearer\s+[A-Za-z0-9._~+/=-]+/gi,
  /\beyJ[A-Za-z0-9_-]{5,}\.[A-Za-z0-9_-]{5,}\.[A-Za-z0-9_-]*/g,
  /[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+/g,
  /\b(?:access_token|refresh_token|id_token|token|secret|client_secret|password|passwd|pwd|api[_-]?key|apikey|signature|sig|authorization)(\s*[=:]\s*)[^\s&;,"']+/gi,
];

const MAX_DEPTH = 5;
const MAX_STRING = 2000;

export function redactTelemetryString(value: string): string {
  let text = value.length > MAX_STRING ? value.slice(0, MAX_STRING) : value;
  for (const pattern of valuePatterns) {
    text = text.replace(pattern, (match, separator?: unknown) =>
      typeof separator === "string"
        ? `${match.slice(0, match.indexOf(separator))}${separator}${REDACTED}`
        : REDACTED,
    );
  }
  return text;
}

/**
 * Masks a value before it leaves the app: strings by pattern, arrays and plain objects element by element (sensitive
 * keys are masked outright), an Error as a plain record of its name, message and stack. Depth is bounded.
 */
export function redactTelemetryValue(value: unknown, depth = 0): unknown {
  if (typeof value === "string") return redactTelemetryString(value);
  if (value === null || typeof value !== "object") return value;
  if (depth >= MAX_DEPTH) return REDACTED;
  if (value instanceof Error) {
    return {
      name: value.name,
      message: redactTelemetryString(value.message),
      ...(value.stack ? { stack: redactTelemetryString(value.stack) } : {}),
    };
  }
  if (Array.isArray(value)) {
    return value.map((item) => redactTelemetryValue(item, depth + 1));
  }
  return Object.fromEntries(
    Object.entries(value).map(([key, item]) => [
      key,
      sensitiveKeyPattern.test(key)
        ? REDACTED
        : redactTelemetryValue(item, depth + 1),
    ]),
  );
}

export function redactTelemetryProperties(
  properties: Record<string, unknown> | undefined,
): Record<string, unknown> | undefined {
  if (!properties) return undefined;

  return Object.fromEntries(
    Object.entries(properties).map(([key, value]) => [
      key,
      sensitiveKeyPattern.test(key) ? REDACTED : redactTelemetryValue(value),
    ]),
  );
}
