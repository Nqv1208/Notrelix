---
document_id: WRK-UC-GOVERNANCE
document_type: workstream-use-case-catalog
status: active
owner: engineering-delivery
applies_to:
  - governance
  - authorization
  - resource-access
  - guests
  - share-links
  - security-audit
  - api-tokens
  - admin-plane
evidence:
  - docs/product/governance.md
  - docs/workstreams/teams/workspace-governance.md
  - docs/workstreams/executions/workspace-governance/workspace-governance.spec.md
  - docs/workstreams/use-cases/README.md
  - backend/src/Notrelix.API/Endpoints/Governance
  - backend/src/Notrelix.API/Endpoints/Admin
  - backend/src/Notrelix.Application/Features/Governance
  - frontend/packages/features/governance
review_on:
  - capability-state-change
  - product-semantic-change
  - permission-vocabulary-change
  - share-link-change
  - audit-semantics-change
---

# Use cases: Governance

This file lists every use case of the Governance context, grouped by the capabilities of the [Workspace & Governance team spec](../teams/workspace-governance.md). Product meaning is in [Governance](../../product/governance.md). Workspace membership, invitations, Teams and Spaces are in [Workspaces use cases](workspaces.md) and are linked, not repeated. The rules of this catalog are in the [catalog README](README.md).

Scope note. The Governance API surface is small: `Endpoints/Governance` holds resource permissions and share links; `Endpoints/Admin` holds outbox diagnostics for the platform operator. The API-token endpoints sit under the Identity folder and are covered here as governance credentials. The "admin plane" of the roadmap (workspace and account administration) is not built and its owner decisions are pending, so its use cases are BLOCKED.

# 1. Assessment

## 1.1 Capabilities

Capability letters follow the Governance list of the team spec, in order.

| Letter | Capability | Use cases | DEFINED | IMPLEMENTING | INTEGRATING | HARDENING | DONE | BLOCKED |
|---|---|---|---|---|---|---|---|---|
| A | WG-GOV resource/action model | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| B | Built-in roles | 5 | 0 | 0 | 0 | 0 | 5 | 0 |
| C | Custom roles | 6 | 0 | 0 | 0 | 0 | 6 | 0 |
| D | Permission assignment | 13 | 0 | 0 | 0 | 0 | 13 | 0 |
| E | Effective permission evaluation | 13 | 0 | 0 | 0 | 0 | 13 | 0 |
| F | Protected operation integration | 5 | 0 | 0 | 0 | 0 | 5 | 0 |
| G | Share-link lifecycle and policy | 10 | 0 | 0 | 0 | 0 | 10 | 0 |
| H | Governance administration UI | 14 | 0 | 0 | 0 | 0 | 14 | 0 |
| I | Architecture coverage for resource kinds and actions | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
|  | Total | 72 | 0 | 0 | 0 | 0 | 72 | 0 |

The DONE count is in the table above; each Evidence line names its proof. The execution pack certifies Governance parts as VERIFIED or PARTIALLY_VERIFIED on a base commit (certification (removed; see git history), records P2B-CERT-004 to P2B-CERT-016); that is backend proof only.

## 1.2 The most important gaps

State of 2026-12-06, after the Governance lanes.

1. Share links: Pages create, list and turn links off from the Share dialog, and a public Page link opens for a visitor (owner decision 2026-12-06). Board links stay server-only and no anonymous Board visitor exists (UC-GOV-G03, decided 2026-12-11, register 8: anonymous read-only visitor, Pages only). Link rotation is built; a link password is out of scope (UC-GOV-G05, owner decision 2026-12-13).
2. The workspace sharing policy is enforced when a link is created and is a switch on the Sharing and security page (UC-GOV-G06, DONE). A guest-invite switch for the whole workspace is enforced on the server (UC-GOV-G10, HARDENING); its share-dialog state is not checked yet.
3. Custom roles are built end to end: create, change, archive, assign and list (UC-GOV-C01 to C06, DONE).
4. The audit log is built end to end: a read API with filters, an audit row per read, the Audit log screen for Owner and Admin and the Owner's CSV export, itself audited (UC-GOV-H02, H03, H04). Audit rows are written for grants, revokes, share-link create and disable, API-token issue and revoke, and Board access changes; role change, member lifecycle and sharing-policy change are not all covered, and denied attempts are not audited (UC-GOV-F04, F05).
5. API tokens have a screen, scopes chosen at issue, a paged list and audit rows (UC-GOV-H05 to H07, DONE). A workspace cap shorter than 365 days is set by the Owner on the API tokens section and flags older, longer tokens in the list (UC-GOV-H08, DONE).
6. Grant and revoke carry an expected version and a repeated revoke is a safe no-op (UC-GOV-D03, D04, DONE).
7. Expiry of a resource entry (GOV-031) is removed from scope by the owner decision of 2026-12-11 (register 11; UC-GOV-D12); `guestDefaultExpiryDays` stays unused. The 90-day retention of Board access changes is decided the same day (UC-GOV-D11, IMPLEMENTING); its sweep is built and on by default, with the gaps listed in its block.
8. The admin plane is built from the nine AD-1 decisions of 2026-12-11 (register 10): the workspace setup frame is the console shell (UC-GOV-H13, H14, H09, DONE).
9. Real end-to-end proof: the Board grant, change and revoke journey, one Guest read check, Page sharing (`documents-permissions.real.e2e.spec.ts`) and the API-token journey run against the real backend. Team grants, invitations and the Sharing and security page have none, and the Guest spec still accepts 403 or 404 for a hidden Board where README section 7 demands the identical NotFound.

## 1.3 Defects in shipped code

| Defect | Status | Where |
|---|---|---|
| Share-link create ignored the policy, the level, returned the token hash and wrote no audit row | Fixed: policy enforced, level honoured, no token or hash in the response, audit row, 90-day maximum, expiry refusals answer 422 | `.../ShareLinks/Commands/CreateShareLink/CreateShareLinkCommand.cs` |
| Share-link disable was authorized as `ManageWorkspace` and wrote no audit row | Fixed: authorized like create, audited | `.../ShareLinks/Commands/DisableShareLink/DisableShareLinkCommand.cs` |
| Grant endpoint accepts `ExpiresAt` in the API contract but the validator always rejects it | Open: the field is dead on the wire; expiry was removed from scope 2026-12-11 (UC-GOV-D12) | `.../GrantResourcePermission/GrantResourcePermissionCommandValidator.cs` |
| Grant and revoke carried no expected version; a repeated revoke gave NotFound | Fixed (UC-GOV-D03, D04) | `GrantResourcePermissionCommand.cs`, `RevokeResourcePermissionCommand.cs` |
| Permission list was unbounded | Fixed: 500-entry cap tested (UC-GOV-D05) | `.../Queries/GetResourcePermissions/GetResourcePermissionsQuery.cs` |
| `features/governance` held routes with no backend | Fixed for roles (used by the Board Share dialog and the roles screens); `governance.service.ts` is still not imported outside its package index | `frontend/packages/features/governance/src/core/api/governance.service.ts` |
| Dead Domain types: `CustomRole` is now used; `MemberRoleAssignment`, `PermissionTemplate`, `FieldPermission`, `GuestAccessPolicy`, `ResourcePolicy`, `SharingPolicy` have no Application use case | Open for the rest (L11, L15) | `backend/src/Notrelix.Domain/Governance` |
| Audit service filled no subject, before or after fields and no correlation id | Fixed: it writes subject, before, after and the correlation id | `backend/src/Notrelix.Infrastructure/Auditing/AuditService.cs` |
| The 90-day retention of `resource_access_changes` had no purge job in source | Fixed (UC-GOV-D11, DONE): the sweep is indexed on occurred_at and writes one entry per workspace | `backend/src/Notrelix.Infrastructure/Data/Authz/EfResourceAccessChangeReader.cs` |
| Realtime authorization was checked at subscribe time only | Fixed: revoke while connected is tested (UC-GOV-E09) | `backend/src/Notrelix.API/Realtime/RealtimeAuthorization.cs` |
| Real spec accepts 403 or 404 for a hidden Board where README section 7 demands identical NotFound | Open | `frontend/e2e/real/guest-permission.real.e2e.spec.ts` |
| A person of the same Account who is not a Workspace member got Forbidden for an existing resource and NotFound for a made-up id | Fixed: the policy engine answers the identical NotFound; evidence `NonMemberDisclosureTests` on PostgreSQL, `AccessPolicyEngineCharacterizationTests`, `RealtimeSubscriptionAuthorizationTests` | `backend/src/Notrelix.Application/Features/Governance/Authorization/AccessPolicyEngine.cs` |
| The Sharing and security page and Space and Team extras ran only against mock handlers in e2e | Open for Team grants and the page; the Board and Page sharing journeys have real specs | `frontend/apps/web/src/routes/workspaces/$workspaceId/security.tsx` |
| API tokens: unbounded list, no expiry required, no audit | Fixed: paged list, expiry required (365-day cap), audit rows | `backend/src/Notrelix.Application/Features/Identity/ApiTokens` |

## 1.4 Enterprise baseline

Leaders compared: Atlassian (organization audit log), Asana (roles and admin console), Notion (sharing and audit log), Slack (audit logs API), GitHub (token policy). Sources: [Atlassian audit log export](https://support.atlassian.com/security-and-access-policies/docs/export-audit-logs/), [Atlassian view audit log](https://support.atlassian.com/security-and-access-policies/docs/view-audit-log-activities/), [Asana custom roles](https://help.asana.com/s/article/role-based-access-control-with-custom-roles), [Asana permissions management add-on](https://help.asana.com/s/article/permissions-management-add-on), [Notion sharing and permissions](https://www.notion.com/help/sharing-and-permissions), [Notion audit log](https://Notion.com/help/audit-log), [Slack audit logs API](https://docs.slack.dev/tools/java-slack-sdk/guides/audit-logs-api), [GitHub token policy](https://docs.github.com/en/organizations/managing-programmatic-access-to-your-organization/setting-a-personal-access-token-policy-for-your-organization).

| Capability of the leaders | Notrelix today | Use case |
|---|---|---|
| Admin-read audit log with filters and CSV export, limited window (Atlassian: 180 days, 10,000 rows), read-only, Enterprise tier (Notion, Slack) | Rows written and readable by Owner and Admin on a screen with filters; Owner-only CSV export of at most 10,000 rows from 365 days | UC-GOV-H02, H03, H04 (enterprise baseline) |
| Custom roles built on standard roles, set in the admin console (Asana Enterprise) | Domain only | UC-GOV-C01 to C06 |
| Guest controls: admins may block guest invites, restrict by domain, auto-remove idle guests (Notion, Asana) | Guest invite switch enforced on the server (UC-GOV-G10, hardening); company domain and guest count shown; no auto-removal | UC-GOV-G10 (enterprise baseline) |
| Org-level control of public links (Asana, Notion) | Policy flag stored, not enforced | UC-GOV-G06 |
| List of active public links per resource with revoke | Pages: list with expiry, create and turn off in the Share dialog; Boards: server only | UC-GOV-G04 (enterprise baseline) |
| Token policy: maximum lifetime, per workspace (GitHub) | Owner sets the cap on a screen; tokens above it are flagged | UC-GOV-H08 (enterprise baseline) |
| Audit of the audit: reads and exports are logged | Reads are logged (one row per actor per five minutes); every export writes its own row and fails closed | UC-GOV-H04 |
| Security events and denied attempts recorded for sensitive actions | None | UC-GOV-F05 (enterprise baseline) |

# 2. Index

Letter to capability map (Governance list of the team spec, in order): A resource/action model; B built-in roles; C custom roles; D permission assignment; E effective permission evaluation; F protected operation integration; G share-link lifecycle and policy; H governance administration UI (it also holds audit, API tokens and the admin plane); I architecture coverage for resource kinds and actions. Guests and policies sit under D and G. Columns BE, FE, Design and Real e2e say Yes, Part or No.

| ID | Use case | Capability | Actors | BE | FE | Design | Real e2e | State | Gap |
|---|---|---|---|---|---|---|---|---|---|
| UC-GOV-A01 | Admit a protected resource kind with its action vocabulary | A | Developer of an owning context | Yes | No | No | No | DONE | DONE (gov-implementing PR): a new kind literal fails the admission test until it is admitted |
| UC-GOV-A02 | Resolve a resource's kind, workspace and owner from its id | A | Application pipeline (system) | Yes | No | No | Part | DONE | DONE (gov-hardening PR): app-role proof that another workspace's resource answers like an unknown id |
| UC-GOV-A03 | Classify every permission action in the role baseline | A | Developer | Yes | No | No | No | DONE | DONE (gov-implementing PR): a rename or removal of a stored action name fails the pin test until its migration exists |
| UC-GOV-B01 | Decide a workspace action from the built-in role baseline | B | Server (every protected request) | Yes | Part | Part | Yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-GOV-B02 | Decide an account-scoped action from the account role | B | Server | Yes | No | No | No | DONE | DONE (PR #881): proven through the pipeline on Postgres |
| UC-GOV-B03 | Keep Owner-only actions Owner-only (Admin never silently becomes Owner) | B | Workspace Owner; Admin is denied | Yes | Yes | Part | No | DONE | owner check and a real e2e of the denied path |
| UC-GOV-B04 | A Guest does not enumerate the workspace | B | Guest | Yes | Yes | Yes | Yes | DONE | tests and owner check |
| UC-GOV-B05 | A Guest's resource level is capped at Viewer | B | Guest; Board or Page manager who shares | Yes | Yes | Yes | No | DONE | owner check; the Share dialog's disabled option has no unit test |
| UC-GOV-C01 | Create a custom role (enterprise baseline) | C | Account Owner, Admin | Yes | Yes | Gov-Roles-Edit-1, Gov-Roles-Edit-2, Gov-Roles-Edit-3 | No | DONE | Owner check. Action rows show the name only: the catalog has no per-action description. |
| UC-GOV-C02 | Change a custom role's name or actions | C | Account Owner, Admin | Yes | Yes | Gov-Roles-Edit-1, Gov-Roles-Edit-2, Gov-Roles-Edit-3 | No | DONE | Owner check. A 412 offers the latest version instead of the merge view on Gov-Roles-Edit-2; the header names no last editor: the API does not return it. Each workspace's holders are on the role's "Workspace đang dùng" tab (`GET /api/v1/accounts/roles/{roleId}/usage`). |
| UC-GOV-C03 | Archive a custom role that has assignments | C | Account Owner, Admin | Yes | Yes | Gov-Roles-Archive-1, Gov-Roles-Archive-2 | No | DONE | Owner check. The dialog names the people count, not each holder or workspace: the role list returns only the count. No reactivate: the API has no endpoint for it. A frozen plan closes archiving in the UI (Gov-Roles-Frozen) while the server still allows it. |
| UC-GOV-C04 | Assign a custom role to a workspace member | C | Workspace Owner | Yes | Part | Gov-Roles-Assign, Gov-Roles-Guest-Seat, Gov-Roles-Profile | No | DONE | The member row's role menu gives a custom role and confirms one person's gains and losses; a frozen plan lists the roles but locks them. "Give a role to several people" picks people (Owner and current holders dimmed with the reason), confirms each person's gains and losses with a Down-from-Admin badge and a seat confirmation for a Guest, and reports each person's outcome; each person is written on their own. People are chosen inside the dialog rather than by ticking table rows. A Guest moved onto a Member-based role sees the seat count from the billing capabilities (MEMBER_SEAT), must tick a confirmation, is refused at once when no seat is left (with the ways out), and on a seat lost while confirming gets the confirmation unticked and the count read again (Gov-Roles-Guest-Seat). A member's "Roles and profile" sheet (from the row's menu) shows the built-in role and the custom role replacing it as two blocks told apart by label and icon, or says plainly there is none, with Change role and Remove custom role going through the same confirmations (Gov-Roles-Profile). The assigned-on/by line and the other-workspaces block wait for data the API does not return yet. The board share dialog labels each person with their workspace role, "Built-in · X" or "Custom · Y" (custom only for a workspace Owner or Admin, who may read them), with a legend; the per-person notes on what a role takes away on that board are not drawn yet. |
| UC-GOV-C05 | Remove a custom role from a member | C | Workspace Owner | Yes | Yes | Gov-Roles-Assign | No | DONE | From the member row menu or by choosing their own built-in role; the dialog shows what they regain. |
| UC-GOV-C06 | List roles and the permission catalog | C | Account and workspace Owner, Admin | Yes | Yes | Gov-Roles-List, Gov-Roles-States-1, Gov-Roles-States-2, Gov-Roles-Usage, Gov-Roles-Frozen | No | DONE | Owner check. Built-in rows show the workspace count only and have no Workspaces-in-use tab: the API has no people count per built-in role. |
| UC-GOV-D01 | Give a workspace member access to a Board or Page | D | Board or Page manager | Yes | Yes | Yes | Yes | DONE | set DONE by the foundation finish lane pull request, see the Evidence line |
| UC-GOV-D02 | Give a Team access to a Board or Page | D | Board or Page manager | Yes | Yes | Yes | Part | DONE | DONE (this PR, lead decision L16): Team rows in the Board Share picker and the phone sheet; a foreign, archived or unknown Team is 422; Page dialog unchanged |
| UC-GOV-D03 | Change the level of an existing grant | D | Board or Page manager | Yes | Yes | Yes | Yes | DONE | set DONE by the foundation finish lane pull request, see the Evidence line |
| UC-GOV-D04 | Remove someone's access to a Board or Page | D | Board or Page manager | Yes | Yes | Yes | Yes | DONE | set DONE by the foundation finish lane pull request, see the Evidence line |
| UC-GOV-D05 | List who holds explicit access on a resource | D | Board or Page manager | Yes | Part | Yes | No | DONE | DONE (gov-hardening PR): revoked rows, order and the 500-entry cap now have Integration tests |
| UC-GOV-D06 | Refuse an unsafe grant | D | Board or Page manager | Yes | Yes | No | No | DONE | DONE (gov-implementing PR): every refusal is named in both Share dialogs (vi, en) |
| UC-GOV-D07 | Invite a Guest to one resource | D | Board or Page manager; Workspace Owner or Admin may invite | Yes | Yes | Yes | No | DONE | DONE (gov-hardening PR): the Governance side of the handshake is tested |
| UC-GOV-D08 | A Guest reaches only what was shared with them | D | Guest | Yes | Part | Part | Part | DONE | DONE (gov-hardening PR): list, read-by-id, search and My Work for a Guest are proven by existing suites |
| UC-GOV-D09 | Make a Board Private and see who loses it | D | Board manager | Yes | Yes | Yes | No | DONE | DONE (gov-hardening PR): Integration suite run and passing; web confirmation covered |
| UC-GOV-D10 | Read the sharing and access summary of a Board | D | Anyone who can read the Board | Yes | Yes | Yes | Part | DONE | DONE (gov-hardening PR): Integration suite run and passing; non-manager counts-only proven |
| UC-GOV-D13 | Explicit permission rules with priority and time window | D | Workspace Owner (future API) | Part | No | Yes | No | DONE | DONE (gov-leftovers PR): the evaluation order of stored rules is built and tested; creating a rule by API or screen is out of scope (Lead decision L15). |
| UC-GOV-D11 | Keep a 90-day log of Board access changes | D | Board manager reads; system writes | Yes | Yes | Yes | No | DONE | DONE (gov-retention PR): the sweep is on by default, indexed on occurred_at, and writes one `AccessChangeLogPruned` entry per workspace into that workspace's own audit log |
| UC-GOV-D15 | Share a Page | D | Page manager | Yes | Yes | No | No | DONE | DONE (gov-implementing PR): level choice (View default), Governance contract, refusal sentences |
| UC-GOV-E01 | Decide a Board or Page action in the fixed order | E | Server | Yes | Part | No | Yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-GOV-E02 | Space-derived access | E | Server | Yes | Yes | Yes | No | DONE | DONE (gov-hardening PR): unknown Space closure denies, named by a test |
| UC-GOV-E03 | A Team is an evaluated subject | E | Server | Yes | Yes | No | No | DONE | DONE (gov-implementing PR): Integration proof of Team removal and archive; Team picker is on the Share dialog |
| UC-GOV-E04 | Board child resources are authorized through their Board | E | Server | Yes | Part | No | Yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-GOV-E05 | Collections return what a single read would allow | E | Server | Yes | Yes | No | Yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-GOV-E06 | Return the same NotFound to people without access | E | Server | Yes | Part | No | Yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-GOV-E07 | Fail closed when facts are missing, stale or unavailable | E | Server | Yes | No | No | No | DONE | DONE (gov-implementing PR): HTTP-level fault injection: outage denies, trace id returned, handler never runs |
| UC-GOV-E08 | Permission-sensitive cache carries scope and version | E | Server | Part | No | No | No | DONE | DONE (gov-implementing PR): no decision-path cache (pinned); revoke effective on the next read |
| UC-GOV-E09 | Realtime access ends when authority ends | E | Connected user | Part | No | No | No | DONE | DONE (gov-implementing PR): revoked board stream ends and later events are dropped; client shows the lost state |
| UC-GOV-E10 | Export, search and analytics keep source authorization | E | Any reader | Part | No | Yes | No | DONE | DONE (gov-leftovers PR): board export requests are audited; the audit-log export and the chat export already were; Guests are refused. |
| UC-GOV-E11 | Entitlement and permission stay separate | E | Server | Yes | No | No | No | DONE | DONE (gov-implementing PR): both gates required: four-case matrix, red without the subscription guard |
| UC-GOV-E12 | Show permission state in the UI as a projection of the server | E | Any user | Yes | Yes | Part | No | DONE | DONE (gov-hardening PR): server read wins over a local Manager flag; forbidden state is in the axe-scanned feedback surface |
| UC-GOV-E13 | Explain why a person can or cannot do an action | E | Workspace Owner, Admin | Yes | Part | Gov-Roles-Why | No | DONE | DONE (gov-hardening PR): loading, error and permission-denied states drawn and tested |
| UC-GOV-F01 | Declare the resource and action on every request | F | Developer | Yes | No | No | n/a | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-GOV-F02 | Authorize background and system actions explicitly | F | System, Automation, Integration principal | Yes | No | No | No | DONE | DONE (gov-implementing PR): consumer without tenant context fails closed; automation acts as its executor |
| UC-GOV-F03 | Record audit evidence for permission grant and revoke | F | System | Yes | No | No | No | DONE | DONE (gov-hardening PR): grant row fields, the no-op and the failed change have Integration assertions |
| UC-GOV-F04 | Audit every high-impact governance and administration change | F | System | Part | No | No | No | DONE | DONE (gov-invite-audit PR #944, merged green on develop): workspace invitation create, cancel and accept rows added and proven on the application role (`WorkspaceChangeActorAppRoleTests`), plus the earlier member, role, space, team, ownership, lifecycle and sharing-policy rows. Audit-log read and export are UC-GOV-H02 and H03 by coordinator decision. |
| UC-GOV-F05 | Audit denied attempts on security-sensitive actions | F | System | Yes | No | No | No | DONE | DONE (gov-denied-audit PR): the pipeline records a Denied row for the governed set (L4) in its own transaction on the application role; a non-member writes nothing; one row per actor, action and workspace per 5 minutes; Integration `DeniedAttemptAuditAppRoleTests` (4 pass) |
| UC-GOV-G01 | Create a share link for a Board or Page | G | Board or Page sharer | Part | Part | Part | No | DONE | DONE (gov-implementing PR): 90-day maximum, no idempotency key, expiry refusals 422 (L20); Page dialog creates |
| UC-GOV-G02 | Revoke (disable) a share link | G | Board or Page sharer, workspace Owner | Yes | Part | Part | No | DONE | DONE for Pages (this PR, lead decision L17): Share-dialog public link section turns a link off after a confirmation. Board part: BLOCKED until UC-GOV-G03 (Board links stay server-only) |
| UC-GOV-G03 | A visitor opens a resource through a share link | G | Anonymous or signed-in visitor | Yes | Yes | Yes | No | DONE | DONE (gov-leftovers PR): the Pages public link (UC-DCT-A15) is the delivery; Board links stay out of scope by owner decision. |
| UC-GOV-G04 | List the share links of a resource | G | Board or Page sharer | Yes | Part | Part | No | DONE | DONE for Pages (this PR, lead decision L17): open links with expiry in the Share dialog; the list route also serves Boards, with no Board screen until UC-GOV-G03 |
| UC-GOV-G05 | Link expiry and rotation | G | Link sharer | Yes | Yes | No | No | DONE | Expiry is decided and built (UC-DCT-A15). Rotation, decided 2026-12-13 (no password): Rotate on the Page Share dialog replaces the token at once, the old link answers 404, an audit row is written. Proved on the application role and the anonymous page scope. The Rotate control follows the Turn off control because `Final-Share` draws no rotate action. |
| UC-GOV-G06 | Turn share links off for the whole workspace | G | Workspace Owner, Admin | Part | Yes | Yes | No | DONE | DONE (gov-hardening PR): switch, 412 conflict, read-only and write proven at page level |
| UC-GOV-G07 | Show the sharing policy inside the resource Share dialog | G | Board or Page sharer | Yes | Yes | Yes | No | DONE | DONE (gov-hardening PR): policy line tested in the surface and in the host |
| UC-GOV-G08 | Copy the resource address (a locator, not a share link) | G | Any viewer | Yes | Yes | Yes | No | DONE | DONE (gov-hardening PR): copied locator and failure tested |
| UC-GOV-G09 | Sharing is never transitive | G | Server | Part | No | No | No | DONE | DONE (gov-denied-audit PR): `DocumentsBoardEmbedAppRoleTests` (3 pass on current behaviour) pins that a page share never opens an embedded Board, for an Editor Member and a Viewer Guest; no transitive path found |
| UC-GOV-G10 | Allow or stop guest invitations for the workspace (enterprise baseline) | G | Workspace Owner, Admin | Yes | Yes | Yes | No | DONE | DONE (gov-leftovers PR): the switch, the refusals and the audit are proven server-side; the share dialog shows the refusal with who can switch it on, after the attempt. |
| UC-GOV-H01 | View Sharing and security of the workspace | H | Workspace Owner, Admin | Yes | Yes | Yes | No | DONE | DONE (gov-hardening PR): page-level test of the figures and the Member refusal |
| UC-GOV-H02 | View the audit log of a workspace | H | Workspace Owner, Admin | Yes | Yes | Part | No | DONE | DONE (gov-audit PR): the Audit log section of the workspace setup frame, with person, result and period filters, paging and the loading, empty, no-match, error and forbidden states |
| UC-GOV-H03 | Export the audit log | H | Workspace Owner | Yes | Yes | Part | No | DONE | DONE (gov-audit PR): Owner-only CSV of at most 10,000 rows from the last 365 days; a larger match is refused so the Owner narrows it; the export is audited |
| UC-GOV-H04 | Audit reads of the audit log | H | System | Yes | No | No | No | DONE | DONE (gov-audit PR): reads write one row per actor and workspace per five minutes; every export writes an `AuditLogExport` row and is not served when that row cannot be written |
| UC-GOV-H05 | Issue an API token for a workspace | H | Workspace Owner | Yes | Yes | Idn-Tokens | Yes | DONE | DONE (gov-implementing PR): screen, scopes and the narrowing rule (L23) |
| UC-GOV-H06 | List API tokens | H | Workspace Owner | Yes | Yes | Idn-Tokens | Yes | DONE | DONE (gov-implementing PR): list screen with all states |
| UC-GOV-H07 | Revoke an API token | H | Workspace Owner | Yes | Yes | Idn-Tokens | Yes | DONE | DONE (gov-implementing PR): revoke confirmation and 401 after revoke |
| UC-GOV-H08 | Cap API token lifetime by workspace policy (enterprise baseline) | H | Workspace Owner | Yes | Yes | Part | No | DONE | DONE (gov-console PR): the API tokens section of the setup frame sets the cap (Owner) or shows it read-only (Admin); the token list flags active tokens issued for longer than the cap |
| UC-GOV-H09 | Manage roles on a governance screen | H | Workspace Owner | Yes | Yes | Gov-Roles-List | No | DONE | DONE (gov-console PR): C01-C06 are DONE; the Roles section of the setup frame opens that screen (built-in and custom roles with counts) |
| UC-GOV-H10 | Read outbox statistics (platform operator) | H | Platform operator (`SystemAdmin` role) | Yes | No | No | No | DONE | DONE (gov-implementing PR): role granted to no production principal (pinned); tenant user is refused |
| UC-GOV-H11 | List pending and failed outbox messages | H | Platform operator | Yes | No | No | No | DONE | DONE (gov-implementing PR): clamp tested; operator reads need no audit row (L21) |
| UC-GOV-H12 | Read one outbox message | H | Platform operator | Yes | No | No | No | DONE | DONE (gov-hardening PR): secrets in the stored Error text are masked and the text is bounded |
| UC-GOV-H13 | Workspace administration console | H | Workspace Owner, Admin | Yes | Yes | Part | No | DONE | Decision 2026-12-11 (register 10): the nine AD-1 decisions of the admin console (contents, access per role, Owner-only areas read-only, one settings shell, audit filters, token area, board settings linked, mobile subset). |
| UC-GOV-H14 | Account administration console | H | Account Owner, Admin | Yes | Yes | Part | No | DONE | Decision 2026-12-11 (register 10): the same nine AD-1 decisions; Accounts owns the content, Governance only the access rule. |
| UC-GOV-I01 | Every endpoint declares its authorization | I | Developer, CI | Yes | No | No | n/a | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-GOV-I02 | Tenant isolation holds for governance data | I | Developer, CI | Yes | No | No | Part | DONE | DONE (gov-hardening PR): named cross-tenant negatives for share links, permissions and access changes on the application role |
| UC-GOV-I03 | Migrate the action and resource vocabulary safely | I | Developer | Part | No | Yes | No | DONE | DONE (gov-leftovers PR): rehearsal test of a rename; the pinned-name test forces the data migration. |

# 3. Use cases

## Capability A: WG-GOV resource/action model

### UC-GOV-A01 Admit a protected resource kind with its action vocabulary
- Capability: A WG-GOV resource/action model (team spec, Governance list)
- Actors and permission: Developer of an owning context; none (design-time gate)
- Preconditions: The owning context has decided its resource, owner, scope, default policy and guest behaviour.
- Input: Resource kind (`context.resource`), read/list, mutation, share and administration actions, default policy, guest behaviour, audit-sensitive actions.
- Output: A canonical `ResourceKind` and `PermissionAction` entries exist, each classified in the role baseline; no check is written before this.
- Main flow: 1. Name the kind in `context.resource` form. 2. Add the actions with business names. 3. Classify each action in the baseline. 4. Declare the requirement on each request. 5. Add the guest and audit rules.
- No-op / rejection / concurrency / retry: An unclassified action fails the inventory test. A kind that is not canonical is refused by the command validators. Two kinds for one resource are refused in review.
- UI states: none; server-only use case
- Rules: [Governance §87-§88](../../product/governance.md) GOV-022, GOV-004, GOV-005; execution pack WGREQ044-WGREQ053, WGREQ118-WGREQ122.
- Acceptance: Given a new resource, When its kind has no classified action, Then the architecture test fails. Given a command with a non-canonical kind, When validated, Then it is refused.
- Evidence: BE `ResourceKind.TryCreate` and the `CanonicalKindValidatorsTests` · Tests `backend/tests/Notrelix.Architecture.Tests/Authorization/PermissionActionInventoryTests.cs`, `backend/tests/Notrelix.Application.Tests/Features/Governance/CanonicalKindValidatorsTests.cs` · Real e2e none · Design none · Tests `backend/tests/Notrelix.Architecture.Tests/Authorization/ResourceKindAdmissionTests.cs` (a kind used by an Application request must be named in the admitted inventory, a stale entry fails, each kind is canonical and owned by a known context)
- State: DONE (gov-implementing PR). Built: the admission checklist is a test. A new `ResourceKind.Create("...")` literal in the Application fails until its owner adds it to the admitted inventory (39 kinds: Board, Page, Space, Team, workspace, Chat, Analytics, Automation, Billing, Integrations and the rest), which is the review moment for its actions, default policy and Guest behaviour; actions are gated by `PermissionActionInventoryTests` and `WorkspaceRoleBaselineTests`. Lead decision L18.

### UC-GOV-A02 Resolve a resource's kind, workspace and owner from its id
- Capability: A WG-GOV resource/action model (team spec, Governance list)
- Actors and permission: Application pipeline (system); none (internal)
- Preconditions: A request carries a resource kind and id.
- Input: Resource kind and id. The id is opaque to Governance.
- Output: Workspace, account and lifecycle facts of the resource, or NotFound.
- Main flow: 1. The pipeline asks the locator for the resource. 2. The locator reads the owning context. 3. A resource of another workspace, missing, archived or deleted gives NotFound.
- No-op / rejection / concurrency / retry: Cross-workspace id: the same NotFound as a missing id (no existence leak). Locator failure fails closed.
- UI states: none; server-only use case
- Rules: [Governance §13](../../product/governance.md) GOV-004, GOV-025 step 1; WGREQ046, WGREQ047, WGREQ086, WGREQ096.
- Acceptance: Given a Board id of workspace W2, When a W1 member requests it, Then the answer equals the answer for a random id.
- Evidence: BE `Notrelix.Infrastructure/Services/ResourceLocator.cs` · Tests `backend/tests/Notrelix.Integration.Tests/Governance/GovernanceResourcePermissionFlowTests.cs` · Real e2e `frontend/e2e/real/workspace-isolation.real.e2e.spec.ts` (workspace switch only) · Design none
- State: DONE. `ResourceLocator` covers every canonical kind, runs in the actor's user scope, so a row the actor holds no grant on is not found, and answers null for an unknown kind. Tested: Integration `GovernanceTenantIsolationAppRoleTests` on the application role (`Locator_FindsTheCallersOwnResource_AndAnswersAnotherWorkspacesLikeAnUnknownId` for board, page, share link and resource permission: the caller finds its own, a person of another workspace gets null equal to the answer for a random id; `Locator_AnswersNull_ForAKindItDoesNotKnow`), and `UserScopeIsolationTests.ResourceLocator_HidesAnotherTenantsBoard_AsNotFound_AndStillFindsTheCallersOwn` over HTTP. The other kinds (block, comment, attachment, automation, calendar integration) are located by the same one-query shape and their tables are in the every-table RLS suite `TenantPolicyFastPathRlsTests`; a locator negative per each of them is not written.

### UC-GOV-A03 Classify every permission action in the role baseline
- Capability: A WG-GOV resource/action model (team spec, Governance list)
- Actors and permission: Developer; none (design-time gate)
- Preconditions: A `PermissionAction` is added or renamed.
- Input: Action name and its Owner/Admin/Member/Guest cells.
- Output: The typed baseline table classifies the action; an unclassified action fails the build.
- Main flow: 1. Add the action. 2. Add its row to the baseline. 3. Run the inventory and baseline tests.
- No-op / rejection / concurrency / retry: An unclassified action fails `WorkspaceRoleBaselineTests` and the inventory test. Renaming an action is a data migration (stored rules, templates, audit).
- UI states: none; server-only use case
- Rules: [Governance §14-§15, §44.1, §85](../../product/governance.md) GOV-005; WGREQ050-WGREQ053, WGREQ172.
- Acceptance: Given a new action with no baseline row, When tests run, Then they fail naming the action.
- Evidence: BE `WorkspaceRoleBaseline` · Tests `backend/tests/Notrelix.Application.Tests/Features/Governance/WorkspaceRoleBaselineTests.cs`, `backend/tests/Notrelix.Architecture.Tests/Authorization/PermissionActionInventoryTests.cs` · Real e2e none · Design none · real-stack check 2026-10-31: three actions added (ManageAutomation Owner/Admin, ReadAudit Owner/Admin, ViewBilling Owner) and classified in `WorkspaceRoleBaseline` and `PermissionCatalog`; the six workspace-level automation requests moved from ManageWorkspaceSettings without changing who may act (Owner/Admin 200, Member/Guest 403); the two billing reads now need ViewBilling (owner-approved tightening: an Admin no longer reads billing), commit e27a07fcd · Tests `PermissionActionInventoryTests` (`PersistedActionNames_AreNeverRenamedOrRemovedWithoutAMigration`, `EveryDeclaredAction_IsInThePersistedInventory`)
- State: DONE (gov-implementing PR). Built: action names are the persisted identity (permission rules, custom role permissions, templates, audit rows store the plain name). A rename or removal now fails a pinned-name test until its data migration is written in the same change; a new action must be appended to the pin. No migration is built now because none is needed (Lead decision L18, answering the owner question: build it with the first rename).

### UC-GOV-A04 Field-level permission (out of scope)
- Capability: A WG-GOV resource/action model (team spec, Governance list)
- Actors and permission: Workspace Owner, Admin; future `ManageBoard` on the field
- Preconditions: A Board field is restricted from a group of people.
- Input: Field, subject, read or edit.
- Output: Not delivered. Backend read, mutation, export and realtime paths would enforce it; the UI hiding a field is never the boundary.
- Main flow: Deferred. Until built, no field is secured; the product must not present a field as restricted.
- No-op / rejection / concurrency / retry: A request to restrict a field is answered with a clear not-available state, not a silent no-op.
- UI states: unavailable
- Rules: [Governance §24-§25](../../product/governance.md) GOV-008; WGREQ054.
- Acceptance: Given the feature is off, When a manager looks for field security, Then no control implies protection.
- Evidence: BE `Notrelix.Domain/Governance/Permissions/FieldPermission.cs` (Domain only, no handler, no endpoint) · Tests none · Real e2e none · Design none
- State: out of scope (owner decision 2026-12-13, register 15): field-level permission is not built in this release. No state; the row was taken out of the index and the use case is not counted. Evidence is unchanged: the Domain class exists, no handler and no endpoint, and the product must not present a field as restricted.

## Capability B: Built-in roles

### UC-GOV-B01 Decide a workspace action from the built-in role baseline
- Capability: B Built-in roles (team spec, Governance list)
- Actors and permission: Server (every protected request); the action's baseline cell
- Preconditions: An active workspace member with a role of Owner, Admin, Member or Guest.
- Input: Workspace id, actor, action.
- Output: Allow or deny per the final matrix; resource-level cells (L) defer to the resource decision.
- Main flow: 1. Resolve the actor's active role. 2. Look up the action cell. 3. A suspended or removed member is denied. 4. Compose with explicit rules and Space access (E01).
- No-op / rejection / concurrency / retry: Unknown role or missing membership: deny (fail closed). Denial for a non-member of the workspace is NotFound.
- UI states: permission denied; read-only; loading while the role is unresolved
- Rules: [Governance §44, §44.1](../../product/governance.md) GOV-013, GOV-015; WGREQ063-WGREQ065, WGREQ081-WGREQ085, WGREQ181.
- Acceptance: Given a Member, When they call `ManageWorkspaceSettings`, Then 403. Given an Admin, Then 200. Given a removed member, Then NotFound.
- Evidence: BE `WorkspaceRoleBaseline`, `AccessPolicyEngine` · FE `frontend/apps/web/src/router/guards/require-permission.ts` · Tests `WorkspaceRoleBaselineTests`, `GovernanceResourcePermissionFlowTests` · Real e2e `frontend/e2e/real/guest-permission.real.e2e.spec.ts` (Guest only) · Design `Final-Members` · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1 (the Owner lists roles 200, a Member and a Guest get 403, a person outside the workspace gets the answer of a made-up workspace, byte shape equal); `frontend/apps/web/src/router/guards/require-permission.unit.test.ts` 2
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: `WorkspaceRoleBaselineTests`, `WorkspaceRoleBaselineIntegrationTests`; real: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1 (the Owner lists roles 200, a Member and a Guest get 403, a person outside the workspace gets the answer of a made-up workspace, byte shape equal). Frontend: `require-permission.unit.test.ts` 2 (allowed passes with the resource context; refused throws a forbidden guard error). Design: the role screen is the Members page, measured by `design-fidelity-members.mock.e2e.spec.ts`; this use case draws no screen of its own.

### UC-GOV-B02 Decide an account-scoped action from the account role
- Capability: B Built-in roles (team spec, Governance list)
- Actors and permission: Server; `CreateWorkspace`, `ManageAccount`
- Preconditions: An Account member.
- Input: Account id, actor, action.
- Output: Owner and Admin allowed, Member denied; `ViewWorkspace` open to every Account member.
- Main flow: 1. Resolve the Account role (Accounts owns it). 2. Look up `AccountRoleBaseline`. 3. Account membership never implies workspace access.
- No-op / rejection / concurrency / retry: No Account membership: Forbidden (an Account-scoped request names the caller's own session account, so there is nothing to hide; a workspace stays NotFound). Account suspended: every write is refused with `account.suspended`.
- UI states: permission denied
- Rules: [Governance §44.1, §74](../../product/governance.md) GOV-007, GOV-013; WGREQ115-WGREQ116. Account facts: Accounts owns them.
- Acceptance: Given an Account Member, When they create a workspace, Then 403. Given an Account Admin, Then 201.
- Evidence: BE `AccountRoleBaseline` (Application Governance) · FE `apps/web/src/shell/workspace/create-workspace-dialog.tsx` · Tests `WorkspaceRoleBaselineTests` (every Account role cell), `backend/tests/Notrelix.Integration.Tests/Workspaces/WorkspaceCreationPipelineAuthorizationTests.cs` (Owner and Admin create, Member, BillingAdmin and SecurityAdmin are refused with no workspace stored, one evaluation per request), `CustomRolePipelineIntegrationTests` (an Account Member and a person outside the account are Forbidden on `ManageAccount`, an Account Admin is allowed, a suspended account refuses the write), `apps/web/src/shell/workspace/__tests__/create-workspace-dialog.forbidden.component.test.tsx` · Real e2e none · Design none
- State: DONE: role lane pull request 2026-12-06. Backend: the Account cell is proven through the real pipeline on PostgreSQL as the application role (`WorkspaceCreationPipelineAuthorizationTests`, `CustomRolePipelineIntegrationTests.Create_ByAnAccountMember_IsForbidden_AndStoresNothing`, `Create_ByAPersonOutsideTheAccount_IsForbidden_AndStoresNothing`, `Create_InASuspendedAccount_IsRefused_AndStoresNothing`). Frontend: `create-workspace-dialog.forbidden.component.test.tsx` (a 403 reads as the role refusal naming who can create, nothing is created; the unconfirmed-email 403 keeps its own words). The catalog line for a non-member said NotFound; the engine answers Forbidden for Account-scoped requests by design (`AccessPolicyEngine`), so the line is corrected to the code.

### UC-GOV-B03 Keep Owner-only actions Owner-only (Admin never silently becomes Owner)
- Capability: B Built-in roles (team spec, Governance list)
- Actors and permission: Workspace Owner; Admin is denied; `ChangeMemberRole`, `ManageWorkspace`, `ArchiveWorkspace`, `RestoreWorkspace`, `DeleteWorkspace`, `ManageApiTokens`
- Preconditions: An Admin attempts a lifecycle, role-minting or credential action.
- Input: Action and target.
- Output: Denied for Admin. Admin may invite and remove only Members and Guests (role cap and actor-versus-target guards live in Workspaces).
- Main flow: 1. Baseline denies the Admin cell. 2. Domain guards refuse role minting and acting on an Owner or another Admin.
- No-op / rejection / concurrency / retry: 403 with a stable rule code. The last Owner cannot be removed.
- UI states: permission denied (control disabled with the reason)
- Rules: [Governance §45, §44.2](../../product/governance.md) GOV-013; WGREQ154. Role caps and guards: see [Workspaces use cases](workspaces.md).
- Acceptance: Given an Admin, When they delete the workspace or change a role, Then denied and nothing changes. Given an Admin, When they remove an Owner, Then refused.
- Evidence: BE baseline; Workspaces member commands · FE `packages/features/workspace/src/web/members/workspace-members-surface.tsx` · Tests Application `WorkspaceRoleBaselineTests`, `backend/tests/Notrelix.Integration.Tests/Governance/GovernanceResourcePermissionFlowTests.cs`, `backend/tests/Notrelix.Integration.Tests/Workspaces/WorkspaceRoleBaselineIntegrationTests.cs`, `CustomRolePipelineIntegrationTests`, `workspace-members.interaction.component.test.tsx` · Real e2e none · Design `Final-Members`
- State: DONE: role lane pull request 2026-12-06. Backend (real pipeline, PostgreSQL, application role): `CustomRolePipelineIntegrationTests.OwnerOnlyActions_AreForbiddenForAnAdmin_AndNothingChanges` (an Admin is refused `ChangeMemberRole`, archive and delete; the member's role, the workspace version and status are unchanged), `AssignAndRemove_ByAnyoneButTheWorkspaceOwner_AreForbidden_AndChangeNothing` (Admin, Member, Guest), `WorkspaceRoleBaselineIntegrationTests.Admin_CannotRemoveSuspendOrActivate_OwnerOrAnotherAdmin`, `Admin_CannotAddOwnerOrAdmin_AndNothingIsPersisted`, `Owner_StillSuspendsAnAdmin_AndCannotRemoveThemselfHere`, and the last-owner rules in `WorkspaceOwnerRulesTests`. Frontend: `workspace-members.interaction.component.test.tsx` ("shows an admin every role as text with the reason, without a role picker", "never offers demoting, suspending or removing the last owner").

### UC-GOV-B04 A Guest does not enumerate the workspace
- Capability: B Built-in roles (team spec, Governance list)
- Actors and permission: Guest; `ViewWorkspace` (own row only); `ViewMembers` denied
- Preconditions: A Guest of the workspace with explicit access to one resource.
- Input: Workspace id.
- Output: `GET /workspaces/{id}/members/me` returns the Guest's own row; the member list answers 403; names on a shared resource come from that resource's reads. Boards the Guest cannot open are absent from lists.
- Main flow: 1. Shell asks for `members/me`. 2. A Guest role never requests the list. 3. Board and Page lists apply the single-read decision in the query.
- No-op / rejection / concurrency / retry: Member list 403. Board the Guest was not given: NotFound (or 403 on the workspace listing).
- UI states: read-only own row; permission denied; empty
- Rules: [Governance §29-§30, §44.3, §95](../../product/governance.md) GOV-009, GOV-029; WGREQ155.
- Acceptance: Given a Guest, When they list boards, Then only shared boards appear. When they read an unshared board, Then 403 or 404. When they list members, Then 403.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/members/me` (Workspaces.Members.GetMyMembership) · FE `frontend/apps/web/src/routes/workspaces/$workspaceId/members.tsx`, `use-workspace-viewer.ts` · Tests `backend/tests/Notrelix.Integration.Tests/Governance/GovernanceResourcePermissionFlowTests.cs` · Real e2e `frontend/e2e/real/guest-permission.real.e2e.spec.ts` · Design `Final-Members`, `Final-M-Members`
- State: DONE: role lane pull request 2026-12-06. Backend (real pipeline, PostgreSQL): `WorkspaceRoleBaselineIntegrationTests.ViewMembers_GuestIsForbidden_WhileMemberAndAdminStillListMembers`, `GetMyMembership_GuestReadsOnlyTheirOwnRow`, `GetMyMembership_ANonMemberIsRefused`; new `CustomRolePipelineIntegrationTests.AGuest_ListsOnlySharedBoards_AndReadsAnUnsharedOneAsMissing` (the Guest lists only the shared board and an unshared board answers NotFound, as application role). Frontend: `workspace-members.interaction.component.test.tsx` `guest-own-row` (own row only, with the reason, no invite and no row menu); design: the Guest roster at 1440, 1024 and 390 px in light and dark by `frontend/e2e/mock/workspace-roster-guest.mock.e2e.spec.ts` (viewer world: no overflow, 44 px targets, axe clean), the Members screen itself measured by `design-fidelity-members.mock.e2e.spec.ts`. Built: `members/me`, a 403 on the member list for a Guest, and the Members page reads only the Guest's own row (`members.tsx` uses `viewer.mine` for a Guest).

### UC-GOV-B05 A Guest's resource level is capped at Viewer
- Capability: B Built-in roles (team spec, Governance list)
- Actors and permission: Guest; Board or Page manager who shares; `ManageBoardPermission`, `ManagePagePermission`
- Preconditions: A Guest holds a Manager-level entry, Team grant, board role or Space role.
- Input: Level (Viewer, Commenter, Editor, Manager).
- Output: Effective level is the lower of the computed level and Viewer (owner decision 2026-10-31: outside people are view-only). A higher entry for a Guest is stored but never effective; a resource invitation is accepted at Viewer only.
- Main flow: 1. Engine computes the level from every source. 2. Applies the Guest cap. 3. The sharing read marks the entry `levelCapped`. 4. The UI shows Manager disabled for a Guest with the reason.
- No-op / rejection / concurrency / retry: A Guest never manages settings, visibility, move, archive, delete, board members or permissions. No 422 on granting Manager (stored and capped, by decision).
- UI states: disabled option with reason; read-only
- Rules: [Governance §30.1](../../product/governance.md) GOV-030; WGREQ154.
- Acceptance: Given a Guest with a Manager entry, When they change board settings, Then denied. When the manager opens sharing, Then the entry shows Viewer with `levelCapped`.
- Evidence: BE `AccessPolicyEngine`, `ResourceAccessSummaryService.Sharing.cs` · FE `frontend/apps/web/src/shell/workspace/board-share-dialog.tsx` · Tests `EffectiveBoardAccessTests`, `ResourceAccessSummaryServiceTests` · Real e2e none · Design `Final-Share`
- State: DONE: role lane pull request 2026-12-06. Backend: Application `EffectiveBoardAccessTests.Guest_IsViewOnly_WhateverTheGrant`, `Guest_WithAViewerGrant_HasTheGrantLevel`, `ResourceAccessSummaryServiceTests.GuestWithAManagerGrant_IsReportedAsViewer_AndSeesNoGrantNames`; real pipeline on PostgreSQL: `BoardSharingIntegrationTests.Manager_SeesEveryEntry_OnePerPersonAtTheHighestLevel_WithGuestCapAndEntryIds` (the Manager entry of a Guest reads Viewer with `levelCapped`), `GovernanceResourcePermissionFlowTests.CreateComment_OnBoardItem_Guest_WithResourcePermission_IsDenied_GuestsAreViewOnly`, and new `CustomRolePipelineIntegrationTests.AGuest_HoldingAManagerEntry_CannotChangeTheBoardSettings` (as application role, the Guest with a stored Manager entry is Forbidden on board settings and the title is unchanged). Frontend: `packages/product/work-management/web/src/components/board-share/__tests__/board-share-dialog.interaction.component.test.tsx` `level-menu` (every level above view is disabled for a Guest, each with the reason, and a click changes nothing; the earlier line that the disabled option was untested was stale). Design: `Final-Share` by `design-fidelity-share.mock.e2e.spec.ts` and `board-share-states.mock.e2e.spec.ts` (the D01 finish-lane proof). Correction kept: the engine caps a Guest at Viewer (owner decision 2026-10-31), not Editor.

## Capability C: Custom roles

### UC-GOV-C01 Create a custom role (enterprise baseline)
- Capability: C Custom roles (team spec, Governance list)
- Actors and permission: Account Owner or Admin; `ManageAccount`
- Preconditions: Workspace is active.
- Input: Name (1-60 characters, unique per workspace after trim), description, a set of permission actions.
- Output: A custom role in Active state; `CustomRoleCreated` fact after commit; audit entry.
- Main flow: 1. Owner opens Roles. 2. Names the role and ticks actions. 3. Save. 4. The role appears with 0 members.
- No-op / rejection / concurrency / retry: Duplicate name: 409. An Owner-only action in the set (GOV-013 list): 422. Empty set: 422. Retry with the same idempotency key: same role, no second row. No expected version on create.
- UI states: loading, empty, validation error, permission denied, pending, success
- Rules: [Governance §41-§47](../../product/governance.md) GOV-012, GOV-013; WGREQ063-WGREQ070, WGREQ147, WGREQ173; Lead decision L1, L2.
- Acceptance: Given an Account Owner or Admin, When they create role 'Reviewer' on the Member base removing CreateBoard, Then the role is listed. Given an Account Member, Then 403. Given a duplicate name, Then 409.
- Evidence: BE `Features/Governance/Roles/Commands/CustomRoleCommands.cs` (CreateCustomRole), `Notrelix.Domain/Governance/Roles/CustomRole.cs`, `POST /api/v1/accounts/roles` · FE `features/account/src/web/admin/account-role-editor-surface.tsx` at `/workspaces/$workspaceId/admin/roles/new`, rules in `core/roles.ts` (`actionRule`, `draftProblems`, `roleSaveFailureOf`) · Tests `account-role-draft.unit.test.ts`, `account-role-editor.interaction.component.test.tsx` · Real e2e none · real-stack check 2026-10-31: Free plan 403 plan.feature_not_enabled, created 201 and reloaded in the list, retry under the same key returned the same role (1 row), same key with another body 409, duplicate name 409 name_taken, Owner-locked action, Guest-based add, resource-level add, action already in base, action not in base, empty set and unknown action each refused with its own ruleCode, a non-admin and an outsider 403, commit 3bdc36caf · Role lane proof (2026-12-06): the real pipeline on PostgreSQL as the application role (row-level security applies), `backend/tests/Notrelix.Integration.Tests/Governance/CustomRolePipelineIntegrationTests.cs`
- State: DONE: role lane pull request 2026-12-06. Backend: the real pipeline on PostgreSQL as the application role (row-level security applies), `Create_ByAnAccountOwnerOrAdmin_StoresTheRole_WithItsAuditFact` (trimmed name, version 1, the `Created` change row, listed with 0 members), `Create_ByAnAccountMember_IsForbidden_AndStoresNothing`, `Create_ByAPersonOutsideTheAccount_IsForbidden_AndStoresNothing`, `Create_InASuspendedAccount_IsRefused_AndStoresNothing`, `Create_WithADuplicateName_IsAConflict_AnyCaseAndSpacing` (`governance.role.name_taken`), `Create_WithAnInvalidSet_IsRefusedWithItsOwnRuleCode_AndStoresNothing` (empty set, Owner-locked action, unknown action, Guest-based add, action already in base, action not in base, invalid base: each its own rule code, no row, no change row), `Create_RetriedUnderTheSameKey_ReturnsTheSameRole_AndStoresOne`, `Create_WhenThePlanHasNoCustomRoles_IsRefusedWithTheFeatureCode_AndStoresNothing` (the plan fact is a switchable double; the real plan was checked on 2026-10-31). Frontend: `account-role-editor.interaction.component.test.tsx` (create, name taken or too long, failed save retried with the same key, loading, error with retry, forbidden, the pending save sends nothing twice). The catalog acceptance said an Admin gets 403; the Actors line, the handler comment and the owner decision of 2026-10-31 let an Account Admin write roles, so the line is corrected (a plain Account Member is refused).

### UC-GOV-C02 Change a custom role's name or actions
- Capability: C Custom roles (team spec, Governance list)
- Actors and permission: Account Owner or Admin; `ManageAccount`
- Preconditions: The role is Active.
- Input: Role id, expected version, new name, new action set.
- Output: New version; members of the role get the new set on the next evaluation; permission cache for the workspace is invalidated; audit entry.
- Main flow: 1. Open the role. 2. Edit. 3. Save with the version. 4. Confirm dialog shows how many members change.
- No-op / rejection / concurrency / retry: Stale version: 412 and nothing changes. No change: no-op, no version bump, no event. Removing an action is applied at once to all holders.
- UI states: conflict, pending, destructive confirmation (action removed), validation error
- Rules: [Governance §41-§47](../../product/governance.md) GOV-012, GOV-013; WGREQ063-WGREQ070, WGREQ147, WGREQ173; Lead decision L1, L2.
- Acceptance: Given a stale version, When saved, Then 412 and the role is unchanged. Given the same set, Then the version is unchanged.
- Evidence: BE `CustomRoleCommands.cs` (UpdateCustomRole), `PATCH /api/v1/accounts/roles/{roleId}` · FE the same editor at `/workspaces/$workspaceId/admin/roles/$roleId`: confirmation before removing actions from holders, 412 banner with the latest version, leave guard · Tests `account-role-editor.interaction.component.test.tsx` · Real e2e none · real-stack check 2026-10-31: stale version 412, identical content kept the version (no-op, no audit row), a real change bumped it, a non-admin 403, an unknown id 404, an archived role refused, a downgraded plan refused with plan.feature_not_enabled, commit 3bdc36caf · Role lane proof (2026-12-06): the real pipeline on PostgreSQL as the application role (row-level security applies), `CustomRolePipelineIntegrationTests`
- State: DONE: role lane pull request 2026-12-06. Backend: the real pipeline on PostgreSQL as the application role (row-level security applies), `Update_WithAStaleVersion_Is412_AndChangesNothing` (the 412 names the current version; name and set stay), `Update_WithIdenticalContent_KeepsTheVersion_AndRecordsNothing` (no version bump, no change row, no access signal), `Update_OfARoleAnotherAccountHolds_IsNotFound_AndTheRoleIsUntouched` (update and archive of another account's role), `Update_ByAnAccountMember_IsForbidden_AndAnArchivedRoleCannotBeChanged`, `Update_OfAHeldRole_SignalsEveryWorkspaceThatHoldsIt_AndTheNewSetAppliesAtOnce` (the holder's next create-board request is refused after the action is added to the removed set). Frontend: `account-role-editor.interaction.component.test.tsx` (confirmation before removing an action from holders, 412 banner with the latest version, leave guard, pending save).

### UC-GOV-C03 Archive a custom role that has assignments
- Capability: C Custom roles (team spec, Governance list)
- Actors and permission: Account Owner or Admin; `ManageAccount`
- Preconditions: The role exists.
- Input: Role id, expected version, and for a held role either another active role of the same or a lower base (moveToRoleId) or the holders' built-in role (moveToBase).
- Output: Role Archived; every holder moves to the chosen destination in the same request; no hard delete is offered.
- Main flow: 1. Choose Archive from the row menu. 2. The dialog states how many people hold the role, offers the base role first, locks higher-base and other-kind roles with the reason, and shows what each person gains and loses. 3. Confirm.
- No-op / rejection / concurrency / retry: Stale version: 412. Archive twice: no-op. Archived role cannot be assigned.
- UI states: destructive confirmation, conflict, empty (no roles)
- Rules: [Governance §47](../../product/governance.md); Lead decision L2.
- Acceptance: Given a role with 3 holders, When archived, Then the 3 lose the role's actions on the next request and the list shows 'archived'.
- Evidence: BE `ArchiveCustomRoleCommand.cs`, `POST /api/v1/accounts/roles/{roleId}/archive` (moveToBase added 2026-12-02; naming both destinations is refused with ArchiveTargetInvalid) · FE row menu and dialog on `/workspaces/$workspaceId/admin/roles`; closed on a plan without custom roles to match Gov-Roles-Frozen, although the server still accepts it; a network failure keeps the choice and retries with the same key; a changed holder list asks for a new choice · Tests `ArchiveCustomRoleHandlerTests.cs`, `account-role-archive.interaction.component.test.tsx` · Real e2e none · real-stack check 2026-10-31: holders without a target refused (ArchiveNeedsTarget), stale version 412, the archived role as its own target refused, a non-admin 403, archive moved the holder to the target and the person's effective access followed on reload, archiving twice was a no-op, archive and remove stay allowed on a downgraded plan, commit 3bdc36caf · Role lane proof (2026-12-06): the real pipeline on PostgreSQL as the application role (row-level security applies), `CustomRolePipelineIntegrationTests`
- State: DONE: role lane pull request 2026-12-06. Backend: the real pipeline on PostgreSQL as the application role (row-level security applies), `Archive_OfAHeldRole_NeedsADestination_AndMovesEveryHolderWhenGiven` (no destination refused with `Governance_Role_ArchiveNeedsTarget`, a stale version 412 with every holder unmoved, then both holders moved to the chosen role), `Archive_WithTheBuiltInRoleAsDestination_ReleasesHolders_AndAnArchivedRoleIsNotAssignable` (the holder's effective role returns to the built-in one, archiving twice keeps the version, assigning the archived role is refused), `Archive_ByAnAccountMember_IsForbidden_AndTheRoleStaysActive`, and the other-account archive in `Update_OfARoleAnotherAccountHolds_IsNotFound_AndTheRoleIsUntouched`. Frontend: `account-role-archive.interaction.component.test.tsx` (dialog choices, retry after a network failure, a changed holder list asks again).

### UC-GOV-C04 Assign a custom role to a workspace member
- Capability: C Custom roles (team spec, Governance list)
- Actors and permission: Workspace Owner; `ChangeMemberRole` (Owner)
- Preconditions: Active member of the same workspace; Active role of the same workspace.
- Input: Member id, role id.
- Output: Assignment row; effective permissions change on the next evaluation; audit entry.
- Main flow: 1. Open the member. 2. Pick roles. 3. Save.
- No-op / rejection / concurrency / retry: Cross-workspace member or role id: NotFound. Already assigned: no-op. Decision order settled by the owner on 2026-10-31 (see state).
- UI states: pending, permission denied, validation error
- Rules: [Governance §46](../../product/governance.md) GOV-007, GOV-012, GOV-024; WGREQ066-WGREQ067.
- Acceptance: Given a member and a role, When assigned, Then the member can do the role's actions on the next request. Given an id of another workspace, Then NotFound.
- Evidence: BE `CustomRoleCommands.cs` (AssignCustomRole), `PUT /api/v1/workspaces/{workspaceId}/members/{userId}/custom-role`, engine `AccessPolicyEngine` (role replaces the built-in role); `GET /workspaces/{id}/roles` names each custom role's holders and whether the plan gives custom roles · FE `apps/web/src/shell/workspace/use-workspace-viewer.ts` hides what a role removes (library New board); Members page role menu and confirm dialog `features/workspace/src/web/members/member-custom-role.tsx`, host `use-member-custom-roles.ts` · Tests `ListWorkspaceRolesHandlerTests`, `workspace-roles.unit.test.ts`, `workspace-members.custom-roles.component.test.tsx` · Real e2e none · real-stack check 2026-10-31: a Member given a role that removes CreateBoard got 403 on board create and the person's page dropped New Board live within the poll (browser), the role returned it on removal; assigning again was a no-op; a Guest, a Member, an unknown role, an unknown member and a workspace Owner target were each refused; a Guest to a Member-based role with no free seat was refused (Governance_Role_NoSeat); a role adding ViewBilling and ManageAutomation opened billing and automations for a Member and nothing else; an archived role was refused; item matrix (3 people, 99 lines) and private-view matrix identical before and after, commit 3bdc36caf · Role lane proof (2026-12-06): the real pipeline on PostgreSQL as the application role (row-level security applies), `CustomRolePipelineIntegrationTests`
- State: DONE: role lane pull request 2026-12-06. Backend: the real pipeline on PostgreSQL as the application role (row-level security applies), `AssignThenRemove_ChangesWhatThePersonCanDo_OnTheNextRequest` (a Member given a role that removes CreateBoard is Forbidden on the next create-board request and no board is stored; the effective-access read names the role; the access signal and the workspace audit line `CustomRole.Assigned` are sent), `Assign_AgainWithTheSameRole_IsANoOp_AndADifferentRoleReplacesTheFirst`, `AssignAndRemove_ByAnyoneButTheWorkspaceOwner_AreForbidden_AndChangeNothing` (Admin, Member, Guest), `Assign_ByAnAccountMemberOutsideTheWorkspace_AnswersTheSameAsAMadeUpWorkspace`, `Assign_RefusesARoleOfAnotherAccount_AnUnknownMember_AMemberOfAnotherWorkspace_AndAnOwnerTarget` (NotFound for the first three, `Governance_Role_OwnerCannotHoldRole` for the Owner), `Assign_ToASuspendedOrRemovedMember_IsNotFound`, `Assign_ToAGuestAMemberBasedRole_NeedsAFreeSeat_AGuestBasedRoleDoesNot`, `Assign_WhenThePlanHasNoCustomRoles_IsRefused_ButRemovalStaysAllowed`. Frontend: `workspace-members.custom-roles.component.test.tsx` (confirm dialog, the refusal keeps the dialog open with the reason, frozen roles, seats). Owner decision 2026-10-31 (roles and the decision order): a custom role is defined once per Account on a fixed Admin, Member or Guest base, adds or removes actions, and is assigned per workspace; one role per person per workspace, replacing the built-in role; the role never reaches Private resources by itself, Deny outranks it, a Guest base stays Guest-capped, and an explicit grant still applies when the role removed the action.

### UC-GOV-C05 Remove a custom role from a member
- Capability: C Custom roles (team spec, Governance list)
- Actors and permission: Workspace Owner; `ChangeMemberRole` (Owner)
- Preconditions: The assignment exists.
- Input: Member id, role id.
- Output: Assignment ended; access derived from it ends on the next evaluation; audit entry.
- Main flow: 1. Open the member. 2. Untick the role. 3. Save.
- No-op / rejection / concurrency / retry: Not assigned: no-op. Removing a member from the workspace ends every assignment (Workspaces).
- UI states: pending, permission denied
- Rules: [Governance §46-§47](../../product/governance.md); WGREQ147.
- Acceptance: Given an assigned role, When removed, Then the member loses the role's actions on the next request.
- Evidence: BE `CustomRoleCommands.cs` (RemoveCustomRoleAssignment), `DELETE /api/v1/workspaces/{workspaceId}/members/{userId}/custom-role` · FE Members page row menu "Remove custom role" and choosing the person's own built-in role, both confirmed with what they regain · Tests `workspace-members.custom-roles.component.test.tsx` · Real e2e none · real-stack check 2026-10-31: removal returned the person to the built-in role on reload; removing when none is held was a no-op; an access signal went out on assign, remove, change and archive, commit 3bdc36caf · Role lane proof (2026-12-06): the real pipeline on PostgreSQL as the application role (row-level security applies), `CustomRolePipelineIntegrationTests`
- State: DONE: role lane pull request 2026-12-06. Backend: the real pipeline on PostgreSQL as the application role (row-level security applies), `AssignThenRemove_ChangesWhatThePersonCanDo_OnTheNextRequest` (after the removal the assignment row is gone, the person creates a board again and the `Removed` change row exists), `Remove_WhenNothingIsHeld_IsANoOp_AndRecordsNothing` (no change row, no access signal), `AssignAndRemove_ByAnyoneButTheWorkspaceOwner_AreForbidden_AndChangeNothing` (an Admin, Member or Guest removal is refused and the assignment stays), `Assign_WhenThePlanHasNoCustomRoles_IsRefused_ButRemovalStaysAllowed`; ending every assignment when a member leaves or is removed is proven by `AdminGrantWriteTests.CustomRoleAssignments_AreClearedWhenAMemberIsRemoved_OrReactivated` and `ALeavingMember_LosesCustomRoleAssignments`. Frontend: `workspace-members.custom-roles.component.test.tsx` (take off from the row menu, through the same confirmation). Owner decision 2026-10-31 (roles and the decision order): a custom role is defined once per Account on a fixed Admin, Member or Guest base, adds or removes actions, and is assigned per workspace; one role per person per workspace, replacing the built-in role; the role never reaches Private resources by itself, Deny outranks it, a Guest base stays Guest-capped, and an explicit grant still applies when the role removed the action.

### UC-GOV-C06 List roles and the permission catalog
- Capability: C Custom roles (team spec, Governance list)
- Actors and permission: Account Owner or Admin (`ManageAccount`) for definitions; workspace Owner or Admin (`ManageWorkspaceSettings`) for the workspace list
- Preconditions: Workspace is active.
- Input: Workspace id; paging.
- Output: Built-in roles with their baseline, custom roles with member counts, and the action catalog with business descriptions.
- Main flow: 1. Open Roles. 2. The page shows built-in rows read-only and custom rows editable.
- No-op / rejection / concurrency / retry: Guest: 403. Unbounded lists are paged.
- UI states: loading, empty, permission denied, error
- Rules: [Governance §43-§44, §100](../../product/governance.md); WGREQ064-WGREQ065.
- Acceptance: Given an Admin, When they open Roles, Then they see built-in and custom roles; Given a Guest, Then 403.
- Evidence: BE `Features/Governance/Roles/Queries/CustomRoleQueries.cs`, `GET /api/v1/permissions/catalog`, `GET /api/v1/accounts/roles`, `GET /api/v1/workspaces/{workspaceId}/roles`, `GET /api/v1/workspaces/{workspaceId}/members/me/access` · FE Account administration › Roles (`frontend/packages/features/account/src/web/admin/account-roles-surface.tsx`, route `/workspaces/$workspaceId/admin/roles`): built-in roles read-only, custom roles with In use and Archived tabs, the permission sheet for a built-in or custom role, the Enterprise plan gate, loading, error and forbidden; words from `permission-labels.ts`; the catalog now carries each built-in role's baseline · Tests `account-roles.unit.test.ts`, `account-roles.interaction.component.test.tsx`, `PermissionCatalogBaselineTests` · Real e2e none · real-stack check 2026-10-31: catalog 200 with level, canAdd, canRemove and locked per action; the workspace list showed built-in and custom roles with the workspace's holder count; a Member got 403, commit 3bdc36caf · Role lane proof (2026-12-06): the real pipeline on PostgreSQL as the application role (row-level security applies), `CustomRolePipelineIntegrationTests`
- State: DONE: role lane pull request 2026-12-06. Backend: the real pipeline on PostgreSQL as the application role (row-level security applies), `ListCustomRoles_ShowsOnlyTheCallersAccount_AndAMemberCannotRead` (each account reads only its own roles, a Member is Forbidden), `ListWorkspaceRoles_AdminReadsBuiltInAndCustom_MemberAndGuestAreForbidden` (the four built-in rows, the custom row with its holder count and holder ids, `customRolesEnabled`), `ListWorkspaceRoles_OfAnotherAccountsWorkspace_IsNotFound_AndNamesNoRole`; the list is bounded (at most 100 roles per account, 100 rows read); the catalog is `PermissionCatalogBaselineTests`. Frontend: `account-roles.interaction.component.test.tsx` (built-in read-only, tabs, plan gate, loading, error with retry, forbidden).

## Capability D: Permission assignment

### UC-GOV-D01 Give a workspace member access to a Board or Page
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Board or Page manager; `ManageBoardPermission` or `ManagePagePermission` (Manager level; Owner level needs Owner)
- Preconditions: Resource visible to the actor; subject is an active member of the same workspace.
- Input: Resource kind and id; subject type `User`; subject id; level Viewer, Commenter, Editor, Manager or Owner. No expiry, no deny, no condition.
- Output: A `ResourcePermission` (Allow, priority 100); access-change record for Boards; audit `GrantResourcePermission`; `ResourcePermissionGranted` fact after commit.
- Main flow: 1. Manager opens Share. 2. Picks a person and a level. 3. Add. 4. The person appears; they gain access on their next request.
- No-op / rejection / concurrency / retry: Subject outside the workspace: 422 `PermissionSubjectMustBelongToWorkspace`. Level above the actor's own: refused by the grant ceiling. Same level again: no-op (no version bump, no record). Different level: changes the level (UC-GOV-D03). Retry: the unique subject-per-resource rule makes a second call a no-op. A level change of an existing grant must name its version (UC-GOV-D03).
- UI states: loading, empty, validation error, permission denied, pending, conflict, success
- Rules: [Governance §16, §19, §23.3](../../product/governance.md) GOV-006, GOV-027, GOV-021; WGREQ076-WGREQ079, WGREQ180; certification P2B-CERT-010.
- Acceptance: Given a Manager, When they add member M as Editor, Then 201 and M can edit. Given M outside the workspace, Then 422. Given a Member, Then 403/404.
- Evidence: BE `POST /api/v1/resources/{resourceType}/{resourceId}/permissions` (Governance.ResourcePermissions.Grant, `GrantResourcePermissionCommand`) · FE `frontend/apps/web/src/shell/workspace/board-share-dialog.tsx`, `use-board-sharing.ts`, `frontend/packages/foundation/contracts/src/endpoints/endpoints.ts` (`resourcePermissions`) · Design `Final-Share`, `Final-M-Share` · Tests `backend/tests/Notrelix.Integration.Tests/Governance/GovernanceResourcePermissionFlowTests.cs`, `backend/tests/Notrelix.Application.Tests/Features/Governance/GrantResourcePermissionWorkspaceMembershipTests.cs`, `GrantResourcePermissionCommandValidatorTests.cs`, `backend/tests/Notrelix.Domain.Tests/Governance/Permissions/ResourcePermissionTests.cs` · Real e2e `frontend/e2e/real/board-sharing.real.e2e.spec.ts` · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 5 (board and page: grant, same level is a no-op with the same entry and version, a level change without or with an old version is 412 `governance.permission.version-conflict`, with the current version it changes, removal ends access at once with the answer of a missing resource, a repeat of the removal succeeds); Integration `GovernanceResourcePermissionFlowTests.Grant_ChangingTheLevelOfAnExistingGrant_NeedsItsCurrentVersion_AStaleOrMissingOneChangesNothing` and `Revoke_OfAnEntryThatIsAlreadyRevoked_Succeeds_AndChangesAndAuditsNothingMore` (both passed 2026-11-03) · Finish lane proof (2026-11-03): mock e2e `frontend/e2e/mock/board-share-states.mock.e2e.spec.ts` 18 tests in three server runs (offline read `VITE_MOCK_FAULTS=/boards/mock-board-erp/sharing=network` 6, read-only member `VITE_MOCK_PERSONA=member` 6, stale grant `VITE_MOCK_FAULTS=/resources/work-management.board/mock-board-erp/permissions=stale` 6): at 1440, 1024 and 390 px, light and dark, in Vietnamese, no sideways scroll, no clipped text, 44 px targets at 390, no serious or critical axe violation, and the conflict toast inside the window with the row back at the level the server holds; the mock seam is the `stale` fault read by `board-sharing.handlers.ts` (documented in `frontend/docs/development/mock-runtime.md`); screenshots reviewed for each state (the toast covers the footer buttons for its few seconds at 390 px, the Board stays operable); `design-fidelity-share.mock.e2e.spec.ts` and `board-share.mock.e2e.spec.ts` 17 and 9 passed after the change
- State: DONE: set by the foundation finish lane pull request 2026-11-03. Design line 3: the states the canvas does not draw (people list not readable, a person who may not manage, a refused level change) are built from the dialog's own parts, screenshot-reviewed at 1440, 1024 and 390 px in light and dark in Vietnamese and free of serious axe violations; a person who may not manage now sees the dialog read-only (no add row, no change of general access, no history link; they were drawn inert but looked live). The conflict toast is proved by the mock seam named in the Evidence line. Backend and real e2e: see the earlier proof in this block.

### UC-GOV-D02 Give a Team access to a Board or Page
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Board or Page manager; `ManageBoardPermission` or `ManagePagePermission`
- Preconditions: Active Team of the same workspace.
- Input: As D01 with subject type `Team` and the Team id.
- Output: A Team entry; every active member of the Team gets the level while they are a member and the Team is active (no per-user copy).
- Main flow: 1. Pick a Team in Share. 2. Choose a level. 3. Add.
- No-op / rejection / concurrency / retry: Archived or deleted Team: grants nothing from the next evaluation. Team of another workspace: 422. Subject types other than User and Team: refused (`WorkspaceRole`, `PublicLink`, `ExternalEmail` evaluate to nothing).
- UI states: empty, validation error, permission denied, pending
- Rules: [Governance §16, §23.2](../../product/governance.md) GOV-026; WGREQ037.
- Acceptance: Given a Team grant, When a member leaves the Team, Then their access ends on the next request.
- Evidence: BE same route as D01 · FE Board Share dialog `frontend/apps/web/src/shell/workspace/board-share-dialog.tsx` (Active Teams from `useWorkspaceTeams`, read only for a manager, minus Teams already on the Board), surfaces `board-share-dialog-surface.tsx` and `board-share-sheet.tsx` (Team option: name and the "Team" label, no icon, same row style as a person), host write `use-board-sharing.ts` `inviteTeam` · Tests `ResourceAccessSummaryServiceTests`, `PostgresAccessFactsProviderTests`, Application `GrantResourcePermissionWorkspaceMembershipTests.Handle_TeamSubjectThatIsNotAnActiveTeamOfThisWorkspace_IsRejectedBeforeAnyWrite` (written red first, then green), `board-share-team-picker.interaction.component.test.tsx` (dialog and phone sheet), `board-share-dialog-teams.component.test.tsx`, `use-board-sharing.component.test.tsx`, mock `board-sharing.unit.test.ts`, mock e2e `board-share.mock.e2e.spec.ts` (dialog and 390 px) · Real e2e none · Design `Final-Teams` (Team access shown in `chia-se`) · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 5 (board and page: grant, same level is a no-op with the same entry and version, a level change without or with an old version is 412 `governance.permission.version-conflict`, with the current version it changes, removal ends access at once with the answer of a missing resource, a repeat of the removal succeeds) (user subject); Integration `GovernanceResourcePermissionFlowTests.Grant_ChangingTheLevelOfAnExistingGrant_NeedsItsCurrentVersion_AStaleOrMissingOneChangesNothing` and `Revoke_OfAnEntryThatIsAlreadyRevoked_Succeeds_AndChangesAndAuditsNothingMore` (both passed 2026-11-03)
- State: DONE. Lead decision L16: the Team picker lives inside the existing Board Share dialog and the phone share sheet, with no new artboard; Teams are options in the same list as people, in the same row style, marked with the Team label and no icon. Built: the picker lists the workspace's Active Teams (an archived Team grants nothing, GOV-026) that the Board is not shared with yet, read only for a person who may manage sharing; a picked Team gets the chosen level through the D01 grant route as subject type `Team`, and its row then reads "Workspace team". Server: the grant refuses a Team that is not an active Team of this workspace (foreign, archived or unknown) with 422 `PermissionSubjectMustBelongToWorkspace`, before any write. The Page Share dialog keeps its own add field and is not changed here; a Team grant on a Page stays an API write until a Page picker is asked for. Design: no artboard exists for the picker, so there is no box diff; the rows reuse the people row classes.

### UC-GOV-D03 Change the level of an existing grant
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Board or Page manager; `ManageBoardPermission` or `ManagePagePermission`
- Preconditions: A grant exists for the subject.
- Input: Same subject, new level, and the version of the grant being changed.
- Output: Level changed; access-change record `Changed` with previous and new level; audit entry; `ResourcePermissionLevelChanged` fact.
- Main flow: 1. Open the level menu of a row. 2. Choose a level. 3. The row updates.
- No-op / rejection / concurrency / retry: Same level: no-op. Level above actor's: refused. Demoting the last Manager of a Board is refused (WM rule). A Guest row shows Manager disabled. Two managers changing at once: the second names a version that is gone and gets 412.
- UI states: pending, conflict, optimistic update with rollback, permission denied
- Rules: [Governance §21, §23.3, §30.1](../../product/governance.md) GOV-027, GOV-030; WGREQ079.
- Acceptance: Given a grant at Viewer, When changed to Editor, Then the subject can edit. When the call fails, Then the row returns to Viewer.
- Evidence: BE `POST /api/v1/resources/{resourceType}/{resourceId}/permissions` (Governance.ResourcePermissions.Grant, `GrantResourcePermissionCommand`) · FE `frontend/apps/web/src/shell/workspace/board-share-dialog.tsx`, `use-board-sharing.ts`, `frontend/packages/foundation/contracts/src/endpoints/endpoints.ts` (`resourcePermissions`) · Design `Final-Share`, `Final-M-Share` · Tests `backend/tests/Notrelix.Integration.Tests/Governance/GovernanceResourcePermissionFlowTests.cs`, `backend/tests/Notrelix.Application.Tests/Features/Governance/GrantResourcePermissionWorkspaceMembershipTests.cs`, `GrantResourcePermissionCommandValidatorTests.cs`, `backend/tests/Notrelix.Domain.Tests/Governance/Permissions/ResourcePermissionTests.cs` · Real e2e `frontend/e2e/real/board-sharing.real.e2e.spec.ts` · BE (version) `GrantPermissionRequest.ExpectedVersion`, `ResourceGrantEntry.PermissionVersion`, `BoardSharingEntry.PermissionVersion`; FE `board-share-models.ts` (`planLevelChange`), `use-board-sharing.ts` · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 5 (board and page: grant, same level is a no-op with the same entry and version, a level change without or with an old version is 412 `governance.permission.version-conflict`, with the current version it changes, removal ends access at once with the answer of a missing resource, a repeat of the removal succeeds); Integration `GovernanceResourcePermissionFlowTests.Grant_ChangingTheLevelOfAnExistingGrant_NeedsItsCurrentVersion_AStaleOrMissingOneChangesNothing` and `Revoke_OfAnEntryThatIsAlreadyRevoked_Succeeds_AndChangesAndAuditsNothingMore` (both passed 2026-11-03) · Finish lane proof (2026-11-03): mock e2e `frontend/e2e/mock/board-share-states.mock.e2e.spec.ts` 18 tests in three server runs (offline read `VITE_MOCK_FAULTS=/boards/mock-board-erp/sharing=network` 6, read-only member `VITE_MOCK_PERSONA=member` 6, stale grant `VITE_MOCK_FAULTS=/resources/work-management.board/mock-board-erp/permissions=stale` 6): at 1440, 1024 and 390 px, light and dark, in Vietnamese, no sideways scroll, no clipped text, 44 px targets at 390, no serious or critical axe violation, and the conflict toast inside the window with the row back at the level the server holds; the mock seam is the `stale` fault read by `board-sharing.handlers.ts` (documented in `frontend/docs/development/mock-runtime.md`); screenshots reviewed for each state (the toast covers the footer buttons for its few seconds at 390 px, the Board stays operable); `design-fidelity-share.mock.e2e.spec.ts` and `board-share.mock.e2e.spec.ts` 17 and 9 passed after the change
- State: DONE: set by the foundation finish lane pull request 2026-11-03. Design line 3: the states the canvas does not draw (people list not readable, a person who may not manage, a refused level change) are built from the dialog's own parts, screenshot-reviewed at 1440, 1024 and 390 px in light and dark in Vietnamese and free of serious axe violations; a person who may not manage now sees the dialog read-only (no add row, no change of general access, no history link; they were drawn inert but looked live). The conflict toast is proved by the mock seam named in the Evidence line. Backend and real e2e: see the earlier proof in this block.

### UC-GOV-D04 Remove someone's access to a Board or Page
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Board or Page manager; `ManageBoardPermission` or `ManagePagePermission`
- Preconditions: The grant exists and belongs to the resource in the workspace.
- Input: Resource kind, resource id, permission id.
- Output: Grant revoked; access-change record `Removed`; audit `RevokeResourcePermission`; `ResourcePermissionRevoked` fact. Other sources (Space role, Team, Board member) still apply.
- Main flow: 1. Open the row menu. 2. Remove access. 3. Confirm. 4. The row disappears.
- No-op / rejection / concurrency / retry: Unknown id or id of another resource or workspace: NotFound. Already revoked: success, nothing changes. Revoking above the actor's level is refused. Removing yourself is allowed unless you are the last Manager.
- UI states: destructive confirmation, pending, permission denied, optimistic update with rollback
- Rules: [Governance §73](../../product/governance.md) GOV-021; WGREQ079, WGREQ149.
- Acceptance: Given a grant, When revoked, Then DELETE returns 204 and the subject gets NotFound on the resource unless another source applies.
- Evidence: BE `DELETE /api/v1/resources/{resourceType}/{resourceId}/permissions/{permissionId}` (Governance.ResourcePermissions.Revoke, `RevokeResourcePermissionCommand`) · FE `board-share-dialog.tsx` · Tests as D01, `BoardMemberRemovalCeilingTests` · Real e2e `frontend/e2e/real/board-sharing.real.e2e.spec.ts` · Design `Final-Share` · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 5 (board and page: grant, same level is a no-op with the same entry and version, a level change without or with an old version is 412 `governance.permission.version-conflict`, with the current version it changes, removal ends access at once with the answer of a missing resource, a repeat of the removal succeeds); Integration `GovernanceResourcePermissionFlowTests.Grant_ChangingTheLevelOfAnExistingGrant_NeedsItsCurrentVersion_AStaleOrMissingOneChangesNothing` and `Revoke_OfAnEntryThatIsAlreadyRevoked_Succeeds_AndChangesAndAuditsNothingMore` (both passed 2026-11-03) · Finish lane proof (2026-11-03): mock e2e `frontend/e2e/mock/board-share-states.mock.e2e.spec.ts` 18 tests in three server runs (offline read `VITE_MOCK_FAULTS=/boards/mock-board-erp/sharing=network` 6, read-only member `VITE_MOCK_PERSONA=member` 6, stale grant `VITE_MOCK_FAULTS=/resources/work-management.board/mock-board-erp/permissions=stale` 6): at 1440, 1024 and 390 px, light and dark, in Vietnamese, no sideways scroll, no clipped text, 44 px targets at 390, no serious or critical axe violation, and the conflict toast inside the window with the row back at the level the server holds; the mock seam is the `stale` fault read by `board-sharing.handlers.ts` (documented in `frontend/docs/development/mock-runtime.md`); screenshots reviewed for each state (the toast covers the footer buttons for its few seconds at 390 px, the Board stays operable); `design-fidelity-share.mock.e2e.spec.ts` and `board-share.mock.e2e.spec.ts` 17 and 9 passed after the change; real stack `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 6: after the manager removes a person's grant, the person's open board tab drops the board with no reload and no navigation (the access signal of the gateway revalidates the workspace), the REST read answers 404, and going back and forward inside the app does not serve the board from the cache
- State: DONE: set by the foundation finish lane pull request 2026-11-03. Design line 3: the states the canvas does not draw (people list not readable, a person who may not manage, a refused level change) are built from the dialog's own parts, screenshot-reviewed at 1440, 1024 and 390 px in light and dark in Vietnamese and free of serious axe violations; a person who may not manage now sees the dialog read-only (no add row, no change of general access, no history link; they were drawn inert but looked live). The conflict toast is proved by the mock seam named in the Evidence line. Backend and real e2e: see the earlier proof in this block. Realtime and cache convergence after a revoke is shown on the real stack (test 6 of `platform-foundations.real.e2e.spec.ts`).

### UC-GOV-D05 List who holds explicit access on a resource
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Board or Page manager; `ManageBoardPermission` or `ManagePagePermission`
- Preconditions: Resource visible to the actor.
- Input: Resource kind and id.
- Output: The resource's grants (id, subject, level, creator, deleted flag).
- Main flow: 1. The dialog opens. 2. The list loads.
- No-op / rejection / concurrency / retry: A non-manager gets the counts through the sharing read (UC-GOV-D10), not this list. Unknown resource: NotFound. The list leaves out revoked rows and holds at most 500 entries.
- UI states: loading, empty, permission denied, error
- Rules: [Governance §6, §62](../../product/governance.md) GOV-001, GOV-019; WGREQ168.
- Acceptance: Given a manager, When they GET the list, Then they see every active grant. Given a Member without management, Then denied.
- Evidence: BE `GET /api/v1/resources/{resourceType}/{resourceId}/permissions` (Governance.ResourcePermissions.Get, `GetResourcePermissionsQuery`) · FE `endpoints.ts` `resourcePermissions.list` (dialog reads the sharing summary instead) · Tests `GovernanceResourcePermissionFlowTests` · Real e2e none · Design `Final-Share`
- State: DONE. The list leaves out revoked rows, is ordered by grant time and capped at 500 entries (a guard: a resource's explicit entries are people and Teams), and each row carries its `version`. Tested: Integration `GovernanceResourcePermissionFlowTests.Get_LeavesOutRevokedRows_OrdersByGrantTime_AndEveryRowCarriesItsVersion` and `Get_HoldsAtMost500Entries` (501 seeded rows give 500), with the existing `Get_OrdinaryMember_OnWorkspacePage_IsForbidden` (a Member without management is denied), `Get_ManagerLevelMember_OnWorkspacePage_IsAllowed` and `Get_OnPage_DoesNotReturnRowsFromAnotherResource`. The Board dialog reads the sharing summary, which carries the same facts; the Page share is UC-GOV-D15.

### UC-GOV-D06 Refuse an unsafe grant
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Board or Page manager; as D01
- Preconditions: A grant request.
- Input: Any request input.
- Output: A refusal with a stable rule code and no state change.
- Main flow: 1. The pipeline checks the actor's level against the requested level and subject. 2. The validator checks kind, subject type, level and expiry. 3. The handler checks workspace membership.
- No-op / rejection / concurrency / retry: Owner level by non-Owner: refused. Level `None`: 422. Subject type other than User/Team: 422. `ExpiresAt` present: 422 (not supported). Unknown kind: 422. Subject not in workspace: 422.
- UI states: validation error, permission denied
- Rules: [Governance §16, §23.3](../../product/governance.md) GOV-006, GOV-027, GOV-031 (expiry not built, see D12); WGREQ154.
- Acceptance: Given `ExpiresAt` set, When granted, Then 422 and no row. Given Level Owner by a Manager, Then refused.
- Evidence: BE `GrantResourcePermissionCommandValidator`, `IRequireGrantPermission` seam · Tests `GrantResourcePermissionCommandValidatorTests`, `BoardRoleAssignmentCeilingTests` · Real e2e none · Design none · FE `frontend/packages/product/work-management/web/src/components/board-share/board-share-refusal.ts` (`grantRefusalMessage`), host `frontend/apps/web/src/shell/workspace/board-share-dialog.tsx` + `failure-toast.ts` (`toastNamedFailure`), page dialog `frontend/packages/product/docs/web/src/components/doc-share-dialog-surface.tsx` (`shareRefusalKey`) · Tests `board-share-refusal.unit.test.ts`, `board-share-dialog-grant-refusal.component.test.tsx`, `doc-share-invite.interaction.component.test.tsx`
- State: DONE (gov-implementing PR). Built: each refusal has its own sentence in vi and en on both Share dialogs: a level above the granter's own or a lost manage right (403), a board or page that is gone (404), a person or team outside the workspace (`PermissionSubjectMustBelongToWorkspace`), a viewer's cap (`Governance_ResourcePermission_ViewerRoleCapsGrant`), a malformed request (400, 422) and no connection; any other refusal keeps the producer's own text. Server side unchanged and already tested.

### UC-GOV-D07 Invite a Guest to one resource
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Board or Page manager; Workspace Owner or Admin may invite; `InviteMember` (workspace) and the resource's permission-management action
- Preconditions: Email of an outside person; a Board or Page the actor manages.
- Input: Email, resource kind and id, level (Viewer, Commenter, Editor).
- Output: A resource invitation; on accept the person becomes a Guest of the workspace with an explicit grant on that resource only; audit entries for invite, resend, revoke and accept.
- Main flow: 1. Manager opens Share. 2. Enters an email. 3. The invite is sent. 4. The Guest accepts and sees only that resource.
- No-op / rejection / concurrency / retry: Expired or replayed token: rejected. Revoke before accept: the token stops working. Level above Editor: refused. Guest invitation off by policy (UC-GOV-G10): refused.
- UI states: validation error, pending, permission denied, empty
- Rules: [Governance §29-§30](../../product/governance.md) GOV-009, GOV-030; invitation lifecycle owned by [Workspaces](workspaces.md); WGREQ027-WGREQ033.
- Acceptance: Given a manager, When they invite a new email to Board B, Then after accept the Guest reads B and no other board.
- Evidence: BE `IGuestResourceInvitationFacts`, `IGuestResourceAccessActions` (Governance Public); Workspaces commands `InviteGuestToResource`, `AcceptInvitation` · FE share dialog invite control · Tests `backend/tests/Notrelix.Application.Tests/Features/Governance/GrantResourcePermissionWorkspaceMembershipTests.cs` · Real e2e none · Design `Final-Share`
- State: DONE. Built end to end (the invitation commands in Workspaces, the Governance facts, the invite control in the Share dialog). Tested: Integration `GuestResourceAccessActionsAdapterTests` (a guest gets one view-only entry on a live board or page of the workspace and a second call changes nothing; a stored Editor or Commenter level still writes Viewer; Manager, Owner, None and nonsense levels are refused and write nothing; a higher entry the guest already holds is never lowered; a board of another workspace, an archived board, a trashed page, an unknown id and an unknown kind are `ResourceUnavailable` and write nothing), `GrantResourcePermissionWorkspaceMembershipTests`, and the Workspaces `GuestAndEntryInvitationIntegrationTests` for the accept side. Expired and replayed tokens are the Workspaces invitation rules.

### UC-GOV-D08 A Guest reaches only what was shared with them
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Guest; explicit grant only
- Preconditions: A Guest with one or more explicit grants.
- Input: Any read.
- Output: Lists contain only granted resources; ungranted ones are NotFound; the Guest never sees workspace navigation implying more.
- Main flow: 1. Guest signs in. 2. The shell shows only granted resources. 3. Search and My Work apply the same decision.
- No-op / rejection / concurrency / retry: Search, export and analytics drill-down never widen the set. A Guest never exports (owner decision 76.15).
- UI states: empty, permission denied, read-only
- Rules: [Governance §29-§30, §62, §95](../../product/governance.md) GOV-009, GOV-019, GOV-029.
- Acceptance: Given a Guest with one board, When listing, Then one board. When opening another by id, Then 403/404.
- Evidence: BE Board list decision (GOV-029) · FE shell navigation by capability · Tests `BoardChildAccessMatrixTests`, `EffectiveBoardAccessTests` · Real e2e `frontend/e2e/real/guest-permission.real.e2e.spec.ts` · Design `Final-M-Members`
- State: DONE. Board lists apply the single-read decision and navigation follows capability. Gap check, each PASS: Guest board list equals the single-read decision for every principal (Integration `CollectionVisibilityIntegrationTests.BoardList_Parity_EqualsTheSingleReadDecision_ForEveryPrincipalAndBoard`, a Guest holding one explicit Viewer grant lists one board); Page list and page search parity (same class, Pages block); opening another board by id is 403/404 (`BoardChildAccessMatrixTests`, `EffectiveBoardAccessTests`, real e2e `guest-permission.real.e2e.spec.ts`); command search finds only what was shared (Integration `CommandSearchVisibilityIntegrationTests.AGuestFindsNothingUntilABoardIsSharedWithThem_ThenOnlyThatBoard`, app role `CommandSearchPrivatePageAppRoleTests.AGuestFindsNoPageUntilOneIsSharedWithThem_ThenOnlyThatPage`); My Work returns items only on boards the caller may read (`GetMyBoardItemsTests`, `CollectionVisibilityIntegrationTests`). A Guest never exports (owner decision 76.15).

### UC-GOV-D09 Make a Board Private and see who loses it
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Board manager; `ManageBoard`
- Preconditions: A Workspace-visible Board.
- Input: Board id.
- Output: Visibility Private: only Board members and explicit grants keep access; the impact list is shown before and recorded after.
- Main flow: 1. Open Share. 2. Choose Private. 3. The dialog lists who loses access. 4. Confirm.
- No-op / rejection / concurrency / retry: Already Private: no-op. Assignees without access trigger the warning (owner decision 78.11).
- UI states: destructive confirmation, pending, permission denied
- Rules: [Governance §23.1, §44.3](../../product/governance.md) GOV-025; Work Management owns Board visibility ([Work Management use cases](work-management.md)).
- Acceptance: Given a public-to-workspace Board, When made Private, Then non-members get NotFound.
- Evidence: BE `POST /api/v1/boards/{boardId}/sharing/private` (WorkManagement.Boards.MakePrivate) · FE `board-share-dialog.tsx` · Tests `ResourceAccessSummaryServiceTests`, Integration `BoardSharingIntegrationTests` · Real e2e none · Design `Final-Share`
- State: DONE. Built end to end (the confirmation lists who loses access, the endpoint is served by Work Management). Tested: Integration `BoardSharingIntegrationTests` (`PrivateImpact_NamesWhoLosesTheBoard_WithUnfinishedAndOverdueItems`, `MakePrivate_AddsPeopleAndSetsPrivateAtomically_AndAFailureLeavesTheBoardUnchanged`, `MakePrivate_NeedsBoardManagement_APlainMemberAndAGuestAreRefused`; run locally under Docker in the gov-hardening pull request and in CI), web `board-share-dialog.interaction.component.test.tsx` (the Private confirmation names who loses the board, pending and refused states). Real-stack check 2026-10-31: the actor who makes a board Private stays on it as Owner, commit 2eced51cb.

### UC-GOV-D10 Read the sharing and access summary of a Board
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Anyone who can read the Board; `ViewBoard`
- Preconditions: Board visible.
- Input: Board id.
- Output: Managers and Board members see entries, levels, sources, Space people and the log; others see counts only; a Guest is `levelCapped`.
- Main flow: 1. Share opens. 2. The read returns by caller rights.
- No-op / rejection / concurrency / retry: Cannot read the Board: NotFound identical to a missing Board. Hidden Space: no Space data returned.
- UI states: loading, empty, permission denied, read-only
- Rules: [Governance §44.3](../../product/governance.md) GOV-025, GOV-029; certification CTR-GAP-WM-BOARD-SHARING.
- Acceptance: Given a non-manager, When reading sharing, Then counts only and no `grantedBy`.
- Evidence: BE `GET /api/v1/boards/{boardId}/sharing` (WorkManagement.Boards.GetSharing), `GET /api/v1/boards/{boardId}/access` (WorkManagement.Boards.GetAccess), `IBoardSharingSummary` · FE `use-board-sharing.ts` · Tests `ResourceAccessSummaryServiceTests`, Integration `BoardSharingIntegrationTests` · Real e2e none (grant spec reads it implicitly) · Design `Final-Share`
- State: DONE. Built for a Board: the sharing read carries each entry's `permissionVersion` for a manager (UC-GOV-D03) and counts only for a non-manager. Tested: Application `ResourceAccessSummaryServiceTests` (counts, sources, manager-only names, Private boards), Integration `BoardSharingIntegrationTests` (the read carries `permissionVersion`; run locally under Docker in the gov-hardening pull request and in CI), web `use-board-sharing.component.test.tsx` and the dialog's hidden-counts state. The Page equivalent of the sharing read is UC-GOV-D15, a separate use case.

### UC-GOV-D11 Keep a 90-day log of Board access changes
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Board manager reads; system writes; `ManageBoardPermission` to read details
- Preconditions: A Board access change commits.
- Input: Change kind, subject, previous and new level.
- Output: A row in `governance.resource_access_changes` inside the request transaction, retained 90 days.
- Main flow: 1. Any grant, change, removal, Board member change or visibility change writes a row. 2. Share shows the log.
- No-op / rejection / concurrency / retry: A failed request leaves no row. Rows older than 90 days must be removed.
- UI states: empty, loading
- Rules: [Governance §44.3, §65-§72](../../product/governance.md) GOV-020, GOV-021.
- Acceptance: Given a revoke, When committed, Then a `Removed` row exists; When the request rolls back, Then none.
- Evidence: BE `ResourceAccessChangeRecorder`, `EfResourceAccessChangeReader` · FE `buildSharingLog` in work-management web · Tests `backend/tests/Notrelix.Domain.Tests/Governance/ResourceAccessChangeTests.cs` · Real e2e none · Design `Final-Share` (Nhật ký) · BE (retention) `Infrastructure/BackgroundJobs/ResourceAccessChangeRetention.cs`, `Governance:AccessChanges:Retention` in `configuration-and-runtime.md`
- State: DONE. Built: the retention sweep of governance.resource_access_changes (ResourceAccessChangeRetentionSweeper, hosted service) is on by default with Governance:AccessChanges:Retention: 90 days from the change (minimum 30, zero or negative refused on start), oldest first in batches of BatchSize (1000) with at most MaxBatchesPerRun (100) per pass, each batch its own transaction under the worker scope with FOR UPDATE SKIP LOCKED. A pass that deleted rows writes one system audit entry AccessChangeLogPruned (count and cutoff date only). The application login has no DELETE policy on the table (041_access_change_log_worker_delete.sql). Tested: Infrastructure ResourceAccessChangeRetentionOptionsTests (defaults, validation, cutoff with an injected clock), Integration ResourceAccessChangeRetentionWorkerTests (old rows removed oldest first within the cap, recent rows kept, audit only for deleting passes, app-login DELETE removes nothing) on the real stack. Closed in this PR: migration `AddAccessChangeOccurredAtIndex` (index `idx_resource_access_changes_occurred_at`), and the pass now writes one `AccessChangeLogPruned` entry per workspace that lost rows, carrying that workspace id, so the Owner and Admin read it in the Audit log (Integration `EachWorkspaceThatLostRowsGetsItsOwnEntry_InItsOwnAuditLog`). A pass with no deletions still writes nothing.

### UC-GOV-D12 End an explicit entry on a date (expiry)
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Board or Page manager; `ManageBoardPermission` or `ManagePagePermission`
- Preconditions: A grant exists.
- Input: Expiry instant.
- Output: Not delivered. From the instant, the entry grants nothing; managers see it marked expired until renewed.
- Main flow: Blocked.
- No-op / rejection / concurrency / retry: Grant validator rejects `ExpiresAt` today.
- UI states: unavailable
- Rules: [Governance §30.2](../../product/governance.md) GOV-031 conflicts with Product decision (owner, 2026-10-30) of Part 4, which excludes expiry from this scope.
- Acceptance: Given the decision is reversed, When an entry expires, Then the holder gets NotFound at decision time and in lists.
- Evidence: BE validator rule `Expiration is not supported for resource permissions` · Tests `GrantResourcePermissionCommandValidatorTests` · Real e2e none · Design none (Final-Share shows no expiry control)
- State: removed from scope 2026-12-11 (owner decision, register 11): expiry of a resource entry (GOV-031) and the guest default expiry pre-fill (`guestDefaultExpiryDays`) are not built. Not DEFINED; the row was taken out of the index.

### UC-GOV-D13 Explicit permission rules with priority and time window
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Workspace Owner (future API); `ManageWorkspace`
- Preconditions: A rule is needed that a level cannot express.
- Input: Subject, action, scope, effect Allow or Deny, priority, window.
- Output: A rule evaluated before level thresholds; lowest priority value first; Deny wins at equal priority.
- Main flow: No API creates a rule today; rules exist only in the engine and tests.
- No-op / rejection / concurrency / retry: Condition JSON is stored and not evaluated.
- UI states: unavailable
- Rules: [Governance §18-§20](../../product/governance.md) GOV-024; WGREQ060-WGREQ062; certification P2B-CERT-004.
- Acceptance: Given two rules of equal priority, one Deny, When evaluated, Then Deny wins regardless of load order.
- Evidence: BE `Notrelix.Domain/Governance/Permissions/PermissionRule.cs`, `AccessPolicyEngine` · Tests `backend/tests/Notrelix.Domain.Tests/Governance/Permissions/PermissionRuleLifecycleTests.cs`, `PermissionRulesTests.cs` · Real e2e none · Design none
- State: DONE - Scope fixed by lane decision 2026-12-13: this use case is how the engine evaluates stored explicit rules (lowest priority value first, Deny wins at equal priority, regardless of load order), which is built and tested (`PermissionRulesTests`, `PermissionRuleLifecycleTests`). A way to create a rule by API or screen is removed from scope under Lead decision L15: no product need names it.

### UC-GOV-D14 Apply a permission template (out of scope)
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Workspace Owner (future); `ManageWorkspace`
- Preconditions: A template exists.
- Input: Template id, target resource.
- Output: Ordinary grants are created from the template; later template edits never rewrite them.
- Main flow: Not delivered.
- No-op / rejection / concurrency / retry: A mutable template must never be read at decision time.
- UI states: unavailable
- Rules: [Governance §48-§50](../../product/governance.md) GOV-014; WGREQ111-WGREQ113.
- Acceptance: Given an applied template, When the template changes, Then existing grants are unchanged.
- Evidence: BE `Notrelix.Domain/Governance/Templates/PermissionTemplate.cs` (Domain only) · Tests `backend/tests/Notrelix.Domain.Tests/Governance/PermissionTemplateLifecycleTests.cs` and 8 sibling files · Real e2e none · Design none
- State: out of scope (owner decision 2026-12-13, register 15): permission templates are not built; configurable roles (UC-GOV-C01 to C06) cover the need. No state; the row was taken out of the index and the use case is not counted.

### UC-GOV-D15 Share a Page
- Capability: D Permission assignment (team spec, Governance list)
- Actors and permission: Page manager; `ManagePagePermission`, `SharePage` (Editor)
- Preconditions: A visible Page.
- Input: As D01 with kind `documents.page`.
- Output: A Page grant using the same route; a Page owner decision stays in Documents.
- Main flow: 1. Page share control. 2. Add person. 3. Level.
- No-op / rejection / concurrency / retry: A shared Page never grants the Boards it embeds (UC-GOV-G09).
- UI states: as D01
- Rules: [Governance §40, §79](../../product/governance.md) GOV-010; see [Documents use cases](documents.md).
- Acceptance: Given a Page grant, When the Page embeds a Board, Then the Board still needs its own access.
- Evidence: BE same route as D01 with `documents.page` · FE `frontend/packages/product/docs/state/src/api/page-extras.api.ts` (page `/permissions` extras route, not the Governance route) · Tests `GovernanceResourcePermissionFlowTests` (Board path) · Real e2e `frontend/e2e/real/documents.real.e2e.spec.ts` (no share step) · Design none specific · FE page dialog levels and refusals (`doc-share-dialog-surface.tsx`, host `use-doc-page-host.ts`), Governance contract `endpoints.resourcePermissions` via `page-extras.api.ts` · Tests `doc-share-invite.interaction.component.test.tsx` · Real e2e `frontend/e2e/real/documents-permissions.real.e2e.spec.ts` (a plain member who creates a page is its Manager and shares it; a Guest is capped at Viewer)
- State: DONE (gov-implementing PR). Built: the Page Share dialog gives access through the Governance grant route (`documents.page`), not a Documents route. The person picker is joined by a level choice of View, Comment or Edit, View by default; Manager is not offered from the dialog (a page keeps its creator as Manager, workspace admins manage). The dialog lists the page's own grants and the space count, names each refusal (UC-GOV-D06), and the embedded Board still needs its own access (the dialog note, UC-GOV-G09). Lead decision L22.

## Capability E: Effective permission evaluation

### UC-GOV-E01 Decide a Board or Page action in the fixed order
- Capability: E Effective permission evaluation (team spec, Governance list)
- Actors and permission: Server; the requested action
- Preconditions: Resource, actor and workspace known.
- Input: Actor, action, resource.
- Output: Allow or deny by the first matching step: resource state, Owner, explicit rules, Private restriction, Space level, workspace default.
- Main flow: 1. NotFound if missing, archived, deleted or other workspace. 2. Workspace Owner allows. 3. Explicit rules (Deny wins at equal priority). 4. Private needs membership or grant. 5. Space level. 6. Workspace default (Members allowed, Guests need a grant).
- No-op / rejection / concurrency / retry: Missing facts deny. Order is deterministic and not load-order dependent. A hidden resource is NotFound, never 403.
- UI states: permission denied, loading, read-only
- Rules: [Governance §23.1, §99](../../product/governance.md) GOV-024, GOV-025, GOV-027; WGREQ080-WGREQ086.
- Acceptance: Given a Private Board and a Space Admin who is not a member, When they read it, Then NotFound. Given the Owner, Then allowed.
- Evidence: BE `AccessPolicyEngine`, `EffectiveResourceAccess`, `PostgresAccessFactsProvider` · Tests `EffectiveBoardAccessTests`, `ResourceLevelEnforcementMatrixTests`, `BoardManagementLevelTests`, `GovernanceResourcePermissionFlowTests`, `PostgresAccessFactsProviderTests` · Real e2e `frontend/e2e/real/guest-permission.real.e2e.spec.ts` (partial) · Design none · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 5 (board and page: before the grant 404, after it 200, after removal 404)
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: `EffectiveBoardAccessTests`, `ResourceLevelEnforcementMatrixTests`, `GovernanceResourcePermissionFlowTests` (Board and Page matrices: delete, trash, comment, deny, expiry, same-priority deny). Real: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 5 (a Guest without a grant reads neither the board nor the page; after a Viewer grant reads both; after removal reads neither). Design: none by catalog. The archived-board rule stays the owner decision of 2026-10-30 and was not touched.

### UC-GOV-E02 Space-derived access
- Capability: E Effective permission evaluation (team spec, Governance list)
- Actors and permission: Server; Space role mapped to a level
- Preconditions: A resource placed in a Space.
- Input: Actor, Space, resource.
- Output: Space Admin gives Manager, Member Editor, Viewer Viewer; Private Spaces stop Member and Viewer inheritance; Admin always passes.
- Main flow: 1. Compute effective Space access (explicit entries, Team entries, ancestors, open Space default). 2. Map to a level. 3. Apply thresholds.
- No-op / rejection / concurrency / retry: Unknown Space closure: deny. A Private resource ignores Space roles.
- UI states: permission denied, empty
- Rules: [Governance §23, §23.1, §23.3-§23.4](../../product/governance.md) GOV-007, GOV-025, GOV-027, GOV-028; Workspace Spaces: see [Workspaces use cases](workspaces.md).
- Acceptance: Given Space S with a Viewer, When they edit a Board in S, Then denied; When they view it, Then allowed.
- Evidence: BE `AccessPolicyEngine`, `EffectiveResourceAccess`, `PostgresAccessFactsProvider` · FE Space pages `frontend/e2e/mock/space-members.mock.e2e.spec.ts` · Tests `EffectiveBoardAccessTests`, `BoardChildAccessMatrixTests` · Real e2e none · Design `Final-Space`
- State: DONE. Built end to end (the engine maps Space roles to levels, a Private resource ignores Space roles; the Space pages exist). Tested: Application `EffectiveBoardAccessTests` (`SpaceMember_OnAWorkspaceBoardInTheSpace_IsEditor_FromTheSpace`, `SpaceRoles_NeverReachAPrivateBoard_ButTheExplicitGrantDoes`, `HigherOfExplicitAndSpace_Wins_AndTheExplicitGrantIsTheSourceOnATie`, `ASpaceTheClosureDoesNotKnow_GivesNoSpaceDerivedAccess_ToAnyRole` and `ASpaceTheClosureDoesNotKnow_NeverRemovesAnExplicitGrant`: an unknown Space closure denies for Member, Admin and Guest), `BoardChildAccessMatrixTests`; Space pages `space-members.mock.e2e.spec.ts`.

### UC-GOV-E03 A Team is an evaluated subject
- Capability: E Effective permission evaluation (team spec, Governance list)
- Actors and permission: Server; Team grants
- Preconditions: A grant addressed to a Team.
- Input: Actor, resource.
- Output: The actor holds the Team's grants only while an active member of an active Team of the same workspace.
- Main flow: 1. Facts provider loads Team memberships. 2. Engine includes Team entries.
- No-op / rejection / concurrency / retry: Removing the member or archiving the Team revokes on the next evaluation.
- UI states: permission denied
- Rules: [Governance §23.2](../../product/governance.md) GOV-026.
- Acceptance: Given a Team grant, When the Team is archived, Then members lose the derived access.
- Evidence: BE `AccessPolicyEngine`, `EffectiveResourceAccess`, `PostgresAccessFactsProvider` · Tests `backend/tests/Notrelix.Integration.Tests/Governance/PostgresAccessFactsProviderTests.cs` · Real e2e none · Design none · Tests `backend/tests/Notrelix.Integration.Tests/Workspaces/OrgTree/BoardSharingIntegrationTests.cs` (`ATeamGrant_ReachesAPrivateBoard_OnlyWhileThePersonIsActiveInAnActiveTeam`: an active member holds the Team grant on a Private Board; leaving the Team ends it on the next read; archiving the Team ends it for every member) · FE Team rows in the Board Share picker (UC-GOV-D02, Lead decision L16)
- State: DONE (gov-implementing PR). Built: proof through the real pipeline on PostgreSQL that a Team grant is evaluated only for an active member of an active Team of the workspace and that a removal or an archive takes effect on the next read. The Team picker in the Board Share dialog is the web surface; a person who lost the Team answers the identical NotFound.

### UC-GOV-E04 Board child resources are authorized through their Board
- Capability: E Effective permission evaluation (team spec, Governance list)
- Actors and permission: Server; child action mapped to Board level
- Preconditions: An item, comment, field, view, label, form or saved filter.
- Input: Actor, child id, action.
- Output: Decision equals the Board decision; a personal saved filter is NotFound to others.
- Main flow: 1. Resolve the child's Board. 2. Evaluate Viewer for read, Commenter for comment, Editor for change, Manager for board management.
- No-op / rejection / concurrency / retry: Child of an archived or deleted Board: NotFound. A child accepts only Board-child actions.
- UI states: permission denied, read-only
- Rules: [Governance §23.6](../../product/governance.md) GOV-033.
- Acceptance: Given a Viewer, When they edit an item, Then denied. Given a Commenter, When they comment, Then allowed.
- Evidence: BE `AccessPolicyEngine`, `EffectiveResourceAccess`, `PostgresAccessFactsProvider` · Tests `BoardChildAccessMatrixTests`, `BoardChildHardeningTests`, `BoardTemplateManagementLevelTests` · Real e2e none · Design none · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1 (a Guest without a grant: the board, its item and a write answer 404 with the same body shape as a made-up id; the board list is empty for the Guest and holds the board for a Member)
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: `BoardChildAccessMatrixTests`, `BoardChildHardeningTests`, `BoardTemplateManagementLevelTests`. Real: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1 (an item of a board the Guest cannot see answers 404 like a made-up item id; a write to the hidden board changes nothing). Design: none.

### UC-GOV-E05 Collections return what a single read would allow
- Capability: E Effective permission evaluation (team spec, Governance list)
- Actors and permission: Server; `ViewBoard`, `ViewPage`, Space visibility
- Preconditions: A list, tree, search or My Work request.
- Input: Query.
- Output: Only allowed resources, filtered inside the query.
- Main flow: 1. Query joins access facts. 2. Result equals the single-read decision.
- No-op / rejection / concurrency / retry: Never load all then hide in memory. Unknown Space closure: deny.
- UI states: loading, empty
- Rules: [Governance §23.5, §62-§63](../../product/governance.md) GOV-019, GOV-029; WGREQ170.
- Acceptance: Given 100 boards and 10 allowed, When listed, Then 10 and the query plan filters in SQL.
- Evidence: BE Board, Page, Space list queries · Tests parity tests in `backend/tests/Notrelix.Integration.Tests/Governance/GovernanceResourcePermissionFlowTests.cs` · Real e2e `frontend/e2e/real/guest-permission.real.e2e.spec.ts` · Design none · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1 (a Guest without a grant: the board, its item and a write answer 404 with the same body shape as a made-up id; the board list is empty for the Guest and holds the board for a Member)
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: board, page and space list parity in `GovernanceResourcePermissionFlowTests`. Real: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1 (the Guest lists no board; a Member lists the board) and `guest-permission.real.e2e.spec.ts` (the Guest's list is empty). Not covered here and left to the performance lane: a load test at scale. Design: none.

### UC-GOV-E06 Return the same NotFound to people without access
- Capability: E Effective permission evaluation (team spec, Governance list)
- Actors and permission: Server; none
- Preconditions: A request for a resource the actor cannot see.
- Input: Resource id.
- Output: A response identical in status, body and timing class to a missing resource.
- Main flow: 1. Locator and engine deny. 2. Pipeline maps to NotFound.
- No-op / rejection / concurrency / retry: 403 is allowed only where the actor can see the resource but lacks the action.
- UI states: not found
- Rules: [Governance §6](../../product/governance.md) GOV-025; WGREQ086, WGREQ155.
- Acceptance: Given a Private Board, When a non-member reads it, Then the body equals that of a random id.
- Evidence: BE `AccessPolicyEngine`, `EffectiveResourceAccess`, `PostgresAccessFactsProvider` · Tests `GovernanceResourcePermissionFlowTests` · Real e2e `frontend/e2e/real/guest-permission.real.e2e.spec.ts` (accepts 403 or 404) · Design none · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1 (the Owner lists roles 200, a Member and a Guest get 403, a person outside the workspace gets the answer of a made-up workspace, byte shape equal); `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1 (a Guest without a grant: the board, its item and a write answer 404 with the same body shape as a made-up id; the board list is empty for the Guest and holds the board for a Member)
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: `GovernanceResourcePermissionFlowTests`, pipeline mapping to `NotFoundException(kind, id)`. Real: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1 asserts status 404 for both and equal body shape (ids and trace removed) for the workspace, the board, the item and a write, as seen by a person outside the workspace and by a Guest; the older `guest-permission.real.e2e.spec.ts` still accepts 403 or 404 and is superseded by it for this rule. Design: none.

### UC-GOV-E07 Fail closed when facts are missing, stale or unavailable
- Capability: E Effective permission evaluation (team spec, Governance list)
- Actors and permission: Server; none
- Preconditions: Facts provider error, unknown role, unresolved resource.
- Input: Any request.
- Output: Deny; no default allow; the error is logged without secrets.
- Main flow: 1. Provider fails. 2. Pipeline denies. 3. A trace id is returned.
- No-op / rejection / concurrency / retry: Placeholder cache versions such as `unknown` never allow.
- UI states: error, permission denied
- Rules: [Governance §52](../../product/governance.md) GOV-015; WGREQ085, WGREQ151, WGREQ159.
- Acceptance: Given the provider throws, When a request runs, Then denied and no data returned.
- Evidence: BE `AccessControlBehavior` · Tests `backend/tests/Notrelix.Architecture.Tests/Authorization/AuthPipelineArchitectureTests.cs`, `HandlerAuthorizationBypassArchitectureTests.cs` · Real e2e none · Design none · Tests `backend/tests/Notrelix.API.Tests/Contracts/AccessFactsOutageFailClosedTests.cs` (fault injection through the HTTP pipeline), `backend/tests/Notrelix.Application.Tests/Common/Behaviors/AccessControlBehaviorTests.cs` (`Facts_provider_fault_fails_closed_and_never_runs_the_handler`)
- State: DONE (gov-implementing PR). Built: with the access-facts provider throwing, a protected request answers 500 with a trace id and a body that carries no internal text, and its handler never runs; with healthy facts the same request reaches the handler. Mutation proof: with the failure converted into owner facts the same test fails (200 instead of 500); restored, green.

### UC-GOV-E08 Permission-sensitive cache carries scope and version
- Capability: E Effective permission evaluation (team spec, Governance list)
- Actors and permission: Server; none
- Preconditions: A cached access fact.
- Input: Workspace, subject, resource, policy and membership versions.
- Output: A cache hit only when every dimension matches; invalidation on member, role, policy, grant, share-link and Team change.
- Main flow: 1. Cache keyed by scope. 2. Change bumps version. 3. Next read misses.
- No-op / rejection / concurrency / retry: Cache outage falls back to the source, not to allow.
- UI states: none; server-only use case
- Rules: [Governance §56-§58, §84](../../product/governance.md) GOV-017; WGREQ059, WGREQ153, WGREQ161, WGREQ169.
- Acceptance: Given a grant revoked, When the subject reads again, Then denied immediately.
- Evidence: BE `Notrelix.Infrastructure/Data/Governance/Projections/ResourcePermissionInheritanceCacheEntry.cs` · Tests none named for invalidation · Real e2e none · Design none · Tests `backend/tests/Notrelix.Architecture.Tests/Authorization/PermissionDecisionCacheArchitectureTests.cs`, `BoardSharingIntegrationTests.ARevokedUserGrant_DeniesTheVeryNextRead_WithNoCacheInBetween`
- State: DONE (gov-implementing PR). Built: no cache sits on the decision path. Access facts are read at the source on every request, so a revoke, member removal, policy or Team change is effective on the next read; an architecture test fails if the decision path references a cache type or anything reads the unused projection table `ResourcePermissionInheritanceCacheEntry`, and an Integration test shows a revoked grant denies the very next read. A cache needs the version-keyed invalidation of GOV-017 and its tests first. Lead decision L19.

### UC-GOV-E09 Realtime access ends when authority ends
- Capability: E Effective permission evaluation (team spec, Governance list)
- Actors and permission: Connected user; view right of the subscribed resource
- Preconditions: An open subscription.
- Input: Subscribe request; later a revoke, removal, policy or Private change.
- Output: Future events stop; the client leaves or refetches the protected state.
- Main flow: 1. Subscription is authorized when opened. 2. A revoke fact triggers re-check or close. 3. The client refetches and shows NotFound.
- No-op / rejection / concurrency / retry: A late event of the old scope never overwrites new state.
- UI states: permission denied, offline, conflict
- Rules: [Governance §59-§61](../../product/governance.md) GOV-018, GOV-011; WGREQ142.
- Acceptance: Given a connected Guest, When their grant is revoked, Then no further Board events reach them without a reconnect.
- Evidence: BE `Notrelix.API/Realtime/RealtimeAuthorization.cs` (authorizes at subscribe) · Tests `backend/tests/Notrelix.Application.Tests/Common/Realtime/RealtimeSubscriptionAuthorizationTests.cs` · Real e2e none · Design none · Tests `backend/tests/Notrelix.API.Tests/Realtime/RealtimeConnectionTests.cs` (`A_revoked_board_grant_ends_only_the_board_stream_and_no_later_event_reaches_the_client`, `A_workspace_access_signal_revokes_the_subscription_at_once_without_waiting_for_the_periodic_pass`, `Revoked_membership_ends_the_subscription_at_the_next_reauthorization`), web `frontend/packages/foundation/realtime/src/__tests__/realtime-gateway.unit.test.ts`, `frontend/apps/web/src/__tests__/doc-page-lost-while-open.component.test.tsx`
- State: DONE (gov-implementing PR). Built: a connected subscription is revoked at once by an access signal and by the periodic pass; the revoked board stream is removed and no later event of its scope reaches the client while the other subscriptions stay open; the client leaves and shows the no-longer-open state without a reload (real-stack checks of 2026-10-31 stay as the browser evidence).

### UC-GOV-E10 Export, search and analytics keep source authorization
- Capability: E Effective permission evaluation (team spec, Governance list)
- Actors and permission: Any reader; view right plus export right
- Preconditions: An export, search or drill-down.
- Input: Query or export request.
- Output: Results contain only resources the actor may view; export requires the view right, excludes Guests, and is audited.
- Main flow: 1. Query applies the single-read decision. 2. Export records an audit entry.
- No-op / rejection / concurrency / retry: Projected data never exposes an inaccessible resource.
- UI states: permission denied, empty
- Rules: [Governance §62, §64, §83](../../product/governance.md) GOV-019; Lead decision L14; Product decision (owner, 2026-10-30) 76.15. Owners: Work Management, Analytics.
- Acceptance: Given a Guest, When they request an export, Then denied.
Evidence: BE `CreateBoardExportCommandHandler` (Guest refused with `work-management.export-guest`; `BoardExported` audit entry), `ExportAuditLogQuery` (`AuditLogExport`), the Chat export audit · Tests Application `BoardExportAuditTests`, `BoardExportTests` · Real e2e none · Design none
- State: DONE - Each export in the product keeps the source authorization and leaves an audit entry: the Board export refuses a Guest and now writes `BoardExported` (format, scope, filter) to the workspace audit log (`BoardExportAuditTests`); the audit-log export is Owner-only and writes `AuditLogExport` (UC-GOV-H03); the chat export is audited by the Chat audit (UC-CHT). Analytics reports follow the same rule in the Analytics catalog. Lane decision 2026-12-13: the entry carries the request, not the file or its rows.

### UC-GOV-E11 Entitlement and permission stay separate
- Capability: E Effective permission evaluation (team spec, Governance list)
- Actors and permission: Server; both decisions
- Preconditions: A feature with a plan limit.
- Input: Actor, action, plan.
- Output: Both must allow; a plan never grants a resource right and a resource right never creates entitlement.
- Main flow: 1. Entitlement port answers. 2. Authorization answers. 3. Both required.
- No-op / rejection / concurrency / retry: No Billing yet: the port allows (owner decision 76.2).
- UI states: none; server-only use case
- Rules: [Governance §10-§11, §77](../../product/governance.md) GOV-003; WGREQ124-WGREQ125; Product decision (owner, 2026-10-30) 76.2.
- Acceptance: Given an entitled plan, When the actor lacks the right, Then denied.
- Evidence: BE entitlement port in Application Common · Tests `backend/tests/Notrelix.Architecture.Tests` boundary rules · Real e2e none · Design none · Tests `backend/tests/Notrelix.Application.Tests/Features/Governance/EntitlementPermissionSeparationTests.cs`
- State: DONE (gov-implementing PR). Built: Billing now supplies the plan answer; the engine denies unless both the role and the plan allow (table of four cases), a plan never lifts a missing right and the denial message names the plan, not the role. No Work Management request carries a plan gate (owner decision 76.2). Mutation proof: with the subscription guard removed two cases fail; restored, six pass.

### UC-GOV-E12 Show permission state in the UI as a projection of the server
- Capability: E Effective permission evaluation (team spec, Governance list)
- Actors and permission: Any user; none (derived)
- Preconditions: A screen that depends on a right.
- Input: Server capability or denial.
- Output: Controls are enabled, disabled with a reason, or absent; protected content never flashes while unresolved.
- Main flow: 1. Load shows a safe loading state. 2. Result enables or disables. 3. A 403 or NotFound from the server wins over any local flag.
- No-op / rejection / concurrency / retry: A local `canEdit` is never authoritative.
- UI states: loading, permission denied, read-only, destructive controls inactive
- Rules: [Governance §91-§95](../../product/governance.md) GOV-023; WGREQ155.
- Acceptance: Given a Viewer, When the board opens, Then edit controls are disabled with a reason.
- Evidence: FE `frontend/packages/foundation/platform/src/permissions/ability.ts`, `core.ts`, `frontend/apps/web/src/router/guards/require-permission.ts`, `frontend/packages/ui/web/src/components/feedback/forbidden-state.tsx` · Tests `frontend/packages/foundation/platform/src/__tests__/platform-boundaries.unit.test.ts` · Real e2e none · Design `Final-States`
- State: DONE. Built end to end (loading state, disabled or absent controls, the forbidden state, the server read wins over a local flag). Tested: `frontend/apps/web/src/router/guards/require-permission.unit.test.ts`, `frontend/packages/foundation/platform/src/__tests__/platform-boundaries.unit.test.ts`, and `frontend/apps/web/src/shell/workspace/__tests__/board-share-dialog-policy-and-locator.component.test.tsx` (`UC-GOV-E12`: the board access read says Manager while the sharing read says not, and the dialog offers no invite and no level change; a manager gets both). A refused write shows the server's reason (`failure-toast.unit.test.ts`). Axe: the forbidden state is part of the `ui-web.feedback.states` surface scanned by `e2e/ui/ui-manifest.a11y.spec.ts` (`pnpm test:ui:a11y`).

### UC-GOV-E13 Explain why a person can or cannot do an action
- Capability: E Effective permission evaluation (team spec, Governance list)
- Actors and permission: Workspace Owner or Admin; `ReadAudit`
- Preconditions: The target is an active member of the workspace.
- Input: Workspace id, user id, action, optional resource kind and id.
- Output: The decision (Allowed, Forbidden or NotFound), the stored and effective role, the custom role, the sources and the ordered steps; one audit line per check.
- Main flow: 1. Pick a person and an action. 2. Read the decision, its sources and its steps.
- No-op / rejection / concurrency / retry: A Member or Guest asking is refused (403); an unknown member is NotFound; an unknown action is a validation error. The decision is the engine's own result over the same facts a real request reads; the steps explain it and never decide.
- UI states: loading, permission denied, error
- Rules: owner decision 2026-10-31.
- Acceptance: Given a Member with a role that removes CreateBoard, When an Owner asks about CreateBoard, Then the decision is Forbidden and a step names the role removal.
- Evidence: BE `Features/Governance/Roles/Queries/ExplainAccessQuery.cs`, `GET /api/v1/workspaces/{workspaceId}/access-explanations` · FE `features/workspace/src/web/members/member-access-check.tsx`, route `/workspaces/$workspaceId/access`, governance `createUseAccessExplanation` · Tests `member-access-check.component.test.tsx`, `workspace-roles.unit.test.ts` · Real e2e none · real-stack check 2026-10-31: Allowed without a role, Forbidden with a role that removes CreateBoard (steps: membership, custom-role, baseline, role-removes, result), a resource-level question on a board returned its sources, a Member asking got 403, an unknown member 404, a bad action 400, 4 audit rows for 4 checks, commit b6f91c17f
- State: DONE. Screen: Workspace setup › Access check (pick a person, an action and the whole workspace or a board; the server's answer shows the conclusion, where the permission comes from, the steps in decision order with the deciding one marked, and how to change a refusal; opened from a member row with that person chosen). Decided here: a Member or Guest who opens the page, or whose check the server refuses with 403, is told that only the workspace Owner and Admins can use it (new copy `customRoles.access.forbidden`, vi and en). Tested: `member-access-check.component.test.tsx` (checking state holds Check, a failed check, the forbidden notice, a person who left, the refusal sources and steps), `apps/web/src/__tests__/workspace-access-check-page.component.test.tsx` (Member and Guest see the notice, an Admin sees the prompt and no call goes out, no notice before the role is known), `workspace-roles.unit.test.ts`. Real-stack check 2026-10-31: see Evidence (commit b6f91c17f). Documents as objects and the per-step names of rules and grantors wait for the API.

## Capability F: Protected operation integration

### UC-GOV-F01 Declare the resource and action on every request
- Capability: F Protected operation integration (team spec, Governance list)
- Actors and permission: Developer; none
- Preconditions: A new command or query.
- Input: Request type implementing the requirement markers.
- Output: The pipeline enforces authorization before the handler.
- Main flow: 1. Implement the markers. 2. The behavior runs before the handler. 3. Architecture tests reject a request without a declaration or with a handler-local role check.
- No-op / rejection / concurrency / retry: A bypass fails the build.
- UI states: none; server-only use case
- Rules: [Governance §5-§7, §107](../../product/governance.md) GOV-001, GOV-002, GOV-005; WGREQ087-WGREQ090, WGREQ185; certification P2B-CERT-006.
- Acceptance: Given a request with no marker, When tests run, Then the architecture suite fails.
- Evidence: BE `AccessControlBehavior`, `IRequirePermission` · Tests `AuthPipelineArchitectureTests`, `HandlerAuthorizationBypassArchitectureTests`, `UseCaseSecurityClassificationTests` · Real e2e none · Design none · Foundation lane proof: Architecture filter run, 62 passed, 0 skipped
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: Architecture `AuthPipelineArchitectureTests`, `HandlerAuthorizationBypassArchitectureTests`, `UseCaseSecurityClassificationTests`, `PipelineFreezeArchitectureTests` (62 passed with the endpoint and CSRF inventory tests, run 2026-11-03). Real e2e: not applicable, the rule is a build-time gate; its run-time effect is shown by `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1. Frontend and design: none.

### UC-GOV-F02 Authorize background and system actions explicitly
- Capability: F Protected operation integration (team spec, Governance list)
- Actors and permission: System, Automation, Integration principal; internal principal contract
- Preconditions: A job, consumer or automation acts for a workspace.
- Input: Principal, workspace, action.
- Output: The action runs under an explicit principal with workspace scope; it cannot exceed what that principal may do.
- Main flow: 1. The consumer sets tenant context. 2. The internal principal contract is checked. 3. RLS applies.
- No-op / rejection / concurrency / retry: Creating an automation does not freeze its author's rights forever (Automation owns the model).
- UI states: none; server-only use case
- Rules: [Governance §81-§82, §59](../../product/governance.md); WGREQ091, WGREQ126-WGREQ127; certification P2B-CERT-016.
- Acceptance: Given a consumer without tenant context, When it handles a message, Then it fails closed.
- Evidence: BE `InternalPrincipal` rules · Tests `backend/tests/Notrelix.Architecture.Tests/Authorization/InternalPrincipalArchitectureTests.cs`, `SystemContextUsageTests.cs`, `RlsPrincipalScopeArchitectureTests.cs` · Real e2e none · Design none · Tests `backend/tests/Notrelix.Infrastructure.Tests/Messaging/TenantContextConsumeFilterScopedEventTests.cs` (`WorkspaceEvent_WithNullAccountId_IsRejectedBeforeConsumer`, `WorkspaceEvent_WithEmptyAccountId_IsRejectedBeforeConsumer`), `backend/tests/Notrelix.Application.Tests/Features/Automation/Executions/AutomationExecutorIdentityTests.cs`
- State: DONE (gov-implementing PR). Built: a consumer of a workspace event with no tenant context is refused before the consumer runs; an automation acts as its executor, and an executor who lost the permission or the view of the target disables the rule instead of acting; background loops and consumers connect as the worker principal (architecture tests above).

### UC-GOV-F03 Record audit evidence for permission grant and revoke
- Capability: F Protected operation integration (team spec, Governance list)
- Actors and permission: System; none
- Preconditions: A grant or revoke commits.
- Input: Actor, action, target resource.
- Output: An `EnterpriseAuditLog` row in the same transaction with outcome Succeeded, workspace, actor and resource.
- Main flow: 1. Handler calls the audit service before commit. 2. The row commits with the change.
- No-op / rejection / concurrency / retry: A failed change leaves no audit row. Metadata holds no secret. Before and after payloads are not filled today.
- UI states: none; server-only use case
- Rules: [Governance §65-§70](../../product/governance.md) GOV-020, GOV-021; WGREQ105-WGREQ110.
- Acceptance: Given a revoke, When committed, Then an audit row with action `RevokeResourcePermission` exists.
- Evidence: BE `Notrelix.Infrastructure/Auditing/AuditService.cs`, `GrantResourcePermissionCommandHandler` · Tests `GovernanceResourcePermissionFlowTests` · Real e2e none · Design none · BE `Application/Common/Auditing/IAuditService.cs` (`AuditChange`)
- State: DONE. The audit row carries the subject (type and id), the level before and after (a level word, no secret), the correlation and causation ids, and the client address and user agent read from the request; a grant at the level the subject already holds records nothing; a failed change leaves no row. Tested: Integration `GovernanceResourcePermissionFlowTests.Grant_RecordsOneAuditRow_WithSubjectLevelAndCorrelation_AChangeRecordsTheLevelBeforeAndAfter` (fields, no before on a first grant, only a `level` key), `Grant_AtTheLevelTheSubjectAlreadyHolds_RecordsNoSecondAuditRow`, `AFailedGrant_LeavesNoAuditRow_AndNoPermission` (outside subject and stale version), `Revoke_RecordsTheSubjectAndTheLevelItHeld`, and the existing revoke assertions. The test host fakes the client address and agent, so those two columns are not asserted; the read path is UC-GOV-H02.

### UC-GOV-F04 Audit every high-impact governance and administration change
- Capability: F Protected operation integration (team spec, Governance list)
- Actors and permission: System; none
- Preconditions: Any change listed below commits.
- Input: Actor, action, target, before and after (safe).
- Output: An audit row for: role change, member add/remove/suspend, API token issue/revoke, share-link create/disable, sharing policy change, workspace lifecycle, guest invite/accept, audit-log read, export.
- Main flow: 1. Each handler records through the audit service. 2. A test per action proves the row.
- No-op / rejection / concurrency / retry: Today only grant, revoke, resource invitations, accept and Board access changes are audited.
- UI states: none; server-only use case
- Rules: [Governance §69-§70](../../product/governance.md) GOV-021; WGREQ104-WGREQ108; Lead decision L3. Enterprise baseline: Atlassian, Slack, Notion.
- Acceptance: Given an Owner changes a member's role, When committed, Then an audit row exists.
- Evidence: BE `IAuditService` callers (workspace invitation create, cancel and accept: `Invitations/Commands/InviteMember`, `CancelInvitation`, `Invitations/Services/InvitationAcceptanceService.cs`) in `backend/src/Notrelix.Application/Features/Workspaces` (`Audit/WorkspaceChangeAudit.cs`: member add, remove, suspend, activate, leave, role change; space and team membership; invitation role change; ownership transfer; workspace create, archive, unarchive, slug change; sharing policy before and after) and the token cascade (`Identity/ApiTokens/Services/IdentityApiTokensProvider.cs`) · Tests Integration `backend/tests/Notrelix.Integration.Tests/Rls/WorkspaceChangeActorAppRoleTests.cs` (a Space Admin adds, changes and removes a member; a plain Member is refused team and invitation changes and a token revoke, with no row; a leaver's token revocation row names the leaver; an Owner changes an invitation role, creates a workspace, transfers ownership with one row per party; a plain Member reads no governance row), `WorkspaceGovernanceAuditAppRoleTests.cs` (owner rows, leaver row), Application `LeaveWorkspaceHandlerTests` and `IdentityApiTokensProviderTests` · Real e2e none · Design none
- State: DONE. Built and proven on the application role: the rows of role change, member add, remove, suspend, activate and leave, space and team membership, invitation role change, ownership transfer, workspace create, archive, unarchive and slug change, sharing policy, and the token cascade. This lane adds the workspace invitation rows: `WorkspaceInvitationCreated` (`InviteMember`, and each address of `InviteMembers` through it; refused, invalid and duplicate addresses write none), `WorkspaceInvitationCancelled` (`CancelInvitation`, only for a pending invitation that changes status; a repeat cancel writes none), and `WorkspaceInvitationAccepted` (a plain workspace invitation admitting its invitee; resource invitations keep `AcceptResourceInvitation`). Proven: Integration `WorkspaceChangeActorAppRoleTests.Owner_InvitesAPerson_AndCancelsTheInvitation_...` and `PlainMember_CannotInvite_AndWritesNoInvitationRow` (application role, RLS enforced; a plain Member reads no invitation row; no address in any row), Application `AcceptInvitationByIdTests.AcceptingAWorkspaceInvitation_WritesOneRow_NamingTheInvitation`. Decisions: accept is audited (output list names accept); decline and resend are not audited (not in the output list; resend creates and ends no invitation); a workspace link invite has no separate command (the link is built into the email); audit-log read and export are not part of F04 (UC-GOV-H02 and H03, coordinator decision). The merge gate is green: the PR (#944) merged into develop with CI passing, so no gap is open.

### UC-GOV-F05 Audit denied attempts on security-sensitive actions
- Capability: F Protected operation integration (team spec, Governance list)
- Actors and permission: System; none
- Preconditions: A denial on a governed action.
- Input: Actor, action, resource, reason code.
- Output: An audit row with outcome Denied for the governed set only; no row for ordinary read denials.
- Main flow: 1. The pipeline flags the governed set. 2. Denial writes a row outside the failed transaction.
- No-op / rejection / concurrency / retry: Rate-limited per actor to avoid noise.
- UI states: none; server-only use case
- Rules: [Governance §71](../../product/governance.md); Lead decision L4.
- Acceptance: Given a Member calls `ManageApiTokens`, When denied, Then a Denied audit row exists.
- Evidence: BE `Notrelix.Application/Common/Behaviors/AccessControlBehavior.cs` (the refusal hook, `DeniedAttemptPolicy` governed set), `Notrelix.Infrastructure/Auditing/DeniedAttemptRecorder.cs` (own transaction, workspace scope, per-actor window) · Tests `backend/tests/Notrelix.Integration.Tests/Rls/DeniedAttemptAuditAppRoleTests.cs` (app role, RLS enforced: the 403 is unchanged, a row with outcome Denied names the Member, a non-member gets the unknown-id 404 and no row, identical repeats write one row, Admin and Owner read the rows and a Member reads none) · `backend/tests/Notrelix.Application.Tests/Common/Behaviors/DeniedAttemptAuditTests.cs` (governed denial recorded once, ordinary denial not, a failing recorder leaves the Forbidden unchanged) · Real e2e none · Design none
- State: DONE (gov-denied-audit PR). Built: the governed set is declared once (`ManageApiTokens`, `ManageBoardPermission`, `ManagePagePermission`, `SharePage`, `ShareBoardView`, `ChangeMemberRole`, `ReadAudit`; Lead decision L4). The row carries action `AccessDenied`, outcome `Denied`, the resource when the request names one, and metadata of the permission name and decision code only (no body, token or secret). A non-member is answered NotFound before the pipeline's permission check, so the recorder is never reached for one; the recorder also needs the workspace scope to admit the insert. Window: one row per (workspace, actor, action) per 5 minutes. Repeats inside the window are counted and written as `suppressedSince` in the next row for that key. At most 200 tracked keys per workspace and 10,000 per process, with 8 keys reserved per workspace so a busy workspace cannot starve a new one. When a cap is hit and no key has expired, the denial is counted and written as `overflowSince` in the next row of that workspace. The write uses its own 5 second timeout, not the request's token, and a failed or timed-out write gives its counts back. Decision: a process-local window, so N instances may write up to N rows per window.

## Capability G: Share-link lifecycle and policy
- State: IMPLEMENTING - Owner question: the stored-rule migration on a rename (§85: stored rules, roles, templates, audit mappings) is not in the code, so its test cannot be written yet. Build it with the first rename, or now?

### UC-GOV-G01 Create a share link for a Board or Page
- Capability: G Share-link lifecycle and policy (team spec, Governance list)
- Actors and permission: Board or Page sharer; `ShareBoardView` or `SharePage` (Editor); other kinds `ManageWorkspace`
- Preconditions: Resource visible; workspace sharing policy allows links (UC-GOV-G06).
- Input: Resource kind and id, level, optional expiry.
- Output: An Active link with a token hash stored; the raw token is returned once in the create response; audit entry; `ShareLinkCreated` fact.
- Main flow: 1. Open Share. 2. Create link with level and expiry. 3. Copy the URL (shown once). 4. The link appears in the list (UC-GOV-G04).
- No-op / rejection / concurrency / retry: Policy Disabled: refused. Expiry in the past: 422. Level above Commenter: 422 (Lead decision L5). Retry: needs an idempotency key so a retry returns the first link. Raw token never goes to logs, audit or events.
- UI states: validation error, permission denied, pending, success (URL shown once)
- Rules: [Governance §31-§39](../../product/governance.md) GOV-010, GOV-032; WGREQ097-WGREQ102, WGREQ156; Lead decisions L5, L6.
- Acceptance: Given an Editor, When they create a link at Viewer with a 7-day expiry, Then the response holds one raw token and the stored row holds only its hash.
- Evidence: BE `POST /api/v1/resources/{resourceType}/{resourceId}/share-links` (Governance.ShareLinks.Create, `CreateShareLinkCommand`) · FE none (Share dialog offers only 'copy link' of the resource address) · Domain `Notrelix.Domain/Governance/ShareLinks/ShareLink.cs`, `ShareLinkTokenHash.cs` · Tests `backend/tests/Notrelix.Domain.Tests/Governance/ShareLinks/ShareLinkTests.cs`, `ShareLinkBoundaryTests.cs`, `ShareLinkTokenHashTests.cs` · Application tests `backend/tests/Notrelix.Application.Tests/Features/Governance/CreateShareLinkHandlerTests.cs`, `CreateShareLinkWorkspacePolicyTests.cs`, `CanonicalKindValidatorsTests.cs` · Migration `backend/src/Notrelix.Infrastructure/Data/Migrations/20261109135108_AddShareLinkLevel.cs` · Real e2e none · Design `Final-Share` (link row) · Tests `CreateShareLinkHandlerTests` (`Handle_RefusesAnExpiryBeyondTheNinetyDayMaximum_AndStoresNothing`, `Handle_AcceptsAnExpiryAtTheNinetyDayMaximum`); FE Page Share dialog public link section (UC-GOV-G04, Lead decision L17); Integration `GovernanceResourcePermissionFlowTests` run
- State: DONE (gov-implementing PR). Built: the open Owner questions are closed by Lead decision L20: the maximum life of a link is 90 days for every workspace (`Governance_ShareLink_ExpiryTooFar`, 400), the create call takes no idempotency key (a replay would have to store the raw token; a lost answer makes a second link that the list shows and the sharer can turn off), and the three expiry refusals answer 422 as L5 says, mapped by rule code. Pages create links from the Share dialog with a 7, 30 or 90 day choice and the address shown once; Board links stay server-only (L17).

### UC-GOV-G02 Revoke (disable) a share link
- Capability: G Share-link lifecycle and policy (team spec, Governance list)
- Actors and permission: Board or Page sharer, workspace Owner; the resource's share action (`ShareBoardView` on a Board, `SharePage` on a Page, other kinds `ManageWorkspace`), the same action as creating a link there (decided 2026-10-30)
- Preconditions: The link exists.
- Input: Resource kind, resource id, link id.
- Output: Status Disabled; access through the link ends at once; `ShareLinkDisabled` fact; audit entry.
- Main flow: 1. Open the link row. 2. Revoke. 3. Confirm.
- No-op / rejection / concurrency / retry: Already Disabled: no-op (204). Link of another resource or workspace: NotFound (the link's kind and id are compared with the route's, so a Board manager cannot turn off a link on a board they do not manage).
- UI states: destructive confirmation, pending, permission denied
- Rules: [Governance §34, §36](../../product/governance.md) GOV-011; WGREQ102, WGREQ149.
- Acceptance: Given an active link, When revoked, Then a visitor with the old URL is denied on the next request.
- Evidence: BE `DELETE /api/v1/resources/{resourceType}/{resourceId}/share-links/{shareLinkId}` (Governance.ShareLinks.Disable, `DisableShareLinkCommand`, `ShareLinks/ShareLinkResources.cs` shared with create) · FE `frontend/packages/product/docs/web/src/components/doc-public-link-section.tsx` (the Share dialog's public link section: each open link with "On · ends {date}", Turn off, an inline confirmation "Anyone using it loses access at once", Keep it), host `frontend/apps/web/src/shell/docs/use-doc-page-host.ts`, hooks `frontend/packages/product/docs/state/src/query/hooks/use-public-links.ts` (a 403 hides the section) · Domain `Notrelix.Domain/Governance/ShareLinks/ShareLink.cs`, `ShareLinkTokenHash.cs` · Tests `backend/tests/Notrelix.Domain.Tests/Governance/ShareLinks/ShareLinkTests.cs`, `ShareLinkBoundaryTests.cs`, `ShareLinkTokenHashTests.cs` · Application tests `backend/tests/Notrelix.Application.Tests/Features/Governance/DisableShareLinkHandlerTests.cs` · Web tests `doc-public-link.interaction.component.test.tsx`, `page-public-link.unit.test.ts`, mock backend `docs-share-links.unit.test.ts` (list, create, disable, another page's link unknown), mock e2e `frontend/e2e/mock/doc-public-link.mock.e2e.spec.ts` (create, list with expiry, turn off after a confirmation, keep it) · Integration tests `backend/tests/Notrelix.Integration.Tests/Governance/GovernanceResourcePermissionFlowTests.cs` (share-link authorization block; written, not run: needs Docker) · Real e2e none (Board links are API-only: `frontend/e2e/real/share-link-disable.real.e2e.spec.ts`) · Design `Final-Share` (link row, no list); the section reuses the dialog's controls
- State: DONE for Pages (lead decision L17, 2026-12-06). The Page Share dialog lists a page's open public links and turns one off after a confirmation; the server revokes at once (audit row, already-off no-op, another resource's link NotFound). Board part: BLOCKED until UC-GOV-G03 decides whether Board links are in scope at all; a Board's link can only be revoked through the API, and the Board Share dialog gets no link section (its policy line stays).

### UC-GOV-G03 A visitor opens a resource through a share link
- Capability: G Share-link lifecycle and policy (team spec, Governance list)
- Actors and permission: Anonymous or signed-in visitor; the link's capability
- Preconditions: An Active, unexpired link whose workspace policy allows links.
- Input: Link token.
- Output: Read of exactly the target resource at the link's level; nothing linked or embedded.
- Main flow: 1. The visitor opens `/p/{linkToken}`. 2. The server reads one page and its text blocks under the anonymous page scope. 3. A bad link of any kind is the same not-found page.
- No-op / rejection / concurrency / retry: Revoked, expired or policy-off: the same denial as an unknown token. Rate limiting and abuse controls are needed.
- UI states: loading, error, permission denied, read-only
- Rules: [Governance §33, §37, §40](../../product/governance.md) GOV-010, GOV-011; WGREQ103, WGREQ156; Product decision (owner, 2026-10-30) 76.4 (no public Board share links in Work Management); owner item 67 (anonymous principal).
- Acceptance: Given an Active link, When a visitor opens it, Then they read the target and no other resource.
- Evidence: BE `GET /api/v1/public/pages/{linkToken}` (`MapPublicPageEndpoints`, `GetPublicPageQuery`, `PublicPageScope`), rate-limit policies `PublicPageReadByIpAndLink` and `PublicPageByLink` · FE `DocPublicPageSurface` and the route `/p/$linkToken` · Tests Integration `PublicPageLinkAppRoleTests` (real PostgreSQL on the application login), Application `PublicPageTests`, frontend `doc-public-page.component.test.tsx`, `public-page-route.component.test.tsx` · Real e2e none · Design Final-Share (Governance)
- State: DONE - Delivered through the Page public link (UC-DCT-A15, DONE): an anonymous read-only principal (database scope `ops.enter_public_page_scope`, no workspace membership), Pages only, one page and its text blocks, never a Board or a linked resource; a revoked, expired, policy-off or unknown token is the same 404; every link expires (7, 30 or 90 days); the public read is limited per address and per link before anything runs; anonymous commenting is not offered. Board links are out of scope (owner decision 2026-10-30, 76.4; register 8 of 2026-12-11). Evidence: BE `GET /api/v1/public/pages/{linkToken}`, `PublicPageLinkAppRoleTests`, `PublicPageTests` · FE `/p/$linkToken`, `doc-public-page.component.test.tsx`.

### UC-GOV-G04 List the share links of a resource
- Capability: G Share-link lifecycle and policy (team spec, Governance list)
- Actors and permission: Board or Page sharer; `ShareBoardView` or `SharePage`
- Preconditions: Resource visible.
- Input: Resource kind and id.
- Output: The open links (Active and unexpired), newest first, at most 50: id, access mode, level, expiry, created time; never the token or its hash. Creator and status are not listed (lead decision L17: only open links are shown, so every row is Active).
- Main flow: 1. The Share dialog loads links.
- No-op / rejection / concurrency / retry: Non-sharer: refused by the same action that makes a link (the dialog hides the section on a 403). Not paged: the newest 50 open links; a page made through the UI has a handful.
- UI states: loading, empty, permission denied
- Rules: [Governance §94](../../product/governance.md); Lead decision L6. Enterprise baseline: Notion, Asana.
- Acceptance: Given two links, When listed, Then two rows without secrets.
- Evidence: BE `GET /api/v1/resources/{resourceType}/{resourceId}/share-links` (Governance.ShareLinks.List, `ListShareLinksQuery.cs`, `ListShareLinksEndpoint.cs`) · FE the public link section of the Page Share dialog (see G02); no Board screen · Tests Application `ListShareLinksQueryTests` (open links of that resource only, newest first, expired, turned-off, other page and other kind absent, 50 cap, the share action per kind), web tests and mock e2e as G02 · Real e2e none · Design `Final-Share` (link row, no list)
- State: DONE for Pages (lead decision L17, 2026-12-06). The list route, its authorization and the Page dialog list shipped; the Output above states what is returned. Board links have the route but no screen until UC-GOV-G03.

### UC-GOV-G05 Link expiry and rotation
- Capability: G Share-link lifecycle and policy (team spec, Governance list)
- Actors and permission: Link sharer; same as G01
- Preconditions: An Active link.
- Input: Expiry on create; a rotate request naming the link. There is no password (owner decision 2026-12-13, register 15).
- Output: Expired links stop authorizing; rotation issues a new token once and invalidates the old at once.
- Main flow: 1. Set expiry on create. 2. Rotate when leaked.
- No-op / rejection / concurrency / retry: Expiry is evaluated server-side; client clocks do not decide. Rotate twice: each returns a new token.
- UI states: validation error, pending; the Rotate action with a confirmation, then the new address shown once with Copy (the created-address panel of a new link).
- Rules: [Governance §37-§39](../../product/governance.md) GOV-010; WGREQ101.
- Acceptance: Given an expired link, When used, Then denied. Given an open link, When its manager rotates it, Then the old token answers the same 404 as an unknown one at once, a new token is returned once, the expiry is unchanged and an audit row names the actor and the link without any token. Given a person who may not share the page, When they rotate, Then they are refused and the link keeps working. Given a link that is off or past its expiry, When rotated, Then NotFound and nothing changes.
- Evidence: BE `RotateShareLinkCommand`, `RotateShareLinkEndpoint` (`POST /api/v1/resources/{resourceType}/{resourceId}/share-links/{shareLinkId}/rotate`), Domain `ShareLink.RotateTokenHash` · FE `DocPublicLinkSection` (Rotate beside Turn off), `createUsePublicLinkMutations`, mock `docs.pages.shareLinks.rotate` · Tests `RotateShareLinkHandlerTests`, `PublicPageLinkAppRoleTests.ARotatedLink_KillsTheOldToken_AtOnce_AndTheNewOneOpensTheSamePage` and `.OnlyAPersonWhoMayShareThePage_RotatesItsLink_AndNothingElseIsRotatable`, `doc-public-link.interaction.component.test.tsx`, `page-public-link.unit.test.ts`, `docs-share-links.unit.test.ts` · Real e2e none · Design `Final-Share` (no rotate control drawn; follows the Turn off control)
- State: DONE - rotation is built for a Page link: the command is authorized on the resource with the action that creates or turns off a link there (Owner and Admin through the baseline, a Page manager through the grant), replaces the token digest in one transaction, keeps the expiry, answers NotFound for a link of another resource, one that is off or past its expiry (rotating must not revive it), and writes a `RotateShareLink` audit row that carries neither the token nor its digest. The old token enters no anonymous page scope: the scope looks the link up by digest, so the old link answers the unknown-link 404 at once. The password is out of scope by owner decision. Not run in this lane: real e2e.

### UC-GOV-G06 Turn share links off for the whole workspace
- Capability: G Share-link lifecycle and policy (team spec, Governance list)
- Actors and permission: Workspace Owner, Admin; `ManageWorkspaceSettings`
- Preconditions: Workspace active; expected version of the workspace.
- Input: `allowPublicSharing` true or false, expected version.
- Output: While off, no link authorizes access and none can be created or activated; links are kept; turning on again revives links that are neither revoked nor expired; audit entry.
- Main flow: 1. Open Sharing and security. 2. Toggle links. 3. The page shows 'off since' and who can change it.
- No-op / rejection / concurrency / retry: Stale workspace version: 412. Same value: no-op. Convergence follows revocation rules.
- UI states: loading, error, conflict, pending, permission denied
- Rules: [Governance §39.1](../../product/governance.md) GOV-032, GOV-011, GOV-018; WGREQ074, WGREQ148.
- Acceptance: Given policy off, When an Editor creates a link, Then refused. Given policy off then on, Then a valid link works again.
- Evidence: BE `PUT /api/v1/workspaces/{workspaceId}/settings` (Workspaces.Settings.UpdateWorkspaceSettings), `GET .../settings` (GetWorkspaceSettings), `WorkspaceSettings.AllowPublicSharing` · FE `frontend/apps/web/src/routes/workspaces/$workspaceId/security.tsx` · Tests `backend/tests/Notrelix.Domain.Tests/Governance/Policies/WorkspacePolicyTests.cs`; Application `CreateShareLinkWorkspacePolicyTests`; Workspaces settings tests · Real e2e none (`frontend/e2e/mock/workspace-teams.mock.e2e.spec.ts` only) · Design `Final-Teams`, `Final-Settings` · BE (enforcement) `Governance/Abstractions/IWorkspaceSharingPolicy.cs`, `Infrastructure/Services/WorkspaceSharingPolicy.cs`, `CreateShareLinkCommandHandler`
- State: DONE. Built: creating a share link is refused with the rule `ShareLinksTurnedOff` while the workspace setting `AllowPublicSharing` is off, and a workspace that never turned the setting on does not allow links. Tested: Application `CreateShareLinkWorkspacePolicyTests`, Integration `GovernanceResourcePermissionFlowTests.CreateShareLink_IsRefused_WhileWorkspaceShareLinksAreOff_AndWritesNothing` and `CreateShareLink_Succeeds_WhileWorkspaceShareLinksAreOn`, web `apps/web/src/__tests__/workspace-owner-only-settings.component.test.tsx` (an Admin cannot flip the switch and nothing is written, an Owner flips it and the write carries the workspace version and the new value, a stale version (412) leaves the switch usable and shows the server's message), surface `workspace-security.states.component.test.tsx` (loading, error, saving, read-only), mock e2e `workspace-teams.mock.e2e.spec.ts`. No visitor path exists to serve a link (UC-GOV-G03), so "no link authorizes access" holds trivially. Not built: the audit entry of the setting change (UC-GOV-F04, DEFINED). Setting is owned by Workspaces.

### UC-GOV-G07 Show the sharing policy inside the resource Share dialog
- Capability: G Share-link lifecycle and policy (team spec, Governance list)
- Actors and permission: Board or Page sharer; `ShareBoardView`
- Preconditions: Share dialog open.
- Input: Workspace settings read.
- Output: When links are off, the dialog shows the policy state and names the workspace admins instead of a link control.
- Main flow: 1. Dialog reads settings. 2. Renders state.
- No-op / rejection / concurrency / retry: A reader who cannot change it sees the names only.
- UI states: read-only, permission denied
- Rules: [Governance §39.1, §94](../../product/governance.md) GOV-032.
- Acceptance: Given links off, When a sharer opens Share, Then the link control is replaced by the policy note.
- Evidence: FE `frontend/apps/web/src/shell/workspace/board-share-dialog.tsx` (`createUseWorkspaceSettings`) · Tests `frontend/apps/web/src/shell/workspace/__tests__/use-board-sharing.component.test.tsx` · Real e2e none · Design `Final-Share`, `Final-M-Share`
- State: DONE. Built for a Board: the dialog reads the settings and shows the policy state; the Page Share is UC-GOV-D15. Tested: `board-share-dialog-policy-and-locator.component.test.tsx` (the host hands the surface `off`, `on` or `unknown` from the workspace setting) and `board-share-dialog.interaction.component.test.tsx` (the surface draws the off note, the on note and nothing before the setting is read).

### UC-GOV-G08 Copy the resource address (a locator, not a share link)
- Capability: G Share-link lifecycle and policy (team spec, Governance list)
- Actors and permission: Any viewer; view right
- Preconditions: A visible resource.
- Input: None.
- Output: The app URL is copied; it opens only for people who already have access.
- Main flow: 1. Click Copy link. 2. Toast.
- No-op / rejection / concurrency / retry: Pasting it for a person without access gives NotFound.
- UI states: success toast, permission denied on open
- Rules: [Governance §39.1](../../product/governance.md) GOV-010, GOV-032.
- Acceptance: Given a non-member, When they open a copied address, Then NotFound.
- Evidence: FE `board-share-dialog.tsx` · Tests `use-board-sharing.component.test.tsx` · Real e2e none · Design `Final-Share`
- State: DONE. The app address of the Board is copied (never a share link); a person without access gets NotFound on opening it. Tested: `board-share-dialog-policy-and-locator.component.test.tsx` (the clipboard receives `origin/workspaces/<id>/boards/<id>` with the ids encoded, a success toast, and a failure toast when the clipboard refuses), the non-member NotFound by `UserScopeIsolationTests.ResourceLocator_HidesAnotherTenantsBoard_AsNotFound_AndStillFindsTheCallersOwn`.

### UC-GOV-G09 Sharing is never transitive
- Capability: G Share-link lifecycle and policy (team spec, Governance list)
- Actors and permission: Server; target resource's own rule
- Preconditions: A shared Page embeds or links a Board, or a link covers a resource that links to another.
- Input: Any read.
- Output: The linked resource is authorized on its own; the share never widens to it.
- Main flow: 1. Evaluate the target. 2. Evaluate each embedded resource separately.
- No-op / rejection / concurrency / retry: Embedded resource without access renders as 'no access', never its content.
- UI states: permission denied (embedded), empty
- Rules: [Governance §33, §40, §79](../../product/governance.md) GOV-010, GOV-007; Product decision (owner, 2026-10-30) 78.6.
- Acceptance: Given a Page shared with M that embeds Board B, When M opens the Page, Then B is shown as no-access.
- Evidence: BE per-context reads · Tests none Governance-owned · Real e2e none · Design none
- State: DONE (gov-denied-audit PR). Checked against current behaviour before any change: `DocumentsBoardEmbedAppRoleTests` (`AMemberWhoCanViewAndEditThePage_ButHasNoRightOnTheBoard_GetsTheBoardRefused_AndOnlyTheReferenceInTheBlocks`, `SharingThePageWithAGuest_ShowsThePageButAddsNoBoardGrant_AndTheBoardStaysClosed`, and the owner control) passes on the application role: a page grant does not open the embedded Board. No transitive path found, so no fix was needed. Share links covering a resource that links to another resource are not exercised here.

### UC-GOV-G10 Allow or stop guest invitations for the workspace (enterprise baseline)
- Capability: G Share-link lifecycle and policy (team spec, Governance list)
- Actors and permission: Workspace Owner, Admin; `ManageWorkspaceSettings`
- Preconditions: Workspace active.
- Input: `guestInvitations` On or Off, expected version.
- Output: Off: no resource invitation to an outside email can be created or accepted; existing Guests keep access.
- Main flow: 1. Open Sharing and security. 2. Switch guest invitations. 3. The share dialog hides the invite control and names admins.
- No-op / rejection / concurrency / retry: Stale version: 412. Same value: no-op.
- UI states: conflict, permission denied, pending
- Rules: [Governance §29, §31](../../product/governance.md) GOV-009; Lead decision L8. Enterprise baseline: Notion, Asana.
- Acceptance: Given invitations off, When a manager invites an email, Then refused with the reason.
- Evidence: BE `PUT /api/v1/workspaces/{workspaceId}/settings` (Workspaces.Settings.UpdateWorkspaceSettings, `AllowGuestInvites`, expected version, `ManageWorkspaceSettings`), `GET .../settings`; refusal `workspace.guest_invites_off` (`AccessDecision.GuestInvitesOff`) in `AccessPolicyEngine` (invite, resend and resource invite) and `InvitationAcceptanceService` (accept) · Tests Application `GuestInvitesGateTests`, `UpdateWorkspaceSettingsCommandHandlerTests`; Integration `GuestInvitesPolicyIntegrationTests`, `WorkspaceSettingsAccessIntegrationTests`, `InvitationTokenFlowHttpTests` (accept refused when off), `WorkspaceGovernanceAuditAppRoleTests` (application role: the switch's before and after values are audited) · FE `workspace-settings-surface.tsx` switch, `workspace-settings.guest-invites.component.test.tsx` · Real e2e none · Design none (no artboard)
- State: DONE - Every acceptance line is proven. Server: the switch with 412 on a stale version, the refusal on invite, resend and accept, and the audit row on the application role (see Evidence). Screens: the Sharing and security switch (`workspace-settings.guest-invites.component.test.tsx`); the Board share dialog shows the refusal `workspace.guest_invites_off` as a toast that names who can turn guest invites on (`board-share-dialog-guest-invites-off.component.test.tsx`, `board-share-guest.unit.test.ts`), and the members screen shows the same refusal (`members-guest-invites-off.component.test.tsx`). Lane decision 2026-12-13: the dialog does not hide the invite control and needs no artboard; it reads no workspace settings, so it cannot know the switch without a read a Board manager may not hold, and the refusal after the attempt names the Owner.

## Capability H: Governance administration UI

### UC-GOV-H01 View Sharing and security of the workspace
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: Workspace Owner, Admin; `ViewMembers`, `ManageWorkspaceSettings`
- Preconditions: Workspace active.
- Input: Workspace id.
- Output: Links on or off with the date, guest count, default guest end-of-access, company domain.
- Main flow: 1. Open the page. 2. Read the extras.
- No-op / rejection / concurrency / retry: A Guest and a Member: 403 or hidden.
- UI states: loading, error, permission denied, success
- Rules: [Governance §94-§95, §44.3](../../product/governance.md) GOV-009, GOV-032.
- Acceptance: Given an Admin, When opening, Then the numbers match the data. Given a Member, Then 403.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/security-ext` (Workspaces.Settings.GetWorkspaceSecurityExt) · FE `.../routes/workspaces/$workspaceId/security.tsx`, `use-teams-ext.ts` · Tests `frontend/e2e/mock/workspace-teams.mock.e2e.spec.ts` · Real e2e none · Design `Final-Teams`, `Final-Settings`
- State: DONE. The Sharing and security page reads `security-ext`, shows links on or off with the date, guests and the company domain (endpoint is Workspaces'). Tested: `apps/web/src/__tests__/workspace-owner-only-settings.component.test.tsx` (`UC-GOV-H01`: the guest count of the extras is on the page; a non-Owner cannot write), surface tests `workspace-security.states.component.test.tsx` and `workspace-team.interaction.component.test.tsx` (figures, domain hidden without a verified domain, loading, error, read-only), mock e2e `workspace-teams.mock.e2e.spec.ts`. The 1 px check against Final-Teams and Final-Settings is the existing design-fidelity measurement of those boards.

### UC-GOV-H02 View the audit log of a workspace
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: Workspace Owner, Admin; `ManageWorkspaceSettings` (Lead decision L3)
- Preconditions: Audit rows exist.
- Input: Workspace id, filters (actor, action, target, date range), paging.
- Output: Rows with actor, action, target, outcome, time, scope; read-only, newest first.
- Main flow: 1. Open Audit. 2. Filter. 3. Page.
- No-op / rejection / concurrency / retry: Member and Guest: 403. No edit or delete control. Reads are paged and bounded.
- UI states: loading, empty, error, permission denied
- Rules: [Governance §65-§68, §96](../../product/governance.md) GOV-020; WGREQ105-WGREQ110, WGREQ157; Lead decision L3. Enterprise baseline: Atlassian, Slack, Notion.
- Acceptance: Given an Admin, When they filter by actor and a date range, Then only matching rows return, never rows of another workspace.
- Evidence: BE `backend/src/Notrelix.Application/Features/Governance/AuditLog/Queries/ListAuditLog/ListAuditLogQuery.cs` (cursor page, default 50, max 200, newest first; `ReadAudit` through the pipeline), `backend/src/Notrelix.Infrastructure/Auditing/EfAuditLogReader.cs`, endpoint `backend/src/Notrelix.API/Endpoints/Governance/AuditLog/MapAuditLogEndpoints.cs` (`GET /api/v1/workspaces/{workspaceId}/audit-logs`) · Tests Integration `backend/tests/Notrelix.Integration.Tests/Rls/AuditLogReadAppRoleTests.cs` (application role: every row once in order across pages, each filter, Member 403 with one Denied row, non-member 404, another workspace's rows never returned, invalid filters 400), Application `backend/tests/Notrelix.Application.Tests/Features/Governance/AuditLog/ListAuditLogQueryTests.cs` · FE `frontend/apps/web/src/routes/workspaces/$workspaceId/audit.tsx` (route `/workspaces/:id/audit`), surface `frontend/packages/features/workspace/src/web/audit/workspace-audit-surface.tsx`, service and hooks `frontend/packages/features/governance/src/core/api/audit-log.service.ts`, `.../web/query/hooks/use-audit-log.ts`; component test `.../web/audit/__tests__/workspace-audit.interaction.component.test.tsx` (FUI[workspace.audit:*]), mock `frontend/packages/dev/mock-backend/src/contexts/account/audit-log.handlers.ts` · Real e2e none · Design the workspace setup frame (no artboard)
- State: DONE - Permission is `ReadAudit` (Owner and Admin in the baseline, never delegated to a Member by the baseline); the earlier `ManageWorkspaceSettings` reference is not used. The screen is the "Audit log" section of the workspace setup frame, shown to Owner and Admin only. Actors are named from the workspace member list (a person who left shows "Former member", a platform change shows "Notrelix (automatic)"); client address and user agent are not returned to admins (see Lane decisions). Open (by decision, not a gap): action names are shown spelled out in English, not translated; the seven rule actions (`AutomationRule*`) are the exception and are named in vi and en with the rule's name (UC-AUT-J05).

### UC-GOV-H03 Export the audit log
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: Workspace Owner; `ManageWorkspaceSettings`
- Preconditions: Rows exist.
- Input: Filters, format CSV.
- Output: A CSV of at most 10,000 rows from the last 365 days; the export is itself audited.
- Main flow: 1. Choose Export. 2. Link or download is produced.
- No-op / rejection / concurrency / retry: Too many rows: ask to narrow filters. Retry makes a new export, not a duplicate effect.
- UI states: pending, error, permission denied
- Rules: [Governance §64, §72](../../product/governance.md); Lead decision L3. Enterprise baseline: Atlassian export cap.
- Acceptance: Given a filter that matches 12,000 rows, When exporting, Then the UI asks to narrow.
- Evidence: BE `backend/src/Notrelix.Application/Features/Governance/AuditLog/Queries/ExportAuditLog/ExportAuditLogQuery.cs` (`ManageWorkspace`, Owner only; one query for at most 10,000 rows from the last 365 days; writes the `AuditLogExport` row), endpoint `GET /api/v1/workspaces/{workspaceId}/audit-logs/export` in `MapAuditLogEndpoints.cs` · Tests Application `ExportAuditLogQueryTests` (CSV, the 365-day floor, the cap, the audit row, fail-closed, formula guard), Integration `AuditLogReadAppRoleTests` (Owner export with one export row, Admin 403, more than 10,000 rows refused with no row written) · FE the Export button of the Audit log section (Owner enabled; Admin sees it inert with "Only the workspace Owner can export") · Real e2e none · Design the workspace setup frame (no artboard)
- State: DONE - The refusal for too many rows answers 400 with the code `governance.audit-log.export-too-large` (the shared business-rule status), not the 422 of the acceptance line; the screen turns that code into "narrow the filters". The CSV carries the filtered rows with metadata, before and after as JSON text and never the client address.

### UC-GOV-H04 Audit reads of the audit log
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: System; none
- Preconditions: An audit read or export.
- Input: Actor and filters.
- Output: An audit row for the read.
- Main flow: 1. The read handler records itself.
- No-op / rejection / concurrency / retry: Fails closed if the record cannot be written for an export.
- UI states: none; server-only use case
- Rules: [Governance §69](../../product/governance.md); Lead decision L3.
- Acceptance: Given an export, When completed, Then an audit row names the actor and the filters.
- Evidence: BE `ListAuditLogQuery.cs` (the `AuditLogRead` row through `IAuditService`, written when the actor has no such row in the workspace in the last five minutes; the row's after JSON carries the filters, never the rows) · Tests Integration `AuditLogReadAppRoleTests.AdminRead_WritesOneReadRow_InsideFiveMinutes_AndNamesTheFiltersOnly` and `AdminRead_WritesAgain_AfterTheWindowHasPassed`; Application `ListAuditLogQueryTests` (two handler tests on the write gate) · Real e2e none · Design none
- State: DONE - Server-only, proven on the application role. Reads write one row per actor per five minutes; an export always writes its own row (`AuditLogExport`: filters and row count) in the same transaction, so when the row cannot be written the export is not served (`Handler_ServesNothing_WhenTheExportRowCannotBeWritten`). Two concurrent first reads of one actor may both write a read row: an extra read row is harmless, so no lock is added (see Lane decisions).

### UC-GOV-H05 Issue an API token for a workspace
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: Workspace Owner; `ManageApiTokens` (Owner only) plus a single-use step-up proof
- Preconditions: Owner has a fresh step-up proof for `IssueApiToken`.
- Input: Name, optional expiry (future), step-up token.
- Output: A token whose raw secret is shown once; only a hash is stored; audit entry (to build).
- Main flow: 1. Owner opens API tokens. 2. Names the token and sets expiry. 3. Completes step-up. 4. Copies the secret.
- No-op / rejection / concurrency / retry: Missing or reused step-up proof: rejected. Expiry in the past: 400. Admin: 403. Retry with the same proof: refused (single use). No expiry accepted today (Lead decision L7 requires one).
- UI states: validation error, permission denied, pending, success (secret shown once)
- Rules: [Governance §35, §44.1](../../product/governance.md) GOV-013; WGREQ098, WGREQ137, WGREQ164; identity side: [Identity use cases](identity.md); Lead decision L7. Enterprise baseline: GitHub.
- Acceptance: Given an Owner with step-up, When they create a token, Then the response holds the secret once and a later list shows only prefix and metadata.
- Evidence: BE `POST /api/v1/workspaces/{workspaceId}/api-tokens` (Identity.ApiTokens.Create, `CreateApiTokenCommand`) · FE none · Tests `backend/tests/Notrelix.Application.Tests/Features/Identity/ApiTokens/ApiTokenHandlerTests.cs` (audit row, expiry required, 365-day cap at and above the limit), `backend/tests/Notrelix.Integration.Tests/Auth/ApiTokenFlowTests.cs` (updated; not run, needs Docker), `backend/tests/Notrelix.Integration.Tests/Auth/ApiTokenHttpFlowTests.cs`, `ApiTokenFlowTests.cs`, `backend/tests/Notrelix.Integration.Tests/Rls/ApiTokenScopeTests.cs` · Real e2e `frontend/e2e/real/api-token.real.e2e.spec.ts` · Design none · FE `frontend/packages/features/account/src/web/tokens/account-tokens-surface.tsx`, route `frontend/apps/web/src/routes/workspaces/$workspaceId/account/tokens.tsx`, design Idn-Tokens on the Identity canvas, real e2e `frontend/e2e/real/api-token.real.e2e.spec.ts` (screen proven under UC-IDN-L01 to L05)
- State: DONE (gov-implementing PR). Built: the screen exists (Identity use cases L01 to L05): name, life of 30, 90 or 365 days, scopes, step-up proof, then the secret once. The owner question is closed by Lead decision L23: a token never inherits its issuer's rights; it carries only the scopes chosen at issue and acts as a workspace credential bound to its own workspace (UC-IDN-L04, L05). A workspace cap shorter than 365 days stays UC-GOV-H08.

### UC-GOV-H06 List API tokens
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: Workspace Owner; `ManageApiTokens`
- Preconditions: Workspace active.
- Input: Workspace id.
- Output: Name, prefix, creator, created, last used, expiry, status; never the secret or hash.
- Main flow: 1. Open API tokens. 2. The list loads.
- No-op / rejection / concurrency / retry: Admin and below: 403. List is unbounded today.
- UI states: loading, empty, permission denied
- Rules: [Governance §44.1](../../product/governance.md); WGREQ137.
- Acceptance: Given an Admin, When they list, Then 403 and the Owner's tokens are not visible.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/api-tokens` (Identity.ApiTokens.List, `ListApiTokensQuery`) · FE none · Tests `backend/tests/Notrelix.Application.Tests/Features/Identity/ApiTokens/ApiTokenHandlerTests.cs` (paging: default 50, the cursor walks every row once, limit above 200 and below 1 refused) · Real e2e `frontend/e2e/real/api-token.real.e2e.spec.ts` · Design none · FE `account-tokens-surface.tsx` (list with paging, empty, loading, error and not-found states), real e2e `api-token.real.e2e.spec.ts`
- State: DONE (gov-implementing PR). Built: the list screen shows name, last four characters, last use and expiry, newest first, 50 a page with Show more; a person without `ManageApiTokens` gets the not-found page with no way to create; the secret and digest are never listed.

### UC-GOV-H07 Revoke an API token
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: Workspace Owner; `ManageApiTokens`
- Preconditions: The token exists in the workspace.
- Input: Workspace id, token id.
- Output: Token revoked; it can no longer authenticate; audit entry (to build).
- Main flow: 1. Open the row. 2. Revoke. 3. Confirm.
- No-op / rejection / concurrency / retry: Already revoked: no-op. Token of another workspace: NotFound.
- UI states: destructive confirmation, pending, permission denied
- Rules: [Governance §44.1](../../product/governance.md); WGREQ102 analogy for credentials.
- Acceptance: Given a revoked token, When it calls the API, Then 401.
- Evidence: BE `DELETE /api/v1/workspaces/{workspaceId}/api-tokens/{tokenId}` (Identity.ApiTokens.Revoke, `RevokeApiTokenCommand`) · FE none · Tests `backend/tests/Notrelix.Application.Tests/Features/Identity/ApiTokens/ApiTokenHandlerTests.cs` (audit row on a change, no row for an already-revoked token) · Integration `ApiTokenHttpFlowTests` · Real e2e `frontend/e2e/real/api-token.real.e2e.spec.ts` · Design none · FE `account-tokens-surface.tsx` (revoke confirmation), real e2e `api-token.real.e2e.spec.ts` (a call answered 200 is answered 401 right after the revoke)
- State: DONE (gov-implementing PR). Built: Revoke asks first ("takes effect at once and can't be undone"), then the row shows Revoked with no button; an already-revoked token is a no-op with no second audit row.

### UC-GOV-H08 Cap API token lifetime by workspace policy (enterprise baseline)
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: Workspace Owner; `ManageApiTokens`
- Preconditions: Policy set.
- Input: Maximum lifetime in days.
- Output: A token cannot be created without an expiry within the cap; old tokens above the cap are flagged, not silently revoked.
- Main flow: 1. Owner sets a cap. 2. Issue enforces it.
- No-op / rejection / concurrency / retry: Stale workspace version: 412.
- UI states: validation error, conflict
- Rules: Lead decision L7. Enterprise baseline: GitHub org PAT policy.
- Acceptance: Given a cap of 90 days, When a token with a 120-day expiry is requested, Then 422.
- Evidence: BE `Workspaces/Settings/Commands/UpdateApiTokenPolicy/` (command and validator; `ManageApiTokens`, Owner only in the role baseline) · `Workspaces/Public/ApiTokens/IWorkspaceApiTokenPolicyFacts.cs`, read by `Identity/ApiTokens/Commands/CreateApiToken/CreateApiTokenCommand.cs` · API `PUT /api/v1/workspaces/{id}/settings/api-token-policy` · Tests: Domain `WorkspaceSettingsTests`; Application `UpdateApiTokenPolicyCommandHandlerTests`, `UpdateApiTokenPolicyCommandValidatorTests`, `ApiTokenHandlerTests` (cap cases); Integration on the application role `Rls/WorkspaceApiTokenPolicyAppRoleTests`.
- Rules: the cap lives on the workspace settings and changes only through its own command, so the shared settings command (Owner and Admin) never changes it. A refusal at issue uses the existing lifetime-exceeded code (`identity.api-tokens.lifetime-exceeded`), which answers 400 like the platform maximum already does, not 422 as the acceptance line says. Tokens issued before a cap is lowered keep working until their own expiry.
- FE: `frontend/packages/features/workspace/src/web/token-policy/workspace-token-policy-surface.tsx` and route `/workspaces/:id/token-policy` (Owner changes the cap, Admin reads it with "Only the workspace Owner can change this"; a 412 and a 403 are drawn), the cap flag `isOverCap` in `frontend/packages/features/account/src/web/tokens/account-tokens-surface.tsx`; tests `workspace-token-policy.interaction.component.test.tsx` (FUI[workspace.token-policy:*]), `account-tokens-cap.unit.test.ts`, mock `api-token-policy.unit.test.ts`.
- State: DONE - The cap is the Owner's alone (`ManageApiTokens`); an Admin sees the page read-only. A token issued before the cap was lowered keeps working and carries an "Over the limit" tag in the token list (no revoke). The 365-day platform ceiling still applies with no cap.

### UC-GOV-H09 Manage roles on a governance screen
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: Workspace Owner; see C01-C06
- Preconditions: Roles delivered.
- Input: As C01-C06.
- Output: One Roles screen listing built-in and custom roles with member counts.
- Main flow: Follows C01-C06.
- No-op / rejection / concurrency / retry: As C01-C06.
- UI states: loading, empty, conflict, destructive confirmation, permission denied
- Rules: [Governance §41-§47](../../product/governance.md).
- Acceptance: Given an Owner, When they edit a role on the screen, Then C02 acceptance holds.
- Evidence: FE `frontend/packages/features/governance/src/web/index.ts` (hooks only, no screen) · Tests `governance.unit.test.ts` · Real e2e none · Design none
- State: DONE - Roles are one screen in the Account administration console (list with counts, editor, usage, archive: UC-GOV-C01 to C06); the workspace setup frame has a "Roles" section that opens it for Owner and Admin.

### UC-GOV-H10 Read outbox statistics (platform operator)
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: Platform operator (`SystemAdmin` role); authorization policy `SystemAdmin`
- Preconditions: A signed-in principal holding the `SystemAdmin` role claim.
- Input: None.
- Output: Counts of outbox messages by status across all tenants.
- Main flow: 1. Operator calls the endpoint. 2. The service counts.
- No-op / rejection / concurrency / retry: Unauthenticated: 401. Tenant user: 403.
- UI states: none; no UI
- Rules: Lead decision L9; WGREQ105 (operations evidence); owner: platform, see [Platform use cases](platform-foundation.md).
- Acceptance: Given a tenant admin, When they call stats, Then 403.
- Evidence: BE `GET /admin/outbox/stats` (GetOutboxStats) · Tests `backend/tests/Notrelix.API.Tests/Admin/AdminEndpointAuthorizationTests.cs` · Real e2e none · Design none · Tests `backend/tests/Notrelix.Architecture.Tests/Authorization/SystemAdminRoleArchitectureTests.cs`
- State: DONE (gov-implementing PR). Built: the owner question is closed by Lead decision L21. The `SystemAdmin` role is named only by its authorization policy and the admin endpoint group; no token issuer (tenant JWT, API token, operator token) emits a role claim, so no production principal holds it and a tenant user, an Owner included, cannot reach `/admin/outbox/*` (401, 403). Mutation proof: a `SystemAdmin` role claim added to the tenant token issuer fails both architecture tests; removed, green.

### UC-GOV-H11 List pending and failed outbox messages
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: Platform operator; `SystemAdmin`
- Preconditions: As H10.
- Input: `limit` (default 50).
- Output: Recent pending or processing messages, and failed or dead-letter messages, with id, name, type, status, retry count, times and workspace id. No payload.
- Main flow: 1. Call pending or failed.
- No-op / rejection / concurrency / retry: `limit` is capped at 200 in the service (pending path).
- UI states: none; no UI
- Rules: Lead decision L9.
- Acceptance: Given limit 5000, When called, Then at most 200 rows.
- Evidence: BE `GET /admin/outbox/pending` (GetPendingOutboxMessages), `GET /admin/outbox/failed` (GetFailedOutboxMessages) · Tests `backend/tests/Notrelix.API.Tests/Admin/AdminEndpointAuthorizationTests.cs` (success cases), `backend/tests/Notrelix.Application.Tests/Common/Messaging/OutboxDiagnosticsContractTests.cs` (clamp 1 to 200) · Real e2e none · Design none · Tests `SystemAdminRoleArchitectureTests`, `OutboxDiagnosticsContractTests` (clamp 1 to 200)
- State: DONE (gov-implementing PR). Built: the limit is clamped to 1 to 200 on the pending and failed paths; the list carries no payload; the routes are unreachable by any tenant principal (L21). Operator reads are not written to a workspace audit log: they return ids, counts, status and times only, no tenant content (Lead decision L21).

### UC-GOV-H12 Read one outbox message
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: Platform operator; `SystemAdmin`
- Preconditions: As H10.
- Input: Message id.
- Output: Message detail or NotFound.
- Main flow: 1. Call with id.
- No-op / rejection / concurrency / retry: Unknown id: 404.
- UI states: none; no UI
- Rules: Lead decision L9.
- Acceptance: Given an unknown id, When called, Then 404.
- Evidence: BE `GET /admin/outbox/{id}` (GetOutboxMessageById) · Tests `backend/tests/Notrelix.API.Tests/Admin/AdminEndpointAuthorizationTests.cs` (unknown id 404, normal user 403), `backend/tests/Notrelix.Application.Tests/Common/Messaging/OutboxDiagnosticsContractTests.cs` (no payload field, no payload key in JSON) · Real e2e none · Design none
- State: DONE. The detail DTO carries no `PayloadJson` (L9: no payload), the 404 is tested, and the `Error` text is now masked and bounded for the operator: `OutboxErrorText.ForOperator` replaces with `[redacted]` a bearer or basic credential, the user and password of a URL, and the value of every name that ends in `token`, `secret`, `password`, `api key` or `signature`, in plain text, a query or a JSON body, and cuts the text to 500 characters after masking (decided here, a small gap). Masking has no time limit: its time grows only with the length of the text. Tested: `OutboxDiagnosticsContractTests` (masking cases, a plain message, null and empty, a long text), `AdminEndpointAuthorizationTests` (unknown id 404, normal user 403).

### UC-GOV-H13 Workspace administration console
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: Workspace Owner, Admin; `ManageWorkspaceSettings` and per-area rights
- Preconditions: Roadmap item AD-1 (admin plane).
- Input: Not specified.
- Output: A console that gathers workspace settings, members, teams, sharing, tokens, audit and board settings internals.
- Main flow: Not specified.
- No-op / rejection / concurrency / retry: Not specified.
- UI states: not specified
- Rules: Product decision pending (owner decisions 1-9 of the admin plane are not yet taken).
- Acceptance: Cannot be written until the decisions exist.
- Evidence: BE settings and members endpoints exist per context · FE routes `settings.tsx`, `members.tsx`, `security.tsx` · Tests none for the console · Real e2e `frontend/e2e/real/admin-persistence.real.e2e.spec.ts` (an item rename, not the console) · Design `Final-Settings`
- State: DONE - Built from the nine AD-1 decisions (owner decision 2026-12-11, register 10): one settings shell (the workspace setup frame) with the section list General (overview), Members, Teams, Spaces, Access check, Sharing and security, Roles, API tokens, Integrations, Automations, Audit log, Plans and billing (link). Admin opens all but sees the API token limit read-only with the "Owner only" label (ownership transfer, workspace deletion and billing management stay Owner-only on their own pages); the audit log section reads the audit-log endpoint and filters denied results; board settings stay on the board; a phone shows the read-only subset (members, audit log) and the open section, the full console from tablet width up. Decisions as written: contents are Overview, Members and Teams, Roles, Sharing and security, API tokens, Audit log, Integrations, Billing link. Owner opens all; Admin opens all except ownership transfer, workspace deletion, token lifetime cap and billing management; Admin sees Owner-only areas read-only with an "Owner only" label, not hidden. One settings shell with a left section list. The audit log section reads the audit-log endpoint and filters denied attempts. The token area lists workspace tokens for Owner and Admin; members keep their own in the profile. Board settings internals stay on the board and are linked, not copied. Mobile web gets a read-only subset (members, audit log); the full console from tablet width up.

### UC-GOV-H14 Account administration console
- Capability: H Governance administration UI (team spec, Governance list)
- Actors and permission: Account Owner, Admin; `ManageAccount`
- Preconditions: Roadmap item AD-1.
- Input: Not specified.
- Output: Account-level administration (members, domains, identity provider, regions) gathered in one place.
- Main flow: Not specified.
- No-op / rejection / concurrency / retry: Not specified.
- UI states: not specified
- Rules: Product decision pending (same admin-plane decisions); semantics owned by Accounts, see [Accounts use cases](accounts.md).
- Acceptance: Cannot be written until the decisions exist.
- Evidence: FE `frontend/apps/web/src/routes/workspaces/$workspaceId/account/security.tsx` (personal security) · Tests none · Real e2e none · Design `Final-Account`
- State: DONE - The access rule is built: the Account console (`/admin`: overview, general, members, roles, regions, routes, audit, danger) opens for the Account Owner and Admin only and answers anyone else with the forbidden state; the content of each page belongs to the Accounts use cases, which carry their own gaps (owner decision 2026-12-11, register 10, AD-1: the same nine decisions as UC-GOV-H13).

## Capability I: Architecture coverage for resource kinds and actions

### UC-GOV-I01 Every endpoint declares its authorization
- Capability: I Architecture coverage for resource kinds and actions (team spec, Governance list)
- Actors and permission: Developer, CI; none
- Preconditions: A new or changed endpoint.
- Input: Route registration.
- Output: CI fails if an endpoint has no authorization policy or a handler does its own role check.
- Main flow: 1. Endpoint uses a resource, workspace or admin mapping helper. 2. Architecture tests inspect the contract.
- No-op / rejection / concurrency / retry: Admin endpoints require `SystemAdmin`; internal endpoints `InternalService`.
- UI states: none; server-only use case
- Rules: [Governance §5, §107](../../product/governance.md) GOV-001; WGREQ090, WGREQ135, WGREQ188.
- Acceptance: Given an endpoint mapped with plain `MapGet`, When tests run, Then the architecture suite fails.
- Evidence: BE `backend/src/Notrelix.API/Endpoints/EndpointMappingExtensions.cs` · Tests `backend/tests/Notrelix.Architecture.Tests/EndpointContracts/ApiArchitectureTests.cs` · Real e2e none · Design none · Foundation lane proof: Architecture filter run, 62 passed, 0 skipped
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: Architecture `ApiEndpointMappingArchitectureTests.EndpointFiles_MustNotUseRawMapMethods`, `ApiArchitectureTests.EndpointAccessAttributes_Exist` and the CSRF applicability inventory (62 passed, run 2026-11-03). The share-link disable action stays with UC-GOV-G02 and its owner decision. Real e2e, frontend and design: not applicable.

### UC-GOV-I02 Tenant isolation holds for governance data
- Capability: I Architecture coverage for resource kinds and actions (team spec, Governance list)
- Actors and permission: Developer, CI; none
- Preconditions: A Governance table or query.
- Input: Any query.
- Output: Every Governance row is workspace-scoped with a policy; other tenants get nothing.
- Main flow: 1. Row-level security policy on each table. 2. Cross-tenant negative tests. 3. Background jobs set tenant context.
- No-op / rejection / concurrency / retry: RLS is defence in depth, never a substitute for Application authorization.
- UI states: none; server-only use case
- Rules: [Governance §61, §100](../../product/governance.md); WGREQ129-WGREQ130, WGREQ152, WGREQ187; certification P2B-CERT-009.
- Acceptance: Given workspace W1 context, When W2 permission rows are queried, Then none returned.
- Evidence: BE `Notrelix.Infrastructure/Data/Configurations/Governance` · Tests `backend/tests/Notrelix.Architecture.Tests/Authorization/RlsArchitectureTests.cs`, `backend/tests/Notrelix.Integration.Tests/Rls/ApiTokenScopeTests.cs` · Real e2e `frontend/e2e/real/workspace-isolation.real.e2e.spec.ts` · Design none
- State: DONE. Built: `007_policies_platform.sql` applies the scoped business policies to `share_links`, `resource_access_changes` and the permission tables. Tested: Integration `GovernanceTenantIsolationAppRoleTests` on the application role (`ShareLinks_PermissionsAndAccessChanges_OfAnotherWorkspace_AreInvisible_ToACallerWithoutAGrant`: B sees its own one row of each and none of A's; `ACallerWithoutAGrant_CannotPlantAShareLink_IntoAnotherWorkspace`: 42501), `TenantPolicyFastPathRlsTests` (every governance table, every caller class), `RlsArchitectureTests`, `ApiTokenScopeTests`, real e2e `workspace-isolation.real.e2e.spec.ts`. Background jobs set the tenant context (`WorkerPrincipalTests`). RLS stays defence in depth: Application authorization is tested separately.

### UC-GOV-I03 Migrate the action and resource vocabulary safely
- Capability: I Architecture coverage for resource kinds and actions (team spec, Governance list)
- Actors and permission: Developer; none
- Preconditions: An action or kind is renamed or split.
- Input: Old and new names.
- Output: Stored rules, roles, templates, audit mappings, frontend guards and API mappings move together; generated clients are regenerated.
- Main flow: 1. Expand with both names. 2. Migrate data. 3. Move consumers. 4. Remove the old.
- No-op / rejection / concurrency / retry: No enum-only rename; historical migrations stay untouched.
- UI states: none; server-only use case
- Rules: [Governance §85-§86, §101](../../product/governance.md); WGREQ052, WGREQ172-WGREQ174.
- Acceptance: Given a renamed action, When deployed, Then old stored rows still evaluate.
- Evidence: BE migrations under `Notrelix.Infrastructure/Data/Migrations` · Tests Application `ActionVocabularyRenameRehearsalTests`, Architecture `PermissionActionInventoryTests` · Real e2e none · Design none
- State: DONE - The rehearsal exists (`ActionVocabularyRenameRehearsalTests`): after an imagined rename a stored old name is no action, so a custom role loses its removal (a stale removed name no longer removes) and its grant (a stale added name never grants); rewriting the stored names with the old-to-new map restores the decision exactly. The Architecture test `PersistedActionNames_AreNeverRenamedOrRemovedWithoutAMigration` forces that rewrite into the same change as the rename. Lane decision 2026-12-13: no mapping table or alias layer is built before a first rename (L18); the rehearsal documents the steps and what they protect.

# 4. Product decisions applied

- Owner decision 2026-10-31 (roles and the decision order): a custom role is defined once per Account on a fixed Admin, Member or Guest base, adds or removes actions, and is assigned per workspace; one role per person per workspace, replacing the built-in role; the role never reaches Private resources by itself, Deny outranks it, a Guest base stays Guest-capped, and an explicit grant still applies when the role removed the action. Three actions were added: Automation management (default Owner and Admin), Audit read (default Owner and Admin), Billing view (default Owner, owner-approved tightening of the billing reads); custom roles are an Enterprise capability (frozen after a downgrade: still effective, only lowering changes allowed); Guest to a Member-based role needs a free member seat.

## 4.1 Owner decisions relied on

- Product decision (owner, 2026-10-27): assigning an item needs the assignee to be able to view its board; refused with "share the board first", no auto-share. Board lists use the same visibility as the single read, and deny when the Space closure is unknown (UC-GOV-E05, D09).
- Product decision (owner, 2026-10-30): no billing plan gates in Work Management now; the entitlement port allows (UC-GOV-E11).
- Product decision (owner, 2026-10-30): no expiry on Board access in this scope, and public Board share links are not built in Work Management; Guests reach Boards only through explicit membership (UC-GOV-D12, G03).
- Product decision (owner, 2026-10-30): export of the current view is for anyone who can view the Board except Guests (UC-GOV-E10).
- Product decision (owner, 2026-10-30): a relation field shows linked items only to people who can view them (UC-GOV-G09).
- Product decision (owner, 2026-10-30): the last Manager of a Board cannot be removed or demoted; the assignee access warning fires whenever access narrows (UC-GOV-D03, D09).
- Product decision (owner, 2026-10-30): a Guest invitation to one Board is a Workspaces resource invitation and its UI is the Board Share dialog (UC-GOV-D07).
- Product decision (owner, 2026-10-26): anonymous public forms wait for the owner because the execution principal and abuse controls are a security choice (UC-GOV-G03 shares this question).
- Decided 2026-12-11 (roadmap AD-1, register 10): the nine admin-plane decisions are taken (UC-GOV-H13, H14).

## 4.2 Lead decisions

- Lead decision (2026-10-30) L1: a custom role is a named set of permission actions at workspace scope. It adds to the built-in baseline and never subtracts. It cannot contain an Owner-only action of GOV-013. A member holds one built-in role and any number of custom roles; the effective set is the union. Explicit Deny rules outrank it. Where it enters the GOV-025 order, and whether it may reach Private resources, is not settled, so C04 and C05 are BLOCKED.
- Lead decision (2026-10-30) L2: archiving a custom role keeps its assignments visible, grants nothing from that instant, and can be reversed by activating the role. No hard delete is offered.
- Lead decision (2026-10-30) L3: workspace Owner and Admin read the audit log; only the Owner exports. Rows are append-only and kept 365 days. One export is a CSV of at most 10,000 rows. Reading and exporting are audited. This follows the Atlassian window and cap.
- Lead decision (2026-10-30) L4: denied attempts are audited only for permission management, share-link management, API-token actions, audit reads and role changes; ordinary read denials are not, and denials are rate-limited per actor.
- Lead decision (2026-10-30) L5: a share link grants Viewer or Commenter only, never Editor or above, and creation requires an expiry within a workspace maximum. v1 creates links that open for people signed in to the workspace; public and password modes come after the anonymous-principal decision.
- Lead decision (2026-10-30) L6: link lists never contain the token or its hash. The raw token is shown once, at create.
- Lead decision (2026-10-30) L7: an API token needs an expiry. The default maximum is 365 days; the Owner may set a shorter workspace cap. Tokens above a lowered cap are flagged, not revoked.
- Lead decision (2026-10-30) L8: Owner and Admin can switch guest invitations off for the workspace; existing Guests keep access.
- Lead decision (2026-10-30) L9: outbox diagnostics belong to the platform-operator plane (`SystemAdmin` role), are read-only, return no payload and may read across tenants by design. Tenant Owners and Admins never get them.
- Lead decision (2026-10-30) L10: no admin-plane console is built before the pending owner decisions. Existing per-context pages stay.
- Lead decision (2026-10-30) L11: field-level permission is deferred; no field is presented as secured until it is built end to end (GOV-008).
- Lead decision (2026-10-30) L12: while a capability is unresolved the UI shows a loading or read-only state, never an enabled destructive control.
- Lead decision (2026-10-30) L13: share-link validity is checked on every request and never cached; revocation and policy-off converge at once (GOV-011, GOV-018).
- Lead decision (2026-10-30) L14: an export needs the view right, excludes Guests and is audited.
- Lead decision (2026-10-30) L15: explicit permission rules and permission templates are not exposed through any API until a product need names them; the engine keeps evaluating stored rules.
- Lead decision (2026-12-06) L16: the Team picker lives inside the existing Board Share dialog and the phone share sheet, with no new artboard. Teams are rows in the same picker as people, in the same row style, marked with a "Team" label and no decorative icon. The server refuses a Team that is not an active Team of the workspace with 422 (UC-GOV-D02).
- Lead decision (2026-12-06) L17: the share-link UI is for pages only, on top of the Share-dialog public-link section; board share links stay server-only until UC-GOV-G03 (UC-GOV-G02, UC-GOV-G04).

- Lead decision (2026-12-06) L18: action names and resource kinds are admitted on purpose. A `PermissionAction` name is the persisted identity (rules, custom roles, templates, audit); renaming or removing one needs its data migration in the same change and is blocked by a pinned-name test until then; no migration is built before the first rename. A resource kind used by an Application request must be named in the admitted-kind inventory test (UC-GOV-A01, A03).
- Lead decision (2026-12-06) L19: no cache sits on the access decision path; facts are read at the source on every request so every change is effective at once. The projection table stays unread; a cache needs version-keyed invalidation and its tests first (UC-GOV-E08).
- Lead decision (2026-12-06) L20: a share link lives at most 90 days in every workspace; the create call takes no idempotency key, because a replay would store the raw token. The expiry refusals (required, in the past, beyond 90 days) answer 422 as L5 says; the API maps them by rule code (UC-GOV-G01).
- Lead decision (2026-12-06) L21: the `SystemAdmin` role is granted to no production principal and no token issuer emits it, so the `/admin/outbox` routes serve no tenant user; operator reads of outbox diagnostics return no payload and are not audited in a workspace log (UC-GOV-H10, H11).
- Lead decision (2026-12-06) L22: the Page Share dialog offers View, Comment or Edit with View by default and never Manager; the page creator and workspace admins hold Manager (UC-GOV-D15).
- Lead decision (2026-12-06) L23: an API token never inherits its issuer's rights; it carries only the scopes chosen at issue and acts as a credential bound to its own workspace (UC-GOV-H05).

# 5. Canonical updates required

The owning document is [Governance](../../product/governance.md) unless stated.

1. Section 44.1 and a new section: add the rule of L1 and L2 (custom role composition and archive). State the GOV-025 position once the owner decides it.
2. Section 39 and 39.1: add L5, L6 and L13: link level cap, mandatory expiry, token shown once, no cached validity. Add that the anonymous visitor principal is an owner decision.
3. Section 30.2: reconcile GOV-031 with the owner decision that excludes expiry. Either mark the section "deferred" or build it; the entry validator and `guestDefaultExpiryDays` must then agree.
4. Section 65 to 72: add L3 and L4 (audit read roles, retention 365 days, export cap, audited reads, denied-attempt set). Add the list of audited actions of UC-GOV-F04.
5. Section 44.1: add L7 (API token lifetime) next to `ManageApiTokens`.
6. Section 29: add L8 (guest invitation switch) and name the setting in the sharing policy (GOV-032 extended).
7. Section 62 and 64: add L14 (export rule).
8. Section 24: state L11 (field-level permission deferred) so no part of the product implies it.
9. [Workspaces](../../product/workspaces.md): record that the sharing policy `allowPublicSharing` is enforced by Governance at share-link creation and access time.
10. A new short section naming the platform-operator plane of L9 and the `SystemAdmin` role, owned with Platform.
11. Add the admin-plane section here from the nine AD-1 decisions of 2026-12-11 (UC-GOV-H13, H14).

# 6. Not covered

| Product-doc section | Reason |
|---|---|
| 1 to 4, 8 to 12 (mission, ownership, authentication versus authorization, membership, entitlement) | Principles with no separate user action; exercised by UC-GOV-B01, E01, E11. |
| 16 subjects `WorkspaceRole`, `PublicLink`, `ExternalEmail` | Not evaluated; grants nothing; not a use case until the owner defines them (G03, B04 context). |
| 26 to 28 Resource, Workspace and Guest-access policy classes | Domain classes with no Application use; the live policy is the sharing flag (UC-GOV-G06) and the baseline (UC-GOV-B01). Revisit when UC-GOV-G10 builds a guest policy. |
| 54 to 55 business invariant versus authorization, no mutation as a side effect (GOV-016) | Architecture rule checked by UC-GOV-F01 tests; no actor action. |
| 74 to 77 Governance and Accounts, Workspaces, Identity, Billing | Context relations; covered by UC-GOV-B02, B03, E11 and the Workspaces catalog. |
| 78 to 83 relations with Work Management, Documents, Collaboration, Automation, Integrations, Analytics | Covered where Governance rules are exercised (UC-GOV-D15, E04, E10, F02); each owner lists its own use cases. |
| 87 to 90 new-resource admission and role-only migration | Developer process, UC-GOV-A01, I03. |
| 100 to 106 testing evidence, change impact, checklists | Review checklists; used as acceptance material in UC-GOV-A01 and I01 to I03, not separate use cases. |
| Workspace membership, invitation lifecycle, Teams, Spaces, role caps and actor-versus-target guards | Owned by Workspaces; see [Workspaces use cases](workspaces.md). |
| Credentials, sessions, MFA, step-up proof flow | Owned by Identity; step-up is used by UC-GOV-H05 only. |
| Board and Page lifecycle, board visibility mutation, board members | Owned by Work Management and Documents. |

## 6.1 Out of scope (owner decision 2026-12-13)

These were catalogued and then decided out of scope. They keep an id so none is dropped silently. They have no state and are not counted in part 1.

| Id | Use case | Capability | Deciding decision |
|---|---|---|---|
| UC-GOV-A04 | Field-level permission | A | Owner 2026-12-13, register 15 point 2: not in this release |
| UC-GOV-D14 | Apply a permission template | D | Owner 2026-12-13, register 15 point 3: configurable roles cover the need |
| UC-GOV-D12 | End an explicit entry on a date (expiry) | D | Owner 2026-12-11, register 11 |

# Endpoints with no use case

None. Every endpoint of this context appears in the Evidence line of a use case:

| Endpoint | Use case |
|---|---|
| `GET /api/v1/resources/{resourceType}/{resourceId}/permissions` | UC-GOV-D05 |
| `POST /api/v1/resources/{resourceType}/{resourceId}/permissions` | UC-GOV-D01, D02, D03, D06, D15 |
| `DELETE /api/v1/resources/{resourceType}/{resourceId}/permissions/{permissionId}` | UC-GOV-D04 |
| `POST /api/v1/resources/{resourceType}/{resourceId}/share-links` | UC-GOV-G01 |
| `DELETE /api/v1/resources/{resourceType}/{resourceId}/share-links/{shareLinkId}` | UC-GOV-G02 |
| `GET /admin/outbox/stats` | UC-GOV-H10 |
| `GET /admin/outbox/pending`, `GET /admin/outbox/failed` | UC-GOV-H11 |
| `GET /admin/outbox/{id}` | UC-GOV-H12 |
| `GET/POST/DELETE /api/v1/workspaces/{workspaceId}/api-tokens` (Identity folder) | UC-GOV-H05, H06, H07 |
| `GET /api/v1/workspaces/{workspaceId}/members/me`, `GET/PUT .../settings`, `GET .../security-ext` (Workspaces folder) | UC-GOV-B04, G06, H01 |
| `GET /api/v1/boards/{boardId}/sharing`, `GET .../access`, `POST .../sharing/private` (Work Management folder) | UC-GOV-D09, D10 |
| `GET /api/v1/workspaces/{workspaceId}/audit-logs` | UC-GOV-H02, H04 |
| `GET /api/v1/workspaces/{workspaceId}/audit-logs/export` | UC-GOV-H03, H04 |

## Lane decisions

- 2026-12-13 UC-GOV-G05: the owner decided rotation only, no password (register 15, point 4), so the password gate and its hash are not built. Rotate is built for a Page link and DONE. Decisions: (1) the same authorization as creating or turning off a link on that resource; (2) a link that is off or past its expiry answers NotFound, because rotating must not bring it back (the domain method sets the status Active); (3) the expiry does not move, so rotating never lengthens a link; (4) each rotation issues a new token and kills the one before; (5) the response is the create response (link and raw token, shown once); (6) no new RLS script: the anonymous page scope finds a link by the digest of the token, so replacing the digest ends the old link at once; (7) `Final-Share` draws no rotate action, so the control is a Rotate button with a confirmation next to Turn off, in the same button style, and the new address uses the created-address panel; a design pass may redraw it.
- 2026-12-12 UC-GOV-H03: export is authorized by `ManageWorkspace`, the Owner-only action a custom role can never hold; a new `ExportAudit` action would have to be offered in every role editor and pinned in the action inventory for a right that has exactly one holder.
- 2026-12-12 UC-GOV-H03: a filter that matches more than 10,000 rows is refused with 400 and the rule code `governance.audit-log.export-too-large` (the shared business-rule status) and the screen asks the Owner to narrow it; the export never truncates silently.
- 2026-12-12 UC-GOV-H03: the CSV carries the rows the screen shows plus metadata, before and after as JSON text, and no client address or user agent, so an export never gives more than the read already does; cells that start with a formula character get a leading apostrophe.
- 2026-12-12 UC-GOV-H02: the actor's name is looked up in the workspace member list on the screen, because a name join on the audit table would copy personal data into a log that is kept 365 days; a person who has left shows as "Former member".
- 2026-12-12 UC-GOV-H02: action names are shown as the spelled-out audit vocabulary (for example "Member role changed") in both languages; they are a technical record read by administrators, as in the leaders' logs, and a per-action translation table would have to change with every new audit action.
- 2026-12-12 UC-GOV-H02: client address and user agent stay out of the admin read model, so an administrator cannot profile a member's devices.
- 2026-12-12 UC-GOV-H04: no lock is added around the five-minute read-row check; a second read row from two simultaneous first reads is harmless, and a lock on the audit table would slow every audited request.
- 2026-12-12 UC-GOV-H08: the token list flags a token as over the cap when its whole life is more than the cap plus one day; the producer counts the cap from the moment of issue, so a one-day slack keeps a token issued exactly at the cap from being flagged.
- 2026-12-12 UC-GOV-H13: the token area is Owner-only, because the producer lists, issues and revokes tokens for the Owner alone (`ManageApiTokens`); this narrows the AD-1 line that says Owner and Admin list tokens, to the stricter answer, and an Admin sees the cap read-only with the "Owner only" label.
- 2026-12-12 UC-GOV-H13: the phone subset is enforced in the frame by hiding every other section's chip below tablet width (the open one stays); the pages themselves still answer by address.
- 2026-12-12 UC-GOV-H09: no second roles screen is built; the Roles section of the console links to the Account roles screens, which already hold the list, editor, usage and archive.
- 2026-12-12 UC-GOV-H14: marked DONE for the access rule only; page content gaps stay with the Accounts use cases that own them.
- 2026-12-13 UC-GOV-D14, UC-GOV-A04: the owner took both out of scope (register 15, points 2 and 3). The index rows are removed, the blocks stay with the decision, and neither is counted. Reason: a field cannot be secured end to end before the Work Management field work, and configurable roles already cover what a template would do.
- 2026-12-13 UC-GOV-D13: kept and closed as the engine's evaluation of stored rules; creating a rule by API or screen is out of scope under L15.
- 2026-12-13 UC-GOV-G10: the Board share dialog shows the refusal after the attempt and names who can turn guest invites on; it does not hide the control, because it reads no workspace settings and a Board manager may not hold that read. No artboard is needed.
- 2026-12-13 UC-GOV-G03: closed through the Page public link (UC-DCT-A15); Board links stay out of scope by the owner decision of 2026-10-30.
- 2026-12-13 UC-GOV-E10: a Board export request writes `BoardExported` to the workspace audit log with format, scope and filter; the entry never carries the file or its rows.
- 2026-12-13 UC-GOV-I03: no alias or mapping layer is built before a first rename (L18); a rehearsal test proves a rename needs its data migration and that the rewritten names evaluate as before.
- 2026-12-12 UC-GOV-D11: the pruned entry is written per workspace and carries only the count and the cutoff date, so a workspace is told about its own rows and never about another workspace's; the earlier single entry with no workspace could not be read by any administrator.
