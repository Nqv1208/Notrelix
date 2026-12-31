---
document_id: WRK-UC-AUTOMATION-INTEGRATIONS
document_type: workstream-use-case-catalog
status: active
owner: automation-integrations-team
applies_to:
  - automation
  - integrations
  - use-case-catalog
  - capability-acceptance
evidence:
  - docs/product/automation.md
  - docs/product/integrations.md
  - docs/workstreams/teams/automation-integrations.md
  - docs/workstreams/executions/automation-integrations/automation-integrations.spec.md
  - docs/workstreams/use-cases/README.md
review_on:
  - capability-state-change
  - product-semantic-change
  - team-capability-decomposition-change
---

# Use cases: Automation and Integrations

This file follows [README.md](README.md). It holds two contexts, each with its own capability letters: Automation (code AUT) and Integrations (code INT). Product meaning stays in [automation.md](../../product/automation.md) and [integrations.md](../../product/integrations.md). The capability grouping comes from [the team spec](../teams/automation-integrations.md). Requirement ids (AIREQ...) belong to the execution spec (removed; see git history); the certified evidence is in the certification (removed; see git history) and the test plan (removed; see git history).

Test path shorthand used in Evidence lines:

- T-AD = `backend/tests/Notrelix.Domain.Tests/Automation/**`
- T-AA = `backend/tests/Notrelix.Application.Tests/Features/Automation/**`
- T-AI = `backend/tests/Notrelix.Integration.Tests/Automation/**` and `Messaging/AutomationWorkEventRuntimeChainIntegrationTests.cs`
- T-ID = `backend/tests/Notrelix.Domain.Tests/Integrations/**`
- T-II = `backend/tests/Notrelix.Integration.Tests/Integrations/**`, `Messaging/CalendarWebhookProcessingRuntimeTests.cs`, `Messaging/WebhookFanOutRuntimeChainIntegrationTests.cs`
- FE-BS = `frontend/packages/product/work-management/web/src/components/board-settings/` (the real board automation UI)
- FE-WA = `frontend/packages/product/work-management/state/src/api/workspace-automations.api.ts`
- FE-INT = `frontend/apps/web/src/routes/workspaces/$workspaceId/integrations.tsx` and `integrations/`
- E2E-AUT = `frontend/e2e/real/automation.real.e2e.spec.ts`; E2E-INT = `frontend/e2e/real/integrations.real.e2e.spec.ts`; MOCK-INT = `frontend/e2e/mock/integrations.mock.e2e.spec.ts`

Design artboards (canvas `18L4jUXGfdXh7Wn9YQvA2x`): `Final-Automation` (rule editor, validation preview, run log, executor), `Final-M-Automation` (phone: rules, run log, rerun), `Final-Integrations` (connection list and detail, reauthorization, held operations), `Ecosystem` (where Automation and Integrations sit).

# Part 1. Assessment

## 1.1 Summary

Automation runs end to end for board rules whose trigger is a Work Management fact (item created, moved to a group, member assigned) and whose actions are MoveItem, ChangeStatus, AssignPerson, UpdateField, NotifyMember, SendEmail or an n8n Webhook. Rules are workspace routes with a `boardId`, run as one bound executor, take a new version on every edit, and write an execution with steps. One real e2e spec proves create, enable, trigger, edit and delete on a board. Schedules, templates, agents, manual runs, rerun of failed steps, realtime progress and a workspace-wide run feed exist only as domain code, mock handlers or design.

Integrations runs end to end for the outgoing webhook (connect with one-time signing secret, test delivery, pause, resume, disconnect, SSRF guard) and has a real OAuth redirect flow for Google Calendar and Slack that is proven only up to "not configured". The calendar webhook intake is verified, deduplicated and tenant-routed on the backend. Calendar sync itself (connect binding, manual sync, cursor, backfill, conflict) is mostly domain code; the manual sync handler throws `NotImplementedException`. There is no marketplace or plugin concept in the product docs.

No use case is DONE: none has an owner check or a 1 px design diff.

## 1.2 Capabilities and counts

Automation (letters follow the team spec order AUT-001 to AUT-014):

| Letter | Capability | Use cases | DEFINED | IMPLEMENTING | INTEGRATING | HARDENING | DONE | BLOCKED |
|---|---|---|---|---|---|---|---|---|
| A | AUT-001 Rule lifecycle | 8 | 0 | 0 | 0 | 0 | 8 | 0 |
| B | AUT-002 Trigger model | 8 | 1 | 0 | 0 | 0 | 7 | 0 |
| C | AUT-003 Condition model | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| D | AUT-004 Action model | 10 | 0 | 0 | 0 | 0 | 10 | 0 |
| E | AUT-005 Enable/disable lifecycle | 7 | 0 | 0 | 0 | 0 | 7 | 0 |
| F | AUT-006 Source-event subscription/matching | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| G | AUT-007 Execution creation | 6 | 0 | 0 | 0 | 0 | 6 | 0 |
| H | AUT-008 Execution state machine | 5 | 0 | 0 | 0 | 0 | 5 | 0 |
| I | AUT-009 Business retry/failure policy | 4 | 0 | 0 | 0 | 0 | 4 | 0 |
| J | AUT-010 Execution history/query | 5 | 0 | 0 | 0 | 0 | 5 | 0 |
| K | AUT-011 Automation authoring frontend | 8 | 0 | 0 | 0 | 0 | 8 | 0 |
| L | AUT-012 Realtime execution status | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
| M | AUT-013 Entitlement integration | 4 | 0 | 0 | 0 | 0 | 4 | 0 |
| N | AUT-014 Hardening/observability | 6 | 0 | 0 | 0 | 0 | 6 | 0 |
|  | Total | 79 | 1 | 0 | 0 | 0 | 78 | 0 |

Integrations (letters follow INT-001 to INT-014):

| Letter | Capability | Use cases | DEFINED | IMPLEMENTING | INTEGRATING | HARDENING | DONE | BLOCKED |
|---|---|---|---|---|---|---|---|---|
| A | INT-001 Connector catalog | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| B | INT-002 Connection lifecycle | 7 | 0 | 0 | 0 | 0 | 7 | 0 |
| C | INT-003 Provider authorization/OAuth | 5 | 1 | 0 | 0 | 0 | 4 | 0 |
| D | INT-004 Connection configuration | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
| E | INT-005 Credential reference/storage contract | 5 | 0 | 0 | 0 | 0 | 5 | 0 |
| F | INT-006 Outbound provider operation | 7 | 1 | 0 | 0 | 0 | 6 | 0 |
| G | INT-007 Inbound webhook verification | 4 | 0 | 0 | 0 | 0 | 4 | 0 |
| H | INT-008 Inbound event mapping | 8 | 0 | 0 | 0 | 0 | 8 | 0 |
| I | INT-009 Connection health | 4 | 0 | 0 | 0 | 0 | 4 | 0 |
| J | INT-010 Provider failure normalization | 1 | 0 | 0 | 0 | 0 | 1 | 0 |
| K | INT-011 Integration management frontend | 4 | 1 | 0 | 0 | 0 | 3 | 0 |
| L | INT-012 Rate/retry/provider limits | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
| M | INT-013 Entitlement integration | 1 | 0 | 0 | 0 | 0 | 1 | 0 |
| N | INT-014 Hardening/security | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
|  | Total | 55 | 3 | 0 | 0 | 0 | 52 | 0 |

Calendar sync and mapping use cases sit in INT capability H (Inbound event mapping) because the team spec has no separate sync capability. Marketplace and plugin use cases sit in INT capability A (Connector catalog).

## 1.3 The ten most important gaps

1. Enable/disable carries no expected version (UC-AUT-E01); a rule edit now names the version it read and a stale one is refused (UC-AUT-A04).
2. Only three trigger facts have a consumer (ItemCreated, ItemMovedToGroup, ItemAssigned). ItemUpdated, FieldChanged, ItemDeleted, FormSubmitted and ScheduleTrigger are now refused at save with `Automation_Trigger_NotRunnable` instead of saving and never firing (UC-AUT-B04); a schedule needs a runtime first (UC-AUT-B05).
3. `SlackMessage` runs in the backend and the workspace Automation page now writes it (UC-AUT-D09 and UC-INT-F03 DONE): an Owner or Admin picks an active Slack connection, a channel and a message, and the rule shows under the connection's Used by tab.
4. No scheduler runtime: Schedule intent, time zone and missed-run policy exist as design and `ScheduledJob` domain code only (UC-AUT-B05, UC-AUT-K08).
5. A failed step can be rerun (UC-AUT-I03); there is no workspace run feed, no realtime producer for `automation.execution.*` (UC-AUT-I03, UC-AUT-J03, UC-AUT-L01). Cancel of a Queued execution is built on the backend (UC-AUT-H04); its frontend action is not.
6. Calendar sync reads Google now: a calendar is bound to an OAuth connection by reference, Sync now queues a run that reads the provider page by page and keeps its read position (UC-INT-H01, UC-INT-H04, UC-INT-H05). Microsoft has no adapter. A conflict is recorded and shown on the Calendar page and on the item (UC-INT-H06), and an item is written to a provider calendar by a button on the item (UC-INT-H07).
7. FIXED: an expired grant is authorized again in place, disconnect revokes the grant at the provider, and a connection that lacks a permission says which feature stays off and asks for it (UC-INT-B04, UC-INT-C04, UC-INT-C05).
8. FIXED: an outgoing webhook is tried up to 8 times with backoff, has a delivery log and a secret that can be regenerated, and a provider call that stopped before its outcome was kept is settled without a second send (UC-INT-F05, UC-INT-F06, UC-INT-F07, UC-INT-E02).
9. Frontend contract islands: `frontend/packages/product/automation/**` models a different vocabulary (`card_status_changed`, `archive_card`), shows demo rules and has a placeholder mobile screen; `frontend/packages/features/integrations/**` calls endpoints that do not exist. The real UI lives in Work Management board settings and the web integrations route (UC-AUT-K06, UC-INT-K01).
10. No plan-downgrade policy, no admin pause-all switch, no failure notification to admins (UC-AUT-M03, UC-AUT-N06, UC-INT-I04, UC-INT-N02).

## 1.4 Defects in shipped code

| # | Defect | Where |
|---|---|---|
| DEF-1 | Fixed: enable/disable now needs the `version` the caller read (412 when stale) and an `Idempotency-Key` (UC-AUT-E01, E02). It had neither; the stored `ConfigurationVersion` was returned but never checked on write | `backend/src/Notrelix.API/Endpoints/Automation/Rules/Commands/SetAutomationRuleEnabledEndpoint.cs`, `backend/src/Notrelix.Application/Features/Automation/Rules/Commands/SetAutomationRuleEnabled/SetAutomationRuleEnabled.cs` |
| DEF-2 | Fixed: a rule edit names the version it read and a stale one answers 412 (UC-AUT-A04). Enable and disable carry theirs (DEF-1) | `.../Rules/Commands/UpdateAutomationRule/UpdateAutomationRule.cs` |
| DEF-3 | Rule list is bounded (200 rules a workspace, UC-AUT-A03); the execution list still pages by offset with no total or cursor | `.../Rules/Queries/GetWorkspaceAutomations/GetWorkspaceAutomations.cs`, `.../Executions/Queries/GetAutomationExecutions/GetAutomationExecutions.cs` |
| DEF-4 | `SlackMessage` validates and enables but never runs | `backend/src/Notrelix.Domain/Automation/RulesEngine/AutomationActionValidator.cs`, `.../Rules/Services/AutomationActionKinds.cs` |
| DEF-5 | Triggers with no consumer: ItemUpdated, FieldChanged, ItemDeleted, FormSubmitted, ScheduleTrigger | `backend/src/Notrelix.Domain/Automation/RulesEngine/AutomationTriggerValidator.cs`, `backend/src/Notrelix.Infrastructure/Messaging/Consumers/Automation/` |
| DEF-6 | Fixed earlier: a Draft takes no plan slot, the slot is consumed on enable (UC-AUT-A06, M04) | `backend/src/Notrelix.Application/Features/Automation/Rules/Commands/CreateAutomationRule/CreateAutomationRule.cs` |
| DEF-7 | Dead code: `TriggerCalendarSyncCommandHandler` throws `NotImplementedException`; `CalendarSyncJob` has no user; its permission marker is ManageWorkspaceSettings while all other integration commands use ManageIntegrations | `backend/src/Notrelix.Application/Features/Integrations/Calendar/Commands/TriggerCalendarSync/TriggerCalendarSync.cs`, `.../Calendar/Jobs/CalendarSyncJob.cs` |
| DEF-8 | Fixed: the revoked-connection consumer now revokes the Google or Slack grant at the provider (best effort, bounded redelivery, recorded in the audit trail) before it destroys the stored secret (UC-INT-B04) | `backend/src/Notrelix.Application/Features/Integrations/Connections/Commands/DisconnectIntegration/DisconnectIntegration.cs` |
| DEF-9 | Fixed for Google: the authorize address carries a PKCE S256 challenge proved at the code exchange (UC-INT-C01); Slack is left on its client secret and protected `state` on purpose, because its PKCE makes the app a public client | `backend/src/Notrelix.Infrastructure/Integrations/Connections/IntegrationOAuthStateProtector.cs`, `IntegrationOAuthClient.cs` |
| DEF-10 | Connect webhook has no idempotency key (on purpose: the answer holds the one-time secret); a retry after a lost response is now refused as already-connected instead of creating a second connection | `backend/src/Notrelix.API/Endpoints/Integrations/Connections/IntegrationConnectionEndpoints.cs` |
| DEF-11 | Calendar connect takes a raw `AccessToken` in the request body and has no frontend; calendar disconnect and connect are not idempotent | `backend/src/Notrelix.API/Endpoints/Integrations/Calendar/CalendarEndpoints.cs`, `.../Calendar/Commands/ConnectCalendar/ConnectCalendar.cs` |
| DEF-12 | Outbound webhook redelivery gives up after intervals of 1 s, 5 s, 30 s | `backend/src/Notrelix.Infrastructure/Messaging/Consumers/Integrations/IntegrationWebhookDispatchRequestedConsumerDefinition.cs` |
| DEF-13 | Mock-only or dead frontend: `AutomationsTab` shows built-in demo rules; `MobileAutomationScreen` is a title and workspace id; `AutomationRuleRepository` has no production adapter; `integrations.service.ts` calls `/webhooks` and `/connections` routes that the backend does not have | `frontend/packages/product/automation/web/src/components/automations-tab.tsx`, `.../mobile/src/components/mobile-automation-screen.tsx`, `.../state/src/data/repositories.ts`, `frontend/packages/features/integrations/src/core/api/integrations.service.ts` |
| DEF-14 | The board rule UI cannot show or edit Webhook, SlackMessage or CreateItem actions (`toAction` returns null for them) | `frontend/packages/product/work-management/state/src/api/workspace-automations.api.ts` |
| DEF-15 | Realtime adapter for `automation.execution.*` exists but no backend producer publishes those events | `frontend/packages/product/automation/state/src/realtime/execution-adapter.ts` |
| DEF-16 | Execution `Skipped` does not exist in `AutomationExecutionStatus` (Queued, Running, Succeeded, Failed, Cancelled), although design and AUT-011 show "condition not met" as a skipped run | `backend/src/Notrelix.Domain/Automation/Executions/AutomationExecutionStatus.cs` |

Authorization is applied in the pipeline for every Automation and connection endpoint (marker `IRequirePermission`); no endpoint was found without a permission marker. The calendar webhook route is anonymous by design and is signature-authenticated.

## 1.5 Enterprise baseline

Compared with Jira Automation (rule actor, audit log with failed and queued-for-retry statuses, execution limits per plan; community and tracker sources: [Atlassian community thread on retries](https://community.atlassian.com/forums/Automation-articles/Retrying-automation-rules-for-enhanced-reliability/ba-p/2960443), [Atlassian tracker AUTO-1171](https://jira.atlassian.com/browse/AUTO-1171)), Slack (signed requests, OAuth scopes granted by the installer: [Verifying requests from Slack](https://api.slack.com/docs/verifying-requests-from-slack), [Slack authentication](https://api.slack.com/authentication)), and the common pattern of Zapier, Microsoft Power Automate and ServiceNow (rule owner, run history with per-step results, re-run of failed runs, connection owner and reauthorization):

| Baseline capability | Notrelix today | Catalog use case |
|---|---|---|
| Rule runs as a named actor and stops when the actor loses access | Done in the backend (executor, auto-disable with reason) | UC-AUT-E03, UC-AUT-G02 |
| Run history with status per step and the rule version used | Done (steps, `ruleVersion`) | UC-AUT-J01, UC-AUT-J02 |
| Statuses include skipped and queued-for-retry | Missing `Skipped`; retry state is not shown | UC-AUT-C02, UC-AUT-I01 |
| Re-run a failed run or step | Built | UC-AUT-I03 |
| Workspace-wide run feed with filters | Missing | UC-AUT-J03 |
| Per-plan limits and a visible limit state | Backend gate exists | UC-AUT-M01 to UC-AUT-M04 |
| Admin kill switch for all rules | Missing | UC-AUT-N06 |
| Audit of rule changes in the workspace audit log | Built | UC-AUT-J05 |
| Connections owned by an admin, reauthorization without losing config | Backend merges on reauthorize; no UI | UC-INT-C04 |
| Signed outbound webhooks with retry, delivery log, secret rotation | Signed, 3 retries, no log, no rotation | UC-INT-F01, UC-INT-F05, UC-INT-F06, UC-INT-E02 |
| Signature-verified inbound webhooks with replay protection | Done for calendar | UC-INT-G01 to UC-INT-G04 |
| Least-privilege scopes and re-consent on scope change | Each feature names the scope it needs; a missing one is asked for on the connection | UC-INT-C05 |
| App directory or marketplace with admin allow-list | Not in the product docs | UC-INT-A03 |
| Failure notices to admins when a connection breaks | Missing | UC-INT-I04 |
| Audit of connect and disconnect | Built | UC-INT-N02 |

# Part 2. Index

Automation capability letters (team spec capability, in listed order): A Rule lifecycle (AUT-001), B Trigger model (AUT-002), C Condition model (AUT-003), D Action model (AUT-004), E Enable/disable lifecycle (AUT-005), F Source-event subscription and matching (AUT-006), G Execution creation (AUT-007), H Execution state machine (AUT-008), I Business retry and failure policy (AUT-009), J Execution history and query (AUT-010), K Automation authoring frontend (AUT-011), L Realtime execution status (AUT-012), M Entitlement integration (AUT-013), N Hardening and observability (AUT-014).

Integrations capability letters: A Connector catalog (INT-001), B Connection lifecycle (INT-002), C Provider authorization and OAuth (INT-003), D Connection configuration (INT-004), E Credential reference and storage (INT-005), F Outbound provider operation (INT-006), G Inbound webhook verification (INT-007), H Inbound event mapping, with calendar sync (INT-008), I Connection health (INT-009), J Provider failure normalization (INT-010), K Integration management frontend (INT-011), L Rate, retry and provider limits (INT-012), M Entitlement integration (INT-013), N Hardening and security (INT-014).

Column values: BE, FE, Design and Real e2e use Y (present), P (partial) or N (none).

## Automation index

| ID | Use case | Capability | Actors | BE | FE | Design | Real e2e | State | Gap |
|---|---|---|---|---|---|---|---|---|---|
| UC-AUT-A01 | Create a board rule | A Rule lifecycle | board Manager (ManageBoard on the board) | Y | Y | Y | Y | DONE | Application `AutomationRuleEditAndListTests` (create refused at the 200-rule ceiling, another workspace not counted), Integration `CreateAutomationRulePipelineTests` (another workspace's owner cannot create, edit, delete, restore or list; one key one rule), `CreateAutomationRuleDraftCapacityTests`; web component tests `workspace-rules.interaction.component.test.tsx` (36 of 36, en and vi) (create, too-many refusal keeps the form open) |
| UC-AUT-A02 | Create a workspace-level rule (no board) | A Rule lifecycle | workspace Owner and Admin (ManageWorkspaceSettings) | Y | N | N | N | DONE | backend proven through the real pipeline (Admin creates and enables, Member and Guest refused); the UI is intentionally not offered by the 2026-10-30 lead decision, the workspace page is K07 |
| UC-AUT-A03 | List the rules of a board or workspace | A Rule lifecycle | board Manager (ManageBoard) with `boardId` | Y | Y | Y | Y | DONE | the list is one bounded read (200 rules a workspace, ordered by name, `Take` 200); Application `AutomationRuleManagementAuthorityTests` (board claim lists only that board), `AutomationRuleEditAndListTests`; Integration cross-workspace list denied; web loading, empty, error, forbidden |
| UC-AUT-A04 | Edit a rule into a new version | A Rule lifecycle | as A01 | Y | Y | Y | Y | DONE | expected version (412 on a stale one, nothing saved), same definition is no new version, conflict state in the editor; Application `AutomationRuleEditAndListTests`, Integration `EditThroughThePipeline_AStaleVersionIsRefused_AndAnEditIsOneNewVersion`, web `workspace-rules-conflict` |
| UC-AUT-A05 | Delete a rule | A Rule lifecycle | as A01 (ManageBoard or ManageWorkspaceSettings) | Y | Y | Y | Y | DONE | Application `AutomationRuleEditAndListTests` (a second delete and a wrong board claim are NotFound), `AutomationMultiActionTests` (in-flight run finishes, capacity released once under its own identity, history readable 90 days then gone); web delete confirmation |
| UC-AUT-A06 | Save a rule as a draft | A Rule lifecycle | as A01 | Y | Y | Y | N | DONE | a Draft takes no plan slot (Application `CreateAutomationRuleDraftCapacityTests`) and never matches a trigger (Domain `AutomationRuleActivationInvariantTests`); a new rule is off until turned on |
| UC-AUT-A07 | Restore a deleted rule | A Rule lifecycle | board Manager or Owner and Admin, same as delete | Y | N | N | N | DONE | deleted-rules list (restore window, newest first) and Restore button: Application `AutomationRuleEditAndListTests`, `RestoreAutomationRuleTests`; Integration cross-workspace restore refused; web `workspace-rules-deleted`, `workspace-rules-deleted-states` |
| UC-AUT-A08 | Create a rule from a template | A Rule lifecycle | as A01 | Y | Y | N | N | DONE | built-in templates that fill the rule form; see the State line |
| UC-AUT-B01 | Fire a rule when an item is created | B Trigger model | set up by a board Manager (A01) | Y | Y | Y | N | DONE | Line 1: Integration `AutomationTriggerMatrixIntegrationTests` (`ItemCreatedTrigger_StagesN8nIntent`; a duplicate source event makes no second execution), `AutomationWorkEventRuntimeChainIntegrationTests.CreatedWorkEvent_ReachesRealConsumer_AndStagesExecutionIntent` through the real consumer, and `Rls/AutomationTenantIsolationTests.FactOfWorkspaceOne_LoadsOnlyWorkspaceOneRules_EvenWhenAnotherWorkspaceHasOne` (a fact of another workspace never matches), all run on real Postgres. Line 2: web `workspace-rules-triggers` (the picker offers Item created and only the two other triggers the runtime fires) and `workspace-rules-runs` (the run appears in the log with its version). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-B02 | Fire a rule when an item moves to a group | B Trigger model | as B01 | Y | Y | Y | Y | DONE | Line 1: Integration `AutomationTriggerMatrixIntegrationTests.ItemMovedTrigger_StagesMoveItemIntent`, `AutomationWorkEventRuntimeChainIntegrationTests.MovedWorkEvent_ReachesRealConsumer_AndRedeliveryClaimsExactlyOnce` and `AutomationWorkActionChainIntegrationTests` (the move goes through the target's authority and a replay moves once), run on real Postgres; Application `AutomationBoardScopeTests.GroupFilter_MatchesOnlyTheGroupTheItemMovedInto` (a move to the filter group runs, a move to another group does not) and `AutomationConditionSaveTests.ATriggerGroupOfAnotherBoard_IsRefusedAtSave_AndNoRuleIsCreated`. Line 2: web `workspace-rules-triggers` and `workspace-rules-create` (Moved to the group shows its group picker; the form is not ready until a group is chosen) and `workspace-rules-runs`. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-B03 | Fire a rule when a person is assigned | B Trigger model | as B01 | Y | P | Y | N | DONE | Line 1: Integration `AutomationTriggerMatrixIntegrationTests.MemberAssignedTrigger_StillStagesN8nIntent_WithOneExecutionPerSourceEvent` (one execution per fact, a duplicate makes none), run on real Postgres. Line 2: web `workspace-rules-triggers` (the assigned trigger is offered) and `workspace-rules-runs`. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-B04 | Triggers on update, field or status change, delete, form submit | B Trigger model | as A01 | P | P | Y | N | DONE | the four triggers with no fact behind them are refused at save with `Automation_Trigger_NotRunnable`, told beside the trigger; ItemCreated, ItemMovedToGroup and ItemAssigned run |
| UC-AUT-B05 | Run a rule on a schedule | B Trigger model | as A01 | P | P | Y | N | DONE | Run: the sweep worker (`ScheduledRuleSweeper`) starts a workspace schedule's webhook rule once per occurrence (stable occurrence id). A board schedule (decision 2026-12-08, coordinator, owner-delegated) acts on each live item of its board that matches the rule's conditions at fire time, one execution per (rule, occurrence, item), cap 500 per occurrence with one `item cap reached` skipped record, archived items excluded, through `IWorkItemActions.ListActiveItemIdsAsync` (Work port, no direct join). The fire-time check (`AutomationRuleStanding.FindRunnerPermissionStopAsync`, also run before any event execution) asks the request pipeline's own permission engine (`AccessPolicyEngine` over the runner's facts, custom roles included) for ManageAutomation and ManageIntegrations on the rule resource; a denial or an unreadable permission switches the rule off with `RunnerNoLongerPermittedReason`. A board rule uses the board edit proof. A board the runner cannot locate switches the rule off with `BoardNoLongerReachableReason`. Each event-triggered execution counts on its own against the per-rule rate limit; the executions one scheduled occurrence fans out to count as one start, keyed on the stored occurrence id (`scheduled_occurrence_id`), never on a timestamp. The schedule editor is UC-AUT-K08, still IMPLEMENTING. Evidence: `ScheduledBoardRuleTests` (fan-out, rerun, cap+1, conditions, cross-workspace, runner lost board), `RunnerPermissionTests` (demoted runner: event and schedule not fired, rule disabled; admin fires), `ScheduledRuleAssemblyTests`, Integration `ScheduledRuleWorkerIntegrationTests.ABoardSchedule_ActsOnEachLiveItemOfItsBoard_ExactlyOnce_AndNeverOnAnArchivedOne`. |
| UC-AUT-B06 | Run a rule by hand on an item | B Trigger model | any actor who can edit the item | Y | Y | N | N | DONE | a Manual trigger on a board rule; Run automation on the card runs it as the person who pressed it (runner unchanged); Application `RunAutomationRuleManuallyTests`, Integration `AutomationTenantIsolationTests` (application role) |
| UC-AUT-B07 | An unknown or changed trigger type fails closed | B Trigger model | system | Y | Y | Y | N | DONE | list field `invalidCode`; enable refused, run fails closed; invalid notice and locked switch: Application `AutomationRunnerAndCheckTests`, Domain `AutomationUnknownDiscriminatorTests`, web `workspace-rules-invalid` |
| UC-AUT-B08 | Start a rule from an inbound provider event | B Trigger model | system, after Integrations has verified and translated the event | Y | Y | N | N | DONE | GitHub issue and comment events of a linked repository start workspace rules; the live check with GitHub is not run |
| UC-AUT-C01 | Add all-of equals conditions | C Condition model | as A01 | Y | Y | Y | N | DONE | Line 1: Application `AutomationMultiActionTests.Conditions_AreAnAndOfEqualsTests` (all must hold; a missing field value is not equal; an unknown kind is refused), `AutomationConditionSkipTests` (a condition not met does not run), `AutomationConditionSaveTests` (ten conditions saved, eleven refused, only the three kinds, board rules only, a status of another board refused by the board); Domain `AutomationConditionDefinitionTests`. Line 2: web `workspace-rules-create` builds a condition (group, status or field), `workspace-rules-typed-values` types a field condition's value, and a refused save is told at the part of the form it belongs to (`workspace-rules-field-error`). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-C02 | A condition not met is shown as skipped, not failed | C Condition model | any reader of run history (J01 permission) | Y | Y | Y | N | DONE | Line 1: Application `AutomationConditionSkipTests` (a condition not met keeps a Skipped run, dispatches nothing, counts no failure and leaves the rule on; a condition that cannot be checked keeps a Skipped run with its own reason `automation.conditions-unevaluable`, once per fact), Domain `AutomationExecutionSkippedTests`. Decision: an unevaluable condition is recorded as Skipped with that reason, not Failed, because a deleted or closed item is not the rule's defect and a Failed run would count toward switching the rule off. Line 2: web `workspace-rules-skip-reasons` (the run log words conditions not met, conditions could not be checked, account suspended, chain stopped and rate limited, never as a failure). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-C03 | Actor and time conditions, OR and nesting | C Condition model | as A01 | Y | Y | N | N | DONE | built; see the State line |
| UC-AUT-D01 | Move the item to a group | D Action model | executor (bound creator) holding the MoveItem decision on the item | Y | Y | Y | Y | DONE | Integration `AutomationMoveItemExecutorCompositionIntegrationTests`, Application `AutomationExecutorIdentityTests`; web action picker `workspace-rules-create` |
| UC-AUT-D02 | Change the item status | D Action model | executor with edit permission on the item | Y | Y | Y | Y | DONE | Integration `AutomationWorkActionChainIntegrationTests`; web action picker `workspace-rules-create`, `workspace-rules-edit` |
| UC-AUT-D03 | Assign a person | D Action model | executor with permission to assign on the item | Y | Y | Y | Y | DONE | Integration `AutomationWorkActionChainIntegrationTests`; Application `AutomationMultiActionTests` (a redelivery assigns once); web action picker |
| UC-AUT-D04 | Set a field value | D Action model | executor with edit permission on the item | Y | Y | Y | N | DONE | value typed by the field (text stays a string, number a number, date a round-trip date, checkbox a boolean): Domain `AutomationFieldValueEncodingTests` (13 cases), state `workspace-automations-api.unit.test.ts`, web `workspace-rules-typed-values` |
| UC-AUT-D05 | Notify a member or send an email | D Action model | executor | Y | Y | Y | Y | DONE | Application `AutomationMultiActionTests` (the notification is sent once per logical outcome), Integration `AutomationWorkActionChainIntegrationTests`; web `workspace-rules-edit` (notify), action picker (email) |
| UC-AUT-D06 | Run up to five actions in order | D Action model | as A01 | Y | Y | Y | Y | DONE | a failed run shows the actions it never reached as Not run (`NotRun` step in the execution DTO): Application `AutomationRuleEditAndListTests`, web `workspace-rules-runs` |
| UC-AUT-D07 | Create an item | D Action model | executor with create permission on the target board | P | N | N | N | DONE | refused at save with `Automation_Action_NotRunnable`, told beside the actions, until an executor exists |
| UC-AUT-D08 | Call an n8n webhook | D Action model | ManageIntegrations on create and enable (workspace path) | Y | P | P | N | DONE | authored on the workspace Automation page (UC-AUT-K07), run history there; no real e2e |
| UC-AUT-D09 | Send a Slack message | D Action model | ManageIntegrations | Y | Y | P | N | DONE | Run: the workspace Automation page (UC-AUT-K07) offers the action: an Owner or Admin picks Send a Slack message in the new-rule form, chooses one of the workspace's active Slack connections (by name, never a token), types a channel and a message, and the rule is saved off with the connection's identity in its action; a saved Slack rule is a row of that connection's Used by tab, its runs-as box and the disconnect impact. The server's refusals (connection not in the workspace or not Slack, not Active, expired, no chat:write grant, a channel or message it does not accept) are told beside the field with the form kept. Creating the rule now needs ManageIntegrations as a webhook rule does. Open: no box-tree diff of the form against a drawn Slack board (there is none), and a skipped Slack step is not resumed after reconnecting. |
| UC-AUT-D10 | A deleted or archived target blocks enable or fails the step | D Action model | the actor enabling | Y | P | Y | N | DONE | Built: enable checks every action, condition and the trigger group and refuses with `Automation_Rule_BrokenReference` listing kind, id and field. The rules list names every blocking target in the person's language (web `workspace-rules-broken`, en and vi); a gone target fails a run's step as terminal (Application `AutomationFailureClassTests`). |
| UC-AUT-E01 | Enable a rule | E Enable/disable lifecycle | board Manager (ManageBoard) | Y | Y | Y | Y | DONE | Built and run: the switch quotes the rule `version` it read (`expectedVersion`, required; a stale one is a 412 `automation.rule.version-conflict` and nothing changes) and carries an `Idempotency-Key` (a retry replays the first result); enabling an Active rule is a no-op with no version bump and no second plan slot. Run: Application `AutomationRuleSwitchVersionTests`; Integration `CreateAutomationRulePipelineTests.Switch_QuotesTheRuleVersion_ARetryReplaysTheFirstResult_AndANoOpKeepsTheVersion` and `BillingCapacityFlowIntegrationTests` (enable retried under one key takes one slot) on Postgres; FE `setEnabled` sends version and key, a 412 shows the conflict notice and re-reads the list (`workspace-rules-conflict`, mock `workspace-automations.unit.test.ts`). Executor re-check on enable and the broken-reference refusal are unchanged (D10). |
| UC-AUT-E02 | Disable a rule | E Enable/disable lifecycle | ManageBoard or ManageWorkspaceSettings only (kill switch | Y | Y | Y | Y | DONE | Built and run: as E01 for version, key and no-op; turning a running rule off asks first and says no later event starts it and that runs already started finish (`workspace-rules-turn-off`, en and vi); the evaluator loads Active rules only, so a later fact makes no execution (`AutomationEngineLifecycleIntegrationTests.AFact_StartsOnlyTheRules...`, a Disabled rule gets none) and the run history stays readable. Needs ManageBoard or ManageWorkspaceSettings only (`AutomationPermissionMarkerTests`). |
| UC-AUT-E03 | A rule stops when its runner loses access | E Enable/disable lifecycle | system reacting to Workspaces facts | Y | Y | Y | N | DONE | Built and run: Integration `AutomationEngineLifecycleIntegrationTests.MemberStandingFacts_StopOnlyThatRunnersActiveRules_WithTheReason_AndRedeliveryChangesNothing` (production consumers, Postgres, app and worker logins): a removed or suspended runner, or a demotion, stops that runner's Active rules of that workspace with the stored reason; a promotion changes nothing; a redelivered fact changes nothing; another person's rule, the same person's rule in another workspace and a rule a person switched off are untouched. The board rule list (WorkspaceRulesSection) shows the reason in the person's language with the next step (`workspace-rules-reason-known`, en and vi); nothing re-enables a rule when the person comes back. |
| UC-AUT-E04 | Change the person a rule runs as | E Enable/disable lifecycle | a board Manager picks a person who can edit the board | Y | Y | Y | N | DONE | `SetRunner` command (new version, 412 on stale, new runner must hold the action permissions) and in-place picker: Application `AutomationRunnerAndCheckTests`, Integration `CreateAutomationRulePipelineTests`, web `workspace-rules-runner` |
| UC-AUT-E05 | A rule stops after repeated failures | E Enable/disable lifecycle | system | Y | Y | N | N | DONE | Built and run: on the fifth consecutive failure the evaluator disables the rule with the reason and tells the runner in-app (`IAutomationMessagePort.NotifyMemberAsync`, one notice per rule version, naming the item whose fact tripped it). Integration `AutomationEngineLifecycleIntegrationTests.FiveFailedRuns_StopTheRule_AndTheRunnerIsToldOnce_EvenWhenTheFactIsDeliveredTwice`; Application `TrippedRule_TellsTheRunnerOnce_AboutTheItemThatTrippedIt`, window tests in `AutomationRuleEvaluatorGuardTests` (enabling or editing resets the window, skips do not count); FE shows the reason in the list. |
| UC-AUT-E06 | Pause and resume rules with the board | E Enable/disable lifecycle | system on board archive and unarchive | N | N | N | N | DONE | consumers on board.archived and board.unarchived pause and resume only the board rules the archive paused; Application AutomationBoardLifecycleTests, Integration ScheduledRuleWorkerIntegrationTests; web reason text en and vi |
| UC-AUT-E07 | Check a rule before enabling it | E Enable/disable lifecycle | as E01 | Y | Y | Y | N | DONE | read-only `check` (invalid definition, no runner, runner lost access, every broken target) and in-place result: Application `AutomationRunnerAndCheckTests`, Integration `CreateAutomationRulePipelineTests`, web `workspace-rules-check` |
| UC-AUT-F01 | One fact starts each matching rule once | F Source-event subscription/matching | system | Y | N | N | Y | DONE | Built and run: unique index `ux_automation_executions_rule_trigger` is in the baseline migration (`20260702093805_SchemaBaseline`); Integration `AutomationEngineLifecycleIntegrationTests.AFact_StartsOnlyTheRules...OncePerRule` (a fact delivered twice starts each matching rule once, the second claim observed at the dedup filter), `AutomationWorkEventRuntimeChainIntegrationTests`, `AutomationN8nDurabilityIntegrationTests.DuplicateSameSourceTrigger_DatabaseUniqueness_AllowsOnlyOneExecution`. The source transaction never runs automation inline: the consumer does, after the outbox. |
| UC-AUT-F02 | Filter by group on the trigger | F Source-event subscription/matching | as A01 | Y | Y | Y | Y | DONE | Built and run: Integration `AutomationEngineLifecycleIntegrationTests.AFact_StartsOnlyTheRules...OncePerRule` (a rule filtered on the target group or the origin group starts only for that move; a rule naming another group starts nothing); a group of another board is refused at save (`AutomationBoardScopeTests`); the group picker is in the rule editor. |
| UC-AUT-F03 | A fact from another workspace never matches | F Source-event subscription/matching | system | Y | N | N | N | DONE | Built and run: Integration `AutomationEngineLifecycleIntegrationTests.AFact_StartsOnlyTheRules...OncePerRule` (a rule of another workspace with the same group id value never runs for the fact, through the real consumer and tenant filter) and `Rls/AutomationTenantIsolationTests` (application login: reads, updates, deletes and inserts across workspaces return nothing or are denied). |
| UC-AUT-G01 | Each execution freezes the rule version | G Execution creation | system | Y | Y | Y | Y | DONE | Line 1: Domain `AutomationExecutionVersionTests`; Application `AutomationMultiActionTests.AnEditedRule_DoesNotChangeAnExecutionThatStartedOnTheOldVersion` and `AutomationRuleEditAndListTests` (an edit is version plus one and started runs keep theirs); skipped runs freeze the version too. Line 2: web `workspace-rules-runs` and `workspace-rules-skip-reasons` show the version on every run row. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-G02 | The runner is re-checked on every execution | G Execution creation | system as executor | Y | Y | Y | N | DONE | Line 1: Application `AutomationExecutorIdentityTests` (runs as the executor, never the trigger actor; an executor who lost the permission or the target turns the rule off with a reason and changes nothing; removed, suspended and demoted members turn their rules off, a promotion does not); Integration `AutomationMoveItemExecutorCompositionIntegrationTests` (real chain: `MoveItemComposition_RunsAsTheExecutor_NotAsTheTriggerActor`, `..._ExecutorLosesBoardAccess_DisablesTheRule...`, `ExecutorRemoved_...`, `ExecutorSuspended_...`, `ExecutorDemoted_DisablesTheRule_ButAPromotionDoesNot`), run on real Postgres. Line 2: web `workspace-rules` and `workspace-rules-reason-known` (the reason the system gave is worded in the list) and `workspace-rules-runs-as` (the rule card names the person it runs as). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-G03 | Chains and runaway rules are bounded | G Execution creation | system | Y | Y | N | N | DONE | Line 1: Application `AutomationRuleEvaluatorGuardTests` (a chain deeper than the cap, or caused by the rule's own run, does not start and now keeps one Skipped run `automation.chain-stopped`; a rule past its window allowance is throttled and keeps one Skipped run `automation.rate-limited` per window so a runaway cannot fill its history; neither counts as a failure), Integration `AutomationTriggerMatrixIntegrationTests.FactCausedByTheRulesOwnExecution_DoesNotRetrigger_OnRealPostgres`. Line 2: web `workspace-rules-skip-reasons` words both stops in the run log. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-G04 | Concurrent claims never duplicate work | G Execution creation | system | Y | N | N | N | DONE | n8n claim (`AutomationN8nDurabilityIntegrationTests`) and work actions keyed by the execution; two parallel deliveries move the item once: Integration `MoveItemComposition_TwoParallelDeliveriesOfOneExecution_MoveTheItemExactlyOnce` |
| UC-AUT-G05 | An automated change names the rule and the runner | G Execution creation | any viewer of the changed item | Y | Y | Y | N | DONE | Line 1: the history row holds the rule name and its actor is the runner: Infrastructure `ItemActivityConsumersTests.AChangeARuleMade_NamesTheRule_AndKeepsTheRunnerAsTheActor` and `APersonsChange_CarriesNoRuleName`; Integration `AutomationMoveItemExecutorCompositionIntegrationTests.MoveItemComposition_RunsAsTheExecutor_NotAsTheTriggerActor`. Line 2: the item history reads the runner's line followed by the rule (`activity-words.unit.test.ts`, en and vi) and `activity-mapper.unit.test.ts` carries the rule name from the API; the earlier note that the item history had no rule line was out of date. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-G06 | Test-run a rule | G Execution creation | as A01 | Y | Y | N | N | DONE | a read-only dry run for a sample card: the steps that would run, or why none would (conditions not met, card unreadable, something stops the rule); Application `TestAutomationRuleTests`, Integration `AutomationTenantIsolationTests` (application role) |
| UC-AUT-H01 | An execution moves Queued, Running, then ends | H Execution state machine | system | Y | Y | Y | Y | DONE | Built and run: Integration `AutomationN8nDurabilityIntegrationTests` (13), `N8nDispatchRuntimeChainIntegrationTests` (4) and `AutomationTriggerMatrixIntegrationTests` on Postgres through the production consumers: Queued, Running, then Succeeded or Failed; a finished execution never changes state (a cancelled one stays Cancelled when its dispatch arrives late); crash residue never re-fires; Domain `AutomationExecutionTests`; the run history shows queued, running, succeeded, failed, cancelled and skipped badges. |
| UC-AUT-H02 | See each step of a run | H Execution state machine | as J01 | Y | Y | Y | Y | DONE | Built and run: the run history carries each step's index, type, status and error (`AutomationExecutionDto.Steps`; `AutomationMultiActionTests`, run list in `workspace-rules.interaction.component.test.tsx`). Stored errors are fixed categories, never provider text (`N8nClient`, `HandleN8nCallback`). Decision: the steps stay in the execution's progress JSON; the unused `AutomationExecutionStep` table is not the contract. The "Not run" step state belongs to UC-AUT-D06. |
| UC-AUT-H03 | Partial failure keeps what already happened | H Execution state machine | as J01 | Y | Y | Y | N | DONE | Built and run: `AutomationMultiActionTests.ARejectedAction_FailsTheExecution_AndLaterActionsDoNotRun` and its sibling cases (earlier effects stay, no rollback) and the step list in the run history (`workspace-rules-runs`). Rerun is UC-AUT-I03. |
| UC-AUT-H04 | Cancel a queued execution | H Execution state machine | board Manager or Owner and Admin | Y | Y | N | N | DONE | Built and run: `CancelAutomationExecutionTests`, `AutomationExecutionCancelQueuedTests`, Integration `N8nDispatchRuntimeChainIntegrationTests.CancelledBeforeItStarted_NoActionRuns_WhenItsDispatchIsDelivered_AndItStaysCancelled` (Postgres, real consumer: the provider is never called); the cancel action with its confirmation and the refusal notice are in the rule's run history (`workspace-rules-cancel-run`, `-cancel-refused`, `-cancel-only-queued`). Decision: no expected version, because the state guard is the concurrency check: a run that started in the meantime is refused with 409 and the page says so. |
| UC-AUT-H05 | An unknown outcome is held, never re-fired | H Execution state machine | system | Y | Y | Y | N | DONE | unknown outcome settles Failed, never re-fired: Integration `AutomationN8nDurabilityIntegrationTests`; held state worded in the run log; reconciliation by the runbook (N03) |
| UC-AUT-I01 | Retryable failures retry within one budget | I Business retry/failure policy | system | Y | Y | N | N | DONE | Built and run: Integration `N8nDispatchRuntimeChainIntegrationTests.RetryableRateLimit_DurableAttemptEvidence_SurvivesRealMassTransitRetry` and `AutomationN8nDurabilityIntegrationTests` (a retryable failure is recorded, the claim is released, the same execution identity is redelivered and one effect results; the recorded failed attempts are 1 when the second attempt succeeds); Domain `AutomationExecutionRetryTests`. The run history says "Retrying, attempt N" on a waiting run with a recorded attempt (`workspace-rules-retrying`, en and vi). |
| UC-AUT-I02 | A terminal failure shows a safe, useful reason | I Business retry/failure policy | as J01 | Y | Y | Y | N | DONE | Built and run: `AutomationExecutionDto.FailureClass` (OpenAPI, web and desktop clients regenerated) carries the stable class of a Failed run and of a run waiting for another attempt, none after a success (`AutomationExecutionFailureClassDtoTests`); the run history words each class in en and vi and never shows the raw text of a retried attempt (`workspace-rules-runs`, `workspace-rules-retrying`); a run that failed before the class was stored keeps its fixed-category text. |
| UC-AUT-I03 | Rerun a failed step | I Business retry/failure policy | board Manager | Y | Y | Y | N | DONE | rerun command, button in the run log; the rerun is a new linked run |
| UC-AUT-I04 | A gone target or revoked permission is terminal | I Business retry/failure policy | system | Y | Y | N | N | DONE | Built and run: the class (`target_gone`, `permission_revoked`, `invalid_configuration`, `rule_inactive`, `target_rejected`, `outcome_unknown`, `transient`) decides the retry: only `transient` is re-queued (`AutomationFailureClassTests` Domain and Application, Integration `AutomationTriggerMatrixIntegrationTests` terminal cases). It is now in the execution DTO and the run history, where a gone target reads "what the rule points at no longer exists" and a lost permission says the rule was turned off (E03). |
| UC-AUT-J01 | Read the recent runs of a rule | J Execution history/query | ManageBoard (with `boardId`) or ManageWorkspaceSettings | Y | Y | Y | Y | DONE | Line 1: Application `AutomationExecutionHistoryReadTests` (25 runs: page 1 of 20 returns the 20 newest, page 2 the other 5, page size clamped to 100; the only payload a run keeps holds identifiers and no item data), `AutomationRuleManagementAuthorityTests` (a board claim of another board is NotFound), `AutomationMultiActionTests.ADeletedRulesHistory_IsReadableFor90Days_ThenGone`. Line 2: web `workspace-rules-runs`, `workspace-rules-runs-error` (loading, empty, error with retry) and `workspace-rules-forbidden` (permission denied). Decision: the web shows the 20 newest runs; offset paging without a total stays as it is (DEF-3) and no older-runs control is offered. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-J02 | Open one run | J Execution history/query | as J01 | Y | Y | Y | N | DONE | Decision: there is no run-detail endpoint and none is added; the history row of a run is the run sheet. It shows the outcome, when it started, the rule version it froze, the attempts, why it failed or was skipped, and each action's result (done, failed, not run); the person it runs as is on the rule card. Line 1: Application `AutomationRuleEditAndListTests.AFailedRun_ShowsTheStepsItNeverReachedAsNotRun_AndKeepsTheError` and `ASucceededOrSkippedRun_AddsNoNotRunSteps`. Line 2: web `workspace-rules-runs`, `workspace-rules-retrying`, `workspace-rules-skip-reasons`, `workspace-rules-runs-as`. The item that triggered a run and who triggered it are not shown, because the list does not carry them. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-J03 | See all runs of a workspace and filter them | J Execution history/query | Owner and Admin (ManageWorkspaceSettings) | Y | Y | N | N | DONE | `GET /workspaces/{id}/automations` without `boardId` lists every board's rules; the page `/workspaces/{id}/automations` lists, filters by board and status, switches rules and opens the run history; `workspace-automations-page.interaction.component.test.tsx` |
| UC-AUT-J04 | Keep and purge history | J Execution history/query | system | Y | N | N | N | DONE | hourly worker sweep, 400 days for live rules and 90 days after a rule is deleted, never a Queued or Running run: Integration `AutomationHistoryRetentionIntegrationTests` |
| UC-AUT-J05 | Rule changes appear in the workspace audit log | J Execution history/query | Owner and Admin read the audit log | Y | N | N | N | DONE | the audit log screen lists every rule row (Created, Edited, Runner changed, Enabled, Disabled with reason, Removed, Restored) with the rule's name, in vi and en; the Owner's CSV export carries them with the before and after state |
| UC-AUT-K01 | See the rules of a board | K Automation authoring frontend | board Manager | Y | Y | Y | Y | DONE | web `workspace-rules.interaction.component.test.tsx`, `workspace-automations-scope.component.test.ts` (a board or workspace switch shows no rule of the old scope and drops a late answer) |
| UC-AUT-K02 | Compose a rule: trigger, conditions, actions | K Automation authoring frontend | board Manager | Y | Y | Y | Y | DONE | Line 1: the request is A01 and A04 (their Application and Integration tests). Line 2: web `workspace-rules-create`, `workspace-rules-edit`, `workspace-rules-typed-values`, `workspace-rules-edit-conflict` (a stale save keeps the form open and names the newer version with Reload), `workspace-rules-forbidden`, and `workspace-rules-field-error` (a server rejection of the name, the trigger, the conditions, the actions or a secret is told beside that part of the form, marks the name `aria-invalid` and keeps what was typed; state test `workspace-automations-failure.unit.test.ts`); the editor offers only the triggers and actions the runtime runs (DEF-5, DEF-14). Not in this lane: moving the editor to the Final-Automation layout. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-K03 | Read the run log of a rule | K Automation authoring frontend | as J01 | Y | Y | Y | P | DONE | run history: status, version, steps incl. Not run, a note that it is not the audit log, error with retry; web `workspace-rules-runs`, `workspace-rules-runs-error` |
| UC-AUT-K04 | See why a rule cannot be enabled | K Automation authoring frontend | board Manager | Y | Y | Y | N | DONE | the rules list names every archived or deleted target of a refused enable (web `workspace-rules-broken`, en and vi); the board editor (Final-Automation island) keeps its own list |
| UC-AUT-K05 | A non-manager sees a denied state | K Automation authoring frontend | Member, Guest, Viewer | Y | P | Y | N | DONE | web `workspace-rules-forbidden`, `board-settings-surface.interaction.component.test.tsx` (denied card); Application `AutomationPermissionMarkerTests`; Integration member and guest denied |
| UC-AUT-K06 | Phone: read rules, switch them, read the run log | K Automation authoring frontend | board Manager | Y | Y | Y | N | DONE |  |
| UC-AUT-K07 | Workspace automation page | K Automation authoring frontend | Owner and Admin | Y | Y | Y | N | DONE | the workspace Automation page under workspace setup, for Owner and Admin |
| UC-AUT-K08 | Edit a schedule | K Automation authoring frontend | board Manager | N | P | Y | N | DONE | the board settings Automation section edits a daily or weekly schedule (time, zone, days, missed-run choice) and shows the next run before and after saving; a board-scoped schedule is accepted by the server (B05 decision) |
| UC-AUT-L01 | Watch a run progress live | L Realtime execution status | as J01 | Y | Y | N | N | DONE |  |
| UC-AUT-L02 | Recover after a realtime gap | L Realtime execution status | as J01 | Y | Y | N | N | DONE |  |
| UC-AUT-M01 | Creating a rule respects the plan limit | M Entitlement integration | as A01 | Y | Y | N | N | DONE | Line 1: Application `BillingCapacityActionsTests.Consume_WhenCapacityExhausted_ThrowsFeatureLimitExceeded_...` (Billing refuses the slot with `Billing_Usage_FeatureLimitExceeded`), `AutomationRuleCapacityTests`, `AutomationRuleSwitchVersionTests.StaleVersion_IsRefused_AndTheRuleAndItsSlotAreUntouched`, `CreateAutomationRuleDraftCapacityTests`. A Draft takes no slot, so the plan limit is met when a rule is turned on. Line 2: web `workspace-rules-plan-limit` (the refusal is told under that rule's switch with a link to the plans, the switch stays off; the limit is read by its stable code) and `workspace-rules-toggle`; state test `workspace-automations-failure.unit.test.ts`. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-M02 | Deleting a rule frees its slot | M Entitlement integration | as A05 | Y | N | N | N | DONE | Line 1: Application `AutomationRuleCapacityTests.RetriedDelete_ReleasesTheSlotOnce_UnderOneStableIdentity` (a retry finds the rule gone and releases nothing; the release identity names the rule, the step and the version, never the time), `DeleteEnabledRule_ReleasesItsSlot`, `DeleteDraft_ReleasesNothing`; `BillingCapacityActionsTests.Release_SameOperationTwice_ReturnsAlreadyReleased_NoSecondEffect` (the same identity twice raises capacity once). Line 2: the use case has no UI state of its own; `workspace-rules-delete` covers the confirm. Design: none for this use case. |
| UC-AUT-M03 | What happens to rules on a plan downgrade | M Entitlement integration | system on Billing facts | Y | Y | N | N | DONE | rules over the limit keep running and stay editable, only turning on another one is refused, and the workspace Automation page says so |
| UC-AUT-M04 | Only enabled rules count toward the limit | M Entitlement integration | as A01 | Y | Y | N | N | DONE | Line 1: Application `CreateAutomationRuleDraftCapacityTests`, `AutomationRuleCapacityTests` (enable consumes one slot, enabling an enabled rule consumes nothing more, disable and delete release a held slot, a Draft holds none, a new enable cycle is a new effect), `AutomationRuleSwitchVersionTests`. Decision: a rule the platform turns off keeps its slot until a person enables, disables or deletes it (`EnableOfAutoDisabledRule_KeepsItsSlotAndConsumesNothing`, `DisableAutoDisabledRule_ReleasesTheSlotItStillHolds`), so a pause the system made never costs the person their place. Line 2: web `workspace-rules-plan-limit` (the limit notice sits on the rule's switch). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-N01 | Operators see backlog and failure metrics | N Hardening/observability | operators | Y | Y | N | Y | DONE | operator console, Automation; the worker raises the alert on the queue |
| UC-AUT-N02 | Follow one fact to its execution by correlation id | N Hardening/observability | operators | Y | N | N | N | DONE | the source fact's correlation id reaches the staged dispatch intent, distinct from the message id: Integration `AutomationWorkEventRuntimeChainIntegrationTests` |
| UC-AUT-N03 | A stuck provider claim is recovered under control | N Hardening/observability | operators with a governed, audited procedure | Y | N | N | N | DONE | no automatic re-fire of a stale claim (Integration `AutomationN8nDurabilityIntegrationTests`) and the operator runbook "Stuck provider claim" |
| UC-AUT-N04 | No reusable secret in a rule | N Hardening/observability | as A01 | Y | Y | N | N | DONE | Line 1: Domain `AutomationSecretFieldGuardTests` and `AutomationActionValidatorTests` (run: a secret-like property name at any depth, or a `Bearer ` value, is refused with `Automation_Configuration_SecretFieldNotAllowed`; matching is by substring, so `tokenId` is refused too). Line 2: web `workspace-rules-field-error` (the refusal is told at the actions: a rule cannot hold a password, token or key) and state test `workspace-automations-failure.unit.test.ts` (the code maps to that message); the run history shows only the sentence of a failure's stable class, never stored text (`workspace-rules-runs`). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-N05 | Tenant isolation of rules and executions | N Hardening/observability | system | Y | N | N | N | DONE | Line 1: Integration `Rls/AutomationTenantIsolationTests` (4 tests, run on real Postgres in this lane: under the application login a workspace sees only its own rules and executions, cannot update or delete another's, and inserts into another workspace are refused with 42501), `CreateAutomationRulePipelineTests` (another workspace's owner cannot create, edit, delete, restore or list rules), Application `AutomationBoardScopeAuthorityTests`. Line 2: a rule or run of another workspace answers NotFound; the web says the run is gone (`workspace-rules-cancel-refused`). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. |
| UC-AUT-N06 | Pause all automation of a workspace | N Hardening/observability | Owner and Admin | Y | Y | N | N | DONE | Run: `WorkspaceAutomationSwitchTests` (Domain: first pause, pause twice is a no-op, resume and pause move the version), `WorkspaceAutomationPauseTests` (Application: a paused workspace starts nothing, keeps the fact as a Skipped execution with `automation.workspace-paused` once per fact, dispatches nothing, leaves the rule on; another workspace still runs; a resume lets the next fact run; a paused board occurrence reads no item and keeps one record; pause twice with the current version is a no-op with one audit row; a stale version is a 412; resuming a never-paused workspace creates nothing) and Integration `Rls/AutomationWorkspacePauseAppRoleTests` (application role on real Postgres: Owner and Admin pause and resume with the version they read, stale 412, two audit rows; a Member and the Owner of another workspace are refused; one workspace's pause is invisible to another) with `TenantPolicyFastPathRlsTests` and `MigrationUpgradeAndRecoveryTests` for the new table `automation.workspace_automation_switches` (migration `AddWorkspaceAutomationSwitch`, policies in `008` and `031` like `automation.scheduled_jobs`). The evaluator reads the switch once per fact before any other check, so a paused workspace changes no rule and a running execution finishes. The workspace Automation page shows the banner with Resume and a Pause button that asks first (`workspace-automations-page.interaction.component.test.tsx`), mock handlers and `automation-switch.unit.test.ts`. Not run in this lane: Storybook axe and the 1 px diff (existing stories pass no switch), real e2e. Not covered: a manual rerun of a failed step is not stopped by the switch. |

## Integrations index

| ID | Use case | Capability | Actors | BE | FE | Design | Real e2e | State | Gap |
|---|---|---|---|---|---|---|---|---|---|
| UC-INT-A01 | See what can be connected | A Connector catalog | workspace Owner and Admin (ManageIntegrations) | Y | Y | Y | Y | DONE | Run: the list is bounded by construction, so no paging contract is needed (the same call as DEF-3 for rules): one live connection per OAuth provider (`CompleteIntegrationAuthorizationCommandHandler` reuses it) and at most `MaxWebhooksPerWorkspace` (10) webhooks; `IntegrationConnectionLifecycleTests.cs` (limit, other workspace not counted). A provider without client id and secret shows "Not configured" and no Connect button: mock e2e `integrations.mock.e2e.spec.ts` (Google Calendar), real e2e `integrations.real.e2e.spec.ts`. A Member gets the permission-denied page: `integrations.interaction.component.test.tsx` (member surface) and `integrations-view.unit.test.ts`. Design: the `Workspace/Integrations` stories (list default, empty, loading, error, member) are in the UI evidence manifest with committed 1 px snapshots and axe in `test:ui:a11y` and `test:ui:visual` on CI; this pass leaves their drawn DOM unchanged (the new delivery-log states render only for a live log), so the snapshots stand. Not run in this lane: Storybook axe and the 1 px diff. |
| UC-INT-A02 | Show planned providers as "coming soon" | A Connector catalog | Owner and Admin | Y | Y | P | N | DONE | Run: `IntegrationCatalogComingSoonTests` (Application: the list carries Microsoft OneDrive and SharePoint, Microsoft Teams and Power BI with `comingSoon` true and never configured, next to the three connectable providers unchanged; starting an authorization for each is refused with `integrations.provider.coming-soon`, the OAuth client and the state protector are never called; none is in the connectable catalog, so no connection, token or callback can exist for them). The catalog entry is `IntegrationCatalogEntryDto.ComingSoon`; the planned providers have no adapter and are not in `IntegrationCatalog.All`. Web: the card shows "Coming soon" in place of the Connect button in both list layouts (`integrations.interaction.component.test.tsx`), `integrations-view.unit.test.ts`, mock handler and `integrations-coming-soon.unit.test.ts`. Not built: the plan-gated variant of a card, because it needs a Billing capability fact for a provider that has an adapter and none has (UC-BIL, BIL-002); it follows when the first of these providers is built. Not run in this lane: Storybook axe and the 1 px diff (the existing stories carry no coming-soon card), real e2e. |
| UC-INT-A03 | Marketplace and plugins (enterprise baseline) | A Connector catalog | Owner and Admin install | Y | Y | Y | N | DONE | the Integrations page is the in-app catalog of the built-in providers; an unlisted provider cannot be installed; no third-party code runs |
| UC-INT-B01 | Connect an outgoing webhook | B Connection lifecycle | Owner and Admin (ManageIntegrations on the workspace) | Y | Y | Y | Y | DONE | Run: IntegrationConnectionLifecycleTests.cs (Application suite: address refusal, limit, retry refused as already-connected, secret only in the connect answer, other workspace not counted) and IntegrationConnectionCrossTenantTests.cs (application role: another workspace's Owner is refused and nothing is created). No Idempotency-Key on purpose, see the No-op line. |
| UC-INT-B02 | Pause a connection | B Connection lifecycle | Owner and Admin | Y | Y | Y | Y | DONE | Run: IntegrationConnectionLifecycleTests.cs (pause, repeat is a no-op that bumps no version, expired refused, disconnected not found, other workspace not found) and IntegrationConnectionCrossTenantTests.cs (application role, 3 tests). No expected version or key on purpose: the command names the target state, so a repeat or a late repeat converges. |
| UC-INT-B03 | Resume a connection | B Connection lifecycle | Owner and Admin | Y | Y | Y | Y | DONE | Run: as B02 (resume, repeat is a no-op, disconnected not found, other workspace refused). Same decision on version and key as B02. |
| UC-INT-B04 | Disconnect a connection | B Connection lifecycle | Owner and Admin | Y | Y | Y | Y | DONE | Built and run: `IntegrationProviderGrantRevoker` (Google `oauth2.googleapis.com/revoke` with the refresh token, Slack `auth.revoke` with the access token as bearer) is called by `IntegrationConnectionRevokedConsumer` before the stored secret is destroyed. Best effort and idempotent: a token the provider says is already gone (Google 400 `invalid_token`; Slack `invalid_auth`, `token_revoked`, `token_expired`, `account_inactive`) is a success; 429, 5xx and network failures are redelivered 3 times (2 s, 10 s, 30 s), then the failure is recorded as audit action `IntegrationProviderRevokeFailed` and the secret is destroyed anyway, so a provider outage never blocks the disconnect; a terminal refusal is recorded the same way without redelivery. A success is recorded as `IntegrationProviderGrantRevoked`. A second disconnect raises no second fact and a redelivered fact finds the secret destroyed, so the provider is called once. Only the provider and the status code reach the log; a token never does. Tests (fake HTTP handler, no live call): `IntegrationProviderGrantRevokerTests` (19) and `IntegrationConnectionRevokedConsumerTests` (Infrastructure suite), the real consumer in `IntegrationCredentialStorageIntegrationTests` and `CalendarConnectionFlowIntegrationTests`. Proved earlier: disconnect is idempotent (204 on repeat), another workspace is refused (IntegrationConnectionCrossTenantTests.cs). Not here: impact counts in the dialog (UC-INT-B05); a live call needs the owner's Google and Slack OAuth apps. |
| UC-INT-B05 | See the impact before disconnecting | B Connection lifecycle | Owner and Admin | Y | Y | Y | N | DONE | Run: the disconnect dialog reads `GET .../disconnect-impact` and states the rules that stop, the boards affected, the queued runs that stop, the held deliveries and the links that stay; loading and failed states draw and confirm stays available. Rules count only by a `connectionId` in an action's configuration, and no rule writer sets that yet (gap under UC-AUT-D09). Evidence: `ConnectionActivityUsageAndImpactTests`, `integrations.interaction.component.test.tsx`, `IntegrationConnectionReadsNonMemberTests`. |
| UC-INT-B06 | Connect again after a disconnect | B Connection lifecycle | Owner and Admin | Y | Y | P | N | DONE | Run: `CompleteIntegrationAuthorizationCommandHandlerTests.cs` (Application suite, 18 tests): a Revoked connection is never revived, connecting again creates a new connection with its own id and the Revoked one stays Revoked; with the same provider account it just connects; with a different account (compared with the last disconnected connection of the same provider in this workspace, never another workspace's) nothing is stored and the failure carries both account names; after the member confirmed, the new connection is created. The callback redirects with `error=account-changed&provider=&previous=&next=` (`IntegrationOAuthCallbackRedirectTests.cs`, API suite); the page opens the confirm dialog ("Connect with a different account?": last time, this time, a new connection, the old one not restored) and Confirm starts the authorization again with `acceptAccountChange=true` in the signed state (`integrations-view.unit.test.ts`, `FUI[workspace.integrations:account-change]` in `integrations.interaction.component.test.tsx`: both names shown, Cancel starts nothing, Confirm once, disabled while pending). The account is named by the provider at the token exchange: Google by the `sub` and `email` of the id_token (scopes `openid` and `email` added), Slack by the team id and name (`IntegrationOAuthClientTests.cs`); a connection stores its name (`provider_account_name`, migration `AddIntegrationProviderAccountName`) and shows it as the "Provider account" row. Decisions: an account the provider did not name on either side cannot be compared and is accepted as before; the confirmation is stateless (the one-time code is dropped at the refusal and the member passes the provider again after confirming), so no token is parked anywhere; the dialog has no icon. Design: the `AccountChangeDialog` story is in the UI evidence manifest (light and dark) after the Int-Var-Disconnect-Reconnect board; not run in this lane: the 1 px visual snapshot (scheduled suite) and a box-tree spec (the board is not in `docs/design/mockups/2026-10/src` for `render.py`). |
| UC-INT-B07 | Read one connection in detail | B Connection lifecycle | Owner and Admin | Y | Y | Y | N | DONE | Run: the detail screen now reads `GET .../integrations/{connectionId}` (`api.get`, `integrations.tsx`): the overview shows last success, last error (the callout) and the granted scopes ("Granted permissions" row, only when the provider reported any), and a webhook's recent activity is its delivery log (F05). Backend: `GetIntegrationConnectionTests.cs` (Application suite) and `Rls/IntegrationConnectionDetailNonMemberTests.cs`, `Rls/IntegrationConnectionCrossTenantTests.cs` (PostgreSQL, application role: a stranger and a made-up id both get NotFound). Web: `integrations-view.unit.test.ts` (scopes row present or absent); the mock backend serves the scopes. Decision: "what uses it" is empty on purpose: nothing in the product references an Integrations connection (an Automation webhook step goes through n8n, and an outgoing webhook receives the workspace's events as a whole), so the screen shows the events and scope the connection covers instead of a use list. |
| UC-INT-C01 | Start provider authorization | C Provider authorization/OAuth | Owner and Admin (ManageIntegrations) | Y | Y | Y | P | DONE | Run: Google's authorize address carries a PKCE S256 `code_challenge` and the code exchange proves it with the matching `code_verifier` (`IntegrationOAuthClientTests.cs`, Infrastructure suite, fake HTTP handler: the challenge matches the verifier, a code from another flow's state does not, Slack sends none, a refusing token endpoint gives no tokens). Stateless: the verifier is derived with HKDF-SHA256 from the provider client secret, salted with the protected `state`, so nothing new is stored and nobody holding only the redirect can compute it. Decision (DEF-9 closed): Slack is left without PKCE on purpose. Its PKCE is an app setting that makes the app a public client with no client secret, which is weaker than the secret this flow sends today and would need the owner's Slack app switched over; the state stays the CSRF guard there. Handler suites (`CompleteIntegrationAuthorizationCommandHandlerTests.cs`, 10 tests) still pass with the state handed to the exchange. A Member gets NotFound and an unconfigured provider is refused (pipeline, unchanged). Live provider checks need the owner's OAuth apps, so the proof is against fakes. |
| UC-INT-C02 | Complete authorization on the callback | C Provider authorization/OAuth | the signed-in member returning from the provider | Y | Y | Y | N | DONE | Run: `CompleteIntegrationAuthorizationCommandHandlerTests.cs` (10 unit tests: unreadable, expired, other-member, other-workspace and other-provider states; refused exchange; provider not configured; success stores an opaque reference and no token is in the response; reauthorization of an expired connection) and `IntegrationOAuthCallbackRedirectTests.cs` (5 API redirect tests). Web: the page reads `connected` and names the provider that connected (it no longer falls back to Slack when the list has not loaded; `authErrorMessage` and `providerNameOf` in `integrations-view.unit.test.ts`). Live provider checks need the owner's OAuth apps, so the proof is against fakes. |
| UC-INT-C03 | A refused or failed authorization is explained | C Provider authorization/OAuth | as C02 | Y | Y | P | N | DONE | Run: `IntegrationOAuthCallbackRedirectTests.cs` (API: `error=refused` for a provider error and for a missing code, and `error=failed`; neither creates a connection). Web: the toast now tells the two apart (`authErrorMessage`: refused consent says it was refused and nothing was connected; any other failure says the provider did not complete it) and both tell the member to choose the provider again, which the list in front of them offers (`integrations-view.unit.test.ts`). Decision: the retry is the list's own Connect button, not a toast action, because the redirect carries no provider key to retry with. |
| UC-INT-C04 | Reauthorize an expired connection | C Provider authorization/OAuth | Owner and Admin | Y | Y | P | N | DONE | Run: an Expired or Error connection is reauthorized in place when the provider account is the same: the same id returns to Active with a new secret version, configuration and history stay (`CompleteIntegrationAuthorizationCommandHandlerTests.cs`: `ExpiredConnection_IsReauthorizedInPlace_WithANewSecretVersion`, `ReauthorizingWithTheSameAccount_NeverAsks_AndKeepsTheConnection`; the account match is case-insensitive); a different account asks first and stores nothing (`ReauthorizingWithAnotherAccount_AsksFirst_AndStoresNothing`), and after the confirmation the old connection ends like a disconnect (grant revoked, secret destroyed, calendar bindings deactivated) and a new one is created (`ConfirmedAccountChange_EndsTheOldConnection_AndCreatesANewOne`). Web: the detail of an expired or withdrawn grant shows "Needs re-authorization" (the status stays an error value only for a grant problem, the health says `reauthorization-required`), the callout offers Re-authorize and now names the account to use ("Use the provider account that was connected (...). If you use another account, Notrelix asks before switching."), and the confirm dialog of B06 handles another account (`integrations-view.unit.test.ts`, `integrations.interaction.component.test.tsx`). Decisions: the `reauthorization-required` value is the sync health (I02, owner decision 45 as built), not a ninth status; the connector owner is not notified (UC-INT-I04 is a separate baseline use case) and held operations are not listed or resumed (nothing is held, owner decision 2026-12-13, UC-INT-I03: a skipped step is not resumed, reauthorization restores the secret and later work runs). Design: the existing `NeedsReauthorization` story and the new `AccountChangeDialog` story are in the UI evidence manifest; not run in this lane: the 1 px snapshots and a box-tree spec. |
| UC-INT-C05 | Ask for more provider permission | C Provider authorization/OAuth | Owner and Admin | Y | Y | Y | N | DONE | each feature names the scope it needs, a missing one is refused before the provider is called, and the connection page asks for it; no real provider in the stack, as for UC-INT-C04 |
| UC-INT-D01 | Change the address of an outgoing webhook | D Connection configuration | Owner and Admin | Y | Y | N | N | DONE | Run: `ChangeConnectionAddressTests.cs` (Application, 12 cases: Active and Paused move the address, the signing secret and its version stay, the same address is a no-op with no version bump and no audit row, the new address goes through `IWebhookTargetPolicy` as connecting does and a refused one changes nothing, an address another live webhook has is a Conflict, an Error or non-webhook connection is refused, a revoked, made-up or other-workspace id is NotFound, the audit row carries neither the address nor the secret) and Integration `Rls/IntegrationWebhookAddressAppRoleTests` (application role on real Postgres: the Owner moves the address and the activity reads `IntegrationAddressChanged`; a stale version is 412, a link-local address is 400 and a taken address is 409, each changing nothing; the Owner of another workspace is refused by either route). Later deliveries go to the new address because the dispatch consumer reads `TargetUrl` from the connection at send time. Web: the Receiving address row grows in place into an input with Save and Cancel (`integrations.interaction.component.test.tsx`), mock handler and `integrations-webhook-address.unit.test.ts`. No migration. Not run in this lane: Storybook axe and the 1 px diff (the existing stories draw no Change button), real e2e. |
| UC-INT-D02 | Typed, versioned provider configuration | D Connection configuration | system | Y | N | N | N | DONE | Run: each provider writes its own discriminator and the current schema version (`webhook`, `google-calendar`, `slack`, version 1; columns `configuration_kind` and `configuration_version`, migration `AddIntegrationConfigurationSchema` backfills every existing connection and stops if row-level security would hide rows from the migration role). The configuration is the typed columns (the webhook address, the granted scopes), never schema-less JSON, and a secret is only a reference (E03). A stored discriminator or version this build does not know, another provider's discriminator, a webhook without its address or an OAuth provider with one is not usable (`IntegrationConfigurationSchemaTests.cs`, Domain suite, 13 cases); the delivery consumer then sends nothing, test delivery included, and the log says `ConfigurationUnsupported` (`IntegrationWebhookDispatchRequestedConsumerTests.cs`, Infrastructure suite: unknown version, version 0, unknown or missing discriminator, another provider's discriminator; a known configuration is delivered). Decision: the log row is the visible effect; the connection status is not set to Error because Error is only for grant problems, and the page has no screen for this (UI none). |
| UC-INT-E01 | A signing secret is generated and shown once | E Credential reference/storage contract | Owner and Admin | Y | Y | Y | Y | DONE | Run: IntegrationSecretKeyRingTests.cs (Infrastructure suite: a secret sealed before a restart opens after it on a persisted ring, is lost on an ephemeral ring, blob is not the plaintext, production without a persisted or without an absolute key path is refused at startup), IntegrationCredentialStorageIntegrationTests.cs (no stored row carries the secret or token), IntegrationConnectionLifecycleTests.cs (the list and stored rows never carry the secret), IntegrationCredentialArchitectureTests.cs (no secret in a log line, exception or application error). |
| UC-INT-E02 | Regenerate a webhook secret | E Credential reference/storage contract | Owner and Admin | Y | Y | Y | N | DONE | Built and run: the connection DTO now carries `version` (OpenAPI, TS codegen, desktop Rust client and mock regenerated); the webhook detail shows the Configuration box with a masked secret and a Regenerate button that opens a confirm dialog (`IntegrationRegenerateDialog`), calls `POST .../secret` with the version it read, and shows the new secret once in the existing secret dialog with copy. A stale version (412, shown as a conflict) reloads the connection and says it changed; any other failure leaves the secret as it was. Tests: `RegenerateWebhookSecretTests.cs` (9, Application suite), the FUI regenerate-dialog test and `integrations-secret.unit.test.ts` (mock 412 on a repeat with the used version). Proved earlier: another workspace's Owner is refused (IntegrationConnectionCrossTenantTests.cs). Not here: the replaced secret blob is not physically revoked (only the current reference moves); step-up for regeneration stays an owner question. |
| UC-INT-E03 | Tokens are stored behind an opaque reference | E Credential reference/storage contract | system | Y | N | N | N | DONE | Run: IntegrationCredentialStorageIntegrationTests.cs (PostgreSQL and the production DataProtection secret store: the token set is sealed in the blob, no connection, version or blob row carries a token, the version row is the only pointer, a read returns it, an unknown or malformed reference reads null, a rolled-back store leaves no readable blob), CompleteIntegrationAuthorizationCommandHandlerTests.cs, CalendarConnectionFlowIntegrationTests.cs (rollback commits no row). The connection never persists its in-memory secret pointer; the version row is the authority. |
| UC-INT-E04 | Refresh tokens before they expire | E Credential reference/storage contract | system | Y | N | N | N | DONE | Run: `IntegrationTokenRefreshIntegrationTests.cs` (real PostgreSQL under the worker login, the production secret store, a fake provider over an HTTP handler): a token due within ten minutes is renewed into version 2 with the lifetime the provider stated, and the previous blob is retired; a refused refresh token ends the grant as Expired with a system audit row (`IntegrationGrantEnded`) that carries no token; a transient failure changes nothing but the next attempt; two concurrent workers call the provider once and store one version; each tenant's connection is renewed in its own scope, while a disconnected connection and one whose token lasts beyond the window are untouched. Unit: `IntegrationOAuthRefreshTests.cs` (Google and Slack refresh outcomes; no token in a log line or a detail), `IntegrationConnectionTokenRefreshTests.cs` (the claim and the expiry), `IntegrationTokenExpiryTests.cs`, and `CompleteIntegrationAuthorizationCommandHandlerTests` (the lifetime at authorization becomes the expiry). Slack refresh is implemented too; a Slack token without rotation states no lifetime, so no Slack expiry is scheduled. Not run in this lane: a live provider call (needs the owner's Google and Slack OAuth apps). No UI: an Expired grant already reads "Needs re-authorization" (UC-INT-C04). |
| UC-INT-E05 | Retire the secret after a disconnect | E Credential reference/storage contract | system | Y | N | N | N | DONE | Run: IntegrationCredentialStorageIntegrationTests.cs (the real consumer on the real store: after a disconnect the blob is Revoked and unreadable, a second delivery of the fact converges), IntegrationConnectionRevokedConsumerTests.cs (each cleanup outcome is classified for broker retry and dead letter), CalendarConnectionFlowIntegrationTests.cs (RevokedConnection_OutboxEvent_ConsumerRevokesAllSecretReferences). Disconnecting twice raises the fact once. |
| UC-INT-F01 | Deliver a signed webhook for a work fact | F Outbound provider operation | system on Work and Collaboration facts | Y | N | N | N | DONE | Run: OutboundWebhookSenderTests.cs (Infrastructure suite, 21 tests: headers, the HMAC over timestamp.body recomputed independently, secret never sent in the clear, receiver body and headers never reach the result, each status classified, blocked address refused at once), WebhookFanOutRuntimeChainIntegrationTests.cs (an item fact is delivered once per active connection and skips paused ones). |
| UC-INT-F02 | Send a test delivery | F Outbound provider operation | Owner and Admin | Y | Y | Y | Y | DONE | Run: the test delivery reaches the receiver signed (`OutboundWebhookSenderTests.cs`, 21 tests), another workspace's Owner is refused (`IntegrationConnectionCrossTenantTests.cs`, PostgreSQL), and the consumer sends a test to a Paused connection and records the answer (`IntegrationWebhookDispatchRequestedConsumerTests.cs`, Infrastructure suite). Web: after Test the page polls the delivery log for that delivery id and says how it ended ("The receiver answered 200" or "Test failed: ..."), and the row stays in the log; mock e2e `integrations.mock.e2e.spec.ts` (toast and row), real e2e `integrations.real.e2e.spec.ts` (signed arrival). Decision: a test delivery is allowed on a Paused connection (the Test button stays enabled while paused): it checks the address and the secret without releasing the events held while paused. The earlier catalog line "a Paused connection is refused" described no shipped behavior. |
| UC-INT-F03 | Send a Slack message (outbound operation) | F Outbound provider operation | system on behalf of an Automation rule whose creator may use the connection | Y | P | N | N | DONE | Run: the backend operation is unchanged and now has a way in: the Slack rule the workspace Automation page writes reaches it. A run whose Slack step was skipped because the connection is paused, expired, revoked or gone shows Skipped with the server's own sentence (for example, the connection has expired, reconnect Slack), not the conditions text. By owner decision 2026-12-13 a skipped step is not held and resumed after reconnecting; the run is Skipped and a later fact runs the rule again. Nothing is open. |
| UC-INT-F04 | Dispatch an n8n webhook for Automation | F Outbound provider operation | system on behalf of an Automation Webhook step | Y | N | N | N | DONE | Run: `N8nClientTests.cs` (Infrastructure suite, 33 tests, fake HTTP handler): every call carries `X-Notrelix-Operation`, the execution id of the payload, so a retry shows n8n the same identity (`ARetry_ShowsN8nTheSameOperationIdentity_AndEveryCallIsSigned`: a 503 then a 200 for one payload, both with the same id), and is signed like an outgoing webhook, HMAC-SHA256 over `timestamp.body` with `N8n:WebhookSecret` (`X-Notrelix-Timestamp`, `X-Notrelix-Signature`, recomputed independently in the test; the secret itself is never sent; with no secret configured no signature is sent). The result is classified (accepted, 408/429/5xx and a timeout or reset are an unknown outcome and never auto re-fired, 4xx is terminal, a refused connection is retryable, the response body never reaches the result, an unsafe path fails closed with no HTTP call) and the adapter makes exactly one attempt: Automation owns the retry budget (`N8nDispatchUseCaseTests.cs`, `AutomationN8nDurabilityIntegrationTests.cs`). Decision: the identity travels as a header read from the payload's `executionId`, so the port keeps its signature; n8n is expected to drop a repeat of an id it has handled. A real n8n round trip is not required by the DoD and was not run. |
| UC-INT-F05 | Read the delivery log of a webhook | F Outbound provider operation | Owner and Admin | Y | Y | Y | N | DONE | Run: the detail of an outgoing webhook now has a Deliveries section fed by `GET .../deliveries` (newest first; queued and retrying rows under Waiting, sent, failed and skipped under Sent, each with its status code or failure class, the attempt number and the skip reason; loading, error with retry, empty, and Show older deliveries for the cursor): `integrations-view.unit.test.ts`, `integrations.interaction.component.test.tsx` (live log states), mock e2e. Backend on PostgreSQL: the cursor read in two pages, newest first, no overlap, and only the ten safe fields (no payload, header or secret) in `IntegrationConnectionCrossTenantTests.TheDeliveryLog_IsReadNewestFirst_InCursorPages_WithNoPayloadOrSecret`; the log row is written once per delivery through the real consumer chain in `WebhookFanOutRuntimeChainIntegrationTests.cs`; domain and handler tests as before (`OutboundDeliveryLogEntryTests.cs`, `ConnectionDeliveryLogTests.cs`); another workspace's Owner is refused on the log. |
| UC-INT-F06 | Retry a failed delivery with backoff | F Outbound provider operation | system | Y | N | N | N | DONE | Run: WebhookRedeliveryPolicyTests.cs (8 attempts, 7 redeliveries, intervals 1, 2, 5, 10, 20, 30, 30 s; transient only), OutboundWebhookSenderTests.cs (transient versus permanent classification, Retry-After carried), WebhookFanOutRuntimeChainIntegrationTests.cs. Decision recorded: 8 attempts in total with waits of at most 30 s, because each wait holds a consumer slot shared by all tenants; a longer backoff is the transport decision tracked under UC-INT-L01. |
| UC-INT-F07 | Reconcile an unknown provider outcome | F Outbound provider operation | system | Y | Y | N | N | DONE | a worker pass settles an interrupted provider run from the record of its send, or as unknown; it sends nothing |
| UC-INT-G01 | Accept only bounded, verified calendar webhooks | G Inbound webhook verification | the provider (anonymous route, signature-authenticated, rate limited per IP) | Y | N | N | N | DONE | Run: CalendarWebhookVerifierTests.cs (Infrastructure suite, 26 tests: missing header, wrong signature, signature of another body or timestamp, stale and future timestamp, unusable epoch, unconfigured provider, no refusal echoes a secret, rejected callback logged without body or signature), CalendarWebhookHttpContractTests.cs (401, 415, 413, 400), WebhookIntakeRateLimitTests.cs (429 on the 31st), CalendarWebhookIntakeIntegrationTests.cs. Signature compared with CryptographicOperations.FixedTimeEquals, guarded by IntegrationCredentialArchitectureTests.cs. |
| UC-INT-G02 | Reject replayed and duplicate deliveries | G Inbound webhook verification | system | Y | N | N | N | DONE | Run: CalendarWebhookIntakeIntegrationTests.cs (duplicate delivery gives one Captured receipt and one intent, concurrent duplicate claims give one, stale timestamp refused), CalendarWebhookProcessingRuntimeTests.cs (duplicate converges to one receipt and one consumer decision), CalendarWebhookVerifierTests.cs (replay window both ways). |
| UC-INT-G03 | The tenant comes from the binding, never the payload | G Inbound webhook verification | system | Y | N | N | N | DONE | Run: CalendarWebhookIntakeIntegrationTests.cs (payload account, workspace and connection ignored; the application role resolves only the exact route-bound path under FORCE RLS; unknown, inactive, deleted and provider-mismatched bindings adopt no tenant), CalendarWebhookDataSessionIntegrationTests.cs. |
| UC-INT-G04 | Malformed or conflicting payloads fail closed | G Inbound webhook verification | system | Y | N | N | N | DONE | Run: CalendarWebhookProcessingUseCaseTests.cs (Application suite, 12 tests: an unsupported kind is marked and skipped, malformed or conflicting payloads are terminal, never a throw), CalendarWebhookProcessingRuntimeTests.cs (an unsupported kind creates no event or link; malformed and conflicting payloads fail terminally). Decision: the only supported kind is work-management.board-item; any other verified kind ends the receipt as Failed with code UnsupportedEventKind, once, not retried. |
| UC-INT-H01 | Bind a calendar to a connection | H Inbound event mapping | Owner and Admin (ManageIntegrations) | P | N | Y | N | DONE | built; see the State line |
| UC-INT-H02 | Remove a calendar binding | H Inbound event mapping | Owner and Admin (ManageIntegrations on the calendar integration) | Y | N | N | N | DONE | built; see the State line |
| UC-INT-H03 | Turn a verified calendar change into an internal fact | H Inbound event mapping | system | P | N | N | N | DONE | built; see the State line |
| UC-INT-H04 | Sync a calendar now | H Inbound event mapping | Owner and Admin (ManageIntegrations | N | N | N | N | DONE | built; see the State line |
| UC-INT-H05 | Backfill and cursor | H Inbound event mapping | system | P | N | N | N | DONE | built; see the State line |
| UC-INT-H06 | Detect and resolve a sync conflict | H Inbound event mapping | Owner and Admin see conflicts | P | N | N | N | DONE | built; see the State line |
| UC-INT-H07 | Keep both identities of a mapped event | H Inbound event mapping | system | Y | Y | P | N | DONE | built; see the State line |
| UC-INT-H08 | Provider content is untrusted | H Inbound event mapping | system | Y | N | N | N | DONE | `ProviderText.Plain` (plain text, no markup, bounded) on the provider account name and the calendar event title; `ProviderTextTests` |
| UC-INT-I01 | See status, last success and last error | I Connection health | Owner and Admin | Y | Y | Y | Y | DONE | Run: the card and the detail read the connection status and the sync health apart, so an expired or withdrawn grant reads "Needs re-authorization" (and the callout offers re-authorization) instead of collapsing into a plain "Error", while a failed delivery leaves the card Active with failed sync health and its last error and time (`integrations-view.unit.test.ts`: expired grant, failed delivery, older answers without a health field; the status is Error only for a grant problem, lead decision 2026-12-06). The error text is the delivery's description only, never the receiver's body or a header (`OutboundWebhookSenderTests.cs`: `TheReceiversBodyAndHeaders_NeverReachTheResult`). Real e2e `integrations.real.e2e.spec.ts` unchanged. Revoked connections are not listed, so "Revoked" never reaches a card. |
| UC-INT-I02 | Sync health is separate from connection status | I Connection health | Owner and Admin | Y | Y | N | N | DONE | Built and run: sync health is its own field with the closed set of seven values, apart from the status, and shows as a chip on the card and the detail. A failed delivery leaves the status Active (a Paused one stays Paused) and the health Failed with the last error and its time; a later success returns the health to idle; an expired grant still gives status error with health reauthorization-required, also after a failed delivery (`IntegrationSyncHealthTests.cs`, Application suite; `WebhookConnectionStateTests.cs`, Domain suite; `integrations-view.unit.test.ts`: the card keeps Active with failed sync and the last-delivery callout shows without a re-authorize button). A Failed-health connection still receives deliveries (the dispatch skip rules and the execution principal read Paused, Revoked, missing and connector-left, never health), and a webhook whose receiver is failing can now regenerate its signing secret (only a grant error refuses it). Decision: lead decision 2026-12-06, Part 4. |
| UC-INT-I03 | Skip work with its reason while reauthorization is needed | I Connection health | Owner and Admin | Y | P | N | N | DONE | By owner decision 2026-12-13 nothing is held: a Slack step on a paused or expired connection is skipped with its reason and never runs with the dead secret; shown in the run history. Proved by the F03 tests. |
| UC-INT-I04 | Tell admins when a connection breaks (enterprise baseline) | I Connection health | Owner, Admin and the connector owner receive | Y | Y | N | N | DONE | `IntegrationConnectionExpiredNoticeConsumer` tells the admins and the connector once per outage; the Inbox row opens the connection; `IntegrationConnectionExpiredNoticeConsumerTests`, `IntegrationConnectionNoticeFactsTests`, `inbox-view.unit.test.ts` |
| UC-INT-J01 | Provider results map to one taxonomy | J Provider failure normalization | system | Y | N | N | N | DONE | Run: one closed set for every adapter, `ProviderOutcome` (Success, Retryable, Terminal, RateLimited, AuthorizationFailed, UnknownOutcome) with `ProviderOutcomes.FromHttpStatus` (404 Terminal, 503 Retryable, 408 Retryable, 429 and 425 RateLimited, 401 and 403 AuthorizationFailed, other 4xx Terminal) in `ProviderOutcome.cs`. The outgoing webhook sender decides its retry from it and exposes it on every result (`WebhookSendResult.Provider`), the n8n result maps onto it (`FromN8n`), and the OAuth token endpoint and the grant revoker classify with it; `ProviderOutcomeTests.cs` (Infrastructure suite, 24 tests), `OutboundWebhookSenderTests.cs`, `N8nClientTests.cs`, `IntegrationProviderGrantRevokerTests.cs` unchanged and green. No raw provider text leaves Integrations (the result description names the status only). Decision: the Google Calendar adapter is inbound webhook verification only (UC-INT-G, DONE); there is no outbound calendar adapter to map yet, and the sync adapters of H04 to H06 will use this type. |
| UC-INT-K01 | The Integrations page | K Integration management frontend | Owner and Admin | Y | Y | Y | Y | DONE | Run: the page lists and manages connections for an Admin and shows the permission-denied page to a Member (`integrations.interaction.component.test.tsx`: member surface without catalog or open buttons; `integrations.mock.e2e.spec.ts`; real e2e `integrations.real.e2e.spec.ts`). Loading, empty, error with retry and forbidden are drawn for the list and the detail, and the delivery log has its own loading, error, empty and more states. The provider redirect shows a success toast naming the provider or an error toast that says refused or failed (`integrations-view.unit.test.ts`). Design: the `Workspace/Integrations` stories are in the UI evidence manifest with 1 px snapshots and axe on CI, left unchanged by this pass. Not run in this lane: Storybook axe and the 1 px diff, real e2e. |
| UC-INT-K02 | Confirm a disconnect | K Integration management frontend | Owner and Admin | Y | Y | Y | Y | DONE | Run: the dialog states what stops and what stays, cancel changes nothing, confirm disconnects once and is disabled while pending (`integrations.interaction.component.test.tsx`, `FUI[workspace.integrations:disconnect]`); the card disappears after the delete (real e2e `integrations.real.e2e.spec.ts`: Disconnect after the confirmation); the grant is revoked at the provider and the secret destroyed (UC-INT-B04, DONE). Impact counts belong to UC-INT-B05, a separate use case. |
| UC-INT-K03 | Connection detail page | K Integration management frontend | Owner and Admin | Y | Y | Y | N | DONE | Run: the connection detail is tabbed at every width as the boards `Int-Detail`, `Int-Detail-T` and `Int-Detail-M` draw it: Status (health, held-for-reauthorization callout, pending actions, overview, configuration and secret, deliveries), Activity, Permissions granted (granted, cannot do, who can re-authorize) and Used by (used in, runs as), one panel at a time under a sideways-scrolling tab strip that does not move or wrap, with a panel height floor so a short tab does not pull the page up. Activity, Used by and the runs-as box read live with loading, empty, failed and refused states. Open elsewhere: no rule editor writes a rule's `connectionId`, so used-by and runs-as stay empty in a live workspace (now tracked under UC-AUT-D09); the Retries, Paused, Unknown, Empty log and Error variants of the board are not drawn as stories. Evidence: `integrations.interaction.component.test.tsx` (tab order, one panel at a time, empty Permissions tab, live panels per tab). |
| UC-INT-K04 | Live connection and sync progress | K Integration management frontend | Owner and Admin | Y | Y | N | Y | DONE | a change of a connection or a calendar sync reaches the open page of every Owner and Admin; a gap makes the page read again |
| UC-INT-L01 | Back off on a provider rate limit | L Rate/retry/provider limits | system | Y | Y | N | N | DONE | Run: a 429 or 503 with Retry-After parks the delivery until the receiver's wait ends (capped at one hour, `WebhookRetryAfter.cs`); the delivery's next attempt time is stored on its log row and the connection health reads rate-limited until the wait is due (`IntegrationWebhookDispatchRequestedConsumer.cs`, `OutboundDeliveryLogEntry.cs` RecordRetryAfter, `IntegrationSyncHealth.cs`); the due sweep (`IntegrationWebhookRetryDue.cs`) sends the same message again once, claimed by one conditional update so two passes never send twice. Waits count toward the eight attempts, a paused or disconnected connection is still skipped at the later send, no in-process wait holds a consumer slot, and no other workspace is delayed. Tests: `WebhookRedeliveryPolicyTests.cs`, `OutboundDeliveryLogEntryTests.cs`, `IntegrationWebhookDispatchRequestedConsumerTests.cs`, `IntegrationSyncHealthTests.cs`, `IntegrationWebhookRetryIntegrationTests.cs` (PostgreSQL, worker login with row-level security); the UI's rate-limited health chip and waiting rows were already in `integrations-view.ts`. |
| UC-INT-L02 | Queued work after a disconnect never runs | L Rate/retry/provider limits | system | Y | N | N | N | DONE | Run: the consumer rechecks the connection at send and skips a Paused, disconnected, missing or suspended-Account connection, or one whose connector has left, with no request and the reason in the log (`IntegrationWebhookDispatchRequestedConsumerTests.cs`, Infrastructure suite, 7 tests, the handler counting requests: zero for each skip); a test delivery still reaches a Paused connection. On PostgreSQL through the real broker chain: a queued delivery for a Paused connection is Skipped with `ConnectionPaused`, zero attempts and no failure on the connection (`WebhookFanOutRuntimeChainIntegrationTests.AQueuedDeliveryForAPausedConnectionIsSkippedAndRecordedAndNeverSent`), and paused connections get no delivery row from the fan-out. Domain: `OutboundDeliveryLogEntryTests.cs`. |
| UC-INT-M01 | Plan limits on connections and premium providers | M Entitlement integration | Owner and Admin | Y | Y | P | N | DONE | The plan's connection limit refuses a new connection with the plan-limit code; a reauthorization keeps its slot. A full plan is said on the cards before the click; no provider is premium, so the gate is the connection count
| UC-INT-N01 | Outgoing webhooks cannot reach internal networks | N Hardening/security | system | Y | N | N | Y | DONE | Run: the connect-time shape check (`WebhookDeliveryRulesTests.cs`) and the send-time check against a hostile resolver: `OutboundWebhookSender.ResolveAllowedAsync` is the connect step's resolution, now injectable, and `OutboundWebhookConnectPolicyTests.cs` (Infrastructure suite, 16 cases) refuses a name that resolves to cloud metadata, loopback, private, carrier-grade NAT, unique-local, link-local, an IPv4-mapped metadata address or the unspecified address in production, refuses an answer that mixes a public and an internal address, an empty answer, and a literal metadata address without asking the resolver, and the Development override never allows metadata. A refused address is not retried (`OutboundWebhookSenderTests.cs`) and shows as a field error at connect (real e2e `integrations.real.e2e.spec.ts`). |
| UC-INT-N02 | Connect, pause and disconnect are audited | N Hardening/security | Owner and Admin read the audit log | Y | Y | P | N | DONE | Run: one audit row per connect, reauthorize, pause, resume and disconnect in the same transaction (no token or secret); the connection Activity list names each action for Owner and Admin, and the RLS read policy lets a workspace Owner or Admin read the rows. Decision: integration rows are read on the connection Activity list, not on `/admin/audit` (account changes only). Evidence: `IntegrationConnectionAuditTests`, `IntegrationConnectionAuditAppRoleTests`, `AuditLogWorkspaceReadAppRoleTests`, `integrations-view.unit.test.ts`, `integrations.interaction.component.test.tsx`. |

# Part 3. Use cases

# Automation (AUT)

## Capability A. Rule lifecycle

### UC-AUT-A01 Create a board rule
- Capability: AUT-001 Rule lifecycle
- Actors and permission: board Manager (ManageBoard on the board); workspace Owner and Admin are Managers everywhere. A rule with a Webhook action on the workspace path also needs ManageIntegrations.
- Preconditions: board exists and is visible to the actor; plan capacity for one more rule; the actor holds every action's permission on its targets now.
- Input: name (non-blank), trigger type and filter (for example group), optional all-of conditions (max 10), 1 to 5 ordered actions, `boardId`; `Idempotency-Key` header.
- Output: a rule in Draft with the creator bound as executor, configuration version 1; the new id with 201; one plan capacity slot consumed.
- Main flow: 1. Actor opens the board Automation tab and chooses New rule. 2. Fills trigger, conditions, actions. 3. Saves as draft or saves and enables (A06, E01). 4. Backend assembles and validates the configuration, checks executor authority, creates the rule and consumes capacity in one transaction.
- No-op / rejection / concurrency / retry: invalid configuration is rejected with a field-level error (AUT-001, AUT-002); plan limit reached is rejected; an actor without access to a target (for example a Private board item) is rejected, never bound; the same idempotency key returns the first result with no second rule or capacity slot.
- UI states: loading, validation error, permission denied, conflict, pending.
- Rules: automation.md §5 AUT-001, §7 AUT-002, §61.2 AUT-020; AIREQ009, AIREQ010, AIREQ017, AIREQ053.
- Acceptance: Given a board Manager, When they save a valid rule, Then it exists as Draft with them as executor and capacity is consumed once. Given a Member who is not a Manager, When they post the same body, Then the response is the same NotFound as for a stranger. Given the same idempotency key twice, Then one rule exists.
- Evidence: BE POST `/api/v1/workspaces/{workspaceId}/automations/` (Automation.Rules.Create), `CreateAutomationRuleCommandHandler` · FE FE-BS editor, FE-WA `create` · Design `Final-Automation` · Tests T-AA (`CreateAutomationRuleBillingGateTests`, `AutomationPermissionMarkerTests`, `AutomationRuleManagementAuthorityTests`), T-AI `CreateAutomationRulePipelineTests` · Real e2e E2E-AUT
- State: DONE — Line 1: Application `AutomationRuleEditAndListTests` (create refused at the 200-rule workspace ceiling with `Automation_Rule_TooManyRules`, another workspace and deleted rules not counted), Integration `CreateAutomationRulePipelineTests` (`AnotherWorkspacesOwner_CannotCreateEditDeleteRestoreOrListRules_AndNothingChanges`, same key one rule, member and guest denied), `CreateAutomationRuleDraftCapacityTests`. Line 2: web component tests `workspace-rules.interaction.component.test.tsx` (36 of 36, en and vi): the form builds trigger, conditions and ordered actions, a refused create keeps the form open and says why (limit, too many, invalid, forbidden). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-A02 Create a workspace-level rule (no board)
- Capability: AUT-001 Rule lifecycle
- Actors and permission: workspace Owner and Admin (ManageWorkspaceSettings); ManageIntegrations when an action is Webhook.
- Preconditions: as A01, without a board.
- Input: as A01 with `boardId` empty.
- Output: a Draft rule scoped to the workspace.
- Main flow: 1. Admin opens a workspace Automation page (K07). 2. Builds the rule. 3. Saves.
- No-op / rejection / concurrency / retry: as A01. Lead decision (2026-10-30): workspace-level rules are not offered in the UI until a workspace-level trigger source exists (all wired triggers are board facts); the API stays.
- UI states: none built.
- Rules: automation.md §8 Rule identity, §98 Governance; AIREQ016.
- Acceptance: Given an Admin, When they post without `boardId`, Then the rule is created at workspace scope and a Member gets NotFound.
- Evidence: BE same route as A01 (`BoardId is null` path) · FE none (the board claim is always sent) · Design none · Tests T-AA `AutomationBoardScopeTests` · Real e2e none
- State: DONE — Line 1: the create route accepts an empty `boardId` and builds a Draft rule at workspace scope; Integration `CreateAutomationRulePipelineTests.Admin_CanCreateWebhookRule_ThroughBothRequiredPermissions_AndEnableIt` (an Admin creates and enables a workspace rule through the real pipeline, both permissions required) and `MemberAndGuest_CannotCreateEnableListOrReadExecutions` (a Member and a Guest are refused); Application `AutomationBoardScopeTests.RuleWithoutBoard_KeepsRunningWorkspaceWideOnItsConfiguredItem`. Line 2: by the lead decision above no workspace-level rule is offered in the web UI until a workspace-level trigger source exists, so the use case has no screen of its own; the workspace Automation page is UC-AUT-K07. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-A03 List the rules of a board or workspace
- Capability: AUT-001 Rule lifecycle
- Actors and permission: board Manager (ManageBoard) with `boardId`; Owner and Admin (ManageWorkspaceSettings) without. Members and Guests cannot read rule configuration (automation.md §61.1).
- Preconditions: workspace or board visible to the actor.
- Input: `workspaceId`, optional `boardId`.
- Output: rules not archived, ordered by name, with enabled flag, executor, `disabledReason`, version, actions, conditions.
- Main flow: 1. Open the Automation tab. 2. Backend returns rules. 3. UI shows status, runner and last stop reason.
- No-op / rejection / concurrency / retry: a caller without permission gets NotFound; a board claim for another board's rule returns nothing. The result is bounded: a workspace holds at most 200 rules (drafts included), so the list is one read.
- UI states: loading, empty, error with retry, permission denied, read-only.
- Rules: automation.md §61.1; AIREQ016.
- Acceptance: Given 3 rules on a board and 1 on another, When a Manager lists with that board, Then 3 return; a Member gets NotFound.
- Evidence: BE GET `/api/v1/workspaces/{workspaceId}/automations/` (Automation.Rules.List) · FE FE-BS, FE-WA `list` · Design `Final-Automation`, `Final-M-Automation` · Tests T-AA `AutomationRuleManagementAuthorityTests` · Real e2e E2E-AUT
- State: DONE — Line 1: the rules of a workspace are bounded by `AutomationRuleLimits.MaxRulesPerWorkspace` (200, drafts included, deleted excluded) and the list reads at most that many, so no paging contract is needed (DEF-3 for rules); Application `AutomationRuleManagementAuthorityTests` (a board claim lists only that board's rules, others get NotFound), Integration `CreateAutomationRulePipelineTests` (a Member, a Guest and another workspace's owner are refused). Line 2: web component tests `workspace-rules.interaction.component.test.tsx` (36 of 36, en and vi) cover loading, empty, error with retry, forbidden; `workspace-automations-scope.component.test.ts` (3 of 3) covers a board or workspace switch. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-A04 Edit a rule into a new version
- Capability: AUT-001 Rule lifecycle
- Actors and permission: as A01; the board path never edits a rule that has an integration action. The editor becomes the executor.
- Preconditions: rule exists, not archived; the editor holds every action's permission now.
- Input: full new definition (name, trigger, conditions, actions), `boardId`, expected version (required).
- Output: configuration version +1; runs already queued or running finish on the version they started with; only later runs use the new one.
- Main flow: 1. Open the rule. 2. Change. 3. "Save as version N+1". 4. Backend revalidates and revises.
- No-op / rejection / concurrency / retry: invalid configuration rejected; a rule of another board is NotFound; a no-op edit (same definition) bumps no version and emits nothing (built); a stale expected version is rejected with 412 and changes nothing (built); the same idempotency key returns the first result.
- UI states: validation error, permission denied, conflict, pending, read-only.
- Rules: automation.md §12, §13 AUT-004, §14; AIREQ013, AIREQ014; owner decision 44 (OD2).
- Acceptance: Given a running execution on version 1, When the Manager saves version 2, Then the execution ends on version 1 and the next run records version 2. Given a stale version, Then 409 and nothing changes.
- Evidence: BE PUT `/api/v1/workspaces/{workspaceId}/automations/{automationId}` (Automation.Rules.Update), `UpdateAutomationRuleCommandHandler`, `AutomationRule.Revise` · FE FE-BS `automation-editor.tsx` (version list in `automation-aside.tsx`), FE-WA `update` · Design `Final-Automation` · Tests T-AD `AutomationRuleLifecycleTests`, T-AA `AutomationExecutorIdentityTests`, T-AI `CreateAutomationRulePipelineTests` · Real e2e E2E-AUT
- State: DONE — Line 1: the edit names the version it read (`expectedVersion`, required; a missing one is 400): a stale one is refused with 412 `automation.rule.version-conflict` and changes nothing, and a board claim of another board is NotFound before the version is compared; saving the same name, definition and runner is not a new version and raises no change event (Application `AutomationRuleEditAndListTests`: current version raises it and binds the editor, stale version, wrong board, same definition; Integration `EditThroughThePipeline_AStaleVersionIsRefused_AndAnEditIsOneNewVersion` through the real pipeline). Executions already queued keep their version (`AnEditedRule_DoesNotChangeAnExecutionThatStartedOnTheOldVersion`). Line 2: the editor keeps the version it was opened on, so a retry after a conflict stays refused until the person reloads; the conflict notice names the newer version and offers Reload (web `workspace-rules-conflict`, `workspace-rules-edit`); the OpenAPI contract, the TypeScript client and the mock backend carry the field. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-A05 Delete a rule
- Capability: AUT-001 Rule lifecycle
- Actors and permission: as A01 (ManageBoard or ManageWorkspaceSettings).
- Preconditions: rule exists and is not already deleted.
- Input: `automationId`, `boardId` claim; idempotency key.
- Output: rule archived and removed from lists; no new executions; running ones finish; history readable 90 days; the plan slot is released once.
- Main flow: 1. Choose Delete. 2. Confirm. 3. Backend archives and releases capacity.
- No-op / rejection / concurrency / retry: a second delete is NotFound; a board claim mismatch is NotFound; capacity release uses a stable per-rule identity so a retry never releases twice.
- UI states: destructive confirmation, pending, error, permission denied.
- Rules: automation.md §100; AIREQ015, AIREQ109, AIREQ053; owner decision 44.
- Acceptance: Given a rule with history, When deleted, Then lists no longer show it, history is readable for 90 days, then NotFound, and capacity rises by one.
- Evidence: BE DELETE `/api/v1/workspaces/{workspaceId}/automations/{automationId}` (Automation.Rules.Delete) · FE FE-BS, FE-WA `remove` · Design `Final-Automation` · Tests T-AD `AutomationRuleDeletionLifecycleTests`, T-AI `CreateAutomationRulePipelineTests` · Real e2e E2E-AUT
- State: DONE — Line 1: Application `AutomationRuleEditAndListTests` (`Delete_ASecondTime_OrClaimingAnotherBoard_IsNotFound`), `AutomationMultiActionTests` (`ADeletedRule_StillFinishesItsInFlightExecution`, `DeletingARule_RemovesItFromTheListsAndReleasesItsPlanSlotUnderItsOwnIdentity`, `ADeletedRulesHistory_IsReadableFor90Days_ThenGone`, `ADeletedRule_CannotBeEnabledOrEdited`), Integration cross-workspace delete refused. No scheduled job exists to cancel (no scheduler runtime, UC-AUT-B05); the 90-day window is a read cutoff, a purge job is UC-AUT-J04. Line 2: web `workspace-rules-delete` (confirmation before the delete, a failed delete keeps the card). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-A06 Save a rule as a draft
- Capability: AUT-001 Rule lifecycle
- Actors and permission: as A01.
- Preconditions: as A01.
- Input: as A01.
- Output: rule in Draft; it never runs.
- Main flow: 1. Save as draft in the editor. 2. Later enable (E01).
- No-op / rejection / concurrency / retry: a Draft never matches a trigger (AUT-002). Drafts do not count toward the limit (owner decision 44, M04): create takes no slot and the slot is consumed on enable.
- UI states: validation error, pending, read-only.
- Rules: automation.md §6; owner decision 44 (OD3); AIREQ010.
- Acceptance: Given a Draft rule, When a matching fact arrives, Then no execution is created.
- Evidence: BE `AutomationRule.Create` (Status Draft) · FE FE-BS `automation-editor.tsx` (`submit("draft")`) · Design `Final-Automation` · Tests T-AD `AutomationRuleActivationInvariantTests` · Real e2e none
- State: DONE — The row's earlier gap (a Draft takes a slot) no longer holds: Application `CreateAutomationRuleDraftCapacityTests` (`Handle_CreatesDraft_WithoutAnyPlanSlotCheckOrConsume`), Domain `AutomationRuleActivationInvariantTests` (a Draft cannot be run), Application `AutomationRuleCapacityTests` (the slot is consumed on enable). Web: a created rule is listed off and the form hint says it stays off until turned on (`workspace-rules-create`). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-A07 Restore a deleted rule
- Capability: AUT-001 Rule lifecycle
- Actors and permission: board Manager or Owner and Admin, same as delete.
- Preconditions: rule deleted less than 90 days ago; capacity available.
- Input: rule id.
- Output: rule back as Disabled (never auto-enabled); capacity consumed again.
- Main flow: 1. Open deleted rules. 2. Restore. 3. Enable when ready (E01).
- No-op / rejection / concurrency / retry: restoring a live rule is a no-op; if capacity is gone the restore is rejected; the same idempotency key returns the first result. Lead decision (2026-10-30): restore is part of the product (AIREQ015 lists it) inside the 90-day window.
- UI states: empty, pending, error, permission denied.
- Rules: automation.md §100; AIREQ015.
- Acceptance: Given a rule deleted 10 days ago, When restored, Then it appears Disabled with its history and version.
- Evidence: BE `RestoreAutomationRuleCommandHandler` (Application), `RestoreAutomationRuleEndpoint`, `AutomationRule.RestoreRemoved` (the older `AutomationRule.Restore` undoes a soft delete and is not on this path) · FE none · Design none · Tests T-AD `AutomationRuleRestoreRemovedTests`, T-AA `RestoreAutomationRuleTests` · Real e2e none
- State: DONE — Line 1: GET `/api/v1/workspaces/{workspaceId}/automations/?deleted=true` lists the board's rules deleted inside the 90-day window, newest first (Application `AutomationRuleEditAndListTests`: only that board, only inside the window, newest first); restore brings the rule back Disabled with no plan slot, a live rule is a no-op, after 90 days it is NotFound, and a restore at the 200-rule ceiling is refused (`RestoreAutomationRuleTests`, `Restore_AtTheWorkspaceCeiling_IsRefused`); Integration `CreateAutomationRulePipelineTests` (another workspace cannot list or restore). Line 2: the Automation section has a Deleted rules disclosure with loading, error with retry, empty and the list, each row with its deletion date and a Restore button; a restore that is too late says so (web `workspace-rules-deleted`, `workspace-rules-deleted-states`). Decision: the Output line's "capacity consumed again" stays superseded by M04, a restored rule is off and takes a slot only when enabled. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-A08 Create a rule from a template
- Capability: AUT-001 Rule lifecycle
- Actors and permission: as A01.
- Preconditions: none; the templates are built into the web client.
- Input: a template, then the targets it leaves empty (person, group, status, subject).
- Output: an ordinary Draft rule; later template changes never change it.
- Main flow: 1. New rule. 2. Choose under "Start from". 3. Fill targets. 4. Save as A01.
- No-op / rejection / concurrency / retry: the save stays locked until every target is chosen; the server validates the rule as any other (A01). Choosing another template, or a blank rule, starts the form over.
- UI states: the form of A01; a built-in list has no loading, empty or error state. An edit offers no template.
- Rules: automation.md §78 to §80 AUT-026; AIREQ043, AIREQ044. Deferred by the frozen P5 decisions, lifted by the lead decision of 2026-12-18.
- Acceptance: Given a template, When instantiated, Then a rule with its own id exists and editing the template leaves it unchanged.
- Evidence: BE none (the create of A01) · FE `WORKSPACE_RULE_TEMPLATES`, "Start from" in the board rule editor, vi and en · Design none · Tests web `workspace-rules-template`, `workspace-rules-template-blank` · Real e2e none
- State: DONE — six templates cover assignment, new cards, group moves and a daily overdue reminder. A saved rule keeps no link to its template. The `AutomationTemplate` domain and table (a catalog someone authors) are not used.


## Capability B. Trigger model

### UC-AUT-B01 Fire a rule when an item is created
- Capability: AUT-002 Trigger model
- Actors and permission: set up by a board Manager (A01); fired by the system on the Work Management fact `board.item.created`.
- Preconditions: rule Active with trigger ItemCreated on the same board and workspace.
- Input: the fact (item id, board, workspace, causation).
- Output: one execution per rule and fact.
- Main flow: 1. An item is created. 2. The outbox delivers the fact to the Automation consumer. 3. The evaluator matches rules, checks conditions, creates the execution (G01).
- No-op / rejection / concurrency / retry: a redelivered fact makes no second execution (F01); a fact from another workspace never matches (F03).
- UI states: trigger picker option "Item created"; run appears in the log.
- Rules: automation.md §15 to §19 AUT-005, AUT-006; AIREQ022, AIREQ024, AIREQ047.
- Acceptance: Given an Active rule, When an item is created on its board, Then one execution is queued with the rule version.
- Evidence: BE `BoardItemMovedForAutomationConsumer.cs` (`BoardItemCreatedAutomationConsumer`), `N8nAutomationRuleEvaluator.cs` · FE FE-BS `automation-pickers.tsx` · Design `Final-Automation` · Tests T-AI `AutomationTriggerMatrixIntegrationTests.cs`, `AutomationWorkEventRuntimeChainIntegrationTests.cs` · Real e2e none
- State: DONE — Line 1: Integration `AutomationTriggerMatrixIntegrationTests` (`ItemCreatedTrigger_StagesN8nIntent`; a duplicate source event makes no second execution), `AutomationWorkEventRuntimeChainIntegrationTests.CreatedWorkEvent_ReachesRealConsumer_AndStagesExecutionIntent` through the real consumer, and `Rls/AutomationTenantIsolationTests.FactOfWorkspaceOne_LoadsOnlyWorkspaceOneRules_EvenWhenAnotherWorkspaceHasOne` (a fact of another workspace never matches), all run on real Postgres. Line 2: web `workspace-rules-triggers` (the picker offers Item created and only the two other triggers the runtime fires) and `workspace-rules-runs` (the run appears in the log with its version). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-B02 Fire a rule when an item moves to a group
- Capability: AUT-002 Trigger model
- Actors and permission: as B01.
- Preconditions: rule Active, trigger ItemMovedToGroup with an optional group filter on the rule's board.
- Input: the fact `board_item.moved`.
- Output: an execution when the target group matches the filter.
- Main flow: as B01 with `BoardItemMovedAutomationConsumer`.
- No-op / rejection / concurrency / retry: a move made by an automation is itself a fact that can trigger another rule; depth and rate are bounded (G03). A filter group on another board is rejected at save.
- UI states: trigger option "Moved to the group" with group picker.
- Rules: as B01; AUT-022.
- Acceptance: Given a rule with group Done, When an item moves to Done, Then it runs; a move to another group does not.
- Evidence: BE `BoardItemMovedAutomationConsumer` · FE FE-BS · Design `Final-Automation` · Tests T-AI `AutomationWorkActionChainIntegrationTests` · Real e2e E2E-AUT
- State: DONE — Line 1: Integration `AutomationTriggerMatrixIntegrationTests.ItemMovedTrigger_StagesMoveItemIntent`, `AutomationWorkEventRuntimeChainIntegrationTests.MovedWorkEvent_ReachesRealConsumer_AndRedeliveryClaimsExactlyOnce` and `AutomationWorkActionChainIntegrationTests` (the move goes through the target's authority and a replay moves once), run on real Postgres; Application `AutomationBoardScopeTests.GroupFilter_MatchesOnlyTheGroupTheItemMovedInto` (a move to the filter group runs, a move to another group does not) and `AutomationConditionSaveTests.ATriggerGroupOfAnotherBoard_IsRefusedAtSave_AndNoRuleIsCreated`. Line 2: web `workspace-rules-triggers` and `workspace-rules-create` (Moved to the group shows its group picker; the form is not ready until a group is chosen) and `workspace-rules-runs`. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-B03 Fire a rule when a person is assigned
- Capability: AUT-002 Trigger model
- Actors and permission: as B01.
- Preconditions: Active rule with trigger ItemAssigned.
- Input: the fact `board.item.member-assigned`.
- Output: one execution per fact.
- Main flow: as B01 with `BoardItemMemberAssignedAutomationConsumer`.
- No-op / rejection / concurrency / retry: a duplicate fact makes no second execution.
- UI states: trigger option; log.
- Rules: as B01.
- Acceptance: Given an Active rule, When a member is assigned, Then one execution is queued.
- Evidence: BE `BoardItemMemberAssignedForAutomationConsumer.cs` · FE FE-BS `automation-pickers.tsx` · Design `Final-Automation` · Tests T-AI `AutomationTriggerMatrixIntegrationTests.cs` · Real e2e none
- State: DONE — Line 1: Integration `AutomationTriggerMatrixIntegrationTests.MemberAssignedTrigger_StillStagesN8nIntent_WithOneExecutionPerSourceEvent` (one execution per fact, a duplicate makes none), run on real Postgres. Line 2: web `workspace-rules-triggers` (the assigned trigger is offered) and `workspace-rules-runs`. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-B04 Triggers on update, field or status change, delete, form submit
- Capability: AUT-002 Trigger model
- Actors and permission: as A01.
- Preconditions: Work Management publishes the matching facts with a stable contract (AIREQ023).
- Input: trigger type ItemUpdated, FieldChanged (fieldId), ItemDeleted, FormSubmitted, plus "Status changed" from design.
- Output: execution as B01.
- Main flow: as B01 once a consumer exists.
- No-op / rejection / concurrency / retry: until a consumer exists these types must be refused at save (AIREQ024: released vocabulary matches runtime reachability). Today they save and never fire (DEF-5).
- UI states: trigger option hidden until reachable.
- Rules: automation.md §16 AUT-005; AIREQ024; owner decisions 56, 57 (the field value fact now carries the stored JSON).
- Acceptance: Given a FieldChanged rule, When the field changes, Then one execution is queued; before that, saving such a rule is rejected.
- Evidence: BE `AutomationTriggerValidator` accepts them; no consumer in `backend/src/Notrelix.Infrastructure/Messaging/Consumers/Automation/` · FE FE-BS (status trigger in the mock design) · Design `Final-Automation` · Tests T-AD `AutomationTriggerValidatorTests` · Real e2e none
- State: DONE — Line 1 (lead decision: refuse what cannot run): `AutomationRuleAssembler` refuses a trigger no fact fires (`ItemUpdated`, `FieldChanged`, `ItemDeleted`, `FormSubmitted`, `ScheduleTrigger`) with the stable code `Automation_Trigger_NotRunnable` on create and on edit; Application `AutomationRunnableVocabularyTests` (the three runnable triggers save, the five others are refused with that code). The editor tells it beside the trigger (`trigger-unavailable`; state test `workspace-automations-failure.unit.test.ts`). Decision: FieldChanged and ItemDeleted have a work-item event, but the editor has no field picker for a trigger and each needs a consumer, a trigger filter and a loop check, so they are refused until a lane builds them whole; ItemUpdated has no single fact; FormSubmitted needs a form filter. The acceptance holds as written (before a consumer exists, saving such a rule is rejected). Not run in this lane: real e2e.

### UC-AUT-B05 Run a rule on a schedule
- Capability: AUT-002 Trigger model
- Actors and permission: as A01.
- Preconditions: schedule valid: daily or weekly at a fixed time, time zone fixed per board.
- Input: schedule (time, days, IANA time zone), missed-run policy (run once or skip).
- Output: a scheduled occurrence creates one execution with a stable occurrence identity.
- Main flow: 1. Rule saved with a schedule. 2. The scheduler fires at the occurrence. 3. One execution per matching item set.
- No-op / rejection / concurrency / retry: daylight-saving gaps and overlaps follow the stored zone (AUT-008); a missed run follows the policy, default run once (owner decision 44, DEF-5); two scheduler instances never create two executions for one occurrence (AUT-007, AUT-009).
- UI states: schedule editor, next run time, missed-run choice.
- Rules: automation.md §22 to §27 AUT-007, AUT-008, AUT-009; AIREQ039 to AIREQ042. Deferred in the frozen P5 decisions.
- Acceptance: Given a daily 09:00 Hanoi rule, When 09:00 passes with the scheduler down and policy "run once", Then one execution runs after recovery.
- Evidence: BE `ScheduleTriggerConfiguration` (daily or weekly contract, IANA zone per schedule, cron and interval refused), `ScheduleOccurrences` (due times with DST gap and overlap rules), `ScheduledRuleSweep.cs` (`ScheduledRuleSweeper`, one execution per occurrence on its stable id, catch-up at most once), `AutomationRuleAssembler` (schedule gate), `N8nAutomationRuleEvaluator.ExecuteScheduledAsync` · FE FE-BS `automation-flow.tsx` schedule UI (mock handlers only) · Design `Final-Automation` · Tests T-AD `ScheduleTriggerConfigurationTests`, `ScheduleOccurrencesTests`, `ScheduledJobRescheduleTests`; T-AA `ScheduledRuleEvaluationTests`, `ScheduledRuleAssemblyTests`; Integration `ScheduledRuleWorkerIntegrationTests` (due rule starts one execution under the worker scope, second pass starts none, missed run at most once, skip and disabled rules start nothing) · Real e2e none
- Decision (coordinator, delegated by the owner, 2026-12-08): a board-scoped scheduled rule fires once per occurrence and acts on each item of its board that matches the rule's conditions at fire time; one execution per (rule, occurrence, item) on a deterministic trigger id (AUT-007, AUT-009); cap 500 items run per occurrence and 2000 items read per occurrence, items beyond either cap are not run and one skipped record `item cap reached` is written for the occurrence; archived and deleted items are excluded; the runner is the actor. Rate limit (coordinator, 2026-12-08): the executions one occurrence fans out to count as one start against the per-rule rate limit (`MaxExecutionsPerWindow`), keyed on the stored occurrence id; event-triggered executions each count on their own; a second occurrence in the same window counts normally.
- State: DONE — Line 1: the backend runtime for both shapes is built and tested (see the index row's notes). Fire-time permission: before any execution is created, the runner must still hold what the enable path asks for; a demoted runner's rule is switched off, not fired. Line 2: the schedule editor is in the shipped board settings rule editor (UC-AUT-K08).

### UC-AUT-B06 Run a rule by hand on an item
- Capability: AUT-002 Trigger model
- Actors and permission: any actor who can edit the item; the rule's executor must be able to act.
- Preconditions: Active rule with a manual trigger.
- Input: item id.
- Output: one execution attributed to the person who pressed the button as trigger actor; executor unchanged.
- Main flow: item page button; backend creates the execution.
- No-op / rejection / concurrency / retry: the same idempotency key gives one execution.
- UI states: button, pending, result.
- Rules: automation.md §21; owner decision 44 (OD8, deferred until the item-page contract existed; the card popup is that contract now).
- Acceptance: Given a manual rule, When a member presses the button on an item, Then one execution is created.
- Evidence: BE POST `/api/v1/workspaces/{workspaceId}/automations/{automationId}/run/{itemId}` (Automation.Rules.RunManually, `RunAutomationRuleManuallyCommand`), GET `/api/v1/workspaces/{workspaceId}/automations/manual/{itemId}?boardId=` (Automation.Rules.ListManual), `N8nAutomationRuleEvaluator.ExecuteManualAsync`, trigger type `Manual` · FE `popup-run-automation.tsx` (Run automation in the card popup quick row), the Manual option in the board rule form, `useManualAutomations` · Design none (no drawn board for the button; it is a quick-row button in the shipped card popup) · Tests T-AA `RunAutomationRuleManuallyTests`, T-AI `Rls/AutomationTenantIsolationTests.ManualRun_AsTheAppRole_RunsInItsOwnWorkspace_AndAnotherWorkspaceSeesNothingAndStartsNothing`, architecture `request-execution-baseline.json`, mock `workspace-automations.unit.test.ts`, state `manual-run-failure.unit.test.ts`, web `popup-run-automation.component.test.tsx`, `workspace-rules-manual-trigger` · Real e2e none
- State: DONE — Line 1: a rule may have the trigger `Manual` and must belong to a board (`Automation_Action_InvalidConfigJson` otherwise). Pressing Run on a card calls the evaluator for that one rule with the card as the triggering item and the person as the trigger actor, so the runner permission check, conditions, account state and rate limit are the same as for an event; the runner is unchanged and still does the work. Anyone who can edit the item may press it (the item's UpdateItem permission, not rule management); the run list returns only the id and name of active manual rules of the card's board. A rule that is not manual (`Automation_Manual_NotManual`), is off (`Automation_Manual_RuleNotActive`) or of another workspace or board (NotFound) starts nothing; the same idempotency key replays the first run. Run: Application `RunAutomationRuleManuallyTests` (7: one queued run attributed to the presser with the runner unchanged, not manual, off, another workspace, item not on the board, the run list) and Integration `AutomationTenantIsolationTests` (5, application role on real Postgres: one run in the own workspace, nothing found or started from another). Line 2: web `popup-run-automation` (lists the rules, runs the chosen one, tells started, skipped by conditions and each refusal, hidden without a manual rule or the right to edit; en and vi), `workspace-rules-manual-trigger`, mock-backend and state unit tests. Decision: a run that the rule's conditions skip is shown to the person as not run for that card, not as an error. Design: the button is a quick-row button of the shipped popup with no drawn board. Not run in this lane: Storybook axe, screenshot review, real e2e. Owner tests by hand.

### UC-AUT-B07 An unknown or changed trigger type fails closed
- Capability: AUT-002 Trigger model
- Actors and permission: system.
- Preconditions: a stored rule names a trigger discriminator or configuration schema the code no longer knows.
- Input: the stored configuration.
- Output: the rule cannot be enabled and does not run; the list reports it as invalid.
- Main flow: the loader fails closed on the unknown discriminator.
- No-op / rejection / concurrency / retry: never coerced to another type.
- UI states: invalid rule badge (not built).
- Rules: automation.md §20; AIREQ019, AIREQ107.
- Acceptance: Given a stored rule with unknown trigger "X", When listed or evaluated, Then it is not executed and is reported invalid.
- Evidence: BE `AutomationConfiguration` (discriminator handling) · FE none · Design none · Tests T-AD `AutomationUnknownDiscriminatorTests`, `ConfigurationContractTests` · Real e2e none
- State: DONE — Line 1: a stored rule whose trigger or action the code no longer knows cannot be turned on (`AutomationRule.Enable` revalidates and refuses with the unknown-type code), fails closed at run time as `invalid_configuration` (`N8nAutomationRuleEvaluator`), and the list now reports it: `AutomationRuleDto.InvalidCode` carries the stable rule code (Application `AutomationRunnerAndCheckTests.AStoredRuleWithAnUnknownTrigger_IsReportedInvalid_InTheListAndTheCheck_AndCannotBeEnabled`; Domain `AutomationUnknownDiscriminatorTests`; Integration `Owner_CanCheckARuleAndNameItsCurrentRunner_ThroughThePipeline_WithoutANewVersion` reads a valid rule as `InvalidCode == null`). Line 2: the rule card shows the invalid notice and locks the switch of an invalid rule that is off (web `workspace-rules-invalid`, en and vi; API unit test `carries the reason a stored rule is invalid`). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-B08 Start a rule from an inbound provider event
- Capability: AUT-002 Trigger model
- Actors and permission: system, after Integrations has verified and translated the event.
- Preconditions: Integrations publishes a stable internal fact (UC-INT-H03); rule trigger "email received" or "provider event".
- Input: the translated fact.
- Output: execution as B01.
- Main flow: provider webhook, Integrations verification, internal fact, Automation consumer.
- No-op / rejection / concurrency / retry: a raw provider webhook never triggers Automation directly (AUT-032).
- UI states: trigger option.
- Rules: automation.md §93, §94 AUT-032; AIREQ047; owner decision 44 (OD9, email-to-board deferred).
- Acceptance: Given a verified inbound fact, When published, Then a matching rule runs once.
- Evidence: BE `ReceiveRepositoryWebhook`, `RepositoryWebhookReceivedConsumer`, `ProviderEventAutomationConsumer`, `064_repository_links.sql` · FE Integrations GitHub detail (repositories), workspace Automation new-rule trigger list · Design none (no drawn board) · Tests Application `RepositoryWebhookTests`, Integration `ProviderEventRuleAppRoleTests` (application and worker logins, local fake GitHub) · Real e2e none
- State: DONE — 2026-12-31. Acceptance met against a local fake: a signed delivery is stored once, handled outside the request, and runs the matching rule once; a wrong signature is refused; a replay changes nothing. Not run: a live check against GitHub (an OAuth app's client id and secret under `Integrations:GitHub` and a public `Integrations:PublicApiBaseUrl`).
- Decisions (2026-12-31, lead delegated): GitHub is added as a connector of the existing catalog, OAuth flow and secret store (scope `repo`), since no provider connected today delivers events a rule could use. Only the person who connected links a repository. The webhook secret is derived from the GitHub client secret and the random webhook path, so none is stored; rotating the client secret means relinking. A delivery is identified by its signed body, not by the unsigned delivery header. A provider-event rule is a workspace rule with webhook or Slack actions; the connector must still be a member and the rule runs with its runner's present permissions. Calendar changes are not offered as triggers.

## Capability C. Condition model

### UC-AUT-C01 Add all-of equals conditions
- Capability: AUT-003 Condition model
- Actors and permission: as A01.
- Preconditions: condition targets (group, status option, field) belong to the rule's board.
- Input: up to 10 conditions `group`, `status` or `field` (equals); all must hold.
- Output: the rule runs only when every condition holds at the consistency point of evaluation.
- Main flow: 1. Add a condition in the editor. 2. At a fact, the evaluator reads item facts and tests each.
- No-op / rejection / concurrency / retry: a missing or null field value counts as not equal (condition false); more than 10 or an unknown kind is rejected at save; a target of another board is rejected.
- UI states: condition builder, validation error.
- Rules: automation.md §29 to §34 AUT-010, AUT-011; AIREQ020; owner decision 44 (OD4: no OR, no nesting).
- Acceptance: Given conditions status=Done and field=X, When an item has only status Done, Then the rule does not run.
- Evidence: BE `AutomationConditions.cs`, `N8nAutomationRuleEvaluator.cs` · FE FE-BS `automation-flow.tsx` · Design `Final-Automation` · Tests T-AA `AutomationMultiActionTests.cs`, T-AD `AutomationConditionDefinitionTests.cs` · Real e2e none
- State: DONE — Line 1: Application `AutomationMultiActionTests.Conditions_AreAnAndOfEqualsTests` (all must hold; a missing field value is not equal; an unknown kind is refused), `AutomationConditionSkipTests` (a condition not met does not run), `AutomationConditionSaveTests` (ten conditions saved, eleven refused, only the three kinds, board rules only, a status of another board refused by the board); Domain `AutomationConditionDefinitionTests`. Line 2: web `workspace-rules-create` builds a condition (group, status or field), `workspace-rules-typed-values` types a field condition's value, and a refused save is told at the part of the form it belongs to (`workspace-rules-field-error`). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-C02 A condition not met is shown as skipped, not failed
- Capability: AUT-003 Condition model
- Actors and permission: any reader of run history (J01 permission).
- Preconditions: a matching fact whose conditions are false.
- Input: the fact.
- Output: no action runs; the log shows "Skipped, conditions not met" and the failure counter is not touched.
- Main flow: the evaluator records the skip.
- No-op / rejection / concurrency / retry: a skip never counts toward the consecutive-failure limit (E05). Lead decision (2026-10-30): skips are recorded as executions with a new status Skipped and retained like other runs, so people can see why nothing happened.
- UI states: log row "Skipped".
- Rules: automation.md §33 AUT-011, §106; AIREQ021.
- Acceptance: Given a failing condition, When the fact arrives, Then the log shows Skipped and the rule is not disabled.
- Evidence: BE `N8nAutomationRuleEvaluator` (records the Skipped row), `AutomationExecution.CreateSkipped`, `AutomationExecutionStatus.Skipped` · FE `workspace-rules.copy.ts` and `workspace-rules-section.tsx` (run history label), `workspace-automations.api.ts` (status map) · Design `Final-M-Automation` · Tests T-AD `AutomationExecutionSkippedTests`, T-AA `AutomationConditionSkipTests` · Real e2e none
- State: DONE — Line 1: Application `AutomationConditionSkipTests` (a condition not met keeps a Skipped run, dispatches nothing, counts no failure and leaves the rule on; a condition that cannot be checked keeps a Skipped run with its own reason `automation.conditions-unevaluable`, once per fact), Domain `AutomationExecutionSkippedTests`. Decision: an unevaluable condition is recorded as Skipped with that reason, not Failed, because a deleted or closed item is not the rule's defect and a Failed run would count toward switching the rule off. Line 2: web `workspace-rules-skip-reasons` (the run log words conditions not met, conditions could not be checked, account suspended, chain stopped and rate limited, never as a failure). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-C03 Actor and time conditions, OR and nesting
- Capability: AUT-003 Condition model
- Actors and permission: as A01.
- Preconditions: none.
- Input: conditions ActorIsUser, ActorInTeam, TimeElapsed, and how they combine (all, any, one nested group).
- Output: the rule runs when the tree holds, otherwise the run is kept as Skipped (C02).
- Main flow: 1. Add conditions or a group in the rule editor. 2. Choose all or any. 3. Save as A01.
- No-op / rejection / concurrency / retry: an unknown type, a second level of nesting, an empty group, more than ten tests, a person who is not a member or a team that is not active is refused at save; a scheduled rule refuses person and team conditions; with nobody behind the trigger those tests do not hold.
- UI states: match choice (from two entries), group box, person, team, days and since fields.
- Rules: automation.md §31, §34; owner decision 44 (OD4).
- Acceptance: Given "any of: the actor is A, or a group of team T and due for 3 days", When the trigger is caused by A, Then the rule runs; When it is caused by nobody listed, Then the run is Skipped.
- Evidence: BE `AutomationConditions` (tree, `HoldsAsync`), `AutomationExecutorAuthority` (targets at save and check), `ITeamMembershipFacts`, `WorkItemFacts.CreatedAt/DueAt` · FE `ConditionList` in the board rule editor, rule sentence, vi and en · Design none (reuses the rules form) · Tests `AutomationConditionTreeTests`, web `workspace-rules` and `workspace-automations-api` tests · Real e2e none
- State: DONE — Lead decision (2026-12-18) lifted OD4. A time test counts whole days since the item was created or fell due, read when the rule runs; the due test never holds for a completed item, which is not overdue; it does not start a rule by itself (a scheduled rule does). A test run uses the person testing as the actor. The older experimental `AutomationConditionType` entity is not used.

## Capability D. Action model

### UC-AUT-D01 Move the item to a group
- Capability: AUT-004 Action model
- Actors and permission: executor (bound creator) holding the MoveItem decision on the item.
- Preconditions: item exists in the workspace and is visible to the executor; the target group is on the item's board.
- Input: `targetGroupId`.
- Output: item moved as the executor; the fact `board_item.moved` v2 names the executor as actor and carries rule and execution ids; the item audit records the executor.
- Main flow: 1. Execution queued. 2. The dispatch consumer re-authorizes the executor. 3. The Work Management public action moves the item. 4. Step recorded.
- No-op / rejection / concurrency / retry: an item already in the group is a semantic no-op (step succeeds, no new fact); an executor who lost permission stops the rule with a reason; retry uses the stable operation id.
- UI states: action picker; log step.
- Rules: automation.md §36 AUT-012, §61.2 AUT-020, §77 AUT-025; AIREQ025, AIREQ048, AIREQ051.
- Acceptance: Given a rule moving to Done, When triggered, Then the item is in Done and its audit shows the executor.
- Evidence: BE `AutomationMoveItemDispatchConsumer`, `AutomationMoveItemUseCase`, `WorkItemActionAdapter` · FE FE-BS · Design `Final-Automation` · Tests T-AI `AutomationMoveItemExecutorCompositionIntegrationTests`, T-AA `AutomationExecutorIdentityTests` · Real e2e E2E-AUT
- State: DONE — Line 1: Integration `AutomationMoveItemExecutorCompositionIntegrationTests` (the move runs as the bound executor and the audit names them), Application `AutomationExecutorIdentityTests`, `AutomationBoardScopeAuthorityTests` (a board rule's group must be on its board). Line 2: web `workspace-rules-create` (Move the item to a group in the action picker, ordered with other actions). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-D02 Change the item status
- Capability: AUT-004 Action model
- Actors and permission: executor with edit permission on the item.
- Preconditions: option `optionId` exists on the board.
- Input: `optionId`.
- Output: status changed through the Work Management public action; the fact names executor and rule.
- Main flow: as D01 with `ChangeStatusAsync`.
- No-op / rejection / concurrency / retry: the same status is a no-op; an archived option fails the step as terminal (see UC-AUT-D10).
- UI states: action picker "Status"; log.
- Rules: automation.md §36, §45; AIREQ025, AIREQ051.
- Acceptance: Given a rule setting status Doing, When run, Then the item has Doing.
- Evidence: BE `IWorkActionPort.ChangeStatusAsync` · FE FE-BS, FE-WA `toAction` · Design `Final-Automation` · Tests T-AI `AutomationWorkActionChainIntegrationTests` · Real e2e E2E-AUT
- State: DONE — Line 1: Integration `AutomationWorkActionChainIntegrationTests` (status set through the Work Management action as the executor), Application `AutomationFailureClassTests` (an archived option fails the step as terminal, `target_gone`). Line 2: web `workspace-rules-create`, `workspace-rules-edit` (Change its status). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-D03 Assign a person
- Capability: AUT-004 Action model
- Actors and permission: executor with permission to assign on the item.
- Preconditions: the person is an active workspace member.
- Input: `userId`.
- Output: person added as assignee.
- Main flow: as D01 with `AssignMemberAsync`.
- No-op / rejection / concurrency / retry: already assigned is a no-op; a person who left fails the step as terminal; an assignee fact from this action can trigger B03 within chain limits (G03).
- UI states: action picker "Person"; log.
- Rules: automation.md §45; AIREQ051.
- Acceptance: Given a rule assigning Hoa, When run, Then Hoa is assignee once even after a retry.
- Evidence: BE `IWorkActionPort.AssignMemberAsync` · FE FE-BS · Design `Final-Automation` · Tests T-AI `AutomationWorkActionChainIntegrationTests` · Real e2e E2E-AUT
- State: DONE — Line 1: Integration `AutomationWorkActionChainIntegrationTests`, Application `AutomationMultiActionTests` (`ARedelivery_ResumesAfterTheActionsThatAlreadySucceeded`, each action has its own operation id so a retry assigns once), `AutomationFailureClassTests` (a person who left fails the step as terminal). Line 2: web `workspace-rules-create`, `workspace-rules-edit` (Assign a person). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-D04 Set a field value
- Capability: AUT-004 Action model
- Actors and permission: executor with edit permission on the item.
- Preconditions: field exists and is not archived; the value is valid for its type.
- Input: `fieldId`, `value` (JSON).
- Output: field value written through Work Management.
- Main flow: as D01 with `SetFieldValueAsync`.
- No-op / rejection / concurrency / retry: an equal value is a no-op; a type mismatch fails as terminal.
- UI states: action picker "Field"; log.
- Rules: automation.md §37, §38 AUT-013; AIREQ025.
- Acceptance: Given a rule setting a date field to today, When run, Then the item shows the date.
- Evidence: BE `IWorkActionPort.SetFieldValueAsync`, `EnsureFieldValueAsync` · FE FE-BS (value sent as a string) · Design `Final-Automation` · Tests T-AI `AutomationWorkActionChainIntegrationTests` · Real e2e none
- State: DONE — Line 1: Domain `AutomationFieldValueEncodingTests` (13 cases: the encoding the editor sends is accepted by Text, Number, Checkbox and Date fields and a value of another kind is refused), the save check `EnsureFieldValueAsync` runs the same validator, Integration `AutomationWorkActionChainIntegrationTests` (field write as the executor). Line 2: the editor no longer guesses the kind from how the text looks (a text field set to 007 was stored as 7): the field's type decides, and the action offers text, number, date and checkbox fields, each with its own input (number and date inputs, a checked or unchecked choice) and is not complete until the value parses (web `workspace-rules-typed-values`, state `workspace-automations-api.unit.test.ts` 5 of 5, mock `workspace-automations.unit.test.ts`). A stored value is read back with the kind its JSON type tells. Not offered: option and relation fields, and "today" as a moving value (a date is a fixed day). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-D05 Notify a member or send an email
- Capability: AUT-004 Action model
- Actors and permission: executor; the recipient must be an active member who can see the board.
- Preconditions: recipient valid.
- Input: `userId`, message (or subject and body).
- Output: a Collaboration notification or an email through `IAutomationMessagePort`.
- Main flow: the execution step calls the message port.
- No-op / rejection / concurrency / retry: a technical retry never sends a second notification for one logical outcome (automation.md §91).
- UI states: action picker "Notify"; log.
- Rules: automation.md §44; AIREQ051.
- Acceptance: Given a rule notifying Hoa, When run twice for one fact, Then Hoa gets one notification.
- Evidence: BE `AutomationMessageAdapter`, `IAutomationMessagePort` · FE FE-BS, FE-WA `toAction` · Design `Final-Automation` · Tests T-AA `AutomationMultiActionTests`, T-AI `AutomationWorkActionChainIntegrationTests` · Real e2e E2E-AUT (the third action of the spec is a notification)
- State: DONE — Line 1: Application `AutomationMultiActionTests` (`RunsEveryActionInOrder_OnTheTriggeringItem_AndRecordsEachStep` sends the notification once, a redelivery resumes after the steps that succeeded so none is sent twice), Integration `AutomationWorkActionChainIntegrationTests`. Line 2: web `workspace-rules-create`, `workspace-rules-edit` (Notify a person, Send an email). The email delivery provider is not proven in a real run (no provider in the dev stack). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-D06 Run up to five actions in order
- Capability: AUT-004 Action model
- Actors and permission: as A01.
- Preconditions: each action valid.
- Input: an ordered list of 1 to 5 actions; no branching.
- Output: one execution with one step per action, run in order.
- Main flow: steps run sequentially, each recorded.
- No-op / rejection / concurrency / retry: Lead decision (2026-10-30): a failed step stops the execution; later steps do not run and show as Not run; earlier successful steps are kept (no rollback; compensation is a new action, automation.md §53). Manual rerun of the failed step is I03.
- UI states: action builder with Action 1..N; log with steps.
- Rules: automation.md §39, §40 AUT-014, §52, §53; AIREQ026, AIREQ031.
- Acceptance: Given three actions where step 2 fails, Then step 1 is Succeeded, step 2 Failed, step 3 Not run.
- Evidence: BE `AutomationExecutionStep`, `AutomationExecutionProgress` · FE FE-BS `automation-flow.tsx` · Design `Final-Automation` · Tests T-AA `AutomationMultiActionTests` · Real e2e E2E-AUT
- State: DONE — Line 1: Application `AutomationRuleEditAndListTests` (`AFailedRunShowsTheStepsItNeverReachedAsNotRun_AndKeepsTheEarlierOnes`: succeeded, failed, not run; a succeeded or skipped run adds none; a cancelled run shows every action as not run), `AutomationMultiActionTests` (`ARejectedAction_FailsTheExecution_AndLaterActionsDoNotRun`). The not-run steps come from the version the run froze. Line 2: web `workspace-rules-runs` (Done, Failed and Not run, with the not-run action named). OpenAPI and the generated client are unchanged (the step status is a string). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-D07 Create an item
- Capability: AUT-004 Action model
- Actors and permission: executor with create permission on the target board.
- Preconditions: target board and fields valid.
- Input: title, group, field values.
- Output: a new item created through Work Management.
- Main flow: as D01.
- No-op / rejection / concurrency / retry: a retry must not create a second item: the operation id is the dedupe key.
- UI states: action picker.
- Rules: automation.md §45; AIREQ025 (action vocabulary matches an executor).
- Acceptance: Given a CreateItem rule, When retried, Then one item exists.
- Evidence: BE validator `CreateItem` only; no executor · FE none (`toAction` returns null) · Design none · Tests T-AD `AutomationActionValidatorTests` · Real e2e none
- State: DONE — Line 1: the assembler already refused an action with no executor; it now answers the stable code `Automation_Action_NotRunnable` (also for `SlackMessage`), and the editor tells it beside the actions (`action-unavailable`). Application `AutomationRunnableVocabularyTests`. Decision: the create-item executor is not built here: it needs a Work Management port, a title and field values the editor has no picker for, and a duplicate-safe operation id; refusing is the lead decision. Not run in this lane: real e2e.

### UC-AUT-D08 Call an n8n webhook
- Capability: AUT-004 Action model
- Actors and permission: ManageIntegrations on create and enable (workspace path); board Managers cannot create or edit it.
- Preconditions: a valid n8n webhook path; no reusable secret in the rule (AUT-029).
- Input: `webhookPath`.
- Output: a durable dispatch to n8n with a claim, outcome evidence and retry or unknown-outcome state.
- Main flow: execution queued; `N8nDispatchConsumer` claims, calls n8n outside the database transaction, settles.
- No-op / rejection / concurrency / retry: an unknown outcome is not re-fired (H05); a retryable failure re-queues with an attempt count; a duplicate delivery sees the claim.
- UI states: none built.
- Rules: automation.md §42, §43 AUT-015, §84.1; integrations.md §77.1 INT-027; AIREQ071 to AIREQ074.
- Acceptance: Given a Webhook rule, When an item is created, Then n8n receives one call with a stable operation identity.
- Evidence: BE `N8nDispatchConsumer`, `N8nDispatchUseCase`, `N8nClient` · FE none (DEF-14) · Design none · Tests T-AI `N8nDispatchRuntimeChainIntegrationTests`, `AutomationN8nDurabilityIntegrationTests`, `backend/tests/Notrelix.Integration.Tests/Extensibility/N8nAutomationTests.cs` · Real e2e none
- State: DONE — the authoring path is the workspace Automation page (UC-AUT-K07): an Owner or Admin makes a rule of the whole workspace that calls an n8n webhook (path checked in the form, a secret refused beside the field, made off), turns it on, and reads its run history there. Web `workspace-automations-page.interaction.component.test.tsx`; mock `workspace-automations.unit.test.ts` (a workspace rule that calls a webhook is created, listed and switched). The backend evidence is unchanged. Not run in this lane: real e2e.

### UC-AUT-D09 Send a Slack message
- Capability: AUT-004 Action model
- Actors and permission: ManageIntegrations; the Slack connection owner.
- Preconditions: an active Slack connection (UC-INT-C02); channel chosen.
- Input: channel, message text.
- Output: a Slack message sent through an Integrations outbound operation (UC-INT-F03).
- Main flow: the execution step calls the Integrations operation contract; Automation holds no Slack client.
- No-op / rejection / concurrency / retry: a connection that needs reauthorization skips the step with its reason; nothing is held (automation.md §42; I03, owner decision 2026-12-13).
- UI states: action picker; held-for-reauthorization log state.
- Rules: automation.md §42, §43 AUT-015; AIREQ065; Lead decision (2026-10-30): not released until UC-INT-F03 exists.
- Acceptance: Given a Slack rule, When run, Then one message is posted and a retry posts none.
- State: DONE — backend built: a single-action SlackMessage rule is runnable (the evaluator dispatches it on the Automation dispatch protocol, the send goes through the Integrations operation UC-INT-F03, and a skipped send ends the run as Skipped, not Failed). Save refuses a missing connectionId, channel or text, and a connection that is not in the workspace, not Active, not Slack or without chat:write (`AutomationExecutorAuthority`, `AutomationSlackConnectionCheck`). Tests: Domain `AutomationActionValidatorTests`, Application `AutomationRunnableVocabularyTests`, `AutomationSlackDispatchTests`. Editor: the new-rule form of the workspace Automation page grows in place when the action is Send a Slack message: a connection picker that lists only the workspace's Slack connections that are Active (read with `Integrations.Connections.List`, which Owner and Admin hold; a name only, never a token or a grant), a channel (ID or name, an optional #) and a message of up to 3000 characters, checked in the form before anything is sent; with no usable connection the form says so and links to Integrations, and a connections read that is loading or failed is drawn. The rule writes `{connectionId, channel, text}` as its one action, so `AutomationConnectionUsageAdapter` finds it: the connection's Used by tab, runs-as box and disconnect impact count it (`ASlackRuleAsTheEditorWritesIt_UsesItsConnection`). The server's refusals now carry their own stable codes (`Automation_Action_SlackConnectionNotFound`, `...NotActive`, `...Expired`, `...NotGranted`, and `Automation_ActionValidator_InvalidSlackMessageJson` for the channel or message) and the form tells each beside the connection or the channel with what was typed kept (`AutomationSlackConnectionRefusalTests`; web and mock tests for all of them). Creating a Slack rule needs ManageIntegrations in addition to ManageAutomation, as a webhook rule does (it was only asked when the rule was edited or turned on). The mock backend refuses what the server refuses. The held step reads in the run history: see UC-INT-F03. Not run in this lane: real e2e (no live Slack), Storybook screenshot and box-tree diff of the form.
- Evidence: BE validator and `AutomationActionKinds` only · FE none · Design `Final-Integrations` (Teams example) · Tests T-AD `AutomationActionValidatorTests` · Real e2e none

### UC-AUT-D10 A deleted or archived target blocks enable or fails the step
- Capability: AUT-004 Action model
- Actors and permission: the actor enabling; the system at run time.
- Preconditions: a rule references a field, option, group, board or person that was archived or deleted.
- Input: rule configuration.
- Output: enable is blocked with the named reference; at run time the step fails as terminal with a visible reason; nothing is retargeted.
- Main flow: server check on enable and on each run (the save in A04 also checks).
- No-op / rejection / concurrency / retry: other steps that do not depend on the missing target keep their own state.
- UI states: blocked-enable message "field Ngày bàn giao archived" with Restore field and Choose another field.
- Rules: automation.md §101, §102 AUT-034, §104; AIREQ048.
- Acceptance: Given a rule step writing field F, When F is archived and the Manager enables, Then enable is rejected naming F.
- Evidence: BE `AutomationExecutorAuthority.FindBrokenReferencesAsync`, `SetAutomationRuleEnabledCommandHandler` · FE `automation-editor.tsx` (broken-reference list) · Design `Final-Automation` · Tests T-AA `AutomationBrokenReferenceTests`, `AutomationBoardScopeAuthorityTests`; FE-BS `board-automation.interaction.component.test.tsx` · Real e2e none
- State: DONE — Line 1: enable checks every action, condition and the trigger group and refuses with `Automation_Rule_BrokenReference` listing kind, id and field (Application `AutomationBrokenReferenceTests`); a target that is gone at run time fails the step as terminal with `target_gone` and the step's own reason (`AutomationFailureClassTests`, `GoneTarget_FailsAsTargetGone_AndIsNotRetried`); the save path already refuses a missing target through the executor-authority check, and nothing is retargeted. Line 2: the rules list names each broken target ("Action 2 points at an archived or deleted field") and says to edit the rule (web `workspace-rules-broken`, en and vi). Note: the notice has no inline Restore field button; a deleted field is restored in the board's Deleted fields. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

## Capability E. Enable and disable lifecycle

### UC-AUT-E01 Enable a rule
- Capability: AUT-005 Enable/disable lifecycle
- Actors and permission: board Manager (ManageBoard); on the workspace path Owner and Admin with ManageIntegrations too. The board path refuses a rule with an integration action.
- Preconditions: rule is Draft or Disabled and valid; the executor holds the action permission now; a legacy rule with no executor cannot be enabled.
- Input: `isEnabled=true`, `boardId`, `expectedVersion` (the rule `version` read; required) and an `Idempotency-Key`.
- Output: Active, disabled reason cleared, version +1.
- Main flow: PATCH enabled; the server re-validates (AUT-002) and checks the executor.
- No-op / rejection / concurrency / retry: already Active is a no-op with no version bump; invalid or unauthorized is rejected with the reason; a stale version is rejected with 412; a retry carries an idempotency key and replays the first result.
- UI states: switch, pending, validation error, conflict, permission denied.
- Rules: automation.md §9 to §12, §10 AUT-003, §61.2; AIREQ011.
- Acceptance: Given a valid Draft, When enabled, Then the next matching fact runs it. Given an executor who lost access, Then enable is rejected.
- Evidence: BE PATCH `/api/v1/workspaces/{workspaceId}/automations/{automationId}/enabled` (Automation.Rules.SetEnabled) · FE FE-BS, FE-WA `setEnabled` · Design `Final-Automation` · Tests T-AD `AutomationRuleActivationInvariantTests`, T-AA `AutomationPermissionMarkerTests` · Real e2e E2E-AUT
- State: DONE — Built and run: the switch quotes the rule `version` it read (`expectedVersion`, required; a stale one is a 412 `automation.rule.version-conflict` and nothing changes) and carries an `Idempotency-Key` (a retry replays the first result); enabling an Active rule is a no-op with no version bump and no second plan slot. Run: Application `AutomationRuleSwitchVersionTests`; Integration `CreateAutomationRulePipelineTests.Switch_QuotesTheRuleVersion_ARetryReplaysTheFirstResult_AndANoOpKeepsTheVersion` and `BillingCapacityFlowIntegrationTests` (enable retried under one key takes one slot) on Postgres; FE `setEnabled` sends version and key, a 412 shows the conflict notice and re-reads the list (`workspace-rules-conflict`, mock `workspace-automations.unit.test.ts`). Executor re-check on enable and the broken-reference refusal are unchanged (D10).

### UC-AUT-E02 Disable a rule
- Capability: AUT-005 Enable/disable lifecycle
- Actors and permission: ManageBoard or ManageWorkspaceSettings only (kill switch; ManageIntegrations is not needed).
- Preconditions: rule exists.
- Input: `isEnabled=false`.
- Output: Disabled; no new executions; running ones finish; history kept; the confirmation names the next run that will not happen.
- Main flow: PATCH enabled false.
- No-op / rejection / concurrency / retry: already Disabled is a no-op.
- UI states: switch, destructive confirmation ("Tắt quy tắc?"), pending.
- Rules: automation.md §10 AUT-003; AIREQ012.
- Acceptance: Given an Active rule, When disabled, Then a later fact makes no execution and old runs stay readable.
- Evidence: BE same route as E01 · FE FE-BS · Design `Final-M-Automation` · Tests T-AD `AutomationRuleLifecycleTests` · Real e2e E2E-AUT
- State: DONE — Built and run: as E01 for version, key and no-op; turning a running rule off asks first and says no later event starts it and that runs already started finish (`workspace-rules-turn-off`, en and vi); the evaluator loads Active rules only, so a later fact makes no execution (`AutomationEngineLifecycleIntegrationTests.AFact_StartsOnlyTheRules...`, a Disabled rule gets none) and the run history stays readable. Needs ManageBoard or ManageWorkspaceSettings only (`AutomationPermissionMarkerTests`).

### UC-AUT-E03 A rule stops when its runner loses access
- Capability: AUT-005 Enable/disable lifecycle
- Actors and permission: system reacting to Workspaces facts.
- Preconditions: Active rule whose executor is removed, suspended, demoted, or can no longer see or act on the target.
- Input: facts `workspace.member.removed`, `.suspended`, `.role-changed`; or a failed authority check at run.
- Output: rule Disabled with a recorded reason, shown in the list; it stays Disabled until someone enables it (the re-check clears the reason); re-activating the executor does not re-enable it.
- Main flow: consumers disable; the list shows `disabledReason`.
- No-op / rejection / concurrency / retry: a duplicate fact is a no-op.
- UI states: "Hồ Quang Minh không còn quyền", "Đổi người chạy rồi bật lại".
- Rules: automation.md §61.2 AUT-020, §62; AIREQ049, AIREQ050.
- Acceptance: Given an Active rule run by Minh, When Minh is removed, Then the rule is Disabled with a reason.
- Evidence: BE `WorkspaceMemberRemovedAutomationConsumer` and siblings, `AutomationExecutorLifecycle` · FE FE-BS (reason text) · Design `Final-M-Automation` · Tests T-AA `AutomationExecutorIdentityTests` · Real e2e none
- State: DONE — Built and run: Integration `AutomationEngineLifecycleIntegrationTests.MemberStandingFacts_StopOnlyThatRunnersActiveRules_WithTheReason_AndRedeliveryChangesNothing` (production consumers, Postgres, app and worker logins): a removed or suspended runner, or a demotion, stops that runner's Active rules of that workspace with the stored reason; a promotion changes nothing; a redelivered fact changes nothing; another person's rule, the same person's rule in another workspace and a rule a person switched off are untouched. The board rule list (WorkspaceRulesSection) shows the reason in the person's language with the next step (`workspace-rules-reason-known`, en and vi); nothing re-enables a rule when the person comes back.

### UC-AUT-E04 Change the person a rule runs as
- Capability: AUT-005 Enable/disable lifecycle
- Actors and permission: a board Manager picks a person who can edit the board; a workspace Admin may take over.
- Preconditions: the new runner holds the action permissions now.
- Input: runner user id, expected version.
- Output: executor changed; version +1; the change recorded.
- Main flow: today saving an edit makes the editor the executor (A04); there is no direct command.
- No-op / rejection / concurrency / retry: the same runner is a no-op.
- UI states: "Chạy với quyền của … Đổi người chạy".
- Rules: automation.md §61.2; owner decision 44 (OD6); AIREQ049.
- Acceptance: Given a Disabled rule, When a Manager sets runner Phúc who can edit, Then enable succeeds as Phúc.
- Evidence: BE PUT `/api/v1/workspaces/{workspaceId}/automations/{automationId}/runner` (Automation.Rules.SetRunner), `SetAutomationRuleRunnerCommandHandler`, `AutomationRule.ChangeRunner` · FE `workspace-rule-tools.tsx` (`RunnerForm`) · Design `Final-Automation` · Tests T-AA `AutomationRunnerAndCheckTests`, T-AI `CreateAutomationRulePipelineTests` · Real e2e none
- State: DONE — Line 1: PUT `/api/v1/workspaces/{workspaceId}/automations/{automationId}/runner` (`Automation.Rules.SetRunner`, `SetAutomationRuleRunnerCommand`, `AutomationRule.ChangeRunner`) names the person a rule runs as without editing its definition: the new runner must hold every action's permission on its targets now (`AutomationExecutorAuthority.EnsureRuleAsync`, the proof an edit asks of its editor), the change is configuration version +1 and raises the configuration-changed fact, the current runner is a no-op, a stale expected version is 412, a rule of another board or a deleted rule is NotFound, and the board path never touches a rule with an integration action. Application `AutomationRunnerAndCheckTests` (13 cases: new runner and version, same runner, stale version, runner who cannot edit, wrong board, deleted rule, integration action, permission markers); Integration `CreateAutomationRulePipelineTests` (a Member, a Guest and another workspace's owner are refused through the real pipeline; an owner naming the current runner keeps version 1). Line 2: each rule card has a Change who it runs as control that grows a person picker in place, with the refused (person cannot run it), conflict, gone and failed states, and the list shows the new runner after the save (web `workspace-rules-runner`, en and vi; API unit test `names the runner of a rule at the version it read`). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-E05 A rule stops after repeated failures
- Capability: AUT-005 Enable/disable lifecycle
- Actors and permission: system.
- Preconditions: the 5 latest finished executions since the rule was last enabled or edited all failed (`ConsecutiveFailureLimit`).
- Input: execution outcomes.
- Output: rule Disabled with reason "repeated failures"; skips do not count.
- Main flow: the evaluator checks before starting an execution.
- No-op / rejection / concurrency / retry: enabling again resets the window.
- UI states: reason in the list.
- Rules: automation.md §71; AIREQ116.
- Acceptance: Given 5 failed runs, When the next fact arrives, Then the rule is Disabled with the reason.
- Evidence: BE `AutomationGuardOptions`, `AutomationRule.DisableAutomatically`, `N8nAutomationRuleEvaluator` · FE FE-BS (reason text only) · Design none · Tests T-AA `AutomationRuleEvaluatorGuardTests` · Real e2e none
- State: DONE — Built and run: on the fifth consecutive failure the evaluator disables the rule with the reason and tells the runner in-app (`IAutomationMessagePort.NotifyMemberAsync`, one notice per rule version, naming the item whose fact tripped it). Integration `AutomationEngineLifecycleIntegrationTests.FiveFailedRuns_StopTheRule_AndTheRunnerIsToldOnce_EvenWhenTheFactIsDeliveredTwice`; Application `TrippedRule_TellsTheRunnerOnce_AboutTheItemThatTrippedIt`, window tests in `AutomationRuleEvaluatorGuardTests` (enabling or editing resets the window, skips do not count); FE shows the reason in the list.

### UC-AUT-E06 Pause and resume rules with the board
- Capability: AUT-005 Enable/disable lifecycle
- Actors and permission: system on board archive and unarchive.
- Preconditions: board archived or restored.
- Input: board fact.
- Output: the board's Active rules are paused with reason "board archived" and resumed on unarchive; rules a person disabled stay disabled.
- Main flow: consumer on the board archived and unarchived facts.
- No-op / rejection / concurrency / retry: a duplicate fact is a no-op.
- UI states: reason text.
- Rules: automation.md §101; owner decision (board archive pauses rules and integration sync).
- Acceptance: Given an Active rule, When the board is archived and later restored, Then it did not run in between and is Active again.
- Evidence: BE `AutomationBoardLifecycle` (pause and resume), `BoardArchivedAutomationConsumer` and `BoardUnarchivedAutomationConsumer` (`board.archived` and `board.unarchived`), `AutomationRule.ResumeAfterBoardRestore` · FE `automation-disabled-reason.ts` (`boardArchived`, en and vi) · Design none · Tests T-AA `AutomationBoardLifecycleTests` (runner revoked while archived stays off with the runner reason; target deleted or rule invalid while archived stays off; healthy rule resumes), `AutomationRuleStandingTests`, T-AD `AutomationBoardPauseTests`, Integration `ScheduledRuleWorkerIntegrationTests.ABoardArchive_PausesItsActiveRules_AndUnarchiveResumesOnlyThose` (archive delivered twice, unarchive resumes only the paused rule) · Real e2e none
- State: DONE — Line 1: the archived board pauses its Active rules with the reason `AutomationRule.BoardArchivedReason`; a redelivered archive changes nothing; the unarchived board resumes exactly those rules, while a rule a person disabled, the circuit breaker stopped, or that was removed meanwhile stays stopped (Application `AutomationBoardLifecycleTests`, Domain `AutomationBoardPauseTests`, Integration above). Line 2: the rule card words the reason in the person's language instead of the backend sentence (web `automation-disabled-reason.unit.test.ts`, en and vi `boardArchived`). Unarchive runs the enable checks first (`AutomationRuleStanding`: rule validates, runner exists, every target still reachable); a rule that fails them, or whose runner was revoked while the board was archived, keeps its own stop reason and never resumes on a later unarchive. Decision: the record of which rules the system paused is the reason on the rule itself, so no new column. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-E07 Check a rule before enabling it
- Capability: AUT-005 Enable/disable lifecycle
- Actors and permission: as E01.
- Preconditions: rule saved.
- Input: rule id.
- Output: a list of checks: trigger valid, fields exist, recipients can see the board, runner still has permission; blocking and non-blocking items (for example a connection needing reauthorization).
- Main flow: "Kiểm tra cấu hình" calls a read-only check; Enable repeats it on the server.
- No-op / rejection / concurrency / retry: the check never changes data; the server check on enable is the authority (AUT-002).
- UI states: loading, blocking, warning, all clear.
- Rules: automation.md §7 AUT-002; AIREQ011, AIREQ095 (frontend validation is never canonical).
- Acceptance: Given a rule with an archived field, When checked, Then the field is listed as blocking and enable stays refused.
- Evidence: BE GET `/api/v1/workspaces/{workspaceId}/automations/{automationId}/check` (Automation.Rules.Check), `CheckAutomationRuleQueryHandler` · FE `workspace-rule-tools.tsx` (`RuleCheck`) · Design `Final-Automation` · Tests T-AA `AutomationRunnerAndCheckTests`, T-AI `CreateAutomationRulePipelineTests` · Real e2e none
- State: DONE — Line 1: GET `/api/v1/workspaces/{workspaceId}/automations/{automationId}/check` (`Automation.Rules.Check`, `CheckAutomationRuleQuery`) is read-only and lists what would refuse the turn-on: an invalid definition, no runner, a runner who lost access, and every archived or deleted target with its kind, id and place (`AutomationExecutorAuthority.FindBrokenReferencesAsync`, the same check the enable handler runs, which stays the authority). Authorization is the list's (ManageBoard on the named board, otherwise ManageAutomation), a rule of another board or a deleted rule is NotFound. Application `AutomationRunnerAndCheckTests` (every broken target listed and nothing changed, healthy rule all clear, runner lost access, wrong board); Integration `CreateAutomationRulePipelineTests` (a Member, a Guest and another workspace's owner are refused; an owner checks a healthy rule). Line 2: each rule card has a Check control that grows the result in place with loading, the blocking findings, all clear, forbidden, gone and an error with retry (web `workspace-rules-check`, en and vi; API unit test `reads the findings of a check`). Decision: the check has no non-blocking findings yet, because nothing non-blocking exists to report (a connection that needs reauthorization is UC-INT-C04); the contract carries a `warning` severity for it. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

## Capability F. Source-event subscription and matching

### UC-AUT-F01 One fact starts each matching rule once
- Capability: AUT-006 Source-event subscription/matching
- Actors and permission: system.
- Preconditions: Active rules of the fact's workspace.
- Input: a completed Work Management fact delivered by the outbox.
- Output: one execution per matching rule; identity from rule and source event id.
- Main flow: the consumer loads Active rules, filters by trigger type and filter, then conditions, creates executions.
- No-op / rejection / concurrency / retry: a redelivered or concurrent duplicate fact creates no second execution (AUT-009, AUT-024); the source transaction never runs automation inline (AUT-006).
- UI states: none.
- Rules: automation.md §18 AUT-006, §28 AUT-009, §75 AUT-024; AIREQ027, AIREQ028, AIREQ047.
- Acceptance: Given a fact delivered twice, Then exactly one execution exists for the rule.
- Evidence: BE `N8nAutomationRuleEvaluator`, `AutomationConsumerDefinitions` · FE none · Design none · Tests T-AI `AutomationWorkEventRuntimeChainIntegrationTests`, `AutomationTriggerMatrixIntegrationTests` · Real e2e E2E-AUT (trigger to action)
- State: DONE — Built and run: unique index `ux_automation_executions_rule_trigger` is in the baseline migration (`20260702093805_SchemaBaseline`); Integration `AutomationEngineLifecycleIntegrationTests.AFact_StartsOnlyTheRules...OncePerRule` (a fact delivered twice starts each matching rule once, the second claim observed at the dedup filter), `AutomationWorkEventRuntimeChainIntegrationTests`, `AutomationN8nDurabilityIntegrationTests.DuplicateSameSourceTrigger_DatabaseUniqueness_AllowsOnlyOneExecution`. The source transaction never runs automation inline: the consumer does, after the outbox.

### UC-AUT-F02 Filter by group on the trigger
- Capability: AUT-006 Source-event subscription/matching
- Actors and permission: as A01.
- Preconditions: the group is on the rule's board.
- Input: trigger configuration `groupId`.
- Output: only facts for that group match.
- Main flow: `AutomationTriggerFilter` compares.
- No-op / rejection / concurrency / retry: a filter group of another board is rejected at save.
- UI states: group picker.
- Rules: automation.md §19; AIREQ018.
- Acceptance: Given filter Done, When an item moves to Doing, Then no execution.
- Evidence: BE `AutomationTriggerFilter`, `IWorkActionPort.EnsureBoardGroupAsync` · FE FE-BS · Design `Final-Automation` · Tests T-AA `AutomationBoardScopeTests` · Real e2e E2E-AUT
- State: DONE — Built and run: Integration `AutomationEngineLifecycleIntegrationTests.AFact_StartsOnlyTheRules...OncePerRule` (a rule filtered on the target group or the origin group starts only for that move; a rule naming another group starts nothing); a group of another board is refused at save (`AutomationBoardScopeTests`); the group picker is in the rule editor.

### UC-AUT-F03 A fact from another workspace never matches
- Capability: AUT-006 Source-event subscription/matching
- Actors and permission: system.
- Preconditions: rules in two workspaces.
- Input: a fact of workspace W1.
- Output: only W1 rules are loaded and may run (tenant context restored on the consumer).
- Main flow: tenant consume filter and RLS.
- No-op / rejection / concurrency / retry: a fact with a missing tenant is rejected.
- UI states: none.
- Rules: automation.md §62; RULE.md tenant invariants; AIREQ104.
- Acceptance: Given the same group id value in two workspaces, When a W1 fact arrives, Then W2 rules do not run.
- Evidence: BE `TenantContextConsumeFilter`, `AutomationRuleConfiguration` (RLS), `N8nAutomationRuleEvaluator` (rule load filter) · FE none · Design none · Tests T-AA `AutomationBoardScopeAuthorityTests`; Rls `backend/tests/Notrelix.Integration.Tests/Rls/AutomationTenantIsolationTests.cs` · Real e2e none
- State: DONE — Built and run: Integration `AutomationEngineLifecycleIntegrationTests.AFact_StartsOnlyTheRules...OncePerRule` (a rule of another workspace with the same group id value never runs for the fact, through the real consumer and tenant filter) and `Rls/AutomationTenantIsolationTests` (application login: reads, updates, deletes and inserts across workspaces return nothing or are denied).

## Capability G. Execution creation

### UC-AUT-G01 Each execution freezes the rule version
- Capability: AUT-007 Execution creation
- Actors and permission: system.
- Preconditions: a matching fact and an Active rule.
- Input: rule configuration at that moment.
- Output: an execution with the rule version and a configuration snapshot; it finishes on that snapshot.
- Main flow: the evaluator creates the execution in the same transaction as the intent.
- No-op / rejection / concurrency / retry: later edits never change a running execution.
- UI states: run row "phiên bản N".
- Rules: automation.md §13 AUT-004, §48 AUT-016; AIREQ014, AIREQ029.
- Acceptance: Given a run on version 1, When version 2 is saved mid-run, Then the run records version 1.
- Evidence: BE `AutomationExecution.RuleVersion`, `AutomationRuleSnapshot` · FE FE-BS `automation-log.tsx` · Design `Final-Automation` · Tests T-AD `AutomationExecutionVersionTests`, T-AI `CreateAutomationRulePipelineTests` · Real e2e E2E-AUT
- State: DONE — Line 1: Domain `AutomationExecutionVersionTests`; Application `AutomationMultiActionTests.AnEditedRule_DoesNotChangeAnExecutionThatStartedOnTheOldVersion` and `AutomationRuleEditAndListTests` (an edit is version plus one and started runs keep theirs); skipped runs freeze the version too. Line 2: web `workspace-rules-runs` and `workspace-rules-skip-reasons` show the version on every run row. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-G02 The runner is re-checked on every execution
- Capability: AUT-007 Execution creation
- Actors and permission: system as executor.
- Preconditions: Active rule.
- Input: executor id, action, target.
- Output: the action runs as the executor only if they still hold the permission and active membership; otherwise the rule is Disabled with a reason and nothing is changed.
- Main flow: authority check immediately before each action; the trigger actor is never the principal.
- No-op / rejection / concurrency / retry: no cached allow is reused.
- UI states: reason in the list.
- Rules: automation.md §60, §61, §62 AUT-020; AIREQ048 to AIREQ050.
- Acceptance: Given an executor demoted to Viewer, When the next fact arrives, Then nothing moves and the rule is Disabled.
- Evidence: BE `AutomationExecutorAuthority.cs` · FE none · Design `Final-Automation` · Tests T-AA `AutomationExecutorIdentityTests.cs`, T-AI `AutomationMoveItemExecutorCompositionIntegrationTests.cs` · Real e2e none
- State: DONE — Line 1: Application `AutomationExecutorIdentityTests` (runs as the executor, never the trigger actor; an executor who lost the permission or the target turns the rule off with a reason and changes nothing; removed, suspended and demoted members turn their rules off, a promotion does not); Integration `AutomationMoveItemExecutorCompositionIntegrationTests` (real chain: `MoveItemComposition_RunsAsTheExecutor_NotAsTheTriggerActor`, `..._ExecutorLosesBoardAccess_DisablesTheRule...`, `ExecutorRemoved_...`, `ExecutorSuspended_...`, `ExecutorDemoted_DisablesTheRule_ButAPromotionDoesNot`), run on real Postgres. Line 2: web `workspace-rules` and `workspace-rules-reason-known` (the reason the system gave is worded in the list) and `workspace-rules-runs-as` (the rule card names the person it runs as). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-G03 Chains and runaway rules are bounded
- Capability: AUT-007 Execution creation
- Actors and permission: system.
- Preconditions: a fact caused by an execution's action.
- Input: causation chain, execution rate.
- Output: a chain deeper than 3 hops does not start; a rule starting more than 60 executions in 60 seconds stops starting new ones.
- Main flow: the evaluator reads ancestry and the window.
- No-op / rejection / concurrency / retry: a self-trigger by the rule's own action is stopped by depth.
- UI states: the log notes the stop (not built).
- Rules: automation.md §66 to §71 AUT-022; AIREQ037, AIREQ116.
- Acceptance: Given two rules that move an item back and forth, Then the chain stops at depth 3.
- Evidence: BE `AutomationGuardOptions`, `N8nAutomationRuleEvaluator` · FE none · Design none · Tests T-AA `AutomationRuleEvaluatorGuardTests` · Real e2e none
- State: DONE — Line 1: Application `AutomationRuleEvaluatorGuardTests` (a chain deeper than the cap, or caused by the rule's own run, does not start and now keeps one Skipped run `automation.chain-stopped`; a rule past its window allowance is throttled and keeps one Skipped run `automation.rate-limited` per window so a runaway cannot fill its history; neither counts as a failure), Integration `AutomationTriggerMatrixIntegrationTests.FactCausedByTheRulesOwnExecution_DoesNotRetrigger_OnRealPostgres`. Line 2: web `workspace-rules-skip-reasons` words both stops in the run log. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-G04 Concurrent claims never duplicate work
- Capability: AUT-007 Execution creation
- Actors and permission: system.
- Preconditions: two workers receive the same execution intent.
- Input: execution id.
- Output: one worker claims and acts; the other sees the claim.
- Main flow: a durable claim before the provider or target effect.
- No-op / rejection / concurrency / retry: a stale claim is recovered under a governed procedure, not by blind re-fire (AIREQ072, AIREQ073).
- UI states: none.
- Rules: automation.md §74, §75 AUT-024; AIREQ028, AIREQ072.
- Acceptance: Given two parallel deliveries, Then the effect happens once.
- Evidence: BE `N8nDispatchUseCase` claim logic · FE none · Design none · Tests T-AI `AutomationN8nDurabilityIntegrationTests` · Real e2e none
- State: DONE — Line 1: every effect is claimed or keyed by the execution before it happens. The n8n call takes a durable claim (`AutomationN8nDurabilityIntegrationTests`: `DuplicateSameSourceTrigger_DatabaseUniqueness_AllowsOnlyOneExecution`, `FreshProcessingWithRunningExecution_ConcurrentDuplicate_DoesNotTouchStateOrProvider`, `CrashAfterSucceededCommit_RedeliverySkipsAndNeverRefires`); the work actions run under the execution's stable operation id and a finished execution is skipped on redelivery (`AutomationMultiActionTests.ARedelivery_ResumesAfterTheActionsThatAlreadySucceeded`). Gap closed: a second delivery of a finished execution used to re-enter the action loop and throw (the move itself stayed single), and a delivery that arrived after a cancel ran the actions; `AutomationMoveItemUseCase` now treats a Succeeded, Failed, Cancelled or Skipped execution as a terminal no-op (Application `AutomationMultiActionTests.ARedeliveryOfAFinishedExecution_RunsNothingAndChangesNothing`, `ADeliveryThatArrivesAfterACancel_RunsNothing_AndTheExecutionStaysCancelled`). New: Integration `AutomationMoveItemExecutorCompositionIntegrationTests.MoveItemComposition_TwoParallelDeliveriesOfOneExecution_MoveTheItemExactlyOnce` hands one execution to two workers at once on the real database, redelivers it, and proves the item version is 2 (one move) and the execution Succeeded. Line 2: no UI by design (UI states: none). Design: none. Not run in this lane: real e2e.

### UC-AUT-G05 An automated change names the rule and the runner
- Capability: AUT-007 Execution creation
- Actors and permission: any viewer of the changed item.
- Preconditions: an action changed an item.
- Input: execution.
- Output: the item fact names the executor as actor and carries `automationRuleId` and `automationExecutionId`; the item history reads "automation <rule> on behalf of <runner>".
- Main flow: Work Management attributes on the public action.
- No-op / rejection / concurrency / retry: none.
- UI states: history line.
- Rules: automation.md §61.2 Attribution, §68 Causation; AIREQ054.
- Acceptance: Given a rule move, Then the item history shows the rule and the runner.
- Evidence: BE `WorkItemActionAdapter` · FE item history (Collaboration) not checked for the rule label · Design `Final-Automation` · Tests T-AI `AutomationMoveItemExecutorCompositionIntegrationTests` · Real e2e none
- State: DONE — Line 1: the history row holds the rule name and its actor is the runner: Infrastructure `ItemActivityConsumersTests.AChangeARuleMade_NamesTheRule_AndKeepsTheRunnerAsTheActor` and `APersonsChange_CarriesNoRuleName`; Integration `AutomationMoveItemExecutorCompositionIntegrationTests.MoveItemComposition_RunsAsTheExecutor_NotAsTheTriggerActor`. Line 2: the item history reads the runner's line followed by the rule (`activity-words.unit.test.ts`, en and vi) and `activity-mapper.unit.test.ts` carries the rule name from the API; the earlier note that the item history had no rule line was out of date. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-G06 Test-run a rule
- Capability: AUT-007 Execution creation
- Actors and permission: as A01.
- Preconditions: rule saved.
- Input: rule id and a sample item.
- Output: a dry run showing which steps would run; no external effect.
- Main flow: on a rule card, Test run, pick a card of the board, press Test; the panel lists the steps.
- No-op / rejection / concurrency / retry: a dry run never writes data.
- UI states: result panel.
- Rules: the frozen P5 decisions of the execution spec (no test-preview endpoint in P5; lifted by the owner-delegated decision of 2026-12-13 below).
- Acceptance: Given a sample item, When tested, Then the panel lists the steps and nothing changes.
- Evidence: BE GET `/api/v1/workspaces/{workspaceId}/automations/{automationId}/test?itemId=&boardId=` (Automation.Rules.Test, `TestAutomationRuleQuery`), `AutomationRuleProblems` (shared with the check of UC-AUT-E07) · FE `RuleTestRun` in `workspace-rule-tools.tsx` (Test run on a rule card of the board settings) · Design none · Tests T-AA `TestAutomationRuleTests`, T-AI `Rls/AutomationTenantIsolationTests.TestRun_AsTheAppRole_ReadsItsOwnRuleWritingNothing_AndAnotherWorkspaceFindsNoRule`, architecture `request-execution-baseline.json`, mock `workspace-automations.unit.test.ts`, state `workspace-automations-api.unit.test.ts`, web `workspace-rules-test-run` · Real e2e none
- State: DONE — Line 1: the endpoint is a read (GET): it creates no execution, dispatches nothing, writes nothing and leaves the rule's version alone, whether the rule is on or off. It needs what the check needs (a board Manager naming the board, or workspace settings; another board's rule is NotFound). A board rule needs the sample card and the card must be on its board (`Automation_Test_ItemRequired`, otherwise NotFound). The answer is `would-run` with every step `would-run`, or `conditions-not-met`, `conditions-unevaluable` (the card cannot be read as the runner) or `blocked` with the check's findings, every step then `not-run`. Run: Application `TestAutomationRuleTests` (6: all steps would run and no execution, no tracked write, no port call that writes, version unchanged; conditions not met; unreadable card; a runner who lost access is blocked with the check's finding; item required and item not on the board; another board) and Integration `AutomationTenantIsolationTests` (5, application role on real Postgres: its own rule reads `would-run` with zero executions created, another workspace finds no rule). Line 2: web `workspace-rules-test-run` (pick a card, read the steps, a blocked rule shows the check's finding, an error is told; en and vi), mock-backend and state unit tests. Decision: the test is offered on board rules only; a workspace rule has no card and its only actions call a webhook or post to Slack, which a dry run never does, so the page for those rules has no test button. Design: no drawn board for the panel; it follows the shipped Check panel. Not run in this lane: Storybook axe, screenshot review, real e2e. Owner tests by hand.

## Capability H. Execution state machine

### UC-AUT-H01 An execution moves Queued, Running, then ends
- Capability: AUT-008 Execution state machine
- Actors and permission: system.
- Preconditions: execution created.
- Input: step outcomes.
- Output: status Queued, Running, Succeeded, Failed or Cancelled; invalid transitions are rejected; success only after durable effect evidence.
- Main flow: the consumer starts, runs steps, settles in a second transaction.
- No-op / rejection / concurrency / retry: a finished execution never changes state.
- UI states: queued, running, succeeded, failed, cancelled badges.
- Rules: automation.md §49 to §51 AUT-017; AIREQ030, AIREQ032.
- Acceptance: Given an execution that ended Succeeded, When a late duplicate arrives, Then state is unchanged.
- Evidence: BE `AutomationExecution`, `AutomationExecutionStatus` · FE FE-BS `automation-log.tsx` · Design `Final-Automation` · Tests T-AD `AutomationExecutionTests` · Real e2e E2E-AUT
- State: DONE — Built and run: Integration `AutomationN8nDurabilityIntegrationTests` (13), `N8nDispatchRuntimeChainIntegrationTests` (4) and `AutomationTriggerMatrixIntegrationTests` on Postgres through the production consumers: Queued, Running, then Succeeded or Failed; a finished execution never changes state (a cancelled one stays Cancelled when its dispatch arrives late); crash residue never re-fires; Domain `AutomationExecutionTests`; the run history shows queued, running, succeeded, failed, cancelled and skipped badges.

### UC-AUT-H02 See each step of a run
- Capability: AUT-008 Execution state machine
- Actors and permission: as J01.
- Preconditions: execution with steps.
- Input: execution.
- Output: steps with index, type, status and safe error.
- Main flow: steps stored as progress and read by the history query.
- No-op / rejection / concurrency / retry: error text is redacted (AUT-035).
- UI states: step list, error line.
- Rules: automation.md §41, §52; AIREQ031, AIREQ113.
- Acceptance: Given a failed step 2, Then the log shows step 1 Succeeded and step 2 with its reason.
- Evidence: BE `AutomationExecutionProgress`, `AutomationExecutionDto.Steps` · FE FE-BS `automation-run-sheet.tsx`, FE-WA `runs` · Design `Final-M-Automation` · Tests T-AA `AutomationMultiActionTests` · Real e2e E2E-AUT
- State: DONE — Built and run: the run history carries each step's index, type, status and error (`AutomationExecutionDto.Steps`; `AutomationMultiActionTests`, run list in `workspace-rules.interaction.component.test.tsx`). Stored errors are fixed categories, never provider text (`N8nClient`, `HandleN8nCallback`). Decision: the steps stay in the execution's progress JSON; the unused `AutomationExecutionStep` table is not the contract. The "Not run" step state belongs to UC-AUT-D06.

### UC-AUT-H03 Partial failure keeps what already happened
- Capability: AUT-008 Execution state machine
- Actors and permission: as J01.
- Preconditions: a multi-action execution with a failing step.
- Input: outcomes.
- Output: execution Failed; earlier effects stay; no automatic rollback.
- Main flow: see D06.
- No-op / rejection / concurrency / retry: the notice of step 1 is not sent again on a rerun (I03).
- UI states: "Bước 1 thành công, Bước 2 lỗi".
- Rules: automation.md §52, §53; AIREQ031, AIREQ033.
- Acceptance: as D06.
- Evidence: BE `AutomationMultiActionTests.cs` subject · FE FE-BS `automation-log.tsx` · Design `Final-M-Automation` · Tests T-AA `AutomationMultiActionTests.cs` · Real e2e none
- State: DONE — Built and run: `AutomationMultiActionTests.ARejectedAction_FailsTheExecution_AndLaterActionsDoNotRun` and its sibling cases (earlier effects stay, no rollback) and the step list in the run history (`workspace-rules-runs`). Rerun is UC-AUT-I03.

### UC-AUT-H04 Cancel a queued execution
- Capability: AUT-008 Execution state machine
- Actors and permission: board Manager or Owner and Admin.
- Preconditions: execution Queued (not Running).
- Input: execution id (no expected version: the Queued state is the guard).
- Output: status Cancelled; no step runs.
- Main flow: a cancel command (`CancelAutomationExecutionCommand`, `POST .../executions/{executionId}/cancel`).
- No-op / rejection / concurrency / retry: cancelling a started or finished execution is rejected (409).
- UI states: cancel action, confirmation.
- Rules: automation.md §49; AIREQ030.
- Acceptance: Given a Queued execution, When cancelled, Then it ends Cancelled and no action runs.
- Evidence: BE `CancelAutomationExecutionCommandHandler` (Application), `CancelAutomationExecutionEndpoint`, `AutomationExecution.CancelBeforeStart`, OpenAPI `backend/contracts/openapi/notrelix.v1.json` · FE `WorkspaceRulesSection` (cancel action and confirmation on a queued run) · Design none · Tests T-AD `AutomationExecutionCancelQueuedTests`, T-AA `CancelAutomationExecutionTests`, architecture `request-execution-baseline.json` · Real e2e none
- State: DONE — Built and run: `CancelAutomationExecutionTests`, `AutomationExecutionCancelQueuedTests`, Integration `N8nDispatchRuntimeChainIntegrationTests.CancelledBeforeItStarted_NoActionRuns_WhenItsDispatchIsDelivered_AndItStaysCancelled` (Postgres, real consumer: the provider is never called); the cancel action with its confirmation and the refusal notice are in the rule's run history (`workspace-rules-cancel-run`, `-cancel-refused`, `-cancel-only-queued`). Decision: no expected version, because the state guard is the concurrency check: a run that started in the meantime is refused with 409 and the page says so.

### UC-AUT-H05 An unknown outcome is held, never re-fired
- Capability: AUT-008 Execution state machine
- Actors and permission: system; an operator through governed recovery.
- Preconditions: a dispatch was interrupted or the provider did not answer clearly.
- Input: the attempt.
- Output: execution Failed with "outcome unknown, reconciliation required"; the effect is not repeated blindly.
- Main flow: the n8n use case settles unknown outcomes.
- No-op / rejection / concurrency / retry: retry only after reconciliation (AUT-018).
- UI states: "provider outcome unknown" (automation.md §106) not built.
- Rules: automation.md §56 AUT-018; AIREQ036, AIREQ070, AIREQ117.
- Acceptance: Given a timeout after sending, Then the execution shows unknown outcome and n8n is not called again.
- Evidence: BE `N8nDispatchUseCase` · FE none · Design none · Tests T-AI `AutomationN8nDurabilityIntegrationTests` · Real e2e none
- State: DONE — Line 1: an interrupted or unclear n8n dispatch settles the execution Failed with `outcome_unknown` and "reconciliation required", and the provider is never called again by the system (Integration `AutomationN8nDurabilityIntegrationTests`: `ProviderUnknownOutcome_SettlesExecutionAsFailed_WithoutRedelivery`, `CrashAfterPrepareCommit_StaleRunningResidue_DoesNotRefireAndSettlesFailedWithReconciliation`; Application `AutomationFailureClassTests`). Line 2: the run history shows the held state in words: "Held: it is not known whether the provider received the action, so it was not sent again" (`history.failureClass.outcome_unknown`, web `workspace-rules` failure-class cases, en and vi). Decision: the governed reconciliation is the operator runbook in `backend/docs/operations/configuration-and-runtime.md` (Stuck provider claim), the same procedure as UC-AUT-N03; there is no in-app reconcile action in version one and no automatic retry, so a run cannot be sent again before a person has reconciled it. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

## Capability I. Business retry and failure policy

### UC-AUT-I01 Retryable failures retry within one budget
- Capability: AUT-009 Business retry/failure policy
- Actors and permission: system.
- Preconditions: a transient failure (network, 5xx, rate limit).
- Input: outcome category.
- Output: execution re-queued with an attempt count; transport redelivery and business retry share one budget.
- Main flow: the consumer records retryable evidence and releases the claim.
- No-op / rejection / concurrency / retry: the same operation identity is reused; no second notification for one logical outcome.
- UI states: "đang thử lại, lần N" (not built).
- Rules: automation.md §54, §55 AUT-018; AIREQ034, AIREQ035.
- Acceptance: Given a 503 then 200, Then one effect and attempt count 2.
- Evidence: BE `AutomationExecution.RecordRetryableDispatchFailure`, `AutomationConsumerDefinitions` (`UseMessageRetry`) · FE none (`attemptCount` is in the DTO) · Design none · Tests T-AD `AutomationExecutionRetryTests`, T-AI `AutomationN8nDurabilityIntegrationTests` · Real e2e none
- State: DONE — Built and run: Integration `N8nDispatchRuntimeChainIntegrationTests.RetryableRateLimit_DurableAttemptEvidence_SurvivesRealMassTransitRetry` and `AutomationN8nDurabilityIntegrationTests` (a retryable failure is recorded, the claim is released, the same execution identity is redelivered and one effect results; the recorded failed attempts are 1 when the second attempt succeeds); Domain `AutomationExecutionRetryTests`. The run history says "Retrying, attempt N" on a waiting run with a recorded attempt (`workspace-rules-retrying`, en and vi).

### UC-AUT-I02 A terminal failure shows a safe, useful reason
- Capability: AUT-009 Business retry/failure policy
- Actors and permission: as J01.
- Preconditions: a terminal failure (invalid target, revoked permission, incompatible field, target deleted).
- Input: failure.
- Output: execution Failed with a stable reason class and a message free of secrets and raw provider text.
- Main flow: classify, redact, store.
- No-op / rejection / concurrency / retry: not retried.
- UI states: failed row with reason and next step.
- Rules: automation.md §106, §107 AUT-035; AIREQ033, AIREQ113.
- Acceptance: Given a deleted target group, Then the log says the group no longer exists.
- Evidence: BE `AutomationExecution.Fail`, `AutomationExecutionDto.Error` · FE FE-BS `automation-log.tsx` · Design `Final-M-Automation` · Tests T-AD `AutomationExecutionTests` · Real e2e none
- State: DONE — Built and run: `AutomationExecutionDto.FailureClass` (OpenAPI, web and desktop clients regenerated) carries the stable class of a Failed run and of a run waiting for another attempt, none after a success (`AutomationExecutionFailureClassDtoTests`); the run history words each class in en and vi and never shows the raw text of a retried attempt (`workspace-rules-runs`, `workspace-rules-retrying`); a run that failed before the class was stored keeps its fixed-category text.

### UC-AUT-I03 Rerun a failed step
- Capability: AUT-009 Business retry/failure policy
- Actors and permission: board Manager.
- Preconditions: execution Failed with a retryable or fixed cause; steps before the failure succeeded.
- Input: execution id, step index, expected version.
- Output: only the failed step runs again on the same rule version snapshot; at most 3 manual reruns per step.
- Main flow: "Chạy lại bước lỗi" after fixing the cause (for example reauthorize a connection).
- No-op / rejection / concurrency / retry: steps that already succeeded are never sent again; a stale version is rejected; the same idempotency key returns the first result.
- UI states: button disabled until fixed, pending, result.
- Rules: automation.md §54, §55 AUT-018; owner decision 44 (OD7); AIREQ035.
- Acceptance: Given step 1 Succeeded and step 2 Failed, When rerun, Then only step 2 executes.
- Evidence: BE none · FE FE-BS `automation-run-sheet.tsx` (mock handlers), `AutomationExecutionRepository.retry?` · Design `Final-M-Automation` · Tests none · Real e2e none
- State: DONE — Line 1: `RerunAutomationStepCommand` (`POST …/executions/{id}/steps/{n}/rerun`, idempotent per request id) creates a new execution linked to the failed one (`rerun_of_execution_id`, `rerun_step_index`) on the same rule version snapshot; the steps before the failed one are marked done so only that step and the steps after it run; the original is never changed. It needs the permission that edits the rule (ManageBoard on the named board, or ManageAutomation and ManageIntegrations on the workspace path), the rule enabled and valid now (its runner still holds what each action needs and nothing it names is archived or deleted), refuses a run that did not fail, a step that is not the one it stopped at, a rerun of a rerun, a second rerun while one waits or runs, a step already rerun to the end, and a fourth rerun of one step. Application `RerunAutomationStepTests`; Integration `CreateAutomationRulePipelineTests` (`MemberAndGuest_CannotRerunAStep_AndNoRerunIsCreated`, `AnotherWorkspacesOwner_CannotRerunAStep_AndNoRerunIsCreated`, `Owner_RerunsTheFailedStep_TheSameKeyReplaysTheFirstRerun_AndANewKeyWhileItRunsIsRefused`). Line 2: "Rerun the failed step" in the run log of the board rules and of the workspace page; disabled with its reason while the rule is off, while a rerun runs, and after three reruns; refusals are worded by their stable code; web `workspace-automations-page.interaction.component.test.tsx`, state `workspace-automations-rerun-failure.unit.test.ts`. Decisions: the stale-version rule is the run's own state (a run that is no longer Failed, or a step no longer the failed one, is refused) because a run has no version the screen quotes; the rerun goes on through the steps the failed run never reached, so the rule is not left half done; runs kept before the item and actor of the fact were recorded cannot be rerun. Not run in this lane: real e2e.

### UC-AUT-I04 A gone target or revoked permission is terminal
- Capability: AUT-009 Business retry/failure policy
- Actors and permission: system.
- Preconditions: the action target is deleted, archived or inaccessible.
- Input: failure.
- Output: terminal Failed; for a lost runner permission also E03.
- Main flow: authority and target checks fail the step.
- No-op / rejection / concurrency / retry: never retargeted.
- UI states: reason.
- Rules: automation.md §54, §101 AUT-034; AIREQ033.
- Acceptance: Given the target group deleted, Then no retry and the reason names it.
- Evidence: BE `AutomationFailureClass` and its codes (Domain), `AutomationExecution.Fail` and `RecordRetryableDispatchFailure`, `AutomationMoveItemUseCase`, `N8nDispatchUseCase`, migration `20261109100301_AddAutomationExecutionFailureClass` · FE none · Design none · Tests T-AD `AutomationFailureClassTests`, T-AA `AutomationFailureClassTests`, `AutomationBoardScopeAuthorityTests` · Real e2e none
- State: DONE — Built and run: the class (`target_gone`, `permission_revoked`, `invalid_configuration`, `rule_inactive`, `target_rejected`, `outcome_unknown`, `transient`) decides the retry: only `transient` is re-queued (`AutomationFailureClassTests` Domain and Application, Integration `AutomationTriggerMatrixIntegrationTests` terminal cases). It is now in the execution DTO and the run history, where a gone target reads "what the rule points at no longer exists" and a lost permission says the rule was turned off (E03).

## Capability J. Execution history and query

### UC-AUT-J01 Read the recent runs of a rule
- Capability: AUT-010 Execution history/query
- Actors and permission: ManageBoard (with `boardId`) or ManageWorkspaceSettings. Members and Guests do not read history (automation.md §61.1).
- Preconditions: rule exists, or was deleted less than 90 days ago.
- Input: `automationId`, `page`, `pageSize` (clamped 1 to 100), `boardId`.
- Output: executions newest first with status, attempts, payload, error, version, steps.
- Main flow: open the run log of a rule.
- No-op / rejection / concurrency / retry: a board claim mismatch is NotFound; a deleted rule past 90 days is NotFound.
- UI states: loading, empty, error with retry, permission denied.
- Rules: automation.md §57, §58 AUT-019; AIREQ038, AIREQ109.
- Acceptance: Given 25 runs, When page 1 of size 20 is read, Then the 20 newest return.
- Evidence: BE GET `/api/v1/automations/{automationId}/executions` (Automation.Executions.List), `GetAutomationExecutionsQueryHandler` · FE FE-BS `automation-log.tsx`, FE-WA `runs` · Design `Final-Automation` · Tests T-AA `AutomationRuleManagementAuthorityTests` · Real e2e E2E-AUT
- State: DONE — Line 1: Application `AutomationExecutionHistoryReadTests` (25 runs: page 1 of 20 returns the 20 newest, page 2 the other 5, page size clamped to 100; the only payload a run keeps holds identifiers and no item data), `AutomationRuleManagementAuthorityTests` (a board claim of another board is NotFound), `AutomationMultiActionTests.ADeletedRulesHistory_IsReadableFor90Days_ThenGone`. Line 2: web `workspace-rules-runs`, `workspace-rules-runs-error` (loading, empty, error with retry) and `workspace-rules-forbidden` (permission denied). Decision: the web shows the 20 newest runs; offset paging without a total stays as it is (DEF-3) and no older-runs control is offered. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-J02 Open one run
- Capability: AUT-010 Execution history/query
- Actors and permission: as J01.
- Preconditions: execution in the list.
- Input: execution id.
- Output: trigger fact, who triggered it, runner, rule version, steps, outcome.
- Main flow: the run sheet is built from the list row; there is no detail endpoint.
- No-op / rejection / concurrency / retry: none.
- UI states: sheet, loading, error.
- Rules: automation.md §57; AIREQ038.
- Acceptance: Given a run, When opened, Then the steps and version are shown.
- Evidence: BE none for detail (list only) · FE FE-BS `automation-run-sheet.tsx` · Design `Final-M-Automation` · Tests FE-BS component tests · Real e2e none
- State: DONE — Decision: there is no run-detail endpoint and none is added; the history row of a run is the run sheet. It shows the outcome, when it started, the rule version it froze, the attempts, why it failed or was skipped, and each action's result (done, failed, not run); the person it runs as is on the rule card. Line 1: Application `AutomationRuleEditAndListTests.AFailedRun_ShowsTheStepsItNeverReachedAsNotRun_AndKeepsTheError` and `ASucceededOrSkippedRun_AddsNoNotRunSteps`. Line 2: web `workspace-rules-runs`, `workspace-rules-retrying`, `workspace-rules-skip-reasons`, `workspace-rules-runs-as`. The item that triggered a run and who triggered it are not shown, because the list does not carry them. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-J03 See all runs of a workspace and filter them
- Capability: AUT-010 Execution history/query
- Actors and permission: Owner and Admin (ManageWorkspaceSettings); a board Manager for one board.
- Preconditions: none.
- Input: status, rule, date range, cursor, limit.
- Output: runs across rules, newest first, with counts per status.
- Main flow: a new feed; the board feed first (owner decision 44).
- No-op / rejection / concurrency / retry: cursor paging; unauthorized is NotFound. (enterprise baseline)
- UI states: loading, empty, error, filter chips.
- Rules: automation.md §57, §92; Lead decision (2026-10-30): a board run feed first, the workspace feed after.
- Acceptance: Given runs of three rules, When filtered Failed, Then only failed runs return.
- Evidence: BE none · FE `AutomationExecutionRepository.listHistory` unimplemented · Design none · Tests none · Real e2e none
- State: DONE — Line 1: `GET /workspaces/{id}/automations` without `boardId` lists every board's rules and the rules of no board. Line 2: the page `/workspaces/{id}/automations` sits in the workspace setup frame (a menu entry for Owner and Admin only) and lists them with the board each belongs to, filters by board and by status, makes a workspace rule that calls an n8n webhook, switches rules on and off at the version it read, and opens the run history; loading, empty, no match, error with a retry and denied are drawn; a member opening it sees the denied state. Web `workspace-automations-page.interaction.component.test.tsx`; state `workspace-automations-api.unit.test.ts`; mock `workspace-automations.unit.test.ts`. Design: built on the shipped Final-Settings setup frame and board-settings rule parts; the Final-Automation boards are fixture-only, no 1 px box-tree spec, no Storybook story or ui-evidence surface for the page yet. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-J04 Keep and purge history
- Capability: AUT-010 Execution history/query
- Actors and permission: system.
- Preconditions: executions exist.
- Input: retention policy.
- Output: history of a deleted rule stays readable 90 days; history of live rules is kept 400 days, then purged; purge never touches a running execution.
- Main flow: a scheduled purge.
- No-op / rejection / concurrency / retry: purge is idempotent.
- UI states: the log notes the retention.
- Rules: automation.md §59; Lead decision (2026-10-30): 400 days for live rules (enterprise baseline).
- Acceptance: Given a run older than 400 days, When purge runs, Then it is gone.
- Evidence: BE the 90-day read cutoff only (`DeletedRuleRetention`), no purge job · FE none · Design none · Tests none · Real e2e none
- State: DONE — Line 1: `AutomationHistoryRetentionService` sweeps hourly over the worker connection: a finished run (Succeeded, Failed, Cancelled, Skipped) of a live rule is purged 400 days after it finished (`Automation:History:Retention`, at least 91 days), and the finished runs of a rule deleted for more than the 90 days its history stays readable go with it; a Queued or Running run is never selected; batches use `FOR UPDATE SKIP LOCKED`, so a second pass deletes nothing more. Integration `AutomationHistoryRetentionIntegrationTests.TheSweep_RemovesOnlyWhatTheRetentionSays_AndNeverARunThatIsNotFinished` (a run finished 401 days ago and the run of a rule deleted 91 days ago are removed; a 120-day-old run, a run still Queued or Running after 500 days and the run of a rule deleted 5 days ago stay; second pass 0) on the real database through the RLS worker role. Line 2: the run log already says its history is not the audit log; the retention note is documented in `backend/docs/operations/configuration-and-runtime.md`. Design: none. Not run in this lane: real e2e.

### UC-AUT-J05 Rule changes appear in the workspace audit log
- Capability: AUT-010 Execution history/query
- Actors and permission: Owner and Admin read the audit log.
- Preconditions: a rule is created, edited, enabled, disabled, deleted or auto-disabled.
- Input: the change.
- Output: an audit entry with actor, rule, and a before and after summary; run history stays separate.
- Main flow: Governance records from Automation facts.
- No-op / rejection / concurrency / retry: duplicate facts create one entry.
- UI states: audit list.
- Rules: automation.md §64, §65 AUT-021. (enterprise baseline)
- Acceptance: Given a rule enabled by Hoa, Then the audit log shows Hoa enabled it.
- Evidence: BE `AutomationRuleAudit` (`backend/src/Notrelix.Application/Features/Automation/Rules/Services/AutomationRuleAudit.cs`) adds one row to the unit of work of each change: create (`CreateAutomationRule`), edit (`UpdateAutomationRule`, only when the version moved), runner change (`SetAutomationRuleRunner`), enable and disable by a person (`SetAutomationRuleEnabled`, only when the status moved), delete (`DeleteAutomationRule`), restore (`RestoreAutomationRule`), and the platform changes (`DisableByPlatformAsync`, used by the executor lifecycle, the board lifecycle, the move-item use case, the N8n evaluator and the scheduled sweep; the board-unarchive enable). A platform change carries the system actor and the reason. `AuditService` writes an empty actor as actor type System with no actor user. The row holds the rule's name, status, version, runner and board before and after; never the trigger, conditions, actions, a webhook path or a secret. A refused command or a no-op writes none. RLS: the existing `audit.audit_logs` read policy (workspace Owner or Admin) is used unchanged. Tests: `AutomationRuleAuditTests` (10: enable, enable again is a no-op, disable, stale version refused, edit with the name before and after and no action body, delete, delete then restore, platform disable with the system actor and reason, no second row for an already-stopped rule, runner change with the runner before and after and no action body, no row for the same runner or a stale version), `AutomationRuleAuditAppRoleTests` (the workspace Admin, the Owner and the system row read on the app role; a Member and another workspace's Admin read none). FE the workspace Audit log screen (`/workspaces/:id/audit`, UC-GOV-H02, H03) lists these rows through `GET /api/v1/workspaces/{workspaceId}/audit-logs` (resourceType `automation.rule`; the filters of that screen apply) and `.../audit-logs/export`; `audit.tsx` reads the rule name, the name before a rename and the platform reason from the row's before and after state (`parseAuditLogPage` in `audit-log.ts`) and `workspace-audit.copy.ts` names the seven rule actions in vi and en; tests `audit-log.unit.test.ts` (rule summary, any key casing, no summary for other kinds), `workspace-audit.interaction.component.test.tsx` (FUI[workspace.audit:rule-rows]); mock `audit-log.handlers.ts` seeds a rule row · Design the workspace setup frame (no artboard) · Real e2e none.
- State: DONE — Gap list closed: (1) the list is the workspace audit list that UC-GOV-H02 shipped, which reads `audit.audit_logs` for the workspace and so shows the `automation.rule` rows to Owner and Admin (a Member is refused 403; RLS unchanged); no separate rule activity list was added; (2) the screen labels the seven rule actions in vi and en and shows the rule's name (with the old name after a rename) and, for a platform stop, the system actor and the reason; (3) the runner-change row has row-level tests. Run history stays separate (J01). Not run in this lane: the real e2e, Storybook axe and screenshot review. Decision: the rows are read on the workspace audit list; the earlier INT-N02 note that the audit page shows account administration only is superseded for rule rows, and connection rows stay on the connection's Activity list.
## Capability K. Automation authoring frontend

### UC-AUT-K01 See the rules of a board
- Capability: AUT-011 Automation authoring frontend
- Actors and permission: board Manager; others see a permission-denied state.
- Preconditions: board settings open.
- Input: board id.
- Output: rule cards with trigger, actions, runner, enabled switch, last run.
- Main flow: as A03.
- No-op / rejection / concurrency / retry: an account or workspace switch clears the list; a late response of the old scope is dropped.
- UI states: loading, empty, error, permission denied, read-only.
- Rules: DESIGN.md automation interfaces (section 23); AIREQ099; AIREQ096.
- Acceptance: Given a board with two rules, Then two cards show with the correct switch state.
- Evidence: BE as A03 · FE FE-BS `board-settings-container.tsx` · Design `Final-Automation` · Tests `workspace-rules.interaction.component.test.tsx` under FE-BS `__tests__/` · Real e2e E2E-AUT
- State: DONE — Line 2: web component tests `workspace-rules.interaction.component.test.tsx` (36 of 36, en and vi) (rule sentence per rule, switch state, version, system reason); `workspace-automations-scope.component.test.ts` (3 of 3: while the new board loads the list is empty, a late answer of the old board is dropped, another workspace's rules never show, no read for a person who does not manage the board). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-K02 Compose a rule: trigger, conditions, actions
- Capability: AUT-011 Automation authoring frontend
- Actors and permission: board Manager.
- Preconditions: board loaded with groups, statuses, fields and members.
- Input: pickers for trigger, conditions, up to five actions, name.
- Output: a request as A01 or A04; the server stays the authority on validity.
- Main flow: build, save draft, save and enable, or save as a new version.
- No-op / rejection / concurrency / retry: unsupported trigger or action types are not offered (DEF-5, DEF-14); server errors show on the field.
- UI states: validation error, pending, conflict, permission denied, keyboard and screen reader flow.
- Rules: automation.md §37, §38; AIREQ016, AIREQ095; DESIGN.md section 23.
- Acceptance: Given a valid form, When saved, Then the rule appears; a server rejection shows beside the field.
- Evidence: BE as A01, A04 · FE FE-BS `automation-editor.tsx`, `automation-flow.tsx`, `automation-pickers.tsx` · Design `Final-Automation` · Tests FE-BS `__tests__/` · Real e2e E2E-AUT
- State: DONE — Line 1: the request is A01 and A04 (their Application and Integration tests). Line 2: web `workspace-rules-create`, `workspace-rules-edit`, `workspace-rules-typed-values`, `workspace-rules-edit-conflict` (a stale save keeps the form open and names the newer version with Reload), `workspace-rules-forbidden`, and `workspace-rules-field-error` (a server rejection of the name, the trigger, the conditions, the actions or a secret is told beside that part of the form, marks the name `aria-invalid` and keeps what was typed; state test `workspace-automations-failure.unit.test.ts`); the editor offers only the triggers and actions the runtime runs (DEF-5, DEF-14). Not in this lane: moving the editor to the Final-Automation layout. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-K03 Read the run log of a rule
- Capability: AUT-011 Automation authoring frontend
- Actors and permission: as J01.
- Preconditions: rule selected.
- Input: rule id.
- Output: runs with status, version, time, steps; a note says the run log is not the audit log.
- Main flow: as J01.
- No-op / rejection / concurrency / retry: error with a retry button.
- UI states: loading, empty, error, permission denied.
- Rules: automation.md §58 AUT-019.
- Acceptance: Given runs, Then the log lists them newest first.
- Evidence: BE as J01 · FE FE-BS `automation-log.tsx`, `automation-log-parts.tsx` · Design `Final-Automation` · Tests FE-BS `__tests__/board-automation.interaction.component.test.tsx` · Real e2e E2E-AUT (the list is read after the run)
- State: DONE — Line 2: web `workspace-rules-runs` (each run with status, rule version, attempts, error, its steps with Done, Failed and Not run, and the note that the run log is not the audit log), `workspace-rules-runs-error` (an unreadable log says so and reads again on Try again), loading and empty lines; runs are ordered newest first by the producer (`workspace-automations.unit.test.ts`). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-K04 See why a rule cannot be enabled
- Capability: AUT-011 Automation authoring frontend
- Actors and permission: board Manager.
- Preconditions: enable rejected.
- Input: server error.
- Output: a blocking message naming the cause and the fix action.
- Main flow: the error is mapped from the API problem code.
- No-op / rejection / concurrency / retry: none.
- UI states: blocking notice with actions.
- Rules: automation.md §7 AUT-002, §106.
- Acceptance: Given an archived field, When enable fails, Then the notice names it.
- Evidence: BE rejection codes in `AutomationRuleCodes.cs`, OpenAPI `backend/contracts/openapi/notrelix.v1.json` (`AutomationEnableRefusalResponse`) · FE `automation-editor.tsx`, `board-automation.copy.ts` (en and vi) · Design `Final-Automation` · Tests FE-BS `__tests__/board-automation.interaction.component.test.tsx` · Real e2e none
- State: DONE — Line 2: the enable refusal carries `brokenReferences` (OpenAPI `AutomationEnableRefusalResponse`); the Automation section lists each one ("The trigger", "Action 2" or "Condition 1" points at an archived or deleted group, status, field or person) and says to edit the rule (web `workspace-rules-broken`). A rule made in this section is created off, so there is no draft-to-enable save path to refuse. Note: no inline Restore field button. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-K05 A non-manager sees a denied state
- Capability: AUT-011 Automation authoring frontend
- Actors and permission: Member, Guest, Viewer.
- Preconditions: board visible.
- Input: none.
- Output: no rule data; the tab explains that only managers open it.
- Main flow: the list call returns NotFound; the UI shows permission denied, not an empty list.
- No-op / rejection / concurrency / retry: none.
- UI states: permission denied.
- Rules: automation.md §61.1; AIREQ096.
- Acceptance: Given a Member, When opening the tab, Then a denied notice shows and no rule names leak.
- Evidence: BE `AutomationPermissionMarkerTests.cs` subject · FE FE-BS `board-settings-surface.tsx` (DeniedCard) · Design `Final-Settings` · Tests `board-settings-surface.interaction.component.test.tsx`, T-AA `AutomationPermissionMarkerTests.cs` · Real e2e none
- State: DONE — Line 1: Application `AutomationPermissionMarkerTests`, `AutomationRuleManagementAuthorityTests` (ManageBoard allows managers and owners and denies editors and members), Integration `CreateAutomationRulePipelineTests` (`MemberAndGuest_CannotCreateEnableListOrReadExecutions`). Line 2: web `workspace-rules-forbidden` (the section says only board managers manage automations and offers no create button, no rule name shows), `board-settings-surface.interaction.component.test.tsx` (the denied card). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. Owner tests by hand.

### UC-AUT-K06 Phone: read rules, switch them, read the run log
- Capability: AUT-011 Automation authoring frontend
- Actors and permission: board Manager.
- Preconditions: mobile client with a bearer session.
- Input: board id.
- Output: rules, enable and disable, run log; editing stays on web.
- Main flow: as K01 and E01 on the phone.
- No-op / rejection / concurrency / retry: offline shows the read cache only (owner decision 47).
- UI states: loading, empty, error, offline read-only.
- Rules: owner decisions 44 (OD10), 47; AIREQ096.
- Acceptance: Given a phone, Then a Manager can disable a rule and read its log.
- Evidence: BE as A03, E02, J01 (`Automation.Rules.List`, `Automation.Rules.SetEnabled`, `Automation.Executions.List`; no new endpoint) · FE `frontend/packages/product/work-management/mobile/src/automation/automation-screen.tsx` (rules in Running and Paused sections with a switch each, the rule as a sentence, its recent runs with the Tất cả, Lỗi and Bỏ qua filter, one run with its steps, the turn-off sheet), `model.ts` (sections, run results, filters, words for failures, skips and platform stops), `copy.ts`; route `frontend/apps/mobile/app/(app)/automation/[boardId].tsx`, reached from the board's options; the former placeholder is removed · Design `Final-M-Automation` (states danh-sach, chi-tiet, nhat-ky, lan-chay-loi, tat-quy-tac) · Tests `frontend/packages/product/work-management/mobile/src/__tests__/automation-screen.mobile.test.tsx` · Real e2e none
- State: DONE — Line 2: mobile `automation-screen.mobile.test.tsx` (8: the two sections and the stopped rule's reason with its switch held off; turning a rule off asks first and sends the version the screen read, Cancel changes nothing; a rule edited elsewhere is said so; a rule opens as a sentence with its runs newest first, the failed filter and a failed run's steps in words with no provider text; a skipped run says its conditions were not met; offline keeps the rules readable and turns the switches off; a person who does not manage the board is told so and sees no rule; editing opens the web). Decision: the phone reads the rules and the log of one board (the list the API serves per rule); there is no workspace-wide run feed (J03 note), so the Final-M `nhat-ky` board's all-rules log is one rule's log here, and the compose state `soan` stays on the web as the use case says. The runner's name and the item that triggered a run are not shown, because the list does not carry them. Not run in this lane: the screen on a simulator or device, screenshot review at 390, a 1 px box-tree diff, real e2e.

### UC-AUT-K07 Workspace automation page
- Capability: AUT-011 Automation authoring frontend
- Actors and permission: Owner and Admin.
- Preconditions: workspace open.
- Input: none.
- Output: all rules across boards, filter by board and status.
- Main flow: list without `boardId`.
- No-op / rejection / concurrency / retry: as A03.
- UI states: loading, empty, error, denied.
- Rules: automation.md §8; AIREQ016. (enterprise baseline)
- Acceptance: Given three boards with rules, Then the page lists all.
- Evidence: BE `GetWorkspaceAutomationsQuery` without a board (`ManageAutomation`), `GET /api/v1/workspaces/{id}/automations` · FE `frontend/packages/product/work-management/web/src/components/workspace-automations/workspace-automations-page.tsx` · Design `Final-Automation` · Tests `workspace-automations-page.interaction.component.test.tsx` · Real e2e none
- State: DONE — the workspace Automation page (`workspace-automations-page.tsx`, under workspace setup, Owner and Admin) lists the rules of every board and of no board from `GET /api/v1/workspaces/{id}/automations` without `boardId`, with a board filter and a status filter, and draws loading, error with a retry, forbidden and empty. Component tests `workspace-automations-page.interaction.component.test.tsx` (lists the rules of every board and of no board, draws loading, error with a retry and denied, says so when the workspace has no rule, filters by board and by status).

### UC-AUT-K08 Edit a schedule
- Capability: AUT-011 Automation authoring frontend
- Actors and permission: board Manager.
- Preconditions: B05 exists.
- Input: time, days, zone, missed-run choice.
- Output: schedule saved and the next run shown.
- Main flow: the schedule section in the editor.
- No-op / rejection / concurrency / retry: see B05.
- UI states: validation error, next-run preview.
- Rules: automation.md §24, §25 AUT-008, §26; AIREQ040.
- Acceptance: Given daily 09:00 Hà Nội, Then the editor shows the next 09:00.
- Evidence: BE `ScheduleTriggerConfiguration` (the contract an editor sends and the server checks), `ScheduleOccurrences` (next run), `AutomationRuleAssembler` (a board schedule is accepted) · FE FE-BS `workspace-rule-editor.tsx` (the "a schedule is due" trigger), `workspace-rule-schedule.tsx` (time, zone, daily or weekly, days, missed-run choice, next run), `workspace-rules-section.tsx` (the rule's sentence and its next run), `workspace-rules.copy.ts` (vi and en); core `automation-schedule.ts` (`nextScheduleRun`, the server's rules for the next occurrence incl. daylight saving), state `workspace-automations.api.ts` (sends and reads the schedule), mock `workspace-automations.handlers.ts` (refuses what the server refuses) · Design `Final-Automation` schedule panel (daily and weekly only; "a given day" is not offered because the server refuses one-time schedules) · Tests core `automation-schedule.unit.test.ts` (the cases of `ScheduleOccurrencesTests`: Hanoi 09:00, weekly roll-over, DST start, gap, overlap, unrunnable schedules), state `workspace-automations-api.unit.test.ts`, mock `workspace-automations.unit.test.ts`, FE-BS `__tests__/workspace-rules.interaction.component.test.tsx` (FUI[wm.board-settings.workspace-rules:workspace-rules-schedule, -weekly, -invalid, -refused, -edit], en and vi) · Real e2e none
- State: DONE — Gap list closed: (1) the shipped rule editor has the schedule control and a saved schedule opens filled in for an edit (a new version, as any edit); (2) a board-scoped schedule is accepted by the server (B05 decision 2026-12-08) and the editor saves it on the board's rule, with its item actions and conditions; (3) the next run shows in the editor as the time, zone, days or missed-run choice change (Hanoi 09:00 shows the next 09:00 in that zone) and on the rule's card while the rule is on. A time that is not HH:mm, an unknown zone or a weekly schedule with no day keeps the save locked and says why; a schedule the server refuses is told inside the schedule and keeps what was typed. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e. The editor sits in the shipped Final-Settings shell form, not the fixture-only Final-Automation layout (see UC-AUT-K02).

## Capability L. Realtime execution status

### UC-AUT-L01 Watch a run progress live
- Capability: AUT-012 Realtime execution status
- Actors and permission: as J01.
- Preconditions: log open.
- Input: events `automation.execution.started`, `step-updated`, `completed`, `failed` (frames carry no payload; the event only invalidates the query).
- Output: the log refetches and shows the new state.
- Main flow: the realtime adapter invalidates the execution query keys.
- No-op / rejection / concurrency / retry: duplicate and out-of-order frames only cause a refetch; a stale view never triggers a new execution.
- UI states: live badge.
- Rules: automation.md §89, §90 AUT-031; AIREQ100, AIREQ101.
- Acceptance: Given the log open, When a run finishes, Then its row updates without reload.
- Evidence: BE `AutomationExecutionEventMapper` (the run's lifecycle facts become `automation.execution-changed` in the outbox of the same transaction as the state change), `AutomationExecutionRealtimeConsumer` and `AutomationExecutionRealtime` (the frame goes to the Board stream of the rule's Board; notify-only, no payload, no error text), `RealtimeFrameMapping.EventTypeOf` (the frame names itself `automation.execution.started`, `.step-updated`, `.completed` or `.failed`), `AutomationExecution.Skip` now raises its own fact · FE `frontend/packages/product/work-management/state/src/realtime/work-management-realtime-adapter.ts` (the real run log is read under the Work Management Automation keys, so the Work Management adapter takes the four run events) · Design none (no live badge is drawn) · Tests Application `AutomationExecutionRealtimeTests`, Infrastructure `ChatRealtimeTransportTests.An_automation_run_frame_is_a_notify_only_board_frame_that_names_itself`, state `work-management-realtime-adapter.unit.test.ts` · Real e2e none
- State: DONE — Line 1: Application `AutomationExecutionRealtimeTests` (queued, started, succeeded, failed, cancelled and skipped runs map to started, step-updated and completed or failed; the frame goes to the Board stream of the rule's Board, carries `{}` and no failure text; a rule of no Board, a rule of another workspace and an unknown rule send nothing), Infrastructure frame mapping, architecture event-contract and consumer-ordering gates. Line 2: web adapter test (the four run events are taken, only the Automation reads of the workspace are marked stale, which are the keys the run log reads, and a late frame of another workspace or another board changes nothing). The run log refetches over REST, where the Manager permission is checked again, so a frame never carries run data. Decision: no live badge is added, because no board draws one; the log updates in place and the board's connection notice already says when live updates are lost. Not run in this lane: a real broker or gateway round trip, real e2e. The workspace Automation page has no Board stream, so it refreshes on the next gap recovery or visit.

### UC-AUT-L02 Recover after a realtime gap
- Capability: AUT-012 Realtime execution status
- Actors and permission: as J01.
- Preconditions: connection dropped and resumed.
- Input: reconnect.
- Output: the log refetches from the durable query.
- Main flow: reconnect triggers invalidation.
- No-op / rejection / concurrency / retry: a late frame of the previous workspace never overwrites the new scope.
- UI states: reconnecting banner.
- Rules: automation.md §90; AIREQ101.
- Acceptance: Given a missed event, When reconnected, Then the log shows the true state.
- Evidence: BE durable query J01 · FE `handleWorkspaceRecovery` in `frontend/apps/web/src/realtime/workspace-recovery-policy.ts` (a stream gap, reset or ack revalidates the `["workspace", workspaceId]` prefix, which holds the Automation keys the run log reads), `work-management-realtime-adapter.ts` (a frame of another workspace or board is ignored), `BoardConnectionNotice` (the reconnecting pill and the lost-connection notice on the board route) · Design none · Tests `realtime-invalidation.integration.test.ts` (an open run log shows the true state after a lost frame; another workspace's log is untouched), `work-management-realtime-adapter.unit.test.ts` · Real e2e none
- State: DONE — Line 2: the real UI never used the island keys; the run log is read under `workspaceQueryKey(workspaceId, "automation", "runs", ruleId)`, the same prefix as `automationQueryKeys`, so the gap recovery that already runs for every other context reaches it, and the integration test proves a run that finished while a frame was lost is shown as finished after the gap, with the other workspace's key not invalidated. Line 1: the durable query is J01. No new recovery code was needed. Not run in this lane: a real socket drop, real e2e.

## Capability M. Entitlement integration

### UC-AUT-M01 Creating a rule respects the plan limit
- Capability: AUT-013 Entitlement integration
- Actors and permission: as A01.
- Preconditions: a plan capacity fact from Billing (`AutomationRule` capability).
- Input: create.
- Output: allowed, or rejected with "limit reached"; the capacity consume and the rule create share one transaction.
- Main flow: ask Billing for the capability, never for the plan name.
- No-op / rejection / concurrency / retry: concurrent creates lose the last slot cleanly (rollback); a retry reuses the rule id as operation id.
- UI states: limit-reached notice with an upgrade path.
- Rules: automation.md §72, §73 AUT-023; AIREQ052, AIREQ053.
- Acceptance: Given 0 slots left, When creating, Then rejected and no rule exists.
- Evidence: BE `CreateAutomationRuleCommandHandler`, `IBillingCapabilityFacts` · FE generic error toast only · Design none · Tests T-AA `CreateAutomationRuleBillingGateTests` · Real e2e none
- State: DONE — Line 1: Application `BillingCapacityActionsTests.Consume_WhenCapacityExhausted_ThrowsFeatureLimitExceeded_...` (Billing refuses the slot with `Billing_Usage_FeatureLimitExceeded`), `AutomationRuleCapacityTests`, `AutomationRuleSwitchVersionTests.StaleVersion_IsRefused_AndTheRuleAndItsSlotAreUntouched`, `CreateAutomationRuleDraftCapacityTests`. A Draft takes no slot, so the plan limit is met when a rule is turned on. Line 2: web `workspace-rules-plan-limit` (the refusal is told under that rule's switch with a link to the plans, the switch stays off; the limit is read by its stable code) and `workspace-rules-toggle`; state test `workspace-automations-failure.unit.test.ts`. Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-M02 Deleting a rule frees its slot
- Capability: AUT-013 Entitlement integration
- Actors and permission: as A05.
- Preconditions: rule deleted.
- Input: delete.
- Output: one slot released with a stable release identity.
- Main flow: see A05.
- No-op / rejection / concurrency / retry: a retry never releases twice.
- UI states: none.
- Rules: AIREQ053.
- Acceptance: Given a retried delete, Then capacity rises by one.
- Evidence: BE `DeleteAutomationRuleCommandHandler.ReleaseOperationId` · FE none · Design none · Tests T-AA `CreateAutomationRuleBillingGateTests` · Real e2e none
- State: DONE — Line 1: Application `AutomationRuleCapacityTests.RetriedDelete_ReleasesTheSlotOnce_UnderOneStableIdentity` (a retry finds the rule gone and releases nothing; the release identity names the rule, the step and the version, never the time), `DeleteEnabledRule_ReleasesItsSlot`, `DeleteDraft_ReleasesNothing`; `BillingCapacityActionsTests.Release_SameOperationTwice_ReturnsAlreadyReleased_NoSecondEffect` (the same identity twice raises capacity once). Line 2: the use case has no UI state of its own; `workspace-rules-delete` covers the confirm. Design: none for this use case.

### UC-AUT-M03 What happens to rules on a plan downgrade
- Capability: AUT-013 Entitlement integration
- Actors and permission: system on Billing facts; the notice is for the Owner, who may see billing (ViewBilling).
- Preconditions: the account moves to a plan that allows fewer rules than are turned on.
- Input: the plan of the account, read when a rule is turned on and when the page opens.
- Output: Lead decision (2026-10-30): existing rules keep running and stay editable; another rule is turned on only when there is room again; history is kept. The same decision pauses premium triggers or actions with a visible reason; none exists today, so nothing is paused.
- Main flow: 1. The plan changes. 2. Every rule that is on keeps running. 3. The page says how many are on and how many the plan allows. 4. Turning on another rule is refused until fewer than the limit are on.
- No-op / rejection / concurrency / retry: the plan change itself touches no rule, so a repeated or late Billing fact changes nothing. The refusal carries `planReason` `limit_reached`.
- UI states: for the Owner a limit notice above the rules, with a link to the plans; an Admin reads the reason when turning on a rule is refused. Without an answer from Billing there is no notice, and the server still refuses.
- Rules: automation.md §72, §73 AUT-023; UC-AUT-M04 for what counts.
- Acceptance: Given 7 rules that are on and a new limit of 5, Then all 7 run and can be edited, a Draft can be saved, turning it on is refused, and after 3 are turned off it can be turned on.
- Evidence: BE `AutomationRuleCapacity`, `BillingCapacityActions` · FE `frontend/packages/product/work-management/web/src/components/workspace-automations/workspace-automations-page.tsx`, `frontend/apps/web/src/routes/workspaces/$workspaceId/automations.tsx` · Design none (the notice follows the pause notice of the same page) · Tests `AutomationPlanDowngradeAppRoleTests` (application login, row-level security enforced), `workspace-automations-page.interaction.component.test.tsx`, `automations-plan-limit.component.test.tsx` (the Owner reads the notice, an Admin asks for nothing) · Real e2e none
- State: DONE — the limit counts per workspace today; whether the plan means the whole account is an open owner question of Billing.

### UC-AUT-M04 Only enabled rules count toward the limit
- Capability: AUT-013 Entitlement integration
- Actors and permission: as A01.
- Preconditions: owner decision 44 (OD3).
- Input: create, enable, disable.
- Output: Draft and Disabled rules use no slot; Enable consumes one and may be rejected at the limit; Disable releases.
- Main flow: move the consume from create to enable.
- No-op / rejection / concurrency / retry: enable is idempotent on the rule id.
- UI states: limit notice on the enable switch.
- Rules: owner decision 44 (OD3); AIREQ053.
- Acceptance: Given a limit of 3 and 3 enabled rules, When creating a Draft, Then it saves; When enabling it, Then rejected.
- Evidence: BE `AutomationRuleCapacity`, `CreateAutomationRule` (no slot), `SetAutomationRuleEnabled` (consume, release on disable), `DeleteAutomationRule` (release if held) · FE none · Design none · Tests T-AA `CreateAutomationRuleDraftCapacityTests`, `AutomationRuleCapacityTests`; integration `Billing/BillingCapacityFlowIntegrationTests.cs` (CI only) · Real e2e none
- State: DONE — Line 1: Application `CreateAutomationRuleDraftCapacityTests`, `AutomationRuleCapacityTests` (enable consumes one slot, enabling an enabled rule consumes nothing more, disable and delete release a held slot, a Draft holds none, a new enable cycle is a new effect), `AutomationRuleSwitchVersionTests`. Decision: a rule the platform turns off keeps its slot until a person enables, disables or deletes it (`EnableOfAutoDisabledRule_KeepsItsSlotAndConsumesNothing`, `DisableAutoDisabledRule_ReleasesTheSlotItStillHolds`), so a pause the system made never costs the person their place. Line 2: web `workspace-rules-plan-limit` (the limit notice sits on the rule's switch). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

## Capability N. Hardening and observability

### UC-AUT-N01 Operators see backlog and failure metrics
- Capability: AUT-014 Hardening/observability
- Actors and permission: a signed-in platform operator (operator console only). A tenant token gets 401.
- Preconditions: none.
- Input: the runs and the rules of every workspace.
- Output: how many runs wait and are in progress and how old the oldest of each is; Current, Lagging (a run waits or stays unfinished for 5 minutes) or Stalled (1 hour); the runs that finished in the last 24 hours and the failed ones by failure class; the rules the platform stopped, by reason. Codes, counts and ages only: no workspace, rule, person, payload or stored text.
- Main flow: 1. The operator opens Automation in the console. 2. The API reads one owner-defined function under the operator login. 3. Refresh reads it again.
- Alert: the worker checks the same queue each 30 seconds with the same limits. The `automation` check on `/health` turns Degraded or Unhealthy, the worker writes one log line at each change, and the gauges `automation_queued_count`, `automation_queued_oldest_age_ms`, `automation_running_count` and `automation_running_oldest_age_ms` follow. Sending the alert to a person belongs to the monitoring of the installation; the repository ships no receiver.
- No-op / rejection / concurrency / retry: read only. A stop reason without a code counts as `other`, never as its text.
- UI states: loading, error, no run waits, no run has finished, no rule is stopped.
- Rules: automation.md §92; AIREQ114, AIREQ113.
- Acceptance: Given a growing backlog, Then an alert fires.
- Evidence: BE `056_automation_health.sql`, `OperatorAutomationHealth.cs`, `AutomationBacklogPolicy.cs`, `AutomationStopCodes.cs`, `AutomationHealthCheck.cs`, route `GET /operator/v1/automation/health` · FE `frontend/apps/operator/src/screens/automation.tsx` · Design none (the console has no drawn boards; the screen follows Projections) · Tests `OperatorAutomationHealthIntegrationTests` (enforced logins: the queue ages into Lagging and Stalled, the alert follows and clears, failures by class for the last day only, stopped rules by code, a tenant token and the other logins are refused), `AutomationBacklogTests`, `MetricsServiceTests` · Real e2e `operator-automation.real.e2e.spec.ts`
- State: DONE (2026-12-25).

### UC-AUT-N02 Follow one fact to its execution by correlation id
- Capability: AUT-014 Hardening/observability
- Actors and permission: operators.
- Preconditions: none.
- Input: correlation id.
- Output: the source event, execution and actions share a correlation id; message, operation and correlation ids stay distinct.
- Main flow: the envelope carries the correlation id.
- No-op / rejection / concurrency / retry: none.
- UI states: none.
- Rules: AIREQ111, AIREQ112.
- Acceptance: Given an execution, Then the logs for the source event and the action share the id.
- Evidence: BE `EnvelopeBuilder`, `AutomationTriggerContext.CausationId` · FE none · Design none · Tests T-AI `AutomationWorkEventRuntimeChainIntegrationTests` · Real e2e none
- State: DONE — Line 1: the source fact's correlation id travels onto the durable dispatch intent and stays distinct from the message id: Integration `AutomationWorkEventRuntimeChainIntegrationTests.CreatedWorkEvent_CorrelationId_ReachesTheStagedDispatchIntent_AndStaysDistinctFromTheMessageId` publishes a created-item fact with a known correlation id through the real consumer and reads the staged `automation.n8n-dispatch-requested` outbox message with the same id; the trigger context keeps the cause (`AutomationTriggerContext.CausationId`). Not asserted: the id on the provider call itself, which the n8n adapter does not carry. Line 2: no UI by design. Design: none. Not run in this lane: real e2e.

### UC-AUT-N03 A stuck provider claim is recovered under control
- Capability: AUT-014 Hardening/observability
- Actors and permission: operators with a governed, audited procedure.
- Preconditions: a queued provider claim stays stale.
- Input: execution id.
- Output: the operator decides reconcile or fail; no automatic re-fire.
- Main flow: a runbook.
- No-op / rejection / concurrency / retry: the freshness of a claim never grants re-fire.
- UI states: none.
- Rules: AIREQ072, AIREQ073, AIREQ117.
- Acceptance: Given a stale claim, Then the system does not call the provider again by itself.
- Evidence: BE `N8nDispatchUseCase` · FE none · Design none · Tests T-AI `AutomationN8nDurabilityIntegrationTests` · Real e2e none
- State: DONE — Line 1: the system never re-fires a provider call for a claim, however stale (Integration `AutomationN8nDurabilityIntegrationTests`: `StaleProcessingWithQueuedExecution_OperatorSweep_NoProviderCallAndClaimUntouched` leaves a stale Queued residue and its claim for the operator, `CrashAfterPrepareCommit_StaleRunningResidue_DoesNotRefireAndSettlesFailedWithReconciliation` settles a Running one as unknown). The operator procedure is the runbook "Stuck provider claim" in `backend/docs/operations/configuration-and-runtime.md`: find the run, ask n8n by the execution id, decide received or not received, record who decided and why, and make the change in one transaction under the change process. Decision: version one has no in-app operator action; the catalog's main flow for this use case is a runbook, and the decision record is the audit. Line 2: none. Design: none. Not run in this lane: real e2e.

### UC-AUT-N04 No reusable secret in a rule
- Capability: AUT-014 Hardening/observability
- Actors and permission: as A01.
- Preconditions: none.
- Input: action configuration.
- Output: provider secrets live in Integrations behind a reference; rule configuration holds only the connection reference or webhook path; history and logs redact.
- Main flow: validators reject secret-like fields.
- No-op / rejection / concurrency / retry: none.
- UI states: validation error.
- Rules: automation.md §85, §86 AUT-029; AIREQ113.
- Acceptance: Given a config with `apiKey`, Then rejected.
- Evidence: BE `AutomationSecretFieldGuard`, `AutomationActionValidator`, `AutomationTriggerValidator`, `AutomationRuleCodes` · FE none · Design none · Tests T-AD `AutomationSecretFieldGuardTests`, `AutomationActionValidatorTests` · Real e2e none
- State: DONE — Line 1: Domain `AutomationSecretFieldGuardTests` and `AutomationActionValidatorTests` (run: a secret-like property name at any depth, or a `Bearer ` value, is refused with `Automation_Configuration_SecretFieldNotAllowed`; matching is by substring, so `tokenId` is refused too). Line 2: web `workspace-rules-field-error` (the refusal is told at the actions: a rule cannot hold a password, token or key) and state test `workspace-automations-failure.unit.test.ts` (the code maps to that message); the run history shows only the sentence of a failure's stable class, never stored text (`workspace-rules-runs`). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-N05 Tenant isolation of rules and executions
- Capability: AUT-014 Hardening/observability
- Actors and permission: system.
- Preconditions: two workspaces and two accounts.
- Input: reads and writes.
- Output: a user of W1 never sees, changes or triggers W2 rules or executions; the answer is the same NotFound.
- Main flow: pipeline permission plus RLS on `automation_rules` and `automation_executions`.
- No-op / rejection / concurrency / retry: none.
- UI states: not found.
- Rules: AIREQ104, AIREQ110; RULE.md tenant invariants.
- Acceptance: Given a W2 rule id, When a W1 Manager calls update, Then NotFound.
- Evidence: BE `AutomationRuleConfiguration`, `AutomationExecutionConfiguration` · FE none · Design none · Tests T-AA `AutomationBoardScopeAuthorityTests`; Rls `backend/tests/Notrelix.Integration.Tests/Rls/AutomationTenantIsolationTests.cs` · Real e2e none
- State: DONE — Line 1: Integration `Rls/AutomationTenantIsolationTests` (4 tests, run on real Postgres in this lane: under the application login a workspace sees only its own rules and executions, cannot update or delete another's, and inserts into another workspace are refused with 42501), `CreateAutomationRulePipelineTests` (another workspace's owner cannot create, edit, delete, restore or list rules), Application `AutomationBoardScopeAuthorityTests`. Line 2: a rule or run of another workspace answers NotFound; the web says the run is gone (`workspace-rules-cancel-refused`). Design: the shipped surface is the board settings Automation section in the Final-Settings shell (stories Default, Empty, Loading, Error and ReadOnly in the UI evidence manifest, axe in `test:ui:a11y` on CI); the Final-Automation editor (`automation-*.tsx`) is fixture-only and not wired to the backend, and no 1 px box-tree spec exists for the rules section. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, real e2e.

### UC-AUT-N06 Pause all automation of a workspace
- Capability: AUT-014 Hardening/observability
- Actors and permission: Owner and Admin.
- Preconditions: none.
- Input: pause or resume.
- Output: no rule of the workspace starts executions while paused; running ones finish; rules keep their own state.
- Main flow: a workspace switch read by the evaluator.
- No-op / rejection / concurrency / retry: pausing twice is a no-op; the switch carries an expected version.
- UI states: banner while paused.
- Rules: automation.md §71. (enterprise baseline)
- Acceptance: Given the switch on, When facts arrive, Then no execution starts.
- Evidence: BE GET `/api/v1/workspaces/{workspaceId}/automations/switch`, POST `.../switch/pause` and `.../switch/resume` (Automation.Switch.Get, Pause, Resume), `SetWorkspaceAutomationPausedCommand`, `WorkspaceAutomationSwitch`, `N8nAutomationRuleEvaluator`, audit `AutomationWorkspacePaused` and `AutomationWorkspaceResumed` · FE `WorkspaceAutomationsPage` (banner, Pause with confirmation, Resume), `useWorkspaceWideAutomations` · Design none · Tests T-AD `WorkspaceAutomationSwitchTests`, T-AA `WorkspaceAutomationPauseTests`, T-II `AutomationWorkspacePauseAppRoleTests`, MOCK-AUT `automation-switch.unit.test.ts`, architecture `request-execution-baseline.json` · Real e2e none
- State: DONE — Run: `WorkspaceAutomationSwitchTests` (Domain: first pause, pause twice is a no-op, resume and pause move the version), `WorkspaceAutomationPauseTests` (Application: a paused workspace starts nothing, keeps the fact as a Skipped execution with `automation.workspace-paused` once per fact, dispatches nothing, leaves the rule on; another workspace still runs; a resume lets the next fact run; a paused board occurrence reads no item and keeps one record; pause twice with the current version is a no-op with one audit row; a stale version is a 412; resuming a never-paused workspace creates nothing) and Integration `Rls/AutomationWorkspacePauseAppRoleTests` (application role on real Postgres: Owner and Admin pause and resume with the version they read, stale 412, two audit rows; a Member and the Owner of another workspace are refused; one workspace's pause is invisible to another) with `TenantPolicyFastPathRlsTests` and `MigrationUpgradeAndRecoveryTests` for the new table `automation.workspace_automation_switches` (migration `AddWorkspaceAutomationSwitch`, policies in `008` and `031` like `automation.scheduled_jobs`). The evaluator reads the switch once per fact before any other check, so a paused workspace changes no rule and a running execution finishes. The workspace Automation page shows the banner with Resume and a Pause button that asks first (`workspace-automations-page.interaction.component.test.tsx`), mock handlers and `automation-switch.unit.test.ts`. Not run in this lane: Storybook axe and the 1 px diff (existing stories pass no switch), real e2e. Not covered: a manual rerun of a failed step is not stopped by the switch.

# Integrations (INT)

## Capability A. Connector catalog

### UC-INT-A01 See what can be connected
- Capability: INT-001 Connector catalog
- Actors and permission: workspace Owner and Admin (ManageIntegrations). Members see no catalog, but keep using connected integrations on their boards (design note).
- Preconditions: workspace visible to the actor.
- Input: `workspaceId`.
- Output: the catalog (Google Calendar, Slack, outgoing webhook), whether each provider is configured on the server (client id and secret present), and the workspace's connections.
- Main flow: 1. Open Integrations. 2. Backend returns catalog and connections. 3. A provider without configuration shows "Not configured" and no Connect button.
- No-op / rejection / concurrency / retry: a caller without ManageIntegrations gets NotFound; revoked or deleted connections are not listed.
- UI states: loading, empty, error, permission denied.
- Rules: integrations.md §6, §110 INT-036; AIREQ056, AIREQ098.
- Acceptance: Given no client id for Slack, Then Slack shows "Not configured" and cannot be connected.
- Evidence: BE GET `/api/v1/workspaces/{workspaceId}/integrations/` (Integrations.Connections.List), `IntegrationCatalog` · FE FE-INT · Design `Final-Integrations` · Tests T-II `CalendarConnectionFlowIntegrationTests`, MOCK-INT · Real e2e E2E-INT
- State: DONE — Run: the list is bounded by construction, so no paging contract is needed (the same call as DEF-3 for rules): one live connection per OAuth provider (`CompleteIntegrationAuthorizationCommandHandler` reuses it) and at most `MaxWebhooksPerWorkspace` (10) webhooks; `IntegrationConnectionLifecycleTests.cs` (limit, other workspace not counted). A provider without client id and secret shows "Not configured" and no Connect button: mock e2e `integrations.mock.e2e.spec.ts` (Google Calendar), real e2e `integrations.real.e2e.spec.ts`. A Member gets the permission-denied page: `integrations.interaction.component.test.tsx` (member surface) and `integrations-view.unit.test.ts`. Design: the `Workspace/Integrations` stories (list default, empty, loading, error, member) are in the UI evidence manifest with committed 1 px snapshots and axe in `test:ui:a11y` and `test:ui:visual` on CI; this pass leaves their drawn DOM unchanged (the new delivery-log states render only for a live log), so the snapshots stand. Not run in this lane: Storybook axe and the 1 px diff.

### UC-INT-A02 Show planned providers as "coming soon"
- Capability: INT-001 Connector catalog
- Actors and permission: Owner and Admin.
- Preconditions: Billing capability facts for gated providers (BIL-002).
- Input: none.
- Output: cards for Microsoft OneDrive and SharePoint, Teams and Power BI with no Connect button; gated by plan from Billing capabilities, never from the plan name.
- Main flow: catalog entries marked `comingSoon`.
- No-op / rejection / concurrency / retry: no adapter, so nothing can be connected.
- UI states: coming-soon card, plan-gated card.
- Rules: owner decision 45 (3 providers plus "coming" cards); integrations.md §88.
- Acceptance: Given the catalog, Then planned providers show as unavailable and cannot start authorization.
- Evidence: BE GET `/api/v1/workspaces/{workspaceId}/integrations/` (Integrations.Connections.List, `comingSoon` on the catalog entry), `IntegrationCatalog.ComingSoon`, `StartIntegrationAuthorizationQueryHandler` (refusal `integrations.provider.coming-soon`) · FE `IntegrationsListSurface` coming-soon card, `catalogOf` · Design `Final-Integrations` · Tests T-AA `IntegrationCatalogComingSoonTests`, MOCK-INT `integrations-coming-soon.unit.test.ts` · Real e2e none
- State: DONE — Run: `IntegrationCatalogComingSoonTests` (Application: the list carries Microsoft OneDrive and SharePoint, Microsoft Teams and Power BI with `comingSoon` true and never configured, next to the three connectable providers unchanged; starting an authorization for each is refused with `integrations.provider.coming-soon`, the OAuth client and the state protector are never called; none is in the connectable catalog, so no connection, token or callback can exist for them). The catalog entry is `IntegrationCatalogEntryDto.ComingSoon`; the planned providers have no adapter and are not in `IntegrationCatalog.All`. Web: the card shows "Coming soon" in place of the Connect button in both list layouts (`integrations.interaction.component.test.tsx`), `integrations-view.unit.test.ts`, mock handler and `integrations-coming-soon.unit.test.ts`. Not built: the plan-gated variant of a card, because it needs a Billing capability fact for a provider that has an adapter and none has (UC-BIL, BIL-002); it follows when the first of these providers is built. Not run in this lane: Storybook axe and the 1 px diff (the existing stories carry no coming-soon card), real e2e.

### UC-INT-A03 Marketplace and plugins (enterprise baseline)
- Capability: INT-001 Connector catalog
- Actors and permission: Owner and Admin install; Members use.
- Preconditions: none; the product docs have no marketplace or plugin concept.
- Input: a listed connector from a reviewed directory.
- Output: Lead decision (2026-10-30): version one ships first-party connectors only. A directory of third-party apps is out of scope until a security review process exists. No third-party code runs inside Notrelix; any extension is an outbound webhook or an API client with a scoped token. When a directory is added, an admin allow-list decides what members may install, each app shows requested scopes, and an app can be removed at any time with its grants revoked.
- Main flow: none built.
- No-op / rejection / concurrency / retry: installing an unlisted app is refused.
- UI states: directory, scope review, installed list.
- Rules: integrations.md §107 threat model, §108 INT-035, §110 INT-036; baseline: [Slack authentication and scopes](https://api.slack.com/authentication). (enterprise baseline)
- Acceptance: Given an allow-list without app X, When a member tries to install X, Then it is refused.
- Evidence: BE `IntegrationCatalog.All` (first-party providers only), `StartIntegrationAuthorizationQueryHandler` (refusal `integrations.provider.unknown` for any key outside the catalog or not installed by OAuth) · FE the Integrations page (`IntegrationsListSurface`, UC-INT-A01 and A02) is the catalog · Design `Final-Integrations`, `Ecosystem` · Tests `backend/tests/Notrelix.Application.Tests/Features/Integrations/IntegrationCatalogUnlistedProviderTests.cs` · Real e2e none
- State: DONE — Lead decision (2026-12-18, owner delegated): version one is the in-app catalog of the built-in providers only (Google Calendar, Slack, outgoing webhook, plus the coming-soon cards of UC-INT-A02); it is the Integrations page of UC-INT-A01, so no second page is built. A third-party directory, plugin execution and an admin allow-list stay out of scope until a security review process exists: the catalog is code, so "an unlisted app" is any key outside it, and installing one is refused with `integrations.provider.unknown` and builds no authorization address or state (`IntegrationCatalogUnlistedProviderTests`: the catalog lists exactly the first-party keys; an unknown key and the non-OAuth webhook key are refused and the OAuth client and state protector are never called).

## Capability B. Connection lifecycle

### UC-INT-B01 Connect an outgoing webhook
- Capability: INT-002 Connection lifecycle
- Actors and permission: Owner and Admin (ManageIntegrations on the workspace).
- Preconditions: fewer than the per-workspace webhook maximum; the address passes the SSRF policy (https, public address; in Development http and private networks are allowed).
- Input: `url`.
- Output: an Active connection with a generated signing secret returned once; 201.
- Main flow: 1. Choose Webhook. 2. Enter the address. 3. Backend validates, stores the secret behind a reference, creates the connection. 4. A one-time dialog shows the secret.
- No-op / rejection / concurrency / retry: a refused address returns a validation error on `url`; over the limit is rejected; there is no Idempotency-Key on purpose: the answer carries the signing secret, which the replay store must never hold. A retry after a lost response is refused with 409 `integrations.webhook.already-connected` (same address live in the workspace) instead of creating a second connection; the member disconnects the first (its secret was never seen) and connects again.
- UI states: validation error, one-time secret dialog, pending, permission denied.
- Rules: integrations.md §7, §15, §16 INT-005, §20; AIREQ055, AIREQ060.
- Acceptance: Given a public https address, Then a connection and a secret are returned once; Given a private address in production, Then refused.
- Evidence: BE POST `/api/v1/workspaces/{workspaceId}/integrations/webhooks` (Integrations.Webhooks.Connect), `ConnectWebhookCommandHandler`, `WebhookAddressPolicy` · FE FE-INT, `IntegrationSecretDialog` · Design `Final-Integrations` · Tests T-ID `WebhookConnectionStateTests`, MOCK-INT · Real e2e E2E-INT
- State: DONE — Run: IntegrationConnectionLifecycleTests.cs (Application suite: address refusal, limit, retry refused as already-connected, secret only in the connect answer, other workspace not counted) and IntegrationConnectionCrossTenantTests.cs (application role: another workspace's Owner is refused and nothing is created). No Idempotency-Key on purpose, see the No-op line.

### UC-INT-B02 Pause a connection
- Capability: INT-002 Connection lifecycle
- Actors and permission: Owner and Admin.
- Preconditions: connection Active.
- Input: `connectionId`.
- Output: status Paused; no deliveries are sent or fanned out.
- Main flow: POST pause.
- No-op / rejection / concurrency / retry: pausing a Paused connection is a no-op that bumps no version (no expected version and no key: the command names the target state, so a repeat converges); a Revoked or Expired one is refused; wrong workspace is NotFound.
- UI states: switch, pending, error.
- Rules: integrations.md §8 INT-002, §102; AIREQ055.
- Acceptance: Given an Active webhook, When paused, Then a new Work fact creates no delivery.
- Evidence: BE POST `.../integrations/{connectionId}/pause` (Integrations.Connections.Pause) · FE FE-INT · Design `Final-Integrations` · Tests T-ID `IntegrationConnectionTests`, T-II `WebhookFanOutRuntimeChainIntegrationTests`, MOCK-INT · Real e2e E2E-INT
- State: DONE — Run: IntegrationConnectionLifecycleTests.cs (pause, repeat is a no-op that bumps no version, expired refused, disconnected not found, other workspace not found) and IntegrationConnectionCrossTenantTests.cs (application role, 3 tests). No expected version or key on purpose: the command names the target state, so a repeat or a late repeat converges.

### UC-INT-B03 Resume a connection
- Capability: INT-002 Connection lifecycle
- Actors and permission: Owner and Admin.
- Preconditions: connection Paused.
- Input: `connectionId`.
- Output: status Active; deliveries resume for new facts only (nothing is held or replayed, I03).
- Main flow: POST resume.
- No-op / rejection / concurrency / retry: resuming an Active connection is a no-op that bumps no version (same decision as B02).
- UI states: switch, pending, error.
- Rules: as B02.
- Acceptance: Given a Paused webhook, When resumed, Then a later fact creates one delivery.
- Evidence: BE POST `.../integrations/{connectionId}/resume` (Integrations.Connections.Resume) · FE FE-INT · Design `Final-Integrations` · Tests T-ID `IntegrationConnectionTests`, MOCK-INT · Real e2e E2E-INT
- State: DONE — Run: as B02 (resume, repeat is a no-op, disconnected not found, other workspace refused). Same decision on version and key as B02.

### UC-INT-B04 Disconnect a connection
- Capability: INT-002 Connection lifecycle
- Actors and permission: Owner and Admin.
- Preconditions: connection exists.
- Input: `connectionId`.
- Output: status Revoked; active calendar bindings deactivated; stored secret retired after commit; business resources created through the connection are kept as plain links; nothing else is deleted.
- Main flow: 1. Choose Disconnect. 2. Confirm the impact. 3. Backend revokes and deactivates. 4. The consumer retires the secret.
- No-op / rejection / concurrency / retry: disconnecting a Revoked connection is a no-op (204, no second revocation fact); queued work does not run with a retired secret (L02); the provider grant is revoked at the provider after commit, best effort: a failure is retried 3 times, then recorded, and the disconnect is never blocked (DEF-8 fixed).
- UI states: destructive confirmation, pending, error.
- Rules: integrations.md §49 INT-017, §97 INT-033, §101, §102, §104 INT-034; AIREQ063, AIREQ092; owner decision 45.
- Acceptance: Given an Active webhook, When disconnected, Then it no longer receives deliveries and is absent from the list.
- Evidence: BE DELETE `.../integrations/{connectionId}` (Integrations.Connections.Disconnect), `IntegrationConnectionRevokedConsumer`, `IntegrationProviderGrantRevoker` · FE FE-INT, `IntegrationDisconnectDialog` · Design `Final-Integrations` · Tests T-ID `IntegrationConnectionDeletionLifecycleTests`, MOCK-INT · Real e2e E2E-INT
- State: DONE — Built and run: `IntegrationProviderGrantRevoker` (Google `oauth2.googleapis.com/revoke` with the refresh token, Slack `auth.revoke` with the access token as bearer) is called by `IntegrationConnectionRevokedConsumer` before the stored secret is destroyed. Best effort and idempotent: a token the provider says is already gone (Google 400 `invalid_token`; Slack `invalid_auth`, `token_revoked`, `token_expired`, `account_inactive`) is a success; 429, 5xx and network failures are redelivered 3 times (2 s, 10 s, 30 s), then the failure is recorded as audit action `IntegrationProviderRevokeFailed` and the secret is destroyed anyway, so a provider outage never blocks the disconnect; a terminal refusal is recorded the same way without redelivery. A success is recorded as `IntegrationProviderGrantRevoked`. A second disconnect raises no second fact and a redelivered fact finds the secret destroyed, so the provider is called once. Only the provider and the status code reach the log; a token never does. Tests (fake HTTP handler, no live call): `IntegrationProviderGrantRevokerTests` (19) and `IntegrationConnectionRevokedConsumerTests` (Infrastructure suite), the real consumer in `IntegrationCredentialStorageIntegrationTests` and `CalendarConnectionFlowIntegrationTests`. Proved earlier: disconnect is idempotent (204 on repeat), another workspace is refused (IntegrationConnectionCrossTenantTests.cs). Not here: impact counts in the dialog (UC-INT-B05); a live call needs the owner's Google and Slack OAuth apps.

### UC-INT-B05 See the impact before disconnecting
- Capability: INT-002 Connection lifecycle
- Actors and permission: Owner and Admin.
- Preconditions: connection exists.
- Input: `connectionId`.
- Output: counts of links created, rules that use it, held operations, boards affected.
- Main flow: the disconnect dialog reads a preview.
- No-op / rejection / concurrency / retry: read only.
- UI states: loading, counts, error.
- Rules: integrations.md §97, §104; owner decision 45 (disconnect keeps created links).
- Acceptance: Given a connection used by 2 rules, Then the dialog says 2 rules will stop.
- Evidence: BE `GetIntegrationDisconnectImpact` (`GET .../integrations/{connectionId}/disconnect-impact`, ManageIntegrations) with `ConnectionActivityUsageAndImpactTests` (a connection used by 2 enabled rules reports 2 rules stopping, plus 1 board, 4 queued runs, 1 held delivery and 2 links that stay; a made-up id is NotFound; no secret in the body) · FE `integrations.interaction.component.test.tsx` (the dialog names the stop and keep lines, and draws the counting and failed states without blocking confirm) · RLS `IntegrationConnectionReadsNonMemberTests` (a stranger gets the same answer for a real and a made-up id; a Member without ManageIntegrations gets 403) · Design `Final-Integrations` · Real e2e none.
- State: DONE — Run: the disconnect dialog reads the impact and states the rules that stop, the boards affected, the queued runs that stop, the held deliveries and the links that stay; loading and failed states are drawn and confirm stays available. Decision: the count of rules uses the `connectionId` identity in an action's configuration (AUT-029); no rule-side writer sets that identity yet, so on a live workspace the rules line reads 0 until one exists. That writer is the remaining gap and is listed under UC-AUT-D09.

### UC-INT-B06 Connect again after a disconnect
- Capability: INT-002 Connection lifecycle
- Actors and permission: Owner and Admin.
- Preconditions: a Revoked connection of the same provider.
- Input: authorization as C01.
- Output: a new logical connection (a Revoked one is never revived); a different provider account asks for explicit confirmation.
- Main flow: as C01, C02.
- No-op / rejection / concurrency / retry: the existing-connection lookup ignores Revoked ones.
- UI states: confirm dialog when the provider account changed (named accounts, confirm, cancel, pending).
- Rules: integrations.md §99, §100; AIREQ058.
- Acceptance: Given a Revoked Google connection, When authorizing again, Then a new connection is created.
- Evidence: BE `CompleteIntegrationAuthorizationCommandHandler`, `IntegrationAccountChange`, `IntegrationOAuthClient` · FE `integrations.tsx`, `IntegrationAccountChangeDialog` (`integrations-surface.tsx`), FE-INT · Design `Int-Var-Disconnect-Reconnect` (canvas Automation + Integrations + Platform) · Tests `CompleteIntegrationAuthorizationCommandHandlerTests.cs`, `IntegrationOAuthClientTests.cs`, `IntegrationOAuthCallbackRedirectTests.cs`, `integrations-view.unit.test.ts`, `integrations.interaction.component.test.tsx` (run) · Real e2e none
- State: DONE — Run: `CompleteIntegrationAuthorizationCommandHandlerTests.cs` (Application suite, 18 tests): a Revoked connection is never revived, connecting again creates a new connection with its own id and the Revoked one stays Revoked; with the same provider account it just connects; with a different account (compared with the last disconnected connection of the same provider in this workspace, never another workspace's) nothing is stored and the failure carries both account names; after the member confirmed, the new connection is created. The callback redirects with `error=account-changed&provider=&previous=&next=` (`IntegrationOAuthCallbackRedirectTests.cs`, API suite); the page opens the confirm dialog ("Connect with a different account?": last time, this time, a new connection, the old one not restored) and Confirm starts the authorization again with `acceptAccountChange=true` in the signed state (`integrations-view.unit.test.ts`, `FUI[workspace.integrations:account-change]` in `integrations.interaction.component.test.tsx`: both names shown, Cancel starts nothing, Confirm once, disabled while pending). The account is named by the provider at the token exchange: Google by the `sub` and `email` of the id_token (scopes `openid` and `email` added), Slack by the team id and name (`IntegrationOAuthClientTests.cs`); a connection stores its name (`provider_account_name`, migration `AddIntegrationProviderAccountName`) and shows it as the "Provider account" row. Decisions: an account the provider did not name on either side cannot be compared and is accepted as before; the confirmation is stateless (the one-time code is dropped at the refusal and the member passes the provider again after confirming), so no token is parked anywhere; the dialog has no icon. Design: the `AccountChangeDialog` story is in the UI evidence manifest (light and dark) after the Int-Var-Disconnect-Reconnect board; not run in this lane: the 1 px visual snapshot (scheduled suite) and a box-tree spec (the board is not in `docs/design/mockups/2026-10/src` for `render.py`).

### UC-INT-B07 Read one connection in detail
- Capability: INT-002 Connection lifecycle
- Actors and permission: Owner and Admin.
- Preconditions: connection exists.
- Input: `connectionId`.
- Output: health, recent activity, granted scopes, what uses it.
- Main flow: a detail endpoint (not built); the web composes a reduced view from the list.
- No-op / rejection / concurrency / retry: wrong workspace is NotFound.
- UI states: loading, error, permission denied.
- Rules: integrations.md §7, §42; AIREQ098.
- Acceptance: Given a connection, Then the detail shows last success, last error and scopes.
- Evidence: BE `GetIntegrationConnection.cs`, `IntegrationConnectionEndpoints.cs` (GET detail), `IntegrationCatalog.cs` (`IntegrationConnectionDetailDto`) · FE `integrations.tsx` and `integrations-view.ts` (detail endpoint, scopes row) · Design `Final-Integrations` · Tests `GetIntegrationConnectionTests.cs` (run: Application suite), `Rls/IntegrationConnectionDetailNonMemberTests.cs` (not run: Docker) · Real e2e none
- State: DONE — Run: the detail screen now reads `GET .../integrations/{connectionId}` (`api.get`, `integrations.tsx`): the overview shows last success, last error (the callout) and the granted scopes ("Granted permissions" row, only when the provider reported any), and a webhook's recent activity is its delivery log (F05). Backend: `GetIntegrationConnectionTests.cs` (Application suite) and `Rls/IntegrationConnectionDetailNonMemberTests.cs`, `Rls/IntegrationConnectionCrossTenantTests.cs` (PostgreSQL, application role: a stranger and a made-up id both get NotFound). Web: `integrations-view.unit.test.ts` (scopes row present or absent); the mock backend serves the scopes. Decision: "what uses it" is empty on purpose: nothing in the product references an Integrations connection (an Automation webhook step goes through n8n, and an outgoing webhook receives the workspace's events as a whole), so the screen shows the events and scope the connection covers instead of a use list.

## Capability C. Provider authorization and OAuth

### UC-INT-C01 Start provider authorization
- Capability: INT-003 Provider authorization/OAuth
- Actors and permission: Owner and Admin (ManageIntegrations).
- Preconditions: the provider is configured (client id and secret) and is OAuth.
- Input: `provider` key.
- Output: the provider's authorization URL with a protected state (10 minute lifetime); least-privilege scopes only.
- Main flow: 1. Choose Connect. 2. Backend returns the URL. 3. The browser goes to the provider.
- No-op / rejection / concurrency / retry: an unknown or unconfigured provider is NotFound; PKCE S256 on the Google address, none on Slack (see the State line); the callback base address comes from configuration.
- UI states: pending redirect, error.
- Rules: integrations.md §13, §14 INT-004, §108 INT-035; AIREQ057, AIREQ059.
- Acceptance: Given a configured Slack, Then an authorization address with state is returned; a Member gets NotFound.
- Evidence: BE GET `.../integrations/{provider}/authorize` (Integrations.Connections.Authorize), `IntegrationOAuthStateProtector` · FE FE-INT · Design `Final-Integrations` · Tests T-II `CalendarConnectionFlowIntegrationTests` · Real e2e E2E-INT (only "Not configured" is proven)
- State: DONE — Run: Google's authorize address carries a PKCE S256 `code_challenge` and the code exchange proves it with the matching `code_verifier` (`IntegrationOAuthClientTests.cs`, Infrastructure suite, fake HTTP handler: the challenge matches the verifier, a code from another flow's state does not, Slack sends none, a refusing token endpoint gives no tokens). Stateless: the verifier is derived with HKDF-SHA256 from the provider client secret, salted with the protected `state`, so nothing new is stored and nobody holding only the redirect can compute it. Decision (DEF-9 closed): Slack is left without PKCE on purpose. Its PKCE is an app setting that makes the app a public client with no client secret, which is weaker than the secret this flow sends today and would need the owner's Slack app switched over; the state stays the CSRF guard there. Handler suites (`CompleteIntegrationAuthorizationCommandHandlerTests.cs`, 10 tests) still pass with the state handed to the exchange. A Member gets NotFound and an unconfigured provider is refused (pipeline, unchanged). Live provider checks need the owner's OAuth apps, so the proof is against fakes.

### UC-INT-C02 Complete authorization on the callback
- Capability: INT-003 Provider authorization/OAuth
- Actors and permission: the signed-in member returning from the provider; the command needs ManageIntegrations on the workspace named in the state.
- Preconditions: valid unexpired state.
- Input: `code`, `state`, optional `error`.
- Output: tokens exchanged and stored behind a reference; an Active connection (or an Expired or Error one reauthorized); redirect to the Integrations page with `connected=<provider>`.
- Main flow: 1. Provider redirects to the callback. 2. The state is validated. 3. The code is exchanged. 4. The connection and secret version are written.
- No-op / rejection / concurrency / retry: an invalid state redirects home; a refused or empty code redirects with `error=refused`; failure redirects with `error=failed`; a replayed code fails at the provider.
- UI states: success toast, error toast.
- Rules: integrations.md §9, §10, §14 INT-004, §15 INT-005; AIREQ058, AIREQ060.
- Acceptance: Given a valid code, Then one Active connection exists and no token is in any response.
- Evidence: BE GET `/api/v1/integrations/{provider}/callback` (Integrations.Connections.Callback), `CompleteIntegrationAuthorizationCommandHandler` · FE FE-INT (reads `connected` and `error`) · Design `Final-Integrations` · Tests T-II `CalendarConnectionFlowIntegrationTests`; Application `backend/tests/Notrelix.Application.Tests/Features/Integrations/CompleteIntegrationAuthorizationCommandHandlerTests.cs`; API `backend/tests/Notrelix.API.Tests/Integrations/IntegrationOAuthCallbackRedirectTests.cs` · Real e2e none
- State: DONE — Run: `CompleteIntegrationAuthorizationCommandHandlerTests.cs` (10 unit tests: unreadable, expired, other-member, other-workspace and other-provider states; refused exchange; provider not configured; success stores an opaque reference and no token is in the response; reauthorization of an expired connection) and `IntegrationOAuthCallbackRedirectTests.cs` (5 API redirect tests). Web: the page reads `connected` and names the provider that connected (it no longer falls back to Slack when the list has not loaded; `authErrorMessage` and `providerNameOf` in `integrations-view.unit.test.ts`). Live provider checks need the owner's OAuth apps, so the proof is against fakes.

### UC-INT-C03 A refused or failed authorization is explained
- Capability: INT-003 Provider authorization/OAuth
- Actors and permission: as C02.
- Preconditions: the member denied consent or the exchange failed.
- Input: callback with `error` or a failed exchange.
- Output: the member returns to Integrations with a clear message; no connection is created.
- Main flow: redirect with `error=refused` or `error=failed`.
- No-op / rejection / concurrency / retry: the member may try again.
- UI states: error toast, the list offers Connect again.
- Rules: integrations.md §14 INT-004.
- Acceptance: Given a denied consent, Then no connection exists and the message says it was refused.
- Evidence: BE callback endpoint (`IntegrationConnectionEndpoints.cs`) · FE FE-INT (`authErrorMessage` toast) · Design `Final-Integrations` · Tests API `backend/tests/Notrelix.API.Tests/Integrations/IntegrationOAuthCallbackRedirectTests.cs` · Real e2e none
- State: DONE — Run: `IntegrationOAuthCallbackRedirectTests.cs` (API: `error=refused` for a provider error and for a missing code, and `error=failed`; neither creates a connection). Web: the toast now tells the two apart (`authErrorMessage`: refused consent says it was refused and nothing was connected; any other failure says the provider did not complete it) and both tell the member to choose the provider again, which the list in front of them offers (`integrations-view.unit.test.ts`). Decision: the retry is the list's own Connect button, not a toast action, because the redirect carries no provider key to retry with.

### UC-INT-C04 Reauthorize an expired connection
- Capability: INT-003 Provider authorization/OAuth
- Actors and permission: Owner and Admin; the connector owner is told.
- Preconditions: connection Expired or Error.
- Input: authorization as C01.
- Output: the same logical connection returns to Active with a new secret version; configuration, history and mappings stay; nothing is held, so nothing resumes (I03, owner decision 2026-12-13).
- Main flow: banner "Uỷ quyền lại với Microsoft"; same provider account expected.
- No-op / rejection / concurrency / retry: a different provider account asks for confirmation (B06).
- UI states: reauthorize banner, held-work list.
- Rules: integrations.md §18, §19 INT-006, §99; AIREQ062; owner decision 45 (`reauthorization-required` status).
- Acceptance: Given an Expired connection, When reauthorized, Then it is Active again with the same id.
- Evidence: BE `CompleteIntegrationAuthorizationCommandHandler` (Expired and Error path, account check) · FE `integrations.tsx`, `integrations-view.ts` (callout and hint), `IntegrationAccountChangeDialog` · Design `Final-Integrations` (reauthorization state), `Int-Var-Disconnect-Reconnect` · Tests `CompleteIntegrationAuthorizationCommandHandlerTests.cs`, T-ID `ReconnectNoOpTests`, `integrations-view.unit.test.ts`, `integrations.interaction.component.test.tsx` (run) · Real e2e none
- State: DONE — Run: an Expired or Error connection is reauthorized in place when the provider account is the same: the same id returns to Active with a new secret version, configuration and history stay (`CompleteIntegrationAuthorizationCommandHandlerTests.cs`: `ExpiredConnection_IsReauthorizedInPlace_WithANewSecretVersion`, `ReauthorizingWithTheSameAccount_NeverAsks_AndKeepsTheConnection`; the account match is case-insensitive); a different account asks first and stores nothing (`ReauthorizingWithAnotherAccount_AsksFirst_AndStoresNothing`), and after the confirmation the old connection ends like a disconnect (grant revoked, secret destroyed, calendar bindings deactivated) and a new one is created (`ConfirmedAccountChange_EndsTheOldConnection_AndCreatesANewOne`). Web: the detail of an expired or withdrawn grant shows "Needs re-authorization" (the status stays an error value only for a grant problem, the health says `reauthorization-required`), the callout offers Re-authorize and now names the account to use ("Use the provider account that was connected (...). If you use another account, Notrelix asks before switching."), and the confirm dialog of B06 handles another account (`integrations-view.unit.test.ts`, `integrations.interaction.component.test.tsx`). Decisions: the `reauthorization-required` value is the sync health (I02, owner decision 45 as built), not a ninth status; the connector owner is not notified (UC-INT-I04 is a separate baseline use case) and held operations are not listed or resumed (nothing is held, owner decision 2026-12-13, UC-INT-I03: a skipped step is not resumed, reauthorization restores the secret and later work runs). Design: the existing `NeedsReauthorization` story and the new `AccountChangeDialog` story are in the UI evidence manifest; not run in this lane: the 1 px snapshots and a box-tree spec.

### UC-INT-C05 Ask for more provider permission
- Capability: INT-003 Provider authorization/OAuth
- Actors and permission: Owner and Admin.
- Preconditions: a new feature needs a scope the connection lacks.
- Input: requested scope.
- Output: the member sees what is added and consents again; nothing fails silently.
- Main flow: scope upgrade starts C01 with the extra scope.
- No-op / rejection / concurrency / retry: until consent, the feature is disabled with a message.
- UI states: consent prompt, "Không làm được" list.
- Rules: integrations.md §108 INT-035, §109; AIREQ059.
- Acceptance: Given a feature needing a new scope, Then the member is asked to approve it before it works.
- Evidence: BE `backend/src/Notrelix.Application/Features/Integrations/Connections/IntegrationPermissions.cs` (what each feature needs), `missingPermissions` on GET `.../integrations/{connectionId}`, refusal `Integrations_Connection_PermissionMissing` in the calendar list, the calendar link and Sync now, `CompleteIntegrationAuthorizationCommandHandler` (a scope that was not approved again leaves the connection) · FE `detailOf` (the prompt names the features and opens the consent), en and vi · Design `Final-Integrations` (the existing notice of the detail) · Tests `IntegrationPermissionsTests`, `TriggerCalendarSyncHandlerTests`, `CompleteIntegrationAuthorizationCommandHandlerTests`, `integrations-view.unit.test.ts` · Real e2e none (the stack has no provider credentials, as for UC-INT-C04)
- State: DONE — the first feature that needed it is the list of the member's calendars: Google gives it only with `calendar.calendarlist.readonly`, which Notrelix did not ask for.

## Capability D. Connection configuration

### UC-INT-D01 Change the address of an outgoing webhook
- Capability: INT-004 Connection configuration
- Actors and permission: Owner and Admin.
- Preconditions: connection Active or Paused.
- Input: new `url`, expected version.
- Output: the address changes after the same SSRF check; the secret is unchanged.
- Main flow: edit on the connection detail.
- No-op / rejection / concurrency / retry: the same address is a no-op; a stale version is rejected.
- UI states: validation error, pending.
- Rules: integrations.md §112, §113 INT-037; AIREQ056.
- Acceptance: Given a new public address, Then later deliveries go to it.
- Evidence: BE PUT `/api/v1/workspaces/{workspaceId}/integrations/{connectionId}/webhook-address` (Integrations.Webhooks.ChangeAddress), `ChangeConnectionAddressCommand`, `IntegrationConnection.ChangeTargetUrl`, audit `IntegrationAddressChanged` · FE `AddressEditor` in the webhook configuration box of the connection detail · Design none · Tests T-AA `ChangeConnectionAddressTests`, T-II `IntegrationWebhookAddressAppRoleTests`, MOCK-INT `integrations-webhook-address.unit.test.ts` · Real e2e none
- State: DONE — Run: `ChangeConnectionAddressTests.cs` (Application, 12 cases: Active and Paused move the address, the signing secret and its version stay, the same address is a no-op with no version bump and no audit row, the new address goes through `IWebhookTargetPolicy` as connecting does and a refused one changes nothing, an address another live webhook has is a Conflict, an Error or non-webhook connection is refused, a revoked, made-up or other-workspace id is NotFound, the audit row carries neither the address nor the secret) and Integration `Rls/IntegrationWebhookAddressAppRoleTests` (application role on real Postgres: the Owner moves the address and the activity reads `IntegrationAddressChanged`; a stale version is 412, a link-local address is 400 and a taken address is 409, each changing nothing; the Owner of another workspace is refused by either route). Later deliveries go to the new address because the dispatch consumer reads `TargetUrl` from the connection at send time. Web: the Receiving address row grows in place into an input with Save and Cancel (`integrations.interaction.component.test.tsx`), mock handler and `integrations-webhook-address.unit.test.ts`. No migration. Not run in this lane: Storybook axe and the 1 px diff (the existing stories draw no Change button), real e2e.

### UC-INT-D02 Typed, versioned provider configuration
- Capability: INT-004 Connection configuration
- Actors and permission: system.
- Preconditions: none.
- Input: provider configuration.
- Output: each provider has a discriminator, schema version and validation; secrets are references; no schema-less JSON.
- Main flow: configuration classes per provider.
- No-op / rejection / concurrency / retry: an unknown discriminator or version fails closed.
- UI states: none.
- Rules: integrations.md §112, §113 INT-037; AIREQ056, AIREQ107.
- Acceptance: Given a stored configuration with an unknown version, Then it is not used.
- Evidence: BE `IntegrationConfigurationSchema`, `IntegrationConnection.IsConfigurationUsable`, `IntegrationWebhookDispatchRequestedConsumer`, migration `AddIntegrationConfigurationSchema` · FE none · Design none · Tests T-ID `IntegrationConfigurationSchemaTests`, `IntegrationConnectionContractTests`; `IntegrationWebhookDispatchRequestedConsumerTests.cs` (run) · Real e2e none
- State: DONE — Run: each provider writes its own discriminator and the current schema version (`webhook`, `google-calendar`, `slack`, version 1; columns `configuration_kind` and `configuration_version`, migration `AddIntegrationConfigurationSchema` backfills every existing connection and stops if row-level security would hide rows from the migration role). The configuration is the typed columns (the webhook address, the granted scopes), never schema-less JSON, and a secret is only a reference (E03). A stored discriminator or version this build does not know, another provider's discriminator, a webhook without its address or an OAuth provider with one is not usable (`IntegrationConfigurationSchemaTests.cs`, Domain suite, 13 cases); the delivery consumer then sends nothing, test delivery included, and the log says `ConfigurationUnsupported` (`IntegrationWebhookDispatchRequestedConsumerTests.cs`, Infrastructure suite: unknown version, version 0, unknown or missing discriminator, another provider's discriminator; a known configuration is delivered). Decision: the log row is the visible effect; the connection status is not set to Error because Error is only for grant problems, and the page has no screen for this (UI none).

## Capability E. Credential reference and storage

### UC-INT-E01 A signing secret is generated and shown once
- Capability: INT-005 Credential reference/storage contract
- Actors and permission: Owner and Admin.
- Preconditions: B01.
- Input: none.
- Output: a random secret; only a reference is stored; the secret is never returned again.
- Main flow: see B01.
- No-op / rejection / concurrency / retry: lost response means regenerate (E02), not read.
- UI states: one-time dialog with copy.
- Rules: integrations.md §15, §16 INT-005; AIREQ060, AIREQ061, AIREQ113.
- Acceptance: Given a created webhook, When the list is read, Then no secret field appears.
- Evidence: BE `WebhookSignature.GenerateSecret`, `DataProtectionIntegrationSecretStore`, `IIntegrationSecretStore` · FE `IntegrationSecretDialog` · Design `Final-Integrations` · Tests T-ID `IntegrationSecretStateTests`, `WebhookSecretHashTests`, MOCK-INT · Real e2e E2E-INT
- State: DONE — Run: IntegrationSecretKeyRingTests.cs (Infrastructure suite: a secret sealed before a restart opens after it on a persisted ring, is lost on an ephemeral ring, blob is not the plaintext, production without a persisted or without an absolute key path is refused at startup), IntegrationCredentialStorageIntegrationTests.cs (no stored row carries the secret or token), IntegrationConnectionLifecycleTests.cs (the list and stored rows never carry the secret), IntegrationCredentialArchitectureTests.cs (no secret in a log line, exception or application error).

### UC-INT-E02 Regenerate a webhook secret
- Capability: INT-005 Credential reference/storage contract
- Actors and permission: Owner and Admin.
- Preconditions: connection Active or Paused.
- Input: `connectionId`, expected version.
- Output: a new secret version shown once; the old one is invalid at once.
- Main flow: "Regenerate secret" on the detail.
- No-op / rejection / concurrency / retry: built without an Idempotency-Key on purpose. A replayed result would have to hold the one-time secret in the idempotency result store, which must never hold it. Instead the request states the connection version it read (ExpectedVersion): a repeat with that stale version is refused (412), so a lost response cannot rotate twice, and a new attempt reads the version again. A connection that is not Active or Paused is refused (integrations.webhook.secret.connection-state).
- UI states: confirm dialog, pending, conflict, one-time dialog.
- Rules: integrations.md §17; owner decision 45 (regeneration allowed); AIREQ062.
- Acceptance: Given a regenerated secret, Then deliveries signed with the old secret are no longer produced.
- Evidence: BE `RegenerateWebhookSecret.cs`, `IntegrationConnectionEndpoints.cs` (POST secret), `ExpectedVersionTargetMap.cs`, `IntegrationConnection.RotateSecret` · FE `IntegrationRegenerateDialog`, `IntegrationSecretDialog` · Design `Final-Integrations` · Tests `RegenerateWebhookSecretTests.cs` (run: Application suite), `ExpectedVersionArchitectureTests.cs` (run) · Real e2e none
- State: DONE — Built and run: the connection DTO now carries `version` (OpenAPI, TS codegen, desktop Rust client and mock regenerated); the webhook detail shows the Configuration box with a masked secret and a Regenerate button that opens a confirm dialog (`IntegrationRegenerateDialog`), calls `POST .../secret` with the version it read, and shows the new secret once in the existing secret dialog with copy. A stale version (412, shown as a conflict) reloads the connection and says it changed; any other failure leaves the secret as it was. Tests: `RegenerateWebhookSecretTests.cs` (9, Application suite), the FUI regenerate-dialog test and `integrations-secret.unit.test.ts` (mock 412 on a repeat with the used version). Proved earlier: another workspace's Owner is refused (IntegrationConnectionCrossTenantTests.cs). Not here: the replaced secret blob is not physically revoked (only the current reference moves); step-up for regeneration stays an owner question.

### UC-INT-E03 Tokens are stored behind an opaque reference
- Capability: INT-005 Credential reference/storage contract
- Actors and permission: system.
- Preconditions: OAuth completed.
- Input: access and refresh tokens.
- Output: tokens are encrypted in the secret store; the connection holds a version and a reference; no response, log or event carries a token.
- Main flow: `IntegrationSecretVersion` plus `IntegrationSecretBlob`.
- No-op / rejection / concurrency / retry: a failed commit leaves no orphan the app reads.
- UI states: none.
- Rules: integrations.md §15, §16 INT-005; AIREQ060 to AIREQ062, AIREQ105.
- Acceptance: Given a connected Google account, Then no API response contains a token.
- Evidence: BE `IntegrationSecretBlobConfiguration`, `IntegrationSecretVersionConfiguration`, `SecretEncryptor` · FE none · Design none · Tests T-ID `IntegrationSecretStateTests`; Application `backend/tests/Notrelix.Application.Tests/Features/Integrations/CompleteIntegrationAuthorizationCommandHandlerTests.cs` (in-memory unit test) · Real e2e none
- State: DONE — Run: IntegrationCredentialStorageIntegrationTests.cs (PostgreSQL and the production DataProtection secret store: the token set is sealed in the blob, no connection, version or blob row carries a token, the version row is the only pointer, a read returns it, an unknown or malformed reference reads null, a rolled-back store leaves no readable blob), CompleteIntegrationAuthorizationCommandHandlerTests.cs, CalendarConnectionFlowIntegrationTests.cs (rollback commits no row). The connection never persists its in-memory secret pointer; the version row is the authority.

### UC-INT-E04 Refresh tokens before they expire
- Capability: INT-005 Credential reference/storage contract
- Actors and permission: system.
- Preconditions: a connection with a refresh token.
- Input: expiry time.
- Output: a new access token stored as a new secret version; if refresh fails, the connection becomes Expired and C04 is offered.
- Main flow: the refresh worker claims each connection whose token expires within ten minutes, renews it at the provider and commits the new version with its expiry in one transaction.
- No-op / rejection / concurrency / retry: concurrent refreshes produce one new version.
- UI states: reauthorization banner on failure.
- Rules: integrations.md §18 token expiry, §19 INT-006.
- Acceptance: Given a token 5 minutes from expiry, Then a new version exists and the connection stays Active.
- Evidence: BE `IntegrationOAuthClient` (exchange with `expires_in`, refresh call), `IntegrationTokenRefreshSweeper` and `IntegrationTokenRefreshService` (`BackgroundJobs/IntegrationTokenRefresh.cs`), `CompleteIntegrationAuthorizationCommandHandler` (expiry at authorization), migration `AddIntegrationRefreshLease` · FE none · Design none · Tests `IntegrationTokenRefreshIntegrationTests.cs`, `IntegrationOAuthRefreshTests.cs`, `IntegrationConnectionTokenRefreshTests.cs`, `IntegrationTokenExpiryTests.cs`, `CompleteIntegrationAuthorizationCommandHandlerTests.cs` · Real e2e none (a live provider call needs the owner's OAuth apps)
- State: DONE — Run: the worker renews an access token that expires within ten minutes (`IntegrationTokenRefreshIntegrationTests.cs`, real PostgreSQL under the worker login): the renewal stores version 2 with the lifetime the provider stated and retires the previous blob; the claim is a row write, so two concurrent workers call the provider once and store one version; a refused refresh token ends the grant as Expired with a system audit row (`IntegrationGrantEnded`, no token in it), which C04 offers to reauthorize; a transient failure leaves the connection as it was and waits five minutes; each tenant's connection is renewed in its own scope, and a disconnected or long-lived connection is not touched. Decisions: the expiry is stored at authorization and on each renewal (`IntegrationTokenExpiry`); the refresh claim is `refresh_lease_until` (a lease that also serves as the retry time); Google refresh keeps the stored refresh token unless the provider rotates it; the previous blob is retired after the new version commits (E05 pattern). Slack refresh is implemented, and a non-rotating Slack token states no lifetime, so no Slack expiry is scheduled. The worker reads all tenants through the existing worker policy on `integration_connections` (`apply_scoped_business_policies`), so no RLS script changed; the hosted service is one more worker runtime (`RuntimeRolesRegistrationTests` counts 26). Not run in this lane: a live provider call. No UI is needed: the Expired state reads "Needs re-authorization" (C04).

### UC-INT-E05 Retire the secret after a disconnect
- Capability: INT-005 Credential reference/storage contract
- Actors and permission: system.
- Preconditions: a connection was Revoked.
- Input: the revocation fact.
- Output: the stored secret is deleted after commit with broker retry and dead letter; the connection state does not depend on the cleanup.
- Main flow: `IntegrationConnectionRevokedConsumer`.
- No-op / rejection / concurrency / retry: a duplicate fact is a no-op.
- UI states: none.
- Rules: integrations.md §97 INT-033; AIREQ063.
- Acceptance: Given a disconnected connection, Then its secret blob is gone after the consumer runs.
- Evidence: BE `IntegrationConnectionRevokedConsumer.cs` · FE none · Design none · Tests T-II `CalendarConnectionFlowIntegrationTests.cs`, Infrastructure `IntegrationConnectionRevokedConsumerTests.cs` · Real e2e none
- State: DONE — Run: IntegrationCredentialStorageIntegrationTests.cs (the real consumer on the real store: after a disconnect the blob is Revoked and unreadable, a second delivery of the fact converges), IntegrationConnectionRevokedConsumerTests.cs (each cleanup outcome is classified for broker retry and dead letter), CalendarConnectionFlowIntegrationTests.cs (RevokedConnection_OutboxEvent_ConsumerRevokesAllSecretReferences). Disconnecting twice raises the fact once.

## Capability F. Outbound provider operation

### UC-INT-F01 Deliver a signed webhook for a work fact
- Capability: INT-006 Outbound provider operation
- Actors and permission: system on Work and Collaboration facts.
- Preconditions: an Active outgoing webhook connection in the fact's workspace.
- Input: a completed fact and its identity.
- Output: one signed `POST` per Active connection with delivery id, event type, timestamp and HMAC signature headers; delivery id derived from the source event id and the connection id.
- Main flow: 1. A fact arrives. 2. `WebhookEventFanOut` stages one intent per connection. 3. The dispatch consumer sends (redirects off, address re-checked at connect time).
- No-op / rejection / concurrency / retry: a redelivered fact asks for the same deliveries again and the receiver sees a repeat; Paused, Revoked or deleted connections are skipped.
- UI states: none (delivery log is F05).
- Rules: integrations.md §52, §53 INT-019, §93 INT-031; AIREQ065, AIREQ067, AIREQ074.
- Acceptance: Given two Active webhooks, When one item is created, Then each receives one delivery with its own delivery id.
- Evidence: BE `WebhookEventFanOut.cs`, `IntegrationWebhookDispatchRequestedConsumer.cs`, `OutboundWebhookSender.cs` · FE none · Design none · Tests T-II `WebhookFanOutRuntimeChainIntegrationTests.cs` · Real e2e none
- State: DONE — Run: OutboundWebhookSenderTests.cs (Infrastructure suite, 21 tests: headers, the HMAC over timestamp.body recomputed independently, secret never sent in the clear, receiver body and headers never reach the result, each status classified, blocked address refused at once), WebhookFanOutRuntimeChainIntegrationTests.cs (an item fact is delivered once per active connection and skips paused ones).

### UC-INT-F02 Send a test delivery
- Capability: INT-006 Outbound provider operation
- Actors and permission: Owner and Admin.
- Preconditions: Active webhook connection.
- Input: `connectionId`.
- Output: a queued test delivery with a delivery id; the receiver gets a signed request.
- Main flow: POST test; the intent goes through the outbox.
- No-op / rejection / concurrency / retry: each press makes a new delivery id; a Paused connection still receives a test (decision 2026-12-06).
- UI states: "test queued" toast, then the result as a toast and a row in the delivery log.
- Rules: integrations.md §52, §53.
- Acceptance: Given a receiver, When Test is pressed, Then the receiver sees a request whose signature verifies.
- Evidence: BE POST `.../integrations/{connectionId}/test` (Integrations.Connections.Test) · FE FE-INT · Design `Final-Integrations` · Tests T-II `WebhookFanOutRuntimeChainIntegrationTests` · Real e2e E2E-INT
- State: DONE — Run: the test delivery reaches the receiver signed (`OutboundWebhookSenderTests.cs`, 21 tests), another workspace's Owner is refused (`IntegrationConnectionCrossTenantTests.cs`, PostgreSQL), and the consumer sends a test to a Paused connection and records the answer (`IntegrationWebhookDispatchRequestedConsumerTests.cs`, Infrastructure suite). Web: after Test the page polls the delivery log for that delivery id and says how it ended ("The receiver answered 200" or "Test failed: ..."), and the row stays in the log; mock e2e `integrations.mock.e2e.spec.ts` (toast and row), real e2e `integrations.real.e2e.spec.ts` (signed arrival). Decision: a test delivery is allowed on a Paused connection (the Test button stays enabled while paused): it checks the address and the secret without releasing the events held while paused. The earlier catalog line "a Paused connection still receives a test (decision 2026-12-06)" described no shipped behavior.

### UC-INT-F03 Send a Slack message (outbound operation)
- Capability: INT-006 Outbound provider operation
- Actors and permission: system on behalf of an Automation rule whose creator may use the connection.
- Preconditions: an Active Slack connection; channel chosen.
- Input: channel, text, operation id from Automation.
- Output: Lead decision (2026-10-30): minimum scope `chat:write` only; the adapter posts one message with an idempotency key derived from the operation id; Slack errors map to the result taxonomy (J01).
- Main flow: Automation calls the Integrations operation contract; the adapter calls Slack outside the database transaction.
- No-op / rejection / concurrency / retry: unknown outcome is reconciled, not blindly retried (F07).
- UI states: skipped step with its reason (paused, expired, revoked or gone connection).
- Rules: integrations.md §52, §53 INT-019, §54, §55, §56 INT-020, §108 INT-035; AIREQ065 to AIREQ070; baseline: [Slack authentication](https://api.slack.com/authentication).
- Acceptance: Given an Automation Slack step, When run, Then one message is posted and a retry posts none.
- Evidence: BE `SlackMessageActions`, `AutomationSlackConnectionCheck` · FE `workspace-rule-runs.tsx` (skipped run) · Design `Final-Integrations` (Teams example) · Tests `SlackMessageActionsTests`, `AutomationSlackDispatchTests`, `workspace-automations-page.interaction.component.test.tsx` · Real e2e none
- State: DONE — backend built: the operation posts one message through the workspace Slack connection to the fixed chat.postMessage address, escapes the text so it cannot create @channel, @here, a mention or a link, requests no other scope than chat:write, and never logs the token or the message. Replay: the delivery log row keyed by the execution settles the step once; a Slack rate-limit (429 or ratelimited) is retried under the same identity; a timeout, a dropped answer or a 5xx is an unknown outcome and is not sent again. Skips: paused, expired, revoked, deleted, missing, not active, connector removed, account read-only. Tests: Infrastructure `SlackMessageActionsTests` (fake Slack, no live call), Application `AutomationSlackDispatchTests`, Integration `AutomationN8nDurabilityIntegrationTests`. Entry and held step: the rule that reaches this operation is now written by the workspace Automation page (UC-AUT-D09); a run whose Slack step was skipped (connection paused, expired, revoked, deleted or foreign, account read-only) shows in the rule's run history as Skipped with the server's own sentence, which names the reconnect when that is the fix, and never as unmet conditions (`workspace-automations-page.interaction.component.test.tsx`). By owner decision 2026-12-13 (register 15, point 6) the step is skipped with its reason and not held for a later resume; after reconnecting, the next fact runs the rule again, so nothing is open. Not run in this lane: real e2e (no live Slack).

### UC-INT-F04 Dispatch an n8n webhook for Automation
- Capability: INT-006 Outbound provider operation
- Actors and permission: system on behalf of an Automation Webhook step.
- Preconditions: n8n configured; webhook path valid.
- Input: execution id, path, payload.
- Output: a signed call to n8n with a stable operation identity and a classified result.
- Main flow: `N8nClient` posts; `N8nWebhookOutcome` is Success, RetryableFailure, TerminalFailure or UnknownOutcome.
- No-op / rejection / concurrency / retry: Automation owns the retry budget; Integrations keeps the call idempotent (INT-027).
- UI states: none.
- Rules: integrations.md §77.1, §78 INT-027; AIREQ071.
- Acceptance: Given a retry, Then n8n sees the same operation identity.
- Evidence: BE `N8nClient` (signature and operation headers), `N8nWebhookActions`, `WebhookSignature.OperationHeader` · FE none (no UI by design) · Design none · Tests `backend/tests/Notrelix.Infrastructure.Tests/Integrations/Providers/N8nClientTests.cs` (run), `backend/tests/Notrelix.Application.Tests/Features/Automation/Executions/N8nDispatchUseCaseTests.cs`, `backend/tests/Notrelix.Integration.Tests/Automation/AutomationN8nDurabilityIntegrationTests.cs` · Real e2e none
- State: DONE — Run: `N8nClientTests.cs` (Infrastructure suite, 33 tests, fake HTTP handler): every call carries `X-Notrelix-Operation`, the execution id of the payload, so a retry shows n8n the same identity (`ARetry_ShowsN8nTheSameOperationIdentity_AndEveryCallIsSigned`: a 503 then a 200 for one payload, both with the same id), and is signed like an outgoing webhook, HMAC-SHA256 over `timestamp.body` with `N8n:WebhookSecret` (`X-Notrelix-Timestamp`, `X-Notrelix-Signature`, recomputed independently in the test; the secret itself is never sent; with no secret configured no signature is sent). The result is classified (accepted, 408/429/5xx and a timeout or reset are an unknown outcome and never auto re-fired, 4xx is terminal, a refused connection is retryable, the response body never reaches the result, an unsafe path fails closed with no HTTP call) and the adapter makes exactly one attempt: Automation owns the retry budget (`N8nDispatchUseCaseTests.cs`, `AutomationN8nDurabilityIntegrationTests.cs`). Decision: the identity travels as a header read from the payload's `executionId`, so the port keeps its signature; n8n is expected to drop a repeat of an id it has handled. A real n8n round trip is not required by the DoD and was not run.

### UC-INT-F05 Read the delivery log of a webhook
- Capability: INT-006 Outbound provider operation
- Actors and permission: Owner and Admin.
- Preconditions: deliveries exist (`WebhookDelivery` rows).
- Input: `connectionId`, cursor.
- Output: deliveries with id, event type, status (Pending, Sent, Failed, Retrying), attempts, last status code, time; no payload secrets.
- Main flow: the Deliveries section of the connection detail.
- No-op / rejection / concurrency / retry: cursor paging.
- UI states: loading, empty, error.
- Rules: integrations.md §27 Webhook Delivery, §28 INT-010; AIREQ083, AIREQ114.
- Acceptance: Given a failed delivery, Then the log shows its attempts and last status.
- Evidence: BE `OutboundDeliveryLogEntry` (table `outbound_delivery_log_entries`), `ListConnectionDeliveryLog.cs`, `IntegrationWebhookDispatchRequestedConsumer.cs` (writes the log), `IntegrationConnectionEndpoints.cs` · FE `integrations.tsx`, `integrations-view.ts` (`deliveriesOf`), `IntegrationDetailSurface` Deliveries section · Design `Final-Integrations` · Tests `OutboundDeliveryLogEntryTests.cs`, `ConnectionDeliveryLogTests.cs` (run: Domain and Application suites) · Real e2e none
- State: DONE — Run: the detail of an outgoing webhook now has a Deliveries section fed by `GET .../deliveries` (newest first; queued and retrying rows under Waiting, sent, failed and skipped under Sent, each with its status code or failure class, the attempt number and the skip reason; loading, error with retry, empty, and Show older deliveries for the cursor): `integrations-view.unit.test.ts`, `integrations.interaction.component.test.tsx` (live log states), mock e2e. Backend on PostgreSQL: the cursor read in two pages, newest first, no overlap, and only the ten safe fields (no payload, header or secret) in `IntegrationConnectionCrossTenantTests.TheDeliveryLog_IsReadNewestFirst_InCursorPages_WithNoPayloadOrSecret`; the log row is written once per delivery through the real consumer chain in `WebhookFanOutRuntimeChainIntegrationTests.cs`; domain and handler tests as before (`OutboundDeliveryLogEntryTests.cs`, `ConnectionDeliveryLogTests.cs`); another workspace's Owner is refused on the log.

### UC-INT-F06 Retry a failed delivery with backoff
- Capability: INT-006 Outbound provider operation
- Actors and permission: system.
- Preconditions: a delivery failed with a retryable result (5xx, 408, 429, timeout, refusal).
- Input: attempt number.
- Output: owner decision 45: up to 8 attempts per event with backoff, then Failed and visible. Built: 7 redeliveries with waits of 1, 2, 5, 10, 20, 30 and 30 seconds (each at most 30 seconds).
- Main flow: broker retry with intervals.
- No-op / rejection / concurrency / retry: the delivery id header is the receiver's dedupe key; a hot loop is forbidden.
- UI states: attempts in the log (F05).
- Rules: integrations.md §57, §58, §59 INT-021; AIREQ068, AIREQ069; owner decision 45.
- Acceptance: Given a receiver that fails 7 times then succeeds, Then it is delivered once on attempt 8.
- Evidence: BE `WebhookRedeliveryPolicy.cs`, `IntegrationWebhookDispatchRequestedConsumer.cs`, `IntegrationWebhookDispatchRequestedConsumerDefinition.cs` · FE none · Design none · Tests `WebhookRedeliveryPolicyTests.cs` (run: Infrastructure suite) · Real e2e none
- State: DONE — Run: WebhookRedeliveryPolicyTests.cs (8 attempts, 7 redeliveries, intervals 1, 2, 5, 10, 20, 30, 30 s; transient only), OutboundWebhookSenderTests.cs (transient versus permanent classification, Retry-After carried), WebhookFanOutRuntimeChainIntegrationTests.cs. Decision recorded: 8 attempts in total with waits of at most 30 s, because each wait holds a consumer slot shared by all tenants; a longer backoff is the transport decision tracked under UC-INT-L01.

### UC-INT-F07 Reconcile an unknown provider outcome
- Capability: INT-006 Outbound provider operation
- Actors and permission: system; operators under governed recovery.
- Preconditions: a send timed out after the request may have been processed.
- Input: operation identity.
- Output: the operation is marked unknown and reconciled by a provider lookup or the idempotency key; it is never re-sent blindly.
- Main flow: reconciliation job.
- No-op / rejection / concurrency / retry: if the provider offers no lookup and no idempotency, the step fails as unknown and a person decides.
- UI states: "provider outcome unknown" notice.
- Rules: integrations.md §55, §56 INT-020; AIREQ070.
- Acceptance: Given a timeout after send, Then no second send happens before reconciliation.
- What each receiver allows:
  - Outgoing webhook: an idempotency key. Every retry of a delivery carries the same `X-Notrelix-Delivery`, so the receiver can drop a repeat; that is why it is retried, at most 8 times.
  - n8n: an idempotency key the workflow may use (the operation header carries the run id), and no lookup. A call without an answer ends as unknown and is not sent again.
  - Slack: neither. A post has no idempotency key, and reading the channel would need the permission to read its messages. A post without an answer ends as unknown and is not sent again.
  - Google Calendar: Notrelix only reads it, so a repeat changes nothing.
- Evidence: BE `AutomationDispatchReconciler` (`backend/src/Notrelix.Infrastructure/BackgroundJobs/AutomationDispatchReconciliation.cs`, one pass a minute), `N8nDispatchUseCase.ReconcileInterruptedAsync`, `SlackMessageActions.ReconcileAsync` (the outcome on record) · FE the run log of UC-AUT-I02 ("held, not sent again") and the last error of the connection, which no longer claims a retry for Slack · Design none · Tests `AutomationDispatchReconciliationIntegrationTests` (worker login, row-level security enforced), `SlackMessageActionsTests`, `RerunAutomationStepTests` · Real e2e none
- State: DONE — a person decides about an unknown outcome with the rerun of UC-AUT-I03.

## Capability G. Inbound webhook verification

### UC-INT-G01 Accept only bounded, verified calendar webhooks
- Capability: INT-007 Inbound webhook verification
- Actors and permission: the provider (anonymous route, signature-authenticated, rate limited per IP).
- Preconditions: an active binding for the webhook path.
- Input: `POST /api/v1/integrations/calendar/webhooks/{provider}/{webhookPath}` with `X-Calendar-Signature`, `X-Calendar-Timestamp`, JSON body.
- Output: 200 when verified and claimed; 401 otherwise; stable problem codes at the boundary.
- Main flow: 1. Content type must be `application/json` (else 415). 2. Body read as raw bytes within the size and time limit (413, 408). 3. Empty (400), non-UTF-8 or non-JSON (400) rejected. 4. Signature verified over the exact bytes. 5. The receipt is claimed with the intent in one outbox transaction.
- No-op / rejection / concurrency / retry: an unknown, deactivated or deleted path is rejected before any payload trust; a route provider that differs from the binding fails closed.
- UI states: none.
- Rules: integrations.md §20, §21 INT-007, §22, §23, §24 INT-008; AIREQ075 to AIREQ079, AIREQ084.
- Acceptance: Given a body with a wrong signature, Then 401 and a rejected receipt is recorded; given a 2 MB body, Then 413.
- Evidence: BE POST `/api/v1/integrations/calendar/webhooks/{provider}/{webhookPath}` (Integrations.Calendar.HandleWebhook), `HandleCalendarWebhookCommandHandler`, `CalendarWebhookVerifier` · FE none · Design none · Tests T-II `CalendarWebhookIntakeIntegrationTests`, `CalendarWebhookDataSessionIntegrationTests`; API `backend/tests/Notrelix.API.Tests/RateLimiting/WebhookIntakeRateLimitTests.cs` · Real e2e none
- State: DONE — Run: CalendarWebhookVerifierTests.cs (Infrastructure suite, 26 tests: missing header, wrong signature, signature of another body or timestamp, stale and future timestamp, unusable epoch, unconfigured provider, no refusal echoes a secret, rejected callback logged without body or signature), CalendarWebhookHttpContractTests.cs (401, 415, 413, 400), WebhookIntakeRateLimitTests.cs (429 on the 31st), CalendarWebhookIntakeIntegrationTests.cs. Signature compared with CryptographicOperations.FixedTimeEquals, guarded by IntegrationCredentialArchitectureTests.cs.

### UC-INT-G02 Reject replayed and duplicate deliveries
- Capability: INT-007 Inbound webhook verification
- Actors and permission: system.
- Preconditions: a verified delivery.
- Input: provider event id scoped by connection and provider.
- Output: the first claim creates a Captured receipt and one processing intent; a duplicate is an idempotent no-op that enqueues nothing; a stale timestamp is rejected.
- Main flow: `CalendarWebhookIntake.AcceptAsync`.
- No-op / rejection / concurrency / retry: dedupe key is (connection, provider, external event id), not the event type.
- UI states: none.
- Rules: integrations.md §25, §26 INT-009, §27, §28 INT-010; AIREQ078, AIREQ079.
- Acceptance: Given the same event posted twice, Then one processing intent exists.
- Evidence: BE `CalendarWebhookIntake.cs`, `InboundWebhookReceipt` · FE none · Design none · Tests T-II `CalendarWebhookIntakeIntegrationTests.cs`, `backend/tests/Notrelix.Infrastructure.Tests/Integrations/InboundWebhookReceiptLifecycleTests.cs` · Real e2e none
- State: DONE — Run: CalendarWebhookIntakeIntegrationTests.cs (duplicate delivery gives one Captured receipt and one intent, concurrent duplicate claims give one, stale timestamp refused), CalendarWebhookProcessingRuntimeTests.cs (duplicate converges to one receipt and one consumer decision), CalendarWebhookVerifierTests.cs (replay window both ways).

### UC-INT-G03 The tenant comes from the binding, never the payload
- Capability: INT-007 Inbound webhook verification
- Actors and permission: system.
- Preconditions: a signature-verified delivery.
- Input: the webhook path.
- Output: the owning account and workspace are adopted from the binding only after verification; the receipt and the processing run under that tenant on the RLS session.
- Main flow: `CalendarWebhookBindingResolver`.
- No-op / rejection / concurrency / retry: a payload that names another workspace is ignored.
- UI states: none.
- Rules: integrations.md §23, §24 INT-008; AIREQ077, AIREQ104.
- Acceptance: Given a payload naming workspace W2 on a W1 path, Then only W1 data is touched.
- Evidence: BE `CalendarWebhookBindingResolver.cs`, `TenantContextConsumeFilter` · FE none · Design none · Tests T-II `CalendarWebhookIntakeIntegrationTests.cs`, `CalendarWebhookDataSessionIntegrationTests.cs` · Real e2e none
- State: DONE — Run: CalendarWebhookIntakeIntegrationTests.cs (payload account, workspace and connection ignored; the application role resolves only the exact route-bound path under FORCE RLS; unknown, inactive, deleted and provider-mismatched bindings adopt no tenant), CalendarWebhookDataSessionIntegrationTests.cs.

### UC-INT-G04 Malformed or conflicting payloads fail closed
- Capability: INT-007 Inbound webhook verification
- Actors and permission: system.
- Preconditions: a verified delivery with an unsupported or conflicting payload.
- Input: payload.
- Output: the receipt is marked failed or poison with a safe reason; no business state changes; nothing loops forever.
- Main flow: the processing consumer validates the schema.
- No-op / rejection / concurrency / retry: a receipt becomes Processed only after semantic reconciliation.
- UI states: none.
- Rules: integrations.md §29, §30, §75 INT-026; AIREQ081, AIREQ082.
- Acceptance: Given a payload missing the event id, Then rejected at the boundary; given an unsupported type (any kind other than work-management.board-item), Then marked Failed with code UnsupportedEventKind and skipped.
- Evidence: BE `CalendarWebhookProcessingRequestedConsumer`, `CalendarWebhookProcessingUseCase` · FE none · Design none · Tests T-II `CalendarWebhookProcessingRuntimeTests` · Real e2e none
- State: DONE — Run: CalendarWebhookProcessingUseCaseTests.cs (Application suite, 12 tests: an unsupported kind is marked and skipped, malformed or conflicting payloads are terminal, never a throw), CalendarWebhookProcessingRuntimeTests.cs (an unsupported kind creates no event or link; malformed and conflicting payloads fail terminally). Decision: the only supported kind is work-management.board-item; any other verified kind ends the receipt as Failed with code UnsupportedEventKind, once, not retried.

## Capability H. Inbound event mapping, with calendar sync

### UC-INT-H01 Bind a calendar to a connection
- Capability: INT-008 Inbound event mapping
- Actors and permission: Owner and Admin (ManageIntegrations).
- Preconditions: an Active Google or Microsoft connection.
- Input: `connectionId`, `calendarId`, `syncDirection` (Push, Pull, Both), `workspaceId`; the request carries no token (the connection holds the grant behind its secret reference).
- Output: a `CalendarIntegration` binding with a unique webhook path; 201 with the binding id.
- Main flow: POST connect calendar binds the calendar to the Active connection; the provider calendars for the picker are read through the provider port.
- No-op / rejection / concurrency / retry: a second active binding for the same provider on another active connection is refused (`Integrations_Calendar_AlreadyBound`); the same connection again returns the same binding and applies the calendar and direction; the request names an Idempotency-Key.
- UI states: provider account picker, direction choice.
- Rules: integrations.md §65, §66 INT-023, §68 sync direction, §10; AIREQ056, AIREQ089.
- Acceptance: Given an Active Google connection, When bound with direction Pull, Then a binding and a webhook path exist.
- Evidence: BE POST `/api/v1/workspaces/{workspaceId}/calendar/connections` (Integrations.Calendar.Connect), GET `.../calendar/connections/{connectionId}/calendars` (Integrations.Calendar.ListProviderCalendars), `ConnectCalendarCommandHandler`, `ICalendarProviderClient`, `GoogleCalendarProviderClient` · FE `CalendarLinkSection` on the Google connection page · Design `Int-Calendar` · Tests T-ID `CalendarIntegrationTests`, Application tests `IntegrationConnectionAuditTests`, T-II `CalendarConnectionFlowIntegrationTests`, Infrastructure tests `GoogleCalendarProviderClientTests`, web tests `calendar-link.component.test.tsx` · Real e2e none
- State: DONE — Run: CalendarConnectionFlowIntegrationTests (bind persists the binding on the connection with no new secret version or blob, a repeat returns the same binding and resets the read position, a second active binding is refused, a stale binding is replaced, role ladder), IntegrationConnectionAuditTests (a CalendarLinked row, no secret), GoogleCalendarProviderClientTests (calendar list read, plain names), calendar-link.component.test.tsx, integrations-calendar.unit.test.ts. Decision: Microsoft binds but has no adapter, so its sync fails with a code; it has no catalog entry yet.

### UC-INT-H02 Remove a calendar binding
- Capability: INT-008 Inbound event mapping
- Actors and permission: Owner and Admin (ManageIntegrations on the calendar integration).
- Preconditions: binding exists.
- Input: `integrationId`.
- Output: the binding is deactivated; later webhooks to its path are rejected; mappings are kept for history.
- Main flow: DELETE.
- No-op / rejection / concurrency / retry: an unknown id is NotFound.
- UI states: confirmation.
- Rules: integrations.md §48, §101, §103; AIREQ092.
- Acceptance: Given a binding, When removed, Then its webhook path answers 401 and no resource is deleted.
- Evidence: BE DELETE `/api/v1/calendar-integrations/{integrationId}/` (Integrations.Calendar.Disconnect, Idempotency-Key), `DisconnectCalendarCommandHandler` · FE `CalendarUnlinkButton`, `CalendarUnlinkDialog` · Design `Int-Var-Calendar-Remove` · Tests T-ID `CalendarIntegrationTests`, T-II `CalendarConnectionFlowIntegrationTests`, web tests `calendar-link.component.test.tsx` · Real e2e none
- State: DONE — Run: calendar-link.component.test.tsx (the confirmation says what stops and what stays; Keep and Unlink), CalendarConnectionFlowIntegrationTests (disconnect deactivates the binding, the last binding revokes the connection, role ladder), the endpoint requires an Idempotency-Key (IdempotencyEndpointContractTests). Decision: unlinking the last binding still revokes the connection (CAL-CONN-001), so the page returns to the list.

### UC-INT-H03 Turn a verified calendar change into an internal fact
- Capability: INT-008 Inbound event mapping
- Actors and permission: system.
- Preconditions: a Captured receipt.
- Input: receipt id.
- Output: the provider event is mapped to a stable product-neutral fact; Integrations never writes Work Management persistence directly (INT-028); unsupported events are marked and skipped.
- Main flow: the consumer decrypts the receipt in tenant scope, reconciles, marks Processed.
- No-op / rejection / concurrency / retry: duplicates are no-ops.
- UI states: none.
- Rules: integrations.md §79, §80 INT-028, §93 INT-031; AIREQ080, AIREQ081, AIREQ089.
- Acceptance: Given a changed provider event, Then one internal fact is published once.
- Evidence: BE `CalendarWebhookProcessingUseCase`, `CalendarSyncUseCase`, `CalendarFacts`, `CalendarEventChangedV1` (names the person who connected the calendar), `CalendarEvent`, `CalendarSyncFingerprint`; Work Management `CalendarEventChangedConsumer`, `ApplyCalendarChangeUseCase` · FE none · Design none · Tests T-II `CalendarWebhookProcessingRuntimeTests`, `CalendarSyncAppRoleTests`, `CalendarEventChangedConsumerTests`, application-role tests `CalendarChangeAppliedRealRoleTests` · Real e2e none
- State: DONE (2026-12-13). Run: CalendarEventChangedConsumerTests (a changed fact gives the item the provider title and date and names the person who connected the calendar; a repeated fact changes nothing more; a deleted fact, another workspace, an archived item and another kind change nothing; a due date before the start and an over-long title are left out and the other value is kept; a fact naming nobody changes nothing), CalendarChangeAppliedRealRoleTests (on the background login under the workspace tenant of the message the item takes the title and date; a fact of another workspace does not touch it). Decision: the change goes through the item's own rename and timeline methods, so it raises the usual item events and bumps the version; the endpoint runs one message at a time.

### UC-INT-H04 Sync a calendar now
- Capability: INT-008 Inbound event mapping
- Actors and permission: Owner and Admin (ManageIntegrations; today the marker says ManageWorkspaceSettings, DEF-7).
- Preconditions: an active binding.
- Input: `integrationId`.
- Output: a sync job runs; status shows syncing then idle or failed.
- Main flow: POST sync queues one run on the binding through the outbox; a consumer reads the provider and reconciles.
- No-op / rejection / concurrency / retry: a second press while syncing is a no-op; the same idempotency key returns the same job.
- UI states: sync button, syncing, failed, rate-limited.
- Rules: integrations.md §31 to §43, §41; AIREQ090.
- Acceptance: Given a binding, When Sync now is pressed, Then a job starts and ends with a status.
- Evidence: BE POST `/api/v1/calendar-integrations/{integrationId}/sync` (Integrations.Calendar.TriggerSync), `TriggerCalendarSyncCommandHandler`, `CalendarSyncRequestedConsumer`, `CalendarSyncUseCase`, GET `.../calendar/integrations` (Integrations.Calendar.List) · FE `CalendarLinkSection` (Sync now, syncing, failed, rate-limited) · Design `Int-Calendar`, `Int-Var-Calendar-Syncing`, `-Failed`, `-RateLimited` · Tests Application tests `TriggerCalendarSyncHandlerTests`, T-ID `CalendarSyncStateTests`, application-role tests `CalendarSyncAppRoleTests`, web tests `calendar-link.component.test.tsx` · Real e2e none
- State: DONE — Run: TriggerCalendarSyncHandlerTests (one press starts and queues one run, a press during a run or a provider wait starts nothing and answers the same run, a push-only binding is refused), CalendarSyncStateTests, CalendarSyncAppRoleTests (the run reads a scripted provider and ends Completed or Failed with a code; a rate limit records the wait; no token reaches the binding), calendar-link.component.test.tsx (syncing, failed, rate-limited, Sync now). Decision: the permission is ManageIntegrations (defect DEF-7 closed for this command); the run state lives on the binding, not a new table.

### UC-INT-H05 Backfill and cursor
- Capability: INT-008 Inbound event mapping
- Actors and permission: system.
- Preconditions: a new binding or a resync request.
- Input: provider changes from a cursor.
- Output: the cursor advances only after durable processing; backfill and live changes converge without duplicates; the cursor is progress, not truth.
- Main flow: `IntegrationSyncCursor` moves per batch.
- No-op / rejection / concurrency / retry: an interrupted batch repeats from the last cursor.
- UI states: sync health (I02).
- Rules: integrations.md §36 to §41 INT-013, INT-014; AIREQ086, AIREQ091.
- Acceptance: Given a crash mid-batch, Then no event is lost or duplicated.
- Evidence: BE `IntegrationSyncCursor`, `SyncStatus`, `CalendarSyncUseCase` · FE none · Design none · Tests T-ID `IntegrationSyncCursorTests`, `SyncTransitionMatrixTests`, application-role tests `CalendarSyncAppRoleTests` · Real e2e none
- State: DONE — Run: CalendarSyncAppRoleTests on the application role with row-level security (backfill reads every page and keeps the change token as the position; a later run reads only what changed and duplicates nothing; a run that stops mid-batch resumes from the last saved page with no event lost or repeated; an expired token restarts the read; a message for a run that does not hold the binding does nothing; another workspace sees no binding, link or position). Decision: the position is saved in the same unit of work as its page.

### UC-INT-H06 Detect and resolve a sync conflict
- Capability: INT-008 Inbound event mapping
- Actors and permission: Owner and Admin see conflicts; the system applies the policy.
- Preconditions: both sides changed one event.
- Input: provider revision and fingerprint.
- Output: Lead decision (2026-10-30): Notrelix is the source of truth for dates and titles of items it owns; the provider copy is overwritten on the next push; a conflict is recorded and shown, never silently dropped. Last-write-wins is not used.
- Main flow: fingerprint compare; `CalendarConflictDetectedDomainEvent`.
- No-op / rejection / concurrency / retry: identical content is not a conflict.
- UI states: conflict banner on the item.
- Rules: integrations.md §60 to §64 INT-022, §70; AIREQ087.
- Acceptance: Given both sides changed, Then a conflict is recorded and the Notrelix value stays.
- Evidence: BE `CalendarSyncRules`, `CalendarSyncUseCase`, `CalendarEventLink` conflict fields, `CalendarConflictDetectedDomainEvent`, `ListItemCalendarLinksQuery` (`Integrations.Calendar.ListItemLinks`) · FE conflict card of `CalendarLinkSection`, conflict notice of `PopupBanners` on the item popup · Design `Int-Var-Calendar-Conflict` (Calendar page card; the item notice reuses the popup warning banner) · Tests T-ID `CalendarSyncRulesTests`, `CalendarSyncStateTests`, application-role tests `CalendarSyncAppRoleTests` (item link read and tenant isolation), web tests `calendar-link.component.test.tsx`, `popup-calendar-conflict.component.test.tsx`, mock `integrations-calendar.unit.test.ts` · Real e2e none
- State: DONE — a provider copy that differs from the held value on a Push or Both binding is recorded (the held value stays, nothing is published) and shown on the Calendar page and as a notice on the item in Work Management; identical content clears it; the held value moves only when a Pull binding accepts the provider copy (UC-INT-H03). The item notice is read from `Integrations.Calendar.ListItemLinks` (permission `ManageIntegrations`, so only Owner and Admin are told), and it names what the calendar copy holds and that Notrelix keeps its own value. The provider copy is replaced by the Notrelix value when the item is pushed to the calendar (UC-INT-H07).

### UC-INT-H07 Keep both identities of a mapped event
- Capability: INT-008 Inbound event mapping
- Actors and permission: system.
- Preconditions: an item is linked to a provider event.
- Input: link.
- Output: a unique link per connection holds the Notrelix item id and the provider event id; a provider deletion does not delete the item (INT-018); disconnect keeps links as history.
- Main flow: `CalendarEventLink`.
- No-op / rejection / concurrency / retry: the same event cannot be linked twice on one connection.
- UI states: "linked" chip.
- Rules: integrations.md §44 to §48 INT-016, §50, §51 INT-018, §67; AIREQ088, AIREQ092.
- Acceptance: Given a provider deletion, Then the item remains and the link is marked.
- Evidence: BE `CalendarEventLink` (unique per binding by event and by item), `CalendarSyncUseCase`, `PushItemToCalendarCommand` (`Integrations.Calendar.PushItem`), `GoogleCalendarProviderClient.PutEventAsync`, `IWorkItemCalendarFacts` · FE chip and Add to calendar button of `PopupCalendar` on the item popup, conflict card tag "Linked to calendar" · Design `Int-Var-Calendar-Conflict` (the item popup control reuses the popup quick button and panel) · Tests T-ID `CalendarEventTests`, `CalendarSyncStateTests`, `GoogleCalendarProviderClientTests` (write), application-role tests `CalendarSyncAppRoleTests` (push, settle, removed event made again, refusals, tenant isolation), web tests `popup-calendar.component.test.tsx`, mock `integrations-calendar.unit.test.ts` · Real e2e none
- State: DONE — a sync links an event that carries the item identity, and a provider removal marks the link while the item stays (proven on the application role); the link is unique per event and per item. An item reaches a Push or Both binding through `Integrations.Calendar.PushItem`: the Google client writes an all-day event on the day the item is due on the workspace's clock (a timed event at the provider is turned back into that day) with the item identity in its private properties, the link takes the provider's event id and revision, and the stored value is what the provider answered, so the next read of that event is identical and raises no conflict. Writing the Notrelix value settles a conflict (UC-INT-H06). The item popup shows a "Linked to calendar" chip and an Add or Update button for a person who manages integrations and can edit the card; an item the provider removed is offered again and gets a new event. The write runs when the person presses the button; a change of an item's title or date does not write by itself. No call to the real Google Calendar has been made: the client is proven against a fake HTTP server, following the documented patch merge rule.

### UC-INT-H08 Provider content is untrusted
- Capability: INT-008 Inbound event mapping
- Actors and permission: system.
- Preconditions: provider titles, descriptions, HTML.
- Input: provider payload.
- Output: Lead decision (2026-10-30): text is length-limited and stored as plain text; HTML is stripped; attendee emails never create workspace membership (INT-025).
- Main flow: sanitize at the anti-corruption layer.
- No-op / rejection / concurrency / retry: invalid content is dropped with a reason, the event still maps.
- UI states: none.
- Rules: integrations.md §72, §73 INT-025, §74, §75 INT-026, §76; AIREQ082.
- Acceptance: Given a title with a script tag, Then it is stored as text.
- Evidence: BE `ProviderText` (`Domain/Integrations/Rules`), `IntegrationConnection` (account name), `CalendarWebhookProcessingUseCase` (title) · FE none (no UI) · Design none · Tests T-ID `ProviderTextTests` · Real e2e none
- State: DONE — Run: provider text is plain, bounded text at every place Notrelix keeps it today. `ProviderText.Plain` strips script and style elements with their content, comments and tags (an unclosed tag too), decodes entities once, drops control and zero-width characters, collapses blanks and cuts at a limit without splitting a surrogate pair (`ProviderTextTests`: a title with a script tag is kept as "Review budget", only-markup text is dropped with the reason `Dropped`, escaped markup stays literal text). It runs on the provider account name a connection stores (create and reconnect, cut at the 256-character column length: `AProviderAccountName_IsStoredAsPlainBoundedText_OnConnectAndOnReconnect`) and on the calendar event title before the sync fingerprint is computed, so a title with markup and the same title without it are the same event (`CalendarWebhookProcessingUseCase`). Decisions: the reason (`ProviderTextIssue`) is returned and never stores or echoes the text; a dropped title still maps the event; the calendar webhook keeps only a fingerprint of the title, so there is no stored provider title yet, and the inbound item write of UC-INT-H05 must call the same `ProviderText.Plain` (the description limit `DescriptionMaxLength` is set for it); no code path reads an address in provider text as a workspace member, and none was added. No UI. Not run in this lane: real e2e, the architecture suite in full.

## Capability I. Connection health

### UC-INT-I01 See status, last success and last error
- Capability: INT-009 Connection health
- Actors and permission: Owner and Admin.
- Preconditions: connection exists.
- Input: none.
- Output: status active, paused or error with last success time, last error time and a short error text; target address for webhooks.
- Main flow: shown on each card.
- No-op / rejection / concurrency / retry: error text is redacted.
- UI states: ok, off, warn tones.
- Rules: integrations.md §19 INT-006, §42, §43 INT-015; AIREQ064.
- Acceptance: Given a failing receiver, Then the card shows the last error.
- Evidence: BE `IntegrationConnectionMapper` · FE FE-INT `integrations-view.ts` · Design `Final-Integrations` · Tests MOCK-INT · Real e2e E2E-INT
- State: DONE — Run: the card and the detail read the connection status and the sync health apart, so an expired or withdrawn grant reads "Needs re-authorization" (and the callout offers re-authorization) instead of collapsing into a plain "Error", while a failed delivery leaves the card Active with failed sync health and its last error and time (`integrations-view.unit.test.ts`: expired grant, failed delivery, older answers without a health field; the status is Error only for a grant problem, lead decision 2026-12-06). The error text is the delivery's description only, never the receiver's body or a header (`OutboundWebhookSenderTests.cs`: `TheReceiversBodyAndHeaders_NeverReachTheResult`). Real e2e `integrations.real.e2e.spec.ts` unchanged. Revoked connections are not listed, so "Revoked" never reaches a card.

### UC-INT-I02 Sync health is separate from connection status
- Capability: INT-009 Connection health
- Actors and permission: Owner and Admin.
- Preconditions: a calendar binding.
- Input: none.
- Output: sync health: idle, syncing, degraded, rate-limited, failed, reauthorization-required, resync-required, shown apart from the connection status.
- Main flow: read from the cursor status.
- No-op / rejection / concurrency / retry: none.
- UI states: health chip.
- Rules: integrations.md §42, §43 INT-015.
- Acceptance: Given a valid token and a failing sync, Then status is Active and health is failed.
- Evidence: BE `IntegrationSyncHealth.cs`, `IntegrationCatalog.cs` (`IntegrationConnectionDto.SyncHealth`) · FE `integrations-view.ts` (health chip on the card and the detail) · Design `Final-Integrations` · Tests `IntegrationSyncHealthTests.cs` (run: Application suite) · Real e2e none
- State: DONE — Built and run: sync health is its own field with the closed set of seven values, apart from the status, and shows as a chip on the card and the detail. A failed delivery leaves the status Active (a Paused one stays Paused) and the health Failed with the last error and its time; a later success returns the health to idle; an expired grant still gives status error with health reauthorization-required, also after a failed delivery (`IntegrationSyncHealthTests.cs`, Application suite; `WebhookConnectionStateTests.cs`, Domain suite; `integrations-view.unit.test.ts`: the card keeps Active with failed sync and the last-delivery callout shows without a re-authorize button). A Failed-health connection still receives deliveries (the dispatch skip rules and the execution principal read Paused, Revoked, missing and connector-left, never health), and a webhook whose receiver is failing can now regenerate its signing secret (only a grant error refuses it). Decision: lead decision 2026-12-06, Part 4.

### UC-INT-I03 Skip work with its reason while reauthorization is needed
- Capability: INT-009 Connection health
- Actors and permission: Owner and Admin read the result; the system skips.
- Preconditions: connection Paused or Expired (also Revoked, Error or gone).
- Input: an outbound Slack operation from an Automation rule.
- Output: owner decision 2026-12-13: the step is skipped with its reason and nothing is held. The run ends Skipped (not Failed); the secret of an Expired connection is never used; after reauthorization the next fact runs the rule again, and nothing queued is resumed.
- Main flow: the Slack operation checks the connection before sending; a connection that cannot post ends the step Skipped with a sentence that names the fix; the run history shows the sentence.
- No-op / rejection / concurrency / retry: nothing is sent and no delivery is retried on a skipped step; a skip is not a failure and carries no failure class.
- UI states: Skipped run with the server's own sentence, for example "The Slack connection has expired, so the message was not sent. Reconnect Slack."
- Rules: integrations.md §102; owner decision 2026-12-13 (register 15, point 6) replaces the held-messages part of owner decision 45.
- Acceptance: Given an Expired or Paused Slack connection, When an Automation Slack step runs, Then no message is sent, the run ends Skipped with the reason, and the run history shows that reason. Given the connection is reauthorized, When a later fact matches the rule, Then the rule runs again with the new secret.
- Evidence: BE `SlackMessageActions` (a Paused, Expired, Revoked, Error or missing connection returns Skipped with a reason; nothing is sent), `AutomationSlackConnectionCheck` · FE `workspace-rule-runs.tsx` (skipped run) · Tests `SlackMessageActionsTests.A_connection_that_cannot_post_is_skipped_with_a_reason_and_nothing_is_sent` (Paused and Expired), `AutomationSlackDispatchTests.ASkippedSend_EndsTheRunAsSkipped_NotFailed`, `workspace-automations-page.interaction.component.test.tsx` (expired connection run shows the sentence) · Real e2e none (no live Slack)
- State: DONE — the acceptance is met by the skip behaviour built for UC-INT-F03: the backend skips a send on a paused or expired connection with a reason and sends nothing, the run ends Skipped and the run history shows the sentence. The held list and resume of the earlier definition are not built, by owner decision. Not run in this lane: real e2e (no live Slack), any test beyond reading the existing ones.

### UC-INT-I04 Tell admins when a connection breaks (enterprise baseline)
- Capability: INT-009 Connection health
- Actors and permission: Owner, Admin and the connector owner receive.
- Preconditions: a connection becomes Expired or Error.
- Input: the status fact.
- Output: one notification per outage (not per failed retry) with a link to reauthorize.
- Main flow: Collaboration notification from the Integrations fact.
- No-op / rejection / concurrency / retry: duplicates are collapsed.
- UI states: inbox item.
- Rules: integrations.md §90; AIREQ114. (enterprise baseline)
- Acceptance: Given a token that expired, Then the connector owner gets one inbox item.
- Evidence: BE `IntegrationConnectionExpiredIntegrationEvent`, `IntegrationConnectionExpiredNoticeConsumer`, `IntegrationConnectionNoticeFacts` · FE Inbox row `connection_expired` (`inbox-view.ts`, `inbox.tsx`) · Design none (an Inbox row) · Tests `IntegrationConnectionExpiredNoticeConsumerTests`, `IntegrationConnectionNoticeFactsTests`, `inbox-view.unit.test.ts` · Real e2e none
- State: DONE — Run: when a connection's grant ends (the token refresh job marks it Expired), Collaboration tells the workspace's active Owner and Admin members and the person who connected it, once per outage, in the Inbox. `IntegrationConnectionExpiredNoticeConsumer` reads the connection through the Integrations-owned facts port (`IIntegrationConnectionNoticeFacts`: the connection must still be Expired, so a connection authorized again, revoked or deleted before the consumer ran tells nobody) and the admins through `IWorkspaceMemberFacts`; the stored notification names the connection (provider and account name), links to it as the target `connection` and carries no token, scope or provider text. A redelivery or a retried refresh adds no second notice: the de-duplication key names the connection, the event that ended the grant and the person (`IntegrationConnectionExpiredNoticeConsumerTests`: the audience is the admins plus the connector once, an empty id is dropped, one outage has one key and a new outage another; `IntegrationConnectionNoticeFactsTests`: an Expired connection is named with its connector, an Active one or another workspace's is not an outage, and the domain fact maps to one event). A person who turned the Assigned preference off in-app is not told (the same preference path as the form notice). Web: the Inbox draws the row as "<connection> needs to be authorized again" (English and Vietnamese) and the row opens the connection on the Integrations page (`inbox-view.unit.test.ts`). The event contract manifest and the architecture suite for events, consumers and messaging pass (83 tests). Decisions: only the Expired fact raises the notice, because nothing in the product records the Error status outside the domain, and a repeated Error with another detail would break one-notice-per-outage; the audience is the built-in Owner and Admin members, not custom roles that hold ManageIntegrations (the same shortcut the form notice takes for board managers); the notice type maps to the Assigned preference, the work-for-me type, until the owner names a type of its own. Design: the notice is an Inbox row in the shipped Inbox page and no board draws it; the row reuses the existing sentence layout and adds no new control. Not run in this lane: an Integration test against PostgreSQL for the stored notification and its recipient row, real e2e, a screenshot of the row.

## Capability J. Provider failure normalization

### UC-INT-J01 Provider results map to one taxonomy
- Capability: INT-010 Provider failure normalization
- Actors and permission: system.
- Preconditions: a provider call finished.
- Input: HTTP status, timeout, provider error code.
- Output: Success, Retryable, Terminal, Rate limited, Authorization failed or Unknown outcome; no raw provider text leaves Integrations.
- Main flow: the adapter translates (anti-corruption layer).
- No-op / rejection / concurrency / retry: 5xx, 408, 429, timeout and refusal are retryable; other 4xx are terminal.
- UI states: reason in connection health.
- Rules: integrations.md §5 INT-001, §54, §55, §111 INT-036; AIREQ066, AIREQ113.
- Acceptance: Given a 404 from a receiver, Then Terminal; given a 503, Then Retryable.
- Evidence: BE `OutboundWebhookSender` result enum, `N8nClient` · FE none · Design none · Tests T-AA `N8nDispatchUseCaseTests`, `backend/tests/Notrelix.Infrastructure.Tests/Integrations/Providers/N8nClientTests.cs` · Real e2e none
- State: DONE — Run: one closed set for every adapter, `ProviderOutcome` (Success, Retryable, Terminal, RateLimited, AuthorizationFailed, UnknownOutcome) with `ProviderOutcomes.FromHttpStatus` (404 Terminal, 503 Retryable, 408 Retryable, 429 and 425 RateLimited, 401 and 403 AuthorizationFailed, other 4xx Terminal) in `ProviderOutcome.cs`. The outgoing webhook sender decides its retry from it and exposes it on every result (`WebhookSendResult.Provider`), the n8n result maps onto it (`FromN8n`), and the OAuth token endpoint and the grant revoker classify with it; `ProviderOutcomeTests.cs` (Infrastructure suite, 24 tests), `OutboundWebhookSenderTests.cs`, `N8nClientTests.cs`, `IntegrationProviderGrantRevokerTests.cs` unchanged and green. No raw provider text leaves Integrations (the result description names the status only). Decision: the Google Calendar adapter is inbound webhook verification only (UC-INT-G, DONE); there is no outbound calendar adapter to map yet, and the sync adapters of H04 to H06 will use this type.

## Capability K. Integration management frontend

### UC-INT-K01 The Integrations page
- Capability: INT-011 Integration management frontend
- Actors and permission: Owner and Admin; others see permission denied.
- Preconditions: workspace route.
- Input: workspace id.
- Output: catalog list, connection cards with status, actions; the `connected` and `error` query results as toasts.
- Main flow: as A01, B01 to B04, F02.
- No-op / rejection / concurrency / retry: a workspace switch clears state; a forbidden list shows permission denied.
- UI states: loading, empty, error, permission denied, pending.
- Rules: AIREQ098, AIREQ099; DESIGN.md (Integrations); team spec section 38.
- Acceptance: Given an Admin, Then the page lists and manages connections; given a Member, Then permission denied.
- Evidence: BE routes of INT-A to INT-F · FE FE-INT `integrations.tsx`, `use-integrations.ts`, `integrations-api.ts` · Design `Final-Integrations` · Tests MOCK-INT · Real e2e E2E-INT
- State: DONE — Run: the page lists and manages connections for an Admin and shows the permission-denied page to a Member (`integrations.interaction.component.test.tsx`: member surface without catalog or open buttons; `integrations.mock.e2e.spec.ts`; real e2e `integrations.real.e2e.spec.ts`). Loading, empty, error with retry and forbidden are drawn for the list and the detail, and the delivery log has its own loading, error, empty and more states. The provider redirect shows a success toast naming the provider or an error toast that says refused or failed (`integrations-view.unit.test.ts`). Design: the `Workspace/Integrations` stories are in the UI evidence manifest with 1 px snapshots and axe on CI, left unchanged by this pass. Not run in this lane: Storybook axe and the 1 px diff, real e2e.

### UC-INT-K02 Confirm a disconnect
- Capability: INT-011 Integration management frontend
- Actors and permission: Owner and Admin.
- Preconditions: a connection card.
- Input: confirm.
- Output: the dialog states what stops and what stays; the connection goes.
- Main flow: dialog then DELETE.
- No-op / rejection / concurrency / retry: cancel changes nothing.
- UI states: destructive confirmation, pending, error.
- Rules: integrations.md §97 INT-033; DESIGN.md destructive actions.
- Acceptance: Given the dialog, When confirmed, Then the card disappears.
- Evidence: BE as B04 · FE `IntegrationDisconnectDialog` in FE-INT · Design `Final-Integrations` · Tests MOCK-INT · Real e2e E2E-INT
- State: DONE — Run: the dialog states what stops and what stays, cancel changes nothing, confirm disconnects once and is disabled while pending (`integrations.interaction.component.test.tsx`, `FUI[workspace.integrations:disconnect]`); the card disappears after the delete (real e2e `integrations.real.e2e.spec.ts`: Disconnect after the confirmation); the grant is revoked at the provider and the secret destroyed (UC-INT-B04, DONE). Impact counts belong to UC-INT-B05, a separate use case.

### UC-INT-K03 Connection detail page
- Capability: INT-011 Integration management frontend
- Actors and permission: Owner and Admin.
- Preconditions: a connection.
- Input: connection id.
- Output: tabs for status, activity, permissions granted, "cannot do" list, used by.
- Main flow: as B07.
- No-op / rejection / concurrency / retry: none.
- UI states: loading, error, permission denied.
- Rules: AIREQ098.
- Acceptance: Given a connection, Then the detail matches the artboard.
- Evidence: BE `ListConnectionActivity` (`.../{connectionId}/activity`), `GetConnectionUsedBy` (`.../{connectionId}/used-by`) with `ConnectionActivityUsageAndImpactTests` · FE `integrations-view.ts` and `integrations-surface.tsx` (Activity, Used in and runs-as states: loading, empty, failed, denied) with `integrations-view.unit.test.ts` and `integrations.interaction.component.test.tsx` (tab order, one panel at a time, empty Permissions tab, live panels per tab) · RLS `IntegrationConnectionReadsNonMemberTests` · Design `Int-Detail`, `Int-Detail-T`, `Int-Detail-M` · Real e2e none.
- State: DONE — Run: the detail is tabbed (Status, Activity, Permissions granted, Used by) at desktop, tablet and phone widths through the shared `ScrollTabs`: the head and its actions stay above the strip, one panel shows at a time, the tab strip scrolls sideways instead of wrapping, and each panel keeps a minimum height so switching tabs does not move the strip. Status holds health, the reauthorization callout, pending actions, overview, configuration and secret, and deliveries; Activity the activity list; Permissions granted the granted and cannot-do lists and who can re-authorize (a line says so when a connection holds none); Used by the used-in list and the runs-as box. Activity and Used by read live from the activity and used-by endpoints with loading, empty, failed and refused states. Decision: no new endpoint; the four tabs use what the detail, activity and used-by reads already return. Still open, outside this screen: (1) no rule editor writes a rule's `connectionId` (UC-AUT-D09), so the Used by tab and the runs-as box stay empty in a live workspace; (2) the Retries, Paused, Unknown, Empty log and Error variants of the board are not drawn as stories. Not run in this lane: Storybook axe, screenshot review at 1440, 1024 and 390, box-tree diff, real e2e.

### UC-INT-K04 Live connection and sync progress
- Capability: INT-011 Integration management frontend
- Actors and permission: Owner and Admin.
- Preconditions: page open.
- Input: connection and sync events.
- Output: the card updates; after a gap the page refetches durable state.
- Main flow: realtime invalidation of the connection queries.
- No-op / rejection / concurrency / retry: a stale event never overwrites the new workspace.
- UI states: live badge.
- Rules: integrations.md §95, §96 INT-032; AIREQ101.
- Acceptance: Given a status change, Then the card updates without reload.
- Evidence: BE `IntegrationConnectionChangedEventMapper` (every connection, permission and calendar sync fact except a renewed token), `IntegrationConnectionRealtimeConsumer` (one `integration.changed` frame on the own stream of each Owner and Admin, without content) · FE `frontend/apps/web/src/realtime/integrations-realtime-adapter.ts`, `realtime-lifecycle.tsx` (reads again after a gap) · Design none · Tests `IntegrationConnectionStateChangedTests`, `IntegrationConnectionRealtimeConsumerTests`, `integrations-realtime-adapter.unit.test.ts`, `realtime-chat-lifecycle.component.test.tsx` · Real e2e `frontend/e2e/real/integrations.real.e2e.spec.ts`
- State: DONE — the frame carries no state, so the page always shows what the read endpoints answer.

## Capability L. Rate, retry and provider limits

### UC-INT-L01 Back off on a provider rate limit
- Capability: INT-012 Rate/retry/provider limits
- Actors and permission: system.
- Preconditions: a 429 or retry-after.
- Input: response.
- Output: the next attempt waits for retry-after or the backoff; rate limit never marks the connection failed; backoff is visible in health.
- Main flow: the sender returns Retryable; a 429 or 503 with Retry-After waits for the receiver's time, stored on the delivery row, and the due sweep sends the same message again; without Retry-After the broker retry applies fixed intervals.
- No-op / rejection / concurrency / retry: no hot loop; no in-process wait holds a consumer slot, so one bad receiver cannot stall other workspaces; the wait counts toward the eight attempts; a send claimed by one pass is never claimed again.
- UI states: "rate-limited" chip.
- Rules: integrations.md §58, §59 INT-021; AIREQ068, AIREQ115.
- Acceptance: Given retry-after 30 s, Then no attempt is made before 30 s.
- Evidence: BE `IntegrationWebhookDispatchRequestedConsumer.cs` (Retry-After wait), `IntegrationWebhookRetryDue.cs` (due sweep and worker), `OutboundDeliveryLogEntry.cs` (RecordRetryAfter), `IntegrationConnection.cs` (RecordRateLimited), `IntegrationSyncHealth.cs` (rate-limited), migration `AddOutboundDeliveryRetryWait` · FE `integrations-view.ts` (rate-limited chip and waiting rows, existing) · Design none · Tests `WebhookRedeliveryPolicyTests.cs`, `OutboundDeliveryLogEntryTests.cs`, `IntegrationWebhookDispatchRequestedConsumerTests.cs`, `IntegrationSyncHealthTests.cs`, `IntegrationWebhookRetryIntegrationTests.cs` (PostgreSQL), `WebhookRetryAfterTests.cs` · Real e2e none
- Built: `WebhookRetryAfter.cs` parses the Retry-After header (seconds or HTTP date) on any failed answer and caps it at one hour (decided by the coordinator under owner delegation: the cap stays one hour). Tests: `WebhookRetryAfterTests.cs` (Infrastructure suite).
- Decided (no owner question left): the transport is the durable due sweep, not a broker plugin and not an in-process wait, because an in-process wait holds a consumer slot shared across tenants.
- State: DONE — Run: a 429 or 503 with Retry-After is not sent again before its wait ends and is sent again after it (`IntegrationWebhookRetryIntegrationTests.cs`: a wait not yet ended is untouched; an ended one is published once with the same delivery identity and payload; two passes at once publish once; a claim whose send never completed is taken again after its lease); the cap applies (`IntegrationWebhookDispatchRequestedConsumerTests.cs`: a 86 400 s wait is held one hour); a rate limit never marks the connection failed and the health reads rate-limited until the next settled delivery or until the wait is due (`IntegrationSyncHealthTests.cs`); the attempt budget holds (the eighth rate-limited attempt fails, `ARateLimitedAttemptThatUsesUpTheBudget_FailsAndIsNotWaitedOn`); a paused connection is skipped at the later send and its message is cleared; one workspace's wait does not hold back another's; a settled delivery is never sent again; a 429 without Retry-After keeps the in-process schedule.

### UC-INT-L02 Queued work after a disconnect never runs
- Capability: INT-012 Rate/retry/provider limits
- Actors and permission: system.
- Preconditions: deliveries or operations queued when a connection is revoked or paused.
- Input: queued intent.
- Output: the dispatch consumer skips a Paused, Revoked or deleted connection; no call uses a retired secret.
- Main flow: the consumer rechecks the connection at send.
- No-op / rejection / concurrency / retry: skipped intents are recorded as skipped, with the reason.
- UI states: none.
- Rules: integrations.md §102; AIREQ063.
- Acceptance: Given a queued delivery and a disconnect, Then no request is sent.
- Evidence: BE `IntegrationWebhookDispatchRequestedConsumer.cs`, `OutboundDeliveryLogEntry.cs` (RecordSkipped) · FE none · Design none · Tests `OutboundDeliveryLogEntryTests.cs` (Domain), `IntegrationWebhookDispatchRequestedConsumerTests.cs` (Infrastructure), T-II `WebhookFanOutRuntimeChainIntegrationTests` · Real e2e none
- State: DONE — Run: the consumer rechecks the connection at send and skips a Paused, disconnected, missing or suspended-Account connection, or one whose connector has left, with no request and the reason in the log (`IntegrationWebhookDispatchRequestedConsumerTests.cs`, Infrastructure suite, 7 tests, the handler counting requests: zero for each skip); a test delivery still reaches a Paused connection. On PostgreSQL through the real broker chain: a queued delivery for a Paused connection is Skipped with `ConnectionPaused`, zero attempts and no failure on the connection (`WebhookFanOutRuntimeChainIntegrationTests.AQueuedDeliveryForAPausedConnectionIsSkippedAndRecordedAndNeverSent`), and paused connections get no delivery row from the fan-out. Domain: `OutboundDeliveryLogEntryTests.cs`.

## Capability M. Entitlement integration

### UC-INT-M01 Plan limits on connections and premium providers
- Capability: INT-013 Entitlement integration
- Actors and permission: Owner and Admin.
- Preconditions: Billing capability facts for connections and providers.
- Input: connect.
- Output: allowed or rejected with a limit message; a downgrade pauses premium sync but keeps the connection, mappings and history; Billing never owns a connection.
- Main flow: ask Billing for the capability before connect.
- No-op / rejection / concurrency / retry: concurrent connects use one capacity operation id.
- UI states: plan-gated card, limit notice.
- Rules: integrations.md §88, §89 INT-030; AIREQ052, AIREQ053.
- Acceptance: Given a plan allowing 1 webhook, When a second is added, Then rejected with the limit message.
- Evidence: BE `CONNECTION_COUNT` capability (Free 3, Pro 25, Enterprise unlimited, seeded by `PlanCatalogSeed`; older databases and published revisions get it from migration `AddConnectionCountPlanLimit`); `IntegrationPlanLimit.EnsureRoomAsync` asks `IBillingCapabilityFacts` before a new connection in `ConnectWebhook`, `StartIntegrationAuthorization` (before the member leaves for the provider) and `CompleteIntegrationAuthorization` (before the tokens are stored); a reauthorization keeps its slot; Billing counts the live connections through `IBillingUsageReader.CountConnectionsAsync`; refusal is 403 `plan.feature_not_enabled`, 422 `plan.limit_reached`, 503 when Billing cannot answer; the OAuth callback sends a refused member back to the page with the generic failure line · FE the connect dialog and an authorization start say the plan has no room, in Vietnamese and English; the mock backend mirrors the cap; `ListIntegrations` answers `hasRoom` and the catalog cards read it · Design `Final-Integrations` plan-gated card not drawn as a separate card · Tests `IntegrationPlanLimitTests`, `BillingCapabilityFactsProviderTests` (ConnectionCount), `ConnectionPlanLimitRealRoleTests` (app role: full plan, two at once, older database), mock `integrations-plan-limit.unit.test.ts` · Real e2e none
- State: DONE — a plan holding 3 connections refuses the fourth, webhook or provider; a provider already connected is
  reauthorized on a full plan; a downgrade never touches an existing connection, mapping or history, it only blocks new ones
  until the workspace is under the limit; two connects at once cannot both take the last slot (an admission lock held to
  commit). On a full plan the integrations page says so on the cards before any click: a note with the way to the plans for a person who may read billing and "ask a billing manager" for anyone else; the list read carries only yes or no (`hasRoom`), no plan figure. Decisions: no provider is premium, so the plan gate is the
  connection count; `MaxWebhooksPerWorkspace` (10) stays as the abuse cap beside the plan limit.

## Capability N. Hardening and security

### UC-INT-N01 Outgoing webhooks cannot reach internal networks
- Capability: INT-014 Hardening/security
- Actors and permission: system.
- Preconditions: a webhook address.
- Input: address.
- Output: https only and public addresses in production; link-local (cloud metadata) never; the resolved address is checked at connect time so a name that later points inward is refused; redirects are not followed.
- Main flow: shape check at connect, then `ConnectCallback` check at send.
- No-op / rejection / concurrency / retry: the Development override allows http and private networks.
- UI states: address error on the field.
- Rules: integrations.md §107 threat model, §75; AIREQ066.
- Acceptance: Given `https://169.254.169.254/`, Then refused at connect and at send.
- Evidence: BE `WebhookAddressPolicy`, `WebhookTargetPolicy`, `OutboundWebhookSender.ConnectAsync` · FE FE-INT (field error) · Design none · Tests T-II `WebhookFanOutRuntimeChainIntegrationTests`, `backend/tests/Notrelix.Application.Tests/Features/Integrations/WebhookDeliveryRulesTests.cs` · Real e2e E2E-INT (a refused address is asserted)
- State: DONE — Run: the connect-time shape check (`WebhookDeliveryRulesTests.cs`) and the send-time check against a hostile resolver: `OutboundWebhookSender.ResolveAllowedAsync` is the connect step's resolution, now injectable, and `OutboundWebhookConnectPolicyTests.cs` (Infrastructure suite, 16 cases) refuses a name that resolves to cloud metadata, loopback, private, carrier-grade NAT, unique-local, link-local, an IPv4-mapped metadata address or the unspecified address in production, refuses an answer that mixes a public and an internal address, an empty answer, and a literal metadata address without asking the resolver, and the Development override never allows metadata. A refused address is not retried (`OutboundWebhookSenderTests.cs`) and shows as a field error at connect (real e2e `integrations.real.e2e.spec.ts`).

### UC-INT-N02 Connect, pause and disconnect are audited
- Capability: INT-014 Hardening/security
- Actors and permission: Owner and Admin read the audit log.
- Preconditions: a connection change.
- Input: the change.
- Output: an audit entry with actor, provider, action and result; no secret or token.
- Main flow: Governance records from Integrations facts.
- No-op / rejection / concurrency / retry: duplicates make one entry.
- UI states: audit list.
- Rules: integrations.md §83 INT-029, §84; AIREQ113. (enterprise baseline)
- Acceptance: Given a disconnect by Hoa, Then the audit log shows it.
- Evidence: BE `IntegrationConnectionAudit` adds one row to the same unit of work as the change for connect (`CompleteIntegrationAuthorization`, `ConnectWebhook`, `ConnectCalendar`), reauthorize (the same handlers on a live connection), pause, resume and disconnect (`PauseIntegration`, `ResumeIntegration`, `DisconnectIntegration`, `DisconnectCalendar`); the secret regeneration row already existed under its own name. A refused command or a repeat that changes nothing writes no row. The RLS read policy on `audit.audit_logs` now lets a workspace Owner or Admin read that workspace's rows (`010_policies_events_messaging_audit_ops.sql`; before, the app role read no audit row). FE the connection's Activity list names each action in vi and en (`integrations-view.ts`, `integrations.copy.ts`). Tests: `IntegrationConnectionAuditTests` (per handler, no secret in any row), `IntegrationConnectionAuditAppRoleTests` (connect, pause, disconnect read back through the activity endpoint on the app role), `AuditLogWorkspaceReadAppRoleTests` (Owner reads; another workspace's Owner and a Member read none), `IntegrationConnectionReadsNonMemberTests` (activity refusals), `integrations-view.unit.test.ts`, `integrations.interaction.component.test.tsx`. Real e2e none.
- State: DONE — Run: a connect, a reauthorize, a pause, a resume and a disconnect each leave one audit row (actor, connection id, provider, action, time, no token or secret), and the connection's Activity list shows them in words for Owner and Admin. Decision: the workspace audit page (`/admin/audit`) lists account administration changes only, so integration rows are read on the connection's Activity list (the ManageIntegrations permission, Owner and Admin); no integration rows were added to that page. Health Failed and recovered are recorded by the delivery consumers, not a lifecycle handler, so they are not audited here. No handler edits a connection's configuration, so no configuration row exists.

## Endpoints with no use case

None. Every route of `backend/src/Notrelix.API/Endpoints/Automation/**` and `backend/src/Notrelix.API/Endpoints/Integrations/**` appears in an Evidence line: Automation.Rules.Create (UC-AUT-A01), .List (A03), .Update (A04), .Delete (A05), .SetEnabled (E01), Automation.Executions.List (J01); Integrations.Connections.List (UC-INT-A01), .Authorize (C01), .Callback (C02), .Pause (B02), .Resume (B03), .Test (F02), .Disconnect (B04), Integrations.Webhooks.Connect (B01), Integrations.Calendar.Connect (H01), .Disconnect (H02), .HandleWebhook (G01).

# Part 4. Product decisions applied

Owner decisions (from the owner's decision list, used here by number; the text is restated, the source file is a private planning file):

- Product decision (owner, 2026-10-27), item 44, OD1: rules keep workspace URLs with a `boardId`; a board run feed is added later.
- Product decision (owner, 2026-10-27), item 44, OD2: editing a rule creates a new version; runs already started finish on the old one.
- Product decision (owner, 2026-10-27), item 44, OD3: drafts do not count toward the rule limit; only enabled rules count.
- Product decision (owner, 2026-10-27), item 44, OD4: conditions are "all of, equals" only; no OR and no nesting in version one.
- Product decision (owner, 2026-10-27), item 44, OD5: the first schedule release is daily and weekly at a fixed time with the time zone fixed per board; a missed run defaults to "run once".
- Product decision (owner, 2026-10-27), item 44, OD6: a board Manager picks the person a rule runs as (a person who can edit the board); a workspace Admin may take over.
- Product decision (owner, 2026-10-27), item 44, OD7: a rerun runs the failed step only, on the same version snapshot, at most 3 manual reruns per step.
- Product decision (owner, 2026-10-27), item 44, OD8: the manual trigger button on the item page is deferred.
- Product decision (owner, 2026-10-27), item 44, OD9: the email-to-board trigger is deferred until verified provider intake exists.
- Product decision (owner, 2026-10-27), item 44, OD10: the phone offers read, enable and disable, and the run log; editing stays on web.
- Product decision (owner, 2026-10-27), item 45: three providers (Google Calendar, Slack, outgoing webhook) plus "coming soon" cards; workspace scope; a `reauthorization-required` status; up to 8 retries per event; secret regeneration; disconnect keeps created links.
- Product decision (owner, 2026-10-27), item 47: mobile uses a bearer token with rotating refresh; offline is read cache only.
- Product decision (owner, 2026-10-27), items 56 and 57: Work Management publishes completed item facts through the outbox; the field-value-changed fact carries the stored JSON text.
- Product decision (owner, 2026-10-27), board archive: archiving a board pauses its automation rules and integration sync; unarchive resumes them.

Lead decisions made in this catalog:

- Lead decision (2026-10-30): workspace-level rules (no board) stay in the API but are not offered in the UI until a workspace-level trigger source exists (UC-AUT-A02).
- Lead decision (2026-10-30): deleted rules can be restored inside the 90-day history window and come back Disabled (UC-AUT-A07).
- Lead decision (2026-10-30): a condition that is not met is recorded as an execution with status Skipped and never counts as a failure (UC-AUT-C02).
- Lead decision (2026-10-30): a failed step stops the execution; later steps show Not run; earlier effects are kept; no automatic rollback (UC-AUT-D06).
- Lead decision (2026-10-30): the `SlackMessage` action is not released until the Slack outbound operation (UC-INT-F03) exists, and the API refuses unreleased action and trigger types (UC-AUT-D09, B04).
- Lead decision (2026-10-30): a board run feed first, a workspace run feed after (UC-AUT-J03).
- Lead decision (2026-10-30): run history of live rules is kept 400 days, then purged (UC-AUT-J04).
- Lead decision (2026-10-30): on a plan downgrade existing rules keep running and stay editable, new rules are blocked until under the limit, premium triggers or actions are paused with a visible reason, history is kept (UC-AUT-M03).
- Lead decision (2026-10-30): Automation has no service principal in version one; every rule runs as a named person (its runner). A service principal needs its own decision (automation.md §63).
- Lead decision (2026-10-30): version one has no third-party marketplace or plugin runtime; extensions are outbound webhooks or scoped API clients, and a directory needs an admin allow-list and a review process first (UC-INT-A03).
- Lead decision (2026-10-30): the Slack outbound adapter asks for the minimum scope `chat:write` only (UC-INT-F03).
- Lead decision (2026-10-30): in a sync conflict Notrelix is the source of truth for the dates and titles of items it owns; conflicts are recorded and shown; last-write-wins is not used (UC-INT-H06).
- Lead decision (2026-10-30): provider text is length-limited, stored as plain text, HTML is stripped, and a provider user never becomes a workspace member by being named in a payload (UC-INT-H08).
- Lead decision (2026-12-06): a workspace holds at most 200 rules (drafts and disabled ones included, deleted ones excluded), which bounds the rule list to one read without a paging contract; create and restore refuse past it with `Automation_Rule_TooManyRules`. The plan limit still counts only enabled rules (UC-AUT-A03, M04).
- Lead decision (2026-12-06): a rule edit must name the configuration version the editor read; a stale version answers 412 and saves nothing, and saving the same name, definition and runner is not a new version (UC-AUT-A04, OD2). Enable and disable are not covered by this decision.
- Lead decision (2026-12-06): a Set-field value is stored as its field's type says (text as a string, number as a number, date as a round-trip date, checkbox as a boolean); the editor never guesses the kind from how the text looks. Option and relation fields are not offered to the action yet (UC-AUT-D04).
- Lead decision (2026-12-06): an integration runs as the person who connected it, limited to that person's own permissions at the moment of the run; if they have left the workspace or lost the permission, the run is refused with a stable reason (`integrations.principal.connector-removed`, `integrations.principal.connector-forbidden`). The triggering person never widens it. Built as `IIntegrationExecutionPrincipal` (membership and the canonical permission decision of the owning context, asked for the connector); the outgoing webhook dispatch already runs through it (skip reason `ConnectorRemoved`). Provider comment sync (UC-COL-H07) and the anonymous principal (UC-COL-H08) are separate.
- Lead decision (2026-12-06): provider-side revoke on disconnect is built now (owner: a single user); it is best effort, never blocks the disconnect, and a failure is recorded in the audit trail (UC-INT-B04).
- Lead decision (2026-12-06): status says whether a connection is usable and health says how the last runs went. A failed outgoing-webhook delivery leaves the status Active (or Paused) and sets the sync health to Failed with the last error shown; the status Error is reserved for grant problems (the "Needs re-authorization" cases). A later success returns the health to idle (UC-INT-I02, UC-INT-I01).
- Lead decision (2026-12-06): a rule's runner can be changed on its own, without editing the definition; the change is a new configuration version, the new runner must hold every action's permission on its targets now (the proof an edit asks of its editor), naming the current runner is a no-op, and the board path never changes the runner of a rule with an integration action (UC-AUT-E04, OD6).
- Lead decision (2026-12-06): the check before turning a rule on lists exactly what the enable would refuse (an invalid definition, no runner, a runner who lost access, each archived or deleted target); it has no non-blocking findings until a source of them exists (a connection that needs reauthorization, UC-INT-C04), and the server check on enable stays the authority (UC-AUT-E07).
- Lead decision (2026-12-06): the rule list reports a stored rule the code no longer understands as invalid with its stable rule code; such a rule cannot be turned on and fails closed at run time, and the web locks its switch while it is off (UC-AUT-B07).
- Lead decision (2026-12-06): run history of a live rule is purged 400 days after the run finished, and the finished runs of a rule deleted for more than 90 days go with it; a Queued or Running run is never purged, and the retention cannot be set under 91 days so a live rule's history always outlasts a deleted rule's (UC-AUT-J04).
- Lead decision (2026-12-06): version one reconciles an unknown provider outcome or a stuck provider claim by an operator runbook (`backend/docs/operations/configuration-and-runtime.md`, Stuck provider claim) with the decision recorded in the change record; there is no in-app operator action and no automatic re-fire (UC-AUT-H05, UC-AUT-N03, UC-AUT-G04).
- Lead decision (2026-12-06): a call to n8n carries `X-Notrelix-Operation` (the execution id of the payload, the same on every retry) and is signed with HMAC-SHA256 over `timestamp.body` using `N8n:WebhookSecret` when one is set, like an outgoing webhook; the port keeps its signature (UC-INT-F04).
- Lead decision (2026-12-06): connecting a provider account other than the one used before (the live connection's, or the last disconnected one in the same workspace) asks first and is stateless: the callback stores nothing and redirects with both account names, the member confirms in a dialog and passes the provider again with the confirmation in the signed state; the old connection then ends like a disconnect and a new one is created. An account the provider did not name on either side cannot be compared and is accepted. Google names the account by the id_token `sub` and `email` (scopes `openid` and `email` added), Slack by the team id and name (UC-INT-B06, C04).
- Lead decision (2026-12-06): `reauthorization-required` is the sync health value, not a ninth connection status, and reauthorization restores the secret in place; held operations were to be listed and resumed by UC-INT-I03; the owner decided on 2026-12-13 that nothing is held, so UC-INT-I03 is a skip with its reason (UC-INT-C04).
- Lead decision (2026-12-06): a connection configuration is a discriminator plus a schema version over typed columns, never schema-less JSON; one this build does not know is not used: the delivery is skipped with the log reason `ConfigurationUnsupported` and the connection status stays as it was, because Error is only for grant problems (UC-INT-D02).

# Part 5. Canonical updates required

For `docs/product/automation.md`:

- Section 61.1 / 61.2: add that enable, disable and edit carry an expected version and that enable and disable carry an idempotency key.
- Section 12 (edit while enabled): state that every edit creates the next configuration version and a stale expected version is a conflict.
- Section 33 and 106: add the execution status Skipped: "A matching fact whose conditions are false is recorded as a Skipped execution, never as Failed, never counted toward automatic disable."
- Section 52: replace the policy list with: "A multi-action Execution stops at the first failed step. Later steps show Not run. Earlier effects stay. A manager may rerun the failed step only, on the same version snapshot, at most three times."
- Section 59: add "History of an enabled or disabled Rule is kept 400 days; history of a deleted Rule stays readable 90 days."
- Section 72 and 73: add the downgrade rule: "On a downgrade existing Rules keep running and stay editable; creating a Rule or enabling one over the limit is refused; premium triggers or actions pause with a visible reason; history is kept."
- Section 63: add "Version one has no service principal; every Rule runs as one named person."
- Section 73 / 79: record that only enabled Rules count toward the Rule limit (owner decision, drafts excluded).
- Section 84 / 109: add "The API refuses a trigger or action type that has no runtime consumer or executor."

For `docs/product/integrations.md`:

- Section 99: add "A Revoked Connection is never revived; connecting the same provider again creates a new Connection. A different provider account needs explicit confirmation."
- Section 110: add the version-one provider list (Google Calendar, Slack, outgoing webhook), the Slack scope `chat:write` for outbound messages, and "no third-party marketplace or plugin runtime in version one; extensions are outbound webhooks or scoped API clients."
- Section 60 to 64: add "In a sync conflict Notrelix is the source of truth for dates and titles of items it owns; conflicts are recorded and visible."
- Section 76: add "Provider text is stored as plain text, length-limited; HTML is stripped."
- Section 57: add the webhook retry budget "up to 8 attempts per event with backoff, then Failed and visible."
- Section 88 and 89: add that the per-workspace webhook maximum comes from Billing capability facts, not a constant.

# Part 6. Not covered

| Product-doc section | Reason |
|---|---|
| automation.md §1 to §4 (mission, owns, does not own, language) | Definitions; no flow of their own. |
| automation.md §53 Compensation | Folded into UC-AUT-D06 and UC-AUT-H03: compensation is a new action, not a rollback; no separate use case. |
| automation.md §63 Service principal | Lead decision: none in version one; recorded in Part 4. |
| automation.md §46 Documents action, §95 to §97 relations to Work, Documents, Collaboration | No Documents action is released (AIREQ025). Work and Collaboration actions are covered in D01 to D05. |
| automation.md §81, §82 Agents (AUT-027), §83, §84 arbitrary code (AUT-028) | Not product. Agents need explicit admission; arbitrary code is never offered. The domain `Agents` folder is evidence only (AIREQ045, AIREQ046). |
| automation.md §92 Analytics | Analytics owns derived metrics; see the Analytics catalog. |
| automation.md §99 Governance policy changes by rules (AUT-033) | A negative rule: no action may change permissions; enforced by the action allow-list (D01 to D09). |
| automation.md §105 Schedule deletion | Covered with rule delete in UC-AUT-A05 once schedules exist (UC-AUT-B05). |
| automation.md §108 to §122 (alignment, ambiguity, change impact, checklists, evidence, stop conditions) | Guidance for implementers, not user flows. |
| integrations.md §1 to §4, §118 to §119, §131 to §132 | Definitions and alignment notes. |
| integrations.md §5, §6 provider adapters, §114 to §117 migration, adapter replacement, service extraction | Architecture topics; covered by AIREQ119 to AIREQ125 and the architecture gates, no user flow. |
| integrations.md §11, §12 account versus workspace scope | Lead and owner decision 45: workspace scope only in version one; account-level connections are not offered. |
| integrations.md §13, §14, §83, §84 Governance relation | Covered by the permission line of each use case (ManageIntegrations). |
| integrations.md §86, §87 Identity and Accounts relations | Provider identity never becomes login or membership (UC-INT-H08, UC-INT-B06); no separate flow. |
| integrations.md §79 to §82 Work, Documents, Collaboration relations, file-provider adapters | File-provider adapters (OneDrive, SharePoint, Google Drive) are shown as coming-soon cards only (UC-INT-A02); building one needs a product decision. |
| integrations.md §91, §92 Analytics and Search | Owned by those contexts. |
| integrations.md §104, §105, §106 provider-held copies, data residency and privacy | Policy topics with no flow yet; deletion of provider-held copies is the provider's responsibility (INT-034); data residency needs an owner decision before a use case. |
| integrations.md §120 to §130 change impact, checklists, testing, stop conditions | Guidance for implementers. |
| Integrations on the phone | Owner decision 47 and the design give the phone read-only Automation only; no Integrations screen is designed. |
| Board-scoped connections | Owner decision 45: workspace scope only. |

## Lane decisions

- 2026-12-13 | UC-INT-H01 | A calendar binds to an Active connection by id and reads its token only behind the connection's secret reference; the connect request no longer carries an access token. | The OAuth flow already holds the grant, and a second copy of a token in a binding request is a leak surface.
- 2026-12-13 | UC-INT-H01 | Microsoft binds but has no provider adapter, so its sync fails with a code. | The catalog has no Microsoft entry yet and guessing its protocol would call a provider wrongly.
- 2026-12-13 | UC-INT-H04 | The run state (status, run id, wait, last error code) lives on the binding and the run is queued through the outbox; no new table. | A binding has one run at a time, so a column set answers the second press without a new table or policy.
- 2026-12-13 | UC-INT-H05 | The read position is saved in the same unit of work as its page and the final page's change token becomes the position. | A crash then repeats at most one page, and reconciling a page twice changes nothing.
- 2026-12-13 | UC-INT-H06 | On a Push or Both binding a provider copy that differs from the held value is recorded as a conflict and the held value stays; on a Pull binding the provider copy is accepted. | Notrelix owns the dates and titles of its items, and a Pull binding has no other source.
- 2026-12-13 | UC-INT-H07 | A provider removal marks the link and publishes a deleted fact; nothing is deleted. | The item outlives the calendar event (INT-018) and the link is history.
- 2026-12-13 | UC-INT-H03 | The fact id is derived from the binding, the provider event and the content, so a duplicate delivery is the same fact. | Publication once needs no extra table.
- 2026-12-13 | UC-INT-H02 | The unlink and sync endpoints require an Idempotency-Key. | A repeated press answers the stored result instead of acting again.
- 2026-12-13, UC-AUT-D09: the Slack action is written on the workspace Automation page, next to the webhook rule, because the server refuses an integration action on a board rule and a workspace rule is where the n8n action already lives.
- 2026-12-13, UC-AUT-G06: a test run is a read (GET) on a saved rule for a chosen card, and is offered on board rules only, because it must create no execution and a workspace rule has no card; the frozen P5 note that deferred it is lifted by the owner-delegated product decision.
- 2026-12-13, UC-AUT-D09: only the workspace's Slack connections that are Active are offered, because the list read carries no grant and a connection that cannot post would only be refused at save.
- 2026-12-13, UC-AUT-D09: the form words each server refusal by a stable rule code, because the server's sentence is English and the page is in two languages.
- 2026-12-13, UC-AUT-D09: creating a Slack rule now asks ManageIntegrations as well as ManageAutomation, because editing and turning on already did and a webhook rule asks both at create.
- 2026-12-13, UC-INT-F03, UC-INT-I03: the owner decided that a Slack step on a paused or expired connection is skipped with its reason and not held or resumed (register 15, point 6). F03 stays DONE; I03 becomes DONE because its acceptance, rewritten as a skip with a reason, is met by the F03 behaviour and tests. Earlier note: the held-for-reauthorization step is shown as the Skipped run the backend ends with, with the server's own sentence, because the backend skips and does not hold, and a held queue would be a new runtime.
- 2026-12-13, UC-INT-F03: a run skipped by the connection no longer reads as "the conditions were not met", because the run list used that text for any skip reason it did not know.
- 2026-12-13, UC-INT-K03: tabs show one panel at a time and each panel has a height floor, because a tab strip that moves when the content below it changes height reads as a jump.
- 2026-12-13, UC-INT-K03: no new endpoint, because the detail, activity and used-by reads already carry everything the four tabs show.
- 2026-12-13, UC-INT-K03: the missing `connectionId` writer is tracked under UC-AUT-D09, not under this screen, because the fix is in the rule editor and the Used by tab already reads the right endpoint.
- 2026-12-28 UC-AUT-C03: built on the lead decision of 2026-12-18: all or any with one nested group, at most ten tests; person and team tests read who caused the trigger (team membership as it is when the rule runs, nobody means not met); the time test is whole days since creation or the due date; a scheduled rule takes no person or team test.
- 2026-12-13 UC-AUT-A08: stays deferred and is not built, because the frozen P5 decisions defer templates, no later decision lifted that (unlike scheduling), and there is no drawn gallery, no template content and no definition schema; the build order is in the use case.
- 2026-12-29 UC-AUT-A08: built on the lead decision of 2026-12-18 as built-in templates in the web client that fill the board rule form, saved through A01 as an ordinary Draft. No catalog endpoint: nothing but the client reads a built-in list; the `AutomationTemplate` table stays unused until templates are authored by someone.
- 2026-12-13 UC-AUT-K08: the editor offers daily and weekly schedules only, because the server refuses cron, interval and one-time schedules and a rule that can never fire is not saved.
- 2026-12-13 UC-AUT-K08: the next-run preview is computed in the browser with the server's rules for the next occurrence (a new schedule would otherwise need a preview endpoint and a round trip on every keystroke), and it is a preview: the scheduler decides when the rule really runs.
- 2026-12-13 UC-AUT-K08: a new schedule starts at 09:00 every day in the browser's time zone with the missed run catching up once (the server default); Hanoi and Singapore are named first in the zone list.
- 2026-12-13 UC-AUT-J05: rule changes are read on the workspace Audit log (the Governance list), not on a separate rule activity list, because that list already reads `audit.audit_logs` for the workspace under the Owner and Admin policy and needs no schema or RLS change.
- 2026-12-13 UC-AUT-L01: a run's state change reaches the log on the Board stream of the rule's Board, never the workspace stream, because the gateway already authorizes a Board subscription per Board and a frame holds no run data.
- 2026-12-13 UC-AUT-L01: the frame names itself by the four events the catalog lists (started, step-updated, completed, failed), with a cancelled or skipped run reported as completed, because the log refetches either way and the client needs no fifth type.
- 2026-12-13 UC-AUT-L01: no live badge is built, because no board draws one and the board's connection notice already says when live updates are lost.
- 2026-12-13 UC-AUT-L02: the Work Management adapter takes the run events and the island adapter stays unused, because the real run log is read under the Work Management Automation keys that share the island prefix.
- 2026-12-13 UC-INT-I04: only the Expired fact raises the notice and the Error status does not, because nothing outside the domain records Error and a repeat with another detail would break one notice per outage.
- 2026-12-13 UC-INT-I04: the audience is the built-in Owner and Admin members plus the person who connected it, not custom roles that hold ManageIntegrations, because the form notice takes the same shortcut and Governance has no list of holders.
- 2026-12-13 UC-INT-I04: the notice maps to the Assigned preference (the work-for-me type), because the owner has named no notification type of its own for integrations.
- 2026-12-13 UC-AUT-M03: not built and stays DEFINED, because the only runtime effect that holds today (existing rules keep running, enabling past the limit is refused) is already UC-AUT-M04, no premium trigger or action exists to pause, and the acceptance text "creating the 13th is rejected" contradicts M04 (a Draft saves, enabling is refused); the owner or lead must pick which rule stands, then build order: consume the Billing capability-changed fact, mark rules over the limit with a visible reason, show it on the workspace Automation page, test 12 rules at a limit of 10.
- 2026-12-13 UC-AUT-N01: not built and stays DEFINED, because the repository has no metrics collector, alert rule or dashboard to land an alert in; build order: (1) Meter instruments in the Automation consumers (queue depth, oldest execution age, failures by class, rules auto-disabled; no payload or secret as a label), (2) the owner picks the collector, alert rules and dashboards under `infra/`, (3) the backlog alert rule and its test.
- 2026-12-14 UC-AUT-N06: built with the banner and a Pause button on the workspace Automation page (no drawn board), because the lead asked for it on the build order recorded here; Pause asks first and Resume does not, because pausing stops every rule at once and resuming only lets them run again. The Design line stays N until a board draws it.
- 2026-12-14 UC-AUT-N06: the flag is a table of its own in the Automation schema, one row per workspace made at the first pause, with the same policies as `automation.scheduled_jobs`, because a column on the workspace would make Automation read Workspaces data and change the workspace settings contract.
- 2026-12-14 UC-AUT-N06: the switch asks ManageAutomation (Owner and Admin in the baseline), the permission the rule list on the same page asks, not ManageWorkspaceSettings, because a custom role that manages automation must be able to use its kill switch.
- 2026-12-14 UC-AUT-N06: a fact that arrives while paused is kept as a Skipped run with the reason `automation.workspace-paused`, once per fact, the same way a suspended account is kept, because an admin who resumes can see what did not run; a paused board schedule keeps one record per occurrence instead of one per item.
- 2026-12-14 UC-AUT-N06: the switch version is 0 until the first pause and the caller quotes it, so the first pause and a stale screen are both told apart without a row for every workspace; pausing a paused workspace with the current version is a no-op with no audit row.
- 2026-12-14 UC-AUT-N06: a manual rerun of a failed step is not stopped by the switch, because it continues a run that already started; queued runs that already started are not cancelled either.
- 2026-12-13 UC-INT-A02: not built and stays DEFINED, because `Final-Integrations` draws the catalog with a plan-gated Enterprise card (Power BI) and its upgrade sheet but no "coming soon" card for OneDrive, SharePoint, Teams or Power BI, and the card is gated by a Billing capability that does not exist; build order: draw the coming-soon card, add a `comingSoon` flag to the catalog entry, show a card with no Connect button, and refuse a start of authorization for it (a Billing code only when M01 lands).
- 2026-12-13 UC-AUT-N06: not built and stays DEFINED, because no board draws the pause switch or the "paused" banner and the switch needs a stored workspace flag the evaluator reads; build order: draw the banner and switch on the workspace Automation page, then a workspace flag with an expected version under ManageWorkspaceSettings, the evaluator reads it before it starts an execution (running ones finish), audit row, banner, tests for pause twice and a stale version.
- 2026-12-14 UC-INT-A02: built as three cards (OneDrive and SharePoint together, Teams, Power BI), as `Final-Integrations` draws OneDrive and SharePoint as one provider, each with a "Coming soon" label in place of the button, because the lead asked for it and the card follows the drawn catalog row; the Design line is P, not Y, because the drawn Power BI card is the Enterprise-gated one.
- 2026-12-14 UC-INT-A02: the planned providers are not catalog entries with an adapter: they are a separate list the catalog read appends with `comingSoon` true, because putting them in the connectable catalog would let the authorize and callback routes reach a provider that has no code.
- 2026-12-14 UC-INT-A02: starting an authorization for one is refused with its own code `integrations.provider.coming-soon`, not as an unknown provider, because the page can then say it is not available yet instead of that it does not exist.
- 2026-12-14 UC-INT-A02: the plan-gated card is not built and the row is still DONE for the coming-soon scope, because a plan gate reads a Billing capability fact for a provider that can be connected and none of these can; the gate follows with the first adapter (BIL-002). The lead can reopen the row if the gate is wanted now.
- 2026-12-13 UC-INT-A03: unchanged and stays DEFINED, because the 2026-10-30 lead decision ships first-party connectors only until a security review process exists; nothing is built before that review exists.
- 2026-12-18 UC-INT-A03: closed as the in-app catalog of the built-in providers (the Integrations page of A01 and A02), with a test that an unlisted provider cannot be installed; no marketplace, no plugin execution and no allow-list, because the owner delegated the call and the 2026-10-30 decision keeps third-party code out until a security review exists.
- 2026-12-13 UC-INT-C05: not built and stays DEFINED, because no provider feature needs a scope beyond the ones granted at connect, so nothing can ask for more, and no board draws the consent prompt; build order: a feature declares the scopes it needs, the check at use finds a missing one, `StartIntegrationAuthorization` takes the extra scope (incremental consent), the consent prompt and the "can't do" list are drawn on the permission card, and the `IntegrationScopeAddedDomainEvent` consumer records the grant; every step runs against the fake provider.
- 2026-12-14 UC-INT-D01: built with the inline change in the existing detail (no new drawn board), because the lead asked for it on the build order recorded here and the row grows in place instead of adding a dialog; the Design line stays N until a board draws the control.
- 2026-12-14 UC-INT-D01: a PUT to `/webhook-address` carrying the new `url` and the expected version, answering the connection with no secret in it, because the address is the one thing replaced and the signing secret has its own endpoint.
- 2026-12-14 UC-INT-D01: an address another live webhook of the workspace already has is refused as already connected, because connecting refuses the same case and two connections on one address would deliver twice.
- 2026-12-14 UC-INT-D01: the audit row names the connection and not the address, because an address can carry a token in its query string.
- 2026-12-14 UC-INT-D01: a rate-limit wait ends with the old address, because it belonged to the old receiver; the delivery log, the last error and the signing secret stay.
- 2026-12-13 UC-INT-F07: not built and stays DEFINED, because Slack and the outgoing webhook offer no lookup of a send and no idempotency key, so an unknown outcome could only fail for a person to decide, and no board draws the "provider outcome unknown" notice; build order: an operation identity and an Unknown state on the delivery log, reconcile only for a provider that can look an operation up (n8n today), the other providers end as unknown, and the notice on the run and the delivery row.
- 2026-12-13 UC-INT-I03: not built and stays DEFINED, because the backend ends a step on an expired connection as Skipped (decided with UC-INT-F03) and a held queue is a new runtime; build order: a held-operation table keyed by the step, a resume of held work when the connection is authorized again, the "n operations waiting" list on the card as drawn in `Final-Integrations`, and a held step is never run with a revoked secret.
- 2026-12-13 UC-INT-K04: not built and stays DEFINED, because the Integrations backend publishes no realtime event; build order: a workspace-scoped realtime topic fed by the connection status and sync facts, the page invalidates its connection queries on it and refetches after a gap (the Inbox realtime invalidation is the pattern), and a stale event never overwrites another workspace.
- 2026-12-29 UC-INT-M01: built. The plan numbers are the lead's decision for the connection limit: Free 3, Pro 25, Enterprise unlimited, one live count across every provider; no provider is premium, a downgrade keeps every existing connection and only blocks new ones, and the fixed webhook cap of 10 stays beside the plan limit.
- 2026-12-13 UC-INT-H08: the sanitizer lives in the Domain rules (`ProviderText`), not in one provider adapter, because every provider and every later inbound write must use the same plain-text rule.
- 2026-12-13 UC-INT-H08: a value with no readable text left is dropped with the reason `Dropped` and the event still maps, because a provider title must never fail an event.
- 2026-12-13 UC-INT-H08: the use case is DONE for the text Notrelix keeps today (the account name, the title fingerprint); the inbound item write of UC-INT-H05 must call `ProviderText.Plain` when it exists, because no provider text is stored as an item title yet.
- 2026-12-13 UC-AUT-K06: the phone screens live in the Work Management mobile package next to the host and services they read, and the placeholder in the Automation mobile package is removed, because a separate package would need the whole host for one screen.
- 2026-12-13 UC-AUT-K06: the phone shows a run's failure in words from its stable class and never the text the provider returned, because a stored error can name a target or a token-bearing URL and the phone has no reason to show it.
- 2026-12-13 UC-AUT-K06: turning a rule off asks first (the drawn sheet) and turning it on does not, and a rule the platform stopped keeps its switch off with the reason, because the cause has to be fixed on the web before it can run.
- 2026-12-13 UC-INT-H03: a calendar change is attributed to the person who connected the calendar (the fact carries that person) and the item takes the provider title and date only on a Pull binding, because item changes need a person for the audit and the item events, and that person chose to let the provider write.
- 2026-12-13 UC-INT-H06 and UC-INT-H07: the item banner and the linked chip stay unbuilt and the rows stay IMPLEMENTING, because no drawn board shows either on the item and a screen must match a drawn board; H07 also needs the provider create and update calls and a push flow. (Lifted 2026-12-14: both rows are built, see the 2026-12-14 entries.)
- 2026-12-14 | UC-INT-H06 | The 2026-12-13 rule that kept the item notice unbuilt until a board draws it is lifted for the notice: it is built with the popup's existing warning banner (a shipped pattern) and the Design line stays P. | The lead asked for the row to be finished, the UC-AUT-N06 and UC-INT-D01 builds set the precedent of building on a shipped pattern with no new board, and the notice needs no new layout.
- 2026-12-14 | UC-INT-H06 | The item notice is read from a workspace route `GET /workspaces/{workspaceId}/calendar/items/{itemId}/links` that asks `ManageIntegrations`, the permission of the Calendar page, and the item popup reads it without raising an error when it is refused. | The lead decision says Owner and Admin see conflicts, and a route that asked only for item read would show provider text to every board reader; a refusal is not an audit event (not a governed action), so the read costs nothing for a member.
- 2026-12-14 | UC-INT-H06 | The notice is drawn with the popup's existing warning banner and carries no button, because Notrelix keeps its value and there is nothing for the person to choose; the Design line stays P because no board draws it. | A resolve button would invite a last-write-wins choice the lead decision rules out.
- 2026-12-14 | UC-INT-H06 | The route answers a list (one entry per binding that holds the item), empty when none does, never a 404. | An item can be linked on more than one calendar, and a 404 on every ordinary item would be noise in the browser.
- 2026-12-14 | UC-INT-H07 | The provider write is a person's action on the item popup (a button), not a background push on every title or date change. | The lead decision says the provider copy is overwritten on the next push and does not ask for a live mirror; a mirror would need a consumer of every item change and a retry policy, and the button gives the person the control the conflict notice needs.
- 2026-12-28 | UC-INT-H07 | The day written is the day of the due moment on the workspace's clock, as a whole-day event; a provider day taken into an item keeps the item's time when it is already due that day and otherwise ends at 17:00 on that clock. An item with no due date is refused with a rule code. | A UTC day is a day early for a morning due east of Greenwich; the same clock in both directions keeps the day.
- 2026-12-14 | UC-INT-H07 | The push asks `ManageIntegrations` like the Calendar page and also requires that the person can see the item's board (the visibility read Governance publishes), otherwise it answers not found. | A manager of integrations is not necessarily a member of a private board, and a title must not reach a calendar through a board the person cannot read.
- 2026-12-14 | UC-INT-H07 | Work Management publishes the item's title, due moment, board and archived flag through a read of its own (`IWorkItemCalendarFacts`); Integrations does not read Work tables. | The boundary tests keep each context to its own database context.
- 2026-12-14 | UC-INT-H07 | The item link read lists a Push or Both binding that does not hold the item (`linked` false) as well as the bindings that hold it, and the chip and the button are for people who manage integrations. | The button needs to know which calendars could take the card, and the read already asks that permission; a viewer has no calendar action to take.
- 2026-12-14 | UC-INT-H07 | An item the provider removed is made again as a new event when the person adds it again, and the link points at the new event. | The item outlives the calendar event (INT-018), and a person who wants it back on the calendar must be able to do so without a new link row.
- 2026-12-14 | UC-INT-H07 | Two presses at the same moment can make two provider events before the unique link refuses the second save; the Idempotency-Key covers a repeat of one press. | A distributed lock for a rare double press costs more than the stray event, which the person can delete at the provider.
- 2026-12-25 UC-AUT-M03: built as UC-AUT-M04 already works, with a proof across a real plan change and a notice. A plan change touches no rule, so no consumer of a Billing fact is needed. This replaces the 2026-12-13 decision; the acceptance text now follows owner decision 44: a Draft can be saved, turning it on is refused.
- 2026-12-25 UC-AUT-N01: the alert is a health check with a limit and not an alert rule file, because the repository has no collector that would read one. This replaces build steps 2 and 3 of the 2026-12-13 entry.
- 2026-12-25 UC-AUT-N01: the limits (5 minutes, 1 hour) are those of the Analytics projections and look at the age of the oldest run, not at how many wait, because a queue that grows faster than it is worked off gets older and a short burst does not.
- 2026-12-25 UC-AUT-N01: failures by class and stopped rules are counted from the stored runs and rules and not from process counters, because a counter starts at zero with each deploy and no exporter keeps it.
- 2026-12-25 UC-INT-K04: the change goes to the own stream of each Owner and Admin and not to the Workspace stream, because every member and guest receives the Workspace stream and only an Owner or Admin may read the connections. This replaces the workspace-scoped topic of the 2026-12-13 decision.
- 2026-12-25 UC-INT-K04: a delivery raises the fact only when it changes what the page shows (first success, new failure, recovery, start or end of a wait), because a busy webhook would otherwise make every open page read again at each delivery.
- 2026-12-25 UC-INT-F07: an interrupted n8n or Slack run is settled by a worker pass after `N8n:ProviderEffectClaimStaleAfterSeconds`, and nothing is sent again. Reason: a redelivery that comes while the claim is fresh is dropped, so a run could stay Running until somebody noticed. This replaces the 2026-12-13 decision that kept the use case unbuilt; its finding stands that neither offers a lookup.
- 2026-12-25 UC-INT-F07: a Slack send that Slack answered with a rate limit ends as failed and not as unknown, because Slack did not post it.
- 2026-12-25 UC-INT-C05: Google is asked for `calendar.calendarlist.readonly`, the narrowest scope that lists a person's calendars. A connection made before asks for it on its page; its calendar link and sync keep working. This replaces the 2026-12-13 decision, which found no feature that needs more.
- 2026-12-25 UC-INT-C05: asking again always asks for every permission of the provider, because the provider then issues one token for all of them and no feature has to know what the others hold.
