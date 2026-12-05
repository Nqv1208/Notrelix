import {
  NOTIFICATION_PREFERENCE_TYPES,
  type NotificationPreferenceType,
  type NotificationPreferences,
} from "@notrelix/features-notifications/core";

export type Channel = "inApp" | "email";
export type QuietDays = NotificationPreferences["quietHours"]["days"];

export const TYPE_LABELS: Readonly<Record<NotificationPreferenceType, string>> =
  {
    assigned: "Bạn được giao việc",
    mention: "Có người nhắc tên bạn",
    approval: "Có yêu cầu duyệt",
    overdue: "Việc sắp đến hạn",
    watching: "Việc bạn theo dõi có thay đổi",
    invitation: "Có lời mời tham gia",
    digest: "Tóm tắt hằng ngày",
  };

export const DAYS_LABELS: Readonly<Record<QuietDays, string>> = {
  weekdays: "Ngày làm việc",
  "every-day": "Mọi ngày",
};

export function setChannel(
  prefs: NotificationPreferences,
  type: NotificationPreferenceType,
  channel: Channel,
  value: boolean,
): NotificationPreferences {
  return {
    ...prefs,
    rows: { ...prefs.rows, [type]: { ...prefs.rows[type], [channel]: value } },
  };
}

export function setQuiet(
  prefs: NotificationPreferences,
  patch: Partial<NotificationPreferences["quietHours"]>,
): NotificationPreferences {
  return { ...prefs, quietHours: { ...prefs.quietHours, ...patch } };
}

export interface PreferencesUpdate {
  readonly expectedVersion: number;
  readonly rows: readonly {
    type: string;
    inApp?: boolean;
    email?: boolean;
  }[];
  readonly quietHours?: NotificationPreferences["quietHours"];
}

/** What a save sends: only the cells that changed since `before`, quoting its version; null when nothing did. */
export function diffPreferences(
  before: NotificationPreferences,
  after: NotificationPreferences,
): PreferencesUpdate | null {
  const rows = NOTIFICATION_PREFERENCE_TYPES.flatMap((type) => {
    const was = before.rows[type];
    const now = after.rows[type];
    if (was.inApp === now.inApp && was.email === now.email) return [];
    return [
      {
        type,
        ...(was.inApp === now.inApp ? {} : { inApp: now.inApp }),
        ...(was.email === now.email ? {} : { email: now.email }),
      },
    ];
  });
  const a = before.quietHours;
  const b = after.quietHours;
  const quietChanged =
    a.enabled !== b.enabled ||
    a.from !== b.from ||
    a.to !== b.to ||
    a.days !== b.days;
  if (rows.length === 0 && !quietChanged) return null;
  return {
    expectedVersion: before.version,
    rows,
    ...(quietChanged ? { quietHours: b } : {}),
  };
}

/** A save that lost the race to another device quotes an old version and gets 412. */
export const isVersionConflict = (error: unknown): boolean =>
  (error as { status?: unknown } | null)?.status === 412;

/** "00:00", "00:30", ... "23:30": the times the quiet-hours picker offers. */
export const TIME_OPTIONS: readonly string[] = Array.from(
  { length: 48 },
  (_, i) =>
    `${String(Math.floor(i / 2)).padStart(2, "0")}:${i % 2 ? "30" : "00"}`,
);
