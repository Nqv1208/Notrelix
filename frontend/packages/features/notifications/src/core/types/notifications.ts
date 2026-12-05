export type NotificationType =
  | "mention"
  | "comment"
  | "assignment"
  | "status_change"
  | "invitation"
  | "system";

export interface Notification {
  id: string;
  workspaceId: string;
  userId: string;
  type: NotificationType;
  title: string;
  body: string;
  link?: string;
  isRead: boolean;
  isArchived: boolean;
  createdAt: string;
}

/** The types a member sets preferences for, in the order a client shows them. */
export const NOTIFICATION_PREFERENCE_TYPES = [
  "assigned",
  "mention",
  "approval",
  "overdue",
  "watching",
  "invitation",
  "digest",
] as const;
export type NotificationPreferenceType =
  (typeof NOTIFICATION_PREFERENCE_TYPES)[number];

/** One type on the two channels the producer delivers on. */
export interface NotificationChannelChoice {
  readonly inApp: boolean;
  readonly email: boolean;
}

/**
 * A person's notification choices: one matrix for the account, the same in
 * every workspace. `version` is the value the next save quotes as
 * `expectedVersion`. `pausedUntil` is the end of a running pause (email held,
 * in-app entries still arrive); null when none or already over.
 */
export interface NotificationPreferences {
  readonly version: number;
  readonly rows: Readonly<
    Record<NotificationPreferenceType, NotificationChannelChoice>
  >;
  readonly quietHours: NotificationQuietHours;
  readonly pausedUntil: string | null;
}

export const QUIET_HOURS_DAYS = ["weekdays", "every-day"] as const;
export type NotificationQuietHoursDays = (typeof QUIET_HOURS_DAYS)[number];

/**
 * Daily quiet hours: while on, no email is sent from `from` to
 * `to` ("HH:mm", the person's profile time zone) on the days the window
 * starts; in-app notifications still arrive.
 */
export interface NotificationQuietHours {
  readonly enabled: boolean;
  readonly from: string;
  readonly to: string;
  readonly days: NotificationQuietHoursDays;
}

export const DEFAULT_QUIET_HOURS: NotificationQuietHours = {
  enabled: false,
  from: "21:00",
  to: "07:00",
  days: "weekdays",
};
