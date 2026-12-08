import { afterEach, describe, expect, it, vi } from "vitest";
import { act, renderHook } from "@testing-library/react";
import {
  useVisualViewportBox,
  visualViewportBox,
} from "../use-visual-viewport-box";

function fakeViewport(height: number, offsetTop = 0) {
  const target = new EventTarget();
  return Object.assign(target, { height, offsetTop, width: 390 });
}

function mockViewport(viewport: unknown) {
  Object.defineProperty(window, "visualViewport", {
    configurable: true,
    value: viewport,
  });
}

afterEach(() => {
  mockViewport(undefined);
});

describe("visualViewportBox", () => {
  it("lifts the sheet by the keyboard height on iOS, where the layout viewport keeps its size", () => {
    expect(visualViewportBox(844, { height: 510, offsetTop: 0 })).toEqual({
      height: 510,
      inset: 334,
    });
  });

  it("never reports a negative inset", () => {
    expect(visualViewportBox(844, { height: 900, offsetTop: 0 }).inset).toBe(0);
  });
});

describe("useVisualViewportBox", () => {
  it("follows resize events of the visual viewport while enabled", () => {
    vi.spyOn(window, "innerHeight", "get").mockReturnValue(844);
    const viewport = fakeViewport(844);
    mockViewport(viewport);
    const { result, unmount } = renderHook(() => useVisualViewportBox(true));
    expect(result.current).toEqual({ height: 844, inset: 0 });

    act(() => {
      viewport.height = 510;
      viewport.dispatchEvent(new Event("resize"));
    });
    expect(result.current).toEqual({ height: 510, inset: 334 });

    unmount();
    vi.restoreAllMocks();
  });

  it("stays null while closed and when the browser has no visual viewport", () => {
    const viewport = fakeViewport(510);
    mockViewport(viewport);
    const closed = renderHook(() => useVisualViewportBox(false));
    expect(closed.result.current).toBeNull();
    closed.unmount();

    mockViewport(undefined);
    const none = renderHook(() => useVisualViewportBox(true));
    expect(none.result.current).toBeNull();
  });
});
