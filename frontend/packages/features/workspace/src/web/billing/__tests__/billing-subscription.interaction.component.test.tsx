import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";

import {
  BILLING_FIXTURE_COPY as copy,
  BILLING_FIXTURE_FORMATTERS as formatters,
} from "../../../verification/workspace-billing-fixtures";
import {
  BillingSubscriptionSurface,
  type BillingSubscriptionDto,
  type BillingTrialState,
} from "../billing-subscription-surface";

const noop = () => undefined;

const FREE: BillingSubscriptionDto = {
  planCode: "free",
  planName: "Free",
  status: "Active",
  periodStart: "2026-12-01T00:00:00Z",
  periodEnd: "2027-01-01T00:00:00Z",
  trialEndsAt: null,
  cancelAtPeriodEnd: false,
  paymentFailing: false,
  nextChange: { kind: "Renews", at: "2027-01-01T00:00:00Z" },
  trialOffers: [{ planCode: "pro", planName: "Pro", days: 14 }],
};

function draw(
  data: BillingSubscriptionDto,
  options: {
    trial?: BillingTrialState;
    checkout?: "success" | "canceled";
    onStartTrial?: (p: string) => void;
  } = {},
) {
  return renderPureUi(
    <BillingSubscriptionSurface
      copy={copy.subscription}
      formatters={formatters}
      state={{ status: "ready", data }}
      trial={options.trial ?? "idle"}
      checkout={options.checkout}
      onStartTrial={options.onStartTrial ?? noop}
      onRetry={noop}
    />,
  );
}

describe("Billing subscription", () => {
  it("FUI[workspace.billing-subscription:checkout-return] says it waits while the paid plan is not confirmed, then names the plan", () => {
    const { unmount } = draw(FREE, { checkout: "success" });
    expect(screen.getByRole("status").textContent).toBe(
      copy.subscription.checkoutConfirming,
    );
    unmount();
    draw(
      { ...FREE, planCode: "pro", planName: "Pro" },
      { checkout: "success" },
    );
    expect(screen.getByRole("status").textContent).toContain("Pro");
  });

  it("FUI[workspace.billing-subscription:checkout-return] tells a canceled checkout changed nothing", () => {
    draw(FREE, { checkout: "canceled" });
    expect(screen.getByText(copy.subscription.checkoutCanceled)).toBeTruthy();
  });

  it("FUI[workspace.billing-subscription:free] shows the plan, status and period of a Free account and offers the trial", () => {
    draw(FREE);
    expect(screen.getByText("Free")).toBeTruthy();
    expect(screen.getByText(copy.subscription.status["Active"]!)).toBeTruthy();
    expect(screen.getByText(copy.subscription.periodLabel)).toBeTruthy();
    expect(screen.getByRole("button", { name: /Pro/ })).toBeTruthy();
  });

  it("FUI[workspace.billing-subscription:trial-start] grows the confirmation in place and starts the trial once confirmed", () => {
    const onStartTrial = vi.fn();
    draw(FREE, { onStartTrial });
    fireEvent.click(screen.getByRole("button", { name: /Pro/ }));
    expect(onStartTrial).not.toHaveBeenCalled();
    fireEvent.click(
      screen.getByRole("button", { name: copy.subscription.confirm }),
    );
    expect(onStartTrial).toHaveBeenCalledWith("pro");
  });

  it("FUI[workspace.billing-subscription:trial-start] lets the person back out of the confirmation without a request", () => {
    const onStartTrial = vi.fn();
    draw(FREE, { onStartTrial });
    fireEvent.click(screen.getByRole("button", { name: /Pro/ }));
    fireEvent.click(
      screen.getByRole("button", { name: copy.subscription.cancel }),
    );
    expect(
      screen.queryByRole("button", { name: copy.subscription.confirm }),
    ).toBeNull();
    expect(onStartTrial).not.toHaveBeenCalled();
  });

  it("FUI[workspace.billing-subscription:trial-refused] says why a trial could not start", () => {
    draw(FREE, { trial: "used" });
    expect(screen.getByRole("alert").textContent).toBe(copy.subscription.used);
  });

  it("FUI[workspace.billing-subscription:trialing] shows the trial end and what happens then, with no second offer", () => {
    draw({
      ...FREE,
      planCode: "pro",
      planName: "Pro",
      status: "Trialing",
      trialEndsAt: "2026-12-26T00:00:00Z",
      periodEnd: "2026-12-26T00:00:00Z",
      nextChange: { kind: "TrialEnds", at: "2026-12-26T00:00:00Z" },
      trialOffers: [],
    });
    expect(
      screen.getByText(copy.subscription.status["Trialing"]!),
    ).toBeTruthy();
    expect(screen.getAllByText(/26/).length).toBeGreaterThan(0);
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("FUI[workspace.billing-subscription:ended] tells an account whose paid term ended that nothing was removed", () => {
    draw({
      ...FREE,
      status: "Expired",
      nextChange: null,
      trialOffers: [],
    });
    expect(screen.getByText(copy.subscription.endedBanner)).toBeTruthy();
  });

  it("FUI[workspace.billing-subscription:error] retries a failed load", () => {
    const onRetry = vi.fn();
    renderPureUi(
      <BillingSubscriptionSurface
        copy={copy.subscription}
        formatters={formatters}
        state={{ status: "error" }}
        trial="idle"
        onStartTrial={noop}
        onRetry={onRetry}
      />,
    );
    fireEvent.click(
      screen.getByRole("button", { name: copy.subscription.retry }),
    );
    expect(onRetry).toHaveBeenCalledTimes(1);
  });
});
