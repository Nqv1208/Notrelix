import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";

import {
  BILLING_FIXTURE_COPY as copy,
  BILLING_FIXTURE_FORMATTERS as formatters,
} from "../../../verification/workspace-billing-fixtures";
import {
  BillingSubscriptionSurface,
  type BillingCancellationDto,
  type BillingSubscriptionChangeUi,
  type BillingSubscriptionDto,
  type BillingTrialState,
} from "../billing-subscription-surface";
import type { BillingEndPreviewDto } from "../billing-end-effects";
import type { SectionState } from "../../home/home-models";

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
  version: 3,
  cancellation: {
    canManage: true,
    canCancel: false,
    canResume: false,
    pendingChange: null,
  },
  overdue: null,
  downgrade: {
    options: [],
    scheduled: null,
    canCancel: false,
    pendingChange: null,
  },
  managers: [],
};

const PRO: BillingSubscriptionDto = {
  ...FREE,
  planCode: "pro",
  planName: "Pro",
  trialOffers: [],
  cancellation: { ...FREE.cancellation, canCancel: true },
};

const FITS: SectionState<BillingEndPreviewDto> = {
  status: "ready",
  data: { planName: "Free", effects: [] },
};

function draw(
  data: BillingSubscriptionDto,
  options: {
    trial?: BillingTrialState;
    checkout?: "success" | "canceled";
    onStartTrial?: (p: string) => void;
    change?: BillingSubscriptionChangeUi;
    onCancel?: () => void;
    onKeep?: () => void;
    endPreview?: SectionState<BillingEndPreviewDto>;
    onAskEnd?: () => void;
  } = {},
) {
  return renderPureUi(
    <BillingSubscriptionSurface
      lowerPlanLink={(code) => ({
        href: `?plan=${code}`,
        onNavigate: () => {},
      })}
      onKeepPlan={() => {}}
      money="{{amount}} VND"
      copy={copy.subscription}
      formatters={formatters}
      state={{ status: "ready", data }}
      trial={options.trial ?? "idle"}
      checkout={options.checkout}
      onStartTrial={options.onStartTrial ?? noop}
      change={options.change ?? "idle"}
      onCancel={options.onCancel ?? noop}
      onKeep={options.onKeep ?? noop}
      endPreview={options.endPreview ?? FITS}
      onAskEnd={options.onAskEnd ?? noop}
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

  it("FUI[workspace.billing-subscription:view-only] offers nothing to a reader who cannot manage and names who can", () => {
    draw({
      ...FREE,
      cancellation: { ...FREE.cancellation, canManage: false },
      managers: [
        { userId: "u1", name: "Lan Phạm", isOwner: true, since: null },
        {
          userId: "u2",
          name: "An Vũ",
          isOwner: false,
          since: "2026-10-03T08:00:00+00:00",
        },
      ],
    });
    expect(screen.queryByRole("button")).toBeNull();
    expect(screen.getByText(copy.subscription.managers.viewOnly)).toBeTruthy();
    expect(screen.getByText("Lan Phạm")).toBeTruthy();
    expect(
      screen.getByText(
        copy.subscription.managers.roleSince.replace("{{month}}", "10/2026"),
      ),
    ).toBeTruthy();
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
        lowerPlanLink={(code) => ({
          href: `?plan=${code}`,
          onNavigate: () => {},
        })}
        onKeepPlan={() => {}}
        money="{{amount}} VND"
        copy={copy.subscription}
        formatters={formatters}
        state={{ status: "error" }}
        trial="idle"
        onStartTrial={noop}
        change="idle"
        onCancel={noop}
        onKeep={noop}
        endPreview={FITS}
        onAskEnd={noop}
        onRetry={onRetry}
      />,
    );
    fireEvent.click(
      screen.getByRole("button", { name: copy.subscription.retry }),
    );
    expect(onRetry).toHaveBeenCalledTimes(1);
  });

  const end = copy.subscription.end;
  const fill = (text: string) =>
    text.replaceAll("{{plan}}", "Pro").replaceAll("{{date}}", "01/01/2027");
  const words = (text: string) =>
    fill(text).replace(
      "01/01/2027",
      formatters.date("2027-01-01T00:00:00Z", { timeZone: "UTC" }),
    );

  it("FUI[workspace.billing-subscription:cancel] asks in place what canceling means, takes focus there, and only then cancels", () => {
    const onCancel = vi.fn();
    draw(PRO, { onCancel });
    fireEvent.click(screen.getByRole("button", { name: end.action }));
    expect(onCancel).not.toHaveBeenCalled();
    expect(screen.getByText(words(end.body))).toBeTruthy();
    const confirm = screen.getByRole("button", { name: end.confirm });
    expect(document.activeElement).toBe(confirm);
    fireEvent.click(confirm);
    expect(onCancel).toHaveBeenCalledTimes(1);
  });

  const free = (text: string, values: Record<string, string> = {}) =>
    Object.entries({ plan: "Free", ...values }).reduce(
      (filled, [name, value]) => filled.replaceAll(`{{${name}}}`, value),
      text,
    );

  it("FUI[workspace.billing-subscription:cancel-over-limit] names what the account uses above the Free limits, before the plan is cancelled", () => {
    const onAskEnd = vi.fn();
    draw(PRO, {
      onAskEnd,
      endPreview: {
        status: "ready",
        data: {
          planName: "Free",
          effects: [
            { code: "MEMBER_SEAT", limit: 10, used: 13 },
            { code: "STORAGE_GB", limit: 2, used: 3.5 },
            { code: "CUSTOM_ROLES", limit: null, used: 0 },
          ],
        },
      },
    });
    expect(onAskEnd).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: end.action }));
    expect(onAskEnd).toHaveBeenCalledTimes(1);
    expect(screen.getByText(free(end.effects.title))).toBeTruthy();
    expect(
      screen.getAllByRole("listitem").map((item) => item.textContent),
    ).toEqual([
      free(end.effects.over["MEMBER_SEAT"]!, { used: "13", limit: "10" }),
      free(end.effects.over["STORAGE_GB"]!, {
        used: formatters.number(3.5),
        limit: "2",
      }),
      free(end.effects.lost["CUSTOM_ROLES"]!),
    ]);
    expect(screen.getByText(end.effects.stays)).toBeTruthy();
  });

  it("names the things over a limit, says how many more and how many are not shown to this person", () => {
    draw(PRO, {
      endPreview: {
        status: "ready",
        data: {
          planName: "Free",
          effects: [
            {
              code: "AUTOMATION_RULE",
              limit: 5,
              used: 18,
              items: {
                names: ["Close stale", "Ping owner"],
                more: 8,
                hidden: 3,
              },
            },
          ],
        },
      },
    });
    fireEvent.click(screen.getByRole("button", { name: end.action }));
    expect(screen.getByText("Close stale")).toBeTruthy();
    expect(screen.getByText("Ping owner")).toBeTruthy();
    expect(
      screen.getByText(free(end.effects.more, { count: "8" })),
    ).toBeTruthy();
    expect(
      screen.getByText(
        free(end.effects.hidden["AUTOMATION_RULE"]!, { count: "3" }),
      ),
    ).toBeTruthy();
    expect(screen.getByText(end.effects.order)).toBeTruthy();
  });

  it("FUI[workspace.billing-subscription:cancel-fits] says that everything fits when nothing is over", () => {
    draw(PRO);
    fireEvent.click(screen.getByRole("button", { name: end.action }));
    expect(screen.getByText(free(end.effects.none))).toBeTruthy();
    expect(screen.queryByRole("list")).toBeNull();
  });

  it("FUI[workspace.billing-subscription:cancel-checking] holds the cancellation until the answer is there", () => {
    const onCancel = vi.fn();
    draw(PRO, { onCancel, endPreview: { status: "loading" } });
    fireEvent.click(screen.getByRole("button", { name: end.action }));
    expect(screen.getByRole("status").textContent).toBe(end.effects.loading);
    const confirm = screen.getByRole("button", { name: end.confirm });
    expect(confirm.getAttribute("aria-disabled")).toBe("true");
    expect(document.activeElement).toBe(confirm);
    fireEvent.click(confirm);
    expect(onCancel).not.toHaveBeenCalled();
  });

  it("FUI[workspace.billing-subscription:cancel-check-failed] never reads a failed check as nothing over, offers it again and still lets the person cancel", () => {
    const onCancel = vi.fn();
    const onAskEnd = vi.fn();
    draw(PRO, { onCancel, onAskEnd, endPreview: { status: "error" } });
    fireEvent.click(screen.getByRole("button", { name: end.action }));
    expect(screen.getByRole("alert").textContent).toContain(end.effects.error);
    expect(screen.queryByText(free(end.effects.none))).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: end.effects.retry }));
    expect(onAskEnd).toHaveBeenCalledTimes(2);
    fireEvent.click(screen.getByRole("button", { name: end.confirm }));
    expect(onCancel).toHaveBeenCalledTimes(1);
  });

  it("FUI[workspace.billing-subscription:cancel] gives focus back to its button when the person decides against it", () => {
    const onCancel = vi.fn();
    draw(PRO, { onCancel });
    fireEvent.click(screen.getByRole("button", { name: end.action }));
    fireEvent.click(screen.getByRole("button", { name: end.back }));
    expect(screen.queryByRole("button", { name: end.confirm })).toBeNull();
    expect(document.activeElement).toBe(
      screen.getByRole("button", { name: end.action }),
    );
    expect(onCancel).not.toHaveBeenCalled();
  });

  it("FUI[workspace.billing-subscription:scheduled] says when the plan ends and that nothing is lost, and keeps it on one click", () => {
    const onKeep = vi.fn();
    draw(
      {
        ...PRO,
        cancelAtPeriodEnd: true,
        nextChange: { kind: "Cancels", at: "2027-01-01T00:00:00Z" },
        cancellation: {
          ...PRO.cancellation,
          canCancel: false,
          canResume: true,
        },
      },
      { onKeep },
    );
    expect(screen.getByRole("status").textContent).toBe(words(end.scheduled));
    expect(screen.queryByRole("button", { name: end.action })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: fill(end.keep) }));
    expect(onKeep).toHaveBeenCalledTimes(1);
  });

  it.each([
    ["Cancel", false, end.waitingCancel],
    ["Resume", true, end.waitingResume],
  ] as const)(
    "FUI[workspace.billing-subscription:waiting] offers nothing while the provider has not reported a %s",
    (pendingChange, cancelAtPeriodEnd, text) => {
      draw({
        ...PRO,
        cancelAtPeriodEnd,
        cancellation: {
          canManage: true,
          canCancel: false,
          canResume: false,
          pendingChange,
        },
      });
      expect(screen.getByText(text)).toBeTruthy();
      expect(screen.queryByRole("button")).toBeNull();
    },
  );

  it.each(["failed", "unknown", "stale", "busy", "notManaged"] as const)(
    "FUI[workspace.billing-subscription:cancel-refused] says why a request ended as %s and leaves the choice open",
    (change) => {
      draw(PRO, { change });
      expect(screen.getByRole("alert").textContent).toBe(end.notices[change]);
      expect(screen.getByRole("button", { name: end.action })).toBeTruthy();
    },
  );

  it("FUI[workspace.billing-subscription:cancel] cannot be sent twice while the request is on its way", () => {
    const { rerender } = draw(PRO);
    fireEvent.click(screen.getByRole("button", { name: end.action }));
    rerender(
      <BillingSubscriptionSurface
        lowerPlanLink={(code) => ({
          href: `?plan=${code}`,
          onNavigate: () => {},
        })}
        onKeepPlan={() => {}}
        money="{{amount}} VND"
        copy={copy.subscription}
        formatters={formatters}
        state={{ status: "ready", data: PRO }}
        trial="idle"
        onStartTrial={noop}
        change="sending"
        onCancel={noop}
        onKeep={noop}
        endPreview={FITS}
        onAskEnd={noop}
        onRetry={noop}
      />,
    );
    for (const button of screen.getAllByRole("button"))
      expect((button as HTMLButtonElement).disabled).toBe(true);
    expect(screen.getByRole("button", { name: end.sending })).toBeTruthy();
  });

  it.each([
    [
      "who to ask, for a person who may only read billing",
      { canManage: false },
      "Renews",
      end.askOwner,
    ],
    [
      "who set the plan up, when the provider does not bill it",
      {},
      "Ends",
      end.arranged,
    ],
  ] as const)(
    "FUI[workspace.billing-subscription:cancel-unavailable] says %s",
    (_name, rights, kind, text) => {
      const cancellation: BillingCancellationDto = {
        ...FREE.cancellation,
        ...rights,
      };
      draw({
        ...PRO,
        nextChange: { kind, at: "2027-01-01T00:00:00Z" },
        cancellation,
      });
      expect(screen.getByText(text)).toBeTruthy();
      expect(screen.queryByRole("button")).toBeNull();
    },
  );

  it("FUI[workspace.billing-subscription:free] offers a Free account nothing to cancel", () => {
    draw(FREE);
    expect(screen.queryByRole("button", { name: end.action })).toBeNull();
    expect(screen.queryByText(end.askOwner)).toBeNull();
  });
});

describe("Billing subscription: a lower plan", () => {
  const TEAM = {
    planCode: "team",
    planName: "Team",
    priceAmount: 49000,
    currency: "VND",
  };

  it("offers nothing when the catalog holds no lower paid plan", () => {
    draw(PRO);
    expect(screen.queryByRole("link")).toBeNull();
  });

  it("links to the page of each lower plan", () => {
    draw({ ...PRO, downgrade: { ...PRO.downgrade, options: [TEAM] } });
    expect(screen.getByRole("link").getAttribute("href")).toBe("?plan=team");
  });

  it("names the scheduled move and says the cancellation drops it", () => {
    draw({
      ...PRO,
      downgrade: {
        options: [],
        scheduled: { ...TEAM, at: "2027-01-01T00:00:00Z" },
        canCancel: true,
        pendingChange: null,
      },
    });
    screen.getByRole("button", {
      name: copy.subscription.end.lower.keep.replace("{{plan}}", "Pro"),
    });
    expect(screen.getByRole("status").textContent).toContain("Team");
    fireEvent.click(
      screen.getByRole("button", { name: copy.subscription.end.action }),
    );
    screen.getByText(
      copy.subscription.end.lower.dropped.replace("{{plan}}", "Team"),
    );
  });
});
