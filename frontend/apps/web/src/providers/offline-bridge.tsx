import { useEffect, useState } from "react";
import { onlineManager, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { AppError } from "@notrelix/kernel";
import { useLocale } from "@notrelix/i18n";
import { en, vi } from "./offline.copy";

const WRITE_FAILED_TOAST_ID = "offline-write-failed";

/** Whether the page can reach the network, as the query layer sees it (it pauses refetching when not). */
export function useNetworkOnline(): boolean {
  const [online, setOnline] = useState(() => onlineManager.isOnline());
  useEffect(() => onlineManager.subscribe(setOnline), []);
  return online;
}

/**
 * The web offline policy for writes: a write is not queued. When one fails because the server could not be
 * reached, says so once and offers to send it again. The form that made the write keeps its input, so the
 * person loses nothing. Renders nothing.
 */
export function OfflineWriteBridge() {
  const queryClient = useQueryClient();
  const { locale } = useLocale();
  const copy = (locale === "vi" ? vi : en).writeFailed;

  useEffect(
    () =>
      queryClient.getMutationCache().subscribe((event) => {
        if (event.type !== "updated" || event.action.type !== "error") return;
        const { error } = event.action;
        if (!(error instanceof AppError) || error.kind !== "network") return;
        const { mutation } = event;
        toast.error(copy.title, {
          id: WRITE_FAILED_TOAST_ID,
          description: copy.description,
          action: {
            label: copy.retry,
            onClick: () =>
              void mutation.execute(mutation.state.variables).catch(() => {}),
          },
        });
      }),
    [queryClient, copy],
  );

  return null;
}
