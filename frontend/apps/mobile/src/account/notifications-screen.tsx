import React, { useState } from "react";
import { View } from "react-native";
import {
  ActionSheet,
  Banner,
  ErrorState,
  Sheet,
  Skeleton,
  Text,
  useTheme,
} from "@notrelix/ui-mobile";
import { NOTIFICATION_PREFERENCE_TYPES } from "@notrelix/features-notifications/core";
import { Pressable } from "react-native";
import { AccountPage, Group, Row, SwitchRow } from "./account-ui";
import {
  DAYS_LABELS,
  TIME_OPTIONS,
  TYPE_LABELS,
  setChannel,
  setQuiet,
  type QuietDays,
} from "./notifications-model";
import { useNotificationPreferences } from "./use-notification-preferences";

function TimeSheet({
  title,
  value,
  onPick,
  onClose,
}: {
  readonly title: string;
  readonly value: string | null;
  readonly onPick: (time: string) => void;
  readonly onClose: () => void;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Sheet visible={value !== null} onClose={onClose} title={title}>
      {TIME_OPTIONS.map((time) => (
        <Pressable
          key={time}
          accessibilityRole="button"
          accessibilityLabel={time}
          accessibilityState={{ selected: time === value }}
          onPress={() => {
            onPick(time);
            onClose();
          }}
          style={({ pressed }) => ({
            minHeight: theme.sizes.touchTarget,
            justifyContent: "center",
            paddingHorizontal: theme.spacing[4],
            backgroundColor:
              time === value
                ? theme.colors.accentSoft
                : pressed
                  ? theme.colors.hover
                  : "transparent",
          })}
        >
          <Text
            variant="subheading"
            tone={time === value ? "accent" : "default"}
          >
            {time}
          </Text>
        </Pressable>
      ))}
    </Sheet>
  );
}

/** Thông báo (Notifications-Settings board): what reaches the person in the app and by email, and quiet hours. */
export function NotificationsSettingsScreen({
  onBack,
}: {
  readonly onBack: () => void;
}): React.ReactNode {
  const theme = useTheme();
  const { preferences, isLoading, isError, refetch, save } =
    useNotificationPreferences();
  const [picking, setPicking] = useState<"from" | "to" | "days" | null>(null);

  return (
    <AccountPage title="Thông báo" backLabel="Tài khoản" onBack={onBack}>
      {isLoading ? (
        <View
          accessibilityRole="progressbar"
          accessibilityLabel="Đang tải cài đặt thông báo"
          style={{ gap: theme.spacing[3], paddingTop: theme.spacing[4] }}
        >
          <Skeleton height={52} radius={theme.radius.xl} />
          <Skeleton height={260} radius={theme.radius.xl} />
          <Skeleton height={104} radius={theme.radius.xl} />
        </View>
      ) : isError || !preferences ? (
        <ErrorState
          title="Không tải được cài đặt thông báo"
          onRetry={refetch}
        />
      ) : (
        <>
          <Banner
            tone="info"
            message="Thông báo đẩy trên điện thoại sẽ có ở bản sau. Hiện bạn nhận trong ứng dụng và qua email."
          />
          <Group title="Trong ứng dụng">
            {NOTIFICATION_PREFERENCE_TYPES.map((type) => (
              <SwitchRow
                key={type}
                title={TYPE_LABELS[type]}
                value={preferences.rows[type].inApp}
                onChange={(value) =>
                  save(setChannel(preferences, type, "inApp", value))
                }
              />
            ))}
          </Group>
          <Group title="Email">
            {NOTIFICATION_PREFERENCE_TYPES.map((type) => (
              <SwitchRow
                key={type}
                title={TYPE_LABELS[type]}
                accessibilityLabel={`${TYPE_LABELS[type]} (email)`}
                value={preferences.rows[type].email}
                onChange={(value) =>
                  save(setChannel(preferences, type, "email", value))
                }
              />
            ))}
          </Group>
          <Group
            title="Giờ yên tĩnh"
            note="Trong giờ yên tĩnh bạn không nhận email. Thông báo trong ứng dụng vẫn đến."
          >
            <SwitchRow
              title="Tắt tiếng ban đêm"
              value={preferences.quietHours.enabled}
              onChange={(enabled) => save(setQuiet(preferences, { enabled }))}
            />
            <Row
              title="Từ"
              value={preferences.quietHours.from}
              disabled={!preferences.quietHours.enabled}
              onPress={() => setPicking("from")}
            />
            <Row
              title="Đến"
              value={preferences.quietHours.to}
              disabled={!preferences.quietHours.enabled}
              onPress={() => setPicking("to")}
            />
            <Row
              title="Áp dụng"
              value={DAYS_LABELS[preferences.quietHours.days]}
              disabled={!preferences.quietHours.enabled}
              onPress={() => setPicking("days")}
            />
          </Group>
          <TimeSheet
            title="Từ"
            value={picking === "from" ? preferences.quietHours.from : null}
            onPick={(from) => save(setQuiet(preferences, { from }))}
            onClose={() => setPicking(null)}
          />
          <TimeSheet
            title="Đến"
            value={picking === "to" ? preferences.quietHours.to : null}
            onPick={(to) => save(setQuiet(preferences, { to }))}
            onClose={() => setPicking(null)}
          />
          <ActionSheet
            visible={picking === "days"}
            onClose={() => setPicking(null)}
            title="Áp dụng"
            actions={(Object.keys(DAYS_LABELS) as QuietDays[]).map((days) => ({
              key: days,
              label: DAYS_LABELS[days],
              onPress: () => save(setQuiet(preferences, { days })),
            }))}
          />
        </>
      )}
    </AccountPage>
  );
}
