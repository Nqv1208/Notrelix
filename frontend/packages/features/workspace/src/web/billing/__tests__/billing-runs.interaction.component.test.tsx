import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";
import {
  BillingCapabilitiesSurface,
  type BillingUsageState,
} from "../billing-capabilities-surface";
import { featureAvailabilityCopy } from "../../unavailable/feature-availability.copy";

const copy = featureAvailabilityCopy("en");

function show(usage: BillingUsageState, onRetryUsage = vi.fn()) {
  renderPureUi(
    <BillingCapabilitiesSurface
      copy={copy}
      state={{ status: "ready", data: [] }}
      onRetry={vi.fn()}
      usage={usage}
      onRetryUsage={onRetryUsage}
    />,
  );
  return onRetryUsage;
}

describe("Automation runs on the billing page", () => {
  it("shows the month's runs, the reader's workspaces and one line for the rest", () => {
    show({
      status: "ready",
      data: {
        periodStart: "2026-12-01T00:00:00Z",
        runs: 42,
        workspaces: [
          {
            name: "Sales",
            workspaceCount: 1,
            used: 40,
            memberCount: 3,
            storageBytes: 1024 ** 3,
          },
          {
            name: null,
            workspaceCount: 2,
            used: 2,
            memberCount: 1,
            storageBytes: 0,
          },
        ],
      },
    });

    const box = screen.getByRole("group", { name: copy.billing.runs.title });
    expect(box.textContent).toContain("42 successful runs in 2026-12");
    expect(box.textContent).toContain("Sales");
    expect(box.textContent).toContain("40 runs, 3 members, 1 GB");
    expect(box.textContent).toContain("Other workspaces (2)");
  });

  it("offers a retry when the read failed", () => {
    const retry = show({ status: "error" });

    fireEvent.click(screen.getByRole("button", { name: copy.billing.retry }));

    expect(retry).toHaveBeenCalledOnce();
  });
});
