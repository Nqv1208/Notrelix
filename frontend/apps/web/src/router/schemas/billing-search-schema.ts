import { z } from "zod";

/**
 * `view` is the page of Plans and billing (none = the overview), `invoice` the
 * invoice open on the invoices page and `buy` the number of seats in the
 * buy-seats dialog (it opens the dialog).
 */
export const billingSearchSchema = z.object({
  view: z.enum(["compare", "invoices", "downgrade"]).optional(),
  invoice: z.string().optional(),
  buy: z.coerce.number().int().min(1).max(500).optional(),
  /** The way back from the provider's hosted checkout (`success` or `canceled`). */
  checkout: z.enum(["success", "canceled"]).optional().catch(undefined),
});

export type BillingSearch = z.infer<typeof billingSearchSchema>;
