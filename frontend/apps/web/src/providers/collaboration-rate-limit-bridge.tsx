import { useEffect } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { AppError } from "@notrelix/kernel";
import { useLocale } from "@notrelix/i18n";
import { en, vi } from "./collaboration-rate-limit.copy";

const TOAST_ID = "collaboration-rate-limited";

const POLICIES = {
  "collaboration.comment": "comment",
  "collaboration.react": "react",
  "collaboration.upload": "upload",
} as const;

/** The policy and the wait of a Collaboration 429, from its problem body; null for any other refusal. */
export function collaborationLimitOf(error: unknown): {
  policy: (typeof POLICIES)[keyof typeof POLICIES];
  seconds: number;
} | null {
  if (!(error instanceof AppError) || error.kind !== "rate_limited")
    return null;
  const body = (error.details ?? {}) as {
    policy?: unknown;
    retryAfter?: unknown;
  };
  const policy =
    typeof body.policy === "string"
      ? POLICIES[body.policy as keyof typeof POLICIES]
      : undefined;
  if (!policy) return null;
  const wait = typeof body.retryAfter === "number" ? body.retryAfter : 1;
  return { policy, seconds: Math.max(1, Math.ceil(wait)) };
}

/**
 * Tells the person a Collaboration write was refused for going too fast, with the wait (UC-COL-H05). One toast at a
 * time; the composer that made the write keeps its text, so nothing is lost. Renders nothing.
 */
export function CollaborationRateLimitBridge() {
  const queryClient = useQueryClient();
  const { locale } = useLocale();
  const copy = locale === "vi" ? vi : en;

  useEffect(
    () =>
      queryClient.getMutationCache().subscribe((event) => {
        if (event.type !== "updated" || event.action.type !== "error") return;
        const limit = collaborationLimitOf(event.action.error);
        if (!limit) return;
        const wait =
          limit.seconds < 60
            ? copy.wait.seconds.replace("{count}", String(limit.seconds))
            : copy.wait.minutes.replace(
                "{count}",
                String(Math.ceil(limit.seconds / 60)),
              );
        toast.error(copy[limit.policy], { id: TOAST_ID, description: wait });
      }),
    [queryClient, copy],
  );

  return null;
}
