import * as Haptics from "expo-haptics";

/** Fire-and-forget: devices without a haptic engine reject, which is fine. */
const quiet = (run: () => Promise<void>) => {
  void run().catch(() => {});
};

/** Light tick when a swipe crosses its commit threshold. */
export const hapticThreshold = () =>
  quiet(() => Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Light));
/** Selection change in a picker or control. */
export const hapticSelection = () => quiet(() => Haptics.selectionAsync());
/** An action finished well ("Xong"). */
export const hapticSuccess = () =>
  quiet(() =>
    Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success),
  );
/** A long-press opened a menu. */
export const hapticMenu = () =>
  quiet(() => Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Medium));
/** A form step was rejected (wrong password or code). */
export const hapticError = () =>
  quiet(() =>
    Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error),
  );
