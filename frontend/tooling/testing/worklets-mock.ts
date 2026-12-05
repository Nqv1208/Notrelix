export const scheduleOnRN = <A extends unknown[]>(
  fn: (...args: A) => void,
  ...args: A
) => fn(...args);
