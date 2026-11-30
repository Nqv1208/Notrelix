import React, { forwardRef, useState, type ElementRef } from "react";
import { TextInput, View, type TextInputProps } from "react-native";
import { useTheme } from "../theme/theme-provider";
import { Text } from "./text";

export interface TextFieldProps extends Omit<
  TextInputProps,
  "style" | "accessibilityLabel"
> {
  readonly label: string;
  readonly error?: string;
  readonly helper?: string;
  readonly disabled?: boolean;
}

export const TextField = forwardRef<
  ElementRef<typeof TextInput>,
  TextFieldProps
>(function TextField(
  { label, error, helper, disabled = false, onFocus, onBlur, ...input },
  ref,
) {
  const theme = useTheme();
  const [focused, setFocused] = useState(false);
  const border = error
    ? theme.colors.danger
    : focused
      ? theme.colors.ring
      : theme.colors.input;
  const note = error ?? helper;
  return (
    <View style={{ gap: theme.spacing[1] }}>
      <Text variant="label" tone="default">
        {label}
      </Text>
      <TextInput
        ref={ref}
        accessibilityLabel={label}
        accessibilityHint={error ? undefined : helper}
        accessibilityState={{ disabled }}
        aria-invalid={error ? true : undefined}
        editable={!disabled}
        placeholderTextColor={theme.colors.textMeta}
        selectionColor={theme.colors.accent}
        onFocus={(event) => {
          setFocused(true);
          onFocus?.(event);
        }}
        onBlur={(event) => {
          setFocused(false);
          onBlur?.(event);
        }}
        style={{
          minHeight: theme.sizes.touchTarget + 4,
          paddingHorizontal: theme.spacing[3],
          borderRadius: theme.radius.md,
          borderWidth: focused ? 2 : theme.borderWidth.control,
          borderColor: border,
          backgroundColor: disabled
            ? theme.colors.disabled
            : theme.colors.panel,
          color: disabled ? theme.colors.textDisabled : theme.colors.text,
          fontFamily: theme.text.body.fontFamily,
          fontSize: 16,
        }}
        {...input}
      />
      {note ? (
        <Text
          variant="metadata"
          tone={error ? "danger" : "meta"}
          accessibilityRole={error ? "alert" : undefined}
          accessibilityLiveRegion={error ? "polite" : undefined}
        >
          {note}
        </Text>
      ) : null}
    </View>
  );
});
