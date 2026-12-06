export interface Logger {
  info(msg: string, fields?: Record<string, unknown>): void;
  warn(msg: string, fields?: Record<string, unknown>): void;
  error(msg: string, fields?: Record<string, unknown>): void;
}

/** One JSON object per line. Callers never pass tickets, tokens or document content. */
export function createLogger(
  write: (line: string) => void = (line) => process.stdout.write(`${line}\n`),
): Logger {
  const emit =
    (level: string) => (msg: string, fields?: Record<string, unknown>) =>
      write(
        JSON.stringify({ ts: new Date().toISOString(), level, msg, ...fields }),
      );
  return { info: emit("info"), warn: emit("warn"), error: emit("error") };
}
