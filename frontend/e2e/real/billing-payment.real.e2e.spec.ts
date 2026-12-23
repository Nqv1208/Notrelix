import { expect, test } from "@playwright/test";
import { freshMember } from "./support/fresh-person";
import {
  deliver,
  invoiceObject,
  linkProviderCustomer,
  PRO_PRICE,
  providerId,
} from "./support/payment-provider";
import {
  apiRead,
  findWorkspace,
  realUsers,
  signIn,
} from "./support/real-session";

test.use({ viewport: { width: 1440, height: 900 } });
// Stored provider messages are applied by a worker that runs every 30 seconds.
test.setTimeout(240_000);
const APPLIED = 75_000;

test("the account moves to Pro only once the provider's signed message arrives, and its invoices are listed, paid once and private", async ({
  page,
  browser,
}) => {
  const member = await freshMember(page, "Payer");
  const billing = `/workspaces/${member.workspaceId}/billing`;
  const { accountId } = await apiRead<{ accountId: string }>(
    page,
    "/auth/bootstrap",
  );
  const customer = providerId("cus");
  const subscription = providerId("sub");
  linkProviderCustomer(accountId, customer);
  const now = Math.floor(Date.now() / 1000);
  const activated = {
    type: "customer.subscription.created",
    object: {
      object: "subscription",
      id: subscription,
      customer,
      status: "active",
      cancel_at_period_end: false,
      items: { data: [{ price: { id: PRO_PRICE } }] },
      current_period_start: now,
      current_period_end: now + 30 * 86_400,
    },
  };

  // Back from the provider's page: the return address alone changes nothing, and the page says it waits.
  await page.goto(`${billing}?checkout=success`);
  const limits = page.getByRole("list", {
    name: "Capabilities granted by billing",
  });
  await expect(limits.getByText(/^\d+ of 10 used$/)).toBeVisible();
  await expect(
    page.getByText(/^Payment received\. The plan changes as soon as/),
  ).toBeVisible();

  // A message somebody else signed is refused, and the plan stays Free.
  expect(await deliver(page, activated, "not-the-secret")).toBe(400);
  await expect(limits.getByText(/^\d+ of 10 used$/)).toBeVisible();

  // The provider's own message moves the plan; the open page follows without a reload.
  expect(await deliver(page, activated)).toBe(200);
  await expect(
    page.getByText("The Pro plan is active. Its limits apply now."),
  ).toBeVisible({ timeout: APPLIED });
  await expect(limits.getByText(/^\d+ of 500 used$/)).toBeVisible();

  // One settled invoice, delivered twice, and one whose payment failed.
  const paid = { id: providerId("in"), number: `NTX-P-${now}` };
  const failed = { id: providerId("in"), number: `NTX-F-${now}` };
  const settled = {
    id: providerId("evt"),
    type: "invoice.paid",
    object: invoiceObject({
      ...paid,
      customer,
      subscription,
      status: "paid",
      attempts: 1,
    }),
  };
  expect(await deliver(page, settled)).toBe(200);
  expect(await deliver(page, settled)).toBe(200);
  expect(
    await deliver(page, {
      type: "invoice.payment_failed",
      object: invoiceObject({
        ...failed,
        customer,
        subscription,
        status: "open",
        attempts: 1,
      }),
    }),
  ).toBe(200);

  await page.getByRole("link", { name: "Invoices", exact: true }).click();
  await expect(async () => {
    await page.reload();
    await expect(page.getByText(paid.number)).toBeVisible({ timeout: 3_000 });
    await expect(page.getByText(failed.number).first()).toBeVisible({
      timeout: 3_000,
    });
  }).toPass({ timeout: APPLIED });
  const list = page.getByRole("table", { name: "Invoices" });
  await expect(
    list.getByRole("row").filter({ hasText: paid.number }),
  ).toHaveCount(1);
  await list.getByRole("link", { name: paid.number }).click();
  await expect(
    page.getByRole("table", { name: `Amounts of invoice ${paid.number}` }),
  ).toContainText("1,068,000");
  await expect(page.getByRole("button", { name: "Pay now" })).toHaveCount(0);

  // The stack has no provider key, so an attempt cannot be sent: the page says so and the invoice is not shown as paid.
  await list.getByRole("link", { name: failed.number }).click();
  await expect(page.getByText(/The last payment failed on/)).toBeVisible();
  await page.getByRole("button", { name: "Pay now" }).click();
  await expect(page.getByText(/The payment could not be sent/)).toBeVisible({
    timeout: APPLIED,
  });
  await expect(
    list.getByRole("row").filter({ hasText: failed.number }),
  ).toContainText("Payment failed");

  // Another account's owner gets the answer an unknown invoice gets.
  const invoiceId = new URL(page.url()).searchParams.get("invoice")!;
  const other = await (await browser.newContext()).newPage();
  try {
    await signIn(other, realUsers.admin);
    const workspace = await findWorkspace(other, "Workspace 1");
    await other.goto(
      `/workspaces/${workspace.id}/billing?view=invoices&invoice=${invoiceId}`,
    );
    await expect(other.getByText("That invoice does not exist.")).toBeVisible();
    await expect(other.getByText(failed.number)).toHaveCount(0);
  } finally {
    await other.context().close();
  }
});
