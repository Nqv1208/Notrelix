import { env } from "./env";

/**
 * Which pages the connected backend has a producer for. The mock backend serves
 * every page; the real backend does not serve these yet, so their pages say so
 * instead of calling routes that answer 404. Flip a flag when the producer
 * ships, and delete it once the mock is gone.
 */
export interface BackendCapabilities {
  /** The plan, invoices, seats and payment pages of Billing. */
  readonly billingPlans: boolean;
  /** The connections and the catalog of Integrations (the producer serves them on every backend). */
  readonly integrations: boolean;
  /** The dashboards (the producer serves them on every backend; the mock one still serves its report builder). */
  readonly reports: boolean;
  /** The markers, links and percents the Calendar and the Timeline draw beside the items. */
  readonly planItems: boolean;
}

export function backendCapabilitiesOf(mockApi: boolean): BackendCapabilities {
  return {
    billingPlans: mockApi,
    integrations: true,
    reports: true,
    planItems: mockApi,
  };
}

export const backendCapabilities: BackendCapabilities = backendCapabilitiesOf(
  env.mockApi,
);
