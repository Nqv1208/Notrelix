---
document_id: WRK-UC-BILLING
document_type: workstream-use-case-catalog
status: active
owner: billing-entitlements-team
applies_to:
  - billing
  - plans
  - subscriptions
  - entitlements
  - usage
  - invoices
  - payment-methods
  - billing-administration
evidence:
  - docs/product/billing.md
  - docs/workstreams/teams/billing-entitlements.md
  - docs/workstreams/executions/billing-entitlements/billing-entitlements.spec.md
  - docs/workstreams/executions/billing-entitlements/billing-entitlements.certification.md
  - docs/workstreams/executions/billing-entitlements/billing-entitlements.tests.md
  - backend/src/Notrelix.API/Endpoints/Billing/
  - frontend/apps/web/src/routes/workspaces/$workspaceId/billing/
review_on:
  - capability-state-change
  - product-semantic-change
  - billing-api-change
  - provider-selection
---

# Use cases: Billing

Context code `BIL`. Product meaning: [billing](../../product/billing.md). Team spec: [billing-entitlements](../teams/billing-entitlements.md). Execution pack: spec (removed; see git history), certification (removed; see git history), tests (removed; see git history). Router and rules: [README](README.md). Delivery context: [capability-delivery-map](../capability-delivery-map.md), [cross-team-dependencies](../cross-team-dependencies.md).

Two numbering systems meet in this file. `BIL-001` to `BIL-033` in the product doc are rules (cited as "product BIL-008"). `BIL-001` to `BIL-024` in the team spec are capabilities; this catalog calls them by letter (Part 2). `BILREQnnn` are execution-pack requirements.

# 1. Assessment

## 1.1 Where Billing stands

Billing is the thinnest delivered context compared with its domain model. The tenant API serves two reads: the plan and the capabilities. The platform operator console (`/operator/v1`, a separate principal and database login) serves the plan catalog by revision, the plan change, manual overrides and subscription termination, each audited. The plan catalog is in the database (revisions, never hard-coded). Entitlement, usage and capacity logic that other contexts need (seat gate, automation rule capacity) works. The domain aggregates for plans, prices, invoices, payment methods, customers, provider events and metered usage exist but no handler uses them. No payment provider exists, by owner decision.

The frontend has two worlds. The real route shows a capabilities page with a read-only plan card (the plan is the operator's to change); the operator console is its own host (`frontend/apps/operator`). A full "Plans and billing" experience (overview, comparison, invoices, seat purchase, downgrade, past due) runs only on mock handlers behind `backendCapabilities.billingPlans`.

## 1.2 Capabilities and state counts

Letter maps to the team spec capability. Total use cases: **95**.

| Letter | Capability | Use cases | DEFINED | IMPLEMENTING | INTEGRATING | HARDENING | DONE | BLOCKED |
|---|---|---|---|---|---|---|---|---|
| A | BIL-001 Plan/catalog model | 5 | 0 | 0 | 0 | 0 | 5 | 0 |
| B | BIL-002 Subscription lifecycle | 6 | 0 | 0 | 0 | 0 | 6 | 0 |
| C | BIL-003 Subscription transition policy | 2 | 0 | 0 | 0 | 1 | 1 | 0 |
| D | BIL-004 Entitlement model | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| E | BIL-005 Entitlement evaluation | 4 | 0 | 0 | 0 | 0 | 4 | 0 |
| F | BIL-006 Product entitlement contract | 4 | 0 | 0 | 0 | 0 | 4 | 0 |
| G | BIL-007 Usage event/record contract | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
| H | BIL-008 Usage aggregation | 4 | 0 | 0 | 0 | 0 | 4 | 0 |
| I | BIL-009 Usage limit enforcement handoff | 5 | 0 | 0 | 0 | 0 | 5 | 0 |
| J | BIL-010 Billing administration | 5 | 0 | 0 | 0 | 1 | 4 | 0 |
| K | BIL-011 Payment-method lifecycle | 5 | 0 | 0 | 1 | 0 | 4 | 0 |
| L | BIL-012 Invoice lifecycle | 6 | 0 | 0 | 0 | 1 | 4 | 1 |
| M | BIL-013 Payment lifecycle | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| N | BIL-014 Provider customer/subscription mapping | 4 | 0 | 0 | 0 | 0 | 4 | 0 |
| O | BIL-015 Provider webhook verification | 1 | 0 | 0 | 0 | 0 | 1 | 0 |
| P | BIL-016 Provider webhook idempotency | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| Q | BIL-017 Provider state reconciliation | 2 | 0 | 0 | 0 | 1 | 1 | 0 |
| R | BIL-018 Upgrade/downgrade/cancel | 9 | 0 | 0 | 0 | 2 | 7 | 0 |
| S | BIL-019 Trial/grace/delinquency | 6 | 0 | 0 | 0 | 2 | 4 | 0 |
| T | BIL-020 Billing frontend | 4 | 0 | 0 | 0 | 0 | 4 | 0 |
| U | BIL-021 Billing events | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
| V | BIL-022 Billing observability | 2 | 0 | 1 | 0 | 0 | 1 | 0 |
| W | BIL-023 Migration/backfill | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
| X | BIL-024 Hardening/security | 6 | 0 | 0 | 0 | 2 | 4 | 0 |
| | **All** | **95** | **0** | **1** | **1** | **10** | **82** | **1** |

Agents build use cases up to HARDENING once the UI and behaviour are built, with a short "Built" note. The owner tests by hand and sets DONE; no agent sets DONE. End-to-end specs are not required for HARDENING. UC-BIL-F01 is DONE (set by the foundation finish lane, see its Evidence line). The real-route specs that exist are `billing-plan.real.e2e.spec.ts` (drives the operator console), `billing-payment.real.e2e.spec.ts` (drives signed provider messages) and `feature-availability.real.e2e.spec.ts`.

## 1.3 The ten most important gaps

1. **The real product is mock-only.** Seat quote and purchase have no backend endpoint (nobody buys seats, see part 6.1). The plan comparison and contact sales are real since section A (UC-BIL-A02, A05).
2. **Billing is one permission pair, not a role of its own.** Reads need `ViewBilling` and changes `ManageBilling`: an active account Owner holds both, and a custom role (Enterprise) delegates them when an account Owner says so (UC-BIL-J02, J05); no workspace role gives them. A tenant has no plan switch; the platform operator changes the plan.
3. **No money path yet.** The owner decided on 2026-12-11 to build on Stripe behind a provider port (decision 46 is lifted). Provider customer creation, the hosted checkout and billing portal sessions and their operation read are built and DONE (UC-BIL-N01 to N04); webhook verification and receipt storage are built (UC-BIL-O01, P01, P02; IMPLEMENTING). Payment methods are built (UC-BIL-K01 to K05); what is left for DONE is a run against Stripe test mode and the design measurement. Invoices and payments are built from the provider's events (UC-BIL-L01 to L04, M01 to M03); a payment that succeeds and the invoice document still need a run against Stripe test mode. Void and credit (L05), tax rules (L06) and reconciliation (Q) are not built.
4. **A scheduled downgrade is not proven against the provider.** It is built (UC-BIL-R04, R05, C02) and needs a Stripe test-mode run.
5. **An overdue account gets email, not an inbox notification.** The state, the grace, the seat stop, the recovery, the banner and the emails are built (UC-BIL-S01 to S05); the inbox notification is not.
6. **Storage and seats are enforced.** An upload asks for room (UC-BIL-F03) and seats are asked on every way of joining (UC-BIL-F01, F04). Profile pictures, import files and exports are not counted.
7. **Entitlements are worked out when they are read.** An active grant wins, otherwise the plan revision of the subscription gives the limit (UC-BIL-D01). There are no derived rows, no lineage and no version, so caches and propagation cannot exist (UC-BIL-U02).
8. **Metered usage counts automation runs only.** Capacity (rule count) goes through the ledger, and successful executions are counted per month and shown, without a limit or a charge (UC-BIL-G01, H01, H02, H04).
9. **Refusals have one reason vocabulary.** A request the plan refuses carries `planReason`: `not_included`, `limit_reached`, `on_hold` or `unavailable` (UC-BIL-E04, T03). The words name an account owner.
10. **Plan-change safety.** Account-level plan change has no expected version, no idempotency key, and no uniqueness guard for one active subscription (see 1.4).

## 1.4 Defects in shipped code

| Defect | Where |
|---|---|
| Capability list reads four capabilities one by one, each re-reading account usage (bounded at four, but three reads for seats and storage). | `backend/src/Notrelix.Application/Features/Billing/Entitlements/Queries/GetWorkspaceBillingCapabilities/GetWorkspaceBillingCapabilities.cs` |
| The catalog is read from the plan revisions (section A). `PlanPrice` and `billing.plan_prices` are unused legacy: the price lives on the revision. | `backend/src/Notrelix.Application/Features/Billing/Plans/BillingPlanCatalogReader.cs`; `backend/src/Notrelix.Domain/Billing/Plans/PlanPrice.cs` |
| Mock-only paths: 13 mock routes (`/billing`, `/plans`, `/invoices`, `/invoices/:id`, `/invoices/:id/pdf`, `/invoices/:id/pay`, `/downgrade-preview`, `/downgrade` (POST, DELETE), `/seat-quote`, `/seat-purchases`, `/seat-purchases/:id/check`, `/seat-summary`) have no producer. | `frontend/packages/dev/mock-backend/src/contexts/billing/billing.handlers.ts`, `frontend/apps/web/src/routes/workspaces/$workspaceId/billing/billing-api.ts` |
| Billing query keys are workspace-scoped; product says account-scoped. | `billing/use-billing.ts` |
| `Billing:Mode=DevNull` makes every subscription requirement pass; guarded to Development and Testing at registration (verified), no test of the guard found in this review. | `backend/src/Notrelix.Infrastructure/DependencyInjection/BillingRegistration.cs` |
| The mock overview model (`billing-models.ts`) still lists four tiers (free, pro, business, enterprise); the real page draws the catalog (free, pro, enterprise). | `frontend/packages/features/workspace/src/web/billing/billing-models.ts` |

## 1.5 Enterprise baseline

Compared against Stripe Billing, Atlassian Cloud and Slack. Sources: [Stripe: cancel subscriptions](https://docs.stripe.com/billing/subscriptions/cancel), [Atlassian: improved billing experience](https://support.atlassian.com/subscriptions-and-billing/docs/understand-the-improved-atlassian-billing-experience), [Atlassian: manage your bill](https://confluence.atlassian.com/cloud/manage-your-bill-for-atlassian-products-873871345.html), [Slack: fair billing policy](https://slack.com/help/articles/218915077).

| Leader behavior | Notrelix today | Use case |
|---|---|---|
| Cancel at period end, reversible until the period closes; cancellation takes effect on a separate event (Stripe). | Built: request, resume and the end follow the provider's events. | UC-BIL-R06 to R08 |
| Trial with reminder before the end and a rule for no payment method (Stripe). | None. | UC-BIL-B03, B04, S06 |
| Retries and notices while payment fails, states past due then unpaid (Stripe). | Built except the notices: past due, a 14-day grace, then no new members. | UC-BIL-S01 to S05 |
| Dedicated billing admin role, several allowed; invoices and payment method under a billing profile (Atlassian). | None; interim permission. | UC-BIL-J02, J04, J05 |
| Change plan from Billing, Enterprise by contact form, monthly to annual by request (Atlassian). | Operator plan change (the tenant has no switch); contact sales mock. | UC-BIL-R01, R02, A05 |
| Member changes prorated with credits; minimum of one paid member; downgrade at renewal or now (Slack). | Members are billed as they join and leave, prorated; nobody buys seats ahead. | UC-BIL-F01 (seat limit); R11 and R12 retired |
| Hosted portal for payment details; no card data in the app (Stripe, Slack). | Built: the portal opens through an operation (UC-BIL-N03); payment details stay with the provider. | UC-BIL-K01, N03, X02 |

Enterprise-baseline use cases added: UC-BIL-J04, K05, L06, S05, S06. Rules needed are in Part 5.

# 2. Index

Letter map (team spec capabilities, in listed order): A = BIL-001 Plan/catalog model; B = BIL-002 Subscription lifecycle; C = BIL-003 Subscription transition policy; D = BIL-004 Entitlement model; E = BIL-005 Entitlement evaluation; F = BIL-006 Product entitlement contract; G = BIL-007 Usage event/record contract; H = BIL-008 Usage aggregation; I = BIL-009 Usage limit enforcement handoff; J = BIL-010 Billing administration; K = BIL-011 Payment-method lifecycle; L = BIL-012 Invoice lifecycle; M = BIL-013 Payment lifecycle; N = BIL-014 Provider customer/subscription mapping; O = BIL-015 Provider webhook verification; P = BIL-016 Provider webhook idempotency; Q = BIL-017 Provider state reconciliation; R = BIL-018 Upgrade/downgrade/cancel; S = BIL-019 Trial/grace/delinquency; T = BIL-020 Billing frontend; U = BIL-021 Billing events; V = BIL-022 Billing observability; W = BIL-023 Migration/backfill; X = BIL-024 Hardening/security.

Columns: BE = backend (Yes, Part = partial, Dom = domain only, No); FE = frontend (Real, Mock, No); Design = artboard state in `Final-Billing.dc.html`; Real e2e = spec under `frontend/e2e/real/`.

| ID | Use case | Capability | Actors | BE | FE | Design | Real e2e | State | Gap |
|---|---|---|---|---|---|---|---|---|---|
| UC-BIL-A01 | See the current plan and the plan catalog | A | Billing managers (`ViewBilling`: account Owner or delegate) | Yes | Real | tong-quan | billing-plan | DONE | Design not diffed in a browser (no browser run in this lane) |
| UC-BIL-A02 | Compare plans side by side | A | Billing managers (Owner, delegated manager) | Yes | Real | so-sanh-goi | No | DONE | Buy-seats and downgrade actions per tier belong to R; no browser diff |
| UC-BIL-A03 | Maintain the plan catalog by revision | A | Platform operator | Yes | Real | No | No | DONE | No real spec publishes a revision (no e2e in this lane); the operator console has no artboard |
| UC-BIL-A04 | Keep price history readable after a price change | A | System; read by billing managers on invoices | Yes | No | No | No | DONE | Invoice lines copy the price at issue in UC-BIL-L02 |
| UC-BIL-A05 | Ask sales about Enterprise | A | Billing managers | Yes | Real | so-sanh-goi | No | DONE | No mailbox delivery; the operator reads requests through the API (no operator screen) |
| UC-BIL-B01 | Give every account a deterministic default subscription | B | System | Yes | No | No | No | DONE | The worker creates the Free row within one pass (about a minute) of an account existing; until then the plan resolver's Free fallback answers |
| UC-BIL-B02 | See subscription status, period and next change | B | Billing managers | Yes | Real | tong-quan, chi-xem | No | DONE | Real page shows plan, status, period, next change and trial offer; payment, invoices, managers and usage split belong to K, L, J, H; no browser diff |
| UC-BIL-B03 | Start a trial | B | Account owner or billing manager | Yes | Real | No | No | DONE | Designed in the Final shell (no artboard exists); Owner only until delegated managers (J05) |
| UC-BIL-B04 | End a trial by converting or expiring | B | System (lifecycle worker) | Yes | Real | No | No | DONE | Conversion with a payment method is the provider's (events); no reminder before the end (S06) |
| UC-BIL-B05 | Renew a subscription at period end | B | System | Yes | No | No | No | DONE | The worker renews Free only; a paid renewal is a provider event; no invoice (L04) |
| UC-BIL-B06 | Expire a subscription | B | System | Yes | Real | No | No | DONE | Worker expires platform-managed paid terms; provider-owned rows and scheduled cancellations are not its |
| UC-BIL-C01 | Refuse an invalid subscription transition | C | System | Yes | No | No | No | DONE | Incomplete activates only by the provider report |
| UC-BIL-C02 | Apply a scheduled change at the period boundary | C | System | Yes | Real | No | billing-overdue-and-cancel | HARDENING | Cancellation and lower plan; live provider check left |
| UC-BIL-D01 | Derive entitlements from a subscription | D | System | Yes | No | No | billing-plan | DONE | Worked out on each read; no lineage or version |
| UC-BIL-D02 | Grant a manual entitlement override | D | Platform operator | Yes | Real | No | No | DONE | Account scope only, by decision |
| UC-BIL-D03 | Revoke or let a manual override expire | D | Same operator as UC-BIL-D02 | Yes | Real | No | No | DONE | The worker marks expired overrides |
| UC-BIL-E01 | Resolve a capability decision for a workspace | E | Any product context through `IBillingCapabilityFacts` (server only) | Yes | No | No | feature-availability | DONE | |
| UC-BIL-E02 | See what billing grants, with limit and use | E | Billing managers | Yes | Real | tong-quan | feature-availability, billing-plan | DONE | Every granted limit with its use |
| UC-BIL-E03 | Fail closed when the decision cannot be made | E | System | Yes | Part | No | No | DONE | A failing read cannot be produced on the real stack; proven by fault injection |
| UC-BIL-E04 | Give a stable reason for every denial | E | System; consumers and UI | Yes | Real | No | seat-limit | DONE | Seats, workspaces and roles say why; proven in a browser |
| UC-BIL-F01 | Admit a member or guest seat when an invitation is accepted | F | Invited person (server-side gate in Workspaces) | Yes | Mock | het-cho | Yes | DONE | set DONE by the foundation finish lane pull request, see the Evidence line |
| UC-BIL-F02 | Require an active subscription for a protected request | F | System (access-facts provider) | Yes | No | No | No | DONE | No product request uses the marker today |
| UC-BIL-F03 | Stop an upload that exceeds storage | F | Member uploading a file (server-side) | Yes | Real | No | plan-limits | DONE | A deleted file counts until it is erased (30 days) |
| UC-BIL-F04 | Count seats the same way on every way of joining | F | System | Yes | Real | No | seat-limit | DONE | Every way of joining asks the same gate; restoring a workspace is never refused, by decision |
| UC-BIL-G01 | Ingest a metered usage fact once | G | Producer context (Automation executions, others) through a Billing port | Yes | No | No | No | DONE | No limit and no charge for runs |
| UC-BIL-G02 | Correct usage with compensating evidence | G | System or billing operator (principal as in UC-BIL-D02) | Yes | Real | No | No | DONE | The operator names the run by its execution id |
| UC-BIL-H01 | Read current-period usage | H | Billing managers | Yes | Real | tong-quan | No | DONE | Not opened in a browser |
| UC-BIL-H02 | Close a usage period and start the next | H | System | Yes | No | No | No | DONE | A month closes by its end; no close job |
| UC-BIL-H03 | Rebuild a usage aggregate from the ledger | H | System repair path | Yes | Real | No | No | DONE | Worker every 6 hours, operator on demand |
| UC-BIL-H04 | See usage split across the account's workspaces | H | Billing managers | Yes | Real | tong-quan | No | DONE | Other workspaces are one line without names |
| UC-BIL-I01 | Take one capacity slot for a new quota-bearing resource | I | Producer context (Automation rule creation) | Yes | No | No | No | DONE | |
| UC-BIL-I02 | Give a capacity slot back when the resource is deleted | I | Producer context (Automation rule deletion) | Yes | No | No | No | DONE | |
| UC-BIL-I03 | Keep committed usage when a limit shrinks | I | System | Yes | Real | No | plan-limits | DONE | Usage over a smaller limit stays; only new use is refused |
| UC-BIL-I04 | Repair capacity from the ledger | I | System repair path | Yes | Real | No | No | DONE | Rule capacity is the only capacity kept in the ledger |
| UC-BIL-I05 | Show over-limit resources before a downgrade | I | Billing managers | Yes | Real | No | No | DONE | Names the caller may see; the rest are counted. Stored files are a size, not a list |
| UC-BIL-J01 | Let account Owners and delegates view billing | J | Account Owner, delegate | Yes | Real | No | billing-plan | DONE | Account Owners and delegates only |
| UC-BIL-J02 | Delegate billing management to a member | J | Account owner | Yes | Real | tong-quan | No | DONE | Through a custom role; an account Owner decides |
| UC-BIL-J03 | Show a view-only billing page to people who cannot manage | J | Workspace people without billing management | Yes | Real | chi-xem | No | DONE | View-only page names the managers |
| UC-BIL-J04 | Keep invoice profile: company, tax id, address, email (enterprise baseline) | J | Billing managers | Yes | Real | No | No | HARDENING | Not yet seen on a Stripe invoice; no artboard state |
| UC-BIL-J05 | Authorize billing with its own permission | J | Governance owner decides; Billing consumes | Yes | No | No | No | DONE | Every billing request names its permission |
| UC-BIL-K01 | Add a payment method through the provider's hosted form | K | Billing managers | Yes | Real | tong-quan | Refusal only | DONE | Sandbox run 2026-12-30 |
| UC-BIL-K02 | See the card or bank transfer on file | K | Billing managers | Yes | Real | tong-quan, qua-han | Yes | DONE | Cards only; a bank transfer waits for invoicing |
| UC-BIL-K03 | Replace the default payment method | K | Billing managers | Yes | Real | No | Refusal only | DONE | Sandbox run 2026-12-30 |
| UC-BIL-K04 | Remove a payment method | K | Billing managers | Yes | Real | No | Refusal only | DONE | Sandbox run 2026-12-30 |
| UC-BIL-K05 | Warn before a card expires or when it is declined (enterprise baseline) | K | Billing managers (notice) | Yes | Real | qua-han | Banner only | INTEGRATING | No real run of the email or a decline; no Collaboration inbox notification |
| UC-BIL-L01 | List invoices | L | Billing managers | Yes | Real | hoa-don | billing-payment | DONE | No board for the empty, waiting and failed states |
| UC-BIL-L02 | Open an invoice | L | Billing managers | Yes | Real | hoa-don | billing-payment | DONE | The payment method and the buyer's address are not on the page (not stored) |
| UC-BIL-L03 | Download an invoice PDF | L | Billing managers | Yes | Real | hoa-don | No | DONE | Sandbox run 2026-12-30 |
| UC-BIL-L04 | Issue an invoice for a charge | L | System | Yes | No | No | billing-payment | DONE | The provider issues the invoice; Billing records it |
| UC-BIL-L05 | Void or credit an invoice | L | Billing operator | Yes | Real | No | No | HARDENING | No void or credit run against Stripe |
| UC-BIL-L06 | Show VAT and buyer tax data on invoices (enterprise baseline) | L | System | Part | Real | hoa-don | No | BLOCKED | Owner question: tax rate, registration and who issues the legal e-invoice |
| UC-BIL-M01 | Pay an open invoice | M | Billing managers | Yes | Real | qua-han | billing-payment | DONE | Sandbox run 2026-12-30 |
| UC-BIL-M02 | Record payment settlement from the provider | M | System (webhook worker) | Yes | Real | hoa-don | billing-payment | DONE | No fact leaves the context yet (UC-BIL-U01) |
| UC-BIL-M03 | Record a failed payment | M | System | Yes | Real | qua-han | billing-payment | DONE | Grace and notices are section S |
| UC-BIL-N01 | Create the provider customer for an account | N | System | Yes | No | No | No | DONE | Real-role runs cover the worker path; the old owner command was removed (it failed under the real database role); no screen (the customer is created inside a checkout) |
| UC-BIL-N02 | Start a checkout or subscription change | N | Billing managers | Yes | Real | so-sanh-goi | No | DONE | A change for a subscribed account goes through the portal; no board for the pending and failed notes; not run against Stripe test mode (no key); no browser diff |
| UC-BIL-N03 | Open the provider's billing portal | N | Billing managers | Yes | Real | tong-quan | No | DONE | The portal button is on the plan card; no board for it; not run against Stripe test mode (no key); no browser diff |
| UC-BIL-N04 | Read the state of a billing operation | N | Billing managers | Yes | Real | so-sanh-goi | No | DONE | Read by the page while it waits for a checkout or portal link; no board for the states |
| UC-BIL-O01 | Verify a provider webhook and store the receipt | O | System (public endpoint, not browser-authorized) | Yes | No | No | No | DONE | Sandbox run 2026-12-30 |
| UC-BIL-P01 | Make duplicate webhook delivery harmless | P | System | Yes | No | No | No | DONE | Sandbox run 2026-12-30 |
| UC-BIL-P02 | Ignore unknown provider events safely | P | System | Yes | No | No | No | DONE | Sandbox run 2026-12-30 |
| UC-BIL-P03 | Apply out-of-order events correctly | P | System | No | No | No | No | DONE | Sandbox run 2026-12-30 |
| UC-BIL-Q01 | Reconcile a subscription with the provider | Q | System; scoped repair by privileged operator | Yes | No | No | No | DONE | Sandbox run 2026-12-30 |
| UC-BIL-Q02 | Resolve an operation with unknown outcome | Q | System | Yes | No | No | No | HARDENING | Live provider check left |
| UC-BIL-R01 | Move an account to another plan (platform operator) | R | Platform operator | Yes | Real | so-sanh-goi | billing-plan | DONE | Design not diffed (no operator artboard); the tenant page does not say who changed the plan |
| UC-BIL-R02 | Upgrade to a paid plan with payment | R | Billing managers | Yes | Real | so-sanh-goi | billing-payment | DONE | Not run against Stripe test mode (no key); no board for the confirming note |
| UC-BIL-R03 | Preview a downgrade | R | Billing managers | Yes | Real | ha-goi | No | DONE | End of plan and lower plan |
| UC-BIL-R04 | Schedule a downgrade for the period end | R | Billing managers | Yes | Real | ha-goi | No | HARDENING | Live provider check left |
| UC-BIL-R05 | Cancel a scheduled downgrade | R | Billing managers | Yes | Real | tong-quan | No | HARDENING | Live provider check left |
| UC-BIL-R06 | Schedule cancellation at the period end | R | Billing managers | Yes | Real | No | billing-overdue-and-cancel | DONE | Sandbox run 2026-12-30 |
| UC-BIL-R07 | Resume a scheduled cancellation | R | Billing managers | Yes | Real | No | billing-overdue-and-cancel | DONE | Sandbox run 2026-12-30 |
| UC-BIL-R08 | Apply cancellation at the period end | R | System | Yes | Real | No | billing-overdue-and-cancel | DONE | A lost end message is found by the reconciliation of UC-BIL-Q01 |
| UC-BIL-R09 | Terminate a subscription immediately | R | Platform operator | Yes | Real | No | billing-plan | DONE | No operator artboard |
| UC-BIL-S01 | Mark a subscription past due after a failed payment | S | System | Yes | Real | qua-han | billing-overdue-and-cancel | DONE | No notices (UC-BIL-S05) |
| UC-BIL-S02 | Block only new members while overdue | S | System | Yes | Real | qua-han | billing-overdue-and-cancel | DONE | The grace length is a recorded lead decision (14 days); the owner may change the setting |
| UC-BIL-S03 | Recover from past due when payment settles | S | System | Yes | Real | No | billing-overdue-and-cancel | DONE | No fact leaves the context yet (UC-BIL-U01) |
| UC-BIL-S04 | See the past-due banner and retry payment | S | Billing managers | Yes | Real | qua-han | billing-overdue-and-cancel | DONE | Sandbox run 2026-12-30 |
| UC-BIL-S05 | Send dunning notices (enterprise baseline) | S | System; recipients are billing managers | Yes | Real | No | No | HARDENING | Email and the page banner; no inbox notification; the email not seen in a real mailbox |
| UC-BIL-S06 | Remind before a trial ends (enterprise baseline) | S | System; recipients are billing managers | Yes | Real | No | No | HARDENING | Email and the trial date on the page; the email not seen in a real mailbox |
| UC-BIL-T01 | Open Plans and billing with every state | T | Billing managers | Yes | Real | tong-quan | feature-availability | DONE | Loading, error, forbidden, offline and conflict proven |
| UC-BIL-T02 | Stop an invitation at the seat limit and offer more seats | T | Workspace Admin inviting people | Yes | Real | het-cho | seat-limit | DONE | The dialog says how many can join; an invitation takes no seat |
| UC-BIL-T03 | Tell not entitled from not authorized | T | Anyone using a gated feature | Yes | Real | het-cho | seat-limit | DONE | A plan refusal names an account owner; a missing permission names who can grant access |
| UC-BIL-T04 | Say plainly what is not available yet | T | Billing managers | Yes | Real | No | feature-availability | DONE | The notice says seats are not bought |
| UC-BIL-U01 | Publish canonical commercial facts | U | System | Yes | No | No | No | DONE | No consumer yet |
| UC-BIL-U02 | Propagate an entitlement change to consumers | U | System | Yes | Real | No | No | DONE | |
| UC-BIL-V01 | Trace one billing operation end to end | V | Engineers on call | Yes | Real | No | No | DONE | Sandbox run 2026-12-30 |
| UC-BIL-V02 | Alert on reconciliation lag and entitlement errors | V | Engineers on call | Part | No | No | No | IMPLEMENTING | Error log only; no alert rule |
| UC-BIL-W01 | Backfill subscriptions, entitlements and lineage | W | System (migration) | Yes | No | No | No | DONE | The worker pass is the backfill |
| UC-BIL-W02 | Replace the hard-coded frontend catalog with the API | W | Frontend team | Yes | Real | No | No | DONE | The plan card and the operator console read the catalog from the API; the dead package stub is deleted |
| UC-BIL-X01 | Keep one account's billing data from another | X | System | Yes | No | No | No | DONE | Request paths and every seeded billing table proven across accounts on the real roles |
| UC-BIL-X02 | Never touch card data or secrets | X | System | Yes | No | No | No | DONE | Sandbox run 2026-12-30 |
| UC-BIL-X03 | Make commercial commands idempotent and rate-limited | X | System | Yes | Real | No | No | DONE | Operator plan change keyed and limited |
| UC-BIL-X04 | Audit every billing change | X | Auditors and billing managers | Yes | Real | No | No | HARDENING | Billing entries not listed on the web audit page |
| UC-BIL-X05 | Coordinate Billing when an account closes | X | System (Accounts owns closure) | Yes | No | No | No | DONE | Sandbox run 2026-12-30 |
| UC-BIL-X06 | Keep commercial evidence after product or account deletion | X | System | Yes | No | No | No | HARDENING | Retention period needs the legal check |

# 3. Use cases

## A. BIL-001 Plan/catalog model

### UC-BIL-A01 See the current plan and the plan catalog
- Capability: A. BIL-001 Plan/catalog model
- Actors and permission: Billing managers (`ViewBilling`: account Owner, or a delegate through a custom role; product owner decision 2026-12-29).
- Preconditions: Caller is signed in and holds the workspace. The workspace belongs to an account.
- Input: Workspace id from the route.
- Output: Current plan code, name, tier, revision, price per member per month and limits; the catalog (the newest active revision of every family, each with the same fields and `contractPriced`); the subscription state; the account's open contact-sales request (UC-BIL-A05).
- Main flow: 1. Pipeline authorizes the caller on the workspace (`ViewBilling`). 2. Handler resolves the account's newest active, in-period subscription and reads the plan revision it references from the catalog; with none, plan is the newest active `free` revision. 3. Handler returns the plan, the catalog, the subscription state and the open sales request. A plan change is the platform operator's, so the answer carries no change right.
- No-op / rejection / concurrency / retry: Caller without the permission or without the workspace gets the identical NotFound from the pipeline. Read only: no version, no event, no retry concern.
- UI states: Loading, success, permission denied (page is hidden), error.
- Rules: Product §5 BIL-001, §6, §7, §8 BIL-002; spec BILREQ001, BILREQ008.
- Acceptance: Given an account with no subscription, when an Admin opens billing, then the plan is Free and the catalog lists three plans. Given a caller outside the workspace, when they call the endpoint, then they get NotFound.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/billing/plan` (Billing.Plan.Get, `GetWorkspaceBillingPlanQueryHandler`), catalog read by `BillingPlanCatalogReader` from the `billing.plans` revisions · FE `frontend/apps/web/src/routes/workspaces/$workspaceId/billing/billing-capabilities-page.tsx`, `billing-api.ts` (`plan`), `frontend/packages/features/workspace/src/web/billing/billing-capabilities-surface.tsx` (plan card with price and a Compare plans link) · Design `Final-Billing.dc.html` `tong-quan` · Tests Application `BillingPlanTests` (catalog with tier, revision, price; the account keeps the price of its revision), Integration `BillingPlanCatalogAppRoleTests` (Owner reads the catalog, a workspace Admin is refused) and `BillingNonMemberDisclosureTests` (another account and a same-account outsider get the identical refusal), FE `feature-availability.interaction.component.test.tsx`, mock `billing-plan.unit.test.ts` · Real e2e `frontend/e2e/real/billing-plan.real.e2e.spec.ts`
- State: DONE — The catalog is read from the plan revisions (Part 1 text about a code constant is out of date; see Lane decisions). The tier list is Free, Pro, Enterprise; the artboard's fourth tier (Business) is not built. Not done: no browser diff of the page against `tong-quan`, and the real e2e spec was edited but not run in this lane.

### UC-BIL-A02 Compare plans side by side
- Capability: A. BIL-001 Plan/catalog model
- Actors and permission: Billing managers (`ViewBilling`: Account Owner, or a delegate through a custom role).
- Preconditions: Account has a current plan.
- Input: None.
- Output: A table with one column per catalog plan and one row for the price and one per capability limit (members, guests, storage, automation rules, custom roles), the current plan marked, the account's own price shown when the catalog now lists a newer one, and Contact sales on the contract-priced plan.
- Main flow: 1. Manager opens Plans and billing and chooses Compare plans (`?view=compare`). 2. UI reads the plan answer of UC-BIL-A01. 3. UI draws the catalog columns, replacing the column of the account's family by the revision the account is on, and offers Contact sales (UC-BIL-A05) on the contract-priced plan. Buy seats and downgrade per tier belong to UC-BIL-R03 and R11.
- No-op / rejection / concurrency / retry: Non-manager sees the view-only state (UC-BIL-J03). Read only.
- UI states: Loading, success, error with retry, request sent, request failed. A person without `ViewBilling` sees the forbidden state of the page.
- Rules: Product §100; spec BILREQ008, BILREQ095, BILREQ111.
- Acceptance: Given a manager, when they open the comparison, then each tier shows price and limits from the catalog read model and the current tier is marked. Given the catalog lists a newer revision of the account's plan at another price, then the account's column keeps its own price and says what the catalog lists now.
- Evidence: BE the same `GET .../billing/plan` read as UC-BIL-A01 (no second route) · FE `frontend/packages/features/workspace/src/web/billing/billing-catalog-surface.tsx`, `frontend/apps/web/src/routes/workspaces/$workspaceId/billing/billing-capabilities-page.tsx` (`view=compare`), copy `unavailable/feature-availability.copy.ts` (`billing.compare`, vi and en) · Design `Final-Billing.dc.html` `so-sanh-goi` · Tests FE `feature-availability.interaction.component.test.tsx` (table, own price, contact, states, column building), Application `BillingPlanTests` · Real e2e none (no e2e in this lane); mock `frontend/e2e/mock/billing.mock.e2e.spec.ts` still draws the older four-tier mock page behind `backendCapabilities.billingPlans`
- State: DONE — The real page compares the catalog. The mock-only four-tier comparison (`BillingCompareSurface`, `billing.plans` mock route with seats, VAT and downgrade) is not removed: it stays behind the mock flag until UC-BIL-R03 and R11 give it a producer. No browser diff against `so-sanh-goi`.

### UC-BIL-A03 Maintain the plan catalog by revision
- Capability: A. BIL-001 Plan/catalog model
- Actors and permission: the platform operator (owner decision 2026-10-31).
- Preconditions: Plan family exists or is being created.
- Input: Plan family key, revision, display name, FeatureCode limits with unit and scope, status.
- Output: A new immutable plan revision; an older revision deprecated or archived. Existing subscriptions keep their revision.
- Main flow: 1. Operator creates a revision. 2. Billing validates limit units and stable FeatureCodes. 3. Operator deprecates or archives an old revision; sales stop, subscriptions continue.
- No-op / rejection / concurrency / retry: Referenced plan history is never deleted. Re-submitting the same revision is a no-op. Duplicate FeatureCode on one plan is rejected.
- UI states: Operator console, plan catalog screen (table of revisions, publish dialog, deprecate and archive with a reason). Not a customer screen.
- Rules: Product §9 plan lifecycle, §10 BIL-003, §13, §14 BIL-005, §15, §16 BIL-006, §17; spec BILREQ001-003, BILREQ006-007, BILREQ132.
- Acceptance: Given an archived revision, when a subscription still references it, then entitlements still resolve. Given two limits for one FeatureCode, when saved, then it is rejected.
- Evidence: BE `POST /operator/v1/billing/plans` (`Operator.Billing.Plans.CreateRevision`), `.../{planId}/deprecate`, `.../archive`, `GET /operator/v1/billing/plans`; `Plan.Create(familyKey, revision, ...)`, `billing.plans.family_key/revision/tier` unique per family, baseline `free`, `pro` (89,000 VND per member per month), `enterprise` (contract-priced, 0) inserted only when a family has no revision (`PlanCatalogSeed`) · FE `frontend/apps/operator` plan catalog screen · Design none (the operator console is not a customer screen) · Tests Domain `PlanRevisionTests`, Application `OperatorBillingServiceTests` (same content is idempotent, explicit next revision, unknown FeatureCode, duplicate FeatureCode, last active `free` protected, stale version, archived revision still resolves) and `BillingPlanTests`, Integration `OperatorConsoleIntegrationTests`, unit `frontend/apps/operator/src/__tests__/feature-codes.unit.test.ts` (the screen offers every code the backend defines) · Real e2e none
- State: DONE — The backend and the operator screen are connected and tested against a real Postgres. Existing environments keep the 0 VND placeholder prices until the operator publishes a revision (the seed writes only missing families). Limit units and scope beyond the six FeatureCodes are not modelled. Corrected 2026-12-24: the screen had no `WORKSPACE_COUNT`, so a revision published there refused every new workspace to the accounts on it, and no override could lift it. No real e2e spec publishes a revision (no e2e in this lane).

### UC-BIL-A04 Keep price history readable after a price change
- Capability: A. BIL-001 Plan/catalog model
- Actors and permission: System; read by billing managers on invoices.
- Preconditions: A plan has price rows.
- Input: Plan price version, currency, period, effective date.
- Output: Prices are versioned; invoices and past periods show the price that applied then.
- Main flow: 1. A price change is a new plan revision: the operator publishes it (UC-BIL-A03); an existing revision is never edited. 2. New subscriptions and the catalog use the newest active revision; an existing subscription references its revision by identity, so it keeps its price. 3. An invoice line copies product, price, quantity and period when it is issued (UC-BIL-L02).
- No-op / rejection / concurrency / retry: No silent edit of a used price. Replay of the same change is a no-op.
- UI states: The operator console lists every revision of a family with its price; a billing manager sees the price of the account's own revision beside the catalog (UC-BIL-A02); invoices show it through UC-BIL-L02.
- Rules: Product §11, §12 BIL-004; spec BILREQ004, BILREQ005, BILREQ112.
- Acceptance: Given a price change, when an old invoice is opened, then it still shows the old unit price.
- Evidence: BE price lives on the `Plan` revision (`Plan.Price`, no price mutator), `OperatorPlanCatalogService.ListAsync` (revisions newest first with `PriceAmount`), `BillingPlanDefinition.PriceAmount` and the plan read `currentPlan.price` · FE `billing-catalog-surface.tsx` (own price and the newer listed price) · Design none · Tests Application `OperatorBillingServiceTests` (a price change is a new revision and the older one keeps its price), `BillingPlanTests` (the account keeps the price of its revision) · Real e2e none
- State: DONE — Price history is the immutable revisions. The `PlanPrice` entity and `billing.plan_prices` table are unused legacy that nothing reads (the price is on the revision, one authority); dropping them is left to a later cleanup. The invoice line copy is UC-BIL-L02, not built here.

### UC-BIL-A05 Ask sales about Enterprise
- Capability: A. BIL-001 Plan/catalog model
- Actors and permission: Billing managers.
- Preconditions: The caller holds `ViewBilling` on the workspace. Enterprise is contract-priced.
- Input: None; the request carries the caller, the workspace and the account.
- Output: The stored contact-sales request with its time, and whether an open request already answered the call.
- Main flow: 1. Manager chooses Contact sales on the Enterprise column of the comparison. 2. Client sends `POST .../billing/contact-sales` with an Idempotency-Key. 3. Billing calls the owner-defined function `ops.record_sales_request` in the request scope: it stores the request, or returns the account's open one. 4. The UI shows when the request was sent. The platform operator reads the stored requests at `GET /operator/v1/billing/sales-requests`.
- No-op / rejection / concurrency / retry: One request per account and plan family is open for 30 days: a retry, a second click or a second manager stores nothing and gets the open request back. Concurrent first requests take one advisory lock. A caller without `ViewBilling`, or of another account, is refused and nothing is stored.
- UI states: Loading, success, error, pending.
- Rules: Product decision (owner, 2026-10-26) 46; product §100.
- Acceptance: Given a manager, when they contact sales twice, then one request is stored and the second answer says it was already requested. Given a workspace Admin or a person of another account, when they contact sales, then they are refused and nothing is stored.
- Evidence: BE `POST /api/v1/workspaces/{workspaceId}/billing/contact-sales` (Billing.ContactSales.Request, `RequestEnterpriseContactCommandHandler`), `billing.sales_requests` (migration `AddBillingSalesRequests`), `042_billing_sales_requests.sql` (`ops.record_sales_request`, no INSERT/UPDATE/DELETE for the application login, SELECT policy by account, operator SELECT), `BoundedSalesRequestStore`, `GET /operator/v1/billing/sales-requests` (`OperatorSalesRequestService`) · FE `billing-api.ts` (`contactSales`), `billing-catalog-surface.tsx` · Design `Final-Billing.dc.html` `so-sanh-goi` · Tests Application `BillingPlanTests`, Integration `BillingBoundedFunctionRealRoleTests` (function stores once, window, other account or person or no scope raise 42501, no direct write, own rows only) and `BillingPlanCatalogAppRoleTests` (Owner twice stores one, Admin and another account refused), Architecture function and raw-SQL lists, mock `billing-plan.unit.test.ts` · Real e2e none
- State: DONE — Decision: the request is written through a bounded function, so the RLS rule against tenant billing writes stays as it is (see Lane decisions). Delivery to a mailbox is out of scope; there is no operator screen for the requests, only the API read.

## B. BIL-002 Subscription lifecycle

### UC-BIL-B01 Give every account a deterministic default subscription
- Capability: B. BIL-002 Subscription lifecycle
- Actors and permission: System.
- Preconditions: Account exists and is active.
- Input: Account id.
- Output: An active Free subscription row, created once.
- Main flow: 1. On account creation or first billing read, Billing creates the Free subscription if none exists. 2. Re-running creates nothing.
- No-op / rejection / concurrency / retry: Idempotent by account id. No provider needed for Free.
- UI states: None.
- Rules: Product §21, §105; spec BILREQ009-011.
- Acceptance: Given a new account, when bootstrap runs twice, then one Free subscription exists.
- Evidence: BE `BillingLifecycleStore.EnsureDefaultSubscriptionsAsync` run by `BillingLifecycleRunner` in the `BillingLifecycleService` worker; unique index `ux_subscriptions_open_account` · FE none · Design none · Tests Application `BillingSubscriptionLifecycleTests`, Integration `BillingLifecycleRealRoleTests` (`EveryActiveAccountGetsOneFreeSubscription_AndASecondOrConcurrentPassAddsNone`) · Real e2e none
- State: DONE — Built: each pass gives every Active or Trialing account with no open account-level subscription a Free subscription (monthly period, default plan from the catalog); a second pass and two concurrent passes add none, and a partial unique index allows one open account-level row per account (this also closes the two-first-plan-changes defect of Part 1.4; the migration expires older duplicates). Not built: creation is by the worker, not in the account-creation transaction (Accounts is not touched), so a new account is on the resolver's Free fallback for up to one pass; the operator plan change racing the worker can still hit the index and must be retried.

### UC-BIL-B02 See subscription status, period and next change
- Capability: B. BIL-002 Subscription lifecycle
- Actors and permission: Billing managers.
- Preconditions: Account has a subscription.
- Input: Workspace id.
- Output: Plan tier, status (active or past due), period start and end, auto-renew date, unit price, VAT, pending downgrade, managers, payment, usage split.
- Main flow: 1. Manager opens the overview (`tong-quan`). 2. UI loads one overview read model. 3. UI renders plan, usage meters, payment and recent invoices.
- No-op / rejection / concurrency / retry: Non-manager sees the view-only state. Read only.
- UI states: Loading, success, error, read-only, pending purchase, past due.
- Rules: Product §21, §25, §100; spec BILREQ052, BILREQ095-097.
- Acceptance: Given a manager, when they open billing, then plan, period, usage and payment are shown without a second call per section.
- Evidence: BE `GET /workspaces/{workspaceId}/billing/subscription` (`Billing.Subscription.Get`, `GetWorkspaceBillingSubscriptionQuery`) · FE `frontend/apps/web/src/routes/workspaces/$workspaceId/billing/billing-capabilities-page.tsx`, `frontend/packages/features/workspace/src/web/billing/billing-subscription-surface.tsx` · Design `Final-Billing.dc.html` `tong-quan` (no subscription artboard; drawn in the Final shell) · Tests Application `BillingSubscriptionLifecycleTests`, Integration `BillingLifecycleRealRoleTests`, component `billing-subscription.interaction.component.test.tsx` · Real e2e none (mock `billing.mock.e2e.spec.ts`)
- State: DONE — Built: one read returns plan, status, period, trial end, the next automatic change (`TrialEnds`, `Renews`, `Cancels`, `Ends`) and the trials the account may start; the real page draws it under the plan card with the trial and ended banners. Not built: payment, invoices, managers, pending downgrade, VAT and the usage split of the mock overview belong to K, L, J, R and H; the mock-only overview route and its workspace-scoped query keys remain for those; no browser diff of the page against `tong-quan`.

### UC-BIL-B03 Start a trial
- Capability: B. BIL-002 Subscription lifecycle
- Actors and permission: Account owner or billing manager.
- Preconditions: Account has not used a trial of this plan (repeat-trial policy, Part 5).
- Input: Plan, trial length.
- Output: Subscription in Trialing with trial end and trial-source entitlements.
- Main flow: 1. Manager starts a trial. 2. Billing creates a Trialing subscription (no forced Active). 3. Entitlements derive with source Trial.
- No-op / rejection / concurrency / retry: Second trial of the same plan is rejected. Same operation id twice yields one subscription.
- UI states: Loading, success, validation error, pending.
- Rules: Product §28; spec BILREQ013, BILREQ014.
- Acceptance: Given an eligible account, when it starts a trial, then status is Trialing and the end date is shown.
- Evidence: BE `POST /workspaces/{workspaceId}/billing/trial` (`Billing.Trial.Start`, `StartBillingTrialCommand`), `ops.start_billing_trial` (migration 043), `Subscription.TrialedPlanFamilies` · FE `billing-subscription-surface.tsx` (offer, in-place confirmation) · Design none (designed in the Final shell) · Tests Application `BillingSubscriptionLifecycleTests`, Integration `BillingLifecycleRealRoleTests` (`ATrialStartsOncePerPlanFamily_...`, `ATrialCanStartBeforeTheWorkerCreatedTheFreeRow_...`, `TheApplicationLoginCannotWriteSubscriptions_...`) · Real e2e none
- State: DONE — Built: an Owner starts a 14-day Pro trial from the Free plan; the subscription becomes Trialing with the Pro limits until the end date; one trial per account per plan family, kept across expiry; a repeat of the running trial returns it and changes nothing; a paid, provider-owned or already-trialed account is refused with a stable code. The write is one bounded database function because the tenant login cannot write subscriptions (see Lane decisions). Not built: no source-Trial entitlement rows (D01 derives entitlements; the plan resolver gives the limits); no repeat-trial override by the operator.

### UC-BIL-B04 End a trial by converting or expiring
- Capability: B. BIL-002 Subscription lifecycle
- Actors and permission: System (lifecycle worker).
- Preconditions: Subscription is Trialing and the trial end passed.
- Input: Subscription id, time.
- Output: Active (payment method present) or back to Free; reminder sent before.
- Main flow: 1. Worker finds ended trials. 2. With a payment method it activates; otherwise it moves to Free. 3. Entitlements re-derive.
- No-op / rejection / concurrency / retry: Re-run is a no-op. Never deletes product data.
- UI states: Banner for trial end; success; read-only after expiry.
- Rules: Product §28, §30 BIL-011; spec BILREQ018, BILREQ021.
- Acceptance: Given a trial past its end without a payment method, when the worker runs twice, then the account is on Free once.
- Evidence: BE `BillingLifecycleDecider`, `BillingLifecycleStore.ApplyAsync`, `Subscription.EndTrial`, `BillingLifecycleService` · FE trial banner in `billing-subscription-surface.tsx` · Design none · Tests Domain `SubscriptionTrialEndTests`, Application `BillingSubscriptionLifecycleTests`, Integration `BillingLifecycleRealRoleTests` · Real e2e none
- State: DONE — Built: a platform-managed trial past its end moves the account to the default Free plan as an Active subscription (status through the closed transition table, audited on the account), once: the second pass changes nothing; no data is deleted; the page shows the end date and what happens then. Not built: conversion with a payment method is the provider's (a provider-linked trial is moved only by provider events; payment methods are K); no reminder before the end (S06).

### UC-BIL-B05 Renew a subscription at period end
- Capability: B. BIL-002 Subscription lifecycle
- Actors and permission: System.
- Preconditions: Subscription is Active and its period ended.
- Input: Subscription id.
- Output: New period, an invoice, a renewal fact.
- Main flow: 1. Worker renews. 2. Billing starts the next period. 3. Billing issues the invoice (UC-BIL-L04).
- No-op / rejection / concurrency / retry: Duplicate run renews once (operation identity).
- UI states: Success; pending while payment settles.
- Rules: Product §25; spec BILREQ018, BILREQ105.
- Acceptance: Given an active subscription at period end, when renewal runs twice, then one new period exists.
- Evidence: BE `BillingLifecycleDecider.Decide` and `NextFreePeriod`, `Subscription.Renew` (actor optional), `BillingLifecycleStore` · FE none · Design none · Tests Application `BillingSubscriptionLifecycleTests`, Domain `SubscriptionTrialEndTests`, Integration `BillingLifecycleRealRoleTests` (`AFreeSubscriptionRenewsOnce_...`) · Real e2e none
- State: DONE — Built: a Free subscription whose period ended gets the next monthly period once (continuing from the old end, or from now after a long gap); a repeat run renews nothing. Renewal of a paid subscription is the provider's: its period moves on provider events (UC-BIL-N, P), and the worker never extends a paid period without payment. Not built: the invoice and renewal fact (L04, U01); no scheduled downgrade at the boundary (C02).

### UC-BIL-B06 Expire a subscription
- Capability: B. BIL-002 Subscription lifecycle
- Actors and permission: System.
- Preconditions: Subscription ended and cannot renew.
- Input: Subscription id.
- Output: Status Expired; account falls to Free limits.
- Main flow: 1. Worker marks it expired. 2. Entitlements re-derive. 3. Product data stays.
- No-op / rejection / concurrency / retry: Re-run is a no-op.
- UI states: Read-only banner when over limit.
- Rules: Product §22 BIL-008, §30; spec BILREQ013.
- Acceptance: Given an expired subscription, when the plan resolver runs, then limits are Free's and no data is removed.
- Evidence: BE `BillingLifecycleDecider.Decide`, `Subscription.Expire` (actor optional), `BillingLifecycleStore`, `BillingPlanResolver` (Trialing counts, an ended period never gives a paid plan) · FE ended banner in `billing-subscription-surface.tsx` · Design none · Tests Application `BillingSubscriptionLifecycleTests`, Domain `SubscriptionTrialEndTests`, Integration `BillingLifecycleRealRoleTests` · Real e2e none
- State: DONE — Built: an Active paid subscription the platform manages (no provider id, no scheduled cancellation) past its period end becomes Expired, once and audited, and the account is back on a Free subscription of its own within the same worker; the plan resolver already gave Free limits, and nothing is removed. A provider-owned row and a row with a scheduled cancellation are not touched. Not built: the read-only banner for an account over the Free limits (needs the over-limit reason, E04); PastDue, Unpaid and Incomplete follow the delinquency rules (S).

## C. BIL-003 Subscription transition policy

### UC-BIL-C01 Refuse an invalid subscription transition
- Capability: C. BIL-003 Subscription transition policy
- Actors and permission: System.
- Preconditions: A change is requested on a subscription.
- Input: Target state or plan.
- Output: Either the allowed transition or a stable rule error; nothing else changes.
- Main flow: 1. Domain checks status. 2. Canceled and Expired cannot change plan. 3. A repeat of the current plan is a no-op.
- No-op / rejection / concurrency / retry: No-op bumps no version and raises no event. Rule code `Billing_Subscription_CannotChangePlanOfInactive`.
- UI states: Error shown as a plain message.
- Rules: Product §22 BIL-008; spec BILREQ013, BILREQ015.
- Acceptance: Given a Canceled subscription, when a plan change is attempted, then it is rejected and the row is unchanged.
- Evidence: BE `backend/src/Notrelix.Domain/Billing/Subscriptions/Subscription.cs`, `Rules/SubscriptionStatusTransitions.cs`, `Rules/SubscriptionRules.cs`, `BillingEventDecider` (provider events ask the same table) · FE none · Design none · Tests `backend/tests/Notrelix.Domain.Tests/Billing/Subscriptions/SubscriptionStatusTransitionTableTests.cs`, `SubscriptionTransitionMatrixTests.cs`, `SubscriptionProviderStateTests.cs`, Application `BillingEventDeciderTests`, Integration `BillingOverdueAndCancelRealRoleTests` (`AnEndSchedule_ReportedLate_...`) · Real e2e none
- State: DONE — Built: the aggregate asks one closed table (`SubscriptionStatusTransitions`) for every status change; a theory tests all 49 pairs, and a refused transition leaves status, version and events unchanged. Provider events reach the table through `BillingEventDecider`. Decision (lead, 2026-12-30): Incomplete becomes Active only when the provider reports the first payment settled; a renewal refuses it, and the operator cannot change the plan of a subscription the provider still bills, Unpaid and Incomplete included. Otherwise it only cancels or expires.

### UC-BIL-C02 Apply a scheduled change at the period boundary
- Capability: C. BIL-003 Subscription transition policy
- Actors and permission: System.
- Preconditions: A downgrade or cancellation is scheduled.
- Input: Subscription id, effective time.
- Output: The plan or status changes only at the boundary; entitlements follow.
- Main flow: 1. The provider reports the end of a subscription it bills; the lifecycle worker reads due changes of the others. 2. Billing applies each once. 3. Facts are published.
- No-op / rejection / concurrency / retry: Duplicate run applies once. Upgrade timing is immediate, downgrade at the boundary.
- UI states: Pending change shown until applied.
- Rules: Product §31, §32, §33; spec BILREQ015, BILREQ022, BILREQ023.
- Acceptance: Given a downgrade scheduled for 2027-01-01, when the worker runs after that time twice, then the plan is lower once.
- Evidence: BE `BillingEventStore` (`customer.subscription.deleted`), `BillingLifecycleDecider` (`BillingLifecycleAction.Cancel`), `BillingLifecycleStore` · FE `billing-subscription-surface.tsx` (the pending end and its date) · Design none · Tests Application `BillingSubscriptionLifecycleTests`, Integration `BillingOverdueAndCancelRealRoleTests` (`AScheduledEndNoProviderKnows_...`, `AnEndIsAskedAtTheProvider_...`) · Real e2e `frontend/e2e/real/billing-overdue-and-cancel.real.e2e.spec.ts`
- State: HARDENING — Built: a scheduled cancellation is applied once at the boundary, by the provider's report or, for a subscription no provider bills, by the lifecycle worker. A scheduled lower plan is applied by the provider at the boundary and followed once from its report (a second or concurrent pass changes nothing); a report without the schedule withdraws it here, and reconciliation reads again if the report was lost and releases a spent schedule. Only a subscription the provider bills can have a lower plan scheduled. Missing: not run against Stripe test mode.

## D. BIL-004 Entitlement model

### UC-BIL-D01 Derive entitlements from a subscription
- Capability: D. BIL-004 Entitlement model
- Actors and permission: System.
- Preconditions: Subscription or plan revision changed.
- Input: Account id, plan revision.
- Output: Entitlement rows with source Subscription, scope Account, lineage; stale ones expired.
- Main flow: 1. Billing reconciles on each change. 2. Rows are created, changed or expired. 3. History stays.
- No-op / rejection / concurrency / retry: Concurrent reconcile is safe; same input yields the same rows.
- UI states: None directly.
- Rules: Product §36, §37 BIL-013, §40; spec BILREQ024, BILREQ026-028, BILREQ106.
- Acceptance: Given a plan change, when reconcile runs twice, then entitlements match the new plan once.
- Evidence: BE `backend/src/Notrelix.Application/Features/Billing/Entitlements/Services/BillingLimitResolver.cs` (an active grant first, the plan of the subscription otherwise), `backend/src/Notrelix.Application/Features/Billing/Plans/BillingPlanResolver.cs` (which revision applies in each subscription state) · FE none · Design none · Tests Application `BillingCapabilityFactsProviderTests`, `BillingPlanTests` (a kept revision, an archived one, past due, canceled, a plan the catalog no longer holds) · Real e2e `frontend/e2e/real/billing-plan.real.e2e.spec.ts` (limits follow a plan change)
- State: DONE — Decided 2026-12-24: a limit is worked out from the subscription each time it is read, so a plan change needs no reconcile and there is no second record that can disagree; rows with source Subscription are not made, and nothing caches a limit (UC-BIL-U02). `BillingPlanTests` covers the revision per subscription state; `billing-plan` (real, passed 2026-12-30) shows limits following a plan change.

### UC-BIL-D02 Grant a manual entitlement override
- Capability: D. BIL-004 Entitlement model
- Actors and permission: the platform operator (owner decision 2026-10-31); support access to tenant data is a later, consent-based step and is not part of this.
- Preconditions: Account exists.
- Input: Account scope (workspace scope is not built), FeatureCode, limit or unlimited, reason, optional expiry.
- Output: An Entitlement with source Manual and an audit entry.
- Main flow: 1. Operator submits. 2. Billing validates. 3. Row is created and audited.
- No-op / rejection / concurrency / retry: a reason is required; an unknown FeatureCode is a validation error; a second override for the same feature is added, not refused: the one granted last applies, and the earlier one applies again when it is revoked or expires (overrides granted before the grant date was stored have none: they lose to every dated one, between two of them the id decides, and the operator API answers no date for them); no reason or an unknown account writes nothing.
- UI states: Operator console, tenant detail (overrides table and grant form).
- Rules: Product §40, §41; spec BILREQ029, BILREQ030, BILREQ103.
- Acceptance: Given an operator, when they grant an override, then it wins by precedence and is audited.
- Evidence: BE `POST /operator/v1/accounts/{accountId}/billing/overrides` (`Operator.Billing.GrantOverride`), `BillingCapabilityFactsProvider` (an active entitlement is the effective limit) · FE `frontend/apps/operator` tenant detail · Design none · Tests Application `OperatorBillingServiceTests` (21), Integration `OperatorConsoleIntegrationTests` (29: the tenant sees the overridden limit, audit row with before and after) · Real e2e none
- Lead decision (2026-12-31): overrides stay at account scope; workspace scope is out.
- State: DONE — Granted from the operator console at account scope, audited, and applied by every limit read.

### UC-BIL-D03 Revoke or let a manual override expire
- Capability: D. BIL-004 Entitlement model
- Actors and permission: the platform operator, as UC-BIL-D02.
- Preconditions: An override exists.
- Input: Entitlement id, reason.
- Output: Status Revoked or Expired; decisions fall back to the plan.
- Main flow: 1. Operator revokes, or time passes. 2. Resolution ignores it. 3. Fact is published.
- No-op / rejection / concurrency / retry: only Manual overrides are revoked from the console (a subscription-sourced entitlement is refused); a reason and the expected version are required; a second revoke is a no-op that writes no audit row.
- UI states: Operator console, tenant detail (revoke with a reason).
- Rules: Product §43; spec BILREQ030, BILREQ031.
- Acceptance: Given an expired override, when a decision is made, then the plan limit applies.
- Evidence: BE `POST /operator/v1/billing/overrides/{entitlementId}/revoke` (`Operator.Billing.RevokeOverride`), `Entitlement.Revoke`, `MarkExpired`, `IsActiveAt` and the expiry filter in `BillingCapabilityFactsProvider` · FE `frontend/apps/operator` tenant detail · Design none · Tests Application `OperatorBillingServiceTests` (21), `BillingCapabilityFactsProviderTests`, Integration `OperatorConsoleIntegrationTests` (29) · Real e2e none
- Lead decision (2026-12-31): overrides stay at account scope; workspace scope is out.
- State: DONE — A revoke ends a manual override at once. An override past its expiry stops applying when it is read, and the lifecycle worker then marks it Expired and publishes the fact.

## E. BIL-005 Entitlement evaluation

### UC-BIL-E01 Resolve a capability decision for a workspace
- Capability: E. BIL-005 Entitlement evaluation
- Actors and permission: Any product context through `IBillingCapabilityFacts` (server only).
- Preconditions: Account and workspace known.
- Input: Account id, workspace id, capability code, requested amount.
- Output: Available or not, limit, used, remaining.
- Main flow: 1. Billing picks the winning active, unexpired entitlement (workspace scope before account, newest first). 2. With none, the plan limit applies. 3. Explicit unlimited differs from zero.
- No-op / rejection / concurrency / retry: Zero limit means unavailable; unknown capability means unavailable. Read only.
- UI states: None (consumers show the result).
- Rules: Product §37 BIL-013, §41, §42 BIL-015; spec BILREQ024, BILREQ029, BILREQ032.
- Acceptance: Given a workspace-scope entitlement and an account-scope one, when resolved, then the workspace one wins. Given limit 0, then not available.
- Evidence: BE `Features/Billing/Entitlements/Services/BillingCapabilityFactsProvider.cs` · FE none · Design none · Tests `backend/tests/Notrelix.Application.Tests/Features/Billing/``BillingCapabilityFactsProviderTests.cs` · Real e2e `frontend/e2e/real/feature-availability.real.e2e.spec.ts` (through UC-BIL-E02)
- State: DONE — Decided 2026-12-24: a limit is read each time, so there is no entitlement version and no cache. Asked about another account inside a request, the fact never carries that account's grant (`BillingTableIsolationRealRoleTests`, application login). Seat and storage use is counted per call (up to three reads).

### UC-BIL-E02 See what billing grants, with limit and use
- Capability: E. BIL-005 Entitlement evaluation
- Actors and permission: Billing managers (`ViewBilling`: Account Owner, or a delegate through a custom role).
- Preconditions: Caller holds the workspace.
- Input: Workspace id.
- Output: One row each for automation rules, member seats, guest seats, storage: granted, unlimited, limit, used, remaining.
- Main flow: 1. Pipeline authorizes. 2. Handler asks the facts seam per capability. 3. Storage is shown to two decimals.
- No-op / rejection / concurrency / retry: Same NotFound for outsiders. Read only.
- UI states: Loading, success, error, permission denied, meter at limit.
- Rules: Product §100; spec BILREQ052, BILREQ099.
- Acceptance: Given Pro, when a billing manager opens billing, then automation shows `N of 100` and seats `N of 500`.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/billing/capabilities` (Billing.Capabilities.List, `GetWorkspaceBillingCapabilitiesQueryHandler`) · FE `billing/billing-capabilities-page.tsx`, `billing/billing-api.ts` (`capabilities`) · Design `Final-Billing.dc.html` `tong-quan` · Tests `backend/tests/Notrelix.Application.Tests/Features/Billing/``GetWorkspaceBillingCapabilitiesTests.cs`, `backend/tests/Notrelix.Integration.Tests/Rls/BillingUsagePolicyTests.cs` · Real e2e `frontend/e2e/real/feature-availability.real.e2e.spec.ts`, `billing-plan.real.e2e.spec.ts`
- State: DONE — Real run of 2026-12-30 on the real backend: a Pro account reads `N of 100` automation rules and `N of 500` member seats; screenshots read in Vietnamese and English, 1440, 1024 and 390 px, light and dark. Compared with `tong-quan`: the artboard's two columns, the use per workspace (UC-BIL-H04) and the metered runs (UC-BIL-G, H) are not built; the page is one column of limits. A mounted or refocused page reads again; there is no push to an open page, and this use case asks for none.

### UC-BIL-E03 Fail closed when the decision cannot be made
- Capability: E. BIL-005 Entitlement evaluation
- Actors and permission: System.
- Preconditions: Entitlement data or usage read fails.
- Input: Capability request.
- Output: Denied with a retryable error, never granted by default.
- Main flow: 1. Facts provider throws or returns nothing. 2. Consumer denies. 3. Error is logged with a correlation id.
- No-op / rejection / concurrency / retry: Missing fact is treated as not available (capacity path uses a zero ceiling).
- UI states: Error, retry.
- Rules: Product §89 BIL-030, §90; spec BILREQ032, BILREQ128.
- Acceptance: Given a failing usage read, when a seat is requested, then the request is refused, not admitted.
- Evidence: BE `backend/src/Notrelix.Application/Features/Billing/Entitlements/Services/BillingAvailability.cs` (any fault while deciding becomes `billing.unavailable`, 503 with Retry-After), `BillingUsageReader` (a usage count the caller may not read is an error, before it was zeros), `BillingDecision` (a missing answer is no admission) · FE `create-workspace-dialog.tsx`, `pending-invitations.copy.ts` (says that nothing changed and to try again) · Design none · Tests Application `BillingDecisionFailureTests` (each of the reads broken in turn, no plan in the catalog, no answer at all, a cancelled request stays a cancellation), `UpdateMemberRoleSeatTests`, `BillingCapacityActionsTests`; API `PlanRefusalProblemTests`; Integration `BillingUsagePolicyTests` · Real e2e none (a fault cannot be injected through the product)
- State: DONE — Built: the seat, the capability read, the workspace limit and the automation capacity refuse when a read fails, and the write they guard does not happen. A second defect was closed with it: the account usage function answered 0 seats, 0 guests and 0 bytes to a caller without access, which a limit check reads as free space; it answers nothing now and the reader refuses. The seat gate is a required constructor argument everywhere. Line 4: no real-stack journey, because a failing read cannot be produced from outside; the fault-injection tests are the proof, with the precedent of UC-BIL-B05 (a System row without a screen).

### UC-BIL-E04 Give a stable reason for every denial
- Capability: E. BIL-005 Entitlement evaluation
- Actors and permission: System; consumers and UI.
- Preconditions: A capability decision is negative.
- Input: Capability request.
- Output: A reason code: not entitled, limit reached, billing past due, unavailable.
- Main flow: 1. Facts return a reason. 2. API maps it to a stable error. 3. UI picks the right next step (UC-BIL-T03).
- No-op / rejection / concurrency / retry: Reason never leaks plan internals to people without billing rights.
- UI states: Not entitled, limit reached, permission denied.
- Rules: Product §101; spec BILREQ033, BILREQ056, BILREQ099.
- Acceptance: Given limit reached, when creation is refused, then the error code is the limit code, not a generic 403.
- Evidence: BE `backend/src/Notrelix.Application/Features/Billing/Public/BillingRefusal.cs` (one vocabulary: `not_included`, `limit_reached`, `on_hold`, `unavailable`), `ProblemDetailsMapper` (the `planReason` member next to the rule code), `MemberSeatRefusal`, `BillingCapacityActions`, `CreateWorkspace` · FE `frontend/packages/foundation/contracts/src/client/plan-refusal.ts` · Design none · Tests Application `BillingDecisionFailureTests`, `BillingCapacityActionsTests`, `CreateWorkspaceCommandHandlerTests`, `AcceptInvitationCommandHandlerTests`; API `PlanRefusalProblemTests`; Integration `BillingSeatPathsRealRoleTests` (the code and the reason over HTTP on every way of joining) · Real e2e `frontend/e2e/real/seat-limit.real.e2e.spec.ts` and `workspace-create.real.e2e.spec.ts` (`limit_reached`), `billing-overdue-and-cancel.real.e2e.spec.ts` (`on_hold`), all passed 2026-12-24
- State: DONE — Real run of 2026-12-30 on the real backend: `seat-limit`, `workspace-create` and `workspace-member-changes` specs passed; screenshots read in Vietnamese and English, 1440, 1024 and 390 px, light and dark for the role dialog, the role menu and the create-workspace dialog. The refusal words named the workspace Owner or nobody; they name an account owner now (decision of 2026-12-29). The overdue refusal (`on_hold`) passed in `billing-overdue-and-cancel`.

## F. BIL-006 Product entitlement contract

### UC-BIL-F01 Admit a member or guest seat when an invitation is accepted
- Capability: F. BIL-006 Product entitlement contract
- Actors and permission: Invited person (server-side gate in Workspaces).
- Preconditions: Invitation is valid; workspace has a plan.
- Input: Account, workspace, user, member or guest.
- Output: Seat admitted, or refused with a seat-limit error.
- Main flow: 1. Workspaces asks `IBillingSeatGate.AdmitAsync`. 2. A person who already holds that kind of seat in the account is admitted. 3. Otherwise a free seat must exist.
- No-op / rejection / concurrency / retry: At the limit: refused, nothing is added. A retry of an accepted invitation does not take a second seat. Past-due blocking is UC-BIL-S02.
- UI states: Seat-limit dialog (UC-BIL-T02), error.
- Rules: Product §81, §84, §91; owner decision 46; spec BILREQ090, BILREQ035.
- Acceptance: Given Free with 10 members, when an eleventh accepts, then acceptance is refused. Given an existing member of another workspace of the account, then admitted.
- Evidence: BE `Features/Billing/Entitlements/Services/BillingSeatGate.cs`, call in `Features/Workspaces/Invitations/Services/InvitationAcceptanceService.cs` · FE `frontend/packages/features/workspace/src/web/billing/``billing-dialogs.tsx` · Design `Final-Billing.dc.html` `het-cho` · Tests `backend/tests/Notrelix.Application.Tests/Features/Billing/``BillingPlanTests.cs`, `backend/tests/Notrelix.Integration.Tests/Auth/InvitationTokenFlowHttpTests.cs` · Real e2e `frontend/e2e/real/seat-limit.real.e2e.spec.ts` 1 (real stack: the owner and nine invited people hold the ten seats of the Free plan; the eleventh accepts in the pending-invitations menu and is refused with the seat message, still ten members and the invitation Pending, an API retry answers 4xx; a person already seated is admitted to a second workspace of the account at the limit; a repeated accept takes no second seat) · Design 1 px `frontend/e2e/mock/design-fidelity-seat-limit.mock.e2e.spec.ts` 6 (`het-cho` at 1440, light and dark: box geometry within 1 px, fonts and radii exact, ten pixel surfaces per mode; the dialog was corrected to the artboard in input height and weight, role select radius and type, and the dark panel, buttons and alert) · Foundation lane proof: Integration `BillingSeatAdmissionIntegrationTests` 2 (the Free plan refuses an eleventh member; a person already seated in another workspace of the account is admitted; two people admitted at once leave one admitted and the account at ten, red without the lock, green with it)
- State: DONE: set by the foundation finish lane pull request 2026-11-03. Built: the gate is a required constructor argument on invitation accept, direct add, member activate and custom-role assign; two Integration tests on PostgreSQL prove the limit, the existing-seat rule and the concurrent last seat, and admission is serialised per account with `pg_advisory_xact_lock` inside the request transaction (the race was real: two admitted at the last seat without it); a real-stack journey at the limit shows the refusal in the browser and through the API without a production backdoor (ten registered people); the `het-cho` artboard state is held to 1 px in light and dark. A retry of an accepted invitation takes no second seat (the invitation is no longer pending).

### UC-BIL-F02 Require an active subscription for a protected request
- Capability: F. BIL-006 Product entitlement contract
- Actors and permission: System (access-facts provider).
- Preconditions: A request implements `IRequireSubscription`.
- Input: Account id, minimum tier.
- Output: Satisfied or denied inside the access policy.
- Main flow: 1. Access facts ask `IBillingSubscriptionFacts.SatisfiesRequirementAsync`. 2. Billing compares tier. 3. Policy only reads the boolean.
- No-op / rejection / concurrency / retry: Production never uses the dev bypass; `DevNull` is refused outside Development and Testing.
- UI states: Not entitled message.
- Rules: Product §37 BIL-013; spec BILREQ090; decision 108 (no plan gates in Work Management now).
- Acceptance: Given a request needing Pro, when the account is Free, then it is denied.
- Evidence: BE `Features/Billing/Subscriptions/Services/BillingSubscriptionFactsProvider.cs`, `Common/Requests/Gates/IRequireSubscription.cs` · FE none · Design none · Tests `BillingSubscriptionFactsProviderTests.cs`, `PostgresAccessFactsProviderTests.cs` · Real e2e none
- Lead decision (2026-12-31): compare capabilities, never the tier.
- State: DONE — A marked request needs a current active or trialing subscription, of any tier; what a plan includes is asked as a capability (`IRequireFeature`). No product request uses the marker today, by the owner decision that Work Management has no plan gates.

### UC-BIL-F03 Stop an upload that exceeds storage
- Capability: F. BIL-006 Product entitlement contract
- Actors and permission: Member uploading a file (server-side).
- Preconditions: Plan has a storage limit.
- Input: Workspace id, file size.
- Output: Upload refused with a storage-limit reason, or accepted.
- Main flow: 1. Documents or Work Management asks for the storage capability. 2. Billing decides from account-wide bytes. 3. Product enforces.
- No-op / rejection / concurrency / retry: Existing files are never removed on downgrade.
- UI states: Limit reached, not entitled.
- Rules: Product §83, §91; spec BILREQ051.
- Acceptance: Given 2 GB used on Free, when a file is uploaded, then it is refused.
- Evidence: BE `backend/src/Notrelix.Application/Features/Billing/Entitlements/Services/BillingStorageGate.cs` (exact bytes against the plan, the account locked for the last check), `backend/src/Notrelix.Application/Features/Collaboration/Attachments/Services/AttachmentStorageQuota.cs` (one check for items, pages and chat, streamed or sent straight to the store), `ops.billing_storage_used` in `backend/src/Notrelix.Infrastructure/Data/Rls/RlsSqlScripts/018_billing_usage.sql`, index `ix_attachments_account_stored_bytes` · FE `item-page.copy.ts`, `doc-page.copy.ts`, `chat.copy.ts` (en and vi) name the reason and an account owner; Retry stays on items and pages · Design none (existing upload rows) · Tests Integration `BillingStorageLimitRealRoleTests` (over HTTP on the application role: the last byte, one byte too many, six uploads at once, an account over its limit, a link), `BillingUsagePolicyTests` (what is counted, who may read it, the query plan); Application `BillingStorageGateTests`, `UploadBoardItemAttachmentTests`, `PageAttachmentTests`, `ChatMessageAttachmentTransfersTests`; unit `item-file-upload.unit.test.ts`, `attachment-uploads.unit.test.ts`, `attachment-model.unit.test.ts` · Real e2e `frontend/e2e/real/plan-limits.real.e2e.spec.ts` (passed 2026-12-25: a file is refused and names who can change it, the stored files stay usable, a file can be deleted, Retry stores the file once there is room) · Screens reviewed 2026-12-25 in Vietnamese at 1440, 1024 and 390 px, light and dark: an item, a page and a chat message; axe finds nothing serious on items and pages. In chat it names the muted channel in the sidebar, which UC-CHT-G08 and UC-CHT-I02 already carry.
- State: DONE — Built: a file on an item, a page or a chat message is refused with `attachment.storage_limit_reached` when the account has no room; the row is not made and the object is erased. Stored files stay readable and deletable. Decided 2026-12-24: an overdue payment does not stop uploads; the message names no numbers, because the person may not see billing; a deleted file counts until it is erased.

### UC-BIL-F04 Count seats the same way on every way of joining
- Capability: F. BIL-006 Product entitlement contract
- Actors and permission: System.
- Preconditions: Someone becomes a member or guest by link, direct add or SSO.
- Input: Account, workspace, user.
- Output: Same seat rule as UC-BIL-F01.
- Main flow: 1. Each join path calls the seat gate. 2. Refusal leaves membership unchanged.
- No-op / rejection / concurrency / retry: Needs Workspaces cooperation; Billing does not write membership.
- UI states: Seat-limit error.
- Rules: Product §77, §84; spec BILREQ090; cross-team: [cross-team-dependencies](../cross-team-dependencies.md) section 16.
- Acceptance: Given the seat limit reached, when a member is added directly, then it is refused.
- Evidence: BE `UpdateMemberRole` (Guest to or from any other role), `CreateWorkspace` (the creator), `AddMember`, `ActivateMember`, `InvitationAcceptanceService`, `AssignCustomRoleCommand`, all through `IBillingSeatGate.AdmitAsync`; `backend/src/Notrelix.Infrastructure/Data/Rls/RlsSqlScripts/018_billing_usage.sql` (one definition of who takes which seat, used by the count and by the check) · FE `workspace-members.copy.ts`, `pending-invitations-menu.tsx`, `create-workspace-dialog.tsx` name the reason and who can change it · Design none (existing dialogs and rows) · Tests Integration `BillingSeatPathsRealRoleTests` (over HTTP on the application role: each way of joining at the limit and with one seat free, guest seats apart, two ways at once for the last seat, workspaces created at once, an account over its limit, a restored workspace, a custom role, a guest with a custom role who becomes a member on a full plan), component `members-custom-role-to-built-in.component.test.tsx`, `SsoSignInAppRoleTests` (a sign-in through SSO makes no workspace member); Application `UpdateMemberRoleSeatTests` · Real e2e `frontend/e2e/real/seat-limit.real.e2e.spec.ts` (1 passed 2026-12-24: accepting, raising a guest and creating a workspace at the limit), `workspace-create.real.e2e.spec.ts` (a Pro account holds five workspaces and is refused the sixth), `workspace-member-changes.real.e2e.spec.ts` (2 passed)
- State: DONE — Real run of 2026-12-30 on the real backend: `seat-limit`, `workspace-create` and `workspace-member-changes` specs passed; screenshots read in Vietnamese and English, 1440, 1024 and 390 px, light and dark for the role dialog, the role menu and the create-workspace dialog. The refusal words named the workspace Owner or nobody; they name an account owner now (decision of 2026-12-29). The direct add at the limit stays proven over HTTP by `BillingSeatPathsRealRoleTests`.

## G. BIL-007 Usage event/record contract

### UC-BIL-G01 Ingest a metered usage fact once
- Capability: G. BIL-007 Usage event/record contract
- Actors and permission: Producer context (Automation executions, others) through a Billing port.
- Preconditions: A source operation succeeded.
- Input: Account, workspace, metric key, quantity, logical event id, time.
- Output: One accepted usage record in the ledger.
- Main flow: 1. Producer sends the fact after commit. 2. Billing dedups by logical id. 3. Ledger row is appended.
- No-op / rejection / concurrency / retry: Same id and payload returns the earlier result; same id with another payload conflicts. Failed source operations send nothing.
- UI states: None.
- Rules: Product §46-§50 BIL-017, BIL-018, §93 BIL-031; spec BILREQ043-045, BILREQ091, BILREQ136.
- Acceptance: Given a retried fact, when ingested twice, then usage grows once.
- Evidence: BE `Features/Billing/Usage/`, `Infrastructure/Billing/BillingUsageStore.cs`, consumer `AutomationRunUsageConsumer` of `automation.execution-succeeded` · FE none · Design none · Tests `backend/tests/Notrelix.Integration.Tests/Rls/BillingUsageMeteringRealRoleTests.cs` · Real e2e none
- Lead decision (2026-12-31): the first metric is `AUTOMATION_RUN`, one per successful execution, per account and workspace, in the calendar month (UTC). It is shown only: no plan limit, no charge, nothing is refused because of it.
- State: DONE — Proven on the worker and application logins: the same execution reported three times at once counts once, the same id with another quantity is refused, a tenant login cannot write a metered row, and no login of the product updates or deletes a ledger row. Failed and skipped executions publish nothing.

### UC-BIL-G02 Correct usage with compensating evidence
- Capability: G. BIL-007 Usage event/record contract
- Actors and permission: System or billing operator (principal as in UC-BIL-D02).
- Preconditions: A wrong fact was accepted.
- Input: Original fact id, corrected quantity, reason.
- Output: A reversal or adjustment row; totals follow; history stays.
- Main flow: 1. Correction submitted. 2. Billing appends a compensating row. 3. Aggregate rebuilds.
- No-op / rejection / concurrency / retry: Never edits history. Repeat of the same correction is a no-op.
- UI states: None.
- Rules: Product §53, §52 BIL-019; spec BILREQ049.
- Acceptance: Given a correction, when totals are read, then they equal original plus adjustment.
- Evidence: BE `OperatorUsageService`, `operators.billing_correct_usage` (`068_billing_usage_repair.sql`) · FE `frontend/apps/operator/src/screens/usage.tsx` · Design none · Tests `backend/tests/Notrelix.Integration.Tests/Operators/OperatorUsageRepairIntegrationTests.cs` · Real e2e none
- Lead decision (2026-12-31): a correction comes from the operator console, needs a reason and an operation id as its key, and appends a compensating row.
- State: DONE — Proven on the operator login: the correction appends one row that brings the run to the asked quantity, moves its month, and is audited; a repeat of the same operation appends nothing. The operator names the run by its execution id; the console lists no runs.

## H. BIL-008 Usage aggregation

### UC-BIL-H01 Read current-period usage
- Capability: H. BIL-008 Usage aggregation
- Actors and permission: Billing managers.
- Preconditions: Metered metric exists.
- Input: Account, metric.
- Output: Used and limit for the period.
- Main flow: 1. Billing sums accepted facts for the period. 2. UI shows a meter.
- No-op / rejection / concurrency / retry: Read only.
- UI states: Loading, success, error.
- Rules: Product §54; spec BILREQ046, BILREQ136.
- Acceptance: Given 40 runs in the month, when read, then the meter shows 40.
- Evidence: BE `GetBillingUsage` (`GET .../billing/usage`) · FE `billing-capabilities-surface.tsx` (runs box) · Design `Final-Billing.dc.html` `tong-quan` (the box is drawn from the page's own parts) · Tests `backend/tests/Notrelix.Integration.Tests/Rls/BillingUsageMeteringRealRoleTests.cs`, `billing-runs.interaction.component.test.tsx` · Real e2e none
- State: DONE — Plans and billing shows the month's successful runs. No limit is shown because none exists. Proven over HTTP on the application login and in a component test; the page was not opened in a browser.

### UC-BIL-H02 Close a usage period and start the next
- Capability: H. BIL-008 Usage aggregation
- Actors and permission: System.
- Preconditions: Period end reached.
- Input: Account, period.
- Output: Period closed; new period opens; history stays.
- Main flow: 1. Worker closes periods. 2. Late facts follow the late-usage rule. 3. Next period starts at zero.
- No-op / rejection / concurrency / retry: Reset never deletes history. Re-run is a no-op.
- UI states: None.
- Rules: Product §55 BIL-020, §56; spec BILREQ046-048.
- Acceptance: Given period end, when it closes twice, then one new period exists.
- Evidence: BE `UsagePeriod.Counting` · FE none · Design none · Tests `backend/tests/Notrelix.Domain.Tests/Billing/Usage/UsagePeriodTests.cs`, `backend/tests/Notrelix.Integration.Tests/Rls/BillingUsageMeteringRealRoleTests.cs` · Real e2e none
- Lead decision (2026-12-31): usage that arrives after a period closed counts in the period open on arrival and keeps its original time.
- State: DONE — A month closes when it ends: no job writes anything to close it, so two workers cannot close one period twice. A fact that arrives after its month ended counts in the month open on arrival and keeps its own time; the past month's total stays; the next month starts at zero.

### UC-BIL-H03 Rebuild a usage aggregate from the ledger
- Capability: H. BIL-008 Usage aggregation
- Actors and permission: System repair path.
- Preconditions: Totals look wrong.
- Input: Account, metric.
- Output: Total recomputed and compared.
- Main flow: 1. Repair reads the ledger. 2. Billing rebuilds the aggregate. 3. Difference is logged.
- No-op / rejection / concurrency / retry: Privileged; repeatable.
- UI states: None.
- Rules: Product §52 BIL-019; spec BILREQ050, BILREQ136.
- Acceptance: Given a drifted total, when rebuilt, then it equals the ledger sum.
- Evidence: BE `BillingUsageRepairRunner`, `ops.billing_repair_usage` (`068_billing_usage_repair.sql`) · FE operator console, Usage panel · Design none · Tests `backend/tests/Notrelix.Integration.Tests/Operators/OperatorUsageRepairIntegrationTests.cs` · Real e2e none
- Lead decision (2026-12-31): the repair runs as the worker on a schedule and on demand from the operator console; it never deletes ledger rows.
- State: DONE — The worker checks every account every reconcile interval (6 hours) and the operator can run it for one account. A total that differs from its ledger sum is logged and set to it; no ledger row is changed.

### UC-BIL-H04 See usage split across the account's workspaces
- Capability: H. BIL-008 Usage aggregation
- Actors and permission: Billing managers.
- Preconditions: Account has several workspaces.
- Input: Workspace id.
- Output: Seats, runs and storage used, per workspace and in total.
- Main flow: 1. Overview loads account usage. 2. UI shows per-workspace shares.
- No-op / rejection / concurrency / retry: Counts only; a caller sees workspaces they hold or counts without names.
- UI states: Loading, success, error.
- Rules: Product §77, §84; spec BILREQ052, BILREQ082.
- Acceptance: Given two workspaces, when a manager opens the overview, then both appear and the total matches.
- Evidence: BE `ops.billing_usage_by_workspace` (`067_billing_usage_metering.sql`) · FE `billing-capabilities-surface.tsx` · Design `Final-Billing.dc.html` `tong-quan` · Tests `backend/tests/Notrelix.Integration.Tests/Rls/BillingUsageMeteringRealRoleTests.cs` · Real e2e none
- Lead decision (2026-12-31): name the workspaces the caller belongs to; the rest is one combined line with a count, no names.
- State: DONE — The reader's own workspaces are named with runs, members and stored bytes; all the others are one line with a count and their sums, without names. The read is one definer function over the monthly totals.

## I. BIL-009 Usage limit enforcement handoff

### UC-BIL-I01 Take one capacity slot for a new quota-bearing resource
- Capability: I. BIL-009 Usage limit enforcement handoff
- Actors and permission: Producer context (Automation rule creation).
- Preconditions: Capability has a ceiling (the plan's ceiling holds for the whole account, across its workspaces); the request is inside the producer's transaction.
- Input: Operation identity: account, workspace, capability, amount, logical operation id, source resource, actor, time.
- Output: Usage row increased and one ledger row appended, atomically with the resource.
- Main flow: 1. Producer calls `IBillingCapacityActions.ConsumeAsync`. 2. Billing replays or conflicts by logical id. 3. Billing takes the account's capacity lock, the workspace's usage row consumes and the account's use (`ops.billing_capacity_used`, deleted workspaces left out) is checked against the account's limit; the ledger row is written in the same transaction.
- No-op / rejection / concurrency / retry: Replay with same payload returns AlreadyConsumed. Same id with different payload raises `CapacityOperationConflictException`. Over the ceiling the request is refused with `limit_reached`; two workspaces racing for the last slot take the lock in turn, so one wins. A grant for one workspace caps that workspace; only a grant above the account's limit lets it go past the account's limit, up to the grant.
- UI states: Limit reached on the rule form.
- Rules: Product §92-§95 BIL-031, BIL-032; spec BILREQ035-039, BILREQ107.
- Acceptance: Given one slot left, when two creates race, then one wins and one is refused. Given a retried id, then one consume.
- Evidence: BE `Features/Billing/Capacity/BillingCapacityActions.cs`, caller `Features/Automation/Rules/Commands/CreateAutomationRule/CreateAutomationRule.cs` · FE none · Design none · Tests `backend/tests/Notrelix.Application.Tests/Features/Billing/``BillingCapacityActionsTests.cs`, `backend/tests/Notrelix.Application.Tests/Features/Automation/Rules/CreateAutomationRuleBillingGateTests.cs`, `backend/tests/Notrelix.Architecture.Tests/LayerRules/BillingCapacitySemanticsArchitectureTests.cs` · Real e2e none
- State: DONE — A slot is taken when a rule is turned on. Proven on the application login: two requests for the last slot, one wins; a repeat of it takes no second slot (`AutomationPlanDowngradeAppRoleTests`), and across two workspaces of one account (`AutomationRuleAccountLimitAppRoleTests`). Automation is the only producer.

### UC-BIL-I02 Give a capacity slot back when the resource is deleted
- Capability: I. BIL-009 Usage limit enforcement handoff
- Actors and permission: Producer context (Automation rule deletion).
- Preconditions: A consumed slot exists.
- Input: Operation identity as in UC-BIL-I01.
- Output: Usage decreased, a negative ledger row appended.
- Main flow: 1. Producer calls `ReleaseAsync` inside its transaction. 2. Billing replays or conflicts by logical id. 3. Usage releases.
- No-op / rejection / concurrency / retry: Release with no usage row is a no-op (AlreadyReleased). Replay safe.
- UI states: None.
- Rules: Product §94; spec BILREQ041.
- Acceptance: Given a deleted rule, when released twice, then capacity returns once.
- Evidence: BE `Features/Billing/Capacity/BillingCapacityActions.cs`, caller `Features/Automation/Rules/Commands/DeleteAutomationRule/DeleteAutomationRule.cs` · FE none · Design none · Tests `backend/tests/Notrelix.Application.Tests/Features/Billing/``BillingCapacityActionsTests.cs` · Real e2e none
- State: DONE — Proven on the application login: a delete sent twice gives the slot back once, and a slot given back in one workspace is free for another. Rules of a deleted workspace take no slot; after a restore they count again, stay on, and only another one is refused. A restored rule comes back off and takes a slot only when it is turned on (UC-AUT-A07).

### UC-BIL-I03 Keep committed usage when a limit shrinks
- Capability: I. BIL-009 Usage limit enforcement handoff
- Actors and permission: System.
- Preconditions: Plan limit falls below current usage.
- Input: Capability, new ceiling.
- Output: Ceiling reconfigured; usage kept; new consumption denied.
- Main flow: 1. Next capacity call reconciles the ceiling from the current fact. 2. Usage above it blocks consumption only.
- No-op / rejection / concurrency / retry: Missing grant means zero ceiling, never unlimited.
- UI states: Over-limit notice; read-only for new items.
- Rules: Product §34 BIL-012, §91; spec BILREQ040.
- Acceptance: Given 8 rules and a limit of 5, when a rule is created, then it is refused and the 8 stay.
- Evidence: BE `BillingCapacityActions.ReconcileLimitsAsync` · FE the notice before a cancellation (UC-BIL-I05) · Design none (the notice is drawn from the page's own parts) · Tests `backend/tests/Notrelix.Application.Tests/Features/Billing/``BillingCapacityActionsTests.cs` · Real e2e `frontend/e2e/real/plan-limits.real.e2e.spec.ts` (passed 2026-12-25: with two rules on, the limit falls to one; both stay on, the third is refused with `limit_reached`, and a rule over the limit can still be turned off), `billing-plan.real.e2e.spec.ts` (limits follow the plan)
- State: DONE — Real run of 2026-12-30 on the real backend: `plan-limits` passed (rules stay, the next is refused); the notice before a cancellation passed in `billing-overdue-and-cancel` and was read on screenshots.

### UC-BIL-I04 Repair capacity from the ledger
- Capability: I. BIL-009 Usage limit enforcement handoff
- Actors and permission: System repair path.
- Preconditions: Usage row and source resources disagree.
- Input: Account, workspace, capability.
- Output: Usage row equals ledger sum and source count.
- Main flow: 1. Repair reads ledger and source count. 2. Billing writes an adjustment row.
- No-op / rejection / concurrency / retry: Privileged; history kept.
- UI states: None.
- Rules: Product §52; spec BILREQ035, BILREQ045, BILREQ135.
- Acceptance: Given a drifted row, when repaired, then it equals the source count.
- Evidence: BE `BillingUsageRepairRunner`, `ops.billing_repair_usage` (`068_billing_usage_repair.sql`) · FE operator console, Usage panel · Design none · Tests `backend/tests/Notrelix.Integration.Tests/Operators/OperatorUsageRepairIntegrationTests.cs` · Real e2e none
- Lead decision (2026-12-31): the repair runs as the worker on a schedule and on demand from the operator console; it never deletes ledger rows.
- State: DONE — Rule capacity is compared with the rules that hold a slot; the difference is appended to the ledger as an adjustment and the usage row follows. A repeat finds nothing.

### UC-BIL-I05 Show over-limit resources before a downgrade
- Capability: I. BIL-009 Usage limit enforcement handoff
- Actors and permission: Billing managers.
- Preconditions: Plan below current usage is considered.
- Input: Target plan.
- Output: The capabilities that go over, the things over each limit by name where the caller may see them, and that only adding more is refused.
- Main flow: 1. Manager opens the preview. 2. Billing compares usage to target limits. 3. UI lists effects.
- No-op / rejection / concurrency / retry: Read only; nothing changes.
- UI states: Loading, success, error, destructive confirmation (none: non-destructive).
- Rules: Product §102; spec BILREQ023.
- Acceptance: Given 8 rules and a target limit of 5, when previewed, then 3 over-limit rules are listed.
- Evidence: BE `GET /workspaces/{workspaceId}/billing/subscription/end-preview` (`Billing.Subscription.PreviewEnd`, `ViewBilling`), `PreviewSubscriptionEndQueryHandler`, `BillingLimitResolver.ResolveOnPlanAsync`, `SubscriptionEndItemsReader` over the published ports of Workspaces, Automation and Integrations, `061_billing_over_limit.sql` · FE `billing-end-effects.tsx` in `billing-subscription-surface.tsx`, `billing/billing-api.ts` (`endPreview`) · Design none (drawn from the page's own parts) · Tests Application `PreviewSubscriptionEndQueryHandlerTests` (over, exactly at the limit, a lost capability, a grant that outlives the plan, a usage read that fails), Integration `BillingNonMemberDisclosureTests` (outsiders get one answer), `BillingOverLimitNamesRealRoleTests` (real logins: hidden workspace and other account never named), component `billing-subscription.interaction.component.test.tsx` (`cancel-over-limit`, `cancel-fits`, `cancel-checking`, `cancel-check-failed`) · Real e2e `billing-overdue-and-cancel.real.e2e.spec.ts` (everything fits; the second workspace and the sixth rule are named; passed 2026-12-30)
- State: DONE — Rule use is the account's, without deleted workspaces: the count, the refusal and the names agree. Built and proven (real run of 2026-12-30: `billing-overdue-and-cancel` passed with a second workspace and six rules against the Free limits; screenshots read in Vietnamese and English, 1440, 1024 and 390 px, light and dark): before a paid plan is cancelled the page lists each capability over the last day's limit and names what counts as over, which is what was added after the limit was full; nothing is switched off. At most ten names per limit, then how many more. A name is shown only where the caller may see it: a workspace they belong to, a person they share a workspace with, a rule of a workspace they own, a connection of the current workspace when they own it; the rest are counted. Stored files are a size and are not listed one by one. The drawn page `ha-goi` is for a lower paid plan (UC-BIL-R04).

## J. BIL-010 Billing administration

### UC-BIL-J01 Let account Owners and delegates view billing
- Capability: J. BIL-010 Billing administration
- Actors and permission: active account Owner; a delegate through a custom role.
- Preconditions: Caller is a member of the workspace.
- Input: Workspace id.
- Output: Billing reads succeed for them; a member without the right is refused and told whom to ask; a non-member gets NotFound.
- Main flow: 1. Pipeline checks `ViewBilling` on resource `billing.plan` or `billing.capability`. 2. Handler runs.
- No-op / rejection / concurrency / retry: Not entitled and not authorized are different (UC-BIL-T03).
- UI states: Permission denied hides the page and its nav.
- Rules: Product §78, §79 BIL-028; spec BILREQ054, BILREQ055.
- Acceptance: Given an account Admin who owns a workspace, when they read billing there, then permission denied. Given an account Owner who is a member, then success. Given a delegate, then success until the role is taken away.
- Evidence: BE `Features/Billing/Plans/Queries/GetWorkspaceBillingPlan/GetWorkspaceBillingPlan.cs`, `Entitlements/Queries/.../GetWorkspaceBillingCapabilities.cs` · FE `frontend/apps/web/src/routes/workspaces/$workspaceId/billing.tsx` (`forbidden` state hides nav) · Design none · Tests `backend/tests/Notrelix.Application.Tests/Features/Billing/``GetWorkspaceBillingCapabilitiesTests.cs` · Real e2e `frontend/e2e/real/billing-plan.real.e2e.spec.ts`, `billing-delegate.real.e2e.spec.ts`
- State: DONE — Product owner decision 2026-12-29: no workspace role holds billing. Proven over HTTP on the application login (`BillingAccountOwnerRealRoleTests`), another account included. Real run of 2026-12-30 on the real backend: the account owner reads it, a workspace admin is refused, a delegate reads it until the role is taken away (`billing-delegate`).

### UC-BIL-J02 Delegate billing management to a member
- Capability: J. BIL-010 Billing administration
- Actors and permission: Account owner.
- Preconditions: Target is an account member.
- Input: User id, grant or remove.
- Output: A billing manager listed with the month assigned; they can manage billing.
- Main flow: 1. Owner assigns. 2. Governance records the permission. 3. UI lists managers.
- No-op / rejection / concurrency / retry: Removing the last manager keeps the owner. Repeat is a no-op.
- UI states: Loading, success, permission denied, destructive confirmation.
- Rules: Product §78, §79 BIL-028; spec BILREQ053, BILREQ054, BILREQ092; Governance owns the permission.
- Acceptance: Given a delegate, when they open billing, then they can manage; a non-manager sees view-only.
- Evidence: BE `CustomRoleRules.EnsureBillingAuthorityAsync`, `ICustomRoleHolderFacts`, `GetWorkspaceBillingSubscriptionQueryHandler` (`managers`) · FE `billing-subscription-surface.tsx`, `account-role-editor-surface.tsx`, `account-role-archive-dialog.tsx` · Tests `CustomRolePipelineIntegrationTests.ABillingRole_IsWrittenAndGivenByAnAccountOwnerOnly_AndManagingIncludesSeeing`, `BillingOverdueAndCancelRealRoleTests.ADelegateWithABillingRole_ManagesIt_AndIsListedBesideTheOwner` · Real e2e `frontend/e2e/real/billing-delegate.real.e2e.spec.ts`
- State: DONE — Decided 2026-12-28: billing is delegated with a custom role that adds `ManageBilling` (it adds `ViewBilling` with it). Only an account Owner writes such a role, takes the billing actions out of it, gives it to somebody, or archives it while it has holders. Custom roles are part of the Enterprise plan; on the other plans only account Owners are billing managers. Real run of 2026-12-30 on the real backend: `billing-delegate` passed (view only, then manage, listed `Through a role`, then taken away).

### UC-BIL-J03 Show a view-only billing page to people who cannot manage
- Capability: J. BIL-010 Billing administration
- Actors and permission: Workspace people without billing management.
- Preconditions: Viewer lacks manage right.
- Input: Workspace id.
- Output: Overview without action buttons; says who can help.
- Main flow: 1. Overview returns `viewer.canManage` false. 2. UI hides actions and names the managers.
- No-op / rejection / concurrency / retry: Server still refuses their writes.
- UI states: Read-only, permission denied.
- Rules: Product §101; spec BILREQ099.
- Acceptance: Given a viewer, when they open billing, then no buy or downgrade control is shown and managers are named.
- Evidence: BE `GetWorkspaceBillingSubscription.cs` (`cancellation.canManage`, `managers`) · FE `billing-capabilities-page.tsx`, `billing-subscription-surface.tsx`, `billing-catalog-surface.tsx` · Design `Final-Billing.dc.html` `chi-xem` (not measured in a browser) · Tests `billing-subscription.interaction.component.test.tsx` (`view-only`), `BillingOverdueAndCancelRealRoleTests` · Real e2e none
- State: DONE — Decided 2026-12-28: a person who sees billing (`ViewBilling`) but does not manage it gets the page without trial, checkout, portal, contact-sales, cancel or card actions, and reads the names of the billing managers. A person without `ViewBilling` gets permission denied and learns nothing about the plan.

### UC-BIL-J04 Keep invoice profile: company, tax id, address, email (enterprise baseline)
- Capability: J. BIL-010 Billing administration
- Actors and permission: Billing managers.
- Preconditions: Account exists.
- Input: Company, tax id, address, billing email (validated).
- Output: Profile stored on the Billing Customer; used on invoices.
- Main flow: 1. Manager edits. 2. Billing validates and stores. 3. Next invoice uses it.
- No-op / rejection / concurrency / retry: Version check on edit; same values are a no-op.
- UI states: Validation error, success, conflict.
- Rules: Product §18, §19 BIL-007; spec BILREQ053; enterprise baseline, Part 5.
- Acceptance: Given a changed tax id, when saved, then new invoices carry it and old ones do not change.
- Evidence: BE `billing.invoice_profiles`, `ops.save_invoice_profile` (065), `InvoiceProfileSyncRunner` · FE `billing-invoice-profile-surface.tsx` on the billing page · Design none · Tests `BillingOperationRunnerTests`, `BillingInvoiceProfileRealRoleTests` · Real e2e none
- State: HARDENING — Built: a billing manager saves company, tax id, address and billing email with a version check; the worker sends an unsent version to the Stripe customer, and checkout sends it before the session so the first invoice carries it. The tax id is printed as a custom field and makes no tax claim (UC-BIL-L06 is separate). Not done: no invoice from a real Stripe run has been read.

### UC-BIL-J05 Authorize billing with its own permission
- Capability: J. BIL-010 Billing administration
- Actors and permission: Governance owner decides; Billing consumes.
- Preconditions: Governance defines a billing action.
- Input: Billing view, manage plan, manage payment, export invoices.
- Output: Each billing command and read names its own permission.
- Main flow: 1. Governance adds actions. 2. Billing requests use them. 3. Tests prove each.
- No-op / rejection / concurrency / retry: Entitlement never grants administration.
- UI states: Permission denied, read-only.
- Rules: Product §78, §79 BIL-028; spec BILREQ054, BILREQ055, BILREQ092; Part 5.
- Acceptance: Given a person with a paid feature but no billing permission, when they read invoices, then NotFound.
- Evidence: BE `PermissionAction.ViewBilling` / `ManageBilling`, `WorkspaceRoleBaseline` · Tests `BillingPermissionMapTests`, `BillingInvoiceRealRoleTests`, `BillingOverdueAndCancelRealRoleTests.WhoMayNotManageBilling_AndAnotherAccount_ChangeNothing` · Real e2e none
- State: DONE — Every billing read names `ViewBilling` and every billing change names `ManageBilling`; an account Owner holds both and no workspace role does. Exporting an invoice document is a read.

## K. BIL-011 Payment-method lifecycle

### UC-BIL-K01 Add a payment method through the provider's hosted form
- Capability: K. BIL-011 Payment-method lifecycle
- Actors and permission: Billing managers (`ManageBilling`: Account Owner, or a delegate through a custom role).
- Preconditions: A payment provider is configured (Stripe, secret key set); without it the add is refused with a named rule and nothing is stored.
- Input: None from Notrelix; the provider collects the card.
- Output: A PaymentMethod with provider reference, brand, last 4, expiry, status.
- Main flow: 1. Manager chooses Add a payment method. 2. Billing makes sure the account has its provider customer, asks the provider for a hosted setup page (Stripe Checkout in setup mode) and returns its address to the person who asked, and stores it nowhere; the person leaves for it. 3. The provider returns the person to the billing page with the setup id. 4. The page confirms the setup: Billing reads it from the provider, checks it belongs to this account's customer and succeeded, and stores only the provider reference, brand, last 4 and expiry. The first card of an account becomes its default, here and at the provider. A card entered in a checkout or in the provider's portal, or one whose return was lost, arrives through the provider's own event.
- No-op / rejection / concurrency / retry: Notrelix never receives card numbers or CVC. Confirming the same setup twice stores one card. When the provider fails during the confirmation nothing is stored and the page offers to save the same card again.
- UI states: Loading, pending, success, error, read-only (no action for a person who holds only `ViewBilling`), entered but not saved.
- Rules: Product §63, §64 BIL-023, §65; owner decision 46 is lifted (Stripe, 2026-12-11); spec BILREQ076, BILREQ077.
- Acceptance: Given a completed hosted form, when the callback arrives, then only brand, last 4 and expiry are stored.
- Evidence: BE `POST .../billing/payment-methods/setups` (Billing.PaymentMethods.StartSetup) and `.../setups/confirm` (Billing.PaymentMethods.ConfirmSetup), `StartPaymentMethodSetupCommandHandler`, `ConfirmPaymentMethodSetupCommandHandler`, port `IPaymentMethodProvider` with adapter `StripePaymentMethodProvider`, bounded function `ops.record_payment_method` (migration 050), `ProviderCardSync` (cards from provider events) · FE `frontend/apps/web/src/routes/workspaces/$workspaceId/billing/billing-capabilities-page.tsx`, `frontend/apps/web/src/routes/workspaces/$workspaceId/billing/use-payment-methods.ts`, `frontend/packages/features/workspace/src/web/billing/billing-payment-methods-surface.tsx` · Design `Final-Billing.dc.html` `tong-quan` box `Thanh toán` (no board for the add flow; drawn in the Final-* shell, see Lane decisions) · Tests Application `PaymentMethodHandlerTests`, Infrastructure `StripePaymentMethodProviderTests` (setup mode, no card fields, own return address, only safe facts read), Integration `BillingPaymentMethodRealRoleTests` and `BillingPaymentMethodFlowRealRoleTests` (first card is the default on both sides, a repeat stores nothing, the event before the return, a reader and an outsider refused), FE `billing-payment-methods.interaction.component.test.tsx`, `use-payment-methods.component.test.tsx`, mock `billing-plan.unit.test.ts` · Real e2e `frontend/e2e/real/billing-payment-methods.real.e2e.spec.ts` (the refusal without a provider key only)
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): the hosted page took a test card; only brand, last four digits and expiry came back, and the same setup sent from another account was not found. The run found that adding a card was refused for everyone (a renamed provider parameter), fixed in #1118.

### UC-BIL-K02 See the card or bank transfer on file
- Capability: K. BIL-011 Payment-method lifecycle
- Actors and permission: Billing managers (`ViewBilling`: Account Owner, or a delegate through a custom role).
- Preconditions: Account has a method.
- Input: Workspace id.
- Output: Brand, last 4, expiry, status ok or declined, or transfer.
- Main flow: 1. The billing page reads `GET .../billing/payment-methods`. 2. The answer lists the account's cards (default first) with brand, last 4, expiry, a warning (`None`, `ExpiringSoon`, `Expired`, `Declined`) and a version, and says whether the reader may change them. 3. UI shows `Visa •••• 4821`, `Expires 08/2028` and the default mark. Cards entered, renewed, made the default or removed on the provider's own pages follow through the provider's events. A bank transfer on file is not built (Stripe cards only; see Lane decisions).
- No-op / rejection / concurrency / retry: Read only; no card data.
- UI states: Loading, success, empty, error, declined, read-only.
- Rules: Product §63; spec BILREQ052, BILREQ138.
- Acceptance: Given a Visa ending 4821, when a manager opens billing, then `Visa •••• 4821` is shown.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/billing/payment-methods` (Billing.PaymentMethods.List, `ListPaymentMethodsQueryHandler`, bounded read `ops.list_payment_methods`), `ProviderCardSync` · FE `frontend/packages/features/workspace/src/web/billing/billing-payment-methods-surface.tsx`, `frontend/apps/web/src/routes/workspaces/$workspaceId/billing/billing-capabilities-page.tsx`, `frontend/apps/web/src/routes/workspaces/$workspaceId/billing/use-payment-methods.ts` · Design `Final-Billing.dc.html` `tong-quan`, `qua-han` (box `Thanh toán`) · Tests Application `PaymentMethodHandlerTests` (warnings, who may only read), Integration `BillingPaymentMethodRealRoleTests` (own account only, another account refused) and `BillingPaymentMethodFlowRealRoleTests` (cards changed on the provider's pages, a late event, an outage, an unknown customer, a reader sees and changes nothing), FE `billing-payment-methods.interaction.component.test.tsx` · Real e2e `frontend/e2e/real/billing-payment-methods.real.e2e.spec.ts`
- State: DONE — Real run of 2026-12-30 on the real backend: `billing-payment-methods` passed with cards put in the database (no provider key in that stack; the provider's own pages were run in part 6.2); `Visa •••• 4821` with its declined mark read on screenshots, Vietnamese and English, 1440, 1024 and 390 px, light and dark. Compared by eye with the box of `tong-quan` and `qua-han`, not measured box by box: the built box has its own actions and no bank transfer or invoice address, which are not built.

### UC-BIL-K03 Replace the default payment method
- Capability: K. BIL-011 Payment-method lifecycle
- Actors and permission: Billing managers (`ManageBilling`: Account Owner, or a delegate through a custom role).
- Preconditions: At least one method exists.
- Input: Method id.
- Output: Exactly one default.
- Main flow: 1. Manager chooses Set as default on a card. 2. Billing sets it and unsets the old one under a per-account lock (`ops.set_default_payment_method`) and, before that commits, tells the provider: the subscription's own card first, because that is the one the provider charges, then the customer's default.
- No-op / rejection / concurrency / retry: Concurrent changes leave one default (version check). Same default is a no-op here and is told to the provider again. When the provider refuses or cannot be reached the change is rolled back, so the page never shows a default the provider does not charge.
- UI states: Loading, success, conflict.
- Rules: Product §63; spec BILREQ078, BILREQ108.
- Acceptance: Given two concurrent changes, when both finish, then one default exists.
- Evidence: BE `PUT .../billing/payment-methods/{methodId}/default` (Billing.PaymentMethods.SetDefault, `SetDefaultPaymentMethodCommandHandler`, `ProviderDefaultPaymentMethod`), `ops.set_default_payment_method` plus a unique index of one active default per account (migration 050) · FE `frontend/packages/features/workspace/src/web/billing/billing-payment-methods-surface.tsx`, `frontend/apps/web/src/routes/workspaces/$workspaceId/billing/billing-capabilities-page.tsx`, `frontend/apps/web/src/routes/workspaces/$workspaceId/billing/use-payment-methods.ts` · Design none (a link on the `Thanh toán` row) · Tests Integration `BillingPaymentMethodRealRoleTests` (one default, repeat no-op, stale version 409, concurrent changes leave one) and `BillingPaymentMethodFlowRealRoleTests` (a provider failure changes nothing and the same request works later; the subscription's card follows), Application `PaymentMethodHandlerTests`, Infrastructure `StripePaymentMethodProviderTests` · Real e2e `frontend/e2e/real/billing-payment-methods.real.e2e.spec.ts` (the refusal without a provider key, undone)
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): the new default is the card Stripe then charges. Concurrent changes are serialized by the lock and guarded by the index; the last of them wins.

### UC-BIL-K04 Remove a payment method
- Capability: K. BIL-011 Payment-method lifecycle
- Actors and permission: Billing managers (`ManageBilling`: Account Owner, or a delegate through a custom role).
- Preconditions: Method exists; not the only one while a paid plan is active.
- Input: Method id.
- Output: Method deactivated at provider and in Billing.
- Main flow: 1. Manager chooses Remove; the confirmation grows in place under the card. 2. Billing marks the card Removed (the row stays as history) and moves the default to the newest remaining card when the removed one was the default. 3. Before that commits the new default is set at the provider and then the card is detached there.
- No-op / rejection / concurrency / retry: Removing the only method of a paid plan is refused. When the provider refuses or cannot be reached the removal is rolled back: the card stays listed and the person can try again. A repeated request repeats the detach.
- UI states: Destructive confirmation, error.
- Rules: Product §63; spec BILREQ076.
- Acceptance: Given the only method of a paid plan, when removed, then it is refused.
- Evidence: BE `DELETE .../billing/payment-methods/{methodId}` (Billing.PaymentMethods.Remove, `RemovePaymentMethodCommandHandler`), `ops.remove_payment_method` · FE `frontend/packages/features/workspace/src/web/billing/billing-payment-methods-surface.tsx` (confirmation in place), `frontend/apps/web/src/routes/workspaces/$workspaceId/billing/billing-capabilities-page.tsx`, `frontend/apps/web/src/routes/workspaces/$workspaceId/billing/use-payment-methods.ts` · Design none (confirmation drawn in the Final-* shell) · Tests Integration `BillingPaymentMethodRealRoleTests` (LastPaid refused, free account may remove, default moves, row kept) and `BillingPaymentMethodFlowRealRoleTests` (a provider failure keeps the card, the same request works later), Application `PaymentMethodHandlerTests` (default before detach), FE component tests · Real e2e `frontend/e2e/real/billing-payment-methods.real.e2e.spec.ts` (the only card of a paid plan; the refusal without a provider key, undone)
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): a card in use was removed and the default moved on; the only card of a paid plan was refused. "Paid plan" means an open account subscription that is Active, PastDue or Unpaid on a tier above Free; a trial may remove its only card.

### UC-BIL-K05 Warn before a card expires or when it is declined (enterprise baseline)
- Capability: K. BIL-011 Payment-method lifecycle
- Actors and permission: Billing managers (notice) of the workspace the card was added through: the account Owners and that workspace's active delegates.
- Preconditions: Method expires soon or a charge failed.
- Input: Method status.
- Output: In-app and email notice naming who can fix it.
- Main flow: 1. The worker lists the default cards in the warning window or declined. 2. For each, the rule that the page also uses decides the warning: expiring from the first day of the month before the expiry month, expired from the month after it, declined after a failed payment (applied from the provider's payment-failed event, cleared by the next paid invoice). 3. The worker claims the period on the card and queues one email to each billing manager in the same commit. The page shows the same warning as a banner that names the card and says people who manage billing can fix it.
- No-op / rejection / concurrency / retry: One notice per period.
- UI states: Banner.
- Rules: Product §29; enterprise baseline (Stripe, Atlassian), Part 5.
- Acceptance: Given a card expiring next month, when the worker runs twice, then one notice is sent.
- Evidence: BE `PaymentMethodNoticeService`, `PaymentMethodNoticeRunner`, `BillingManagerReader`, `PaymentMethodNoticeStore` (email through the email outbox), `PaymentMethodWarnings` (domain rule), declined state set in `ProviderCardSync` · FE banner in `frontend/packages/features/workspace/src/web/billing/billing-payment-methods-surface.tsx` · Design `Final-Billing.dc.html` `qua-han` (banner pattern) · Tests Domain `PaymentMethodTests` (warning rule), Application `PaymentMethodNoticeRunnerTests` (twice, one notice), Integration `BillingPaymentMethodRealRoleTests` (worker login, one email per billing manager per period) · Real e2e `frontend/e2e/real/billing-payment-methods.real.e2e.spec.ts` (the banner of a card that expires next month)
- State: INTEGRATING — Notices are an email and the in-app banner; no Collaboration inbox notification was written because no billing intent contract exists there (see Lane decisions). The email and a declined payment were not driven on the real stack, and the banner is not measured against `qua-han`.

## L. BIL-012 Invoice lifecycle

### UC-BIL-L01 List invoices
- Capability: L. BIL-012 Invoice lifecycle
- Actors and permission: Billing managers (`ViewBilling`: account Owner, or a delegate through a custom role).
- Preconditions: Account has invoices.
- Input: Workspace id, an optional cursor and page size (default 50, at most 200).
- Output: Issued invoices of the account, newest first: number, date, due date, status, total, first line, period.
- Main flow: 1. Manager opens `hoa-don`. 2. UI lists newest first.
- No-op / rejection / concurrency / retry: Account-scoped; paged by a cursor over issue date and id. Read only.
- UI states: Loading, empty, success, error, read-only.
- Rules: Product §59; spec BILREQ138.
- Acceptance: Given three invoices, when listed, then newest is first.
- Evidence: BE `GET /workspaces/{workspaceId}/billing/invoices` (`Billing.Invoice.List`, `ListInvoicesQueryHandler`) · FE `frontend/packages/features/workspace/src/web/billing/billing-invoices-surface.tsx`, `billing/billing-invoices-page.tsx` · Design `Final-Billing.dc.html` `hoa-don`, measured by `design-fidelity-billing-invoices.mock.e2e.spec.ts` (2, light and dark) · Tests Integration `BillingInvoiceRealRoleTests` (17), component `billing-invoices.interaction.component.test.tsx` (7) · Real e2e `frontend/e2e/real/billing-payment.real.e2e.spec.ts`
- State: DONE — Built: every host reads the producer; an invoice shows one of paid, to pay, overdue, payment failed, processing, void, not collected; a reader without the right gets the closed page. Not built: search and filters.

### UC-BIL-L02 Open an invoice
- Capability: L. BIL-012 Invoice lifecycle
- Actors and permission: Billing managers (`ViewBilling`).
- Preconditions: Invoice belongs to the account.
- Input: Invoice id.
- Output: Header, buyer name and tax id, every line (text, quantity, unit price, period, amount), subtotal, discount, tax as reported, total, amount due.
- Main flow: 1. Manager opens an invoice. 2. UI shows the stored lines.
- No-op / rejection / concurrency / retry: Other account's invoice gives NotFound. Read only.
- UI states: Loading, success, error.
- Rules: Product §60 BIL-022, §61; spec BILREQ073.
- Acceptance: Given an invoice id of another account, when opened, then NotFound.
- Evidence: BE `GET /workspaces/{workspaceId}/billing/invoices/{invoiceId}` (`Billing.Invoice.Get`, `GetInvoiceQueryHandler`) · FE `frontend/packages/features/workspace/src/web/billing/billing-invoices-surface.tsx`, `billing/billing-invoices-page.tsx` · Design `Final-Billing.dc.html` `hoa-don`, measured by `design-fidelity-billing-invoices.mock.e2e.spec.ts` (2, light and dark) · Tests Integration `BillingInvoiceRealRoleTests` (17) (`AnInvoiceOfAnotherAccount_AnswersLikeAnUnknownOne_...`), component `billing-invoices.interaction.component.test.tsx` (7) · Real e2e `frontend/e2e/real/billing-payment.real.e2e.spec.ts` (another account's owner gets the answer of an unknown id)
- State: DONE — Built: the stored lines are shown as issued and nothing is computed; an invoice of another account is the identical NotFound. Not built: the board's payment method, buyer address, day formula and "e-invoice sent" row, because the provider's invoice carries no such fact or it is personal data we do not store.

### UC-BIL-L03 Download an invoice PDF
- Capability: L. BIL-012 Invoice lifecycle
- Actors and permission: Billing managers (`ViewBilling`).
- Preconditions: Invoice is issued.
- Input: Invoice id, operation id.
- Output: An operation; once it succeeds, the provider's own document link for 15 minutes, handed only to the person who asked.
- Main flow: 1. Manager chooses download. 2. Billing stores and audits the request. 3. The worker asks the provider for a fresh link. 4. The page opens it.
- No-op / rejection / concurrency / retry: Link expires; each call audited.
- UI states: Pending, success, error.
- Rules: Product §96; spec BILREQ073.
- Acceptance: Given an issued invoice, when downloaded, then a PDF with the stored lines is returned and the call is audited.
- Evidence: BE `POST /workspaces/{workspaceId}/billing/invoices/{invoiceId}/document` (`Billing.Invoice.RequestDocument`), `ops.request_billing_invoice_operation` (RLS script 051), `StripeBillingProvider.GetInvoiceDocumentAsync` · FE `billing/use-invoice-actions.ts` (`useInvoiceDocument`), `billing-invoices-surface.tsx` · Design `Final-Billing.dc.html` `hoa-don`, measured by `design-fidelity-billing-invoices.mock.e2e.spec.ts` (2, light and dark) · Tests Integration `BillingInvoiceRealRoleTests` (17) (`ADocumentLink_IsFreshPerRequest_Audited_AndHandedOnlyToWhoAsked`), Infrastructure `StripeBillingProviderTests`, component `use-invoice-actions.component.test.tsx` (5), mock e2e `billing.mock.e2e.spec.ts` · Real e2e none
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): the PDF of an issued invoice was downloaded about 5 seconds after the request. The document is the provider's; each request is a new operation and an audit row; only an https address on the provider's domain is accepted.

### UC-BIL-L04 Issue an invoice for a charge
- Capability: L. BIL-012 Invoice lifecycle
- Actors and permission: System.
- Preconditions: The provider issued an invoice for a renewal, a seat purchase or a plan change.
- Input: A verified invoice event.
- Output: One invoice with its lines, whatever event arrives first.
- Main flow: 1. The worker reads the invoice from the stored event. 2. It finds or creates the account's invoice by the provider's id under one lock. 3. The invoice's own order decides whether the event says something new.
- No-op / rejection / concurrency / retry: One invoice per provider invoice. A repeated, late or out-of-order event changes nothing. An unknown customer waits.
- UI states: None.
- Rules: Product §59, §60 BIL-022; spec BILREQ073, BILREQ074.
- Acceptance: Given one renewal run twice, then one invoice exists.
- Evidence: BE `BillingEventStore.ApplyInvoiceAsync`, `ProviderInvoiceFacts`, `Invoice.RecordIssued`, unique index `ux_invoices_provider_invoice_id` · FE none · Design none · Tests Domain `InvoiceProviderProgressTests`, Application `ProviderInvoiceFactsTests`, `BillingEventDeciderTests`, Integration `BillingInvoiceRealRoleTests` (17) (`ConcurrentPasses_...`, `LateEvents_...`) · Real e2e `frontend/e2e/real/billing-payment.real.e2e.spec.ts` (one message delivered twice, one invoice)
- State: DONE — Built: finalized, paid, payment failed, voided and uncollectible events create or move one invoice. Not built: an invoice of our own (none is needed while the provider issues them); no fact leaves the context yet (UC-BIL-U01).

### UC-BIL-L05 Void or credit an invoice
- Capability: L. BIL-012 Invoice lifecycle
- Actors and permission: Billing operator. Principal undefined.
- Preconditions: Invoice is issued.
- Input: Invoice id, reason.
- Output: Invoice Void or a credit line; the original stays.
- Main flow: 1. Operator submits. 2. Billing voids or credits.
- No-op / rejection / concurrency / retry: BLOCKED until the operator principal is decided; paid invoice cannot be voided.
- UI states: Operator tool only.
- Rules: Product §60; spec BILREQ074.
- Acceptance: Given a paid invoice, when voided, then it is refused.
- Evidence: BE `OperatorInvoiceService`, operator routes under `/operator/v1/accounts/{id}/billing/invoices`, 066 · FE operator console `screens/invoices.tsx`, credit line on the tenant invoice · Design none · Tests `OperatorInvoiceIntegrationTests` · Real e2e none
- State: HARDENING — Built: the operator voids an open or uncollectible invoice and credits a paid one (to the customer's balance at Stripe, not to the card), with a reason, a confirmation, the operation id as idempotency key, an audit row and an account history entry; the provider is asked what it holds before anything is sent; the tenant's invoice shows the credited total. A credit note made at the provider's own dashboard reaches the invoice only at the next operator credit. Not done: no run against Stripe.

### UC-BIL-L06 Show VAT and buyer tax data on invoices (enterprise baseline)
- Capability: L. BIL-012 Invoice lifecycle
- Actors and permission: System.
- Preconditions: The provider reports tax on the invoice.
- Input: The tax, the buyer name and the tax id the provider reports.
- Output: Subtotal, VAT, total, buyer block on the invoice.
- Main flow: 1. The provider computes tax when it issues the invoice. 2. Billing stores and shows what it reports.
- No-op / rejection / concurrency / retry: Stored values never recomputed.
- UI states: None.
- Rules: Product §61; enterprise baseline, Part 5.
- Acceptance: Given an invoice with tax, then the stored tax is the provider's figure and stays; given none, then no tax line is shown.
- Evidence: BE `ProviderInvoiceFacts` (tax, buyer name, tax id), `InvoiceDetailDto` · FE `billing-invoices-surface.tsx` · Design `Final-Billing.dc.html` `hoa-don` (the VAT percent is not drawn: the provider reports an amount) · Tests Application `ProviderInvoiceFactsTests`, component `billing-invoices.interaction.component.test.tsx` · Real e2e none
- State: BLOCKED — Built: the provider's tax amount, buyer name and tax id are stored once and shown; no rate is computed. Owner question: which VAT rate and tax registration apply to Notrelix invoices, and who issues the legal VAT e-invoice for buyers in Vietnam, the payment provider's tax product or a licensed Vietnamese e-invoice service?

## M. BIL-013 Payment lifecycle

### UC-BIL-M01 Pay an open invoice
- Capability: M. BIL-013 Payment lifecycle
- Actors and permission: Billing managers (`ManageBilling`; a reader with `ViewBilling` only gets no button and a 403).
- Preconditions: Invoice is Open or overdue.
- Input: Invoice id, operation id (the idempotency key).
- Output: Payment attempt; invoice Paid after settlement.
- Main flow: 1. Manager chooses Pay now. 2. Billing stores one payment operation and audits it. 3. The worker asks the provider to charge. 4. The page waits until the provider reports the result.
- No-op / rejection / concurrency / retry: One attempt per invoice while a result is pending, however many clicks or tabs. A refused card is final and the next click is a new attempt. An unknown outcome stays pending for an hour, never shown as paid.
- UI states: Pending, success, error.
- Rules: Product §65, §66, §103; spec BILREQ059-061, BILREQ075.
- Acceptance: Given a double click, when paid with one key, then one attempt exists.
- Evidence: BE `POST /workspaces/{workspaceId}/billing/invoices/{invoiceId}/payments` (`Billing.Invoice.Pay`), `ops.request_billing_invoice_operation` (RLS script 051), `BillingOperationRunner`, `StripeBillingProvider.PayInvoiceAsync` · FE `billing/use-invoice-actions.ts` (`useInvoicePayment`), `billing-invoices-surface.tsx` · Design `Final-Billing.dc.html` `qua-han` draws the overdue notice only; no board for the attempt's states · Tests Application `InvoiceCommandHandlerTests`, `BillingOperationRunnerTests`, Infrastructure `StripeBillingProviderTests`, Integration `BillingInvoiceRealRoleTests` (17) (`ADoubleClick_...`, `ADeclinedAttempt_...`, `AnAttemptWithNoResult_...`), component `use-invoice-actions.component.test.tsx` (5), mock e2e `billing-invoice-payment.mock.e2e.spec.ts` (2) · Real e2e `frontend/e2e/real/billing-payment.real.e2e.spec.ts` (the refusal: an attempt that cannot be sent is said and the invoice stays unpaid)
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): a payment with a declined card ended as declined, the next with a good card was taken, and a repeated request gave the same operation. "Your bank asks you to confirm" is proven with fakes only.

### UC-BIL-M02 Record payment settlement from the provider
- Capability: M. BIL-013 Payment lifecycle
- Actors and permission: System (webhook worker).
- Preconditions: A verified receipt exists.
- Input: Provider event.
- Output: Invoice Paid once, with the provider's time; one audit row.
- Main flow: 1. Worker maps the event. 2. Billing records settlement once. 3. `InvoicePaid` is raised; recovery (UC-BIL-S03) starts from it.
- No-op / rejection / concurrency / retry: Duplicate event changes nothing. A settlement that is older than the subscription's last update still settles the invoice. A paid invoice never reopens.
- UI states: None.
- Rules: Product §69-§71; spec BILREQ075.
- Acceptance: Given a duplicate paid event, then one settlement.
- Evidence: BE `BillingEventStore.ApplyInvoiceAsync`, `Invoice.ApplyProgress`, event `InvoicePaidDomainEvent` · FE `frontend/packages/features/workspace/src/web/billing/billing-invoices-surface.tsx`, `billing/billing-invoices-page.tsx` · Design none · Tests Domain `InvoiceProviderProgressTests`, Integration `BillingInvoiceRealRoleTests` (17) (`AnIssuedThenPaidInvoice_...`, `ASettlementOlderThanTheSubscriptionState_...`, `LateEvents_...`) · Real e2e `frontend/e2e/real/billing-payment.real.e2e.spec.ts`
- State: DONE — Built: only the provider's event makes an invoice paid. Not built: a published fact (UC-BIL-U01).

### UC-BIL-M03 Record a failed payment
- Capability: M. BIL-013 Payment lifecycle
- Actors and permission: System.
- Preconditions: Provider reports failure.
- Input: Provider event.
- Output: The invoice stays open and payable with the time of the failure; the subscription is past due; one audit row per failed attempt.
- Main flow: 1. Worker maps the event. 2. Billing records the failure once. 3. `InvoicePaymentFailed` is raised; UC-BIL-S01 starts from it.
- No-op / rejection / concurrency / retry: Product data unchanged. A repeated or late failure changes nothing, and one that arrives after the payment is ignored.
- UI states: Declined notice.
- Rules: Product §66, §30 BIL-011; spec BILREQ075.
- Acceptance: Given a failure, then the invoice shows the failed payment, stays payable, and no product resource changes.
- Evidence: BE `BillingEventStore.ApplyInvoiceAsync`, `Invoice.ApplyProgress`, event `InvoicePaymentFailedDomainEvent` · FE `frontend/packages/features/workspace/src/web/billing/billing-invoices-surface.tsx`, `billing/billing-invoices-page.tsx` (tag and "The last payment failed on") · Design `Final-Billing.dc.html` `qua-han` (the notice belongs to UC-BIL-S04) · Tests Domain `InvoiceProviderProgressTests`, Integration `BillingInvoiceRealRoleTests` (17) (`AFailedPayment_KeepsTheInvoicePayable_...`) · Real e2e `frontend/e2e/real/billing-payment.real.e2e.spec.ts`
- State: DONE — Built: failure recorded once per attempt and shown on the invoice. Not built: notices (UC-BIL-S05).

## N. BIL-014 Provider customer/subscription mapping

### UC-BIL-N01 Create the provider customer for an account
- Capability: N. BIL-014 Provider customer/subscription mapping
- Actors and permission: System.
- Preconditions: Account has a Billing Customer, no provider customer.
- Input: Account id, provider.
- Output: Provider customer reference stored, scoped to the provider.
- Main flow: 1. Billing creates an operation. 2. Adapter calls the provider with the operation id as key. 3. Reference is stored.
- No-op / rejection / concurrency / retry: Retry creates one customer. Provider id never becomes the Account id.
- UI states: None.
- Rules: Product §18-§20, §68 BIL-024; spec BILREQ058, BILREQ059.
- Acceptance: Given a retry after a crash, then one provider customer exists.
- Evidence: BE Yes (`BillingCustomerProvisioner`, `BoundedBillingCustomerStore`, `BillingOperationWorkStore`, `StripeBillingProvider`, `BillingCustomer`, `AccountAdminChange` kind `BillingCustomerCreated`) · FE none · Design none · Tests: `StripeBillingProviderTests`, `BillingWebhookRealRoleTests` (once-only, race, provider failure), `BillingOperationRealRoleTests` (worker once-only) · Real e2e none.
- State: DONE — Built: `BillingCustomerProvisioner` (Application) reads and stores the reference through the owner-defined `ops.find_billing_customer` and `ops.store_billing_customer` functions (migration 040) on the application login; the provider call runs outside any transaction; `StripeBillingProvider` over HTTP (fixed host, pinned version, Idempotency-Key from the account id). Create-once is proven on the real roles, including a concurrent race. The checkout operation worker creates the customer when an account has none (`BillingOperationRunner`, same Idempotency-Key from the account id, stored once through a guarded insert with the `BillingCustomerCreated` audit entry written only by the pass that inserted). The earlier owner command `POST /api/v1/accounts/billing/customer` was removed: the permission check puts every handler in a read-only transaction, so it failed on the real database role (HTTP 500, found by the first real-role run), and the worker is the only trigger the product needs. Real-role runs: two concurrent worker passes make one provider customer call, one customer row and one audit entry; a portal never creates a customer; a failing provider leaves no customer.

### UC-BIL-N02 Start a checkout or subscription change
- Capability: N. BIL-014 Provider customer/subscription mapping
- Actors and permission: Billing managers.
- Preconditions: Provider configured; caller may manage billing.
- Input: Target plan, operation id.
- Output: An accepted operation id first; a hosted URL after settlement.
- Main flow: 1. Billing stores the operation (prepare). 2. A worker calls the provider (effect). 3. Result is settled and exposed.
- No-op / rejection / concurrency / retry: No provider call inside the request transaction. Unknown outcome forbids blind retry.
- UI states: Subscribe button on the plan comparison for an account on Free: idle, preparing, redirecting, failed, unknown, already subscribed.
- Rules: Product §74, §73 BIL-026; spec BILREQ057, BILREQ059-062, BILREQ137.
- Acceptance: Given a repeated click, then one provider session exists.
- Evidence: BE Yes (`StartBillingCheckoutCommand`, `POST /api/v1/workspaces/{id}/billing/checkout`, `ops.request_billing_operation` migration 044, `BillingOperation`, `BillingOperationRunner`, `BillingOperationWorkStore`, `StripeBillingProvider.CreateCheckoutSessionAsync`) · FE Real (`BillingCatalogSurface`, `useBillingOperation`) · Design `Final-Billing.dc.html` `so-sanh-goi` (the Subscribe button and its notes reuse the shell; no board of their own) · Tests: `BillingOperationTests`, `BillingOperationRunnerTests`, `BillingOperationHandlerTests`, `StripeBillingProviderTests`, `BillingOperationRealRoleTests`, `use-billing-operation.component.test.tsx`, `feature-availability.interaction.component.test.tsx`, `billing-operation.unit.test.ts` (mock) · Real e2e none.
- State: DONE — Built: the request stores one operation and makes no provider call; the plan is named by its catalog code and the newest active revision of a self-serve paid family is bought. The operation id chosen by the page is the idempotency key: the same id, or a second click while one is pending, returns the same operation. The worker (`Billing:OperationProcessing`, every 3 seconds) claims an operation with a lease, creates the customer if needed, and calls Stripe with the operation id as Idempotency-Key and the price from `Billing:Stripe:Prices`; the success and cancel addresses are built from `Frontend:AppBaseUrl`, never from a request. A retryable failure waits and retries with the same key up to 5 attempts, then the outcome is Unknown and is never retried blindly. An account that already holds a provider subscription is refused (it changes the plan in the portal). Real-role runs: one operation for a repeat and a second click, one provider call for two concurrent passes, bounded retries to Unknown, an Admin and a stranger refused. Not run against Stripe test mode (no key in this lane).

### UC-BIL-N03 Open the provider's billing portal
- Capability: N. BIL-014 Provider customer/subscription mapping
- Actors and permission: Billing managers.
- Preconditions: Provider customer exists.
- Input: None.
- Output: A short-lived hosted portal URL.
- Main flow: 1. Billing authorizes. 2. Creates a portal session through an operation. 3. UI redirects.
- No-op / rejection / concurrency / retry: URL not logged; a redirect is not authority.
- UI states: Manage billing button on the plan card of a paid or contract plan: idle, opening, redirecting, failed, unknown, no customer yet.
- Rules: Product §65; spec BILREQ062, BILREQ137.
- Acceptance: Given a manager, then a portal link opens; a non-manager gets NotFound.
- Evidence: BE Yes (`OpenBillingPortalCommand`, `POST /api/v1/workspaces/{id}/billing/portal`, `StripeBillingProvider.CreatePortalSessionAsync`) · FE Real (`BillingCapabilitiesSurface` plan card, `useBillingOperation`) · Design `Final-Billing.dc.html` `tong-quan` (the button reuses the plan card; no board of its own) · Tests: `BillingOperationHandlerTests`, `BillingOperationRunnerTests`, `StripeBillingProviderTests`, `BillingOperationRealRoleTests`, `use-billing-operation.component.test.tsx`, `feature-availability.interaction.component.test.tsx`, `billing-operation.unit.test.ts` (mock) · Real e2e none.
- State: DONE — Built: the same operation path as UC-BIL-N02 with the portal kind; the request is refused when the account has no provider customer, and the worker never creates one for a portal. The link is short-lived (handed out for 15 minutes after settlement), is never logged, and the adapter accepts only an https address on the provider's own domain. A workspace Admin gets 403 or 404 and nothing is stored. Not run against Stripe test mode (no key in this lane).

### UC-BIL-N04 Read the state of a billing operation
- Capability: N. BIL-014 Provider customer/subscription mapping
- Actors and permission: Billing managers.
- Preconditions: An operation exists.
- Input: Operation id.
- Output: Pending, succeeded, failed or unknown, with safe result.
- Main flow: 1. UI polls the operation. 2. Billing returns its settled state.
- No-op / rejection / concurrency / retry: Account-scoped.
- UI states: Pending, success, error.
- Rules: Product §103; spec BILREQ137.
- Acceptance: Given a pending operation, then the UI shows pending, not success.
- Evidence: BE Yes (`GetBillingOperationQuery`, `GET /api/v1/workspaces/{id}/billing/operations/{operationId}`, table `billing.billing_operations` with the scoped read policy) · FE Real (`useBillingOperation` reads it until it settles) · Design none (the states are notes under the button) · Tests: `BillingOperationHandlerTests`, `BillingOperationRealRoleTests`, `use-billing-operation.component.test.tsx`, `feature-availability.interaction.component.test.tsx`, `billing-operation.unit.test.ts` (mock) · Real e2e none.
- State: DONE — Built: the read returns Pending, Succeeded, Failed or Unknown with a stable error code (never a provider message) and, only for a Succeeded operation whose link is still fresh, the hosted address. A pending operation is never reported as success; an operation of another account or an unknown id is NotFound (table policy plus the account filter). The page polls every 1.5 seconds while Pending and redirects once.

## O. BIL-015 Provider webhook verification

### UC-BIL-O01 Verify a provider webhook and store the receipt
- Capability: O. BIL-015 Provider webhook verification
- Actors and permission: System (public endpoint, not browser-authorized).
- Preconditions: Provider sends an event.
- Input: Signed body.
- Output: A verified receipt stored; acknowledgement after durable write.
- Main flow: 1. Endpoint verifies signature and age. 2. Stores the raw receipt apart from the Domain payload. 3. Acknowledges.
- No-op / rejection / concurrency / retry: Bad signature returns an error and stores nothing. Secrets never logged.
- UI states: None.
- Rules: Product §69; spec BILREQ064, BILREQ065, BILREQ067, BILREQ102.
- Acceptance: Given a forged body, then it is rejected and nothing is stored.
- Evidence: BE Yes (`StripeWebhookVerifier`, `HandleBillingWebhookCommand`, `BillingWebhookReceiptRecorder`, `BillingEvent` with `ProviderEventId`) · FE none · Design none · Tests: `StripeWebhookVerifierTests`, `StripeWebhookHttpContractTests`, `BillingWebhookRealRoleTests` · Real e2e none.
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): signed events were accepted; an unsigned and a forged one were answered 400 and stored nothing. Each environment needs its own secret key and webhook secret, and the endpoint registered with the provider.

## P. BIL-016 Provider webhook idempotency

### UC-BIL-P01 Make duplicate webhook delivery harmless
- Capability: P. BIL-016 Provider webhook idempotency
- Actors and permission: System.
- Preconditions: A receipt with the same provider event id exists.
- Input: Provider event id.
- Output: No second record; one effect.
- Main flow: 1. Database unique key on provider event id. 2. Duplicate is acknowledged and ignored.
- No-op / rejection / concurrency / retry: No duplicate Subscription, Invoice, Entitlement or usage.
- UI states: None.
- Rules: Product §70 BIL-025; spec BILREQ066, BILREQ127.
- Acceptance: Given two deliveries, then one effect.
- Evidence: BE Yes (`BillingWebhookReceiptRecorder`, `BoundedBillingWebhookReceiptStore`, `ops.record_billing_webhook_receipt`) · FE none · Design none · Tests: `BillingWebhookRealRoleTests` (replay, four concurrent deliveries), `BillingBoundedFunctionRealRoleTests` (grants, no direct write, scoped read, replay) · Real e2e none.
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): a real event sent again left one receipt and the subscription as it was. The unique index on the provider event id and `ops.record_billing_webhook_receipt` make it so.

### UC-BIL-P02 Ignore unknown provider events safely
- Capability: P. BIL-016 Provider webhook idempotency
- Actors and permission: System.
- Preconditions: Event type has no mapping.
- Input: Event.
- Output: Receipt marked Ignored.
- Main flow: 1. Mapper finds no mapping. 2. Receipt is Ignored and kept.
- No-op / rejection / concurrency / retry: No state change.
- UI states: None.
- Rules: Product §87 BIL-029; spec BILREQ068.
- Acceptance: Given an unknown type, then it is Ignored and acknowledged.
- Evidence: BE Yes (`BillingEventTypeMap`, `BillingEventStatus.Ignored`) · FE none · Design none · Tests: `BillingWebhookRealRoleTests` (unknown type), `HandleBillingWebhookCommandTests` · Real e2e none.
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): 29 events of types the product does not use were stored as Ignored and acknowledged. `BillingEventTypeMap` names the types that are used.

### UC-BIL-P03 Apply out-of-order events correctly
- Capability: P. BIL-016 Provider webhook idempotency
- Actors and permission: System.
- Preconditions: Older event arrives after a newer one.
- Input: Event with provider time or revision.
- Output: Newer state kept.
- Main flow: 1. Mapper compares revision and canonical lifecycle. 2. Stale event is recorded but not applied.
- No-op / rejection / concurrency / retry: Arrival order never decides.
- UI states: None.
- Rules: Product §71; spec BILREQ069.
- Acceptance: Given cancel then a late renew event, then the subscription stays canceled.
- Evidence: BE Yes (`BillingEventRunner`, `BillingEventDecider`, `ProviderEventFacts`, `BillingEventStore` in the worker, `BillingEventProcessingService`; `Subscription.IsSupersededBy`, `ApplyProviderState`; migration `AddBillingSubscriptionProviderState`) · FE none · Design none · Tests: `BillingEventDeciderTests` (older, same-time tie-break, unknown subscription parked, invalid transition failed), `BillingEventRunnerTests` (failure isolation), `SubscriptionProviderStateTests`, `BillingEventApplicationStateTests` · Real e2e none.
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): an older event is Superseded and changes nothing, on the application login (`BillingEventProcessorRealRoleTests`) and once in the sandbox. An event for a subscription not yet linked is Parked and tried again; unknown statuses, missing periods and forbidden transitions are Failed and recorded.

## Q. BIL-017 Provider state reconciliation

### UC-BIL-Q01 Reconcile a subscription with the provider
- Capability: Q. BIL-017 Provider state reconciliation
- Actors and permission: System; scoped repair by privileged operator.
- Preconditions: Drift suspected or schedule due.
- Input: Subscription id.
- Output: Billing state matches the provider-owned fields; differences logged.
- Main flow: 1. Worker reads provider state. 2. Billing applies only provider-owned fields through valid transitions.
- No-op / rejection / concurrency / retry: Repair authority is scoped and audited.
- UI states: None.
- Rules: Product §23, §24 BIL-009, §72; spec BILREQ070-072, BILREQ103.
- Acceptance: Given a missed webhook, when reconcile runs, then state converges.
- Evidence: BE `BillingReconciliationRunner`, `BillingReconciliationStore`, `StripeBillingProvider.ListSubscriptionsAsync`, `BillingLifecycleService` · FE none (no UI) · Design none · Tests `BillingReconciliationRunnerTests`, `BillingReconciliationRealRoleTests` (lost checkout, lost cancellation), `StripeBillingProviderTests` · Real e2e none
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): a cancellation made at Stripe while nothing listened was found and applied by the next pass. A row that an event moved in the last two minutes waits for the pass after. Not built: invoices are not compared, so an invoice whose events were all lost stays as it was; no operator can ask for one subscription; no alert on the differences (UC-BIL-V02).

### UC-BIL-Q02 Resolve an operation with unknown outcome
- Capability: Q. BIL-017 Provider state reconciliation
- Actors and permission: System.
- Preconditions: Provider call timed out.
- Input: Operation id.
- Output: Operation settles to succeeded or failed.
- Main flow: 1. Worker queries the provider by the operation key. 2. Billing settles.
- No-op / rejection / concurrency / retry: Never retried blindly.
- UI states: None.
- Rules: Product §73 BIL-026; spec BILREQ060, BILREQ061, BILREQ126.
- Acceptance: Given a timeout after provider success, then no second charge.
- Evidence: BE none · FE none · Design none · Tests none · Real e2e none
- State: HARDENING — Built: an operation that moves money or changes the subscription is never given up as unknown; it stays pending (which also blocks a second request) and is asked about at most hourly. A payment attempt with no known outcome is never sent again: the invoice is read, paid settles it, and one that stays unpaid after a few reads fails as not charged, so only the person can press Pay again. Hosted links move no money and are still given up after five attempts. Missing: not run against Stripe test mode.

## R. BIL-018 Upgrade/downgrade/cancel

### UC-BIL-R01 Move an account to another plan (platform operator)
- Capability: R. BIL-018 Upgrade/downgrade/cancel
- Actors and permission: the platform operator (owner decision 2026-10-31). A tenant, an Account Owner included, has no plan switch: the development-only tenant switch and its endpoint were removed.
- Preconditions: The target is an active catalog revision; the Account exists.
- Input: Account id, plan revision id, reason (required), optional expected subscription version.
- Output: The account's subscription moves to the revision (created if none) and starts its full term, Active and not set to cancel, whatever period, trial or overdue state it replaces; the new billing state is returned; limits follow at once; an audit row records actor, reason, before, after and time.
- Main flow: 1. Operator opens the tenant. 2. Picks a revision and confirms with a reason. 3. Billing validates, changes the subscription and audits it in one transaction.
- No-op / rejection / concurrency / retry: Same revision while its full term runs: no-op, no audit. Same revision on a trial, overdue, set to cancel or with less than a year left: it gets the full term, audited. A revision that is no longer sold: 409, except for the account that is on it. Stale version: 409. The first plan change can race (no unique index on active account subscriptions, see Part 2 defects).
- UI states: Operator console, tenant detail (select, reason dialog); the tenant sees a read-only plan card.
- Rules: Product §31-§34 BIL-012; owner decision 2026-10-31 (the platform operator changes plans); spec BILREQ016.
- Acceptance: Given a tenant on Pro, when the operator moves it to Free, then the tenant's billing page shows the Free limits. Given a person who holds no billing right, then no switcher and no plan read.
- Evidence: BE `PUT /operator/v1/accounts/{accountId}/billing/plan` (`Operator.Billing.ChangePlan`, `OperatorAccountBillingService.ChangePlanAsync`); partial unique index `ux_subscriptions_open_account` (B01) · FE `frontend/apps/operator` tenant detail; `billing/billing-capabilities-page.tsx` (read-only card) · Design `Final-Billing.dc.html` `so-sanh-goi` (tenant side only) · Tests Application `OperatorBillingServiceTests` (provider-billed refusal added), `BillingPlanTests` (12), Integration `OperatorConsoleIntegrationTests` (29), `BillingLifecycleRealRoleTests` (one open row per account), `OperatorConsoleIntegrationTests` (`A_plan_the_operator_gives_outlives_...`: the lifecycle worker leaves the plan alone) · Real e2e `frontend/e2e/real/billing-plan.real.e2e.spec.ts` (passed 2026-11-01: operator signs in, moves the tenant Free, Enterprise, Pro; the tenant owner sees 10, unlimited, 500; the audit row shows the reason)
- State: DONE — Built: the operator moves an account to an active catalog revision with a reason and an optional expected version, audited in one transaction; the first-change race is closed by the one-open-row index (a loser of the race gets a conflict and retries); a subscription that the payment provider bills is refused with a conflict, because the provider's next event would put the plan back (the plan is changed at the provider, or the subscription is terminated by UC-BIL-R09). Not built: no operator artboard exists, so no design diff; the tenant page does not name who changed the plan.

### UC-BIL-R02 Upgrade to a paid plan with payment
- Capability: R. BIL-018 Upgrade/downgrade/cancel
- Actors and permission: Billing managers.
- Preconditions: Provider configured; method on file.
- Input: Target plan, operation id.
- Output: Subscription changed at once; prorated charge; entitlements widen.
- Main flow: 1. Manager picks a plan. 2. Billing creates an operation. 3. On settlement the plan changes and entitlements re-derive.
- No-op / rejection / concurrency / retry: One operation per click. Never bypasses Governance. Shows pending before success.
- UI states: Pending, success, error.
- Rules: Product §32; spec BILREQ016, BILREQ022.
- Acceptance: Given a manager on Free, when they upgrade and pay, then Pro limits apply after settlement.
- Evidence: BE `POST /workspaces/{workspaceId}/billing/checkout` (UC-BIL-N02), `BillingEventStore.ApplyPlanFromPriceAsync`, `ProviderEventFacts.PriceId`, `Subscription.ApplyProviderPlan` · FE `billing-catalog-surface.tsx` (subscribe), `billing-subscription-surface.tsx` (checkout return notes), `billing-capabilities-page.tsx` (reads again until the plan is paid) · Design `Final-Billing.dc.html` `so-sanh-goi` · Tests Domain `SubscriptionProviderPlanTests`, Application `ProviderEventFactsTests`, Integration `BillingEventProcessorRealRoleTests` (`ASettledCheckout_...`, `AnIncompleteCheckout_...`), component `billing-subscription.interaction.component.test.tsx` · Real e2e `frontend/e2e/real/billing-payment.real.e2e.spec.ts` (back from checkout the page waits; a message with a wrong signature is refused and the plan stays Free; the signed message moves the open page to Pro)
- State: DONE — Built: a billing manager subscribes from the plan comparison; the checkout operation (one per click, pending shown) sends the browser to the provider's page; when the provider reports the subscription Active or Trialing at a mapped price (`Billing:Stripe:Prices`), the subscription moves to that family's newest active plan once and is audited, so the paid limits apply only after settlement; an incomplete payment or an unmapped price changes nothing; back on the page, a note says it waits and the page reads again every 3 seconds for up to 2 minutes. Not built: not run against Stripe test mode (no key in this lane); a paid account changes or leaves its plan in the provider's portal (UC-BIL-N03); proration is the provider's; no board for the confirming and canceled notes.

### UC-BIL-R03 Preview a downgrade
- Capability: R. BIL-018 Upgrade/downgrade/cancel
- Actors and permission: Billing managers.
- Preconditions: A lower plan exists.
- Input: Target plan.
- Output: Effective date, lost capabilities, over-limit resources, what becomes read-only.
- Main flow: 1. Manager opens `ha-goi`. 2. UI loads the preview. 3. Manager reads before choosing.
- No-op / rejection / concurrency / retry: Read only.
- UI states: Loading, success, error.
- Rules: Product §102; spec BILREQ023.
- Acceptance: Given a downgrade to Pro, then the page shows the date and the features that go.
- Evidence: BE `GET .../billing/subscription/end-preview?planCode=` (`Billing.Subscription.PreviewEnd`, `ViewBilling`), `LowerPlans`, `PreviewSubscriptionEndQueryHandler` · FE `?view=downgrade&plan=` (`billing-downgrade-surface.tsx`, `billing-end-effects.tsx`) · Design `Final-Billing.dc.html` `ha-goi` · Tests Integration `BillingOverdueAndCancelRealRoleTests` (`ALowerPlan_ShowsOnlyOnce...`), Application `PreviewSubscriptionEndQueryHandlerTests` · Real e2e none for a lower plan
- State: DONE — The page of a lower paid plan shows the day it takes effect, the price per member and what is over the lower plan today, with the names of UC-BIL-I05; a plan that is not lower, not sold by self-service or has no provider price is refused. With today's catalog (one self-service paid plan) there is no lower paid plan, so no control leads to the page; the end of a paid plan is previewed as before (UC-BIL-I05, R06).

### UC-BIL-R04 Schedule a downgrade for the period end
- Capability: R. BIL-018 Upgrade/downgrade/cancel
- Actors and permission: Billing managers.
- Preconditions: Preview seen; a later plan exists.
- Input: Target plan, idempotency key.
- Output: Pending downgrade shown; plan stays until the boundary.
- Main flow: 1. Manager confirms. 2. Billing stores the scheduled change. 3. UI shows the pending downgrade.
- No-op / rejection / concurrency / retry: Same key stores one schedule. Existing data is never deleted.
- UI states: Destructive confirmation, pending, success, error.
- Rules: Product §33, §34 BIL-012; spec BILREQ022, BILREQ023.
- Acceptance: Given a confirmed downgrade, then the plan is unchanged until 2027-01-01 and the page says so.
- Evidence: BE `POST .../billing/subscription/downgrade` (`Billing.Subscription.ScheduleDowngrade`, `ManageBilling`), `ops.request_billing_plan_change_operation` (062), `BillingOperationRunner`, `StripeBillingProvider.SchedulePlanChangeAsync` · FE `billing-downgrade-surface.tsx`, `billing-subscription-surface.tsx` · Design `Final-Billing.dc.html` `ha-goi` · Tests Infrastructure `StripeBillingProviderTests`, Application `BillingOperationRunnerTests`, Integration `BillingOverdueAndCancelRealRoleTests` · Real e2e none
- State: HARDENING — Built: a billing manager schedules a lower paid plan for the period end; the provider holds it as a subscription schedule (the running phase unchanged, the new price from the boundary, no proration, then released); the subscription records it only after the provider confirmed it, the page shows it, and the request is audited. Decisions: only an Active subscription the provider bills; refused while it ends with its period; another choice replaces the schedule; a cancellation releases the schedule first and drops the move; a failed payment keeps it; a member change updates the running and the coming phase; while it is scheduled the provider's portal cannot change the plan, so a manager keeps the current plan first. Missing: not run against Stripe test mode (schedule creation, the phase change and the portal behaviour need a live check).

### UC-BIL-R05 Cancel a scheduled downgrade
- Capability: R. BIL-018 Upgrade/downgrade/cancel
- Actors and permission: Billing managers.
- Preconditions: A downgrade is pending.
- Input: Workspace id.
- Output: Pending downgrade removed.
- Main flow: 1. Manager chooses keep plan. 2. Billing deletes the schedule.
- No-op / rejection / concurrency / retry: No pending change is a no-op.
- UI states: Success, error.
- Rules: Product §27 BIL-010; spec BILREQ019.
- Acceptance: Given a pending downgrade, when cancelled, then the page shows no pending change.
- Evidence: BE `POST .../billing/subscription/downgrade/cancel` (`Billing.Subscription.CancelDowngrade`, `ManageBilling`), schedule release · FE `billing-subscription-surface.tsx` · Design `Final-Billing.dc.html` `tong-quan` · Tests Integration `BillingOverdueAndCancelRealRoleTests` (`AScheduledLowerPlan_IsCancelled...`), component `billing-subscription.interaction.component.test.tsx` · Real e2e none
- State: HARDENING — Built: a billing manager keeps the current plan before the period ends; the provider releases the schedule and the pending move disappears; nothing scheduled is a no-op; audited. Missing: not run against Stripe test mode.

### UC-BIL-R06 Schedule cancellation at the period end
- Capability: R. BIL-018 Upgrade/downgrade/cancel
- Actors and permission: Billing managers.
- Preconditions: The provider bills the subscription (it has a provider id) and it is not ended.
- Input: Workspace id, operation id, expected version.
- Output: An operation to read; once the provider reports the change, the end date and the way back. The plan and its limits stay until the end.
- Main flow: 1. Manager confirms. 2. Billing stores one operation and the worker asks the provider. 3. The provider's event sets the flag and the fact is published.
- No-op / rejection / concurrency / retry: A repeat with the same operation id, or a second click while one waits, answers with the same operation. Already scheduled is a no-op that stores nothing. A stale version, the opposite request while one waits, and a subscription the provider does not bill are refused. Request and effective cancellation are separate facts.
- UI states: Confirmation in place, sending, waiting for the provider, scheduled with its date, refused with the reason, who to ask, a plan Notrelix set up.
- Rules: Product §26, §27 BIL-010; spec BILREQ019.
- Acceptance: Given an active subscription, when cancellation is scheduled twice, then one request is recorded.
- Evidence: BE `POST /workspaces/{workspaceId}/billing/subscription/cancel` (`Billing.Subscription.Cancel`, `ManageBilling`), `CancelSubscriptionCommand`, `ops.request_billing_subscription_operation` (`052_billing_subscription_operations.sql`), `BillingOperationRunner`, `StripeBillingProvider.SetCancelAtPeriodEndAsync`, `Subscription.ApplyProviderState` · FE `frontend/packages/features/workspace/src/web/billing/billing-subscription-surface.tsx`, `billing/use-subscription-change.ts` · Design none (drawn from the page's own parts) · Tests Domain `SubscriptionProviderStateTests`, `BillingOperationTests`, Application `SubscriptionChangeCommandHandlerTests`, `BillingOperationRunnerTests`, Infrastructure `StripeBillingProviderTests`, Integration `BillingOverdueAndCancelRealRoleTests`, component `billing-subscription.interaction.component.test.tsx`, `use-subscription-change.component.test.tsx` · Real e2e `frontend/e2e/real/billing-overdue-and-cancel.real.e2e.spec.ts`
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): Stripe accepted the request and the page showed the end date about 12 seconds later. A trial, Free and a plan the operator set up have no cancel action.

### UC-BIL-R07 Resume a scheduled cancellation
- Capability: R. BIL-018 Upgrade/downgrade/cancel
- Actors and permission: Billing managers.
- Preconditions: Flag set; period not ended.
- Input: Workspace id, operation id, expected version.
- Output: As UC-BIL-R06; once the provider reports it, the subscription renews again.
- Main flow: 1. Manager keeps the plan. 2. Billing asks the provider through an operation. 3. The provider's event clears the flag and the withdrawal is published.
- No-op / rejection / concurrency / retry: No scheduled end is a no-op that stores nothing; otherwise as UC-BIL-R06.
- UI states: Success.
- Rules: Product §26; spec BILREQ019.
- Acceptance: Given a scheduled cancellation, when resumed, then the subscription renews normally.
- Evidence: BE `POST /workspaces/{workspaceId}/billing/subscription/resume` (`Billing.Subscription.Resume`), `ResumeSubscriptionCommand`, event `SubscriptionCancellationWithdrawnDomainEvent`; the rest as UC-BIL-R06 · FE as UC-BIL-R06 · Design none · Tests as UC-BIL-R06 · Real e2e `frontend/e2e/real/billing-overdue-and-cancel.real.e2e.spec.ts`
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): Stripe accepted the request and the page showed the renewal 14 to 27 seconds later. A subscription scheduled in the provider's portal with a date of its own (`cancel_at`) is shown as ending; whether Stripe lifts it with the same call was not run.

### UC-BIL-R08 Apply cancellation at the period end
- Capability: R. BIL-018 Upgrade/downgrade/cancel
- Actors and permission: System.
- Preconditions: Flag set and period ended.
- Input: Subscription id.
- Output: Subscription Canceled; account falls to Free.
- Main flow: 1. The provider reports the end (`customer.subscription.deleted`), or the lifecycle worker finds a due end no provider knows of. 2. The subscription is Canceled and the account gets a Free one. 3. Data stays.
- No-op / rejection / concurrency / retry: Re-run is a no-op.
- UI states: Read-only banner if over limit.
- Rules: Product §26, §27, §30; spec BILREQ019.
- Acceptance: Given a due cancellation, when the worker runs twice, then the account is on Free once.
- Evidence: BE `BillingEventDecider` (an end is applied whatever arrived before it), `BillingEventStore`, `BillingLifecycleDecider`, `BillingLifecycleStore` · FE `billing-subscription-surface.tsx` · Design none · Tests Application `BillingEventDeciderTests`, `BillingSubscriptionLifecycleTests`, Integration `BillingOverdueAndCancelRealRoleTests` (`AnEndIsAskedAtTheProvider_...`, `AScheduledEndNoProviderKnows_...`, `AnEndSchedule_ReportedLate_...`) · Real e2e `frontend/e2e/real/billing-overdue-and-cancel.real.e2e.spec.ts`
- State: DONE — Built: the end is applied once and audited, the account is on Free limits with a Free subscription of its own, and boards and members stay; a repeated, late or out-of-order report changes nothing. Precedent for the missing board and Stripe run: UC-BIL-R02. Not built: a report the provider never delivered is found by the reconciliation of UC-BIL-Q01 within 6 hours.

### UC-BIL-R09 Terminate a subscription immediately
- Capability: R. BIL-018 Upgrade/downgrade/cancel
- Actors and permission: the platform operator (owner decision 2026-10-31).
- Preconditions: Fraud, legal or account closure.
- Input: Subscription id, reason.
- Output: Subscription Canceled now; audited.
- Main flow: 1. Operator submits. 2. Billing cancels. 3. Fact published.
- No-op / rejection / concurrency / retry: a reason and the expected version are required; terminating a Canceled or Expired subscription is a no-op that writes no audit row; a stale version is 409.
- UI states: Operator console, tenant detail (destructive confirmation with a reason).
- Rules: Product §76 BIL-027; spec BILREQ020.
- Acceptance: Given an operator, when they terminate, then the account is on Free and an audit row exists.
- Evidence: BE `POST /operator/v1/accounts/{accountId}/billing/terminate` (`Operator.Billing.Terminate`), `Subscription.CancelImmediately`; the lifecycle worker then gives the account a Free row (B01) · FE `frontend/apps/operator` tenant detail · Design none · Tests Application `OperatorBillingServiceTests` (21), Integration `OperatorConsoleIntegrationTests` (29), `BillingLifecycleRealRoleTests` · Real e2e `frontend/e2e/real/billing-plan.real.e2e.spec.ts` (the operator ends a subscription with a reason and the tenant is on Free limits; the tenant's own session is refused on the operator address)
- State: DONE — Built: the operator ends a subscription now with a reason and the expected version, audited; the account is on Free limits at once and the lifecycle worker gives it a fresh Free subscription; a Canceled or Expired subscription is a no-op with no audit row; a stale version is a conflict. Not built: no operator artboard; the cancellation is published to other contexts as the domain event only.

## S. BIL-019 Trial/grace/delinquency

### UC-BIL-S01 Mark a subscription past due after a failed payment
- Capability: S. BIL-019 Trial/grace/delinquency
- Actors and permission: System.
- Preconditions: Payment failed.
- Input: Subscription id, invoice.
- Output: Status PastDue since the first failure; the day new members stop is derived from it and the grace setting.
- Main flow: 1. Billing marks past due. 2. Sets grace until and restricted from. 3. Notices go out (UC-BIL-S05).
- No-op / rejection / concurrency / retry: Repeat is a no-op. Product data is untouched.
- UI states: Past-due banner.
- Rules: Product §29, §30 BIL-011, §90; owner decision 46; spec BILREQ021.
- Acceptance: Given a failed invoice, when marked twice, then one past-due period exists.
- Evidence: BE `BillingEventStore`, `BillingEventDecider`, `Subscription.ApplyProviderState` (`PastDueSince`, `PastDueGraceEnd`), `BillingStandingReader` · FE `billing-past-due-banner.tsx` · Design `Final-Billing.dc.html` `qua-han` · Tests Domain `SubscriptionProviderStateTests`, Application `BillingEventDeciderTests`, Integration `BillingEventProcessorRealRoleTests`, `BillingOverdueAndCancelRealRoleTests` (`AFailureReportedAfterItsPayment_...`) · Real e2e `frontend/e2e/real/billing-overdue-and-cancel.real.e2e.spec.ts`, `billing-payment.real.e2e.spec.ts` (a message with a wrong signature is refused)
- State: DONE — Built: the provider's failed payment marks the subscription past due once, counted from the failure and not from when its report arrived; a repeat keeps the first time, and a failure reported after the payment changes nothing. Not built: notices (UC-BIL-S05).

### UC-BIL-S02 Block only new members while overdue
- Capability: S. BIL-019 Trial/grace/delinquency
- Actors and permission: System.
- Preconditions: Subscription is past due beyond grace.
- Input: Account, seat request.
- Output: New member and guest admissions refused; existing data and members keep working.
- Main flow: 1. Seat gate reads past-due state. 2. Refuses additions only.
- No-op / rejection / concurrency / retry: Never blocks reads or edits.
- UI states: Banner, seat-limit dialog.
- Rules: Owner decision 46 (overdue blocks new members only, never data); product §30 BIL-011, §91.
- Acceptance: Given an overdue account, when an invitation is accepted, then refused; when a board is edited, then allowed.
- Evidence: BE `BillingSeatGate`, `BillingOverdueReader`, `IBillingSeatGate.AdmitAsync`; every way to take a seat asks it: accepting an invitation, adding or reactivating a member, a role that moves a guest to a member seat · FE banner, `members.tsx` and the role dialogs name the reason · Design `Final-Billing.dc.html` `qua-han` · Tests Application `BillingPlanTests`, `ActivateMemberCommandHandlerTests`, `AcceptInvitationCommandHandlerTests`, Integration `BillingOverdueAndCancelRealRoleTests` (`AnOverduePayment_AfterItsGrace_...`), `BillingSeatAdmissionIntegrationTests`, component `members-suspend-activate.component.test.tsx` · Real e2e `frontend/e2e/real/billing-overdue-and-cancel.real.e2e.spec.ts`
- State: DONE — Built: 14 whole days after the first failure nobody new gets a seat; members, reads, edits, limits and the paid plan stay. A person who is invited is told that the workspace takes nobody now and not that money is owed; the invitation stays pending and works after the payment. Sending an invitation is not refused, as for the seat limit. An Unpaid subscription refuses new members too. The paid plan of an account that never pays ends with the later of its period and its grace.

### UC-BIL-S03 Recover from past due when payment settles
- Capability: S. BIL-019 Trial/grace/delinquency
- Actors and permission: System.
- Preconditions: Subscription is PastDue.
- Input: Settlement event.
- Output: Status Active; restrictions lift.
- Main flow: 1. UC-BIL-M02 settles. 2. Billing returns the subscription to Active.
- No-op / rejection / concurrency / retry: Recover twice is a no-op.
- UI states: Success.
- Rules: Product §29; spec BILREQ021.
- Acceptance: Given a paid overdue invoice, then new members are allowed again.
- Evidence: BE `BillingEventDecider` (`invoice.paid`, not while another invoice of the subscription is owed), `Subscription.ApplyProviderState` · FE the banner goes · Design none · Tests Application `BillingEventDeciderTests`, Integration `BillingOverdueAndCancelRealRoleTests` (`PayingOneOfTwoOwedInvoices_...`, `AnOverduePayment_AfterItsGrace_...`) · Real e2e `frontend/e2e/real/billing-overdue-and-cancel.real.e2e.spec.ts`
- State: DONE — Built: the settled payment returns the subscription to Active once and new members may join at once; an account that owes two invoices recovers when it owes none.

### UC-BIL-S04 See the past-due banner and retry payment
- Capability: S. BIL-019 Trial/grace/delinquency
- Actors and permission: Billing managers.
- Preconditions: Subscription is past due.
- Input: Workspace id.
- Output: Banner with invoice, card last 4, grace date, restriction date, Pay action.
- Main flow: 1. The subscription read returns `overdue`. 2. UI shows the banner. 3. Manager pays (UC-BIL-M01) or changes the card (UC-BIL-K01).
- No-op / rejection / concurrency / retry: Non-managers see who to ask.
- UI states: Banner, pending, read-only.
- Rules: Product §29, §100; owner decision 46.
- Acceptance: Given an overdue invoice, then the banner names the grace date and the card.
- Evidence: BE `GET /workspaces/{workspaceId}/billing/subscription` (`overdue`: invoice, card, last day, whether new members are refused now), `BillingStandingReader` · FE `frontend/packages/features/workspace/src/web/billing/billing-past-due-banner.tsx`, `billing/billing-capabilities-page.tsx` · Design `Final-Billing.dc.html` `qua-han`, measured within 1 px by `frontend/e2e/mock/design-fidelity-billing-past-due.mock.e2e.spec.ts` · Tests Integration `BillingOverdueAndCancelRealRoleTests`, component `billing-overdue.interaction.component.test.tsx` · Real e2e `frontend/e2e/real/billing-overdue-and-cancel.real.e2e.spec.ts`
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): after a declined charge the account read as overdue with the invoice, the amount, the declined card and the day the limits start; paying with a good card brought it back in about 6 seconds. The run read the data of the banner, not the page in a browser. The board's bank transfer is not on the real page because nothing serves it.

### UC-BIL-S05 Send dunning notices (enterprise baseline)
- Capability: S. BIL-019 Trial/grace/delinquency
- Actors and permission: System; recipients are billing managers.
- Preconditions: Payment failed or retry due.
- Input: Invoice, schedule.
- Output: Email and in-app notices at set steps.
- Main flow: 1. Worker applies the schedule. 2. Collaboration delivers.
- No-op / rejection / concurrency / retry: One notice per step.
- UI states: Notices.
- Rules: Product §29; enterprise baseline (Stripe retries and emails), Part 5.
- Acceptance: Given a failure, when the schedule runs, then notices go at day 0, 3 and 7.
- Evidence: BE `BillingReminderRunner` (email through the email outbox, one per subscription, failure and step), run by `PaymentMethodNoticeService`; recipients `BillingManagerReader` · FE the overdue banner on Plans and billing · Design none · Tests Integration `BillingReminderRealRoleTests` (worker login) · Real e2e none
- State: HARDENING — Built: email on the day of the failure, then 3 and 7 days later, and the banner on the page. Not built: a Collaboration inbox notification (no billing intent contract there). The email was not driven on the real stack.

### UC-BIL-S06 Remind before a trial ends (enterprise baseline)
- Capability: S. BIL-019 Trial/grace/delinquency
- Actors and permission: System; recipients are billing managers.
- Preconditions: Trial ends in 3 days.
- Input: Subscription.
- Output: One reminder.
- Main flow: 1. Worker finds trials ending soon. 2. Sends one reminder.
- No-op / rejection / concurrency / retry: Once per trial.
- UI states: Banner.
- Rules: Product §28; enterprise baseline (Stripe `trial_will_end`), Part 5.
- Acceptance: Given a trial ending in 3 days, when the worker runs twice, then one reminder is sent.
- Evidence: BE `BillingReminderRunner` · FE Plans and billing shows the trial end · Design none · Tests Integration `BillingReminderRealRoleTests` · Real e2e none
- State: HARDENING — Built: one email to the billing managers 3 days before a trial ends. The email was not driven on the real stack.

## T. BIL-020 Billing frontend

### UC-BIL-T01 Open Plans and billing with every state
- Capability: T. BIL-020 Billing frontend
- Actors and permission: Billing managers; anyone else is told whom to ask.
- Preconditions: Route reached.
- Input: Workspace id.
- Output: The page, or a loading, error or forbidden state.
- Main flow: 1. Route chooses the full page (mock flag) or the capabilities page. 2. UI shows loading, error, forbidden (nav hidden) or data.
- No-op / rejection / concurrency / retry: Server remains authority.
- UI states: Loading, success, error, permission denied.
- Rules: Product §100; spec BILREQ095-097.
- Acceptance: Given a Member, when they open the route, then forbidden and no billing nav.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/billing/capabilities` (Billing.Capabilities.List, `GetWorkspaceBillingCapabilitiesQueryHandler`) · FE `frontend/apps/web/src/routes/workspaces/$workspaceId/billing.tsx`, `billing/billing-capabilities-page.tsx` · Design `Final-Billing.dc.html` `tong-quan` · Tests `billing-route.component.test.tsx`, `use-subscription-change.component.test.tsx` (conflict), `offline-policy.component.test.tsx` · Real e2e `frontend/e2e/real/feature-availability.real.e2e.spec.ts`
- State: DONE — Real run of 2026-12-30 on the real backend: forbidden with no billing nav (`billing-plan`, `billing-payment-methods`), and screenshots read in Vietnamese and English, 1440, 1024 and 390 px, light and dark of the page, the error with retry, the offline notice of the app and the refusal of a cancel made on an old version. Route test `billing-route.component.test.tsx`. The plan comparison did not fit a phone (the two subscribe buttons lay over each other); it keeps its columns and scrolls now.

### UC-BIL-T02 Stop an invitation at the seat limit and offer more seats
- Capability: T. BIL-020 Billing frontend
- Actors and permission: Workspace Admin inviting people.
- Preconditions: Seat summary shows no free seat.
- Input: Emails, role.
- Output: The invitations are sent; a billing manager is told how many of them can join with the free seats and where the plans are.
- Main flow: 1. Dialog loads the seat summary. 2. It says how many can join when more are invited than seats are free. 3. It sends the invitations.
- No-op / rejection / concurrency / retry: Server gate is authority (UC-BIL-F01).
- UI states: Loading, validation error, pending, permission denied.
- Rules: Product §91, §101; owner decision 46.
- Acceptance: Given 6 seats left, when 8 are invited, then the dialog says 6 can join and links to the plans, and the 8 invitations are sent (owner decision 2026-12-30: an invitation takes no seat; joining does, UC-BIL-F01).
- Evidence: BE `GET /workspaces/{workspaceId}/billing/capabilities` (UC-BIL-E02) · FE `invite-seats.tsx` in the invitation dialog, `billing/use-invite-seats.ts`; mock `billing/seat-invite.tsx`, `billing-dialogs.tsx` · Design `Final-Billing.dc.html` `het-cho` (mock dialog) · Tests component `workspace-members.invite-seats.component.test.tsx`, `members-invite-seats.component.test.tsx`, `frontend/e2e/mock/billing.mock.e2e.spec.ts` · Real e2e `seat-limit.real.e2e.spec.ts` (with ten of ten taken the dialog says so and links to the plans; passed 2026-12-30)
- State: DONE — Built and proven (real run of 2026-12-30 on the real backend: `seat-limit` passed with ten of ten taken; screenshots read in Vietnamese and English, 1440, 1024 and 390 px, light and dark): a billing manager reads the free seats in the invitation dialog, is told when more people are invited than seats are free, and where the plans are. Whoever may not read billing is told nothing about seats. The drawn dialog `het-cho`, which holds invitations back and sells seats, is not built: owner decision 2026-12-30 keeps the built behaviour, and seats are not bought (part 6.1).

### UC-BIL-T03 Tell not entitled from not authorized
- Capability: T. BIL-020 Billing frontend
- Actors and permission: Anyone using a gated feature.
- Preconditions: A request is refused.
- Input: Error reason.
- Output: Not entitled names who manages billing; not authorized names who can grant access.
- Main flow: 1. UI reads the error code. 2. Shows the right message and action.
- No-op / rejection / concurrency / retry: Upgrade prompt only for entitlement gaps.
- UI states: Permission denied, limit reached.
- Rules: Product §101; spec BILREQ098, BILREQ099; `DESIGN.md` section 25.
- Acceptance: Given a limit reached, then the prompt names billing managers; given a permission gap, then it names workspace admins.
- Evidence: BE UC-BIL-E04 · FE `frontend/packages/features/workspace/src/core/model/errors.ts` (a plan refusal is never shown as a missing permission), `pending-invitations.copy.ts`, `workspace-shell.copy.ts`, `workspace-members.copy.ts` (en and vi), `create-workspace-dialog.tsx` (upgrade offered only for the plan) · Design `Final-Billing.dc.html` `het-cho` · Tests unit `plan-refusal.unit.test.ts`, `workspace-pages-model.unit.test.ts`; component `create-workspace-dialog.forbidden.component.test.tsx`, `pending-invitations-menu.interaction.component.test.tsx`, `members-suspend-activate.component.test.tsx`; API `PlanRefusalProblemTests.AMissingPermission_IsNeverAPlanRefusal` · Real e2e `frontend/e2e/real/seat-limit.real.e2e.spec.ts` (1 passed 2026-12-24: the refusals of the plan name the plan)
- State: DONE — Real run of 2026-12-30 on the real backend: `seat-limit`, `workspace-create` and `workspace-member-changes` specs passed; screenshots read in Vietnamese and English, 1440, 1024 and 390 px, light and dark for the role dialog, the role menu and the create-workspace dialog. The refusal words named the workspace Owner or nobody; they name an account owner now (decision of 2026-12-29). The missing permission (`Only an owner can change roles.`) is read by an Admin in `workspace-member-changes`.

### UC-BIL-T04 Say plainly what is not available yet
- Capability: T. BIL-020 Billing frontend
- Actors and permission: Billing managers; anyone else is told whom to ask.
- Preconditions: Seats are not bought (part 6.1): members are billed as they join.
- Input: None.
- Output: A notice that seats are not bought.
- Main flow: 1. Capabilities page shows the notice. 2. No fake data.
- No-op / rejection / concurrency / retry: None.
- UI states: Success, empty.
- Rules: Product §103 (no final success before reconciliation); spec BILREQ095.
- Acceptance: Given the real backend, then the notice is visible and no console error appears.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/billing/capabilities` (Billing.Capabilities.List, `GetWorkspaceBillingCapabilitiesQueryHandler`) · FE `billing/billing-capabilities-page.tsx` · Design none · Tests none · Real e2e `frontend/e2e/real/feature-availability.real.e2e.spec.ts`
- State: DONE — Real run of 2026-12-30 on the real backend: `feature-availability` passed (notice shown, no console error); the notice is on the screenshots of the page.

## U. BIL-021 Billing events

### UC-BIL-U01 Publish canonical commercial facts
- Capability: U. BIL-021 Billing events
- Actors and permission: System.
- Preconditions: A subscription, entitlement, invoice or plan changed.
- Input: Domain event.
- Output: Public fact in the outbox, after commit.
- Main flow: 1. Aggregate raises the event. 2. Outbox publishes after commit. 3. Consumers read stable facts.
- No-op / rejection / concurrency / retry: Duplicate delivery is harmless to consumers. Provider payload is never exposed.
- UI states: None.
- Rules: Product §86, §87 BIL-029; spec BILREQ085-087.
- Acceptance: Given a plan change, then one `SubscriptionChanged` fact is published after commit.
- Evidence: BE `EventMappers/Billing/`, `Events/Billing/`, `contracts/events/notrelix.events.json` · FE none · Design none · Tests `BillingFactEventMapperTests.cs` · Real e2e none
- State: DONE — Plan changes, grant changes (granted, limit changed, disabled, revoked, expired) and invoice changes (issued, paid, payment failed, voided) are published through the outbox in the change's transaction, as version 1 contracts without amounts or provider data. No consumer needs them yet; a credit publishes nothing.

### UC-BIL-U02 Propagate an entitlement change to consumers
- Capability: U. BIL-021 Billing events
- Actors and permission: System.
- Preconditions: Entitlements changed.
- Input: Fact.
- Output: Consumers and caches refresh.
- Main flow: 1. Billing publishes. 2. Consumers invalidate.
- No-op / rejection / concurrency / retry: Lagging projection fails closed for risky features.
- UI states: None.
- Rules: Product §44, §45 BIL-016, §88; spec BILREQ034, BILREQ088.
- Acceptance: Given a downgrade, when the fact arrives, then a cached decision is dropped.
- Evidence: BE `Features/Billing/Entitlements/Services/BillingLimitResolver.cs`, `BillingStorageGate.cs` · FE `billing/use-billing.ts` (`capabilitiesQuery`) · Design none · Tests `backend/tests/Notrelix.Integration.Tests/Operators/OperatorConsoleIntegrationTests.cs` (a changed limit, the override and expiry cases, the plan change), `frontend/apps/web/src/routes/workspaces/$workspaceId/billing/__tests__/capabilities-query.unit.test.ts` · Real e2e none
- State: DONE — Nothing keeps a limit, so there is no fact to publish and no cache to drop: the server works a limit out on each request, its answers carry no cache header, and every page that shows or enforces a limit reads it again on mount and on return to the window. An upload that waits behind another reads the limit again when its turn comes. A page left open shows the old number until then; the server refuses by the new one.

## V. BIL-022 Billing observability

### UC-BIL-V01 Trace one billing operation end to end
- Capability: V. BIL-022 Billing observability
- Actors and permission: Engineers on call.
- Preconditions: An operation ran.
- Input: Operation or correlation id.
- Output: One trace: request, provider effect, webhook, settlement.
- Main flow: 1. Id flows through logs and metrics. 2. Engineer searches.
- No-op / rejection / concurrency / retry: No secrets or card data in logs.
- UI states: None.
- Rules: Spec BILREQ119; team spec section 71, 72.
- Acceptance: Given an operation id, then every step appears in one search.
- Evidence: BE `Features/Billing/Operations/BillingOperationTrace.cs`, `BillingOperationRunner.cs`, `Billing/Stripe/StripeBillingProvider.cs`, `BackgroundJobs/BillingEventStore.cs` · FE none · Design none · Tests `backend/tests/Notrelix.Integration.Tests/Rls/BillingOperationRealRoleTests.cs` (one id in every step, no payload in the logs), `backend/tests/Notrelix.Application.Tests/Features/Billing/BillingOperationTraceTests.cs` · Real e2e none
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): one search for the operation id found the request, the attempt, Stripe's request id, and the real events received and settled. An event caused on the provider's own pages (portal) names no operation. Metrics carry no per-operation id.

### UC-BIL-V02 Alert on reconciliation lag and entitlement errors
- Capability: V. BIL-022 Billing observability
- Actors and permission: Engineers on call.
- Preconditions: Signals exist.
- Input: Metrics.
- Output: Alert fires on stuck operations or decision errors.
- Main flow: 1. Metrics emitted. 2. Alert rules fire.
- No-op / rejection / concurrency / retry: None.
- UI states: None.
- Rules: Spec BILREQ120, BILREQ121.
- Acceptance: Given a stuck operation, then an alert fires within the set time.
- Evidence: BE none · FE none · Design none · Tests none · Real e2e none
- State: IMPLEMENTING — The lifecycle worker writes an error when a provider call or a provider event has waited more than 15 minutes. No alerting system reads it yet, and decision errors have no signal of their own.

## W. BIL-023 Migration/backfill

### UC-BIL-W01 Backfill subscriptions, entitlements and lineage
- Capability: W. BIL-023 Migration/backfill
- Actors and permission: System (migration).
- Preconditions: Accounts exist without Billing rows.
- Input: Account ids.
- Output: Free subscription and lineage per account; old plan fields mapped.
- Main flow: 1. Migration reads accounts. 2. Creates rows once. 3. Verifies counts.
- No-op / rejection / concurrency / retry: Re-run creates nothing. Staged expand and contract; no drop before consumers move.
- UI states: None.
- Rules: Product §105; spec BILREQ109, BILREQ113, BILREQ115, BILREQ118.
- Acceptance: Given a re-run, then row counts do not change.
- Evidence: BE none · FE none · Design none · Tests none · Real e2e none
- Lead decision (2026-12-31): no separate migration: the worker pass is the backfill while nothing is deployed.
- State: DONE — The lifecycle worker gives each active account without an open subscription its Free one, once; a second run creates nothing. There is no production data to map from `Account.PlanCode`, which Billing does not read.

### UC-BIL-W02 Replace the hard-coded frontend catalog with the API
- Capability: W. BIL-023 Migration/backfill
- Actors and permission: Frontend team.
- Preconditions: Plan read model exists.
- Input: None.
- Output: Plan names, prices and limits come from the backend.
- Main flow: 1. Remove the constants. 2. Read the catalog from the API.
- No-op / rejection / concurrency / retry: No second copy of plan truth.
- UI states: Loading, error.
- Rules: Product §105; spec BILREQ096, BILREQ111.
- Acceptance: Given a catalog change in the backend, then the page shows it without a frontend release.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/billing/plan` (Billing.Plan.Get, `GetWorkspaceBillingPlanQueryHandler`; the plan name comes from the database catalog), `GET /operator/v1/billing/plans` · FE the route's plan card (`billing/billing-api.ts`, `currentName`) and `frontend/apps/operator` read the catalog from the API · Design none · Tests `frontend/packages/dev/mock-backend/src/__tests__/billing-plan.unit.test.ts` · Real e2e `billing-plan.real.e2e.spec.ts`, `billing-catalog-change.real.e2e.spec.ts`
- State: DONE — No route or screen uses a hard-coded catalog, and the unused `features-billing` package with its constants is deleted. Real run of 2026-12-30: with the built frontend running, the Pro plan's name and price were changed in the database and the plan comparison showed the new ones after a reload (`billing-catalog-change`).

## X. BIL-024 Hardening/security

### UC-BIL-X01 Keep one account's billing data from another
- Capability: X. BIL-024 Hardening/security
- Actors and permission: System.
- Preconditions: Any billing read or write.
- Input: Account scope.
- Output: Cross-account access returns NotFound.
- Main flow: 1. Pipeline scopes by workspace and account. 2. Database policies back it up. 3. Account-wide counts come from definer functions returning numbers only.
- No-op / rejection / concurrency / retry: Identical NotFound.
- UI states: Permission denied.
- Rules: Product §96; spec BILREQ082-084; RULE tenant isolation (`NRX-003`, `NRX-004`).
- Acceptance: Given a user of account A, when they read account B billing, then NotFound.
- Evidence: BE `backend/src/Notrelix.Infrastructure/Billing/BillingUsageReader.cs` · FE none · Design none · Tests `backend/tests/Notrelix.Integration.Tests/Rls/BillingUsagePolicyTests.cs`, `backend/tests/Notrelix.Integration.Tests/Rls/BillingNonMemberDisclosureTests.cs`, `BillingTableIsolationRealRoleTests` · Real e2e none
- State: DONE — `BillingNonMemberDisclosureTests` answers an outsider and an unknown workspace the same; `BillingTableIsolationRealRoleTests` proves on the real database logins that the application login reads no row of another account in any billing table, and a new table fails until it is decided on; `BillingPaymentMethodRealRoleTests` and `BillingAccountOwnerRealRoleTests` refuse another account. The operator routes use their own principal, which reads across accounts by design.

### UC-BIL-X02 Never touch card data or secrets
- Capability: X. BIL-024 Hardening/security
- Actors and permission: System.
- Preconditions: Any payment flow.
- Input: None.
- Output: Only provider references and safe display data are stored or logged.
- Main flow: 1. Provider-hosted forms collect cards. 2. Logs redact. 3. Tests scan for PAN-like fields.
- No-op / rejection / concurrency / retry: A field that accepts card numbers is a defect.
- UI states: None.
- Rules: Product §64 BIL-023, §65; spec BILREQ077, BILREQ101.
- Acceptance: Given a full payment flow, then no log or table holds a card number.
- Evidence: BE `BillingReceiptPayload` (card, customer and unmapped events keep ids only), `PaymentMethod` (brand and last 4), `StripeBillingProvider` (logs status codes only) · FE none (no card field) · Design none · Tests `CardDataArchitectureTests`, `BillingReceiptPayloadTests`, `StripeBillingProviderTests.NothingTheProviderAnswers_IsLogged` · Real e2e none
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): after card setup, a declined and a taken payment, neither a full database dump nor the backend log held a card number, the secret key or the webhook secret. Subscription and invoice events are stored as received: they carry the billing name and email, no card data.

### UC-BIL-X03 Make commercial commands idempotent and rate-limited
- Capability: X. BIL-024 Hardening/security
- Actors and permission: System.
- Preconditions: Any billing command.
- Input: Idempotency key.
- Output: One effect per key; abuse throttled.
- Main flow: 1. Command carries a key. 2. Duplicate returns the first result. 3. Limiter caps calls.
- No-op / rejection / concurrency / retry: Plan change today has neither.
- UI states: Pending.
- Rules: Product §70 BIL-025; spec BILREQ100, BILREQ105; team spec section 69.
- Acceptance: Given a repeated command with one key, then one effect.
- Evidence: BE partial: capacity actions dedup by logical id; plan change has none · FE `billing/billing-api.ts` sends keys for mock calls · Design none · Tests `backend/tests/Notrelix.Application.Tests/Features/Billing/``BillingCapacityActionsTests.cs` · Real e2e none
- State: DONE — Every billing command of a tenant names an operation id or is a repeat-safe action. The operator plan change (`PUT /operator/v1/accounts/{accountId}/billing/plan`) takes `operationId`: a repeat of the same request returns the first result, the same id with another request is refused, and two concurrent runs cannot both commit (`operators.operator_operations`). Decision: it is limited to 30 calls a minute per address (`OperatorBillingByIp`).

### UC-BIL-X04 Audit every billing change
- Capability: X. BIL-024 Hardening/security
- Actors and permission: Auditors and billing managers.
- Preconditions: A billing mutation happened.
- Input: Actor, action, scope.
- Output: An audit entry naming who, what and when.
- Main flow: 1. Command writes the audit row. 2. Managers read it.
- No-op / rejection / concurrency / retry: No secrets in entries.
- UI states: Success.
- Rules: Product §96; spec BILREQ100; team spec section 70.
- Acceptance: Given a plan change, then an audit entry names the actor and both plans.
- Evidence: BE account audit entries for customer, subscription, plan, billed members, invoice, cancel/resume, trial, checkout,
  portal, sales request and card changes; `ListAccountAuditQuery` leaves them out for a reader without ViewBilling · FE the
  account audit shows the summaries · Design none · Tests `BillingAuditReadRealRoleTests` and the Billing real-role classes ·
  Real e2e none
- State: HARDENING — Every billing change writes an account audit entry. A change made at the provider is recorded with the payment provider as its actor (`actorSource` `PaymentProvider`) and names both plans; a change the operator makes (plan, termination, override) is in the account history too, as `Operator`, and in the operator audit with the person. The web account audit page lists them under a Billing area, to a reader who may see billing, and names the payment provider or the operator when no person of the account acted. Missing for DONE: the sentence that names the plans or the invoice is stored in English, so a Vietnamese page shows it in English; the page was not opened on the real backend.

### UC-BIL-X05 Coordinate Billing when an account closes
- Capability: X. BIL-024 Hardening/security
- Actors and permission: System (Accounts owns closure).
- Preconditions: Accounts closes an account.
- Input: Account id.
- Output: Subscription ends with its period, no further renewal, invoices kept.
- Main flow: 1. An account is closed. 2. The billing worker finds its provider subscription still renewing and asks the provider to end it with its period. 3. The provider's event records the end on the subscription and in the account audit.
- No-op / rejection / concurrency / retry: Billing never deletes the Account. A repeat asks for the same setting and changes nothing. Reopening the account does not resume the subscription; a billing manager resumes it from the billing page.
- UI states: None.
- Rules: Product §75, §76 BIL-027; spec BILREQ079.
- Acceptance: Given a closed account, then no new invoice is issued and old ones remain.
- Evidence: BE `BillingAccountClosureRunner`, `BillingAccountClosureStore`, run by `BillingLifecycleService` · FE none · Design none · Tests Application `BillingAccountClosureRunnerTests`, Integration `BillingOverdueAndCancelRealRoleTests` (worker login) · Real e2e none
- State: DONE — Stripe sandbox run of 2026-12-30 (part 6.2): closing an account stopped the renewal at Stripe within a minute and wrote the audit entries; invoices stayed. It is built from the account's state, so a missed pass is made by the next one.

### UC-BIL-X06 Keep commercial evidence after product or account deletion
- Capability: X. BIL-024 Hardening/security
- Actors and permission: System.
- Preconditions: Resources, users or accounts deleted.
- Input: None.
- Output: Invoices, payments and usage evidence stay, minimized.
- Main flow: 1. No cascade into Billing tables. 2. Personal data minimized where law allows.
- No-op / rejection / concurrency / retry: A cascade delete is a defect.
- UI states: None.
- Rules: Product §97, §98 BIL-033, §99; spec BILREQ080, BILREQ081.
- Acceptance: Given a deleted workspace, then its invoices remain readable by the account.
- Evidence: BE schema constraints · FE none · Design none · Tests `backend/tests/Notrelix.Integration.Tests/Billing/BillingEvidenceRetentionTests.cs` · Real e2e none
- State: HARDENING — No deletion outside Billing cascades into its tables (checked against the database) and no job deletes evidence. The retention period and what may be minimised still need the owner's legal check; a retention setting comes with the first job that would delete.

## Endpoints with no use case

None. All three Billing endpoints appear in Evidence lines: `GET .../billing/plan` (UC-BIL-A01), `PUT .../billing/plan` (UC-BIL-R01), `GET .../billing/capabilities` (UC-BIL-E02, T01, T04). Routes used only by the mock frontend (listed in 1.4) have no producer and are named in the use cases that need them.

# 4. Product decisions applied

- Product decision (owner, 2026-10-26): Billing options accepted: the artboard's four tiers, account-level scope, no payment provider yet and payments mock-only, overdue blocks new members only and never data, plan change is development-only (superseded 2026-10-31: the platform operator changes the plan, a tenant never does), contact sales is stored as a request. Used by UC-BIL-A05, F01, R01, R11, S02, S04, K01.
- Product decision (owner, 2026-10-26): no billing plan gates in Work Management for now; capability checks stay behind the entitlement port and allow. Used by UC-BIL-F02.
- Product decision (owner, 2026-12-29, replaces the rule of 2026-10-31 and the interim roles below): only an active account Owner, and a person an account Owner delegates through a custom role, holds `ViewBilling` and `ManageBilling`; a workspace Owner holds neither for being one. Used by UC-BIL-J01, J02, J05 and every billing read and change.
- Lead decision (2026-10-30): Notrelix has three roles for billing today. The account owner may switch plan in development. Workspace Owner and Admin may read billing (interim). Billing managers (owner plus delegates) become the managing role when Governance adds billing actions (UC-BIL-J05).
- Lead decision (2026-10-30): one trial per account per plan family, 14 days, no card required, on conversion without a payment method the account moves to Free (Stripe pause-style behavior, [Stripe test guidance](https://tessl.io/registry/testland/stripe-subscription-billing-test-author)). Used by UC-BIL-B03, B04.
- Lead decision (2026-10-30): past due has a 14-day grace with retries and notices at day 0, 3 and 7; after grace only new members and guests are blocked (matches decision 46). Used by UC-BIL-S01, S02, S05.
- Lead decision (2026-10-30): late usage after period close is applied to the next period and flagged as late; a correction row is available to move it. Used by UC-BIL-H02.
- Lead decision (2026-10-30): invoices, payments and usage evidence are kept 10 years; personal data on them is minimized on user deletion. Used by UC-BIL-X06.
- Lead decision (2026-10-30): seat removal applies at renewal and never below seats in use; credits are not cash. Used by the retired UC-BIL-R12.
- Lead decision (2026-10-30): privileged billing actions (manual override, void or credit, immediate termination, repairs) need a platform operator principal that does not exist. UC-BIL-D02, D03 and R09 were built on that principal 2026-10-31 (owner decision: a separate operator account, its own sign-in and database login, an audit row per action) and are INTEGRATING; UC-BIL-L05 stays BLOCKED (it also needs invoices).

# 5. Canonical updates required

For `docs/product/billing.md`:

- Add a section "Trial": 14 days, no card, one per account per plan family, conversion rule (Part 4).
- Add to "Past due": retries and notices at day 0, 3, 7 (the 14-day grace and what it stops are there since 2026-12-24).
- Add to "Late usage": late facts apply to the next period and are flagged late.
- Add to "Retention": 10-year retention of invoices, payments and usage evidence.
- Add a section "Billing administration roles": account Owners and delegates (billing managers); one account can have several managers.
- Add a section "Invoice profile": company, tax id, address, email on the Billing Customer; VAT stored on each invoice at issue and never recomputed.
- Add a section "Seats": removal at renewal, not below seats in use; extra seats prorated by days left in the period.
- Add a section "Notices": card expiry, dunning and trial-end notices go to billing managers through Collaboration.
- State the plan tiers: the backend catalog has three (free, pro, enterprise), the artboard four (adds business); the owner must confirm the tier list before the catalog is built.

For `docs/product/governance.md`: add billing actions (view billing, manage plan, manage payment method, export invoices) so Billing stops reusing `ManageWorkspaceSettings`.

# 6. Not covered

| Product-doc section | Reason |
|---|---|
| 1 Mission, 2 Owns, 3 Does not own, 4 Language, 104 Current source alignment, 105 Ambiguity watch, 118 Related owners, 119 Final rule | Orientation and review text; no behavior. Rules live in the cited use cases. |
| 5-8, 13-17 (Plan identity, FeatureCode, limit units, unlimited) | Reached through UC-BIL-A03 and UC-BIL-E01; they are data rules, not separate flows. |
| 9, 10 (Plan lifecycle) | UC-BIL-A03. |
| 11, 12 (Plan price) | UC-BIL-A04. |
| 18-20 (Billing Customer, provider customer ID) | UC-BIL-N01, J04. |
| 35 (Subscription Item) | No separate user flow (seat purchase retired, part 6.1). |
| 38-45 (Entitlement scope, source, precedence, cache) | UC-BIL-D01 to D03, E01, U02. |
| 46-58 (Usage) | UC-BIL-G, H, I. Usage versus Analytics (57, 58) is a boundary rule owned by [analytics](../../product/analytics.md); no Billing flow. |
| 77-85 (relations to Workspaces, Governance, Work Management, Automation, Integrations, Documents, Collaboration, Analytics) | Consumer contracts: UC-BIL-F01 to F04, I01, I02, J05, F03. Work Management gate is deliberately absent (decision 108). Integrations connection-count gate has no use case yet because Integrations has not asked for one. |
| 106-110 Change impact; 111-115 Checklists; 116 Testing; 117 Stop conditions | Review aids. Checklist items are covered by the Acceptance lines of the use cases they name; stop conditions are in the Rules lines of UC-BIL-C01, E03, X02, X06. |
| Pause subscription (listed "where supported" in section 22) | Not supported in the product; no use case until the owner asks. |
| Add-on and promo entitlements (`EntitlementSource.AddOn`, `Promo`) | Spec BILREQ134 says these are not exposed as completed use cases. |
| Multi-currency, tax engines, coupons | Not in product docs; not enterprise baseline for v1. |

## 6.1 Retired use cases

These were catalogued and then decided out of scope. They keep an id so none is dropped silently. They have no state and are not counted in part 1.

| Id | Use case | Capability | Deciding decision |
|---|---|---|---|
| UC-BIL-Q03 | Check a seat purchase that is still waiting for the bank | Q | Owner, 2026-12-29: Pro is billed for each active member (2026-12-28), so nobody buys seats ahead |
| UC-BIL-R10 | Get a quote for extra seats | R | The same |
| UC-BIL-R11 | Buy extra seats | R | The same |
| UC-BIL-R12 | Reduce seats at renewal (enterprise baseline) | R | The same: the billed number follows who holds a member seat |

## 6.2 Stripe sandbox run of 2026-12-30

The dev backend on the application login, two test accounts, the pinned API version 2026-11-18.endive, events delivered by `stripe listen`. No live key, no real card.

| Step | Result |
|---|---|
| Members and the billed quantity | Guests and removed people are not billed. A quantity changed at Stripe went back to the real number of members. |
| Cancel at the period end, resume | Shown after about 12 and 14 to 27 seconds. |
| Invoice PDF | Downloaded, `application/pdf`. |
| Add a card on the hosted page | Refused at first: the provider renamed `payment_method_types`. Works since #1118. |
| Same card setup sent from another account | Not found. |
| Change the default, remove a card, remove the only card | Applied, applied, refused. |
| Charge a declined card | Overdue after about 31 seconds, with the invoice, the card and the restriction date. |
| Pay with the declined card, then a good one | Declined; then taken, and the account back to normal in about 6 seconds. |
| Unsigned and forged events, a real event sent again | Refused, nothing stored; one receipt, no second effect. |
| A cancellation at Stripe that nobody heard | Found and applied by the reconciliation. |
| Close the account | Renewal stopped at Stripe within a minute; audit entries written. |
| Search for card numbers and keys | None in a full database dump or in the backend log. |

Not run: reminder emails (UC-BIL-K05, S05, S06; the overdue state was over before a notice was due), the bank's extra confirmation, a purchase with several members through the checkout page in this run, and the billing page in a browser.

## Lane decisions

- 2026-12-12 UC-BIL-A01: the tier list stays Free, Pro, Enterprise and the artboard's fourth tier (Business) is not built; the catalog is data the operator publishes, and a new tier needs a product decision, so the real page draws whatever the catalog lists.
- 2026-12-12 UC-BIL-A01: reading the plan stays `ViewBilling` (the Owner, or a custom role the Owner grants); the stricter answer is the enterprise default and matches the 2026-10-31 tightening, and the mock now answers the same.
- 2026-12-12 UC-BIL-A02: the comparison is one read (`GET .../billing/plan`) and not a second route; the plan answer already carries the catalog, so a second read could only disagree with it.
- 2026-12-12 UC-BIL-A02: a price is the amount per member per month in whole VND (a currency without a minor unit), taken from the revision; Free is 0 and shows as Free, and the `enterprise` family is contract-priced and shows Contact sales instead of a price.
- 2026-12-12 UC-BIL-A03: the baseline seed gives Pro a list price of 89,000 VND (the artboard value) for new environments only; existing environments keep 0 until the operator publishes a revision, because the seed never touches what exists.
- 2026-12-12 UC-BIL-A04: a price lives on the immutable plan revision and a price change is a new revision, so no second price table can disagree; the unused `PlanPrice` entity stays in place until a cleanup removes it.
- 2026-12-12 UC-BIL-A05: a contact-sales request is stored in its own table through a bounded owner function and the RLS rule against tenant billing writes is not relaxed; a table exception with an INSERT grant would widen the application login for one feature.
- 2026-12-12 UC-BIL-A05: one request per account and plan family stays open for 30 days and answers repeats, so a retry or a second click cannot spam sales and no client-supplied key is needed for correctness.
- 2026-12-12 UC-BIL-A05: only `ViewBilling` holders may ask and see "request sent"; the platform operator reads all requests through `GET /operator/v1/billing/sales-requests`, because no manage-billing permission exists before UC-BIL-J05.
- 2026-12-12 UC-BIL-B01: the default Free subscription is created by the lifecycle worker and not inside account creation, because Accounts is outside this lane and a billing write in that transaction would couple the two contexts; the resolver's Free fallback covers the gap of up to one pass.
- 2026-12-12 UC-BIL-B01: one open account-level subscription per account is enforced by a partial unique index (the defect of Part 1.4), and the migration expires older duplicates first, keeping the newest, so the index can be built on existing data.
- 2026-12-12 UC-BIL-B01: a Free subscription has a monthly period that the worker renews, so Free and paid rows share one period model and B05 has a subject that needs no payment.
- 2026-12-12 UC-BIL-B02: the subscription is its own read (`GET .../billing/subscription`) and the plan read of the catalog work is left unchanged, so the two answers cannot collide; it stays `ViewBilling` (the Owner), the stricter default.
- 2026-12-12 UC-BIL-B03: the trial is the one plan move a tenant starts, 14 days, no card, one per account per plan family, only on the self-serve Pro tier (Enterprise is sold by contract, Free needs none), because the product decision of 2026-10-30 says so and a tenant plan switch stays closed otherwise.
- 2026-12-12 UC-BIL-B03: starting a trial needs `ViewBilling` (Owner, or a role the Owner gave that right) because no manage-billing permission exists before UC-BIL-J05; this is the stricter reading.
- 2026-12-12 UC-BIL-B03: the trial is written by the bounded function `ops.start_billing_trial` and the tenant login still has no write on subscriptions, because a table exception would widen the application login for one feature; the function checks the request scope, the plan row and the open subscription itself.
- 2026-12-12 UC-BIL-B03: the trialed plan families live on the subscription row (`trialed_plan_families`) and every row of the account counts, so a trial used before an expiry is still used and no second table can disagree.
- 2026-12-12 UC-BIL-B04: with no payment method known, a platform-managed trial always ends on Free; a trial linked to the provider is moved only by provider events, because the provider owns conversion and a worker guess could contradict it.
- 2026-12-12 UC-BIL-B05: the worker renews Free only and never extends a paid period, because a paid renewal without a payment would be a free extension; paid renewal is a provider event.
- 2026-12-12 UC-BIL-B06: a platform-managed paid subscription past its end is expired and not extended (the operator renews it by a plan change), because the stricter default is that nothing paid continues without a payment or an operator act.
- 2026-12-12 UC-BIL-B06: a subscription with a scheduled cancellation is left to the scheduled-change worker (UC-BIL-C02), so a cancellation ends as Canceled and not as Expired.
- 2026-12-12 UC-BIL-B01: the worker is on by default and off in the Testing environment unless configured, so a test host never races its own seeded rows.
- 2026-12-12 UC-BIL-N01: the checkout worker creates a missing customer with its own login (a guarded insert, once, with the audit entry) and the application-login functions of migration 040 stay closed to the worker; widening those grants for one caller would loosen a boundary that a test pins.
- 2026-12-12 UC-BIL-N02: the page chooses the operation id and it is the idempotency key, and one pending checkout of the same plan answers a second click; the id alone would not stop two tabs from starting two provider sessions.
- 2026-12-12 UC-BIL-N02: a plan is named by its catalog code and the newest active revision of a self-serve paid family is bought; Free and the contract-priced Enterprise are refused (Enterprise goes through sales), so an old revision is never sold by accident.
- 2026-12-12 UC-BIL-N02: the provider price of each family comes from `Billing:Stripe:Prices` and not from the catalog or a request; a family with no price fails closed as not mapped and the catalog data stays provider-free.
- 2026-12-12 UC-BIL-N02: an account that already holds a provider subscription cannot start a second checkout and changes its plan in the portal; this is the stricter answer and it prevents two subscriptions for one account.
- 2026-12-12 UC-BIL-N02: success and cancel addresses are the configured `Frontend:AppBaseUrl` plus a path the server chooses; an address from a request would be an open redirect through the provider.
- 2026-12-12 UC-BIL-N02: a retryable provider failure is retried with the same key up to 5 times with a growing wait and then the operation is Unknown and never retried blindly; a refusal is Failed at once, so a person never waits on something that cannot succeed.
- 2026-12-12 UC-BIL-N03: opening the portal never creates a customer (the request is refused with a stable code when none exists), and a person who may not read billing gets the same 403 or 404 as a stranger.
- 2026-12-12 UC-BIL-N03: a settled link is handed out for 15 minutes only and the adapter accepts only an https address on the provider's own domain; a link that leads elsewhere would send a person to a page we do not control.
- 2026-12-12 UC-BIL-N02: asking for a checkout or portal needs `ViewBilling` (the Owner, or a role the Owner grants) because no manage-billing permission exists before UC-BIL-J05; it moves to that permission when delegation arrives.
- 2026-12-12 UC-BIL-N04: the operation read is scoped to the caller's account by the table policy and an account filter and returns only a stable error code, so an id of another account looks like an unknown id and no provider text is shown.
- 2026-12-13 UC-BIL-R01: an operator plan change on a subscription the payment provider bills is refused with a conflict, because the provider's next event would silently put the plan back; the stricter answer is that the plan is changed at the provider or the subscription is terminated.
- 2026-12-13 UC-BIL-R02: the plan of a provider-billed account follows the price the provider reports (`Billing:Stripe:Prices`, family by price) and only while the subscription is Active or Trialing, so an unpaid or incomplete checkout and an unknown price widen nothing.
- 2026-12-13 UC-BIL-R02: a row already on a revision of the paid family keeps its revision and only a new family gets the newest active revision, so a grandfathered price is never replaced by a provider event.
- 2026-12-13 UC-BIL-R02: the upgrade, downgrade and cancel actions need `ManageBilling` (Owner only, the action added by the billing permission fix), not `ViewBilling`, because whoever changes the plan or opens the provider's portal can cancel the subscription or change the card; section J reuses it for delegated billing managers.
- 2026-12-13 UC-BIL-J05: checkout, the billing portal, a trial and a sales contact need the new `ManageBilling` action (Owner only; no other role holds it), and `ViewBilling` only reads; section J reuses `ManageBilling` for delegated billing managers, because whoever opens the provider's portal can cancel the subscription or change the card, and a custom role given `ViewBilling` to see invoices must not get that.
- 2026-12-13 UC-BIL-N04: an operation is read with `ViewBilling` but its hosted address is returned only to the person who asked for it, so another reader of billing sees the status and never the link.
- 2026-12-13 UC-BIL-K01: a card is entered on Stripe's hosted page (Checkout in setup mode) and the return is confirmed from the billing page by reading the setup from the provider; Stripe Elements in our page would put card fields on our origin.
- 2026-12-13 UC-BIL-K01: the payment method calls sit in their own port `IPaymentMethodProvider` next to `IBillingProvider` (same HTTP client, key, result type and failure codes) so the checkout and portal lane, which changes `IBillingProvider`, does not collide with it.
- 2026-12-22 UC-BIL-K01: a setup whose return was lost (tab closed) needs no stored operation: the provider's `payment_method.attached` event brings the card, and confirming it later still makes it the default when the account has none.
- 2026-12-22 UC-BIL-K03: the provider is told inside the write request's transaction (10 second timeout) and a failure throws, because a returned failure would commit the local change; the page would then hide the card or the link the person needs for another try while the provider still charges the old card.
- 2026-12-22 UC-BIL-K01: adding, confirming, changing the default and removing a card need `ManageBilling` (Owner only) and `ViewBilling` only reads; the list says whether the reader may change the cards, decided by the same policy as the change, so the page shows no action that would be refused.
- 2026-12-13 UC-BIL-K02: a card belongs to the account, so the list is read through a bounded function that checks the caller's access to the workspace it is asked through and returns the account's cards; the table's workspace policy and its fast-path test stay unchanged and the application login still cannot write it.
- 2026-12-13 UC-BIL-K02: only Stripe cards are listed; a bank transfer on file waits for invoicing (UC-BIL-L) because transfer is an invoice payment mode, not a stored method.
- 2026-12-13 UC-BIL-K03: the same default is a no-op and a stale expected version is a conflict (409); the account lock makes concurrent changes serial, so the last one wins and exactly one default exists, which a unique index also enforces.
- 2026-12-22 UC-BIL-K04: removal marks the row Removed and keeps it as history; the new default is set at the provider before the old card is detached, so the provider always has something to charge.
- 2026-12-13 UC-BIL-K04: the last card is refused only while an Active, PastDue or Unpaid subscription above Free exists; a trial or a Free account may remove its only card, because a charge has nowhere to go only once money is owed.
- 2026-12-13 UC-BIL-K04: payment method changes are not written to the account admin change log, because adding an audit kind touches the Accounts area; the row (created_by, updated_by, version, Removed) is the history for now.
- 2026-12-13 UC-BIL-K05: the notice goes to the Owners of the workspace the card was added through, as email and as the page banner, one per card and period (an expiry month, or one failed charge); an inbox notification needs a billing intent contract in Collaboration that does not exist.
- 2026-12-29 UC-BIL-K05: the notice goes to the billing managers of that workspace (Owners and holders of a role that manages billing), the same people the page names.
- 2026-12-13 UC-BIL-K05: a card counts as expiring from the first day of the month before its expiry month and as expired from the month after it (valid through the end of the expiry month, UTC), the same rule on the page and in the worker.
- 2026-12-13 UC-BIL-K05: a failed payment marks the default card declined once per streak and the next paid invoice clears it, so provider retries do not repeat the notice.
- 2026-12-13 UC-BIL-K01: the add flow has no artboard in `Final-Billing.dc.html` (it shows the card row and an Đổi thẻ link only); it is drawn in the Final-* shell as a box with in-place confirmation, and no canvas was published.
- 2026-12-22 UC-BIL-K01: starting and confirming a setup carry no idempotency key: a stored answer would keep the hosted address and could hand it to another person, and a stored failure would answer every retry; a repeated start only makes another page, and the provider's card reference is unique.
- 2026-12-22 UC-BIL-K03: the default is set on the provider's subscription and then on the customer, because Stripe charges `subscription.default_payment_method` before `invoice_settings.default_payment_method` and a hosted checkout sets the first (Stripe API, Subscriptions and Customers). An Incomplete subscription is left out: Stripe refuses the change.
- 2026-12-22 UC-BIL-K02: an event about cards or the customer (`payment_method.attached`, `.detached`, `.updated`, `.automatically_updated`, `customer.updated`) only says that something changed; the worker reads the cards and the default again from the provider under the account's lock, so late, repeated and out-of-order events end in the same state. A subscription event that names an unknown default does the same and never waits for it.
- 2026-12-22 UC-BIL-K02: the receipt of a card or customer event keeps only its ids: the payload carries the holder's name, email and address, which nothing here needs. A card the provider reports is filed under the workspace that last opened the provider's pages, else the account's first workspace, because its notices go to that workspace's Owners.
- 2026-12-22 UC-BIL-L04: any invoice event of the provider may create the invoice, found by the provider's id under one lock, because events arrive in any order; the order inside one invoice is lifecycle step, attempt count, provider time, event id, and paid and void are final.
- 2026-12-22 UC-BIL-L04: one stored event moves the invoice and the subscription in one transaction and each keeps its own order, so a settlement that is older than the last subscription update is not lost; no second worker or receipt table was added.
- 2026-12-22 UC-BIL-M03: a failed payment is a time on an open invoice and not a status, because the invoice stays payable and the provider retries it; only the provider's own "uncollectible" stops collection.
- 2026-12-22 UC-BIL-L03: the document is the provider's own PDF, fetched as a fresh link per request, and not a file we render; our own PDF would be a second legal document that can disagree with the issued one and needs a PDF library, and storing a copy would add a retention question.
- 2026-12-22 UC-BIL-L03: the link is an operation like the portal's (15 minutes, https on the provider's domain only, only for the person who asked) and every request is audited, because an invoice is commercial data (product §96); reading billing is enough to download, paying is not.
- 2026-12-22 UC-BIL-M01: a payment is a billing operation whose id is the provider's idempotency key; while its result is unknown it answers every other click for one hour or until the provider reports a failure, so two tabs make one attempt and a lost answer does not block the invoice for good.
- 2026-12-22 UC-BIL-M01: a payment the provider accepted is never shown as paid; the invoice changes only by the provider's event, and a bank that wants the person is a link to the provider's page that opens beside the app.
- 2026-12-22 UC-BIL-L02: the buyer's name and tax id are stored with the invoice and the address and e-mail are not, because the page needs only the first two and the document has the rest.
- 2026-12-22 UC-BIL-L06: tax is stored and shown only as the provider reports it and no rate is ever computed here; the VAT rate and the legal e-invoice are the owner's decision.
- 2026-12-22 UC-BIL-S01: the past-due and recovery policy starts from `InvoicePaymentFailed` and `InvoicePaid`, which are raised once per change; nothing of the policy is built in the invoice work.
- 2026-12-22 UC-BIL-R02: the real run signs its own provider messages with a secret made for that run and writes the one customer row the checkout call would have stored, because no Stripe key exists; nothing in it stands for a run against Stripe.
- 2026-12-24 UC-BIL-R06: the provider owns a subscription it bills, so canceling and keeping it are operations like a checkout or a payment; the local flag changes only from the provider's signed event, and nothing here guesses a result the provider did not report.
- 2026-12-24 UC-BIL-R06: one request is open per account. The same request answers with the open operation, the opposite one is refused until the first has a result or an hour has passed, so two tabs cannot leave the provider and the page in different states.
- 2026-12-24 UC-BIL-R06: the request carries the subscription version the person saw, so a page opened before a change cannot undo it.
- 2026-12-24 UC-BIL-R06: a plan the platform operator set up, a trial and Free have no cancel action (`billing.subscription.not-managed`); ending an arranged plan is a conversation with Notrelix and the operator already can (UC-BIL-R09).
- 2026-12-24 UC-BIL-R08: a deleted subscription ends whatever arrived before its message, because the provider never brings one back; every other late event changes nothing.
- 2026-12-24 UC-BIL-S01: the grace is 14 whole UTC days after the day of the first failure (lead decision of 2026-10-30 and the board's dates), so the page can name a day; it was 7 days to the second. It is counted from the failure and not from when its report arrived.
- 2026-12-24 UC-BIL-S02: an overdue account keeps its paid plan until the later of its period end and its grace end. The code took the plan away after the grace, which froze custom roles and lowered limits; owner decision 46 allows only new members to be stopped.
- 2026-12-24 UC-BIL-S02: sending an invitation is not refused while overdue, as for the seat limit; taking the seat is.
- 2026-12-24 UC-BIL-S03: a settled invoice does not make an account Active while another invoice of the subscription is still owed.
- 2026-12-24 UC-BIL-P03: two events of one provider second are ordered by how much they say about the subscription and only then by id: a renewal reports the paid invoice and the new period in the same second, and the order by id alone dropped the new period.
- 2026-12-28 UC-BIL-I05: the server compares the use of today with the limits of the day the plan ends, not the browser with the Free plan: a limit an operator granted may still run on that day, and the browser does not see its end date.
- 2026-12-28 UC-BIL-T02: the invitation dialog tells the Owner about seats and stops nothing. An invitation takes no seat and may be accepted when one is free; holding it back at the limit is what the drawn dialog does and is a decision for the owner.
- 2026-12-28 UC-BIL-R11 (owner decision): Pro is billed for each member, not for seats bought ahead. A checkout charges for the people who hold a member seat (`ops.billing_account_usage`, at least one; guests are free), and `BillingSeatQuantityRunner` keeps the provider's quantity equal to them after anyone joins or leaves. The rest of the period is prorated on the next invoice (`create_prorations`), also as a credit. The quantity on the subscription (`billed_quantity`) follows the provider's events only, and each change is on the account's history. So nobody buys, quotes, checks or gives back seats: UC-BIL-R10, R11, R12 and Q03 have nothing left to build, and they are retired since 2026-12-29 (part 6.1). Their mock dialogs are still reached by the mock build and were left in place.
- 2026-12-30 UC-BIL-I05 (owner decision): the things over a limit are listed by name before a paid plan is cancelled. A name is given only where the caller may see it, the rest are counted; the list is what was added after the limit was full, since a limit refuses only new things.
- 2026-12-30 UC-BIL-T02 (owner decision): an invitation is sent when seats are full, because it takes no seat; the dialog says how many can join. The drawn dialog that holds invitations back is not built.
