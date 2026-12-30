import { readFileSync } from "node:fs";
import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";

import { BillingCapabilitiesSurface } from "../../billing/billing-capabilities-surface";
import {
  BillingCatalogSurface,
  catalogCapabilityCodes,
  catalogColumns,
  type BillingCatalogDto,
  type BillingCatalogPlanDto,
} from "../../billing/billing-catalog-surface";
import { WorkReportSurface } from "../../reports/work-report-surface";
import { en, vi as copy } from "../feature-availability.copy";
import { FeatureUnavailableSurface } from "../feature-unavailable-surface";

/** Opens the styled Select behind a label and picks one option by its text. */
function choose(trigger: HTMLElement, option: string | RegExp) {
  fireEvent.keyDown(trigger, { key: "Enter" });
  fireEvent.click(screen.getByRole("option", { name: option }));
}

const formatters = {
  number: (value: number) => new Intl.NumberFormat("en-US").format(value),
  date: (value: number | string | Date, options?: Intl.DateTimeFormatOptions) =>
    new Intl.DateTimeFormat("en-GB", { timeZone: "UTC", ...options }).format(
      new Date(value),
    ),
  relativeTime: () => "",
  list: (items: readonly string[]) => items.join(", "),
};

function plan(
  code: string,
  name: string,
  revision: number,
  price: number,
  limits: BillingCatalogPlanDto["limits"] = [
    { code: "MEMBER_SEAT", isUnlimited: false, limit: 10 },
    { code: "STORAGE_GB", isUnlimited: false, limit: 2 },
  ],
  contractPriced = false,
): BillingCatalogPlanDto {
  return {
    code,
    name,
    tier: name,
    revision,
    price: { amount: price, currency: "VND", period: "Monthly" },
    contractPriced,
    limits,
  };
}

/** Free, Pro (the account is on revision 1; revision 2 is listed at 99,000) and Enterprise. */
function catalog(): BillingCatalogDto {
  const pro1 = plan("pro", "Pro", 1, 89000);
  return {
    current: pro1,
    plans: [
      plan("free", "Free", 1, 0),
      plan("pro", "Pro", 2, 99000),
      plan(
        "enterprise",
        "Enterprise",
        1,
        0,
        [
          { code: "MEMBER_SEAT", isUnlimited: true, limit: null },
          { code: "CUSTOM_ROLES", isUnlimited: true, limit: null },
        ],
        true,
      ),
    ],
    salesRequestedAt: null,
  };
}

describe("Feature availability", () => {
  it("FUI[workspace.feature-unavailable:integrations] says plainly that the page is not available yet, with no retry", () => {
    renderPureUi(
      <FeatureUnavailableSurface copy={copy} feature="integrations" />,
    );
    expect(screen.getByText("Tích hợp chưa khả dụng")).toBeTruthy();
    expect(screen.getByText("Chưa khả dụng")).toBeTruthy();
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("FUI[workspace.feature-unavailable:reports] names the reports page and keeps the copy in English too", () => {
    renderPureUi(<FeatureUnavailableSurface copy={en} feature="reports" />);
    expect(screen.getByText("Reports are not available yet")).toBeTruthy();
  });

  it("FUI[workspace.billing-capabilities:capabilities] draws a granted capability with its use and what the page cannot do yet", () => {
    renderPureUi(
      <BillingCapabilitiesSurface
        copy={copy}
        onRetry={vi.fn()}
        state={{
          status: "ready",
          data: [
            {
              code: "AUTOMATION_RULE",
              isGranted: true,
              isUnlimited: false,
              limit: 50,
              used: 12,
              remaining: 38,
            },
          ],
        }}
      />,
    );
    expect(screen.getByText("Quy tắc tự động hoá")).toBeTruthy();
    expect(screen.getByText("Đã dùng 12 trên 50")).toBeTruthy();
    expect(
      screen.getByRole("meter", { name: "Quy tắc tự động hoá" }),
    ).toBeTruthy();
    expect(screen.getByText(/Không cần mua chỗ/)).toBeTruthy();
  });

  it("FUI[workspace.billing-capabilities:states] retries a failed load and tells a member why the page is closed", () => {
    const onRetry = vi.fn();
    const view = renderPureUi(
      <BillingCapabilitiesSurface
        copy={copy}
        onRetry={onRetry}
        state={{ status: "error" }}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: "Thử lại" }));
    expect(onRetry).toHaveBeenCalledTimes(1);
    view.rerender(
      <BillingCapabilitiesSurface
        copy={copy}
        onRetry={onRetry}
        state={{ status: "forbidden" }}
        askNames={["Lan Phạm", "An Vũ"]}
      />,
    );
    expect(screen.getByText("Bạn không xem được thanh toán")).toBeTruthy();
    expect(
      screen.getByText(/nhờ một trong những người này: Lan Phạm, An Vũ/),
    ).toBeTruthy();
  });

  it("FUI[workspace.billing-capabilities:plan] shows the current plan and offers no way to switch it", () => {
    renderPureUi(
      <BillingCapabilitiesSurface
        copy={en}
        onRetry={vi.fn()}
        state={{
          status: "ready" as const,
          data: [
            {
              code: "STORAGE_GB",
              isGranted: true,
              isUnlimited: false,
              limit: 100,
              used: 12.4,
              remaining: 88,
            },
          ],
        }}
        plan={{ currentCode: "pro", currentName: "Pro" }}
      />,
    );
    expect(screen.getByText("12.4 of 100 GB used")).toBeTruthy();
    expect(screen.getByText("Pro")).toBeTruthy();
    expect(screen.queryByRole("button", { name: /Switch to/ })).toBeNull();
  });

  it("FUI[workspace.billing-capabilities:plan-price] shows what the plan costs per member and a link to compare plans", () => {
    const onNavigate = vi.fn();
    renderPureUi(
      <BillingCapabilitiesSurface
        copy={en}
        formatters={formatters}
        onRetry={vi.fn()}
        state={{ status: "ready" as const, data: [] }}
        plan={{ currentCode: "pro", currentName: "Pro", priceAmount: 89000 }}
        compare={{ href: "/w/billing?view=compare", onNavigate }}
      />,
    );
    expect(screen.getByText("89,000 VND per member per month")).toBeTruthy();
    fireEvent.click(screen.getByRole("link", { name: "Compare plans" }));
    expect(onNavigate).toHaveBeenCalledTimes(1);
  });

  it("FUI[workspace.billing-compare:table] lists the catalog side by side, keeps the account's own price and marks the current plan", () => {
    renderPureUi(
      <BillingCatalogSurface
        copy={en}
        formatters={formatters}
        back={{ href: "/w/billing", onNavigate: vi.fn() }}
        state={{ status: "ready", data: catalog() }}
        contact="idle"
        onContactSales={vi.fn()}
        onRetry={vi.fn()}
      />,
    );
    const table = screen.getByRole("table", { name: "Compare plans" });
    expect(table.textContent).toContain("Free");
    expect(table.textContent).toContain("Enterprise");
    // The account is on revision 1 of Pro at 89,000; the catalog now lists 99,000.
    expect(table.textContent).toContain("89,000 VND");
    expect(table.textContent).toContain(
      "Now listed at 99,000 VND; your price stays",
    );
    expect(table.textContent).toContain("Contact sales");
    expect(table.textContent).toContain("Custom roles");
    expect(table.textContent).toContain("Not included");
    expect(screen.getAllByText("Current plan").length).toBeGreaterThan(0);
  });

  it("FUI[workspace.billing-compare:contact] sends the request once, then says when it was sent", () => {
    const onContactSales = vi.fn();
    const view = renderPureUi(
      <BillingCatalogSurface
        copy={en}
        formatters={formatters}
        back={{ href: "/w/billing", onNavigate: vi.fn() }}
        state={{ status: "ready", data: catalog() }}
        contact="idle"
        onContactSales={onContactSales}
        onRetry={vi.fn()}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: "Contact sales" }));
    expect(onContactSales).toHaveBeenCalledTimes(1);
    view.rerender(
      <BillingCatalogSurface
        copy={en}
        formatters={formatters}
        back={{ href: "/w/billing", onNavigate: vi.fn() }}
        state={{
          status: "ready",
          data: { ...catalog(), salesRequestedAt: "2026-12-10T03:00:00Z" },
        }}
        contact="idle"
        onContactSales={onContactSales}
        onRetry={vi.fn()}
      />,
    );
    expect(screen.queryByRole("button", { name: "Contact sales" })).toBeNull();
    expect(screen.getByRole("status").textContent).toContain("Request sent on");
  });

  it("FUI[workspace.billing-compare:subscribe] offers the checkout of a paid plan to an account on Free, once, and says where it stands", () => {
    const onSubscribe = vi.fn();
    const free = plan("free", "Free", 1, 0);
    const data = { ...catalog(), current: free };
    const view = renderPureUi(
      <BillingCatalogSurface
        copy={en}
        formatters={formatters}
        back={{ href: "/w/billing", onNavigate: vi.fn() }}
        state={{ status: "ready", data }}
        contact="idle"
        onContactSales={vi.fn()}
        checkout="idle"
        onSubscribe={onSubscribe}
        memberCount={5}
        onRetry={vi.fn()}
      />,
    );
    // The price is per member, so the total of the people in the account is said before the checkout.
    expect(
      screen.getByText("Members now: 5. Total: 495,000 VND per month"),
    ).toBeTruthy();
    // One button: the paid plan. Free is the current plan and Enterprise is contact sales.
    fireEvent.click(screen.getByRole("button", { name: "Subscribe" }));
    expect(onSubscribe).toHaveBeenCalledWith("pro");
    view.rerender(
      <BillingCatalogSurface
        copy={en}
        formatters={formatters}
        back={{ href: "/w/billing", onNavigate: vi.fn() }}
        state={{ status: "ready", data }}
        contact="idle"
        onContactSales={vi.fn()}
        checkout="pending"
        onSubscribe={onSubscribe}
        onRetry={vi.fn()}
      />,
    );
    const busy = screen.getByRole("button", { name: "Preparing checkout" });
    expect((busy as HTMLButtonElement).disabled).toBe(true);
    expect(screen.queryByRole("alert")).toBeNull();
    view.rerender(
      <BillingCatalogSurface
        copy={en}
        formatters={formatters}
        back={{ href: "/w/billing", onNavigate: vi.fn() }}
        state={{ status: "ready", data }}
        contact="idle"
        onContactSales={vi.fn()}
        checkout="unknown"
        onSubscribe={onSubscribe}
        onRetry={vi.fn()}
      />,
    );
    expect(screen.getByRole("alert").textContent).toContain(
      "did not confirm the checkout",
    );
  });

  it("FUI[workspace.billing-compare:no-subscribe] offers no checkout to an account already on a paid plan or without the page's checkout", () => {
    const view = renderPureUi(
      <BillingCatalogSurface
        copy={en}
        formatters={formatters}
        back={{ href: "/w/billing", onNavigate: vi.fn() }}
        state={{ status: "ready", data: catalog() }}
        contact="idle"
        onContactSales={vi.fn()}
        checkout="idle"
        onSubscribe={vi.fn()}
        onRetry={vi.fn()}
      />,
    );
    expect(screen.queryByRole("button", { name: "Subscribe" })).toBeNull();
    view.rerender(
      <BillingCatalogSurface
        copy={en}
        formatters={formatters}
        back={{ href: "/w/billing", onNavigate: vi.fn() }}
        state={{
          status: "ready",
          data: { ...catalog(), current: plan("free", "Free", 1, 0) },
        }}
        contact="idle"
        onContactSales={vi.fn()}
        onRetry={vi.fn()}
      />,
    );
    expect(screen.queryByRole("button", { name: "Subscribe" })).toBeNull();
  });

  it("FUI[workspace.billing-capabilities:portal] opens the billing portal from the plan card of a paid plan only, and says why it cannot", () => {
    const onOpen = vi.fn();
    const ready = {
      status: "ready" as const,
      data: [],
    };
    const view = renderPureUi(
      <BillingCapabilitiesSurface
        copy={en}
        state={ready}
        onRetry={vi.fn()}
        plan={{ currentCode: "pro", currentName: "Pro", priceAmount: 89000 }}
        portal={{ state: "idle", onOpen }}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: "Manage billing" }));
    expect(onOpen).toHaveBeenCalledTimes(1);
    view.rerender(
      <BillingCapabilitiesSurface
        copy={en}
        state={ready}
        onRetry={vi.fn()}
        plan={{ currentCode: "pro", currentName: "Pro", priceAmount: 89000 }}
        portal={{ state: "noCustomer", onOpen }}
      />,
    );
    expect(screen.getByRole("alert").textContent).toContain(
      "opens once the account has a subscription",
    );
    view.rerender(
      <BillingCapabilitiesSurface
        copy={en}
        state={ready}
        onRetry={vi.fn()}
        plan={{ currentCode: "free", currentName: "Free", priceAmount: 0 }}
        portal={{ state: "idle", onOpen }}
      />,
    );
    expect(screen.queryByRole("button", { name: "Manage billing" })).toBeNull();
  });

  it("FUI[workspace.billing-compare:states] says loading and error, and retries", () => {
    const onRetry = vi.fn();
    const view = renderPureUi(
      <BillingCatalogSurface
        copy={en}
        formatters={formatters}
        back={{ href: "/w/billing", onNavigate: vi.fn() }}
        state={{ status: "error" }}
        contact="idle"
        onContactSales={vi.fn()}
        onRetry={onRetry}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: "Try again" }));
    expect(onRetry).toHaveBeenCalledTimes(1);
    view.rerender(
      <BillingCatalogSurface
        copy={en}
        formatters={formatters}
        back={{ href: "/w/billing", onNavigate: vi.fn() }}
        state={{ status: "loading" }}
        contact="idle"
        onContactSales={vi.fn()}
        onRetry={onRetry}
      />,
    );
    expect(screen.getByRole("status").textContent).toBe("Loading the plans");
  });

  it("builds the columns from the catalog: the account's own revision replaces its family's newest, and a retired plan is added", () => {
    const data = catalog();
    expect(catalogColumns(data).map((p) => `${p.code}@${p.revision}`)).toEqual([
      "free@1",
      "pro@1",
      "enterprise@1",
    ]);
    const retired = { ...data, current: plan("legacy", "Legacy", 1, 10) };
    expect(catalogColumns(retired)[0]?.code).toBe("legacy");
    expect(catalogCapabilityCodes(catalogColumns(data))).toEqual([
      "MEMBER_SEAT",
      "STORAGE_GB",
      "CUSTOM_ROLES",
    ]);
  });

  it("names the workspace limit of a plan in both languages and lists it after the seats", () => {
    const data = {
      ...catalog(),
      current: plan("free", "Free", 1, 0, [
        { code: "WORKSPACE_COUNT", isUnlimited: false, limit: 1 },
        { code: "STORAGE_GB", isUnlimited: false, limit: 2 },
        { code: "MEMBER_SEAT", isUnlimited: false, limit: 10 },
      ]),
      plans: [],
    };
    expect(catalogCapabilityCodes(catalogColumns(data))).toEqual([
      "MEMBER_SEAT",
      "WORKSPACE_COUNT",
      "STORAGE_GB",
    ]);
    expect(en.billing.capabilities.WORKSPACE_COUNT).toBe("Workspaces");
    expect(copy.billing.capabilities.WORKSPACE_COUNT).toBe("Workspace");
  });

  it("names every limit a plan can carry in both languages, so no raw code reaches the page", () => {
    const codes = [
      ...readFileSync(
        "../backend/src/Notrelix.Application/Features/Billing/Public/Facts/IBillingCapabilityFacts.cs",
        "utf8",
      ).matchAll(/public const string \w+ = "([A-Z_]+)";/g),
    ].map((match) => match[1]!);
    expect(codes.length).toBeGreaterThan(0);
    for (const words of [en, copy])
      expect(Object.keys(words.billing.capabilities).sort()).toEqual(
        [...codes].sort(),
      );
  });

  it("FUI[workspace.work-report:report] draws the figures, the status split, the assignees and the weekly bars", () => {
    renderPureUi(
      <WorkReportSurface
        copy={en}
        onRetry={vi.fn()}
        onBoard={vi.fn()}
        onSpace={vi.fn()}
        onWeeks={vi.fn()}
        scope={{ boards: [], boardId: null, spaceId: null, weeks: 8 }}
        state={{
          status: "ready",
          data: {
            total: 10,
            open: 6,
            done: 4,
            overdue: 2,
            byStatus: [
              {
                optionId: null,
                name: null,
                color: null,
                category: "Todo",
                count: 6,
              },
              {
                optionId: null,
                name: null,
                color: null,
                category: "Done",
                count: 4,
              },
            ],
            byAssignee: [
              { userId: "u", name: "An", items: 7, open: 4, overdue: 2 },
              { userId: null, name: null, items: 3, open: 2, overdue: 0 },
            ],
            completedPerWeek: [
              { weekStart: "2026-10-12T00:00:00.000Z", completed: 3 },
              { weekStart: "2026-10-19T00:00:00.000Z", completed: 1 },
            ],
            averageCompletionSeconds: 2 * 86_400,
            generatedAt: "2026-12-06T03:51:00.000Z",
          },
        }}
      />,
    );
    expect(
      screen.getByText(
        "Figures counted live at 06/12 03:51 UTC. Weeks start on Monday at 00:00 UTC.",
      ),
    ).toBeTruthy();
    expect(screen.getByText("2 days")).toBeTruthy();
    expect(screen.getByRole("meter", { name: "To do" })).toBeTruthy();
    expect(screen.getByText("7 items, 2 overdue")).toBeTruthy();
    expect(screen.getByText("Unassigned")).toBeTruthy();
    expect(screen.getByLabelText("Week of 12/10: 3 finished")).toBeTruthy();
  });

  it("narrows the work report to a person the caller may list, and shows no person filter to one who may not", () => {
    const onPerson = vi.fn();
    const props = {
      copy: en,
      onRetry: vi.fn(),
      onBoard: vi.fn(),
      onSpace: vi.fn(),
      onWeeks: vi.fn(),
      onPerson,
      state: { status: "loading" } as const,
    };
    const view = renderPureUi(
      <WorkReportSurface
        {...props}
        scope={{
          boards: [],
          boardId: null,
          spaceId: null,
          weeks: 8,
          people: [{ id: "u1", name: "An Nguyen" }],
          personId: null,
        }}
      />,
    );
    choose(screen.getByLabelText("Person"), "An Nguyen");
    expect(onPerson).toHaveBeenCalledWith("u1");
    view.rerender(
      <WorkReportSurface
        {...props}
        scope={{ boards: [], boardId: null, spaceId: null, weeks: 8 }}
      />,
    );
    expect(screen.queryByLabelText("Person")).toBeNull();
  });

  it("FUI[workspace.work-report:scope] narrows by board and, for people who may, by department", () => {
    const onBoard = vi.fn();
    const onSpace = vi.fn();
    const onWeeks = vi.fn();
    const view = renderPureUi(
      <WorkReportSurface
        copy={en}
        onRetry={vi.fn()}
        onBoard={onBoard}
        onSpace={onSpace}
        onWeeks={onWeeks}
        scope={{
          boards: [{ id: "b1", title: "Roadmap" }],
          boardId: null,
          spaces: [{ id: "s1", name: "Engineering" }],
          spaceId: null,
          weeks: 8,
        }}
        state={{ status: "loading" }}
      />,
    );
    choose(screen.getByLabelText("Board"), "Roadmap");
    expect(onBoard).toHaveBeenCalledWith("b1");
    choose(screen.getByLabelText("Space"), "Engineering");
    expect(onSpace).toHaveBeenCalledWith("s1");
    choose(screen.getByLabelText("Period"), "Last 26 weeks");
    expect(onWeeks).toHaveBeenCalledWith(26);
    view.rerender(
      <WorkReportSurface
        copy={en}
        onRetry={vi.fn()}
        onBoard={onBoard}
        onSpace={onSpace}
        onWeeks={onWeeks}
        scope={{ boards: [], boardId: null, spaceId: null, weeks: 8 }}
        state={{ status: "forbidden" }}
      />,
    );
    expect(screen.queryByLabelText("Space")).toBeNull();
    expect(screen.getByText("This report is not open to you")).toBeTruthy();
  });

  it("FUI[workspace.work-report:empty] says so when no readable board has items, and still states the week rule", () => {
    renderPureUi(
      <WorkReportSurface
        copy={en}
        onRetry={vi.fn()}
        onBoard={vi.fn()}
        onSpace={vi.fn()}
        onWeeks={vi.fn()}
        scope={{ boards: [], boardId: null, spaceId: null, weeks: 8 }}
        state={{
          status: "ready",
          data: {
            total: 0,
            open: 0,
            done: 0,
            overdue: 0,
            byStatus: [],
            byAssignee: [],
            completedPerWeek: [],
            averageCompletionSeconds: null,
            generatedAt: null,
          },
        }}
      />,
    );
    expect(
      screen.getByText("There are no items to report on yet."),
    ).toBeTruthy();
    expect(screen.queryByRole("meter")).toBeNull();
    expect(
      screen.getByText("Weeks start on Monday at 00:00 UTC."),
    ).toBeTruthy();
  });

  it("FUI[workspace.work-report:error] shows a failed load as an alert with a retry, and loading as a status", () => {
    const onRetry = vi.fn();
    const view = renderPureUi(
      <WorkReportSurface
        copy={en}
        onRetry={onRetry}
        onBoard={vi.fn()}
        onSpace={vi.fn()}
        onWeeks={vi.fn()}
        scope={{ boards: [], boardId: null, spaceId: null, weeks: 8 }}
        state={{ status: "loading" }}
      />,
    );
    expect(screen.getByRole("status").textContent).toBe("Loading the report");
    view.rerender(
      <WorkReportSurface
        copy={en}
        onRetry={onRetry}
        onBoard={vi.fn()}
        onSpace={vi.fn()}
        onWeeks={vi.fn()}
        scope={{ boards: [], boardId: null, spaceId: null, weeks: 8 }}
        state={{ status: "error" }}
      />,
    );
    expect(screen.getByRole("alert").textContent).toContain(
      "The report could not be loaded.",
    );
    fireEvent.click(screen.getByRole("button", { name: "Try again" }));
    expect(onRetry).toHaveBeenCalledTimes(1);
  });
});
