import React from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { act, create } from "react-test-renderer";
import { ThemeProvider } from "@notrelix/ui-mobile";
import * as reanimated from "react-native-reanimated";
import { ReactionChips } from "../components/reaction-chips";

vi.mock("react-native-reanimated", async (importOriginal) => {
  const original = await importOriginal<Record<string, unknown>>();
  return {
    ...original,
    withTiming: vi.fn((value: number) => value),
  };
});

(
  globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;
const { __setReducedMotion, withTiming } = reanimated as unknown as {
  __setReducedMotion: (value: boolean) => void;
  withTiming: ReturnType<typeof vi.fn>;
};

const chips = (mine: boolean) => (
  <ThemeProvider initialPreference="lam">
    <ReactionChips
      reactions={[{ emoji: "👍", count: mine ? 5 : 4, reactedByMe: mine }]}
      onToggle={() => {}}
    />
  </ThemeProvider>
);
const targets = () => withTiming.mock.calls.map((call) => call[0]);

describe("ReactionChips", () => {
  afterEach(() => {
    __setReducedMotion(false);
    withTiming.mockClear();
  });

  it("pops when the viewer's own reaction turns on (1 -> 1.15 -> 1) and not when it turns off", async () => {
    let renderer!: ReturnType<typeof create>;
    await act(async () => {
      renderer = create(chips(false));
    });
    expect(targets()).toEqual([]);
    await act(async () => renderer.update(chips(true)));
    expect(targets()).toEqual([1.15]);
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 150));
    });
    expect(targets()).toEqual([1.15, 1]);
    await act(async () => renderer.update(chips(false)));
    expect(targets()).toEqual([1.15, 1]);
  });

  it("stays still under Reduce Motion", async () => {
    __setReducedMotion(true);
    let renderer!: ReturnType<typeof create>;
    await act(async () => {
      renderer = create(chips(false));
    });
    await act(async () => renderer.update(chips(true)));
    expect(targets()).toEqual([]);
  });

  it("draws nothing for a message without reactions", async () => {
    let renderer!: ReturnType<typeof create>;
    await act(async () => {
      renderer = create(
        <ThemeProvider initialPreference="lam">
          <ReactionChips reactions={[]} onToggle={() => {}} />
        </ThemeProvider>,
      );
    });
    expect(renderer.toJSON()).toBeNull();
  });
});
