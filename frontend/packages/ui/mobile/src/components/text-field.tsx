import React, {
  forwardRef,
  useState,
  type ElementRef,
  type ReactNode,
} from "react";
import { TextInput, View, type TextInputProps } from "react-native";
import { fontFamilyFor } from "../theme/theme";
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
  /** `lg` is the 52pt form field of the sign-in screens. */
  readonly size?: "md" | "lg";
  /** A control inside the field's trailing edge (the show-password eye). */
  readonly trailing?: ReactNode;
}

export const TextField = forwardRef<
  ElementRef<typeof TextInput>,
  TextFieldProps
>(function TextField(
  {
    label,
    error,
    helper,
    disabled = false,
    size = "md",
    trailing,
    onFocus,
    onBlur,
    ...input
  },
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
  const large = size === "lg";
  return (
    <View style={{ gap: large ? theme.spacing[2] : theme.spacing[1] }}>
      <Text
        variant="label"
        tone={large ? "muted" : "default"}
        style={
          large
            ? {
                fontSize: 14,
                lineHeight: 20,
                fontFamily: fontFamilyFor("sans", "600"),
              }
            : undefined
        }
      >
        {label}
      </Text>
      <View>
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
            minHeight: large ? 52 : theme.sizes.touchTarget + 4,
            paddingLeft: large ? theme.spacing[4] : theme.spacing[3],
            paddingRight: trailing
              ? theme.sizes.touchTarget
              : large
                ? theme.spacing[4]
                : theme.spacing[3],
            borderRadius: large ? theme.radius.xl : theme.radius.md,
            borderWidth: focused ? 2 : theme.borderWidth.control,
            borderColor: border,
            // The large field stays on its panel while a request runs: only its text dims.
            backgroundColor:
              disabled && !large ? theme.colors.disabled : theme.colors.panel,
            color: disabled
              ? large
                ? theme.colors.textMuted
                : theme.colors.textDisabled
              : theme.colors.text,
            fontFamily: theme.text.body.fontFamily,
            fontSize: large ? 17 : 16,
          }}
          {...input}
        />
        {trailing ? (
          <View
            style={{
              position: "absolute",
              right: 0,
              top: 0,
              bottom: 0,
              width: theme.sizes.touchTarget,
              alignItems: "center",
              justifyContent: "center",
            }}
          >
            {trailing}
          </View>
        ) : null}
      </View>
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
