import { useCallback, useEffect, useRef } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useToast } from "@notrelix/ui-mobile";
import type { NotificationPreferences } from "@notrelix/features-notifications/core";
import { useAccountServices } from "./account-services";
import { diffPreferences, isVersionConflict } from "./notifications-model";

export const preferencesKey = ["account", "notification-preferences"] as const;

/**
 * One person's notification choices. A toggle shows at once; the changed cells are saved in order,
 * each quoting the version the last save answered. A refused save puts the confirmed choices back.
 */
export function useNotificationPreferences() {
  const { notifications } = useAccountServices();
  const queryClient = useQueryClient();
  const toast = useToast();
  const query = useQuery({
    queryKey: preferencesKey,
    queryFn: () => notifications.getPreferences(),
  });
  const confirmed = useRef<NotificationPreferences | null>(null);
  const wanted = useRef<NotificationPreferences | null>(null);
  const tail = useRef<Promise<void>>(Promise.resolve());
  useEffect(() => {
    if (query.data && !wanted.current) {
      confirmed.current = query.data;
      wanted.current = query.data;
    }
  }, [query.data]);

  const save = useCallback(
    (next: NotificationPreferences) => {
      wanted.current = next;
      queryClient.setQueryData(preferencesKey, next);
      tail.current = tail.current.then(async () => {
        const base = confirmed.current;
        const target = wanted.current;
        if (!base || !target) return;
        const update = diffPreferences(base, target);
        if (!update) return;
        try {
          const saved = await notifications.updatePreferences(update);
          confirmed.current = saved;
          // A toggle made while this save ran stays on screen; its own save follows.
          if (wanted.current === target) {
            queryClient.setQueryData(preferencesKey, saved);
            wanted.current = saved;
          }
        } catch (error) {
          wanted.current = confirmed.current;
          queryClient.setQueryData(preferencesKey, confirmed.current);
          if (isVersionConflict(error)) {
            toast.show({
              message: "Đã đổi ở nơi khác — tải lại",
              tone: "danger",
            });
            wanted.current = null;
            await queryClient.invalidateQueries({ queryKey: preferencesKey });
          } else {
            toast.show({ message: "Không lưu được. Thử lại.", tone: "danger" });
          }
        }
      });
    },
    [notifications, queryClient, toast],
  );

  return {
    preferences: query.data,
    isLoading: query.isPending,
    isError: query.isError,
    refetch: () => void query.refetch(),
    save,
  };
}
