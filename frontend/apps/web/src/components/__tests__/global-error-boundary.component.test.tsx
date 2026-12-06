import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { GlobalErrorBoundary } from "../global-error-boundary";

(
  globalThis as typeof globalThis & { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

let broken = true;
let mounts = 0;

function Flaky() {
  if (broken) throw new Error("render failed with secret-token-123");
  return <p>Page content</p>;
}

function Counted() {
  mounts += 1;
  return <Flaky />;
}

describe("GlobalErrorBoundary (UC-PLT-L04)", () => {
  let container: HTMLDivElement;
  let root: Root;
  let reportError: ReturnType<typeof vi.fn>;

  const render = () =>
    act(() => {
      root.render(
        <GlobalErrorBoundary telemetry={{ reportError }} releaseSha="abc123">
          <Counted />
        </GlobalErrorBoundary>,
      );
    });

  beforeEach(() => {
    broken = true;
    mounts = 0;
    reportError = vi.fn();
    document.documentElement.lang = "en";
    container = document.createElement("div");
    document.body.appendChild(container);
    root = createRoot(container);
    vi.spyOn(console, "error").mockImplementation(() => {});
  });

  afterEach(() => {
    act(() => root.unmount());
    container.remove();
    document.documentElement.lang = "";
    vi.restoreAllMocks();
  });

  it("renders the children when nothing throws", () => {
    broken = false;
    render();
    expect(container.textContent).toContain("Page content");
    expect(container.querySelector("button")).toBeNull();
  });

  it("shows an alert with a retry instead of a blank screen, and reports the error with the release and component stack", () => {
    render();

    expect(container.querySelector("[role=alert]")).not.toBeNull();
    expect(container.textContent).toContain("Something went wrong");
    expect(container.querySelector("button")?.textContent).toBe("Try again");
    expect(reportError).toHaveBeenCalledWith(
      expect.objectContaining({
        message: expect.stringContaining("render failed"),
      }),
      expect.objectContaining({
        componentStack: expect.any(String),
        releaseSha: "abc123",
      }),
    );
  });

  it("speaks Vietnamese when the document language is not English", () => {
    document.documentElement.lang = "vi";
    render();
    expect(container.textContent).toContain("Đã xảy ra lỗi");
    expect(container.querySelector("button")?.textContent).toBe("Thử lại");
  });

  it("mounts the subtree again on retry once the cause is fixed", () => {
    render();
    expect(mounts).toBeGreaterThan(0);
    const before = mounts;

    broken = false;
    act(() => {
      container.querySelector("button")?.click();
    });

    expect(container.textContent).toContain("Page content");
    expect(container.textContent).not.toContain("Something went wrong");
    expect(mounts).toBeGreaterThan(before);
  });

  it("shows the failure again, not a blank page, when the retry fails too", () => {
    render();
    act(() => {
      container.querySelector("button")?.click();
    });
    expect(container.textContent).toContain("Something went wrong");
    expect(reportError).toHaveBeenCalledTimes(2);
  });
});
