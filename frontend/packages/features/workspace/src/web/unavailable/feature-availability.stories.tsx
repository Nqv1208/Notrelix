import type { Meta, StoryObj } from "@storybook/react";

import {
  BILLING_FIXTURE_COPY,
  BILLING_FIXTURE_FORMATTERS,
  BILLING_FIXTURE_OVERDUE,
  BILLING_FIXTURE_SUBSCRIPTION,
} from "../../verification/workspace-billing-fixtures";
import { BillingCapabilitiesSurface } from "../billing/billing-capabilities-surface";
import { BillingOverdueBanner } from "../billing/billing-past-due-banner";
import {
  BillingSubscriptionSurface,
  type BillingSubscriptionDto,
} from "../billing/billing-subscription-surface";
import { WorkReportSurface } from "../reports/work-report-surface";
import { vi as copy } from "./feature-availability.copy";
import { FeatureUnavailableSurface } from "./feature-unavailable-surface";

/** Pages whose backend is not available yet, and the billing capabilities page, content area only. */
const meta: Meta = {
  title: "Workspace/Feature availability",
  parameters: { layout: "fullscreen" },
};
export default meta;
type Story = StoryObj;

const noop = () => undefined;
const Page = ({ children }: { children: React.ReactNode }) => (
  <div className="w-296 bg-background p-7">{children}</div>
);

export const IntegrationsUnavailable: Story = {
  render: () => (
    <Page>
      <FeatureUnavailableSurface copy={copy} feature="integrations" />
    </Page>
  ),
  tags: ["fui-surface--workspace.feature-unavailable", "fui-state--Default"],
};

export const ReportsUnavailable: Story = {
  render: () => (
    <Page>
      <FeatureUnavailableSurface copy={copy} feature="reports" />
    </Page>
  ),
  tags: ["fui-surface--workspace.feature-unavailable", "fui-state--Default"],
};

const capabilities = (
  state: Parameters<typeof BillingCapabilitiesSurface>[0]["state"],
) => (
  <Page>
    <BillingCapabilitiesSurface copy={copy} state={state} onRetry={noop} />
  </Page>
);

export const CapabilitiesDefault: Story = {
  render: () =>
    capabilities({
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
    }),
  tags: ["fui-surface--workspace.billing-capabilities", "fui-state--Default"],
};
export const CapabilitiesLoading: Story = {
  render: () => capabilities({ status: "loading" }),
  tags: ["fui-surface--workspace.billing-capabilities", "fui-state--Loading"],
};
export const CapabilitiesError: Story = {
  render: () => capabilities({ status: "error" }),
  tags: ["fui-surface--workspace.billing-capabilities", "fui-state--Error"],
};
export const CapabilitiesForbidden: Story = {
  render: () => capabilities({ status: "forbidden" }),
  tags: [
    "fui-surface--workspace.billing-capabilities",
    "fui-state--PermissionLimited",
  ],
};
export const CapabilitiesEdgeData: Story = {
  render: () =>
    capabilities({
      status: "ready",
      data: [
        {
          code: "AUTOMATION_RULE",
          isGranted: true,
          isUnlimited: true,
          limit: null,
          used: 7,
          remaining: null,
        },
        {
          code: "SOMETHING_ELSE",
          isGranted: false,
          isUnlimited: false,
          limit: null,
          used: 0,
          remaining: null,
        },
      ],
    }),
  tags: ["fui-surface--workspace.billing-capabilities", "fui-state--EdgeData"],
};

export const CapabilitiesWithPlan: Story = {
  render: () => (
    <Page>
      <BillingCapabilitiesSurface
        copy={copy}
        onRetry={noop}
        plan={{ currentCode: "pro", currentName: "Pro" }}
        state={{
          status: "ready",
          data: [
            {
              code: "AUTOMATION_RULE",
              isGranted: true,
              isUnlimited: false,
              limit: 100,
              used: 12,
              remaining: 88,
            },
            {
              code: "MEMBER_SEAT",
              isGranted: true,
              isUnlimited: false,
              limit: 500,
              used: 86,
              remaining: 414,
            },
            {
              code: "GUEST_SEAT",
              isGranted: true,
              isUnlimited: false,
              limit: 200,
              used: 4,
              remaining: 196,
            },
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
      />
    </Page>
  ),
  tags: ["fui-surface--workspace.billing-capabilities", "fui-state--Default"],
};

/** The page of an account on Pro: its subscription, and what waits for attention above it. */
const standing = (
  subscription: BillingSubscriptionDto,
  change: Parameters<typeof BillingSubscriptionSurface>[0]["change"] = "idle",
) => (
  <div className="w-full max-w-296 bg-background p-7 max-md:p-4">
    <BillingCapabilitiesSurface
      copy={copy}
      onRetry={noop}
      plan={{ currentCode: "pro", currentName: "Pro" }}
      state={{
        status: "ready",
        data: [
          {
            code: "MEMBER_SEAT",
            isGranted: true,
            isUnlimited: false,
            limit: 500,
            used: 86,
            remaining: 414,
          },
        ],
      }}
      notice={
        subscription.overdue ? (
          <BillingOverdueBanner
            copy={BILLING_FIXTURE_COPY}
            formatters={BILLING_FIXTURE_FORMATTERS}
            overdue={subscription.overdue}
            canManage={subscription.cancellation.canManage}
            payment={{ state: "idle", actionUrl: null, onPay: noop }}
            card={{ opening: false, onChange: noop }}
          />
        ) : undefined
      }
      subscription={
        <BillingSubscriptionSurface
          lowerPlanLink={(code) => ({
            href: `?plan=${code}`,
            onNavigate: () => {},
          })}
          onKeepPlan={() => {}}
          money="{{amount}} VND"
          copy={BILLING_FIXTURE_COPY.subscription}
          formatters={BILLING_FIXTURE_FORMATTERS}
          state={{ status: "ready", data: subscription }}
          trial="idle"
          onStartTrial={noop}
          change={change}
          onCancel={noop}
          onKeep={noop}
          endPreview={{ status: "loading" }}
          onAskEnd={noop}
          onRetry={noop}
        />
      }
    />
  </div>
);
const CAPABILITIES_TAGS = [
  "fui-surface--workspace.billing-capabilities",
  "fui-state--Default",
];
const PAST_DUE: BillingSubscriptionDto = {
  ...BILLING_FIXTURE_SUBSCRIPTION,
  status: "PastDue",
  paymentFailing: true,
  overdue: BILLING_FIXTURE_OVERDUE,
};
const READER = {
  ...BILLING_FIXTURE_SUBSCRIPTION.cancellation,
  canManage: false,
  canCancel: false,
};

/** A payment is overdue: what stops, until when nothing does, and the two ways to settle it. */
export const StandingOverdue: Story = {
  render: () => standing(PAST_DUE),
  tags: CAPABILITIES_TAGS,
};
/** The grace is over and the reader may not pay: who can. */
export const StandingOverdueReadOnly: Story = {
  render: () =>
    standing({
      ...PAST_DUE,
      cancellation: READER,
      overdue: { ...BILLING_FIXTURE_OVERDUE, newMembersRefused: true },
    }),
  tags: CAPABILITIES_TAGS,
};
export const StandingCanCancel: Story = {
  render: () => standing(BILLING_FIXTURE_SUBSCRIPTION),
  tags: CAPABILITIES_TAGS,
};
export const StandingCancelWaiting: Story = {
  render: () =>
    standing({
      ...BILLING_FIXTURE_SUBSCRIPTION,
      cancellation: {
        ...BILLING_FIXTURE_SUBSCRIPTION.cancellation,
        canCancel: false,
        pendingChange: "Cancel",
      },
    }),
  tags: CAPABILITIES_TAGS,
};
export const StandingCancelFailed: Story = {
  render: () => standing(BILLING_FIXTURE_SUBSCRIPTION, "failed"),
  tags: CAPABILITIES_TAGS,
};
export const StandingCancelScheduled: Story = {
  render: () =>
    standing({
      ...BILLING_FIXTURE_SUBSCRIPTION,
      cancelAtPeriodEnd: true,
      nextChange: { kind: "Cancels", at: "2026-11-01T00:00:00Z" },
      cancellation: {
        ...BILLING_FIXTURE_SUBSCRIPTION.cancellation,
        canCancel: false,
        canResume: true,
      },
    }),
  tags: CAPABILITIES_TAGS,
};

const REPORT = {
  total: 42,
  open: 27,
  done: 15,
  overdue: 4,
  byStatus: [
    { optionId: null, name: null, color: null, category: "Todo", count: 12 },
    {
      optionId: null,
      name: null,
      color: null,
      category: "InProgress",
      count: 11,
    },
    { optionId: null, name: null, color: null, category: "Review", count: 4 },
    { optionId: null, name: null, color: null, category: "Done", count: 15 },
  ],
  byAssignee: [
    { userId: "u1", name: "Minh Anh", items: 18, open: 11, overdue: 3 },
    { userId: "u2", name: "Quốc Hưng", items: 14, open: 9, overdue: 1 },
    { userId: null, name: null, items: 10, open: 7, overdue: 0 },
  ],
  completedPerWeek: [2, 3, 1, 4, 2, 0, 5, 3].map((completed, i) => ({
    weekStart: new Date(Date.UTC(2026, 8, 7 + i * 7)).toISOString(),
    completed,
  })),
  averageCompletionSeconds: 4.5 * 86_400,
  generatedAt: "2026-12-06T03:51:00.000Z",
};
const scope = {
  boards: [
    { id: "b1", title: "Roadmap" },
    { id: "b2", title: "Vận hành" },
  ],
  boardId: null,
  spaces: [{ id: "s1", name: "Phòng Công nghệ" }],
  spaceId: null,
  weeks: 8,
};
const workReport = (
  state: Parameters<typeof WorkReportSurface>[0]["state"],
) => (
  <Page>
    <WorkReportSurface
      copy={copy}
      state={state}
      scope={scope}
      onBoard={noop}
      onSpace={noop}
      onWeeks={noop}
      onRetry={noop}
    />
  </Page>
);

export const WorkReportDefault: Story = {
  render: () => workReport({ status: "ready", data: REPORT }),
  tags: ["fui-surface--workspace.work-report", "fui-state--Default"],
};
export const WorkReportLoading: Story = {
  render: () => workReport({ status: "loading" }),
  tags: ["fui-surface--workspace.work-report", "fui-state--Loading"],
};
export const WorkReportError: Story = {
  render: () => workReport({ status: "error" }),
  tags: ["fui-surface--workspace.work-report", "fui-state--Error"],
};
export const WorkReportEmpty: Story = {
  render: () =>
    workReport({
      status: "ready",
      data: {
        ...REPORT,
        total: 0,
        open: 0,
        done: 0,
        overdue: 0,
        byAssignee: [],
        averageCompletionSeconds: null,
      },
    }),
  tags: ["fui-surface--workspace.work-report", "fui-state--Empty"],
};
export const WorkReportForbidden: Story = {
  render: () => workReport({ status: "forbidden" }),
  tags: ["fui-surface--workspace.work-report", "fui-state--PermissionLimited"],
};
