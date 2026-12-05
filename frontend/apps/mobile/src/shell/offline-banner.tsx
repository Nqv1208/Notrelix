import React, { useEffect, useState } from "react";
import { View } from "react-native";
import NetInfo, { type NetInfoState } from "@react-native-community/netinfo";
import { Icon, Text, useTheme } from "@notrelix/ui-mobile";

/** NetInfo reports `isInternetReachable: null` while it is still probing; only a clear "no" counts as offline. */
export function isOffline(
  state: Pick<NetInfoState, "isConnected" | "isInternetReachable">,
): boolean {
  return state.isConnected === false || state.isInternetReachable === false;
}

export interface NetworkPort {
  addEventListener(
    listener: (
      state: Pick<NetInfoState, "isConnected" | "isInternetReachable">,
    ) => void,
  ): () => void;
}

/** When the connection went away, or null while online. */
export function useOfflineSince(network: NetworkPort = NetInfo): Date | null {
  const [since, setSince] = useState<Date | null>(null);
  useEffect(
    () =>
      network.addEventListener((state) => {
        setSince((current) =>
          isOffline(state) ? (current ?? new Date()) : null,
        );
      }),
    [network],
  );
  return since;
}

export function clockText(date: Date): string {
  return `${String(date.getHours()).padStart(2, "0")}:${String(date.getMinutes()).padStart(2, "0")}`;
}

/** "Mất kết nối" strip at the top of the app while the phone is offline (Item-Offline board). */
export function OfflineBanner({
  since,
}: {
  readonly since: Date | null;
}): React.ReactNode {
  const theme = useTheme();
  if (!since) return null;
  const fg = theme.colors.onWarningSoft;
  return (
    <View
      accessibilityRole="alert"
      accessibilityLiveRegion="polite"
      accessibilityLabel={`Mất kết nối. Đang xem bản lưu lúc ${clockText(since)}`}
      style={{
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[3],
        paddingHorizontal: theme.spacing[4],
        paddingVertical: theme.spacing[3],
        backgroundColor: theme.colors.warningSoft,
      }}
    >
      <Icon name="WifiOff" size={18} color={fg} />
      <View style={{ flex: 1 }}>
        <Text variant="label" style={{ color: fg }}>
          Mất kết nối
        </Text>
        <Text variant="metadata" style={{ color: fg }}>
          Đang xem bản lưu lúc {clockText(since)}
        </Text>
      </View>
    </View>
  );
}
