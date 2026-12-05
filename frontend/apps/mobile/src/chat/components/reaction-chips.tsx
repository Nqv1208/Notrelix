import React, { useEffect, useRef } from "react";
import { Pressable, View } from "react-native";
import Animated, {
  useAnimatedStyle,
  useReducedMotion,
  useSharedValue,
  withTiming,
} from "react-native-reanimated";
import type { ChatReactionSummary } from "@notrelix/features-chat/core";
import { Text, hapticSelection, useTheme } from "@notrelix/ui-mobile";
import { copy } from "../copy";

function Chip({
  reaction,
  onPress,
}: {
  readonly reaction: ChatReactionSummary;
  readonly onPress: () => void;
}): React.ReactNode {
  const theme = useTheme();
  const reduced = useReducedMotion();
  const scale = useSharedValue(1);
  const style = useAnimatedStyle(() => ({
    transform: [{ scale: scale.value }],
  }));
  const wasMine = useRef(reaction.reactedByMe);
  // The pop is the chip's answer to being toggled on: 1 -> 1.15 -> 1, 150 ms, none under Reduce Motion.
  useEffect(() => {
    if (reaction.reactedByMe && !wasMine.current && !reduced) {
      scale.value = withTiming(1.15, { duration: 80 });
      const timer = setTimeout(() => {
        scale.value = withTiming(1, { duration: 120 });
      }, 80);
      wasMine.current = reaction.reactedByMe;
      return () => clearTimeout(timer);
    }
    wasMine.current = reaction.reactedByMe;
    return undefined;
  }, [reaction.reactedByMe, reduced, scale]);
  const mine = reaction.reactedByMe;
  return (
    <Animated.View style={style}>
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={copy.message.reactionLabel(
          reaction.emoji,
          reaction.count,
          mine,
        )}
        accessibilityState={{ selected: mine }}
        onPress={() => {
          hapticSelection();
          onPress();
        }}
        hitSlop={{ top: 8, bottom: 8 }}
        style={({ pressed }) => ({
          minHeight: 28,
          flexDirection: "row",
          alignItems: "center",
          gap: 4,
          paddingHorizontal: theme.spacing[3],
          borderRadius: theme.radius.full,
          borderWidth: theme.borderWidth.control,
          borderColor: mine ? theme.colors.accent : theme.colors.line,
          backgroundColor: mine ? theme.colors.accentSoft : theme.colors.subtle,
          opacity: pressed ? 0.8 : 1,
        })}
      >
        <Text variant="body">{reaction.emoji}</Text>
        <Text variant="label" tone={mine ? "accent" : "muted"}>
          {reaction.count}
        </Text>
      </Pressable>
    </Animated.View>
  );
}

export interface ReactionChipsProps {
  readonly reactions: readonly ChatReactionSummary[] | undefined;
  readonly onToggle: (emoji: string) => void;
}

export function ReactionChips({
  reactions,
  onToggle,
}: ReactionChipsProps): React.ReactNode {
  const shown = (reactions ?? []).filter((r) => r.count > 0);
  if (shown.length === 0) return null;
  return (
    <View
      style={{ flexDirection: "row", flexWrap: "wrap", gap: 6, marginTop: 6 }}
    >
      {shown.map((reaction) => (
        <Chip
          key={reaction.emoji}
          reaction={reaction}
          onPress={() => onToggle(reaction.emoji)}
        />
      ))}
    </View>
  );
}
