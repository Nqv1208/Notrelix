import React, { type ReactNode } from "react";
import { Modal, Pressable, ScrollView, StyleSheet, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useTheme } from "../theme/theme-provider";
import { Text } from "./text";

/**
 * Screen options for an expo-router route presented as a native `formSheet`
 * (pickers and forms that are their own route). In-screen sheets use `Sheet`.
 */
export function formSheetOptions(detents: readonly number[] = [0.5, 1]): {
  readonly presentation: "formSheet";
  readonly headerShown: false;
  readonly sheetGrabberVisible: true;
  readonly sheetAllowedDetents: readonly number[];
} {
  return {
    presentation: "formSheet",
    headerShown: false,
    sheetGrabberVisible: true,
    sheetAllowedDetents: detents,
  };
}

export interface SheetProps {
  readonly visible: boolean;
  readonly onClose: () => void;
  readonly title?: string;
  readonly children: ReactNode;
  /** Spoken name of the scrim, which dismisses the sheet. */
  readonly closeLabel?: string;
}

/** In-screen bottom sheet: scrim, grabber, optional title, scrollable body. */
export function Sheet({
  visible,
  onClose,
  title,
  children,
  closeLabel = "Đóng",
}: SheetProps): React.ReactNode {
  const theme = useTheme();
  const insets = useSafeAreaInsets();
  return (
    <Modal
      visible={visible}
      transparent
      animationType="slide"
      onRequestClose={onClose}
      statusBarTranslucent
    >
      <View style={styles.fill}>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={closeLabel}
          onPress={onClose}
          style={[
            StyleSheet.absoluteFill,
            { backgroundColor: theme.colors.scrim },
          ]}
        />
        <View
          accessibilityViewIsModal
          style={{
            maxHeight: "85%",
            backgroundColor: theme.colors.raised,
            borderTopLeftRadius: theme.radius.xl + 6,
            borderTopRightRadius: theme.radius.xl + 6,
            borderWidth: theme.borderWidth.control,
            borderBottomWidth: 0,
            borderColor: theme.colors.line,
            paddingBottom: insets.bottom + theme.spacing[2],
          }}
        >
          <View
            style={{
              alignSelf: "center",
              width: 36,
              height: 5,
              marginTop: theme.spacing[2],
              borderRadius: theme.radius.full,
              backgroundColor: theme.colors.lineStrong,
            }}
          />
          {title ? (
            <View
              style={{
                paddingHorizontal: theme.spacing[4],
                paddingTop: theme.spacing[3],
                paddingBottom: theme.spacing[2],
              }}
            >
              <Text variant="section-heading">{title}</Text>
            </View>
          ) : null}
          <ScrollView bounces={false}>{children}</ScrollView>
        </View>
      </View>
    </Modal>
  );
}

const styles = StyleSheet.create({
  fill: { flex: 1, justifyContent: "flex-end" },
});
