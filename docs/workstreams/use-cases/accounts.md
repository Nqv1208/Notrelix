---
document_id: WRK-UC-ACCOUNTS
document_type: workstream-use-case-catalog
status: active
owner: identity-accounts-team
applies_to:
  - accounts
  - use-case-catalog
  - capability-acceptance
evidence:
  - docs/workstreams/use-cases/README.md
  - docs/product/accounts.md
  - docs/workstreams/teams/identity-accounts.md
  - docs/workstreams/executions/identity-accounts/identity-accounts.spec.md
  - docs/workstreams/executions/identity-accounts/identity-accounts.tests.md
  - docs/workstreams/executions/identity-accounts/identity-accounts.certification.md
  - backend/src/Notrelix.API/Endpoints/Accounts/
  - backend/src/Notrelix.Application/Features/Accounts/
  - backend/src/Notrelix.Domain/Accounts/
  - frontend/packages/features/account/
review_on:
  - account-lifecycle-change
  - account-membership-change
  - account-domain-or-identity-provider-change
  - scim-or-provisioning-change
  - region-or-data-residency-change
  - capability-state-change
---

# Use cases: Accounts

Product meaning: [accounts](../../product/accounts.md). Team: [identity-accounts](../teams/identity-accounts.md). Execution pack: spec (removed; see git history), tests (removed; see git history), certification (removed; see git history). Permission and role meaning: [governance](../../product/governance.md). Sign-in, session, MFA, profile and the personal "My account" pages are Identity use cases: see [identity.md](identity.md). This file covers the Account (organization) boundary only.

Requirement ids cited below are `IAREQ024` to `IAREQ036` (Account capability, current Account, tenant isolation) and `CORE-CERT-004`, `CORE-CERT-005` of the pack. The test plan ids are `IA-TST-ACCOUNT-*`.

# 1. Assessment

## 1.1 Capability map

Letters follow the Accounts list in the team spec (section 4).

| Letter | Capability | Use cases | DEFINED | IMPLEMENTING | INTEGRATING | HARDENING | DONE | BLOCKED |
|---|---|---|---|---|---|---|---|---|
| A | Account create | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| B | Account read | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| C | Account update | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
| D | Account lifecycle transition | 5 | 0 | 0 | 0 | 0 | 5 | 0 |
| E | Account-context resolution | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| F | Account switch / transition behavior | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
| G | Account-scoped frontend state isolation | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| H | Account-level administration integration | 20 | 0 | 0 | 0 | 0 | 20 | 0 |
|  | Total | 41 | 0 | 0 | 0 | 0 | 41 | 0 |

All 41 use cases are DONE (the index below is the source; the table above is recounted from it). H15 and H16 (SCIM) were built on 2026-12-30. Account deletion (D05) is out of scope for this release.

How "IMPLEMENTING" is used here: for lifecycle, member, invitation, SCIM, region and route use cases the Domain aggregate and its tests exist, but no Application command, query or endpoint exists. They cannot run at all.

## 1.2 The ten most important gaps

1. The only Accounts API is `PUT /api/v1/accounts/rename`. There is no way to read an Account, list my Accounts, create a Team Account, or run any lifecycle, member, invitation, domain, SSO, SCIM, region or routing action.
2. The frontend has no Account administration surface and no Account rename screen. The design canvas has no organization-admin artboard (`Final-Account` and `Final-M-Account` are the personal pages, owned by Identity).
3. Closed (2026-11-22, UC-ACC-E01): the frontend takes the Account scope from the bootstrap `accountId` (`frontend/apps/web/src/providers/account-scope-bridge.tsx`), not from `User.id`. Two features still read the bootstrap on their own (`onboarding-api.ts`, `account.service.ts`).
4. Closed (2026-11-22, UC-ACC-E01): the bootstrap's current-Account choice is deterministic and ordered (`BootstrapAccountChoice`, used by `backend/src/Notrelix.Infrastructure/CrossContext/Identity/Bootstrap/IdentityBootstrapReadAdapter.cs`).
5. No competing-write protection on Account changes: `RenameAccountCommand` carries no expected version (`ACC-020`).
6. Account slug is not unique: `idx_account_slug` is a plain index (`backend/src/Notrelix.Infrastructure/Data/Configurations/Account/AccountConfiguration.cs`), and personal Account slugs come from the display name with no collision handling.
7. Suspension and closure have no enforcement point. A suspended Account can still be renamed, and no other context reacts to the fact (`ACC-005`, `ACC-019`).
8. Owner and last-owner rules exist only as pure Domain helpers (`AccountOwnerRules`). No handler serializes concurrent owner changes, as the Workspaces context does with its owner lock.
9. No audit trail of Account administration is wired or readable (product doc section 84).
10. No cross-tenant negative test exists for Account use cases other than RLS conformance (`backend/tests/Notrelix.Integration.Tests/Rls/AppRoleConformanceTests.cs`); no real end-to-end spec covers Accounts.

## 1.3 Defects in shipped code

| Defect | Where |
|---|---|
| Missing expected version on a competing write | `backend/src/Notrelix.Application/Features/Accounts/Accounts/Commands/RenameAccount/RenameAccountCommand.cs`, `backend/src/Notrelix.API/Contracts/Accounts/Requests/RenameAccountRequest.cs` |
| Rename is allowed on a Suspended Account (only Closed is blocked) | `backend/src/Notrelix.Domain/Accounts/Accounts/Account.cs` |
| Non-unique slug; no collision handling on generation | `AccountConfiguration.cs` (above), `backend/src/Notrelix.Application/Features/Accounts/Provisioning/AccountProvisioningService.cs` |
| Non-deterministic Account choice at bootstrap | `IdentityBootstrapReadAdapter.cs` (above) |
| Dead code: lifecycle, plan code, region, member, invitation, domain, IdP, SCIM, route aggregates have no caller | `backend/src/Notrelix.Domain/Accounts/**` (only `Rename`, `Create`, `AccountMember.Create` are used) |
| `Trialing` is treated as admissible for new members, a Billing coupling the product doc calls a smell | `backend/src/Notrelix.Application/Features/Accounts/Members/AccountMembershipActions.cs` |
| Free-text statuses where a closed set is needed: IdP `Status`, `ScimDirectory.Status`, `ScimSyncRun.Status`, `AccountRegion.DataResidencyMode` and `MigrationStatus` | `backend/src/Notrelix.Domain/Accounts/IdentityProviders/`, `Scim/`, `Regions/` |
| Frontend Account id is `User.id` (temporary model still live) | `app-providers.tsx`, `account-scope.ts` |
| `AccountRoleBaseline` gives `BillingAdmin` and `SecurityAdmin` no permission at all; the roles exist but are inert | `backend/src/Notrelix.Application/Features/Governance/Authorization/WorkspaceRoleBaseline.cs` |
| No `GET` for an Account: the client cannot show the Account name it can rename | `backend/src/Notrelix.API/Endpoints/Accounts/` |

Not found as defects: rename is authorized through `ManageAccount` in the pipeline and is idempotency-partitioned by Account (`IAccountRequest`); no mock-only Account path exists because no Account screen exists.

## 1.4 Enterprise baseline

Compared products and the points taken from them:

- Slack Enterprise Grid: one Org Primary Owner who alone transfers ownership; Org Owners; Org Admins; SSO configuration is Owner-only. Sources: [Types of roles in Slack](https://slack.com/help/articles/201912948), [Understand the Primary Owner role](https://slack.com/intl/en-gb/help/articles/360038161033-Understand-the-Primary-Owner-role).
- Atlassian organization (Atlassian Guard): verify a domain by DNS TXT, HTTPS file or IdP sync, then claim matching accounts as managed accounts; review before claiming. Source: [Verify a domain to manage accounts](https://support.atlassian.com/user-management/docs/verify-a-domain-to-manage-accounts).
- GitHub Enterprise: enterprise owners see all admins and members, verify domains, and read an audit log of administrative events with a retention period. Source: [Accessing the audit log for your enterprise](https://docs.github.com/en/enterprise-server@3.13/admin/monitoring-activity-in-your-enterprise/reviewing-audit-logs-for-your-enterprise/accessing-the-audit-log-for-your-enterprise).

| Table-stakes feature | Product doc | This catalog |
|---|---|---|
| Single accountable owner and explicit ownership transfer | Mentioned (sections 25, 26) | H09 (enterprise baseline) |
| List my organizations and switch | Implied (section 88) | B02, F01 (enterprise baseline) |
| Domain proof by DNS record, one claimant per domain | Principle only (sections 31 to 34, 77) | H10 (enterprise baseline), Part 5 rule |
| Member directory with roles and status | Section 20 | H02 |
| Administrative audit log readable by owners | Principle only (section 84) | H19 (enterprise baseline) |
| Legal name for invoices and contracts | Field exists (section 7) | C02 (enterprise baseline) |
| Self-serve creation of a second team organization | Journey only (section 67) | A02 (enterprise baseline) |
| Closed organization is read-only and reopenable | Concept only (section 16) | D03, D04 |

Not matched on purpose: org-wide 2FA enforcement and session policy (Identity and Governance own them), account deletion and data export (owner decision, see Part 4).

# 2. Index

Capability letters: A Account create, B Account read, C Account update, D Account lifecycle transition, E Account-context resolution, F Account switch / transition behavior, G Account-scoped frontend state isolation, H Account-level administration integration.

Column values: BE and FE say `yes`, `partial`, `domain only` (aggregate and tests, no command or endpoint) or `no`. Design is `none` when the canvas has no artboard. Real e2e is `yes` for D01 and D02 (`operator-suspension.real.e2e.spec.ts`), `partial` for A01 and `none` for every other row.

| ID | Use case | Capability | Actors | BE | FE | Design | Real e2e | State | Gap |
|---|---|---|---|---|---|---|---|---|---|
| UC-ACC-A01 | Provision the personal Account at registration | A | New user (system action) | yes | n/a | none | partial | DONE | none |
| UC-ACC-A02 | Create an additional Team Account (enterprise baseline) | A | Verified user | yes | yes | Acc-Create | none | DONE | none; the new Account opens through the switcher (F01) |
| UC-ACC-A03 | Reject a duplicate Account identifier | A | Any creator | yes | yes | Acc-Create | none | DONE | none |
| UC-ACC-B01 | Read the current Account | B | Account member | yes | yes | none | none | DONE | none; the Account comes from the trusted context, so there is no id to guess |
| UC-ACC-B02 | List my Accounts (enterprise baseline) | B | Signed-in user | yes | yes | Acc-List | none | DONE | Bounded read of the caller's own active memberships; the plan column, the open action and the create action land with B03, F01 and A02 |
| UC-ACC-B03 | See the derived plan label | B | Account Owner, Admin | yes | yes | Acc-List | none | DONE | The plan Billing already resolves, read per Account by its Owner and Admin only; no Billing permission added, no PlanCode writer |
| UC-ACC-C01 | Rename the Account | C | Account Owner, Admin | yes | yes | none | none | DONE | General screen with version, read-only, conflict and closed states; server already proven |
| UC-ACC-C02 | Set the legal name (enterprise baseline) | C | Account Owner, Admin | yes | yes | Acc-Info | none | DONE | Legal name on the General screen with version, clear, read-only, conflict and closed states; proven on the application login |
| UC-ACC-D01 | Suspend an Account | D | Platform operator | yes | yes | none | yes | DONE | none |
| UC-ACC-D02 | Lift a suspension | D | Platform operator | yes | yes | none | yes | DONE | none |
| UC-ACC-D03 | Close an Account | D | Account Owner | yes | yes | none | none | DONE | Close: Owner-only action, name, version and step-up; closed read-only state; proven on the application login |
| UC-ACC-D04 | Reopen a closed Account | D | Account Owner | yes | yes | none | none | DONE | Reopen: Owner-only, inside the window, audit with actor and reason; narrow policy exception proven |
| UC-ACC-D06 | Other contexts react to suspension and closure | D | System | yes | yes | none | none | DONE | Refuse-at-write, proven for suspension and closure; event consumers and session limits dropped by the lead |
| UC-ACC-E01 | Resolve the current Account for a request | E | Any signed-in actor | yes | yes | none | none | DONE | none |
| UC-ACC-E02 | Deny access to another Account identically | E | Any actor | yes | no | none | none | DONE | none; the Account is the signed-in person's own, so no route carries an Account id (decision 3 of Part 4) |
| UC-ACC-E03 | Carry Account context in background work | E | Worker | yes | n/a | none | none | DONE | Account-bound sweep and fail-closed empty id proven; consumer filter already proven |
| UC-ACC-F01 | Switch the active Account | F | Multi-Account user | yes | yes | Acc-Switcher | none | DONE | The client names the Account in `X-Account-Id`; the server authorizes by active membership; the switcher is in the system rail settings menu and the Open button of Acc-List |
| UC-ACC-F02 | Reset Account scope when the principal changes | F | Signed-in user | n/a | yes | none | none | DONE | none |
| UC-ACC-G01 | Account id in every account-scoped query key | G | Frontend | n/a | yes | none | none | DONE | none |
| UC-ACC-G02 | A late response from the old Account is discarded | G | Frontend | n/a | yes | none | none | DONE | none |
| UC-ACC-G03 | Realtime and local state reset on Account change | G | Frontend | n/a | yes | none | none | DONE | Written reset list per store and channel, in the Evidence line |
| UC-ACC-H01 | Open Account administration with a scope indicator | H | Owner, Admin, SecurityAdmin | yes | yes | none | none | DONE | none; sections ship one by one and link from the frame as their pages land (Overview, Roles, Audit, Security today) |
| UC-ACC-H02 | List Account members | H | Owner, Admin | yes | yes | none | none | DONE | Paged at 50 with a cursor and the total, search by name or email, role and status filters; the screen has the three controls and "Load more". |
| UC-ACC-H03 | Invite a person at Account scope | H | Owner, Admin | yes | yes | none | none | DONE | Invite with role and expiry, one-time link; email delivery is a follow-up |
| UC-ACC-H04 | Accept an Account invitation | H | Invited person | yes | yes | none | none | DONE | Accept by token through one bounded function; generic refusal, one winner, no policy widened |
| UC-ACC-H05 | Join the Account through a Workspace invitation | H | Invited person | yes | partial | none | none | DONE | none; the Account member list that shows the result is built with the member use cases (H02 stays DEFINED, decision 5 of Part 4) |
| UC-ACC-H06 | Revoke or expire an invitation | H | Owner, Admin, system | yes | yes | none | none | DONE | Revoke and expiry sweep proven; revoked token is the generic answer |
| UC-ACC-H07 | Change a member's Account role | H | Owner, Admin | yes | yes | none | none | DONE | Role change with owner lock and Admin limits; parallel demotion leaves an Owner |
| UC-ACC-H08 | Suspend, reactivate or remove a member | H | Owner, Admin | yes | yes | none | none | DONE | Suspend, reactivate, remove with lock and grant end; access lost at the next check |
| UC-ACC-H09 | Transfer Account ownership (enterprise baseline) | H | Account Owner | yes | yes | none | none | DONE | Promote first, optional step-down, step-up and version; the Account holds an Owner at every moment; emails to both people are a follow-up with the invitation email |
| UC-ACC-H10 | Add and verify an organization domain (enterprise baseline) | H | Owner, SecurityAdmin | yes | yes | none | none | DONE | built 2026-11-21, see the Evidence line (no Reject command, no retry job, no entitlement) |
| UC-ACC-H11 | Publish the primary verified domain to consumers | H | Workspaces (consumer) | yes | n/a | none | none | DONE | none |
| UC-ACC-H12 | Turn domain auto-join on or off | H | Owner, SecurityAdmin | yes | yes | none | none | DONE | Switch plus sign-in hook; never blocks sign-in, Member only, proven on the application login |
| UC-ACC-H13 | Configure the Account identity provider | H | Owner, SecurityAdmin | yes | yes | none | none | DONE | OIDC only this release (decision 2 of Part 4); SAML, a separate enable step and plan entitlement (H20) are out of this use case |
| UC-ACC-H14 | Route sign-in to the Account IdP by domain | H | Identity (consumer) | yes | yes | none | none | DONE | built 2026-11-21, see the Evidence line |
| UC-ACC-H15 | Configure a SCIM directory and its token | H | Owner, SecurityAdmin | yes | yes | none | none | DONE | built 2026-12-30, see the Evidence line |
| UC-ACC-H16 | Run a SCIM sync and deprovision people | H | System | yes | yes | none | none | DONE | built 2026-12-30, see the Evidence line |
| UC-ACC-H17 | Set the default data region | H | Owner, Admin | yes | yes | none | none | DONE | Region from the supported list with version and audit; Workspace read waits for a Workspace region field |
| UC-ACC-H18 | Manage Account-to-Workspace routes | H | Owner, Admin | yes | yes | none | none | DONE | Routes with ownership check, one default and unique slug; slug of a deleted route stays reserved |
| UC-ACC-H19 | Read the Account administration audit trail (enterprise baseline) | H | Owner, SecurityAdmin | yes | no | none | none | DONE | none; workspace-level changes are not in this log (stated limit); readers are Owner and Admin (`ManageAccount`) |
| UC-ACC-H20 | Show "not entitled" apart from "not authorized" | H | Any admin | yes | yes | none | none | DONE | none |

Endpoints of this context: `PUT /api/v1/accounts/rename` (C01). Endpoints with no use case: none. Account-scoped endpoints owned by Workspaces (`/api/v1/accounts/{accountId}/workspaces`, `/slug-check`, `/resolve`) are cited as evidence in E01 and are catalogued in `workspaces.md`.

# 3. Use cases

Shared evidence for the whole file: BE tests `backend/tests/Notrelix.Domain.Tests/Accounts/**`, `backend/tests/Notrelix.Application.Tests/Features/Accounts/**`, `backend/tests/Notrelix.Integration.Tests/Accounts/RenameAccountPipelineAuthorizationTests.cs`, `backend/tests/Notrelix.Integration.Tests/Rls/AppRoleConformanceTests.cs`. Design: the canvas holds no organization-admin artboard; `Final-Account` and `Final-M-Account` are personal pages (Identity). Real e2e: none.

Unless a block says otherwise, every Account admin write follows the Part 5 rules: Account scope from the trusted context (never the body), server-side authorization, an `expectedVersion` on the Account row, a stale write changes nothing, a semantic no-op bumps no version and emits nothing, and an audit record on success. Every use case in group H is gated by the Account lifecycle rule R-ACC-LIFE (writes refused when the Account is Suspended or Closed, except reopen and lift).

## A. Account create

### UC-ACC-A01 Provision the personal Account at registration
- Capability: A Account create
- Actors and permission: new user; no permission (system action inside the registration request).
- Preconditions: registration input is valid (Identity rules, see [identity.md](identity.md)).
- Input: user id, display name, time. No Account input from the client.
- Output: one Account (type Personal, status Active, slug from display name) and one AccountMember with role Owner; the grant projection for the Owner is written in the same transaction as the User.
- Main flow: 1. Identity registration creates the User. 2. It calls the Accounts public action `IAccountProvisioningActions`. 3. Accounts creates the Account and Owner member and syncs the access grant. 4. The request transaction commits all of it.
- No-op / rejection / concurrency / retry: any failure rolls the whole registration back (no User without an Account). A retry with the same idempotency key has no second effect. A slug that already exists must not fail registration: generate a unique slug (see A03).
- UI states: none in Accounts; registration screens belong to Identity.
- Rules: [accounts](../../product/accounts.md) sections 67, ACC-001, ACC-007; IAREQ024, IAREQ025, IAREQ027; CORE-CERT-004; boundary exception BOUND-TX-004.
- Acceptance: Given a valid registration, When it commits, Then exactly one Personal Account and one Owner member exist for that user. Given the Accounts step throws, When the request ends, Then no User row exists. Given two users with the same display name, When both register, Then both succeed with different slugs.
- Evidence: BE `AccountProvisioningService`, `IAccountProvisioningActions` · FE registration flow (Identity) · Design none · Tests `AccountProvisioningServiceTests`, `RegisterTests`, `AccountTests` · Real e2e `email-confirmation.real.e2e.spec.ts` (registers; asserts no Account fact)
- State: DONE — Built: the personal slug is the name's slug plus a random 60-bit tail, so two people with the same display name never collide, and `idx_account_slug` is now unique (the migration first renames later duplicates by their own id) as the guarantee behind it; a display name up to 200 characters no longer fails registration (the Account name is cut to 160); one shared rule `PersonalAccountName.For` serves registration, OAuth sign-up and invited registration. Tests: `AccountProvisioningServiceTests` (slug shape, same-name pair, non-Latin name, longest name), `PersonalAccountProvisioningTests` (eight concurrent same-name registrations all commit with distinct slugs and Owners; a retried registration adds no second Account; the index rejects a duplicate slug naming `idx_account_slug`; the longest display name registers), `AccountSlugMigrationTests` (duplicates renamed except the oldest, then the index is unique), `RegistrationProvisioningTransactionEvidenceTests` (rollback leaves no User). No real e2e: the definition of done since 2026-11-19 has none, so the real spec `email-confirmation.real.e2e.spec.ts` still asserts no Account. Not built: a retry loop on the slug (uniqueness is built in, so none is needed), a plain slug without a tail (another Account's slug cannot be read under the registration scope).

### UC-ACC-A02 Create an additional Team Account (enterprise baseline)
- Capability: A Account create
- Actors and permission: any signed-in user with a confirmed email; no Account permission exists yet, so the check is "authenticated and verified email" (Part 5, R-ACC-CREATE).
- Preconditions: user is signed in; email confirmed; the user has fewer than the allowed number of owned Accounts (Part 5).
- Input: name (1 to 160 characters), slug (optional, 3 to 63 characters; otherwise generated), legal name (optional, up to 200).
- Output: Account type Team, status Active; creator becomes the only Owner member; no Workspace and no Billing object is created (optional follow-up through their own contracts).
- Main flow: 1. User opens "Create organization". 2. Enters the name. 3. Server creates Account and Owner member in one transaction. 4. Client receives the Account id and may switch to it (F01).
- No-op / rejection / concurrency / retry: invalid name returns a validation error; duplicate slug returns a slug conflict (A03); unconfirmed email returns permission denied. A retry with the same idempotency key returns the first Account and creates no second one.
- UI states: loading, validation error, slug conflict, permission denied (unconfirmed email), pending, offline.
- Rules: accounts section 67, ACC-001, ACC-002; IAREQ025, IAREQ027.
- Acceptance: Given a verified user, When they create "Acme", Then the Account and an Owner member exist and the user can read it (B01). Given the same idempotency key twice, When sent, Then one Account exists.
- Evidence: BE `POST /api/v1/accounts` `CreateAccountEndpoint`, `CreateAccountCommand` (global, idempotent, verified email), `ops.create_account` (`049_account_create.sql`: one bounded function writing the Account, its Owner member and the Account grant; limit 10 owned Accounts, confirmed email, unique slug) · FE `createUseCreateAccount`, `AccountCreateDialog` on the "Your accounts" page (name, address that follows the name, owner banner; address, name, limit, unconfirmed-email and failure shown in place) · Design `Acc-Create` · Tests `AccountCreateTests` (handler), `AccountCreateAppRoleTests` (application role over HTTP), `account-accounts-surface.component.test.tsx`, `my-accounts.unit.test.ts`, mock `create an account` cases · Real e2e none
- State: DONE — a person with a confirmed email creates "Acme" and is its only Owner, can read it and list it; a retry under one Idempotency-Key returns the first Account: `AccountCreateAppRoleTests.AVerifiedPerson_CreatesATeamAccount_AndIsItsOnlyOwner_WhoCanReadAndListIt`, `ARetryUnderOneIdempotencyKey_ReturnsTheFirstAccount_AndAddsNoSecondOne`, `ThePersonOwningTenAccounts_CannotCreateAnEleventh` (409 `accounts.account.limit-reached`, per person), `AnUnconfirmedEmail_IsRefused_AndLeavesNoAccount` (403), `InvalidInput_IsRefusedWithoutARow_AndNoSignInIsRefused`. The new Account is not made current: opening it is the switcher (F01).

### UC-ACC-A03 Reject a duplicate Account identifier
- Capability: A Account create
- Actors and permission: creator of an Account (A01, A02).
- Preconditions: a slug is requested or generated.
- Input: slug.
- Output: unique slug stored; or a conflict error that names the slug as the conflicting field (not the display name or legal name).
- Main flow: 1. Normalize slug. 2. Check uniqueness inside the transaction. 3. Store, or return conflict. For generated slugs, append a short suffix until unique.
- No-op / rejection / concurrency / retry: two simultaneous creates of the same slug: one wins by the unique index, the other gets the conflict. Display name and legal name may repeat.
- UI states: validation error (slug field), pending.
- Rules: accounts section 74; R-ACC-SLUG (Part 5).
- Acceptance: Given slug "acme" exists, When another Account asks for "acme", Then it fails with a slug conflict and no row is added. Given a concurrent pair, When both commit, Then exactly one row exists.
- Evidence: BE `AccountConfiguration` (unique `idx_account_slug`), `ops.create_account` (`ON CONFLICT (slug) DO NOTHING`), `CreateAccountCommandHandler` (409 `accounts.account.slug-taken`; a generated slug is retried with a short tail) · FE `AccountCreateDialog` (taken address shown under the address field alone) · Design `Acc-Create` (slug-taken variant) · Tests `AccountCreateAppRoleTests`, `AccountCreateTests`, `account-accounts-surface.component.test.tsx` · Real e2e none
- State: DONE — a slug that exists is refused with a conflict that names the slug field only and adds no row, and two creates of one slug at once leave exactly one: `AccountCreateAppRoleTests.ASlugAlreadyTaken_IsAConflictOnTheSlugAlone_AndAddsNoRow`, `TwoCreatesOfOneSlugAtOnce_LeaveExactlyOneAccount`, `ASlugLeftOut_IsMadeFromTheName_AndATakenOneGetsATail`; the display name and legal name may repeat.

## B. Account read

### UC-ACC-B01 Read the current Account
- Capability: B Account read
- Actors and permission: any active Account member; `ViewWorkspace`-level baseline for members (Account role baseline).
- Preconditions: current Account resolved (E01).
- Input: none (Account from context).
- Output: id, name, slug, legal name, type, status, default region code, my role, version.
- Main flow: 1. Client calls `GET /api/v1/accounts/current`. 2. Server resolves and authorizes. 3. Returns the Account.
- No-op / rejection / concurrency / retry: non-member and unknown Account both get the identical NotFound. Reads are safe to retry.
- UI states: loading, success, permission denied (not found), error. The client must never invent a name from the user's name.
- Rules: IAREQ025, IAREQ031, IAREQ033; ACC-002; accounts section 7.
- Acceptance: Given a member, When they read, Then they see their Account and role. Given a user of Account B, When they ask for Account A's id, Then the response equals the response for a random id.
- Evidence: BE `GET /api/v1/accounts/current` `GetCurrentAccountEndpoint`, `GetCurrentAccountQuery` (id, name, slug, legal name, type, status, default region, my role, version, active people; workspaces come from `Workspaces.Workspaces.GetAccountWorkspaces`) · FE `createUseCurrentAccount` (`frontend/packages/features/account/src/web/query/hooks/use-current-account.ts`), overview header · Design `Acc-Admin-Overview` header · Tests `RenameAccountPipelineAuthorizationTests`, `NonMemberDisclosureTests` (reads of another Account), `use-current-account.component.test.tsx` · Real e2e none
- State: DONE — the Account is read through `GET /api/v1/accounts/current` and shown in the overview header; the client never invents a name (the hook is null until the server answers). Proof: `RenameAccountPipelineAuthorizationTests.GetCurrentAccount_AnyMemberReadsTheAccount_...` (Owner and Member read it through the real pipeline), `NonMemberDisclosureTests.ReadingTheAccount_OfAnotherAccount_GetsTheIdenticalRefusal_ForExistingAndMadeUpIds` (status and body of another Account equal those of a made-up one, on the application role), `use-current-account.component.test.tsx` (null while loading, the sent role and count, an unknown role reads as none, a refusal stays null).

### UC-ACC-B02 List my Accounts (enterprise baseline)
- Capability: B Account read
- Actors and permission: signed-in user, own memberships only.
- Preconditions: signed in.
- Input: none.
- Output: list of Accounts where the user has an Active membership: id, name, type, status, my role.
- Main flow: 1. Client calls `GET /api/v1/accounts`. 2. Server lists active memberships. 3. Client feeds the switcher (F01).
- No-op / rejection / concurrency / retry: Suspended memberships are listed as unavailable, Removed ones are not listed. Bounded read: at most 100 rows, with a cursor.
- UI states: loading, empty (cannot happen after A01), success, error.
- Rules: ACC-007, ACC-008; IAREQ028, IAREQ036.
- Acceptance: Given a user in two Accounts, When they list, Then both appear with their roles and no other Account appears.
- Evidence: BE `GET /api/v1/accounts` `ListMyAccountsEndpoint`, `ListMyAccountsQuery` (global request: own active memberships, Account name order, 50 a page up to 100, offset cursor; an Account that is suspended or closed carries its status) · FE `createUseMyAccounts` (`frontend/packages/features/account/src/web/query/hooks/use-my-accounts.ts`), `AccountAccountsSurface` on the "Your accounts" tab of the account settings (`/workspaces/$workspaceId/account/accounts`) with loading, empty, error and "Load more" · Design `Acc-List` (table of Account, role; the plan, open and create parts of the board belong to B03, F01 and A02) · Tests `AccountListAppRoleTests` (application role over HTTP), `account-accounts-surface.component.test.tsx`, `my-accounts.unit.test.ts`, mock `my accounts` cases · Real e2e none
- State: DONE — a person lists exactly the Accounts they hold an active membership in, with their own role, in name order: `AccountListAppRoleTests.APersonListsOnlyTheirOwnActiveMemberships_WithTheirRole_InNameOrder` (two owned Accounts and one joined as Member, no other Account), `AnotherTenantsAccountsAndARemovedMembership_NeverAppear` (another tenant's Accounts and a Removed membership are absent, on the application role), `ASuspendedAccount_IsListedWithItsStatus_SoTheClientShowsItUnavailable`, `TheListIsBoundedAndPagedByACursor` (limit above 100 is refused), `WithoutASignIn_TheListIsRefused`. A suspended membership is not listed: the database shows a person no Account row of a suspended grant (stricter answer, lane decision 2026-12-13).

### UC-ACC-B03 See the derived plan label
- Capability: B Account read
- Actors and permission: Account Owner and Admin (owner decision row 16 of the README; `ManageAccount`, no new Billing permission). Other members see nothing.
- Preconditions: Billing context exposes a plan fact for the Account.
- Input: none.
- Output: plan name shown read-only, read from Billing; never from `Account.PlanCode`.
- Main flow: 1. The Accounts list asks Billing for the plan label of each Account the person owns or administers. 2. Shows it in the Plan column of that Account's row.
- No-op / rejection / concurrency / retry: if Billing has no fact, show nothing. Accounts exposes no command that writes `PlanCode`.
- UI states: loading, success, empty.
- Rules: ACC-004, ACC-016; accounts sections 51, 52, 94, 99; Part 5 R-ACC-PLAN.
- Acceptance: Given Billing changes the plan, When the screen reloads, Then it shows the new label and the Account row is unchanged.
- Evidence: BE `GET /api/v1/accounts/{accountId}/billing/plan-label` (`GetAccountPlanLabelEndpoint`, `GetAccountPlanLabelQuery`: account request, `ManageAccount`, answers `BillingPlanResolver.ResolveAsync`, the same resolution as the workspace plan page; only code, name and tier are carried; `Account.UpdatePlanCode` still has no caller) · FE `createUseAccountPlanLabels` (asks only for Accounts where the person is Owner or Admin), the plan column of `AccountAccountsSurface` (Acc-List, "Gói") · Design `Acc-List` · Tests `AccountPlanLabelAppRoleTests` (application role over HTTP), `account-service-active-account.unit.test.ts` (`getPlanLabel`), `use-account-plan-labels.component.test.tsx`, `account-accounts-surface.component.test.tsx`, mock `the plan label of an Account` · Real e2e none
- State: DONE — the label is the Billing plan and nothing else: `AccountPlanLabelAppRoleTests.AnOwnerAndAnAdmin_ReadTheDefaultPlanName_OfAnAccountWithoutASubscription` (an Account Admin, who holds no ViewBilling, reads it), `TheLabelFollowsABillingPlanChange_AndTheAccountRowIsUnchanged` (a Pro subscription written by Billing changes the label from Free to Pro and the Account name and version read the same), `AMemberAPersonOfAnotherTenantAndAnUnknownAccount_AreRefused_WithNothingToShow` (a plain Member, a person of another tenant and an unknown id are refused, an existing and an unknown Account with the same status), `TheLabelCarriesNoPriceLimitOrSubscriptionState`. The client never asks for an Account where the person is not Owner or Admin, a refusal or failure leaves the cell empty, and a person who is only a Member everywhere gets no plan column (`use-account-plan-labels.component.test.tsx`, `account-accounts-surface.component.test.tsx`).

## C. Account update

### UC-ACC-C01 Rename the Account
- Capability: C Account update
- Actors and permission: Account Owner and Admin; `ManageAccount`. Workspace roles do not apply.
- Preconditions: Account is not Closed (and, by Part 5, not Suspended); Account resolved from context.
- Input: `name` (required, trimmed, 1 to 160 characters); `expectedVersion` (to add).
- Output: name changed, version +1, `AccountRenamed` fact, audit record. Slug does not change.
- Main flow: 1. Admin opens Account settings and edits the name. 2. `PUT /api/v1/accounts/rename`. 3. Pipeline authorizes `ManageAccount`. 4. Domain renames, pipeline commits. 5. 204 returned; screen shows the new name.
- No-op / rejection / concurrency / retry: same name after trim is a no-op: 204, no version, no event. Member role gets Forbidden with the Account left unchanged. Closed Account: business-rule error `Accounts_Account_CannotRenameClosed`. Stale `expectedVersion`: 412, nothing changes (built, as the other expected-version writes). Same idempotency key: one effect.
- UI states: loading, validation error, permission denied, read-only (Member), conflict, pending, offline, success.
- Rules: accounts sections 55, 56, 81, 82, ACC-017, ACC-020; IAREQ024.
- Acceptance: Given an Admin, When they rename, Then the name changes and one event is raised. Given a Member, When they rename, Then Forbidden and the name is unchanged. Given the same name, When sent, Then no version bump. Given a stale version, When sent, Then 409 and no change. Given a user of Account B, When they rename Account A, Then NotFound, never a write.
- Evidence: BE `PUT /api/v1/accounts/rename` `RenameAccountEndpoint`, `RenameAccountCommand` (+`IExpectedVersionRequest`, target map `accounts.account`), `RenameAccountCommandHandler`, `ExpectedVersionTargetMap` · FE General section `/workspaces/$workspaceId/admin/general` (name field, expected version, read-only Member, conflict reload, closed banner) · Design Acc-Info (sections and states built; pixel fidelity not measured) · Tests `RenameAccountCommandHandlerTests`, `RenameAccountPipelineAuthorizationTests`, `RenameAccountEvidenceTests`, `ExpectedVersionArchitectureTests`, `AccountTests`, web `account-general.interaction.component.test.tsx` · Mock e2e `frontend/e2e/mock/account-administration.mock.e2e.spec.ts`
- State: DONE — the General screen renames the Account with the version it read: success, validation (1 to 160), read-only for a Member (no write control enabled), stale version (412) with a reload, and the Suspended or Closed read-only banner. The server rules (same name no-op, Member Forbidden, Closed refused, another Account NotFound) were already proven.

### UC-ACC-C02 Set the legal name (enterprise baseline)
- Capability: C Account update
- Actors and permission: Account Owner and Admin; `ManageAccount`.
- Preconditions: Account Active.
- Input: legal name (optional, up to 200 characters, empty clears it); `expectedVersion`.
- Output: legal name changed, version +1, `AccountLegalNameChanged` fact (new), audit record.
- Main flow: 1. Admin edits "Legal name" in Account settings. 2. `PUT /api/v1/accounts/legal-name`. 3. Saved.
- No-op / rejection / concurrency / retry: same value is a no-op. Stale version gives 409. Legal name carries no security or commercial meaning (ACC section 7).
- UI states: validation error, permission denied, read-only, conflict, pending, success.
- Rules: accounts section 7; ACC-017, ACC-020.
- Acceptance: Given an Admin, When they set "Acme Inc.", Then B01 returns it. Given the same value, When sent, Then no version bump.
- Evidence: BE `PUT /api/v1/accounts/legal-name` (`SetAccountLegalNameCommand`: `ManageAccount`, `expectedVersion` on `accounts.account`, no-op on the same value, a blank value clears it, 200-character limit; `Account.SetLegalName` raises `AccountLegalNameChanged`; audit kind `AccountLegalNameChanged`) · FE General section: the Legal name field with its hint, the read-only identifier (slug) and Cancel, as drawn on Acc-Info; Save sends the name first and the legal name with the next version when both changed · Design Acc-Info (field and hint as drawn; pixel fidelity not measured) · Tests Domain `AccountTests` (3), Application `SetAccountLegalNameCommandHandlerTests` (5), Integration `AccountLegalNameAppRoleTests` (2, application login: Owner and Admin write, Member and another Account's Owner refused, stale 412, over 200 characters 400, closed refused, same value no version, one audit line per change), web `account-general.interaction.component.test.tsx`, service unit test · Real e2e none
- State: DONE — an Owner or Admin sets or clears the legal name from the General screen with the version they read; the identifier shows read-only. Not built: the legal name is not yet read by Billing for invoices (Billing owns that read).

## D. Account lifecycle transition

### UC-ACC-D01 Suspend an Account
- Capability: D Account lifecycle transition
- Actors and permission: the platform operator (owner decision 2026-10-31): a separate operator account with its own sign-in scheme and database login, never a tenant user (`backend/docs/architecture/security-tenancy-authorization.md` section 12.4).
- Preconditions: Account exists and is not Deleted.
- Input: Account id, reason (required, up to 500 characters), `expectedVersion`.
- Output: status Suspended, version +1, `AccountSuspended` fact with the previous status and reason, audit record. No content is deleted.
- Main flow: 1. Operator selects the Account and sees the impact preview (active members and Workspaces: the two counts of owner decision 2026-10-31, product section 14). 2. Confirms with the reason. 3. Accounts sets Suspended. 4. Other contexts react (D06).
- No-op / rejection / concurrency / retry: already Suspended is a no-op. Stale version gives 409.
- UI states: destructive confirmation (impact preview), conflict, pending; members of the Account see a suspended banner and read-only state.
- Rules: accounts sections 14, 15, 72, ACC-005, ACC-019; IAREQ026, IAREQ030.
- Acceptance: Given an Active Account, When an operator suspends it, Then status is Suspended, one event is raised and no data is deleted.
- Evidence: BE `POST /operator/v1/accounts/{accountId}/suspend` (`Operator.Account.Suspend`, `OperatorAccountService`), the `AccountSuspended` access fact and the write refusal in `AccessPolicyEngine` · FE `frontend/apps/operator` (tenant detail, impact preview with two counts, reason dialog) · Design none (the canvas has no operator artboard) · Tests Domain `AccountOperatorLifecycleTests` (+`OperatorAccountTests`, `PlanRevisionTests`: 20 in all), Application `OperatorAccountServiceTests` (10: success, each rejection, no-op without audit, stale version), Integration `OperatorConsoleIntegrationTests` (29 on a real Postgres with the operator login: suspend blocks a workspace-scoped and a resource-scoped tenant write and keeps reads, audit row with actor, reason, before, after and time), Architecture `AccountSuspensionWriteGateArchitectureTests` (every tenant-scoped write loads the facts) · Real e2e `frontend/e2e/real/operator-suspension.real.e2e.spec.ts` (3 real specs passed 2026-11-01)
- State: DONE — A suspended or closed Account is read-only wherever a write can start, and reads stay open. Authenticated writes are refused with `account.suspended` by the access policy (`AccountSuspensionWriteGateArchitectureTests`: every tenant-scoped write loads the fact; `AccountSuspensionAppRoleTests` on the application login: every write refused, reads open, lifting restores writes, nothing deleted). Automation runs (`AutomationAccountSuspensionTests`), outbound webhooks (`WebhookAccountSuspensionIntegrationTests`), public forms (`PublicFormAppRoleTests`), joining by invitation (`AccountMembershipFactsProviderTests`) and board imports queued before the suspension (`AccountSuspensionAppRoleTests.AnImportQueuedBeforeTheSuspension_IsRefusedAndCreatesNothing_ThenRunsOnceLifted`, shown to the person as "This account is suspended" in the import dialog) all stop or skip with the reason. The tenant UI shows the suspended banner and the read-only state (`AccountReadOnlyBanner`, `AccountSuspensionBridge`). Every other anonymous, system or token-scoped write is reviewed by name for suspension in `NonAuthenticatedWriteSuspensionReviewTests`, so a new one cannot slip past. Decisions: sessions are not cut (reads stay open, product section 14); retention purges of data the tenant already deleted carry on (suspension does not extend retention); the impact preview shows the two counts the owner decision names; the call media and calendar webhooks only reconcile their own bookkeeping and stay allowed. No real e2e (not part of the definition of done since 2026-11-19); the console has no design artboard, so its screens use design-system components. The outbox fact with consumers described in D06 is not built; the reactions read the fact at write time instead.

### UC-ACC-D02 Lift a suspension
- Capability: D Account lifecycle transition
- Actors and permission: the platform operator (same principal as D01).
- Preconditions: Account is Suspended.
- Input: Account id, `expectedVersion`.
- Output: status Active, version +1, `AccountActivated` fact, audit record.
- Main flow: 1. Operator opens the Account. 2. Lifts the suspension. 3. Other contexts resume (D06).
- No-op / rejection / concurrency / retry: already Active is a no-op. Closed Accounts are reopened only through D04.
- UI states: confirmation, conflict, pending.
- Rules: accounts sections 13, 14, 19; ACC-005.
- Acceptance: Given a Suspended Account, When lifted, Then status is Active and members can write again.
- Evidence: BE `POST /operator/v1/accounts/{accountId}/lift-suspension` (`Operator.Account.LiftSuspension`) · FE `frontend/apps/operator` tenant detail · Design none · Tests as D01 (a Closed Account can be neither suspended nor reactivated: `AccountOperatorLifecycleTests`; lifting an Active one is a no-op) · Real e2e `frontend/e2e/real/operator-suspension.real.e2e.spec.ts`
- State: DONE — same proof as D01; `AccountSuspensionAppRoleTests.LiftingTheSuspension_RestoresWrites_AndNothingWasDeleted` shows members write again and nothing was deleted. An import refused during the suspension is not resumed by itself: the person starts it again.

### UC-ACC-D03 Close an Account
- Capability: D Account lifecycle transition
- Actors and permission: Account Owner only; action `ManageAccountLifecycle` (new, Owner only); requires recent step-up authentication (owner decision 48, A4 pattern).
- Preconditions: Account Active. A Suspended Account is read-only for everyone including its Owner (D01, lead decision 2026-12-06), so closing waits for the lift.
- Input: confirmation text (the Account name), `expectedVersion`.
- Output: status Closed, version +1, `AccountArchived` fact, audit record. Data is retained. The Account and its Workspaces become read-only; no content is deleted.
- Main flow: 1. Owner opens Danger zone. 2. Sees the impact preview (members, Workspaces, integrations, billing). 3. Types the Account name and re-authenticates. 4. Server closes; other contexts react (D06).
- No-op / rejection / concurrency / retry: already Closed is a no-op. Missing step-up gives a step-up-required error. Stale version gives 409. Last-owner rules do not block closing.
- UI states: destructive confirmation, validation error, permission denied, conflict, pending, read-only banner afterwards.
- Rules: accounts sections 16, 72, 73, ACC-005, ACC-006, ACC-019; IAREQ026, IAREQ030; R-ACC-LIFE (Part 5).
- Acceptance: Given an Owner who re-authenticated, When they close the Account, Then status is Closed and writes in the Account fail. Given an Admin, When they try, Then Forbidden.
- Evidence: BE `POST /api/v1/accounts/lifecycle/close` (`CloseAccountCommand`: `ManageAccountLifecycle` Owner only, `IExpectedVersionRequest`, confirmation name, single-use step-up proof of purpose `ManageAccountLifecycle`, `Account.Archive`, audit `AccountClosed`), `GET /lifecycle` impact preview (`GetAccountCloseImpactQuery`), the closed-account write refusal in `AccessPolicyEngine` · FE Danger zone section (impact preview, type-the-name plus step-up dialog, closed banner) · Design Acc-Close (built; fidelity not measured) · Tests Application `AccountLifecycleAccessTests` (Admin, Member, BillingAdmin, SecurityAdmin refused; every other write on a Closed Account refused), `AccountLifecycleAdminTests` (name mismatch and missing or bad proof close nothing and spend no proof, already Closed is a no-op, audit line), Domain `AccountTests`, Integration `AccountAdministrationAppRoleTests` (application login on a real Postgres) `Closing_NeedsTheOwnerTheNameAndAStepUp_ThenEveryWriteIsRefused_UntilTheOwnerReopens`, Architecture `ExpectedVersionArchitectureTests`, web `account-danger-zone.interaction.component.test.tsx` · Mock e2e `frontend/e2e/mock/account-administration.mock.e2e.spec.ts`
- State: DONE — closing needs the Owner (Admin, Member, BillingAdmin and SecurityAdmin are Forbidden), the typed Account name, the Account version and a fresh step-up proof; the Account becomes Closed, read-only for everyone (writes answer `account.suspended`, reads stay open), nothing is deleted. New action `ManageAccountLifecycle` (Owner only, lead decision 2026-12-06); the step-up proof is the new purpose `ManageAccountLifecycle`.

### UC-ACC-D04 Reopen a closed Account
- Capability: D Account lifecycle transition
- Actors and permission: Account Owner; `ManageAccountLifecycle`; step-up.
- Preconditions: Account is Closed and not Deleted. Reads stay possible for Owners while closed so they can reach this action.
- Input: `expectedVersion`.
- Output: status Active, version +1, `AccountActivated` fact, audit record. Workspaces and members resume as they were; provisioning and integrations stay paused until an admin re-enables them.
- Main flow: 1. Owner signs in; sees "This organization is closed". 2. Chooses Reopen and re-authenticates. 3. Server reopens; other contexts resume (D06).
- No-op / rejection / concurrency / retry: already Active is a no-op. Stale version gives 409.
- UI states: closed banner, confirmation, conflict, pending.
- Rules: accounts section 19; R-ACC-LIFE.
- Acceptance: Given a Closed Account, When its Owner reopens it, Then members can write again.
- Evidence: BE `POST /api/v1/accounts/lifecycle/reopen` (`ReopenAccountCommand`, `IAccountReopenRequest`, `Account.Reopen`, step-up, audit `AccountReopened` with actor and reason), the narrow exception in `AccessPolicyEngine` (only the reopen request, only for the Owner, only while `AccountReopenable`: Closed and inside the 30-day window, read by the facts query) · FE Closed banner with Reopen (Owner) · Design Acc-Close Var Closed and Reopen (built; fidelity not measured) · Tests Application `AccountLifecycleAccessTests` (Admin refused, a non-reopen write refused, reopen after the window refused, an operator-suspended Account not reopened), `AccountLifecycleAdminTests` (window re-checked in the handler, audit carries actor and reason, no-op when Active), Domain `AccountTests` (Reopen), Integration `AccountAdministrationAppRoleTests` (application login on a real Postgres) `Closing_...UntilTheOwnerReopens` and `ReopeningAfterTheWindow_IsRefused_AndTheAccountStaysClosed`, web `account-danger-zone.interaction.component.test.tsx` · Mock e2e `frontend/e2e/mock/account-administration.mock.e2e.spec.ts`
- State: DONE — an Owner reopens a Closed Account inside 30 days of the closure (step-up, version, optional reason); members write again at once. Admin is Forbidden; after the window the reopen is refused and the Account stays Closed; every other write on a Closed Account stays refused. The closure time is the Account row's last change while Closed (a Closed Account takes no other write), the same clock the purge rules use.

### UC-ACC-D05 Delete and restore an Account (out of scope)
- Capability: D Account lifecycle transition
- Actors and permission: not decided.
- Preconditions: not decided.
- Input: not decided.
- Output: not decided.
- Main flow: not defined.
- No-op / rejection / concurrency / retry: the Domain has `Delete` and `Restore` (soft delete). Product doc sections 17, 18, 19 say soft delete does not define Account deletion.
- UI states: none; no control is shown.
- Rules: accounts ACC-006; sections 17, 83; owner decision 48 (A8).
- Acceptance: Given the current release, When an Owner looks for "Delete organization", Then no control exists and no endpoint exists.
- Evidence: BE `Account.Delete`, `Account.Restore` (no caller) · FE none · Design none · Tests `AccountTests` · Real e2e none
- State: out of scope (owner decision 2026-12-13, register 15): deleting an Account is not in this release. No state; the row was taken out of the index and the use case is not counted. If it is built later, export comes before delete. The rule decided 2026-11-01 (the Owner deletes the Account, it takes its workspaces, a 30-day recoverable window, then a purge job with an audit fact) stays the starting point for that later build.

### UC-ACC-D06 Other contexts react to suspension and closure
- Capability: D Account lifecycle transition
- Actors and permission: system (consumers in Workspaces, Identity, Integrations, Automation).
- Preconditions: Accounts committed a Suspended, Closed or reactivation fact.
- Input: fact with Account id, new status, time (no member lists, no secrets).
- Output: each owner applies its own reaction at the moment a write starts: Workspaces become read-only; automation, webhooks, public forms and imports stop with `account.suspended`; reactivation or reopening resumes them with no extra step (lead decision 2026-12-06).
- Main flow: 1. An Account becomes Suspended or Closed. 2. Every write path reads the Account status when the write starts (`IAccountStatusFacts`, the access policy) and refuses with `account.suspended`. 3. Lifting the suspension or reopening makes the same paths write again.
- No-op / rejection / concurrency / retry: duplicate delivery has no second effect. A consumer failure retries and never rolls back the Account fact. Out-of-order facts are resolved by the version in the fact.
- UI states: banners in affected contexts (read-only, paused).
- Rules: accounts ACC-005, ACC-018, ACC-019; sections 64, 65; IAREQ030; IA-TST-ACCOUNT-INT-002.
- Acceptance: Given an Account is suspended or closed, When any write starts in Workspaces, automation, webhooks, forms or imports, Then it is refused with `account.suspended` and no aggregate is mutated by Accounts directly; reads stay open. Given the Account is reopened or the suspension lifted, Then the same writes succeed.
- Evidence: BE `IAccountStatusFacts` and the write refusal in `AccessPolicyEngine` (suspended and closed alike), `AccountStatusFactsReader` · FE `AccountReadOnlyBanner`, `AccountSuspensionBridge`, the Closed banner of the Danger zone · Design none · Tests `AccountSuspensionAppRoleTests`, `AutomationAccountSuspensionTests`, `WebhookAccountSuspensionIntegrationTests`, `PublicFormAppRoleTests`, `AccountMembershipFactsProviderTests`, `NonAuthenticatedWriteSuspensionReviewTests`, `AccountSuspensionWriteGateArchitectureTests`; for closure `AccountLifecycleAccessTests` and `AccountAdministrationAppRoleTests` (application login on a real Postgres) `Closing_...UntilTheOwnerReopens` (every write refused on a Closed Account, reads open, members write again after the reopen) · Real e2e none
- State: DONE — decided by the lead (2026-12-06): refuse at write is the product semantics, already proven for suspension (D01) and now for closure. The outbox fact with four consumers, Identity session limits and Integrations pausing by event are not built and not wanted: a refusal at the moment of the write is stricter than a delayed reaction and needs no resume step. The acceptance text above is amended accordingly.

## E. Account-context resolution

### UC-ACC-E01 Resolve the current Account for a request
- Capability: E Account-context resolution
- Actors and permission: any signed-in actor; resolution is separate from authorization.
- Preconditions: valid session.
- Input: Account id hint from the route (`/api/v1/accounts/{accountId}/...`) or the account header; never from the body.
- Output: the Account scope for the request, or a rejection.
- Main flow: 1. Middleware reads the hint. 2. Tenant context records it. 3. The pipeline checks membership (grant projection) before any handler runs. 4. RLS enforces the same boundary in the database.
- No-op / rejection / concurrency / retry: no hint on an Account-scoped endpoint gives a rejection. A hint for an Account the actor does not belong to gives 403 with the same body as an unknown Account (owner decision 16: a wrong-scope id answers 403, and existence must not leak). Reads retry safely.
- UI states: loading (bootstrap), permission denied, offline.
- Rules: ACC-002, ACC-017; IAREQ031, IAREQ032, IAREQ033; CORE-CERT-005; IA-TST-ACCOUNT-APP-001.
- Acceptance: Given a member, When they call an Account-scoped endpoint with their Account id, Then it works. Given a body that names another Account id, When sent, Then the body value is ignored. Given a user with two memberships and no default, When bootstrap runs, Then the same Account is chosen every time.
- Evidence: BE `HttpRequestContextMiddleware`, `TryGetAccountIdHint`, `IAccountRequest`, `AccountScopedEndpointAttribute`, `IdentityBootstrapReadAdapter`; Workspaces endpoints `GET /api/v1/accounts/{accountId}/workspaces`, `POST /api/v1/accounts/{accountId}/workspaces`, `GET /api/v1/accounts/{accountId}/workspaces/slug-check` · FE `useAccountId`, bootstrap `accountId` unused · Design none · Tests `GetBootstrapTests`, `RenameAccountPipelineAuthorizationTests` · Real e2e none
- State: DONE — Built: the bootstrap choice is deterministic: default Workspace's Account, else an owned Account, else any membership (Owner role first, then Account name ignoring case, then Account id), else the lowest Account id of the member's Workspaces (`BootstrapAccountChoice`, `BootstrapAccountChoiceTests`: one test per tie-break and a permutation test). Under the application role over HTTP (`AccountResolutionAppRoleTests`): the same Account on every call, the default Workspace wins, another tenant's Account is never chosen or revealed, and an Account-scoped route answers a non-member's Account with the same 403 and body as an unknown id (owner decision 16). The web app now takes the Account scope from the bootstrap `accountId`, never `User.id` (`account-scope-bridge.component.test.tsx`: resolved, loading, failed with retry, no Account with retry and sign out, signed out, principal change). No real e2e (not part of the definition of done since 2026-11-19). Next: the two other bootstrap reads (`onboarding-api.ts`, `account.service.ts`) still do their own request.

### UC-ACC-E02 Deny access to another Account identically
- Capability: E Account-context resolution
- Actors and permission: any actor.
- Preconditions: actor holds no active membership of the target Account.
- Input: any Account-scoped request naming that Account.
- Output: the identical 403 (status and body) as for an unknown id (owner decision 16); no write; no existence leak in message, timing class or headers.
- Main flow: 1. Pipeline finds no grant. 2. Returns 403. 3. Even if a handler bug skipped it, RLS returns zero rows.
- No-op / rejection / concurrency / retry: Suspended and Removed members are denied the same way for writes; Removed also for reads.
- UI states: permission denied rendered as "not found".
- Rules: ACC-017; IAREQ033, IAREQ034; IA-TST-ACCOUNT-APP-002.
- Acceptance: Given Account A and Account B, When a user of B asks for A, Then status and body equal those for a random id. Given the same user, When a direct SQL query runs under B's context, Then zero rows of A appear.
- Evidence: BE pipeline authorization, RLS `007_policies_platform.sql` (`ops.has_account_access`, `ops.is_account_admin`) · FE none · Design none · Tests `RenameAccountPipelineAuthorizationTests`, `AppRoleConformanceTests`, `NonMemberDisclosureTests` (rename case) · Real e2e none
- State: DONE — another Account is refused identically: `NonMemberDisclosureTests.RenameAccount_OfAnotherAccount_...` and the new `ReadingTheAccount_OfAnotherAccount_...` (status and body for an existing and a made-up Account are equal, on the application role), `RenameAccountPipelineAuthorizationTests`, and `AppRoleConformanceTests` (zero rows of another Account under a member's context, RLS `ops.has_account_access`). The frontend denied state is the Forbidden screen of the administration pages (`FUI[account.admin:forbidden]`, `account-sso-section.component.test.tsx` 403 case); decision 3 of Part 4: the Account is the signed-in person's own and no route carries an Account id, so there is no id to deny.

### UC-ACC-E03 Carry Account context in background work
- Capability: E Account-context resolution
- Actors and permission: worker principal.
- Preconditions: a message or job carries an Account id.
- Input: Account id in the message envelope.
- Output: the worker acts inside that Account only.
- Main flow: 1. Consumer filter sets the tenant context from the envelope. 2. Handler runs under RLS.
- No-op / rejection / concurrency / retry: a message without an Account id fails to the dead-letter path; "null means all Accounts" and "first Account" are forbidden.
- UI states: none.
- Rules: IAREQ035; NRX-004, NRX-009.
- Acceptance: Given a message for Account A, When it runs, Then it cannot read or write Account B rows.
- Evidence: BE `TenantContextConsumeFilter` (Infrastructure messaging), `AccountInvitationExpirySweep` (one Account per transaction, bound to that Account id) and `AccountAdminStore.ExpireInvitationsAsync` (an empty Account id fails closed) · FE none · Design none · Tests `TenantContextConsumeFilterScopedEventTests`, `WorkerPrincipalTests`, Integration `AccountAdministrationAppRoleTests` (application login on a real Postgres) `TheExpirySweep_ExpiresOnlyTheNamedAccountsInvitations_AndRefusesAnEmptyAccountId` · Real e2e none
- State: DONE — the Accounts worker (the invitation expiry sweep) acts on one Account id per transaction, every statement is bound to it, and an empty Account id is refused ("null means all Accounts" cannot happen); consumer messages without an Account id already fail to the dead-letter path (`TenantContextConsumeFilter`). SCIM (H16) applies each call in the request, bound to its own Account; there is no SCIM worker.

## F. Account switch / transition behavior

### UC-ACC-F01 Switch the active Account
- Capability: F Account switch / transition behavior
- Actors and permission: signed-in user with two or more active memberships.
- Preconditions: B02 returned more than one Account.
- Input: chosen Account id.
- Output: the client's active Account changes; all Account-scoped server state is discarded; the next requests carry the new id. The server keeps no "current Account" session state.
- Main flow: 1. User opens the Account switcher. 2. Picks an Account. 3. Client clears Account-scoped cache and realtime (G01 to G03). 4. Loads B01 for the new Account. 5. Server authorizes each request by membership.
- No-op / rejection / concurrency / retry: choosing the active Account is a no-op. Choosing an Account the user lost access to returns NotFound and the client falls back to the previous Account. Switching twice quickly keeps only the last choice.
- UI states: loading, empty (single Account: no switcher), permission denied, offline.
- Rules: IAREQ036; accounts section 88; Part 5 R-ACC-SWITCH.
- Acceptance: Given Accounts A and B, When the user switches to B, Then no A data is visible and no A response lands in B state.
- Evidence: BE no new code: the Account named in `X-Account-Id` is authorized by active membership on every request (`HttpContextExtensions.TryGetAccountIdHint`, `GetCurrentAccountQuery`), the sign-in bootstrap (`BootstrapAccountChoice.Choose`) is unchanged and ignores the header · FE `AccountScopeBridge` (the chosen Account, kept per person in `localStorage` as `notrelix.active-account.{userId}` and checked again after a reload; `AccountSwitchProvider` / `useAccountSwitch`), `getActiveAccountId` (kernel) read by `createAccountService.accountHeader()` and the onboarding reads, `useOpenAccount`, the "Switch account" group of the system rail settings menu (`NotrelixSystemRailSurface.accountSwitcher`, shown only with two or more Accounts) and the Open button of `AccountAccountsSurface` · Design `Acc-Switcher` (Acc-List for the Open button) · Tests `AccountSwitchAppRoleTests` (application role over HTTP), `account-switch.component.test.tsx`, `account-service-active-account.unit.test.ts` and `.component.test.tsx`, `account-accounts-surface.component.test.tsx`, `notrelix-system-rail.interaction.component.test.tsx` (`account-switcher`, `single-account`), mock `the Account a request names` · Real e2e none
- State: DONE — a person acts only in an Account they hold an active membership in, and the client falls back when that stops being true: `AccountSwitchAppRoleTests.APersonActsInAnyAccountTheyAreAnActiveMemberOf_AndSeesTheirRoleThere` (two owned Accounts and one joined as Member: each answers with its own id and the role held there), `AnAccountOfAnotherTenant_OneTheyWereRemovedFrom_AndAnUnknownId_AreRefusedAlike` (same status and body for all three, on the application role), `TheSignInBootstrap_IgnoresTheNamedAccount_SoItStaysTheSameOnEveryCall`. The switch checks the membership first (`isMemberOf`: 403 and 404 mean lost, anything else is "could not check"): `account-switch.component.test.tsx` (switch, lost keeps the previous Account and the stored choice is not written, a missing Account is lost, choosing the active Account is a no-op with no request, two quick switches keep the last and the older answer is dropped, a stored choice is verified after a reload, a lost one is forgotten and falls back to the default, an unreachable check keeps the default and the choice). An Account the server will not answer for (any 403 or 404) is treated as lost, whatever the reason; a suspended or closed Account is listed with its status and is opened only if the server still answers for it. Single Account: no switcher group (`FUI[workspace.system-rail:single-account]`). Choosing the active Account in the list is disabled ("In use") instead of a button that does nothing.

### UC-ACC-F02 Reset Account scope when the principal changes
- Capability: F Account switch / transition behavior
- Actors and permission: signed-in user; sign-out and sign-in belong to [identity.md](identity.md).
- Preconditions: auth state changes (sign-in, sign-out, session expiry, user change).
- Input: new Account id or null.
- Output: the cache is reset before children subscribe; no data of the earlier principal remains.
- Main flow: 1. `AccountScopeBridge` reads the id. 2. `lifecycle.prepareAccountTransition` runs in a layout effect. 3. Queries start under the new scope.
- No-op / rejection / concurrency / retry: same id again is a no-op.
- UI states: loading.
- Rules: IAREQ034, IAREQ036; FE-STATE-038, FE-STATE-039; team spec section 12.
- Acceptance: Given user 1 signs out and user 2 signs in, When pages load, Then no user 1 data is shown.
- Evidence: BE n/a · FE `frontend/apps/web/src/providers/app-providers.tsx`, `frontend/apps/web/src/composition/application-lifecycle.ts` · Design none · Tests `frontend/apps/web/src/composition/__tests__/account-isolation.integration.test.ts` · Real e2e none
- State: DONE — the Account scope is the signed-in person's own Account (the `accountId` of `GET /auth/bootstrap`, `account-scope-bridge.tsx`), never `User.id`; the cache is reset before children subscribe and a person with no Account sees its own screen (decision 3 of Part 4: routes carry no Account id). Proof: `account-isolation.integration.test.ts` (user 1 signs out and user 2 signs in: no user 1 data), `session-lifecycle.integration.test.ts`, `account-scope-bridge.component.test.tsx` (10 tests: pending, failed, no Account, Account change). No e2e run.

## G. Account-scoped frontend state isolation

### UC-ACC-G01 Account id in every account-scoped query key
- Capability: G Account-scoped frontend state isolation
- Actors and permission: frontend code.
- Preconditions: an active Account id exists.
- Input: resource key parts.
- Output: keys shaped `["account", accountId, resource, ...]`.
- Main flow: 1. Hooks call `accountQueryKey` or `accountQueryKeys.*`. 2. The key guard rejects keys without scope.
- No-op / rejection / concurrency / retry: `useAccountId` throws if no Account is active.
- UI states: none.
- Rules: QRY-002; FE-STATE-038; IAREQ034.
- Acceptance: Given any account-scoped hook, When its key is built, Then position 1 is the Account id.
- Evidence: BE n/a · FE `frontend/packages/features/account/src/query/keys.ts`, `frontend/packages/foundation/query/src/query-key-scope.ts` · Design none · Tests `account-query-keys.unit.test.ts` (all nine account keys, nesting, disjoint Accounts), `account-key-scan.unit.test.ts` (repository scan: no production raw `["account", ...]` tuple outside the helper), `query-key-scope.unit.test.ts` · Real e2e none
- State: DONE — every account-scoped key is `["account", accountId, resource, ...]` with the real Account id (bootstrap, see F02): `account-query-keys.unit.test.ts` (all nine account keys, nesting, disjoint Accounts), `account-key-scan.unit.test.ts` (repository scan: no production raw `["account", ...]` tuple outside the helper), `query-key-scope.unit.test.ts`; `useAccountId` throws without an active Account (`account-scope.unit.test.tsx`).

### UC-ACC-G02 A late response from the old Account is discarded
- Capability: G Account-scoped frontend state isolation
- Actors and permission: frontend code.
- Preconditions: a request started under Account A and finished after the switch to B.
- Input: response of A.
- Output: it cannot populate B's state because its key is A-scoped.
- Main flow: 1. Cache reset cancels in-flight work. 2. Late data lands only under A's key, which is no longer observed.
- No-op / rejection / concurrency / retry: mutations in flight at switch time roll back optimistic patches.
- UI states: none visible.
- Rules: agent contract section 8.5; FE-STATE-039.
- Acceptance: Given a slow A query, When the user switches to B, Then B's screen shows only B data.
- Evidence: BE n/a · FE `account-scope.ts`, `application-lifecycle.ts` · Design none · Tests `account-isolation.integration.test.ts` · Real e2e none
- State: DONE — a response that finishes after the Account changed cannot write into the new Account's cache because its key is old-Account-scoped: `ACC-005` in `account-scope.unit.test.tsx` and `ACCT-003` in `account-isolation.integration.test.ts`; the Account is the real one (see F02).

### UC-ACC-G03 Realtime and local state reset on Account change
- Capability: G Account-scoped frontend state isolation
- Actors and permission: frontend code.
- Preconditions: a realtime subscription and local derived state exist for the old Account.
- Input: Account change.
- Output: subscriptions are closed and reopened for the new Account; route, selection and drafts of the old Account are cleared.
- Main flow: 1. Lifecycle closes the Account-scoped channels. 2. Clears local stores. 3. Opens channels for the new Account.
- No-op / rejection / concurrency / retry: an event from the old channel after the switch is dropped by scope check.
- UI states: loading, offline.
- Rules: agent contract sections 8.5, 8.6; IAREQ034.
- Acceptance: Given Account A events arrive after the switch, When handled, Then they change nothing in B.
- Evidence: BE n/a · FE `AccountScopeBridge` (unmounts the tree, then `navigateAfterSwitch` to `/home`, then mounts under the new Account), `application-lifecycle.ts` `prepareAccountTransition`, `resetCacheForAccountTransition`, `RealtimeClient.disconnect` · Design none · Tests `account-switch-reset.integration.test.ts`, `account-switch.component.test.tsx`, `account-isolation.integration.test.ts` · Real e2e none
- State: DONE — the reset list of an Account change, store by store: (1) every component of the old Account is unmounted first, so selection, open dialogs, local component state and the route's page are gone (`account-switch.component.test.tsx`: unmount, then navigate, then the new transition and mount); (2) the route leaves the old Account's workspace for `/home`; (3) the query cache, the pending mutations and the in-flight reads are dropped (`account-switch-reset.integration.test.ts`, `account-isolation.integration.test.ts` ACCT-002, ACCT-003); (4) unsent drafts, comments, descriptions and picked files are dropped by the session-reset callbacks that the same call runs; (5) the realtime connection is closed with "account-switch" and the effects that held the workspace, board, channel and per-user subscriptions are cleaned up because the tree is unmounted; the new tree subscribes again from nothing; (6) an event that still reaches the old socket is dropped because that socket is no longer the current one (`an event arriving on the old Account's channel after the switch changes nothing`); (7) the first Account, the same Account again and an unknown next Account reset nothing. Browser-local view preferences (`localStorage` keys without an Account id: table widths, collapsed lanes, tree expansion, theme) are person-level and are kept on purpose.

## H. Account-level administration integration

### UC-ACC-H01 Open Account administration with a scope indicator
- Capability: H Account-level administration integration
- Actors and permission: Account Owner, Admin, SecurityAdmin; members see a read-only subset.
- Preconditions: Account resolved (E01).
- Input: none.
- Output: an Account administration area, separate from Workspace settings, always showing the Account name and my role; sections hidden or disabled by role (server stays the authority).
- Main flow: 1. User opens "Organization" from the Account switcher or system rail. 2. Sees sections: General, Members, Domains, Single sign-on, Provisioning, Region, Workspaces, Audit, Danger zone.
- No-op / rejection / concurrency / retry: a plan-gated section shows "not entitled" (H20), not "no permission".
- UI states: loading, success, permission denied, read-only, offline.
- Rules: accounts sections 86, 87, 88, 101; ACC-017; DESIGN rules on scope indicators.
- Acceptance: Given an Admin, When they open the area, Then the Account name is visible on every section. Given a Member, When they open it, Then no write control is enabled.
- Evidence: BE none · FE `frontend/packages/features/account/src/web/admin/account-admin-surface.tsx` (`accountAdminStateOf`), `account-admin-frame.tsx`, route `/workspaces/$workspaceId/admin`, mock handlers `account-admin.handlers.ts` · Design `Acc-Admin-Overview` (+ Owner, Admin, loading, error, forbidden boards) · Tests `account-admin.interaction.component.test.tsx` (`FUI[account.admin:owner|admin|loading|error|forbidden]`), `account-admin-state.unit.test.ts` · Real e2e none
- State: DONE — Settings › Administration opens `/workspaces/$workspaceId/admin` (Overview 1:1 with the Acc-Admin artboards: Owner, Admin with the plan locked, loading, error, forbidden), with Roles and Audit pages linked. Owners and Admins open it; every other role, a Member included, is turned away by `accountAdminStateOf` before any control is drawn, so no write control is ever enabled for them (`account-admin-state.unit.test.ts`: Owner and Admin ready; Member, BillingAdmin, SecurityAdmin, no role forbidden; loading; error over an old answer). The Account name and the viewer's role show on the overview, roles and audit pages. Sections without a page (Members, Domains, Provisioning, Region, Workspaces routes, Danger zone) belong to their own use cases and link in when they ship. SecurityAdmin is not offered the area (decision 4 of Part 4: audit and the overview stay `ManageAccount`).

### UC-ACC-H02 List Account members
- Capability: H Account-level administration integration
- Actors and permission: Owner, Admin (SecurityAdmin read).
- Preconditions: Account resolved.
- Input: paging cursor, search text, role and status filters.
- Output: members with display name, email, role, status, joined date; pending invitations in a separate tab.
- Main flow: 1. Admin opens Members. 2. Server returns a page (50 rows). 3. Admin filters.
- No-op / rejection / concurrency / retry: a Member role sees only the count. Removed members are excluded unless filtered. No unbounded read.
- UI states: loading, empty, success, permission denied, error.
- Rules: accounts sections 20, 22, 85; ACC-007.
- Acceptance: Given 120 members, When the page loads, Then at most 50 rows return with a cursor. Given a user of another Account, When asking, Then NotFound.
- Evidence: BE `GET /api/v1/accounts/members?search&role&status&cursor&limit` (`ListAccountMembersQuery` and its validator: 50 rows a page, at most 100, `ManageAccount`, Removed people left out; `AccountMemberPageDto`: items, nextCursor, total) · FE People section: search, role and status filters (the server filters, the search waits 250 ms after the last key), "Showing N of M" and Load more (`account-people-surface.tsx`) · Tests Application `AccountMembersAdminTests` (120 people give 50, 50, 20 with unique rows; role, status and search filters; page size bounds), Integration `AccountAdministrationAppRoleTests` (the list on the application login), web `account-people.interaction.component.test.tsx`, `account-administration.unit.test.ts`, mock backend `account-administration.unit.test.ts` · Real e2e none · Design none
- State: DONE - Given 120 people the first page is 50 rows with a cursor and a total of 120; another Account is NotFound (the Account comes from the request scope, the row filter is the RLS policy). A person who is not Owner or Admin gets 403 on the list and sees only the head count, which the current-Account read already carries (`people`). The cursor is the offset of the next row (a person added between two pages can shift a row; fine for a directory).

### UC-ACC-H03 Invite a person at Account scope
- Capability: H Account-level administration integration
- Actors and permission: Owner, Admin; `ManageAccount`. Only an Owner may invite another Owner.
- Preconditions: Account Active.
- Input: email, role (Admin, Member, BillingAdmin, SecurityAdmin; Owner only by an Owner), expiry (default 7 days, 1 to 30).
- Output: a Pending invitation and a single-use token link returned once to the inviter (only its SHA-256 digest is stored); `AccountInvitationCreated` fact and an audit line. No Workspace membership. The email delivery of the link is not built (it needs a new delivery consumer and template, listed as a follow-up).
- Main flow: 1. Admin enters emails and roles. 2. Server creates invitations. 3. Email is sent after commit.
- No-op / rejection / concurrency / retry: an existing pending invitation for the same email returns that invitation (no duplicate); an existing Active member returns a clear "already a member"; expiry not positive is rejected (`Accounts_Invitation_ExpiryMustBePositive`). Resend is revoke plus new.
- UI states: validation error, permission denied, pending, success, conflict.
- Rules: accounts sections 27 to 30, ACC-009; IAREQ027.
- Acceptance: Given an Admin, When they invite "a@x.com", Then one Pending invitation exists and the inviter gets the single-use link once. Given the same call again, When sent, Then no second invitation (the existing one is returned, without a token).
- Evidence: BE `POST /api/v1/accounts/invitations`, `GET /invitations` (`InviteToAccountCommand`: `ManageAccount`, role set, Owner only invites an Owner, expiry 1 to 30 days, existing pending returned, already-a-member refused, `AccountInvitation.TokenHash`, migration `AddAccountInvitationTokenHash`), audit `InvitationCreated` without address or token · FE People section: invite form grows in place, one-time link with copy, pending list · Design Acc-Invites (built; fidelity not measured) · Tests Application `AccountInvitationsAdminTests`, Domain `AccountInvitationTests`, Integration `AccountAdministrationAppRoleTests` (application login on a real Postgres) (`OnlyAnOwnerInvitesAnOwner...`, `AcceptingAnInvitation_MakesAnActiveMember...`, another Account answered like an unknown one), web `account-people.interaction.component.test.tsx` · Mock e2e `frontend/e2e/mock/account-administration.mock.e2e.spec.ts`
- State: DONE — Owner and Admin invite by email and role (Owner only invites an Owner) with 1 to 30 days; one Pending invitation per address (a repeat returns it), an existing member gets a clear "already a member", the token is shown once. Email delivery of the link is not built: the inviter shares the link (follow-up: delivery consumer and template).

### UC-ACC-H04 Accept an Account invitation
- Capability: H Account-level administration integration
- Actors and permission: the invited person (identity resolved by the Identity workflow, see [identity.md](identity.md)).
- Preconditions: invitation Pending and not past `ExpiresAt`; the signed-in email equals the invited email.
- Input: invitation token.
- Output: invitation Accepted; an Active AccountMember with the invited role; `AccountInvitationAccepted` and `AccountMemberAdded` facts; grant projection updated; no Workspace membership.
- Main flow: 1. Person opens the link. 2. Signs in or registers. 3. Confirms. 4. Accounts accepts and adds the member in one transaction.
- No-op / rejection / concurrency / retry: accepting twice is a no-op for the same user; a revoked, expired or used token returns one generic "invitation is no longer valid"; a different email is refused. Two simultaneous accepts: one wins.
- UI states: loading, success, error (invalid link), permission denied.
- Rules: accounts ACC-009, section 30; `Accounts_Invitation_NotPending`, `Accounts_Invitation_HasExpired`.
- Acceptance: Given a Pending invitation, When accepted, Then the person is an Active member and sees no Workspace unless invited there. Given an expired token, When used, Then it fails and no member is created.
- Evidence: BE `POST /api/v1/accounts/invitations/accept` (`AcceptAccountInvitationCommand`, Global authenticated), the token lookup is one owner-defined function `ops.accept_account_invitation` (039): it reads ONE invitation by the digest of a token only its holder knows, binds to the signed-in person, answers one word and creates or widens no policy · FE accept page `/account-invitation?token=` (loading, success, one generic invalid message, sign-in redirect) · Design none (the canvas has no accept board; follows the Workspace invitation page) · Tests Application `AccountInvitationsAdminTests` (every refusal one generic answer), Integration `AccountAdministrationAppRoleTests` (application login on a real Postgres) `AnotherEmail_RevokedExpiredUnknownAndUsed_AreRefusedWithTheSameAnswer...`, `TheTokenLookup_WidensNoPolicy_TheAppRoleStillSeesNoInvitationRow_AndAForeignCallerClaimsNothing`, `TwoParallelAccepts_MakeOneMember_AndOneAuditLine`, `AcceptingAnInvitation_MakesAnActiveMember_WithTheInvitedRole_AndNeverAWorkspaceMember_AndTwiceIsANoOp`, web `account-invitation-accept.component.test.tsx` · Mock e2e `frontend/e2e/mock/account-administration.mock.e2e.spec.ts`
- State: DONE — the invited person accepts while signed in with the confirmed address of the invitation: they become an Active Member with the invited role and no Workspace; another address, a revoked, expired, used or unknown token and a closed Account all answer the same "This invitation is no longer valid"; two parallel accepts make one member and one audit line; accepting twice is a no-op. The app role still reads no invitation row without an Account scope (policy untouched).

### UC-ACC-H05 Join the Account through a Workspace invitation
- Capability: H Account-level administration integration
- Actors and permission: invited person; the Workspaces acceptance flow is the caller.
- Preconditions: Account is Active or Trialing (Trialing to be removed, Part 4).
- Input: account id, user id, inviter, time (from Workspaces).
- Output: an Active AccountMember with role Member, created once; the grant projection synced.
- Main flow: 1. Workspaces `AcceptInvitation` calls `IAccountMembershipActions.EnsureAccountMembershipAsync`. 2. Accounts checks admission and adds the member inside the caller's transaction (BOUND-TX-002).
- No-op / rejection / concurrency / retry: an already Active member is a no-op. A non-existent or non-admissible Account fails with `Accounts_Membership_AccountNotFound` or `Accounts_Membership_AccountNotAdmissible`. A Suspended or Removed member fails with `Accounts_Membership_NotActive`.
- UI states: error shown in the Workspace invitation page.
- Rules: ACC-007, ACC-009; BOUND-TX-002.
- Acceptance: Given a Workspace invitation, When accepted, Then the person holds Member role in the Account. Given a Closed Account, When accepted, Then it fails and no Workspace membership is created.
- Evidence: BE `AccountMembershipActions`, `IAccountMembershipFacts` · FE Workspaces invitation page (see `workspaces.md`) · Design none · Tests `AccountMembershipActionsTests`, `AccountMembershipFactsProviderTests` · Real e2e none
- State: DONE — Workspaces `AcceptInvitation` calls `IAccountMembershipActions.EnsureAccountMembershipAsync` inside its own transaction: the person becomes an Active Account Member (role Member only; `AccountMembershipActionsTests.EnsureMembership_WithAdmissibleAccount_CreatesActiveMember`), a repeat is a no-op (`..._CalledTwiceInsideOneTransaction_IsIdempotentNoOp`, `..._RetryAcrossTransactions_DoesNotDuplicate`, `AccountMembershipTransactionEvidenceTests`: commit and rollback with the session, concurrent duplicates keep one row), a missing, closed or suspended Account and a non-active member fail with the stated codes, and a Closed Account stops the acceptance before any Workspace membership is created (`AcceptInvitationCommandHandlerTests.Handle_WhenAccountCannotAdmit_ReturnsInactiveAccountFailureWithoutMutation`).

### UC-ACC-H06 Revoke or expire an invitation
- Capability: H Account-level administration integration
- Actors and permission: Owner, Admin (revoke); system job (expire).
- Preconditions: invitation Pending.
- Input: invitation id.
- Output: status Revoked or Expired; the token stops working at once.
- Main flow: 1. Admin selects Revoke. 2. Server sets Revoked. 3. A scheduled job marks past-expiry invitations Expired.
- No-op / rejection / concurrency / retry: revoking an already Revoked invitation is a no-op; an Accepted one cannot be revoked; an Expired one cannot be revoked (`Accounts_Invitation_HasExpired`).
- UI states: confirmation, conflict, success.
- Rules: accounts section 30.
- Acceptance: Given a Pending invitation, When revoked, Then acceptance fails with the generic invalid message.
- Evidence: BE `POST /api/v1/accounts/invitations/{id}/revoke` (`RevokeAccountInvitationCommand`, version, Owner-only for an Owner invitation, audit `InvitationRevoked`), `AccountInvitationExpirySweep` (hosted sweep every 15 minutes, audit `InvitationsExpired`) · FE pending list Revoke with confirmation · Design Acc-Invites Var Revoke (built; fidelity not measured) · Tests Application `AccountInvitationsAdminTests` (revoke, repeat no-op, stale version), Integration `AccountAdministrationAppRoleTests` (application login on a real Postgres) (`AnotherEmail_RevokedExpired...` revoked token is the generic answer; `TheExpirySweep_...`), web `account-people.interaction.component.test.tsx` · Mock e2e `frontend/e2e/mock/account-administration.mock.e2e.spec.ts`
- State: DONE — an administrator revokes a Pending invitation and its link stops working at once (repeating is a no-op); a hosted sweep marks past-expiry invitations Expired one Account at a time; a revoked, expired or used token returns the generic invalid answer.

### UC-ACC-H07 Change a member's Account role
- Capability: H Account-level administration integration
- Actors and permission: Owner (any role); Admin (Member, BillingAdmin, SecurityAdmin only); `ManageAccount`.
- Preconditions: target member Active.
- Input: member id, new role, `expectedVersion`.
- Output: role changed, `AccountMemberRoleChanged` fact, grant projection synced, audit record.
- Main flow: 1. Admin picks a member. 2. Selects a role. 3. Server locks the Account owner set, validates, saves.
- No-op / rejection / concurrency / retry: same role is a no-op. Demoting the last Owner fails with `Accounts_Owner_CannotDowngradeLastOwner`. Inactive member fails with `Accounts_Member_CannotChangeRoleOfInactive`. Concurrent demotions are serialized by an owner lock so zero Owners can never result. Stale version gives 409.
- UI states: validation error, permission denied, conflict, pending, success.
- Rules: accounts ACC-008, ACC-015, sections 23, 25, 75, 81, 82; ACC-020.
- Acceptance: Given one Owner, When they demote themselves, Then it fails and the role is unchanged. Given two Owners and two parallel demotions, When both run, Then one succeeds and one fails.
- Evidence: BE `PUT /api/v1/accounts/members/{id}/role` (`ChangeAccountMemberRoleCommand`: `ManageAccount`, owner-set row lock `LockOwnersAsync`, Admin cannot grant or change an Owner, version, grant projection `ops.set_account_member_grant`, audit `MemberRoleChanged`), `GET /members` (`ops.account_member_directory`, administrators only) · FE People section role menu with conflict and last-owner states · Design Acc-Members Var RoleMenu and RoleConflict (built; fidelity not measured) · Tests Application `AccountMembersAdminTests`, Domain `AccountMemberTests`, `AccountOwnerRulesTests`, Integration `AccountAdministrationAppRoleTests` (application login on a real Postgres) (`AnAdmin_CannotChangeOrRemoveAnOwner_ButChangesAMember_AndTheGrantFollows`, `TheLastOwner_CannotBeDemoted_AndTwoParallelDemotionsOfTwoOwnersLeaveOne`), web `account-people.interaction.component.test.tsx` · Mock e2e `frontend/e2e/mock/account-administration.mock.e2e.spec.ts`
- State: DONE — an Owner changes any role, an Admin only Member, BillingAdmin and SecurityAdmin (never an Owner); the last Owner cannot be demoted; two parallel demotions are serialised by a row lock on the Account and leave one Owner; a stale version is 412; the Account-level grant follows the role at once.

### UC-ACC-H08 Suspend, reactivate or remove a member
- Capability: H Account-level administration integration
- Actors and permission: Owner, Admin (not Owners); `ManageAccount`.
- Preconditions: target member exists.
- Input: member id, action, `expectedVersion`.
- Output: member Suspended, Active, or Removed; facts `AccountMemberSuspended`, `AccountMemberActivated`, `AccountMemberRemoved`; grant projection synced; Account sessions of a removed member lose Account access at the next check. Workspace memberships are not deleted by Accounts; Workspaces reacts.
- Main flow: 1. Admin chooses the action and confirms. 2. Server validates owner rules and saves. 3. Workspaces and Identity react through facts.
- No-op / rejection / concurrency / retry: repeating the same state is a no-op. Suspending or removing the last Owner fails (`Accounts_Owner_CannotSuspendLastOwner`, `Accounts_Owner_CannotRemoveLastOwner`). A Removed member cannot be activated (`Accounts_Member_CannotActivateRemoved`); a new invitation is needed. Concurrent calls are serialized by the owner lock.
- UI states: destructive confirmation, permission denied, conflict, pending.
- Rules: accounts sections 25, 42, 75, ACC-007, ACC-012; IAREQ030.
- Acceptance: Given the last Owner, When removal is attempted, Then it fails. Given an Admin removes a Member, When done, Then the Member lists no Account and the grant is gone.
- Evidence: BE `PUT /api/v1/accounts/members/{id}/status` (`SetAccountMemberStatusCommand`: Suspend, Reactivate, Remove; same lock, Owner rules and grant projection; audit `MemberSuspended`, `MemberReactivated`, `MemberRemoved`) · FE People section suspend, reactivate and remove with destructive confirmation · Design Acc-Members Var Suspend and Remove (built; fidelity not measured) · Tests Application `AccountMembersAdminTests`, Domain `AccountMemberTests`, Integration `AccountAdministrationAppRoleTests` (application login on a real Postgres) `ARemovedMember_LosesAccountAccessAtOnce_AndIsNotListed_ASuspendedOneToo`, web `account-people.interaction.component.test.tsx` · Mock e2e `frontend/e2e/mock/account-administration.mock.e2e.spec.ts`
- State: DONE — Owner and Admin suspend, reactivate or remove a member (an Admin never acts on an Owner; the last Owner can be neither suspended nor removed); a suspended or removed member loses Account access at the next check and the grant ends, a removed member is not listed and needs a new invitation. Workspace memberships are not deleted by Accounts (Workspaces owns them).

### UC-ACC-H09 Transfer Account ownership (enterprise baseline)
- Capability: H Account-level administration integration
- Actors and permission: current Account Owner; `ManageAccountLifecycle`; step-up.
- Preconditions: target is an Active member.
- Input: target member id, `expectedVersion`, whether the current Owner keeps Owner or becomes Admin.
- Output: target becomes Owner; the current Owner becomes Admin unless they keep Owner; audit record; both receive an email.
- Main flow: 1. Owner opens Members, chooses "Make owner". 2. Re-authenticates. 3. Server promotes the target first, then demotes the caller when requested, in one transaction.
- No-op / rejection / concurrency / retry: target already Owner is a no-op. Never inferred from "first member" or provider state. Stale version gives 409; the owner lock serializes it.
- UI states: destructive confirmation, validation error, conflict, pending.
- Rules: accounts sections 25, 26, ACC-015; Part 5 R-ACC-OWNER.
- Acceptance: Given Owner A and Member B, When A transfers to B and demotes themselves, Then B is Owner, A is Admin, and the Account still has one Owner at every moment.
- Evidence: BE `POST /api/v1/accounts/members/{memberId}/transfer-ownership` (`TransferAccountOwnershipCommand`: `ManageAccountLifecycle`, the target member's `expectedVersion`, a single-use `ManageAccountLifecycle` step-up proof; the owner lock; `ChangeRole` promotes the target through `ops.set_account_member_grant`, then `AccountMember.StepDownFromOwner` and `ops.step_down_account_owner` (048) lower the caller; audit `OwnershipTransferred`) · FE People section: "Make owner" on every other active member for an Owner, a confirmation with the keep-Owner choice and the password or authenticator proof (`TransferOwnershipPanel`) · Design none · Tests Application `AccountOwnershipTransferTests` (7), Domain `AccountMemberTests` (+3), Integration `AccountMembershipGuardsAppRoleTests` (3 step-down tests on the application login), web `account-people.interaction.component.test.tsx`, service unit test · Real e2e none
- State: DONE — an Owner makes another active member an Owner and, unless they keep the role, becomes an Admin. The target is promoted first and the caller steps down second, in one transaction under the owner lock, so the Account never has fewer than one Owner; the database function that lowers the caller's own grant refuses unless another active Owner grant already exists, touches nobody else, and leaves `ops.set_account_member_grant` (nobody changes their own grant) untouched. A target who is already an Owner is a no-op; the caller, a suspended member and a stale version are refused; an Admin is refused; a missing or invalid proof changes nothing and a stale version spends no proof. Not built: the emails to both people (the Accounts context has no email port yet; same follow-up as the invitation email of H03). Reference product: Slack primary owner (Part 1).

### UC-ACC-H10 Add and verify an organization domain (enterprise baseline)
- Capability: H Account-level administration integration
- Actors and permission: Owner, SecurityAdmin; `ManageAccountSecurity` (new). Entitlement may apply (H20).
- Preconditions: Account Active.
- Input: domain name (lowercase, valid hostname, not a public mail provider).
- Output: a Pending AccountDomain and a DNS TXT token shown once (only a hash is stored). After the DNS check succeeds: Verified, `VerifiedAt` set, `AccountDomainVerified` fact. A failed check keeps it Pending; an admin may Reject it.
- Main flow: 1. Admin enters the domain. 2. Sees the TXT record to publish. 3. Presses Verify (or a job retries). 4. Server looks up DNS. 5. On a match, the domain is Verified.
- No-op / rejection / concurrency / retry: verifying a Verified domain is a no-op. A domain Verified by another Account stays Pending here and shows "already claimed". Verification is never inferred from a user's email. Lookup timeout shows "not verified yet", not failed.
- UI states: loading, pending, validation error, conflict (already claimed), success, permission denied.
- Rules: accounts sections 31 to 34, 77, ACC-010; R-ACC-DOMAIN (Part 5).
- Acceptance: Given the TXT record exists, When Verify runs, Then status is Verified. Given another Account holds it, When this Account verifies, Then it stays Pending with "already claimed".
- Evidence: BE `Features/Accounts/Sso/Commands/AddSsoDomain`, `VerifySsoDomain`, `RemoveSsoDomain` and `GetAccountSsoQuery` (domain rows with the TXT host and value), `AccountSsoSupport` (domain normalisation, public mail provider list, TXT helper), `SsoDomainClaims` (claimed check, unique-violation mapping), port `IDomainTxtResolver` (`DnsDomainTxtResolver` over DnsClient with a 3 second timeout; `FakeDomainTxtResolver` in tests), Domain `AccountDomain` (protected token, hash kept, cleared on Verify), migration `AddAccountSso` (partial unique index on Verified domains), RLS `035_sso_scope.sql` · FE Account security, Single sign-on panel: domain list with the TXT instructions, Verify, the claimed note, remove · Design none · Tests: Domain `AccountDomainTests` (+3); Application `AccountSsoAdminTests` 43 (claim, a domain held by another Account refused on add and on verify, public mail provider, malformed domain, verify on a match, a miss and a timeout stays Pending, a Verified domain is a no-op), `AccountSsoFactsTests` 28; Integration `AccountSsoAppRoleTests` 31 on the application login (every admin endpoint refused for Admin, Member and another tenant, the database refuses a second Verified row), `SsoDomainConcurrentVerifyTests` 1; frontend panel and section tests · Real e2e none
- State: DONE. Built with the company sign-in (2026-11-21): the Owner adds a domain (Pending, with a DNS TXT record `notrelix-verify=<token>` on the domain itself), presses Verify, and the server looks the record up through the resolver port; a match makes it Verified, a miss, a timeout or a resolver error leaves it Pending ("not verified yet"), verifying a Verified domain is a no-op, a domain Verified by another Account is refused with 409 `accounts.domain.claimed` (the row stays Pending and reads `claimed: true`), and the database refuses a second Verified row (a Pending claim never blocks the real owner). Public mail providers are refused. Both acceptance lines are proven by tests. Deviations: the token is stored protected (not only hashed) so the instructions can be shown again while Pending; the actor is the Account Owner only (`ManageAccountSecurity` is Owner-locked, there is no SecurityAdmin role). Not built: the Reject command (the aggregate method exists), a retry job, the plan entitlement (H20), a run against live DNS (the resolver is faked in CI), a Playwright run on the real stack.

### UC-ACC-H11 Publish the primary verified domain to consumers
- Capability: H Account-level administration integration
- Actors and permission: consumers (Workspaces sharing page) through the public fact; no user actor.
- Preconditions: none.
- Input: Account id.
- Output: the earliest verified domain (ties by name), or null.
- Main flow: 1. Consumer calls `IAccountDomainFacts.GetPrimaryVerifiedDomainAsync`. 2. Accounts reads and returns.
- No-op / rejection / concurrency / retry: pending and rejected domains never qualify; unknown Account gives null. Read-only; retry safe.
- UI states: none in Accounts.
- Rules: accounts ACC-010, section 32.
- Acceptance: Given domains "b.com" verified first and "a.com" later, When asked, Then "b.com". Given only pending domains, When asked, Then null.
- Evidence: BE `AccountDomainFactsProvider`, `IAccountDomainFacts` · FE Workspaces share page (consumer) · Design none · Tests `AccountDomainFactsProviderTests` (producer), consumer tests in Workspaces · Real e2e none
- State: DONE — `AccountDomainFactsProvider` returns the earliest verified domain (ties by name), never a Pending or Rejected one, never another Account's, and null for an unknown Account: `AccountDomainFactsProviderTests` (4 tests: b.com verified first beats a.com; same instant breaks by name; pending and rejected give null; another Account and an unknown Account give null). The writer is H10; the consumer is the Workspaces sharing page.

### UC-ACC-H12 Turn domain auto-join on or off
- Capability: H Account-level administration integration
- Actors and permission: Owner, SecurityAdmin; `ManageAccountSecurity`.
- Preconditions: domain is Verified.
- Input: domain id, flag, `expectedVersion`.
- Output: flag changed; people who sign in with a verified email of this domain join the Account as Member only (never a Workspace); audit record.
- Main flow: 1. Admin toggles. 2. Server validates and saves.
- No-op / rejection / concurrency / retry: same value is a no-op. Enabling on an unverified domain fails with `Accounts_Domain_CannotEnableAutoJoinUnverified`.
- UI states: validation error, permission denied, conflict, success.
- Rules: accounts ACC-009, ACC-010, section 33; R-ACC-DOMAIN.
- Acceptance: Given a Pending domain, When auto-join is enabled, Then it fails. Given a Verified domain with auto-join, When a verified user of that domain signs in, Then they become an Account Member, not a Workspace member.
- Evidence: BE `PUT /api/v1/accounts/security-policy/sso/domains/{id}/auto-join` (`SetAccountDomainAutoJoinCommand`: `ManageAccountSecurity`, version, audit `DomainAutoJoinChanged`), the sign-in completion hook `IAccountDomainAutoJoin` called by `AuthSessionIssuer.IssueAsync` (every sign-in path), one owner-defined function `ops.join_account_by_verified_domain` (confirmed email, Verified domain with the switch on, Member only, never a Workspace, never a person who ever had a membership row there), run inside a savepoint · FE auto-join switch on Verified domain rows of the security panel · Design Acc-Domains (built; fidelity not measured) · Tests Application `AccountRegionRoutesAutoJoinTests` (unverified refused, off by default, no-op, stale, hook swallows an error), Integration `AccountAdministrationAppRoleTests` (application login on a real Postgres) (`SigningIn_WithAVerifiedEmailOfASwitchedOnDomain_JoinsAsMemberOnly_AndOtherCasesJoinNothingButStillSignIn` covers unconfirmed email, another domain, switch off, pending domain; `AnErrorInsideTheHook_NeverFailsTheSignIn`; `AutoJoin_NeverReAddsAPersonAnAdministratorRemoved`), web `account-sso-panel.interaction.component.test.tsx`, `account-sso-section.component.test.tsx` · Mock e2e none
- State: DONE — the Owner switches auto-join (off by default) on a Verified domain; a person who signs in with a confirmed email of that domain becomes an Account Member only, never a Workspace member; an unconfirmed email, another domain, a switch that is off, a pending domain, a removed person and an error inside the hook all still sign in and join nothing.

### UC-ACC-H13 Configure the Account identity provider
- Capability: H Account-level administration integration
- Actors and permission: Owner, SecurityAdmin; `ManageAccountSecurity`; entitlement may apply (H20).
- Preconditions: at least one Verified domain (needed for routing).
- Input: provider type (SAML or OIDC), name (up to 120), issuer (up to 300), SSO URL, certificate reference, JIT provisioning flag, `expectedVersion`.
- Output: IdP saved as Draft; after validation Enabled or Disabled; audit record. Secrets and certificates stay out of events and client contracts.
- Main flow: 1. Admin enters metadata. 2. Server saves locally (Draft). 3. A provider test runs. 4. Admin enables.
- No-op / rejection / concurrency / retry: invalid provider type fails with `Accounts_IdentityProvider_InvalidProviderType`. Local save and provider validation are separate states: "saved", "validation pending", "validation failed". One enabled IdP per Account in this release.
- UI states: loading, validation error, pending (validation), permission denied, conflict, success.
- Rules: accounts sections 35, 36, 78, ACC-011; Part 5 R-ACC-SSO. Authentication itself is Identity: [identity.md](identity.md).
- Acceptance: Given valid metadata, When saved, Then status is Draft and no sign-in routes to it. Given validation passes and the admin enables it, Then H14 routes to it.
- Evidence: BE `Features/Accounts/Sso/Commands/SaveSsoProvider` and `RemoveSsoProvider`, `GetAccountSsoQuery`, Domain `AccountIdentityProvider` (`CreateOidc`, `UpdateOidc`, `MarkValidated`, `MarkValidationFailed`; client id, client secret stored protected through `ISecretEncryptor` and never returned, validation error), `IOidcDiscoveryClient` (SSRF-guarded: https only, resolved addresses checked and pinned, no redirects, 5 seconds, 256 KB, issuer must match), migration `AddAccountSso` · FE Account security, Single sign-on panel: provider setup form, write-only secret, redirect address to register, status and validation error · Design none · Tests: Domain provider tests (+5); Application `AccountSsoAdminTests` (provider and secret protection, require-SSO guards, validators), Infrastructure `OidcDiscoveryClientTests` 31 (private and metadata addresses, non-https, redirect, size cap, timeout, issuer mismatch); Integration `AccountSsoAppRoleTests` (the secret is ciphertext in the table and in no response, Admin and Member refused); frontend panel tests · Real e2e none
- State: DONE — The Owner saves one OpenID Connect provider per Account (name, issuer address, client id, client secret, a switch to add new people automatically); the server reads the provider's discovery document through a guarded client and, when it is good, the provider becomes Active; a bad document leaves it Draft with the stated reason and routes no sign-in; removing it is refused while require-SSO is on; the secret is stored protected and is never returned, logged or put in an event. Replacing an existing provider now quotes its version (`expectedVersion` on `PUT /api/v1/accounts/security-policy/sso/provider`): a stale or missing version answers 412, contacts nobody, changes nothing and writes no audit line (`AccountSsoAdminTests.SaveProvider_WithAStaleVersion_ChangesNothing_...`, `SaveProvider_ReplacingAnExistingProviderWithoutAVersion_IsRefused`, failing first), and the panel closes the form, says someone else changed it and reads the current setup (`account-sso-panel.interaction.component.test.tsx`, `account-sso-section.component.test.tsx`). Each save and removal is an audit line (see H19). Decision 2 of Part 4: this release is OIDC only; the validation is synchronous, so a provider that validates is Active by the same save (the Draft state holds only a provider that failed validation), SAML and its SSO-address and certificate fields are not built, and single sign-on is an Enterprise capability, gated as H20 states. The second acceptance line (an Active provider on a Verified domain routes sign-in, H14) is proven. No Playwright run on the real stack.

### UC-ACC-H14 Route sign-in to the Account IdP by domain
- Capability: H Account-level administration integration
- Actors and permission: Identity (consumer) on behalf of an unauthenticated person.
- Preconditions: an Enabled IdP and a Verified domain exist.
- Input: email domain.
- Output: a public fact "this domain signs in with IdP X"; Identity then authenticates.
- Main flow: 1. Sign-in form asks Identity for sign-in methods. 2. Identity asks Accounts for the routing fact. 3. Accounts answers from the Verified domain and the Enabled IdP.
- No-op / rejection / concurrency / retry: the rule is deterministic: one Verified domain maps to at most one Enabled IdP. No match returns "no SSO" with no hint of which Accounts exist.
- UI states: none in Accounts.
- Rules: accounts sections 37, 70, ACC-010, ACC-011.
- Acceptance: Given domain "acme.com" Verified and an Enabled IdP, When "a@acme.com" is identified, Then SSO is offered. Given an unknown domain, When identified, Then the response equals the no-SSO response.
- Evidence: BE `Features/Accounts/Public/Sso/IAccountSsoFacts.FindRouteAsync` and `AccountSsoFactsProvider` (database function `ops.sso_route` in `035_sso_scope.sql` on the application login), Identity `Auth/Queries/IdentifySignIn` · FE sign-in page (Identity, UC-IDN-B08) · Design none · Tests: Application `AccountSsoFactsTests` 28 (the route is null for eight different reasons, identically), `IdentifySignInTests` 10 (a Verified domain with an Active provider answers `sso`; an unverified domain, a Draft provider and an unclaimed domain answer `password` with the same shape); Integration `AccountSsoAppRoleTests` (the route on the SQL path, no cross-account read) · Real e2e none
- State: DONE. Built with the company sign-in (2026-11-21): `IAccountSsoFacts.FindRouteAsync(email)` answers the Account, its name, the provider's display name and whether sign-in is required, only for a Verified domain of an open Account that has an Active provider, and null for every other reason with no hint of which Accounts exist; one Verified domain maps to at most one Account (partial unique index) and one provider. Both acceptance lines are proven (a Verified domain with an Active provider is offered `sso`; an unknown domain, an unverified one, a Draft provider and a Suspended or Closed Account all give the same `password` answer). Not built or run: a Playwright run on the real stack.

### UC-ACC-H15 Configure a SCIM directory and its token
- Capability: H Account-level administration integration
- Actors and permission: Owner, SecurityAdmin; `ManageAccountSecurity`; Enterprise plan only; whoever builds it adds the plan capability together with the feature (H20).
- Preconditions: an Enabled IdP (the directory may link to it).
- Input: name (up to 120), optional IdP link, enable or disable, rotate token, `expectedVersion`.
- Output: a directory with base URL and a bearer token shown once (only a hash is stored); status Active, Disabled or Error; audit record.
- Main flow: 1. Admin creates the directory. 2. Copies the URL and the token. 3. Configures the external directory.
- No-op / rejection / concurrency / retry: rotating revokes the old token at once. Disabling stops all sync. The token never appears in events, logs or client queries after creation.
- UI states: loading, success (token shown once), validation error, permission denied, conflict.
- Rules: accounts sections 38 to 41, ACC-011, ACC-012, section 85; R-ACC-SCIM.
- Acceptance: Given a created directory, When the token is rotated, Then calls with the old token fail. Given a later read, When the screen loads, Then the token is not returned.
- Evidence: BE `Features/Accounts/Scim/ScimAdmin.cs` (`GET /api/v1/accounts/security-policy/scim`, `POST` and `DELETE .../scim/token`, `ManageAccountSecurity`, audit `DirectoryTokenIssued`/`DirectoryTokenRevoked`), token stored as SHA-256 only · FE Directory provisioning panel under Account security · Design none · Tests Integration `ScimProvisioningAppRoleTests` (application login), web `account-scim-section.component.test.tsx` · Real e2e none
- State: DONE — one directory per Account: turning it on needs the Enterprise plan and a Verified domain; the token is returned by the issuing call only, rotating replaces it at once and revoking ends all directory calls; a later read never carries it. Lead decisions (2026-12-30): one directory per Account, no separate name or identity-provider link; the bearer is looked up only by `/scim/v2`, by digest, in a database scope bound to that directory; rotating stays possible without the plan so that deprovisioning keeps working.

### UC-ACC-H16 Run a SCIM sync and deprovision people
- Capability: H Account-level administration integration
- Actors and permission: system (external directory calls with the bearer token); Owner and SecurityAdmin read the result.
- Preconditions: directory Active.
- Input: directory changes (create, update, deactivate).
- Output: a sync run with status Pending, Running, Completed, Failed or Cancelled and counters for users created, updated, disabled; each change applied by its owner: Identity (user), Accounts (member), Workspaces (membership). A deactivated person is suspended in the Account and loses sessions; the person is never hard-deleted.
- Main flow: 1. Directory calls the SCIM endpoint. 2. A run starts. 3. Each target owner validates and applies. 4. The run records counts and any error text.
- No-op / rejection / concurrency / retry: a repeated change is a no-op. Partial success is shown as such, with the failed items. Deprovisioning the last Owner is refused and reported. Retries are idempotent by external id.
- UI states: loading, success, partial failure, error, empty (no runs).
- Rules: accounts sections 41, 42, 71, 90, ACC-012; R-ACC-SCIM. Plan: Enterprise only; whoever builds it adds the plan capability together with the feature, and deprovisioning is never refused by a plan (H20).
- Acceptance: Given a deactivation in the directory, When the run completes, Then the member is Suspended, their sessions end, and their content stays. Given the last Owner is deactivated, When the run executes, Then that item fails and others still apply.
- Evidence: BE `/scim/v2` (ServiceProviderConfig, ResourceTypes, Schemas, Users with `userName eq` and `externalId eq`, paging, create, replace, patch, delete), `ScimRequestCommand`, functions of `062_scim.sql` · FE last change and recent errors on the panel · Design none · Tests Integration `ScimProvisioningAppRoleTests` (application login: provision, deprovision ends sessions and access, other Account and unverified domain refused, last Owner kept, seat refusal writes nobody, lost plan still removes) · Real e2e none, no run against a real directory
- State: DONE — a directory adds people of Verified domains as Member (never Owner or Admin) and deactivates them: Account and workspace memberships suspended, grants, API tokens of this Account and every session revoked, content kept, last Owner refused. Lead decisions (2026-12-30): each changing call is one sync run (Succeeded or Failed) with its counts; Groups are not offered; `userName` is the email address and cannot change; a person who belongs to another organization is refused; the person’s Identity account is not disabled (their personal account stays theirs).

### UC-ACC-H17 Set the default data region
- Capability: H Account-level administration integration
- Actors and permission: Owner, Admin; `ManageAccount`. Entitlement may apply.
- Preconditions: Account Active; target region is in the supported list.
- Input: region code, `expectedVersion`.
- Output: default region for new data changes, `AccountDefaultRegionChanged` fact, audit record. Existing data does not move.
- Main flow: 1. Admin opens Region. 2. Reads that existing data stays where it is. 3. Picks a region and confirms.
- No-op / rejection / concurrency / retry: same region is a no-op. An unsupported region is refused; the system never picks another region silently.
- UI states: loading, destructive confirmation (explains new data only), validation error, permission denied, conflict.
- Rules: accounts sections 43 to 45, 79, ACC-013; R-ACC-REGION.
- Acceptance: Given the default region EU, When set to US, Then the Account default is US and nothing existing moves. Given an unsupported code, When set, Then it fails with no change. (Workspaces carry no region field today, so the Account default is the fact their creation reads when residency lands; amended 2026-12-06.)
- Evidence: BE `GET`/`PUT /api/v1/accounts/region` (`SetAccountDefaultRegionCommand`: `ManageAccount`, supported list `AccountDataRegions`, `IExpectedVersionRequest`, no-op without version, audit `DefaultRegionChanged`) · FE Region section (current, supported list, new-data-only confirmation) · Design Acc-Region (built; fidelity not measured) · Tests Application `AccountRegionRoutesAutoJoinTests`, Domain `AccountTests`, Integration `AccountAdministrationAppRoleTests` (application login on a real Postgres) `Region_AnAdminSetsASupportedOne_AnUnsupportedOneChangesNothing_AndAMemberIsRefused`, web `account-region.interaction.component.test.tsx` · Mock e2e `frontend/e2e/mock/account-administration.mock.e2e.spec.ts`
- State: DONE — Owner and Admin set the default data region from the supported list (eu, us, ap) with the version they read; an unsupported code or a stale version changes nothing, the same region is a no-op, a Member is Forbidden; existing data does not move. Workspaces have no region column, so a new Workspace does not read the default yet (decision recorded in the Acceptance line).

### UC-ACC-H18 Manage Account-to-Workspace routes
- Capability: H Account-level administration integration
- Actors and permission: Owner, Admin; `ManageAccount`.
- Preconditions: Account Active; a linked Workspace must belong to this Account (Workspaces confirms).
- Input: route slug, Workspace id, default flag, `expectedVersion`.
- Output: route created, linked, unlinked, set or unset as default, deleted or restored; facts for each.
- Main flow: 1. Admin opens Workspaces routing. 2. Adds a route and links a Workspace. 3. Marks one route as default.
- No-op / rejection / concurrency / retry: at most one default route per Account; setting a second default moves it. An empty Workspace id is refused (`Accounts_WorkspaceRoute_InvalidWorkspaceId`). A route never creates or deletes a Workspace.
- UI states: loading, empty, validation error, permission denied, conflict, success.
- Rules: accounts sections 46, 47, ACC-014; R-ACC-ROUTE.
- Acceptance: Given two routes, When the second is made default, Then only it is default. Given a Workspace of another Account, When linked, Then it fails.
- Evidence: BE `GET /api/v1/accounts/routes`, `POST /routes`, `POST /routes/{id}/change` (`CreateAccountRouteCommand`, `ChangeAccountRouteCommand`: Link, Unlink, MakeDefault, Delete; `IAccountWorkspaceFacts` published by Workspaces confirms the Workspace belongs to the Account; one default; unique slug; audit `RouteChanged`) · FE Workspace routes section · Design Acc-Routes (built; fidelity not measured) · Tests Application `AccountRegionRoutesAutoJoinTests`, Domain `WorkspaceRouteTests`, Integration `AccountAdministrationAppRoleTests` (application login on a real Postgres) `Routes_ALinkedWorkspaceMustBelongToTheAccount_OneDefault_SlugUnique`, web `account-routes.interaction.component.test.tsx` · Mock e2e `frontend/e2e/mock/account-administration.mock.e2e.spec.ts`
- State: DONE — Owner and Admin create, link, unlink, make default and delete routes; a Workspace of another Account is refused, at most one route is the default (the second moves it), a slug is unique per Account. Known limit: the slug of a deleted route stays reserved by the unique index.

### UC-ACC-H19 Read the Account administration audit trail (enterprise baseline)
- Capability: H Account-level administration integration
- Actors and permission: Owner, SecurityAdmin; `ViewAccountAudit` (new).
- Preconditions: audit records exist.
- Input: date range, actor, action type, cursor.
- Output: who did what, to which Account object, when; secrets are never included. Retention follows the governed audit policy.
- Main flow: 1. Admin opens Audit. 2. Filters. 3. Reads the page.
- No-op / rejection / concurrency / retry: read-only; bounded pages of 50. Audit is not user-facing activity.
- UI states: loading, empty, success, permission denied, error.
- Rules: accounts sections 84, 85; R-ACC-AUDIT; reference product GitHub Enterprise audit log (Part 1).
- Acceptance: Given a rename and a role change, When the trail loads, Then both appear with actor and time. Given a Member, When opening it, Then permission denied.
- Evidence: BE `GET /api/v1/accounts/roles/activity` (`Governance.Roles.Activity`, `ListCustomRoleActivityQuery`) reads `governance.custom_role_changes`; `GET /api/v1/accounts/audit` (`Accounts.Audit.List`, `ListAccountAuditQuery`) reads `account.account_admin_changes` (append-only, RLS by Account), written in the same unit of work by rename, MFA requirement, SSO requirement, provider save/remove and domain add/verify/remove only when something changed; the summary holds names, domains and On/Off, never a client id, secret or token; filters kind, actorUserId, from, to; pages of at most 50 by `before` · FE `frontend/packages/features/account/src/web/admin/account-audit-surface.tsx`, route `/workspaces/$workspaceId/admin/audit`, mock handlers · Design `Acc-Admin-Audit` boards, `Acc-Admin-Overview` "Nhật ký kiểm toán" card · Tests `ListCustomRoleActivityHandlerTests`, `RenameAccountCommandHandlerTests`, `AccountSsoAdminTests` (no secret in the line, no line on a no-op), `RenameAccountPipelineAuthorizationTests`, `NonMemberDisclosureTests`, `account-audit.interaction.component.test.tsx`, `account-audit.unit.test.ts` · Real e2e none
- State: DONE — the audit page `/workspaces/$workspaceId/admin/audit` merges the Account trail (`Accounts.Audit.List`: rename, MFA and SSO requirement switches, provider and domain changes; filters kind, actor, time; pages of 50) with the custom-role trail (`Governance.Roles.Activity`), newest first, with area and time filters, load more, empty, loading, error and forbidden states. A Member is denied (`ListAccountAudit_MemberThroughPipeline_IsDenied`), one Account never shows another's lines (`ListAccountAudit_ShowsOnlyTheCallersAccount_AndFiltersByKind`, and the new `NonMemberDisclosureTests` read case), the rename line carries the actor's name, and no line carries a secret or is written on a no-op (`AccountSsoAdminTests`). Readers are Account Owner and Admin through `ManageAccount`; a separate `ViewAccountAudit` is not added (decision 4 of Part 4). Workspace-level changes are not in this log.

### UC-ACC-H20 Show "not entitled" apart from "not authorized"
- Capability: H Account-level administration integration
- Actors and permission: any admin.
- Preconditions: a feature is plan-gated by Billing. Today: SSO, Enterprise only (owner decision 2026-12-29); provisioning belongs to Enterprise too but does not exist yet. The audit log is in every plan; data region is not decided and is not gated.
- Input: Account id, feature key.
- Output: the UI shows "not included in your plan" with an upgrade path, separate from "you do not have permission".
- Main flow: 1. Screen asks Billing for the entitlement fact. 2. Shows the gate or the controls.
- No-op / rejection / concurrency / retry: the server rejects a write with an entitlement error that differs from the forbidden error. Billing outage fails closed for writes and shows "unknown".
- UI states: not entitled, permission denied, loading, error.
- Rules: accounts sections 80, 89, ACC-016.
- Acceptance: Given an Owner on a plan without SSO, When they open Single sign-on, Then they see "not included in your plan". Given a Member, When they open it, Then they see "no permission".
- Evidence: BE Billing capability `SSO` (`PlanCatalogSeed`, migration `AddSsoPlanLimits`), `AccountSsoPlan` asked by `SaveSsoProvider` and `SetSsoRequired`, `planIncluded` on `GetAccountSsoQuery` · FE the Single sign-on panel's notice with the way to the plans · Design none · Tests `AccountSsoAdminTests`, `AccountSsoAppRoleTests` (Free and Pro refused, Admin and Member get the permission error, downgrade, data migration), panel and mock contract tests · Real e2e none
- State: DONE — Below Enterprise the Owner sees "not included in your plan" and the server refuses, with `planReason: not_included`, a new or widened provider and turning the requirement on; Billing that cannot answer refuses the write and the read says unknown. Permission is checked first. Nothing locks anyone out: sign-in through the configured provider, reading, removing, turning the requirement off, saving a new secret or name on a working provider and revoking a member's access keep working. Domain claims are not gated (auto-join uses them too). Provisioning does not exist (H15, H16 stay BLOCKED), so it has no plan capability: whoever builds it adds the capability with the feature and asks it on create-token and enable.

# 4. Product decisions applied

Product decision (owner, 2026-10-26): Account decisions A1 to A8 are accepted. Used here: no Account deletion and no data export in this release (D05 was BLOCKED on this; the delete rule is decided 2026-11-01, README §9 decision 3, and not built); high-impact actions need recent step-up authentication (the "revoke others needs step-up" pattern is reused for D03, D04 and H09). The other items (device as session, IP and user agent, accent and sidebar) belong to Identity; job title stays a Workspaces fact (lead decision 2026-11-20).

Lead decision (2026-10-30): A new Account permission set is defined. `ManageAccount` (exists): Owner and Admin. `ManageAccountSecurity` (new): Owner and SecurityAdmin, for domains, SSO and SCIM. `ManageAccountLifecycle` (new): Owner only, for close, reopen and ownership transfer. `ViewAccountAudit` (new): Owner and SecurityAdmin. `BillingAdmin` keeps only Billing-owned actions (see [billing.md](billing.md)); it gets no other Account action.

Lead decision (2026-10-30): Any signed-in user with a confirmed email may create a Team Account and becomes its only Owner (A02). Enterprise Accounts are created by a sales-assisted flow owned by Billing, not by this context. The cap on owned Accounts per user is 10.

Lead decision (2026-10-30): Account type (Personal, Team, Enterprise) carries no permission or billing rule by itself. It is a label that Billing and Governance may read.

Lead decision (2026-10-30): The slug is unique across all Accounts, lower case, 3 to 63 characters, and cannot change after creation. Only the display name and legal name change. Generated slugs get a short random suffix on collision.

Lead decision (2026-10-30): `AccountStatus.Trialing` is not an Account lifecycle phase. Trial belongs to Billing. The status is deprecated: new code treats it as Active, and a later migration maps it to Active and removes it.

Lead decision (2026-10-30): `Account.PlanCode` is a derived summary written only by a Billing reaction, never by an Accounts command or a client. Reads of the plan go to Billing (B03).

Lead decision (2026-10-30): Suspension is a platform-operator action. Decided and built 2026-10-31 (owner): the operator is a separate account with its own sign-in scheme, signing key and database login, every action is audited; D01 and D02 are HARDENING. The audit actor shown to the customer is not decided (the trail is operator-only today).

Lead decision (2026-10-30): Closing an Account makes it and its Workspaces read-only, retains all data, pauses provisioning and integrations, and is reversible by an Owner (D03, D04). No purge happens in this release.

Lead decision (2026-10-30): Every Account administration write carries `expectedVersion` of the Account row (or of the child aggregate), and fails closed with a conflict on mismatch. Owner changes also take a row lock on the Account owner set.

Lead decision (2026-10-30): Account invitations default to 7 days and may be set from 1 to 30 days. Resend is revoke plus a new invitation. The signed-in email must equal the invited email.

Lead decision (2026-10-30): Ownership transfer promotes the target first, then optionally demotes the caller, inside one transaction, with step-up (H09). The Account always keeps at least one Owner.

Lead decision (2026-10-30): A domain is proven by a DNS TXT token (shown once, only the hash stored). Only one Account may hold a domain as Verified. Others stay Pending and see "already claimed". Auto-join adds an Account Member only, never a Workspace member.

Lead decision (2026-10-30): One Enabled IdP per Account in this release. SSO routing maps a Verified domain to that IdP. SSO and SCIM are plan-gated by Billing entitlement.

Lead decision (2026-10-30): The SCIM bearer token and the DNS token are shown once, stored only as hashes, rotatable, and never carried in events, logs or client reads. SCIM deprovisioning suspends the Account membership and ends sessions. It never hard-deletes a person.

Lead decision (2026-10-30): A region change sets the default for new data only. Migration of existing data is not offered in this release. Unsupported regions are refused.

Lead decision (2026-10-30): The active Account is a client choice carried in the route or header. The server keeps no current-Account session state, and each request is authorized by membership (F01).

Lead decision (2026-10-30): No public integration contract for Account facts is created until a stable consumer exists, except the three producer-owned public surfaces that already exist (membership facts, membership action, primary verified domain) and the lifecycle fact in D06.

Lead decision (2026-12-06): The Account lane's open points are decided. (1) Other contexts react to suspension and closure by refusing the write at the moment it starts (`IAccountStatusFacts`, D01 to D06), not through an outbox fact with consumers, Identity session limits or Integrations pausing by event. (2) The Account identity provider is OpenID Connect only in this release: validation is synchronous (a provider that validates is Active by the same save), SAML and its SSO-address and certificate fields are not built, and the plan entitlement belongs to H20; replacing a provider quotes its version. (3) The Account is the signed-in person's own (the bootstrap `accountId`); no route carries an Account id, so a person of another Account gets the identical refusal and the web shows the Forbidden screen. (4) Audit and the administration overview stay with `ManageAccount` (Owner and Admin); no `ViewAccountAudit` is added; `ManageAccountLifecycle` (Owner only) is added for close, reopen and ownership transfer. (5) The Account member list is built with the member use cases; H02 stays DEFINED. SCIM (H15, H16) is deferred until the web app is complete and needs its own authentication-scheme design: BLOCKED.

# 5. Canonical updates required

Text for `docs/product/accounts.md` (and Governance where noted) to absorb.

- **R-ACC-PERM.** Account administration actions are `ManageAccount` (Owner, Admin), `ManageAccountSecurity` (Owner, SecurityAdmin), `ManageAccountLifecycle` (Owner only, step-up), `ViewAccountAudit` (Owner, SecurityAdmin). Workspace roles never satisfy them. Add the matrix to the Governance Account baseline.
- **R-ACC-CREATE.** A signed-in user with a confirmed email may create a Team Account and becomes its only Owner. At most 10 owned Accounts per user. Enterprise Accounts are created through the Billing sales flow.
- **R-ACC-SLUG.** The Account slug is globally unique, lower case, 3 to 63 characters, immutable. A conflict is reported on the slug field only.
- **R-ACC-PLAN.** `PlanCode` and `Trialing` are derived and deprecated; Billing is the only commercial writer. Accounts exposes no plan command.
- **R-ACC-LIFE.** Writes to an Account and its children are refused when the Account is Suspended or Closed. Exceptions: lift a suspension, reopen a closed Account, and reads. Suspension is by platform operator; closure and reopening by an Owner with step-up. Other contexts react through a published fact (ACC-005).
- **R-ACC-CONC.** Every Account admin write carries an expected version and fails closed on mismatch. Owner-set changes are serialized.
- **R-ACC-OWNER.** At least one active Owner at all times. Transfer promotes before it demotes, in one transaction, with step-up and an audit record.
- **R-ACC-INVITE.** Invitation expiry defaults to 7 days (1 to 30). The accepting email must match. Revoked, expired and used tokens all return the same generic message.
- **R-ACC-DOMAIN.** Verification by DNS TXT token (hash stored). One Verified holder per domain. Pending and Rejected never route or auto-join. Auto-join adds an Account Member only.
- **R-ACC-SSO.** One Enabled IdP per Account. Routing maps one Verified domain to at most one Enabled IdP. Local save and provider validation are separate states. SSO is part of the Enterprise plan only; a plan never blocks sign-in, removal or turning the requirement off.
- **R-ACC-SCIM.** Directory token shown once, hashed, rotatable. Each change is applied by the target owner. Deprovisioning suspends and ends sessions; it never deletes the person. Run status is Pending, Running, Completed, Failed or Cancelled, with partial failure listed.
- **R-ACC-REGION.** Default region is for new data only. Unsupported regions are refused. No silent substitution.
- **R-ACC-ROUTE.** Route slugs are unique per Account; at most one default; a linked Workspace must belong to the Account; routes never create or delete Workspaces.
- **R-ACC-AUDIT.** Every Account admin write and the lifecycle facts produce a governed audit record readable by Owner and SecurityAdmin; secrets are never recorded.
- **R-ACC-SWITCH.** Active Account is a client choice in route or header; server authorizes by membership; the client discards all Account-scoped state on change.
- **R-ACC-DELETE.** Account deletion and data export are out of scope until a retention and legal decision exists (owner decision 48, A8).

# 6. Not covered

| Product-doc section | Reason |
|---|---|
| Sections 1 to 3, 6, 8, 9 (mission, boundary, identity, source evidence) | Context statements, exercised through A01, E01 and Part 5 rules, no separate behaviour. |
| Section 10, Account type | A decision only (Part 4): the type carries no rule. Reachable through A01, A02. |
| Section 11 and 53, lifecycle states `Trialing` | Deprecated by Part 4. No use case drives it. |
| Sections 17 to 19, delete and restore | D05, out of scope (owner decision 2026-12-13). |
| Section 50 to 52 and 99, Billing relation | B03, H20 and R-ACC-PLAN. Billing owns the behaviour: [billing.md](billing.md). |
| Section 60, Integrations classification | Routing of ownership only; generic providers are in `automation-integrations.md`. |
| Sections 61 and 91, Analytics | Derived by Analytics, see `analytics.md`; no Accounts action. |
| Sections 62 and 63, Account facts | Domain events exist; public contracts only for D06 and the three existing surfaces (Part 4). Per-fact catalogs belong to a contract change when consumers exist. |
| Section 92, service extraction | Architecture topic, not a user-visible use case. |
| Sections 93 to 98, change-impact lists | Review checklists, applied when a use case changes; see `review_on` in front matter. |
| Sections 100 to 105, checklists and the final rule | Each checkbox maps to acceptance lines above: identity (A01, E01), lifecycle (D), member and owner (H07 to H09), domain and IdP (H10 to H14), region (H17), deletion (D05). |
| Region migration of existing data (sections 44, 45, 98) | Decided out of scope (Part 4); no use case. |
| UC-ACC-D05 Delete and restore an Account | Out of scope (owner decision 2026-12-13, register 15). Listed here so the id is not dropped; not counted. |
| Org-wide 2FA or session policy | Identity and Governance own them. |
| Account member bulk import and export | Not required by the product doc; revisit with SCIM (H16). |


## Lane decisions

- 2026-12-13 UC-ACC-A02, A03: the three rows of a new Account (Account, Owner member, Account grant) are written by one owner-defined database function instead of a widened policy, because a new Account has no grant for any policy to test, and the function takes the person from the request, checks the confirmed email, serializes the person's creates on their user row so the limit of 10 owned Accounts cannot be passed by a race, and leaves the slug to the unique index.
- 2026-12-13 UC-ACC-A02: the limit counts Accounts the person owns while they exist (closed included, deleted not) as R-ACC-CREATE says, not Accounts the person only belongs to; a creation writes no audit row because the Account has no history yet and no domain event has a consumer.

- 2026-12-13 UC-ACC-B02: a membership that is Suspended is not listed (the Account row and the member row are hidden from a suspended grant by the database, and no widening was made), while an Account that is itself suspended or closed is listed with its status; the page shows the slug and the role but not the workspace and people counts of the board, because the bounded read is of the caller's own memberships only and a count per row would be an unbounded second read.
- 2026-12-13 UC-ACC-H02: the list is filtered and paged on the server over the Account directory, with an offset cursor; a keyset cursor is not worth it for a list that changes by a few people a day. Removed people are never listed, so the status filter offers Active and Suspended only.
- 2026-12-13 UC-ACC-C02: the legal name is its own write (`PUT /accounts/legal-name`) with its own version check, as the use case names, and the General screen sends the name first and the legal name with the version after it, so a second person saving in between gets the stale-version answer instead of being overwritten; a closed Account refuses it with the same rule as the rename, because a legal name carries no meaning that a closed Account could still need to change.
- 2026-12-13 UC-ACC-H09: the emails to the new and the previous Owner are not sent in this change: the Accounts context has no email port yet (the invitation email of H03 waits for the same one), and the transfer itself is audited with both people named. Keeping Owner is an explicit choice in the confirmation and is off by default, so the default outcome is the one the use case names (one new Owner, the caller becomes Admin).
- 2026-12-13 UC-ACC-B03: owner decision row 16 (point 8) shows the label to the Account Owner and Admin only, "through the existing Billing read". The existing workspace plan read needs `ViewBilling` on a workspace, which the Owner holds and an Account Admin does not, and an Account in the list has no workspace to name. So Billing gets a thin Account-level read that reuses the same plan resolution (`BillingPlanResolver`, so no new rule and no `Account.PlanCode`) behind `ManageAccount`, the permission the Account Owner and Admin already hold; it returns the code, name and tier only (no price, limit or subscription state). It adds no Billing permission and does not change the Billing plan page or its `ViewBilling` check. The label sits in the Plan column of Acc-List (hidden on tablet and phone, as on the board); the column appears only for a person who is Owner or Admin of some listed Account, an Account without an answer has an empty cell, and the Enterprise tier takes the accent tag of the board. The board's Account name line ("3 workspace · 142 người") and the label beside the name in the administration header are not part of this change.
- 2026-12-13 UC-ACC-F01, G03: owner decision row 16 of the use-case README replaces decision 3 of 2026-12-06 ("no route carries an Account id"): the person's Account is still named by the client in `X-Account-Id` and no route carries it, but it is no longer only the bootstrap Account. The choice lives on the client: a person's last chosen Account in `localStorage` per person, checked against the server (`GET /api/v1/accounts/current` naming it) before it is used and again after a reload; a choice that no longer holds is forgotten and the default applies. The default is unchanged: sign-in bootstrap still picks the default Workspace's Account, then an owned Account by name, then any, and ignores the header, so every sign-in lands in the same Account. The server keeps no "current Account" and gained no endpoint. A switch is a whole-tree remount (the loading screen shows for one commit) that sends the person to `/home`, because a workspace route of the old Account must not outlive it. The switcher is a group of the system rail settings menu, beside Administration, which depends on the Account in use, and is hidden for a person in one Account; the board draws a popover with "See all accounts" and "Create team account", of which only "See all accounts" is built here (the create entry belongs to the create dialog of the list page). The board also shows the number of workspaces and people per Account and a Guest role, which the bounded list read does not carry (lane decision of B02), so the second line shows the role and the status only. The Open button of Acc-List is disabled on the Account in use and reads "In use" there.
- 2026-12-13 UC-ACC-A02, A03, B02, F01, G03: not built because they turn the signed-in person's one bootstrap Account (decision 3 of 2026-12-06) into several Accounts per person, which changes sign-in bootstrap, billing per Account and onboarding and needs the owner's yes; the boards exist (Acc-Create with its slug-taken, invalid and denied variants, Acc-List with loading, empty and error, Acc-Switcher), so the build order once the owner agrees is B02 (the list, one bounded database read of the caller's own memberships), A02 with A03 (the create command, the cap of 10, the verified-email check, a bounded entry function for the new Account, the slug conflict on the slug field only), then F01 (the switcher and the `X-Account-Id` choice) and G03 (the teardown list per store and channel) together.
- 2026-12-13 UC-ACC-B03: not built because the only plan read in Billing needs `ViewBilling` on a workspace while this use case shows the label to every Account member, so it needs a Billing read of the plan name for an Account member (the stricter answer: nothing is shown without one) and a place for the label on the drawn Account screens.
- 2026-12-13 UC-ACC-D05: the owner took it out of scope for this release (register 15, point 7); if it is built later, export comes before delete. Earlier note, now closed: not built because the delete rule (workspaces go with the Account, a 30-day window, a purge job, an audit fact) still has no export-before-delete decision, no purge across the other contexts and no drawn board, and R-ACC-DELETE keeps deletion out of this release; the build order once decided is the board, the Owner-only command with a step-up proof as for close, the purge job per context, then the restore.
- 2026-12-13 UC-ACC-H20: not built because it needs Billing's "not entitled" code, which is still IMPLEMENTING in Billing (UC-BIL-T03, with an owner question on codes and copy), and no board draws the gate; the build order is the Billing contract and its distinct error code, a board for the gate on Single sign-on, Region and Audit, then the Account screens, failing closed to "unknown" when Billing cannot answer.
