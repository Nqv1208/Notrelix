import React from "react";
import { View } from "react-native";
import type { ChatCall } from "@notrelix/features-chat/core";
import { Text, useTheme } from "@notrelix/ui-mobile";
import { copy } from "../copy";

/**
 * A call is live in this space (Chat-CallBanner). Calls are not placed from the
 * phone yet, so the banner tells where to join: it is information, not a control.
 */
export function CallBanner({
  call,
  nameOf,
  viewerId,
}: {
  readonly call: ChatCall;
  readonly nameOf: (userId: string) => string;
  readonly viewerId: string;
}): React.ReactNode {
  const theme = useTheme();
  const others = call.participants
    .filter((p) => p.leftAt === null && p.personId !== viewerId)
    .map((p) => nameOf(p.personId));
  const who =
    others.length > 0
      ? copy.call.withPeople(others[0]!, others.length - 1)
      : call.state === "ringing"
        ? copy.call.ringing
        : null;
  const summary = [who, copy.call.join].filter(Boolean).join(" · ");
  return (
    <View
      accessible
      accessibilityRole="summary"
      accessibilityLabel={`${copy.call.title}. ${summary}`}
      style={{
        paddingHorizontal: theme.spacing[4],
        paddingVertical: theme.spacing[3],
        backgroundColor: theme.colors.successSoft,
        gap: 2,
      }}
    >
      <Text variant="subheading" style={{ color: theme.colors.onSuccessSoft }}>
        {copy.call.title}
      </Text>
      <Text variant="body" style={{ color: theme.colors.onSuccessSoft }}>
        {summary}
      </Text>
    </View>
  );
}
