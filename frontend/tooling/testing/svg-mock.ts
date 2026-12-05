import React from "react";

type Props = Record<string, unknown> & { children?: React.ReactNode };
const host =
  (tag: string) =>
  ({ children, ...props }: Props) =>
    React.createElement(tag, props, children);

export default host("svg");
export const Svg = host("svg");
export const Path = host("path");
export const Rect = host("rect");
export const Circle = host("circle");
export const Defs = host("defs");
export const Stop = host("stop");
export const LinearGradient = host("linear-gradient");
export const RadialGradient = host("radial-gradient");
