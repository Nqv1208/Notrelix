import { useAccountId } from "@notrelix/query";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  createNotificationsService,
  type NotificationsApiClient,
  type NotificationsEndpoints,
} from "../../../core/api/notifications.service";
import { notificationsQueryKeys } from "../../../query/keys";
import {
  NOTIFICATION_PREFERENCE_TYPES,
  type NotificationPreferences,
} from "../../../core/types/notifications";

interface UseNotificationPreferencesDeps {
  api: NotificationsApiClient;
  endpoints: NotificationsEndpoints;
}

/** A save that lost the race to another device: the version it quoted is old. */
export function isVersionConflict(error: unknown): boolean {
  return (
    typeof error === "object" &&
    error !== null &&
    (error as { status?: unknown }).status === 412
  );
}

/**
 * One person's notification choices, the same in every workspace. A save sends the cells
 * that changed (and the quiet hours and the pause when they changed) with the version they were read at; a 412 refetches the
 * authoritative choices and surfaces the failure so the page can say so.
 */
export function createUseNotificationPreferences({
  api,
  endpoints,
}: UseNotificationPreferencesDeps) {
  const service = createNotificationsService(api, endpoints);

  return function useNotificationPreferences() {
    const accountId = useAccountId();
    const queryClient = useQueryClient();
    const key = notificationsQueryKeys.preferences(accountId);

    const query = useQuery({
      queryKey: key,
      queryFn: () => service.getPreferences(),
      retry: false,
    });

    const mutation = useMutation({
      mutationFn: (next: NotificationPreferences) => {
        const current = queryClient.getQueryData<NotificationPreferences>(key);
        const changed = NOTIFICATION_PREFERENCE_TYPES.flatMap((type) => {
          const before = current?.rows[type];
          const after = next.rows[type];
          if (before?.inApp === after.inApp && before?.email === after.email)
            return [];
          return [
            {
              type,
              ...(before?.inApp === after.inApp ? {} : { inApp: after.inApp }),
              ...(before?.email === after.email ? {} : { email: after.email }),
            },
          ];
        });
        const quietBefore = current?.quietHours;
        const quietChanged =
          quietBefore?.enabled !== next.quietHours.enabled ||
          quietBefore?.from !== next.quietHours.from ||
          quietBefore?.to !== next.quietHours.to ||
          quietBefore?.days !== next.quietHours.days;
        const pauseChanged =
          (current?.pausedUntil ?? null) !== next.pausedUntil;
        // Nothing changed: the saved choices already hold, so there is nothing to send.
        if (changed.length === 0 && !quietChanged && !pauseChanged && current)
          return Promise.resolve(current);
        return service.updatePreferences({
          expectedVersion: current?.version ?? next.version,
          rows: changed,
          ...(quietChanged ? { quietHours: next.quietHours } : {}),
          ...(pauseChanged ? { pause: { until: next.pausedUntil } } : {}),
        });
      },
      onSuccess: (saved) => queryClient.setQueryData(key, saved),
      onError: (error) => {
        if (isVersionConflict(error))
          void queryClient.invalidateQueries({ queryKey: key });
      },
    });

    return {
      preferences: query.data,
      isLoading: query.isLoading,
      isError: query.isError,
      refetch: query.refetch,
      save: mutation.mutateAsync,
      isSaving: mutation.isPending,
    };
  };
}
