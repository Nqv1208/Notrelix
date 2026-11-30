/** Records every haptic the code under test fires. */
export const __haptics: string[] = [];
export const ImpactFeedbackStyle = {
  Light: "light",
  Medium: "medium",
} as const;
export const NotificationFeedbackType = {
  Success: "success",
  Error: "error",
} as const;
export const impactAsync = async (style: string) => {
  __haptics.push(`impact:${style}`);
};
export const selectionAsync = async () => {
  __haptics.push("selection");
};
export const notificationAsync = async (type: string) => {
  __haptics.push(`notification:${type}`);
};
