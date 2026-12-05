import { useCallback, useMemo, useState } from "react";
import {
  AccountNotificationsSurface,
  createUsePreferences,
  createUseProfile,
  useAccountNotificationsCopy,
  type AccountNotificationsState,
  type AccountNotificationValues,
  type AccountSaveStatus,
} from "@notrelix/features-account";
import {
  createUseNotificationPreferences,
  isVersionConflict,
} from "@notrelix/features-notifications";
import { useAppRuntime } from "@notrelix/runtime-web";

/**
 * The person's notification choices (`Collaboration.Preferences.*`: one matrix
 * for the account, applied in every workspace, saved with the version they
 * were read at) and daily quiet hours read in the profile time
 * zone. Mobile has no producer and is not offered.
 */
/** "GMT+7" for an IANA zone, the way the quiet hours hint names it; the id itself when the browser does not know it. */
function offsetLabel(timeZone: string): string {
  try {
    const part = new Intl.DateTimeFormat("en-US", {
      timeZone,
      timeZoneName: "shortOffset",
    })
      .formatToParts(new Date())
      .find((candidate) => candidate.type === "timeZoneName");
    return part?.value ?? timeZone;
  } catch {
    return timeZone;
  }
}

export function AccountNotificationsPage() {
  const { api: runtimeClient } = useAppRuntime();
  const copy = useAccountNotificationsCopy();
  const [save, setSave] = useState<AccountSaveStatus>({ state: "idle" });

  const useProfile = useMemo(
    () =>
      createUseProfile({
        api: runtimeClient.api,
        endpoints: runtimeClient.endpoints,
      }),
    [runtimeClient],
  );
  const useNotificationPreferences = useMemo(
    () =>
      createUseNotificationPreferences({
        api: runtimeClient.api,
        endpoints: runtimeClient.endpoints,
      }),
    [runtimeClient],
  );
  const useAccountPreferences = useMemo(
    () =>
      createUsePreferences({
        api: runtimeClient.api,
        endpoints: runtimeClient.endpoints,
      }),
    [runtimeClient],
  );
  const { profile } = useProfile();
  const timezone = useAccountPreferences().preferences?.timezone ?? "UTC";
  const preferences = useNotificationPreferences();

  const state = useMemo<AccountNotificationsState>(
    () =>
      preferences.preferences
        ? {
            status: "ready",
            values: preferences.preferences,
            personName: profile?.name ?? "",
            timezoneLabel: offsetLabel(timezone),
          }
        : preferences.isError
          ? { status: "error" }
          : { status: "loading" },
    [preferences.preferences, preferences.isError, profile?.name, timezone],
  );

  const { save: persist } = preferences;
  const handleSave = useCallback(
    async (values: AccountNotificationValues) => {
      setSave({ state: "saving" });
      try {
        await persist(values);
        setSave({ state: "saved" });
      } catch (error) {
        // A stale version has already refetched the choices; the page says they changed elsewhere.
        setSave({ state: isVersionConflict(error) ? "conflict" : "error" });
      }
    },
    [persist],
  );

  return (
    <AccountNotificationsSurface
      copy={copy}
      preferences={state}
      save={save}
      onSave={(values) => void handleSave(values)}
      onRetry={() => void preferences.refetch()}
    />
  );
}
