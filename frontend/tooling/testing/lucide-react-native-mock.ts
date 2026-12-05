import React from "react";

/** Test stand-in for one lucide icon: renders a host named after its file. */
export const makeIcon = (name: string) => {
  const Icon = (props: Record<string, unknown>) =>
    React.createElement("svg-icon", { "data-icon": name, ...props });
  Icon.displayName = name;
  return Icon;
};
