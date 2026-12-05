import React from "react";

export const GestureHandlerRootView = ({
  children,
  ...props
}: Record<string, unknown> & { children?: React.ReactNode }) =>
  React.createElement("gesture-root", props, children);
