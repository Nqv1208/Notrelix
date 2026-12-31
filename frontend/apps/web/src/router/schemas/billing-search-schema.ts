import { z } from "zod";

/**
 * `view` is the page of Plans and billing (none = the overview), `invoice` the
 * invoice open on the invoices page and `buy` the number of seats in the
 * buy-seats dialog (it opens the dialog). `payment-method` and `setup` are what
 * the provider's hosted card page returns with.
 */
export const billingSearchSchema = z.object({
  view: z.enum(["compare", "invoices", "downgrade"]).optional(),
  invoice: z.string().optional(),
  /** The lower plan the `downgrade` page is about. */
  plan: z.string().max(64).optional(),
  /** The way back from the provider's hosted checkout (`success` or `canceled`). */
  checkout: z.enum(["success", "canceled"]).optional().catch(undefined),
  /** The provider's hosted card page sends the person back with how it ended and the setup to confirm. */
  "payment-method": z.enum(["success", "canceled"]).optional(),
  setup: z.string().max(260).optional(),
});

export type BillingSearch = z.infer<typeof billingSearchSchema>;
