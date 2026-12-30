import { expect, test, type Page } from "@playwright/test";
import { freshMember } from "./support/fresh-person";
import {
  deliver,
  invoiceObject,
  linkProviderCustomer,
  providerId,
  subscriptionObject,
} from "./support/payment-provider";
import { apiRead, apiWrite, realUsers, signIn } from "./support/real-session";
import { createOwnedWorkspace, invitationsOf } from "./support/real-workspace";

test.use({ viewport: { width: 1440, height: 900 } });
// Stored provider messages are applied by a worker that runs every 30 seconds.
test.setTimeout(420_000);
const APPLIED = 75_000;
// A first message can park while the new account is still being set up; the worker then waits 30 s, then 60 s, more.
const FIRST_APPLIED = 180_000;
const DAY = 86_400;

interface Subscription {
  readonly status: string;
  readonly version: number;
}

/** An account of its own whose Pro subscription the provider bills since `startedAt`. */
async function paidAccount(page: Page, label: string, startedAt: number) {
  const member = await freshMember(page, label);
  const { accountId } = await apiRead<{ accountId: string }>(
    page,
    "/auth/bootstrap",
  );
  const customer = providerId("cus");
  const id = providerId("sub");
  linkProviderCustomer(accountId, customer);
  const period = {
    id,
    customer,
    periodStart: startedAt,
    periodEnd: startedAt + 30 * DAY,
  };
  expect(
    await deliver(page, {
      type: "customer.subscription.created",
      createdAt: startedAt,
      object: subscriptionObject(period),
    }),
  ).toBe(200);
  const read = () =>
    apiRead<Subscription>(
      page,
      `/workspaces/${member.workspaceId}/billing/subscription`,
    );
  await expect
    .poll(
      async () =>
        (
          await apiRead<{ planCode: string }>(
            page,
            `/workspaces/${member.workspaceId}/billing/subscription`,
          )
        ).planCode,
      { timeout: FIRST_APPLIED },
    )
    .toBe("pro");
  return { ...member, customer, subscription: id, period, read };
}

/** Reads the page again until the worker applied the last message. */
async function eventually(page: Page, check: () => Promise<void>) {
  await expect(async () => {
    await page.reload();
    await check();
  }).toPass({ timeout: APPLIED });
}

test("an overdue payment names its invoice, stops new people only, and lets them in again once it is paid", async ({
  page,
  browser,
}) => {
  const now = Math.floor(Date.now() / 1000);
  const failedAt = now - 20 * DAY;
  const account = await paidAccount(page, "Overdue", failedAt - 60);
  const billing = `/workspaces/${account.workspaceId}/billing`;
  const invoice = {
    id: providerId("in"),
    number: `NTX-O-${now}`,
    customer: account.customer,
    subscription: account.subscription,
    issuedAt: failedAt,
  };
  expect(
    await deliver(page, {
      type: "invoice.payment_failed",
      createdAt: failedAt,
      object: invoiceObject({ ...invoice, status: "open", attempts: 1 }),
    }),
  ).toBe(200);

  // The banner names the invoice and what stopped. The stack has no provider key, so the payment cannot be sent, and it says so.
  await page.goto(billing);
  const banner = page.getByRole("status", {
    name: `Invoice ${invoice.number} is overdue`,
  });
  await eventually(page, () =>
    expect(banner).toContainText(/no new members or guests can join/, {
      timeout: 3_000,
    }),
  );
  await expect(banner).toContainText("1,068,000");
  await banner.getByRole("button", { name: "Pay now" }).click();
  await expect(banner).toContainText("The payment could not be sent", {
    timeout: APPLIED,
  });

  // Somebody invited now cannot join and is not told about the money; whoever is in keeps working.
  const guest = await (await browser.newContext()).newPage();
  try {
    const invitee = await freshMember(guest, "Invitee");
    expect(
      (
        await apiWrite(
          page,
          "POST",
          `/workspaces/${account.workspaceId}/members`,
          {
            email: invitee.email,
            role: "Member",
          },
        )
      ).status,
    ).toBe(201);
    const pending = async () =>
      (await invitationsOf(page, account.workspaceId)).find(
        (row) => row.email.toLowerCase() === invitee.email.toLowerCase(),
      );
    const invitation = (await pending())!;
    const accept = () =>
      apiWrite<{ detail?: string; planReason?: string }>(
        guest,
        "POST",
        `/invitations/${invitation.id}/accept`,
      );
    const refused = await accept();
    expect(refused.status).toBeGreaterThanOrEqual(400);
    const words = JSON.stringify(refused.data);
    expect(words).toContain("not taking new people right now");
    expect(words).not.toMatch(/overdue|payment|invoice/i);
    expect(refused.data?.planReason).toBe("on_hold");
    expect((await pending())!.status).toBe("Pending");
    const board = await apiWrite(
      page,
      "POST",
      `/workspaces/${account.workspaceId}/boards`,
      { title: "Work goes on", visibility: "Workspace" },
    );
    expect(board.status, "work goes on while overdue").toBeLessThan(300);

    // The provider reports the payment, twice: the banner goes and the same invitation works.
    const paid = {
      id: providerId("evt"),
      type: "invoice.paid",
      object: invoiceObject({ ...invoice, status: "paid", attempts: 2 }),
    };
    expect(await deliver(page, paid)).toBe(200);
    expect(await deliver(page, paid)).toBe(200);
    // The worker applies the event first: a page that is still loading shows no banner either.
    await expect
      .poll(async () => (await account.read()).status, { timeout: APPLIED })
      .toBe("Active");
    await eventually(page, async () => {
      await expect(
        page.getByRole("list", { name: "Capabilities granted by billing" }),
      ).toBeVisible({ timeout: 3_000 });
      await expect(banner).toHaveCount(0);
    });
    expect((await accept()).status).toBeLessThan(300);
  } finally {
    await guest.context().close();
  }
});

test("a plan ends at the period end only when the provider says so, can be kept until then, and takes no data with it", async ({
  page,
  browser,
}) => {
  const now = Math.floor(Date.now() / 1000);
  const account = await paidAccount(page, "Leaver", now - 60);
  const billing = `/workspaces/${account.workspaceId}/billing`;
  const board = await apiWrite<string | { id: string }>(
    page,
    "POST",
    `/workspaces/${account.workspaceId}/boards`,
    { title: "Stays after the plan", visibility: "Workspace" },
  );
  expect(board.status).toBeLessThan(300);
  const report = (cancelAtPeriodEnd: boolean) =>
    deliver(page, {
      type: "customer.subscription.updated",
      object: subscriptionObject({ ...account.period, cancelAtPeriodEnd }),
    });

  // The stack has no provider key: the request is refused by nobody but reaches nobody either, and the plan stays as it is.
  await page.goto(billing);
  await page.getByRole("button", { name: "Cancel subscription" }).click();
  await expect(page.getByText(/Boards, documents, files and/)).toBeVisible();
  // Before the decision the page says what will not fit: nothing yet, and one workspace too many once there is a second.
  await expect(
    page.getByText("What the account uses today fits the Free plan."),
  ).toBeVisible();
  await page.getByRole("button", { name: "Not now" }).click();
  const second = await createOwnedWorkspace(page, `Second ${now}`);
  // Six rules switched on, one more than Free holds: the sixth is the one listed as over.
  const boardId = typeof board.data === "string" ? board.data : board.data!.id;
  const { lists } = await apiRead<{ lists: { id: string }[] }>(
    page,
    `/boards/${boardId}/full`,
  );
  const rules = `/workspaces/${account.workspaceId}/automations`;
  for (let index = 1; index <= 6; index++) {
    const made = await apiWrite<string>(page, "POST", rules, {
      name: `Rule number ${index}`,
      boardId,
      triggerEvent: "ItemCreated",
      triggerConfiguration: "{}",
      actions: [
        {
          type: "MoveItem",
          configuration: JSON.stringify({ targetGroupId: lists[1]!.id }),
        },
      ],
    });
    expect(made.status, `create rule ${index}`).toBeLessThan(300);
    const { version } = (
      await apiRead<{ id: string; version: number }[]>(
        page,
        `${rules}?boardId=${boardId}`,
      )
    ).find((rule) => rule.id === made.data)!;
    expect(
      (
        await apiWrite(page, "PATCH", `${rules}/${made.data}/enabled`, {
          isEnabled: true,
          boardId,
          expectedVersion: version,
        })
      ).status,
      `switch rule ${index} on`,
    ).toBeLessThan(300);
  }
  await page.getByRole("button", { name: "Cancel subscription" }).click();
  await expect(page.getByText("2 workspaces, Free allows 1")).toBeVisible();
  await expect(page.getByText(second.name, { exact: true })).toBeVisible();
  await expect(
    page.getByText("6 automation rules, Free allows 5"),
  ).toBeVisible();
  await expect(page.getByText("Rule number 6", { exact: true })).toBeVisible();
  await expect(page.getByText("Rule number 1", { exact: true })).toHaveCount(0);
  await page.getByRole("button", { name: "Cancel the plan" }).click();
  await expect(
    page.getByText(/The payment provider did not take the request/),
  ).toBeVisible({ timeout: APPLIED });
  await expect(
    page.getByRole("button", { name: "Cancel the plan" }),
    "the question stays open for another try",
  ).toBeEnabled();

  // The provider's own report schedules the end, and its next one takes it back.
  expect(await report(true)).toBe(200);
  const keep = page.getByRole("button", { name: "Keep the Pro plan" });
  await eventually(page, () => expect(keep).toBeVisible({ timeout: 3_000 }));
  await expect(
    page.getByText(/^Pro ends on .+ nothing is deleted/),
  ).toBeVisible();
  expect(await report(false)).toBe(200);
  await eventually(page, () =>
    expect(
      page.getByRole("button", { name: "Cancel subscription" }),
    ).toBeVisible({ timeout: 3_000 }),
  );

  // Another account's owner gets the answer an unknown workspace gets, and changes nothing.
  const other = await (await browser.newContext()).newPage();
  try {
    await signIn(other, realUsers.admin);
    const { version } = await account.read();
    const ask = (workspaceId: string) =>
      apiWrite(
        other,
        "POST",
        `/workspaces/${workspaceId}/billing/subscription/cancel`,
        { operationId: crypto.randomUUID(), expectedVersion: version },
      );
    const here = await ask(account.workspaceId);
    expect(here.status).toBeGreaterThanOrEqual(403);
    expect(here.status).toBe((await ask(crypto.randomUUID())).status);
    expect((await account.read()).version).toBe(version);
  } finally {
    await other.context().close();
  }

  // The end, reported twice: Free limits, and the work is still there.
  const ended = {
    id: providerId("evt"),
    type: "customer.subscription.deleted",
    object: subscriptionObject({ ...account.period, status: "canceled" }),
  };
  expect(await deliver(page, ended)).toBe(200);
  expect(await deliver(page, ended)).toBe(200);
  await eventually(page, () =>
    expect(
      page
        .getByRole("list", { name: "Capabilities granted by billing" })
        .getByText(/^\d+ of 10 used$/),
    ).toBeVisible({ timeout: 3_000 }),
  );
  await expect(
    page.getByRole("button", { name: "Cancel subscription" }),
  ).toHaveCount(0);
  expect(
    (await apiRead<{ title: string }>(page, `/boards/${boardId}`)).title,
  ).toBe("Stays after the plan");
});
