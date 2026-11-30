/** A left swipe on the open drawer this far (px), or this fast (px/s), closes it. */
export const CLOSE_SWIPE = { distance: 60, velocity: 600 } as const;
/** A swipe from the left edge this far, or this fast, opens it. */
export const OPEN_SWIPE = { distance: 40, velocity: 500 } as const;

export function shouldCloseOnSwipe(
  translationX: number,
  velocityX: number,
): boolean {
  return (
    translationX < -CLOSE_SWIPE.distance || velocityX < -CLOSE_SWIPE.velocity
  );
}

export function shouldOpenOnSwipe(
  translationX: number,
  velocityX: number,
): boolean {
  return translationX > OPEN_SWIPE.distance || velocityX > OPEN_SWIPE.velocity;
}
