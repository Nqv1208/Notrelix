import React from "react";
import { act, create } from "react-test-renderer";
import { describe, expect, it } from "vitest";
import { __setColorScheme } from "./mocks";
import {
  ThemeProvider,
  useTheme,
  useThemeControls,
  type ThemeControls,
} from "../theme/theme-provider";
import { render } from "./render";

function Probe({
  onRender,
}: {
  onRender: (id: string, c: ThemeControls) => void;
}) {
  const theme = useTheme();
  const controls = useThemeControls();
  onRender(theme.id, controls);
  return null;
}

describe("ThemeProvider", () => {
  it("follows the system appearance by default", () => {
    let id = "";
    __setColorScheme("dark");
    render(<Probe onRender={(t) => (id = t)} />, "system");
    expect(id).toBe("dem");
    __setColorScheme("light");
    render(<Probe onRender={(t) => (id = t)} />, "system");
    expect(id).toBe("lam");
  });

  it("lets the user pick a theme and reports the change", () => {
    let id = "";
    let controls!: ThemeControls;
    const seen: string[] = [];
    render(
      <ThemeProvider
        initialPreference="system"
        onPreferenceChange={(p) => seen.push(p)}
      >
        <Probe
          onRender={(t, c) => {
            id = t;
            controls = c;
          }}
        />
      </ThemeProvider>,
    );
    act(() => controls.setPreference("xo-thom"));
    expect(id).toBe("xo-thom");
    expect(controls.preference).toBe("xo-thom");
    expect(seen).toEqual(["xo-thom"]);
  });

  it("defaults to Lam Notrelix outside a provider", () => {
    let id = "";
    function Bare() {
      id = useTheme().id;
      return null;
    }
    act(() => {
      create(<Bare />);
    });
    expect(id).toBe("lam");
  });
});
