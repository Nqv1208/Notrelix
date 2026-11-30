import React from "react";

type Props = Record<string, unknown> & { children?: React.ReactNode };

const host =
  (tag: string) =>
  ({ children, entering: _e, exiting: _x, ...props }: Props) =>
    React.createElement(tag, props, children);

const Animated = {
  View: host("animated-view"),
  Text: host("animated-text"),
  ScrollView: host("animated-scroll-view"),
};
export default Animated;

const builder = {
  duration() {
    return this;
  },
};
export const FadeInDown = builder;
export const FadeIn = builder;
export const FadeOut = builder;
export const LinearTransition = builder;
export const FadeOutDown = builder;
export const useSharedValue = <T>(value: T) => ({ value });
export const useAnimatedStyle = (factory: () => unknown) => factory();
export const useAnimatedReaction = () => {};
let reducedMotion = false;
/** Test control: the Reduce Motion setting `useReducedMotion` reports. */
export const __setReducedMotion = (value: boolean) => {
  reducedMotion = value;
};
export const useReducedMotion = () => reducedMotion;
export const interpolate = (
  value: number,
  input: number[],
  output: number[],
) => {
  const t = (value - input[0]!) / (input[input.length - 1]! - input[0]!);
  return output[0]! + t * (output[output.length - 1]! - output[0]!);
};
export const Easing = {
  out: (f: unknown) => f,
  cubic: 0,
  bezier: () => 0,
};
export const withTiming = <T>(value: T) => value;
export const withDelay = <T>(_ms: number, value: T) => value;
export const withRepeat = <T>(value: T) => value;
export type SharedValue<T> = { value: T };
/** Test control: every target a spring was started towards, in order. */
export const __springs: unknown[] = [];
export const withSpring = <T>(value: T) => {
  __springs.push(value);
  return value;
};
