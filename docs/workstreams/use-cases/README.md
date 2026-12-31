---
document_id: WRK-UC-README
document_type: workstream-use-case-router
status: active
owner: engineering-delivery
applies_to:
  - use-case-catalog
  - capability-acceptance
  - delivery-sequencing
evidence:
  - docs/workstreams/README.md
  - docs/workstreams/capability-delivery-map.md
  - docs/delivery/definition-of-done.md
  - docs/delivery/product-delivery-lifecycle.md
  - docs/workstreams/product-roadmap.md
  - docs/templates/feature-spec-template.md
review_on:
  - capability-state-change
  - product-semantic-change
  - team-capability-decomposition-change
---

# Use-case catalog

## 1. Purpose

This directory lists every use case of Notrelix, one file per bounded context (module), grouped by the capabilities that `docs/workstreams/teams/*.md` already defines.

For each use case it answers:

- who may do it, and on which resource;
- what goes in and what comes out;
- how it runs, including no-op, rejection, conflict and retry;
- which user-visible states the UI must show;
- how it is accepted;
- what exists today in backend, frontend, design and tests, and what is missing.

It lets a team, a reviewer or a coding agent build and accept a capability without inventing behaviour.

## 2. Authority position

This catalog sits at the workstream level (`docs/workstreams/README.md` §2).

- Product meaning stays in `docs/product/<context>.md`. A use case links the rule it exercises; it does not redefine it.
- Requirement IDs of `docs/workstreams/executions/work-management/work-management.spec.md` (the only retained execution spec) are cited, not restated.
- When a use case needs behaviour the product docs do not decide, the file records the product decision and lists it under "Canonical updates required", so the owning product doc absorbs it.
- Source, tests and CI remain the proof of current behaviour.

## 3. Files

| Context | File | Team spec |
|---|---|---|
| Accounts | [accounts.md](accounts.md) | [identity-accounts](../teams/identity-accounts.md) |
| Identity | [identity.md](identity.md) | [identity-accounts](../teams/identity-accounts.md) |
| Workspaces | [workspaces.md](workspaces.md) | [workspace-governance](../teams/workspace-governance.md) |
| Governance | [governance.md](governance.md) | [workspace-governance](../teams/workspace-governance.md) |
| Work Management | [work-management.md](work-management.md) | [work-management](../teams/work-management.md) |
| Documents | [documents.md](documents.md) | [documents-collaboration](../teams/documents-collaboration.md) |
| Collaboration | [collaboration.md](collaboration.md) | [documents-collaboration](../teams/documents-collaboration.md) |
| Chat | [chat.md](chat.md) | [chat](../teams/chat.md) |
| Automation and Integrations | [automation-integrations.md](automation-integrations.md) | [automation-integrations](../teams/automation-integrations.md) |
| Billing | [billing.md](billing.md) | [billing-entitlements](../teams/billing-entitlements.md) |
| Analytics and Reporting | [analytics.md](analytics.md) | [analytics-reporting](../teams/analytics-reporting.md) |
| Platform and Foundation (system use cases) | [platform-foundation.md](platform-foundation.md) | [platform-foundation](../teams/platform-foundation.md) |

## 4. File layout

Every context file has the same parts:

1. **Assessment**: state per capability, the main gaps, defects found in shipped code, and the enterprise baseline the context is measured against.
2. **Index**: one row per use case: `ID | Use case | Capability | Actors | BE | FE | Design | Real e2e | State | Gap`.
3. **Use cases**: one block per use case, grouped under its capability.
4. **Product decisions applied**: decisions this catalog relies on that the product docs do not yet state.
5. **Canonical updates required**: exact text the owning product doc must absorb.
6. **Not covered**: product-doc sections deliberately not turned into a use case, with the reason.

## 5. Use-case block

IDs are `UC-<CTX>-<capability letter><nn>`, for example `UC-WM-A01`. They are catalog coordinates, not rule IDs.

```text
### UC-WM-A01 Create a board
- Capability: <team capability id and name>
- Actors and permission: <roles; the permission name from Governance>
- Preconditions:
- Input: <fields, limits, validation>
- Output: <state change, emitted fact, what other people see>
- Main flow: <numbered steps>
- No-op / rejection / concurrency / retry: <semantic no-op; each rejection; expected version; idempotency>
- UI states: <the feature-spec §12 states that apply>
- Rules: <product doc section and rule ids; execution-pack requirement ids>
- Acceptance: <Given / When / Then, each testable>
- Evidence: BE <route, handler> · FE <route, component> · Design <artboard> · Tests <files> · Real e2e <spec>
- State: <state word> — <gap to DONE>
```

## 6. State words

The lifecycle of `docs/workstreams/README.md` §8, applied to one use case:

| State | Meaning |
|---|---|
| DEFINED | Behaviour is specified; no code exists. |
| IMPLEMENTING | Some backend or frontend code exists; the use case cannot run end to end. |
| INTEGRATING | Backend and frontend exist and connect; end-to-end proof or required states are missing. |
| HARDENING | Runs end to end against the real backend; gaps remain in states, design fidelity, tests or security proof. |
| DONE | Every line of the acceptance standard (§7) holds on one commit of `develop`. |
| BLOCKED | Waits on a named decision or dependency. |

## 7. Acceptance standard

The four-line standard for DONE (backend, frontend, design, real end to end), the evidence rules, and who accepts what are owned by [`docs/delivery/product-delivery-lifecycle.md`](../../delivery/product-delivery-lifecycle.md) (DEL-003 to DEL-005). A use case's pull request sets DONE; the lead reads the diff and the Evidence line and merges. Versions are accepted by the owner (DEL-012).

The design canvas holding the artboards is the owner's claude.ai artifact `18L4jUXGfdXh7Wn9YQvA2x`. Artboard ids in the catalog refer to it.

## 8. System assessment

Counts are generated: run `make uc-counts`. CI shows them in the job summary.

Patterns that repeat across contexts, each detailed with file paths in the context files:

- Competing writes without an expected version, so a stale write silently overwrites (Work Management items, workspace members, automation rules, page rename, comments, billing plan change, account rename).
- Creates without an idempotency key, so a retry can duplicate (workspace create, invitations, page create, comment create).
- Unbounded reads that load a whole board, page tree, member list or comment thread.
- Frontend surfaces that run only on the mock backend (Billing, Analytics dashboards, custom roles, automation and integrations packages).
- Routes whose handlers throw `NotImplementedException` (page move, calendar sync) and facts that are stored but never acted on (five automation triggers, sharing policy, API token scopes).
- Real end-to-end proof covers about one use case in six.

## 9. Decisions only the product owner can make

These block use cases in several contexts. They are security-principal, tenant or data-destruction choices (`AGENTS.md` §13), so no lead decision was taken, except where a row below says decided.

| # | Decision | Blocks |
|---|---|---|
| 1 | Platform operator principal: decided and built 2026-10-31 (a separate account, its own sign-in scheme and database login, an audit row per action; UC-ACC-D01, D02 HARDENING, UC-BIL-A03, D02, D03, R09 INTEGRATING). Still open: what the customer sees as the audit actor, consent-based support access, operator MFA | none now; was UC-BIL-L05 and UC-ANA-X02, now DEFINED (register 13, 14) |
| 2 | Anonymous principal and abuse controls (rate limit, captcha, spam handling) for public forms, share links, public pages and public comments | UC-WM-N06 (UC-GOV-G03, UC-GOV-G05 and UC-COL-H08 now DEFINED, register 8; UC-DCT-A15 decided and built 2026-12-06: public page links, link-only, noindex, a workspace switch off by default) |
| 3 | Deletion and retention: account, workspace and page deletion windows, export before deletion, identity anonymization. Decided 2026-11-01: one rule everywhere, a 30-day recoverable window, then purge. Workspace delete is Owner-only with typed-name confirmation, members lose access at once, the Owner can restore for 30 days and export during the window, and a purge job hard-deletes after 30 days with an audit fact. Account delete: the account Owner, takes its workspaces, same window. Pages and comments: trash 30 days, then purge. Identity deletion anonymizes (name "Deleted user", email replaced by a non-reversible hash; content and audit keep the user id). Workspace delete and restore are built (HARDENING); the rest is not built | none now; was UC-DCT-A17, UC-DCT-L05, UC-COL-F04, UC-COL-F05, now DEFINED; UC-ACC-D05 left the release 2026-12-13 (register 15); UC-WSP-D03 and UC-WSP-D04 are now built (HARDENING) |
| 4 | Custom roles: place in the Governance decision order, reach into Private resources, relation to Deny rules; the moderator permission for comments (decided and built 2026-12-06: workspace Owner and Admin and the board or page Manager; UC-COL-C02, F07) | UC-GOV-C04, UC-GOV-C05 |
| 5 | Sign-in policy: company SSO enforcement and the verified-domain rule, required MFA owner, SCIM provisioning principal, second-factor recovery | UC-IDN-B08, UC-IDN-J04, UC-IDN-J05, UC-WSP-F10, UC-WSP-J04 |
| 6 | API token scope vocabulary and whether a token may call person-level routes | UC-IDN-L05 |
| 7 | Account suspension effect on its workspaces. Decided 2026-11-01: a suspended account is read-only end to end; automation runs and outbound webhooks are skipped and recorded with reason account.suspended, public forms and share-link writes refuse, reads stay open, nothing is deleted. Not built | none now; was UC-WSP-D06, now DEFINED |
| 8 | Share-link visitor (decided 2026-12-11): an anonymous read-only principal with no workspace membership. Links open Pages only, never Boards. Rate limit per link and per IP. Links always expire. Anonymous commenting stays out until abuse controls exist | none now; was UC-GOV-G03, UC-GOV-G05, UC-COL-H08, now DEFINED. Rotation of a share link was decided 2026-12-13 (register 15); the link password is out |
| 9 | Live co-editing (decided 2026-12-11): a separate project on Yjs (CRDT), scheduled after the Billing money path, not before | none now; was UC-DCT-K03, UC-COL-E04, now DEFINED |
| 10 | Admin console AD-1 (decided 2026-12-11), nine decisions: contents are Overview, Members and Teams, Roles, Sharing and security, API tokens, Audit log, Integrations, Billing link. Owner opens all; Admin opens all except ownership transfer, workspace deletion, token lifetime cap and billing management. Admin sees Owner-only areas read-only with an "Owner only" label, not hidden. One settings shell with a left section list. The audit log section reads the audit-log endpoint and filters denied attempts. The token area lists workspace tokens for Owner and Admin; members keep their own in the profile. Board settings internals stay on the board and are linked, not copied. Mobile web gets a read-only subset (members, audit log); full console from tablet width up | none now; was UC-GOV-H13, UC-GOV-H14, now DEFINED |
| 11 | Board access-change log (decided 2026-12-11): keep it 90 days, then delete in batches. Expiry of a resource entry (GOV-031) and the guest default expiry pre-fill are removed from scope, not built | UC-GOV-D11 now DEFINED; UC-GOV-D12 removed from scope |
| 12 | SCIM (decided 2026-12-11): deferred until the web app is complete | deferral lifted by the owner 2026-12-30: UC-ACC-H15, UC-ACC-H16 and UC-WSP-F10 are built |
| 13 | Analytics (decided 2026-12-11): (a) Analytics owns the daily product-usage rollup table, derived from outbox events; the no-growth freeze is lifted for that one table; Billing owns billable meters. (b) Cross-tenant analytics are for the platform operator only: aggregates only, no tenant content or per-user identifiers, at least 5 tenants per bucket, every query audited | UC-ANA-G02, UC-ANA-X02 now DEFINED |
| 14 | Billing operator action and ordered delivery (decided 2026-12-11): (a) void or credit an invoice is a platform-operator action with a reason and an audit row, idempotent against Stripe. (b) Ordered delivery: the producing context owns the order; the stream is the aggregate id; the sequence is the per-aggregate outbox sequence; consumers park out-of-order events | UC-BIL-L05, UC-PLT-H04 now DEFINED |
| 15 | Owner decisions 2026-12-13, seven points. (a) Field-level permission is out of scope for this release (UC-GOV-A04). (b) Permission templates are out of scope; configurable roles cover the need (UC-GOV-D14). (c) Share-link rotation only: the old link dies at once and a new one replaces it; no link password (UC-GOV-G05). (d) Dead-letter "bounded replay" is removed; requeue and discard are enough (UC-PLT-H05). (e) A Slack step on a paused or expired connection is skipped with its reason; nothing is held and resumed (UC-INT-F03, UC-INT-I03). (f) Account delete is not in this release; if it is built later, export comes before delete (UC-ACC-D05). (g) Workspace cap per plan: Free 1, Pro 5, Business 20, Enterprise unlimited; creation fails closed when Billing cannot answer (UC-WSP-A03) | none now; UC-GOV-A04, UC-GOV-D14 and UC-ACC-D05 are out of scope and not counted (see below); UC-GOV-G05 and UC-WSP-A03 are decided and built by their own lanes |
| 16 | Several Accounts per person (decided 2026-12-13, replaces decision 3 of 2026-12-06 that gave one bootstrap Account per person): a verified person creates additional Accounts and becomes their Owner, at most 10 Accounts per person, and switches between those they are a member of; the plan label is shown to Owner and Admin only, through the existing Billing read | UC-ACC-A02, A03, B02, F01, G03, B03; B02, A02, A03 built |

Out of scope (owner decision 2026-12-13): UC-GOV-A04 (field-level permission), UC-GOV-D14 (permission template) and UC-ACC-D05 (delete an Account). They have no state, are in no index and are not counted. Each context file keeps the block with the decision and lists the id under its own out-of-scope heading, as UC-GOV-D12 was handled on 2026-12-11. An id of this kind goes back into an index only by a new owner decision.

Also needs the owner: the plan tier list (artboard shows four tiers, catalog has three). Job title is closed by lead decision 2026-11-20: it stays a Workspaces fact as built (UC-WSP-F07 and UC-WSP-F08 are DONE) and owner decision 48 is superseded by the shipped model.

Architecture decisions that wait for a real consumer: integration execution principal (UC-COL-H07). Ordered delivery (UC-PLT-H04) and live co-editing (UC-DCT-K03, UC-COL-E04) were decided 2026-12-11 (register 9, 14).

## 10. Delivery rule

Lanes, pull requests, release stages and the defect policy are owned by [`docs/delivery/product-delivery-lifecycle.md`](../../delivery/product-delivery-lifecycle.md). Two catalog duties stay here:

- The pull request that implements a use case also applies that use case's "Canonical updates required" text to the owning product doc and moves the use case's state in this catalog (DEL-005).
- Defects that leak data across tenants or permissions, lose data, or lose concurrent writes are fixed before new capability in the same context (DEL-013).

## 11. Maintenance

- Change a use case's state when its evidence changes, in the same pull request.
- Do not add sprint status, assignees or percentages (`docs/workstreams/README.md` §5).
- When a capability reaches DONE for every use case, its durable rules belong in the product doc; the catalog keeps the evidence pointers only.

## 12. Version scope

Which release holds each use case, the acceptance journeys, the order of the work and the provisional windows are in [`docs/workstreams/product-roadmap.md`](../product-roadmap.md). The catalog state stays the single progress measure: a version is cut when every use case in its scope is DONE and the owner has accepted it ([`product-delivery-lifecycle.md`](../../delivery/product-delivery-lifecycle.md) DEL-014). This catalog carries no scope lists, counts of progress, percentages, assignees or dates beyond §8 (§11).
