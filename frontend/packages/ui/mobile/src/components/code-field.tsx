import React, { useRef, useState, type ElementRef } from "react";
import { Pressable, TextInput, View } from "react-native";
import { fontFamilyFor } from "../theme/theme";
import { useTheme } from "../theme/theme-provider";
import { Text } from "./text";

export interface CodeFieldProps {
  readonly value: string;
  readonly onChange: (value: string) => void;
  /** Called once when the last digit is entered or pasted. */
  readonly onComplete?: (value: string) => void;
  readonly length?: number;
  readonly label: string;
  readonly error?: string;
  readonly disabled?: boolean;
  readonly autoFocus?: boolean;
  /** Draw the label above the boxes. Hidden, it still names the input for screen readers. */
  readonly showLabel?: boolean;
}

/**
 * One-time code as separate boxes over a single hidden input, so typing
 * auto-advances, paste fills every box, and the OS can suggest an SMS code.
 */
export function CodeField({
  value,
  onChange,
  onComplete,
  length = 6,
  label,
  error,
  disabled = false,
  autoFocus = false,
  showLabel = true,
}: CodeFieldProps): React.ReactNode {
  const theme = useTheme();
  const input = useRef<ElementRef<typeof TextInput>>(null);
  const [focused, setFocused] = useState(false);
  const digits = value.split("");

  const change = (raw: string) => {
    const next = raw.replace(/\D/g, "").slice(0, length);
    onChange(next);
    if (next.length === length && value.length !== length) onComplete?.(next);
  };

  return (
    <View style={{ gap: theme.spacing[2] }}>
      {showLabel ? <Text variant="label">{label}</Text> : null}
      <Pressable
        accessible={false}
        onPress={() => input.current?.focus()}
        style={{ flexDirection: "row", gap: theme.spacing[2] }}
      >
        {Array.from({ length }, (_, index) => {
          const current =
            focused && index === Math.min(digits.length, length - 1);
          return (
            <View
              key={index}
              importantForAccessibility="no-hide-descendants"
              accessibilityElementsHidden
              testID={`code-box-${index}`}
              style={{
                flex: 1,
                minHeight: 60,
                alignItems: "center",
                justifyContent: "center",
                borderRadius: theme.radius.xl - 2,
                borderWidth: current ? 2 : theme.borderWidth.control,
                borderColor: error
                  ? theme.colors.danger
                  : current
                    ? theme.colors.ring
                    : theme.colors.input,
                backgroundColor: theme.colors.panel,
              }}
            >
              <Text
                variant="code"
                style={{
                  fontSize: 26,
                  lineHeight: 32,
                  fontFamily: fontFamilyFor("mono", "500"),
                }}
              >
                {digits[index] ?? ""}
              </Text>
            </View>
          );
        })}
        <TextInput
          ref={input}
          value={value}
          onChangeText={change}
          onFocus={() => setFocused(true)}
          onBlur={() => setFocused(false)}
          editable={!disabled}
          autoFocus={autoFocus}
          maxLength={length}
          keyboardType="number-pad"
          textContentType="oneTimeCode"
          autoComplete="sms-otp"
          accessibilityLabel={label}
          accessibilityHint={`${length} chữ số`}
          caretHidden
          style={{
            position: "absolute",
            width: "100%",
            height: "100%",
            opacity: 0.02,
            color: "transparent",
          }}
        />
      </Pressable>
      {error ? (
        <Text
          variant="metadata"
          tone="danger"
          accessibilityRole="alert"
          accessibilityLiveRegion="polite"
        >
          {error}
        </Text>
      ) : null}
    </View>
  );
}
