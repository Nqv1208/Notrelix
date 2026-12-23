import { execFileSync } from "node:child_process";
import { createHmac, randomUUID } from "node:crypto";
import type { Page } from "@playwright/test";

/** The price the stack maps to the Pro plan (`docker-compose.real-e2e.override.yml`). */
export const PRO_PRICE = "price_real_e2e_pro";

const webhookUrl = `${new URL(process.env.VITE_API_URL ?? "http://127.0.0.1:58000/api/v1").origin}/api/v1/billing/webhooks/stripe`;

/** Provider ids are letters, digits and underscores. */
export const providerId = (prefix: string) =>
  `${prefix}_${randomUUID().replace(/-/g, "")}`;

/** A message of the provider, as it would send it: the bytes and the signature over them. */
export async function deliver(
  page: Page,
  event: { type: string; object: Record<string, unknown>; id?: string },
  secret: string = process.env.REAL_E2E_STRIPE_WEBHOOK_SECRET ?? "",
): Promise<number> {
  const now = Math.floor(Date.now() / 1000);
  const body = JSON.stringify({
    id: event.id ?? providerId("evt"),
    object: "event",
    type: event.type,
    created: now,
    data: { object: event.object },
  });
  const signature = createHmac("sha256", secret)
    .update(`${now}.${body}`)
    .digest("hex");
  const response = await page.request.post(webhookUrl, {
    headers: {
      "Content-Type": "application/json",
      "Stripe-Signature": `t=${now},v1=${signature}`,
    },
    data: Buffer.from(body, "utf8"),
  });
  return response.status();
}

/**
 * Links the account to a customer of the provider. The backend creates this link itself in the call that opens the checkout;
 * the stack has no provider key, so the harness writes the one row that call would have left behind.
 */
export function linkProviderCustomer(accountId: string, customerId: string) {
  if (!/^[0-9a-f-]{36}$/i.test(accountId) || !/^cus_\w+$/.test(customerId))
    throw new Error("Unexpected id");
  execFileSync("docker", [
    "exec",
    "notrelix-fe-real-e2e-postgres",
    "psql",
    "-U",
    "postgres",
    "-d",
    "notrelix_real_e2e",
    "-v",
    "ON_ERROR_STOP=1",
    "-c",
    `INSERT INTO billing.billing_customers (id, account_id, provider_customer_id, status, created_at)
     VALUES (gen_random_uuid(), '${accountId}', '${customerId}', 'Active', now())`,
  ]);
}

/** The `invoice` object of a provider message, for one month of Pro. */
export function invoiceObject(facts: {
  id: string;
  number: string;
  customer: string;
  subscription: string;
  status: "open" | "paid";
  attempts: number;
}) {
  const now = Math.floor(Date.now() / 1000);
  const amount = 1_068_000;
  return {
    object: "invoice",
    id: facts.id,
    number: facts.number,
    customer: facts.customer,
    customer_name: "Real E2E Co",
    status: facts.status,
    currency: "vnd",
    created: now,
    attempt_count: facts.attempts,
    subtotal: amount,
    total: amount,
    amount_due: amount,
    status_transitions: {
      finalized_at: now,
      paid_at: facts.status === "paid" ? now : null,
    },
    parent: { subscription_details: { subscription: facts.subscription } },
    lines: {
      has_more: false,
      data: [
        {
          amount,
          description: "12 members on Pro",
          quantity: 12,
          pricing: { unit_amount_decimal: "89000" },
          period: { start: now, end: now + 30 * 86_400 },
        },
      ],
    },
  };
}
