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
export const FadeOutDown = builder;
export const useSharedValue = <T>(value: T) => ({ value });
export const useAnimatedStyle = (factory: () => unknown) => factory();
export const useAnimatedReaction = () => {};
export const useReducedMotion = () => false;
export const withTiming = <T>(value: T) => value;
export const withRepeat = <T>(value: T) => value;
export type SharedValue<T> = { value: T };
