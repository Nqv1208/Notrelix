---
document_id: WRK-UC-ANALYTICS
document_type: workstream-use-case-catalog
status: active
owner: analytics-reporting-team
applies_to:
  - analytics
  - use-case-catalog
  - capability-acceptance
evidence:
  - docs/workstreams/use-cases/README.md
  - docs/product/analytics.md
  - docs/workstreams/teams/analytics-reporting.md
  - docs/workstreams/executions/analytics-reporting/analytics-reporting.spec.md
  - docs/workstreams/executions/analytics-reporting/analytics-reporting.tests.md
  - docs/workstreams/executions/analytics-reporting/analytics-reporting.certification.md
  - backend/src/Notrelix.API/Endpoints/Analytics/
  - backend/src/Notrelix.Application/Features/Analytics/
  - backend/src/Notrelix.Domain/Analytics/
  - frontend/packages/features/workspace/src/web/reports/
review_on:
  - metric-definition-change
  - dashboard-or-widget-change
  - projection-or-freshness-change
  - export-or-schedule-change
  - capability-state-change
---

# Use cases: Analytics and Reporting

Product meaning: [analytics](../../product/analytics.md). Team: [analytics-reporting](../teams/analytics-reporting.md). Execution pack: spec (removed; see git history), tests (removed; see git history), certification (removed; see git history). Context code: ANA. Requirement ids cited below are `ARREQ001` to `ARREQ128` of the spec and its gap ids `AR-GAP-01` to `AR-GAP-18`. Rule ids are the `ANA` rules of the product doc, written as `ANA` plus a number in the Rules line of each use case.

# 1. Assessment

## 1.1 Capability map

Letters follow the capability list of the team spec (section 5), in order: ANA-001 is A, ANA-002 is B, and so on to ANA-024 which is X.

| Letter | Capability | Use cases | DEFINED | IMPLEMENTING | INTEGRATING | HARDENING | DONE | BLOCKED |
|---|---|---|---|---|---|---|---|---|
| A | Source-event/reporting-contract inventory | 2 | 1 | 1 | 0 | 0 | 0 | 0 |
| B | Metric definition registry | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
| C | Analytical projection foundation | 2 | 0 | 1 | 0 | 0 | 1 | 0 |
| D | Projection identity/idempotency | 1 | 0 | 1 | 0 | 0 | 0 | 0 |
| E | Projection ordering/late-event policy | 1 | 0 | 1 | 0 | 0 | 0 | 0 |
| F | Projection rebuild/backfill | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
| G | Account/workspace metrics | 2 | 1 | 0 | 0 | 0 | 1 | 0 |
| H | WorkManagement analytics | 5 | 0 | 0 | 0 | 0 | 5 | 0 |
| I | Documents/Collaboration analytics | 2 | 2 | 0 | 0 | 0 | 0 | 0 |
| J | Automation/Integrations analytics | 2 | 2 | 0 | 0 | 0 | 0 | 0 |
| K | Billing/usage analytics | 1 | 1 | 0 | 0 | 0 | 0 | 0 |
| L | Cross-context report composition | 1 | 1 | 0 | 0 | 0 | 0 | 0 |
| M | Report/query API (dashboard lifecycle) | 10 | 0 | 0 | 0 | 0 | 10 | 0 |
| N | Dashboard/report frontend | 4 | 0 | 0 | 0 | 0 | 4 | 0 |
| O | Filters/date/timezone semantics | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
| P | Freshness/staleness contract | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| Q | Export | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| R | Authorization/visibility | 4 | 0 | 0 | 0 | 0 | 4 | 0 |
| S | Retention/data lifecycle | 4 | 2 | 0 | 0 | 0 | 2 | 0 |
| T | Performance/storage strategy | 1 | 0 | 1 | 0 | 0 | 0 | 0 |
| U | Observability | 1 | 1 | 0 | 0 | 0 | 0 | 0 |
| V | Data quality/reconciliation | 1 | 1 | 0 | 0 | 0 | 0 | 0 |
| W | Migration/versioning | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| X | Hardening | 2 | 2 | 0 | 0 | 0 | 0 | 0 |
|  | Total | 61 | 14 | 5 | 0 | 0 | 42 | 0 |

The work report use cases (H01 to H04, N01, N04, O01, P01, R01, R03) and the placement read (C02) are DONE as of 2026-12-06; the index is the source of the counts (`make uc-counts`). The dashboard API use cases (M01 to M09) are backend-built and tested with the widget contract decided (Part 4); the real-backend dashboard screens are the next pull request. IMPLEMENTING is used for code that cannot run end to end: the Dashboard, Widget and Snapshot aggregates (Domain and EF only), the placement projection (consumers and rebuild, no HTTP), and the report builder UI that runs only on the mock backend (`backendCapabilities.reports` is `mockApi`).

## 1.2 What exists today

- Two read-only endpoints serve a work report: `GET /api/v1/boards/{boardId}/report` and `GET /api/v1/workspaces/{workspaceId}/work-report`. Work Management aggregates the figures (`IWorkReportFacts`); Analytics filters by Governance visibility and maps names. There is no Metric registry, no stored Dashboard API, no export, no snapshot API.
- Domain has `Dashboard`, `DashboardSource`, `DashboardWidget`, `ReportingSnapshot` and rules `AnalyticsRuleCodes`, with Domain tests and EF persistence and RLS. No Application handler or endpoint uses them (`AR-GAP-02`).
- Two projections: `WorkspaceWorkItemPlacementProjection`, made equal to the boards by seven consumers, rebuilt by F01, compared with the boards every day (V01) and read by `GET .../work-placements` and `GET .../metrics/work-item-count`; and the daily usage rollup of G02, fed by six consumers. The operator console shows the lag and the drift of both (U01).
- Frontend: `/workspaces/$workspaceId/reports` shows the dashboard list and one dashboard on both backends (`dashboards-api.ts` over `Analytics.Dashboards.*`; the mock backend serves the same routes from `frontend/packages/dev/mock-backend/src/contexts/analytics/dashboards.handlers.ts`); the read-only work report, with a person filter, is at `?view=work`. The mock report builder (eight kinds, layouts, export, drill-down) is retired. Dashboards offer starting layouts, reload and drill-down from a workload row; there is no filter bar (a widget's saved scope is its filter) and export is Q01.

## 1.3 The ten most important gaps

1. No dashboard or widget API exists, although the Domain and the mock UI exist; users cannot save a dashboard (`AR-GAP-02`, `AR-GAP-09`). Use cases M01 to M10.
2. No Metric registry or stable Metric identity: the two reports compute figures inside Work Management with no Metric id or version (`AR-GAP-01`). B01, B02, H05.
3. No export of any kind on the real backend; the mock export is the only behaviour (`AR-GAP-11`). Q01 to Q03.
4. Freshness is only a `generatedAt` stamp; there is no source cutoff, lag or degraded state, so an async figure cannot say how old it is (`AR-GAP-13`). P01, P02.
5. Dashboard ownership and visibility are incomplete: `Dashboard` has no owner user id and its `Public` visibility has no share contract (`AR-GAP-03`). M09.
6. Two widget vocabularies coexist: `DashboardWidgetType` and `Widgets.WidgetType`, and widget config is only checked for JSON kind (`AR-GAP-04`, `AR-GAP-05`). M06, W02, W03.
7. `ReportingSnapshot` is an architecture legacy gap with no lineage (Metric version, source cutoff) and no retention lifecycle (`AR-GAP-06`, `AR-GAP-15`). S01 to S04.
8. Only Work Management feeds an analytical projection; Documents, Collaboration, Automation, Integrations and Billing have none (`AR-GAP-08`). I01 to K01, L01.
9. Closed 2026-12-24: projection lag, failures and drift are on the operator console (`AR-GAP-16`). U01, V01.
10. The workspace report is authorized with `ViewWorkspace` (and `ManageSpaces` for a space), not with a report permission from Governance; there is no read-only "report viewer" decision (ARREQ049). R01, H03.

## 1.4 Defects in shipped code

- Missing report permission: `backend/src/Notrelix.Application/Features/Analytics/Reports/Queries/GetWorkspaceReport/GetWorkspaceReport.cs` uses `PermissionAction.ViewWorkspace`; `PermissionAction` has no report action. A guest with workspace view reads aggregate counts of the boards visible to them only because the handler filters by visibility. Acceptable today, fragile when more sources join.
- Mock-only frontend paths: `report-list-surface.tsx`, `report-dashboard-surface.tsx`, `report-widgets.tsx`, `report-dialogs.tsx`, `report-drill-sheet.tsx` and `reports-api.ts` call operations (`reports.list`, `reports.create`, `reports.widgets.save`, `reports.export.start`, and so on) that have no producer; on the real backend the page falls back to the work report (`frontend/apps/web/src/routes/workspaces/$workspaceId/reports.tsx`).
- No expected version on competing writes: the Dashboard aggregate has a version but no handler passes it; a future update API must require it (ARREQ044).
- No idempotency: no mutation exists, so a future create, export start or refresh must carry an idempotency key (ARREQ097).
- Report period is clamped by validators (`WorkReportPeriod`, 1 to 26 weeks), which is correct; the response always buckets weeks in UTC, which the UI does not disclose.

## 1.5 Enterprise baseline

Searched 2026-10-30. The web search returned mostly third-party pages, so only two sources are cited and the rest is stated as product knowledge to confirm against each vendor help centre.

- monday.com dashboards: a no-code widget library (charts, numbers, Gantt), dashboards across boards, PDF snapshot and scheduled email of a dashboard. Source: [monday.com dashboards](https://monday.com/features/dashboards-mobile) and a third-party scheduling note at [eazyBI](https://docs.eazybi.com/eazybi/data-import/data-from-monday-com).
- Jira, Asana and Smartsheet (not verified by this search): saved dashboards with private and shared visibility, gadget or widget filters, CSV export of a report, scheduled report email, permission-filtered figures (a viewer sees only what they may open), and drill-through from a number to its items.

Table-stakes use cases the product docs do not list, added as "(enterprise baseline)", state DEFINED: duplicate a dashboard (M10), schedule a recurring report (Q03), choose a report period (H04, already built), export to CSV with the same authorization as the screen (Q01).

# 2. Index

| ID | Use case | Capability | Actors | BE | FE | Design | Real e2e | State | Gap |
|---|---|---|---|---|---|---|---|---|---|
| UC-ANA-A01 | Register an analytical source contract | A | Source context team, Analytics team | yes | n/a | n/a | no | DONE | ten admitted sources, kept equal to the code by a test |
| UC-ANA-A02 | Receive Work Management placement facts | A | Platform consumer | yes | n/a | n/a | yes | DONE | seven placement facts followed |
| UC-ANA-B01 | Publish a Metric definition version | B | Analytics team | yes | n/a | n/a | no | DONE | DONE (this PR): code registry validates the frozen shape; a definition without a zero rule is refused, a repeat is a no-op, a changed meaning needs a new version |
| UC-ANA-B02 | Browse the Metric catalog | B | Workspace member | yes | yes | Final-Reports | no | DONE | DONE (this PR): catalog endpoint, hidden when the source is unreadable, the widget picker offers the released Metrics with the server meaning |
| UC-ANA-C01 | Keep a projection current from source events | C | Platform consumer | yes | n/a | n/a | yes | DONE | placements and daily usage |
| UC-ANA-C02 | Read a projection locally | C | Workspace member | yes | n/a | n/a | no | DONE | DONE (this PR): no screen by lead decision; Integration class passed locally |
| UC-ANA-D01 | A duplicate or replayed fact has no second effect | D | Platform consumer | yes | n/a | n/a | no | DONE | both projections |
| UC-ANA-E01 | A late or out-of-order fact is ignored | E | Platform consumer | yes | n/a | n/a | no | DONE | both projections |
| UC-ANA-F01 | Rebuild a workspace placement projection | F | Operator | yes | n/a | n/a | no | DONE | DONE (this PR): route, audit record with who ran it, refusal for a member and a Guest proved on the application role |
| UC-ANA-F02 | Backfill a projection beside live traffic | F | Operator | yes | n/a | n/a | no | DONE | DONE (this PR): the revision rule is the cutover rule; the same route backfills one workspace at a time, resumable by re-running |
| UC-ANA-G01 | Workspace activity and membership metrics | G | Workspace admin | no | no | Final-Reports | no | DEFINED | no source handoff |
| UC-ANA-G02 | Feature and workspace usage rollups | G | Workspace admin | yes | n/a | n/a | no | DONE | Decision 2026-12-11 (register 13): Analytics owns daily product-usage rollups derived from outbox events (one new rollup table; the no-growth freeze is lifted for it); Billing owns billable meters. Built 2026-12-13: six named facts fill the two rollup tables on the background login; no screen. |
| UC-ANA-H01 | Read a board work report | H | Board reader | yes | yes | Final-Reports | yes | DONE | DONE (this PR): states, freshness line, layout and axe at three widths, restricted-member and cross-tenant proofs |
| UC-ANA-H02 | Read the workspace work report | H | Workspace member | yes | yes | Final-Reports | yes | DONE | DONE (this PR): zero-board report proved at handler, database and page |
| UC-ANA-H03 | Narrow the workspace report to a department space | H | Workspace owner, admin | yes | yes | Final-Reports | no | DONE | DONE (this PR): space narrowing, refusal drawn as the forbidden state |
| UC-ANA-H04 | Choose the report period in weeks | H | Workspace member | yes | yes | Final-Reports | no | DONE | DONE (this PR): fixed period choices, UTC week rule stated under the figures |
| UC-ANA-H05 | Count work items by placement (work-item-count v1) | H | Workspace member | yes | n/a | Final-Reports | no | DONE | DONE (this PR): `work-item-count:v1` is released in the catalog and read by route, readable Boards only, unavailable when the projection is empty; no screen by decision |
| UC-ANA-I01 | Documents activity report | I | Workspace member | yes | n/a | none | no | DONE | DONE (this PR): pages created and edited per week over the readable pages, read live through a published Documents fact; the screen waits for a drawn board |
| UC-ANA-I02 | Collaboration activity report | I | Workspace member | yes | n/a | none | no | DONE | DONE (this PR): comments and mentions per week on the readable pages and board items, counts only, read live through a published Collaboration fact; the screen waits for a drawn board |
| UC-ANA-J01 | Automation run outcome report | J | Workspace admin | yes | n/a | none | no | DONE | DONE (this PR): counts of finished runs by outcome and failure class over the last weeks, read live through a published Automation fact, Owner and Admin only; the screen waits for a drawn board |
| UC-ANA-J02 | Integration sync health report | J | Workspace admin | yes | n/a | none | no | DONE | DONE (this PR): finished and failed deliveries and the last success per connection, Owner and Admin only; a calendar connection has no count because no row is kept per run; the screen waits for a drawn board |
| UC-ANA-K01 | Seat and usage report from Billing facts | K | Workspace owner or billing manager | yes | n/a | none | no | DONE | Usage against plan limits from Billing facts, with members added per week; the screen waits for a drawn board. |
| UC-ANA-L01 | Compose a multi-source report with completeness | L | Workspace member | yes | n/a | none | no | DONE | Five source sections over the same weeks, each ready, not permitted or unavailable; the screen waits for a drawn board. |
| UC-ANA-M01 | List the dashboards and reports I may open | M | Workspace member | yes | yes | Final-Reports | no | DONE | DONE (this PR): real-backend screens, component tests, mock e2e and axe |
| UC-ANA-M02 | Open one report or dashboard | M | Workspace member | yes | yes | Final-Reports | no | DONE | DONE (this PR): real-backend screens, component tests, mock e2e and axe |
| UC-ANA-M03 | Create a dashboard | M | Workspace member | yes | yes | Final-Reports | no | DONE | DONE (this PR): real-backend screens, component tests, mock e2e and axe |
| UC-ANA-M04 | Rename a dashboard | M | Dashboard owner | yes | yes | Final-Reports | no | DONE | DONE (this PR): real-backend screens, component tests, mock e2e and axe |
| UC-ANA-M05 | Archive, restore or delete a dashboard | M | Dashboard owner | yes | yes | Final-Reports | no | DONE | DONE (this PR): real-backend screens, component tests, mock e2e and axe |
| UC-ANA-M06 | Add and configure a widget | M | Dashboard owner | yes | yes | Final-Reports | no | DONE | DONE (this PR): real-backend screens, component tests, mock e2e and axe |
| UC-ANA-M07 | Arrange widgets by move and resize | M | Dashboard owner | yes | yes | Final-Reports | no | DONE | DONE (this PR): real-backend screens, component tests, mock e2e and axe |
| UC-ANA-M08 | Remove a widget | M | Dashboard owner | yes | yes | Final-Reports | no | DONE | DONE (this PR): real-backend screens, component tests, mock e2e and axe |
| UC-ANA-M09 | Share a dashboard privately or with the workspace | M | Dashboard owner | yes | yes | Final-Reports | no | DONE | DONE (this PR): real-backend screens, component tests, mock e2e and axe |
| UC-ANA-M10 | Duplicate a dashboard (enterprise baseline) | M | Workspace member | yes | yes | Final-Reports | no | DONE | copies configuration only |
| UC-ANA-N01 | Work report page on the real backend | N | Workspace member | yes | yes | Final-Reports | yes | DONE | DONE (this PR): axe and three-width layout proof in mock e2e |
| UC-ANA-N02 | Report list and builder pages | N | Workspace member | yes | yes | Final-Reports | no | DONE | DONE (this PR): list, dialogs, starting layouts and reload run on the real backend; the mock builder's filter bar is retired by decision; export is Q01 |
| UC-ANA-N03 | Drill from a figure to the items behind it | N | Board reader | yes | yes | Final-Reports | no | DONE | DONE (this PR): list endpoint of a workload row, readable boards only, proved on the application role |
| UC-ANA-N04 | The page says reports are not available | N | Workspace member | n/a | yes | Final-States | partial | DONE | DONE (this PR): the real backend shows the dashboard list; fallback to the work report kept and tested |
| UC-ANA-O01 | Filter a report by board, person or space | O | Workspace member | yes | yes | Final-Reports | partial | DONE | DONE (this PR): person select on the work report page, people the caller may list |
| UC-ANA-O02 | Time zone and week boundaries | O | Workspace member | yes | yes | Final-Reports | no | DONE | weeks start Monday 00:00 UTC, stated beside the weekly chart |
| UC-ANA-P01 | Show when figures were generated | P | Workspace member | partial | partial | Final-Reports | partial | DONE | DONE (this PR): freshness line on the page; v1 freshness defined as live count |
| UC-ANA-P02 | Degraded or unavailable is never shown as zero | P | Workspace member | yes | yes | Final-States | no | DONE | DONE (this PR): a widget whose source cannot be read answers Unavailable with no figure and says so, apart from the denied case; a healthy empty source stays a ready zero |
| UC-ANA-P03 | Recompute a stale widget | P | Dashboard owner | yes | yes | Final-Reports | no | DONE | reload re-reads the dashboard |
| UC-ANA-Q01 | Export a report to a file | Q | Workspace member | yes | yes | Final-Reports | yes | DONE | DONE (this PR): CSV download of a dashboard, same access and figures as the screen |
| UC-ANA-Q02 | Generate a large export in the background | Q | Workspace member | yes | yes | Final-Reports | no | DONE | job on `ops.export_jobs`, file kept 24 hours |
| UC-ANA-Q03 | Schedule a recurring report (enterprise baseline) | Q | Dashboard owner | yes | n/a | none | no | DONE | DONE (this PR): the owner schedules a dashboard daily, weekly or monthly for up to 20 members; each gets a file of what they may read at send time and an Inbox notice; the screen waits for a drawn board |
| UC-ANA-R01 | See only figures from boards I may read | R | Workspace member, guest | yes | yes | Final-Reports | yes | DONE | DONE (this PR): restricted member and Guest proven on the application role |
| UC-ANA-R02 | Grouping by person respects confidentiality | R | Workspace member | yes | n/a | none | no | DONE | DONE (this PR): a person with items only on a board the viewer cannot read is absent from the assignee rows, proved red then green on a real database |
| UC-ANA-R03 | Derived data stays inside its tenant | R | System | partial | n/a | n/a | no | DONE | DONE (this PR): report and placement isolation ran green on the application role |
| UC-ANA-R04 | Cache keys carry tenant, metric version and audience | R | System | yes | n/a | n/a | no | DONE | DONE (this PR): the only key builder refuses a missing tenant, Metric, period or audience; no report cache exists yet and any later one must use it |
| UC-ANA-S01 | Capture a reporting snapshot | S | System | domain | no | n/a | no | DONE | lineage and producer built |
| UC-ANA-S02 | Read a historical snapshot by schema version | S | Dashboard owner | yes | n/a | none | no | DONE | capture, list and read routes; the screen waits for a drawn board |
| UC-ANA-S03 | Purge snapshots by retention and privacy | S | System, operator | yes | n/a | n/a | no | DONE | DONE (this PR): hosted sweep over the worker connection, 400 day default, operator disables or tunes it by configuration; no per-workspace legal hold exists to honour |
| UC-ANA-S04 | Handle deletion of a source | S | System | yes | n/a | n/a | no | DONE | live figures drop it, a snapshot keeps its figures and says so |
| UC-ANA-T01 | A report stays bounded on a large workspace | T | Workspace member | yes | yes | n/a | yes | DONE | 10 000 items and 200 boards inside the 3 s budget |
| UC-ANA-U01 | Operator sees projection lag and failures | U | Operator | yes | yes | n/a | yes | DONE | operator console, Projections |
| UC-ANA-V01 | Reconcile a projection with its source | V | Operator | yes | yes | n/a | yes | DONE | daily comparison and a route per workspace; repair is separate |
| UC-ANA-W01 | Publish a breaking Metric version | W | Analytics team | yes | yes | n/a | no | DONE | DONE (this PR): v2 sits beside v1 in the registry, a widget keeps its Metric version until moved, the widget shows its version and says when a newer one is not comparable |
| UC-ANA-W02 | Migrate widget config and snapshot payload versions | W | System | yes | n/a | n/a | no | DONE | DONE (this PR): widget config schema 2 beside schema 1, one reader gives both the current shape, an unknown schema fails clearly; snapshot payloads read by their schema |
| UC-ANA-W03 | Retire the duplicate widget vocabulary | W | Analytics team | domain | yes | n/a | no | DONE | DONE (this PR): enum merged, frontend kinds mapped to the four, mock builder retired |
| UC-ANA-X01 | A live number updates and recovers from a gap | X | Workspace member | n/a | yes | none | no | DONE | Version one: report figures are read again after a gap or a reconnect, and the page says while the connection is down; no live notice when a figure changes. |
| UC-ANA-X02 | Cross-tenant administrative analytics | X | Platform operator | yes | no | none | no | DONE | Weekly totals per metric for the operator, API only; fewer than 5 tenants: no row; every read audited. |

Endpoints with no use case: none. The two report routes appear in H01 to H04, N01, O01 and R01. The `/health` routes belong to [platform-foundation](platform-foundation.md).

# 3. Use cases

Shared evidence. Report routes: `GET /api/v1/boards/{boardId}/report` (`GetBoardReportEndpoint.cs`, `ViewBoard`, board not visible is NotFound), `GET /api/v1/workspaces/{workspaceId}/work-report` (`GetWorkspaceReportEndpoint.cs`, `ViewWorkspace`, `ManageSpaces` with `spaceId`). Backend tests: `backend/tests/Notrelix.Application.Tests/Features/Analytics/WorkReportQueryTests.cs`, `backend/tests/Notrelix.Integration.Tests/Analytics/WorkReportFactsIntegrationTests.cs`, `WorkspacePlacementProjectionIntegrationTests.cs`, `ReportingSnapshotPersistenceTests.cs`, Domain tests under `backend/tests/Notrelix.Domain.Tests/Analytics/`. Frontend: `frontend/apps/web/src/routes/workspaces/$workspaceId/reports.tsx`, `frontend/packages/features/workspace/src/web/reports/`. Real e2e: `frontend/e2e/real/work-report.real.e2e.spec.ts`. Mock e2e: `frontend/e2e/mock/dashboards.mock.e2e.spec.ts`. Artboards: `Final-Reports`, `Final-States` of the design canvas.

## Capability A: Source-event/reporting-contract inventory

### UC-ANA-A01 Register an analytical source contract
- Capability: A, ANA-001 Source-event/reporting-contract inventory
- Actors and permission: source context team and Analytics team (a design-time decision, no runtime actor).
- Preconditions: the source context has a public producer contract (query or integration event).
- Input: source id, owner context, stable identity, scope, correction and deletion semantics, security class.
- Output: a recorded source entry that a Metric may name; no runtime effect.
- Main flow: 1. Source team publishes its public contract. 2. Analytics records the handoff. 3. The source is admitted for named Metrics only.
- No-op / rejection / concurrency / retry: a source without owner, scope or deletion semantics is not admitted (ARREQ009, ARREQ013). Private tables are never a source (ARREQ011).
- UI states: none.
- Rules: product ANA005; ARREQ009 to ARREQ016.
- Acceptance: Given a source with no deletion semantics, When it is proposed, Then it is refused as not admitted. Given an admitted source, When a Metric names it, Then the registry accepts the reference.
- Evidence: BE `Domain/Analytics/Sources/AnalyticalSource.cs`, `AnalyticalSourceRegistry.cs`, `AnalyticalSourceCatalog.cs`, and `MetricRegistry`, which refuses a Metric whose source is not admitted · FE n/a · Design n/a · Tests `AnalyticalSourceRegistryTests` (each missing answer is refused, deletion and correction included; an id is admitted once; a Metric may name an admitted source and no other), `AnalyticalSourceAdmissionArchitectureTests` (every facts contract and event Analytics uses belongs to an admitted source, every entry is used, and the owner named is the context of the contract) · Real e2e none
- State: DONE (2026-12-24). Ten sources are admitted: five read live and five fed by events. A source is one owner, its public contracts, identity, scope, correction, deletion and security class; it has no runtime effect. Private tables stay out by `CrossContextPersistenceBoundaryTests`. No real end-to-end run: it is a design-time record, as B01.

### UC-ANA-A02 Receive Work Management placement facts
- Capability: A, ANA-001
- Actors and permission: the Platform consumer host acting as the system, with the workspace tenant context restored from the event.
- Preconditions: Work Management published one of the seven facts that change a placement: item created, moved, moved to another board, archived, unarchived, deleted, restored.
- Input: the integration event envelope.
- Output: a placement row per item in `reporting.workspace_work_item_placements`.
- Main flow: 1. The consumer claims the message. 2. It restores tenant context. 3. `WorkspaceWorkItemPlacementService` takes the item's lock, reads the item's current placement through `IWorkItemProjectionSource` and makes the row equal to it: added, corrected or removed. A move to another board does the same for the sub-items, which raise no fact of their own. 4. It completes the claim in the same transaction.
- No-op / rejection / concurrency / retry: an item the producer no longer has leaves no row, whatever the fact says; a failed consumer retries and the claim and the row roll back together; two facts about one item wait for each other, facts about different items do not.
- UI states: none.
- Rules: ARREQ033 to ARREQ040; platform-and-messaging contract for consumers.
- Acceptance: Given a created item, When its event is consumed, Then one placement row exists. Given a consumer failure, When it is retried, Then no duplicate row exists. Given a deleted, restored, unarchived or moved item, When its fact is consumed, Then the row says what the board says.
- Evidence: BE `backend/src/Notrelix.Infrastructure/Messaging/Consumers/Analytics/WorkItemPlacementConsumers.cs`, `WorkspaceWorkItemPlacementService.cs`, `PostgresPlacementProjectionLock.cs` · FE n/a · Design n/a · Tests `AnalyticsPlacementLiveFactsAppRoleTests` (HTTP on the application role, outbox, worker: archive, unarchive, delete, restore, move to another board with sub-items, group deletion; red on the previous code), `WorkItemPlacementFactsIntegrationTests`, `BoardItemMovedPlacementFailureRecoveryRuntimeTests`, `AnalyticsProjectionSourceOwnershipArchitectureTests.PlacementConsumers_DependOnlyOnThePlacementService` · Real e2e `analytics-projections.real.e2e.spec.ts` (1 passed on 2026-12-24: the owner compares and rebuilds, a new and a deleted item reach the projection, the operator sees the facts applied, an outsider and a workspace session are refused)
- State: DONE (2026-12-24). The rows are read by `GET .../work-placements` (C02) and `GET .../metrics/work-item-count` (H05). The usage facts of G02 are the second set of facts Analytics receives; D01 and E01 cover them.

## Capability B: Metric definition registry

### UC-ANA-B01 Publish a Metric definition version
- Capability: B, ANA-002 Metric definition registry
- Actors and permission: Analytics team (code change reviewed; no user actor).
- Preconditions: the Metric has a semantic owner and an admitted source.
- Input: metric id, version, meaning, source, scope, aggregation, filters, time basis, time zone, freshness, zero rule, authorization rule (frozen shape in spec section 6.1).
- Output: a Metric entry `<id>:v<n>` in the registry.
- Main flow: 1. Author adds the definition. 2. Registry validates required fields. 3. Definition becomes selectable by reports.
- No-op / rejection / concurrency / retry: an unchanged definition is a no-op; a changed meaning needs a new version (W01); two owners for one Metric id are refused.
- UI states: none.
- Rules: product ANA003, ANA004; ARREQ017 to ARREQ024.
- Acceptance: Given a definition without a zero rule, When registered, Then it is rejected. Given id `work-item-count` at v1, When registered twice, Then the second is a no-op.
- Evidence: BE `Domain/Analytics/Metrics/MetricDefinition.cs`, `MetricRegistry.cs`, `MetricCatalog.cs` (four released Metrics, one per widget kind, all v1) · FE n/a · Design n/a · Tests `MetricRegistryTests.cs` (missing zero rule refused, twice is a no-op, changed meaning refused, two owners refused, new version beside the old, every widget kind has a Metric) · Real e2e none
- State: DONE (2026-12-12). The registry is code (reviewed like any change, spec 6.1 shape). `AR-GAP-01` is closed.

### UC-ANA-B02 Browse the Metric catalog
- Capability: B, ANA-002
- Actors and permission: any workspace member with report access (ViewWorkspace until a report permission exists, see R01).
- Preconditions: at least one Metric is released.
- Input: none, optional search text.
- Output: the list of released Metrics with name, meaning, unit and freshness mode.
- Main flow: 1. User opens the widget picker. 2. Client reads the catalog. 3. User picks a Metric.
- No-op / rejection / concurrency / retry: a Metric whose source the caller cannot read is hidden, not shown empty.
- UI states: loading, empty, success, permission denied, offline.
- Rules: ANA003, ANA027; ARREQ019.
- Acceptance: Given two released Metrics, When a member lists the catalog, Then both appear with their definitions. Given a Metric over a board the caller cannot read, When listed, Then it is absent.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/metrics` (`ListMetrics.cs`, `ViewWorkspace`, Metrics whose source the caller cannot read are left out) · FE `ReportAddDashboardWidgetDialog` in `report-dialogs.tsx` reads the catalog through `dashboards-api.ts` `widgetOptions` (loading, error with retry, empty, success; forbidden is the existing options error) · Design Final-Reports · Tests `ListMetricsQueryTests.cs` (hidden Metric proved red then green by removing the readable-source filter), `AnalyticsReportNonMemberDisclosureTests` (outsider answered like a made-up workspace, owner reads the list), `dashboards.catalog.component.test.tsx`, mock `metrics.unit.test.ts` · Real e2e none
- State: DONE (2026-12-12). The picker offers only kinds whose Metric is released and shows the server's meaning and freshness mode.

## Capability C: Analytical projection foundation

### UC-ANA-C01 Keep a projection current from source events
- Capability: C, ANA-003 Analytical projection foundation
- Actors and permission: Platform consumer (system).
- Preconditions: the projection names its authoritative source and derived key.
- Input: source facts with identity, scope and revision.
- Output: derived rows scoped to one workspace.
- Main flow: 1. Consumer receives a fact. 2. A projection that mirrors current state (placements) makes the row equal to its source; a projection that counts (daily usage) adds one to the day the fact happened. 3. Rows are written on the worker login inside the dedup transaction.
- No-op / rejection / concurrency / retry: a fact that finds the row already right changes nothing; a repeated fact is dropped by its event identity; a failed write retries the message.
- UI states: none.
- Rules: ANA018; ARREQ025 to ARREQ032.
- Acceptance: Given facts for two workspaces, When consumed, Then each workspace sees only its own rows (`WorkspaceScopes_StayIsolated`, `ARepeatedLateOrOutOfOrderFact_LeavesTheRightNumberOnTheRightDay`).
- Evidence: BE placements: `WorkspaceWorkItemPlacementProjection.cs`, `WorkspaceWorkItemPlacementService.cs`; daily usage: `UsageRollupConsumers.cs`, `UsageRollupWriter.cs`; both are declared in `AnalyticsProjections.cs`, and an architecture test fails when an Analytics consumer belongs to neither · FE n/a · Design n/a · Tests `WorkspacePlacementProjectionIntegrationTests`, `AnalyticsPlacementLiveFactsAppRoleTests`, `AnalyticsUsageLiveFactsAppRoleTests`, `AnalyticsUsageRollupRealRoleTests` · Real e2e `analytics-projections.real.e2e.spec.ts` (as in A02)
- State: DONE (2026-12-24). Two projections exist, placements and daily usage, and both follow their facts on the production message graph. A generic projection layer is not built: each has its own rule, and two do not need one (see Lane decisions).

### UC-ANA-C02 Read a projection locally
- Capability: C, ANA-003
- Actors and permission: workspace member (`ViewWorkspace`, `IRequirePermission`), rows limited to the Boards the caller may read (Governance visibility, active and archived), as the reports are.
- Preconditions: the workspace projection is initialized.
- Input: workspace id, `cursor`, `limit` (default 50, 1 to 200).
- Output: `CursorPage<WorkItemPlacementDto>` in item id order with `nextCursor`.
- Main flow: 1. The caller lists placements. 2. The query reads only the local table, filtered to the visible Boards. 3. A page and its `nextCursor` return.
- No-op / rejection / concurrency / retry: read only; no producer call.
- UI states: none.
- Rules: ARREQ033; product ANA021.
- Acceptance: Given rows in two workspaces, When one is read, Then only its rows return.
- Evidence: BE `backend/src/Notrelix.Application/Features/Analytics/Placements/Queries/GetWorkspacePlacements/GetWorkspacePlacements.cs`, `backend/src/Notrelix.API/Endpoints/Analytics/Placements/Queries/ListWorkspacePlacementsEndpoint.cs` (`GET /api/v1/workspaces/{workspaceId}/work-placements`), OpenAPI `backend/contracts/openapi/notrelix.v1.json` and `frontend/packages/foundation/contracts/src/generated/rest/schema.ts` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Application.Tests/Features/Analytics/WorkspacePlacementsPageTests.cs`, `backend/tests/Notrelix.Integration.Tests/Analytics/WorkspacePlacementProjectionIntegrationTests.cs` (`GetWorkspacePlacements_ReadsBoundedCursorPages_AndOnlyBoardsTheCallerMayRead`, `GetWorkspacePlacements_ProductionHandler_ReadsLocalScopedProjection`), `backend/tests/Notrelix.Architecture.Tests/InfrastructureLayer/AnalyticsProjectionSourceOwnershipArchitectureTests.cs` · Real e2e none
- State: DONE (2026-12-06). Built: a bounded cursor page (default 50, max 200) behind `GET /api/v1/workspaces/{workspaceId}/work-placements` with `ViewWorkspace`, limited to Boards the caller may read so a hidden Board's placements are not disclosed. No screen by lead decision (Part 4). The Integration class `WorkspacePlacementProjectionIntegrationTests` ran locally against Postgres on 2026-12-06 and passed, including `GetWorkspacePlacements_ReadsBoundedCursorPages_AndOnlyBoardsTheCallerMayRead` and `GetWorkspacePlacements_ProductionHandler_ReadsLocalScopedProjection`.

## Capability D: Projection identity/idempotency

### UC-ANA-D01 A duplicate or replayed fact has no second effect
- Capability: D, ANA-004 Projection identity/idempotency
- Actors and permission: Platform consumer (system).
- Preconditions: the fact carries a stable event identity.
- Input: the same event delivered twice, or replayed after a crash.
- Output: the same row, or the same count.
- Main flow: 1. Consumer reads the fact. 2. Dedup claim by event and consumer, in the transaction of the effect. 3. A repeat finds the claim and stops. 4. For placements a repeat that got past it would still end at the same row, because the row is made equal to the source.
- No-op / rejection / concurrency / retry: duplicate is a semantic no-op; a crash before commit leaves the claim for reclaim.
- UI states: none.
- Rules: ANA019; ARREQ026; PFREQ051 to PFREQ057 (consumer dedup).
- Acceptance: Given a delivered fact, When it is delivered again, once or many times at once, Then the row or the count is unchanged.
- Evidence: BE `DeduplicationConsumeFilter.cs`, `WorkspaceWorkItemPlacementService.cs`, `UsageRollupWriter.cs` · FE n/a · Design n/a · Tests `WorkItemPlacementFactsIntegrationTests.TheSameFacts_InAnyOrderRepeatedOrMissing_EndAtTheSameRow`, `AnalyticsUsageLiveFactsAppRoleTests` (one fact delivered three times, and eight times at once, is counted once; every delivery is seen to arrive), `Rebuild_Duplicate_IsIdempotent` · Real e2e none
- State: DONE (2026-12-24). Proven for both projections on the production message graph. No real end-to-end run: it is background work with no screen, accepted under the 2026-11-19 coordinator DoD as for F01, F02 and S03.

## Capability E: Projection ordering/late-event policy

### UC-ANA-E01 A late or out-of-order fact is ignored
- Capability: E, ANA-005 Projection ordering/late-event policy
- Actors and permission: Platform consumer (system).
- Preconditions: the source is readable (placements), or the fact carries the time it happened (daily usage).
- Input: a fact that arrives after newer ones, or not at all.
- Output: the figure is what it would have been in order.
- Main flow: 1. Fact arrives late. 2. Placements: the row is made equal to the source's current state, so an old fact cannot bring back an old value, and the next fact repairs one that never came. Daily usage: the count goes to the day in the fact, not to the day of delivery.
- No-op / rejection / concurrency / retry: a rebuild and a live fact never interleave: the rebuild holds the workspace lock from before it reads the source until it commits, and readers keep the old rows until then. A fact that read an item before its deletion cannot write it back afterwards.
- UI states: none.
- Rules: ARREQ027; ANA020.
- Acceptance: Given a moved and then archived item, When the facts arrive in any order, repeated or with one missing, Then the row is the archived item in its new group. Given a fact of Monday that arrives on Wednesday, Then Monday counts it.
- Evidence: BE `WorkspaceWorkItemPlacementService.cs`, `PostgresPlacementProjectionLock.cs`, `UsageRollupWriter.cs` · FE n/a · Design n/a · Tests `WorkItemPlacementFactsIntegrationTests` (five orders, a late fact after a deletion, a fact and a rebuild racing a deletion), `AnalyticsUsageLiveFactsAppRoleTests.ARepeatedLateOrOutOfOrderFact_LeavesTheRightNumberOnTheRightDay` · Real e2e none
- State: DONE (2026-12-24). A usage fact that never arrives cannot be recounted from a source, so it stays visible to the operator as not applied or discarded (U01). No real end-to-end run: it is background work with no screen, accepted under the 2026-11-19 coordinator DoD as for F01, F02 and S03.

## Capability F: Projection rebuild/backfill

### UC-ANA-F01 Rebuild a workspace placement projection
- Capability: F, ANA-006 Projection rebuild/backfill
- Actors and permission: workspace Owner or Admin (`ManageWorkspaceSettings`, see Lane decisions).
- Preconditions: Work Management public `IWorkItemProjectionSource` is available.
- Input: workspace id.
- Output: projection equals producer truth; count of rows touched.
- Main flow: 1. Command takes the workspace lock. 2. It reads the producer snapshot. 3. Service reconciles rows (insert, update, remove missing). 4. Returns count.
- No-op / rejection / concurrency / retry: producer unavailable fails without mutation and a retry completes; running twice is idempotent; other workspaces are untouched.
- UI states: none (operator tooling).
- Rules: ANA019; ARREQ028, ARREQ033 to ARREQ040.
- Acceptance: Given drifted rows, When rebuilt, Then rows equal the snapshot. Given the producer is down, When rebuilt, Then nothing changes.
- Evidence: BE `POST /api/v1/workspaces/{workspaceId}/work-placements/rebuild` (`RebuildWorkspacePlacementsEndpoint.cs`, `ManageWorkspaceSettings`, answers `{ rows }`), audit action `analytics.placements.rebuilt` recorded by the handler · FE n/a · Design n/a · Tests `Rebuild_*` in `WorkspacePlacementProjectionIntegrationTests.cs`, `AnalyticsPlacementRebuildAppRoleTests` (owner runs it twice with the same count and two audit rows naming the owner; a member and a Guest are refused with no audit row; an outsider of another account is answered like a made-up workspace; red with the permission and the audit removed), `WorkspaceRoleBaselineIntegrationTests.WorkspaceSettings_AdminAllowed_MemberAndGuestDenied` · Real e2e none
- State: DONE (2026-12-12). The operator is the workspace Owner or Admin (see Lane decisions); no platform principal exists yet.

### UC-ANA-F02 Backfill a projection beside live traffic
- Capability: F, ANA-006
- Actors and permission: platform operator (system principal).
- Preconditions: a new projection or a changed event schema.
- Input: workspace set, metric version, source cutoff.
- Output: projection complete up to the cutoff, live consumer continues.
- Main flow: 1. Operator starts backfill with a cutoff. 2. Backfill writes by revision. 3. Live consumer keeps writing. 4. Verify counts.
- No-op / rejection / concurrency / retry: revision compare prevents double count; resumable after a crash.
- UI states: none.
- Rules: ANA020; ARREQ028.
- Acceptance: Given live events during backfill, When both finish, Then each item appears once with the newest revision.
- Evidence: BE the same rebuild route and `WorkspaceWorkItemPlacementService.RebuildWorkspaceAsync` (writes by revision, never overwrites a newer live fact, deletes a missing row only when the producer no longer reports it) · FE n/a · Design n/a · Tests `Rebuild_OlderSnapshot_PreservesNewerLiveState`, `Rebuild_ConcurrentNewerLiveFact_ConflictsAtDatabase_AndConvergesOnReload`, `Rebuild_RowMissingFromSnapshot_SurvivesWhenProducerStillReportsIt`, `Rebuild_Duplicate_IsIdempotent`, `Rebuild_ProducerUnavailable_FailsWithoutMutation_ThenRetryConverges` · Real e2e none
- State: DONE (2026-12-12). The revision compare is the cutover rule: live facts keep writing during a backfill and each item ends once at its newest revision; a crash leaves finished workspaces done and a re-run is idempotent.

## Capability G: Account/workspace metrics

### UC-ANA-G01 Workspace activity and membership metrics
- Capability: G, ANA-007 Account/workspace metrics
- Actors and permission: workspace owner and admin (Governance report permission, to be defined).
- Preconditions: Workspaces and Identity publish member and activity facts.
- Input: period, optional space.
- Output: counts of active members, new members, boards, pages over time.
- Main flow: 1. Admin opens the overview. 2. Metric reads the projection. 3. Figures show with freshness.
- No-op / rejection / concurrency / retry: a member without the permission receives NotFound.
- UI states: loading, empty, success, permission denied, stale.
- Rules: ARREQ073 to ARREQ080; ANA023.
- Acceptance: Given three joins this week, When the admin opens the overview, Then new members is three.
- Evidence: BE none · FE none · Design Final-Reports · Tests none · Real e2e none
- State: DEFINED — no source handoff from Workspaces. Build order (2026-12-13): needs a Final-Reports board for the workspace activity overview first (the board covers only the four shipped widget kinds), then Workspaces publishes a joined-at fact and Work Management a boards-created-per-week fact; pages wait for I01.

### UC-ANA-G02 Feature and workspace usage rollups
- Capability: G, ANA-007
- Actors and permission: workspace owner.
- Preconditions: a decision on which usage Metric exists.
- Input: period.
- Output: daily usage by feature.
- Main flow: not decided.
- No-op / rejection / concurrency / retry: not decided.
- UI states: not decided.
- Rules: AR-GAP-07; ARREQ079; product ANA022, section 64 (Billing usage is not Analytics usage).
- Acceptance: Given the decision is made, When a rollup runs, Then it is populated by a named producer. Until then no number is shown.
- Evidence: BE six consumers in `UsageRollupConsumers.cs` (`board.created`, `board.item.created` v2, `page.created`, `comment.created`, `workspace.member.added`, `attachment.added`) call `IUsageRollupWriter` (`UsageRollupWriter`: one atomic `INSERT ... ON CONFLICT DO UPDATE` per table, adds to the stored count, keeps the newest source watermark) · FE n/a, no screen · Design n/a · Tests `UsageRollupConsumersTests`, `AnalyticsUsageRollupRealRoleTests` (`TheBackgroundLogin_AddsCountsToTheWorkspaceDayAndTheFeatureDay`, `TwoWorkspaces_KeepSeparateCounts`, `TheApplicationLogin_CannotChangeEitherTable`) · Real e2e none
- State: DONE (2026-12-13). Back end only: each named fact adds one to its counter of the workspace day (UTC day of the fact's own time) and to the feature row named after the event; the consumers run on the background login (the tables stay read-only to the application login), the Platform dedup filter drops a redelivery, and a fact with no workspace adds nothing. No migration, no new table, no new RLS policy. Not filled and shown as 0: `active_users`, `unique_actor_count` (a distinct count needs a per-day actor set the rollup does not keep), `items_completed`, `automations_executed`, `integrations_executed`, `storage_bytes` (no named fact yet); no screen reads the rollup until G01 or K01 needs it, and Billing meters stay out.

## Capability H: WorkManagement analytics

### UC-ANA-H01 Read a board work report
- Capability: H, ANA-008 WorkManagement analytics
- Actors and permission: board reader (`ViewBoard`).
- Preconditions: the board is visible to the caller.
- Input: board id, weeks (1 to 26, default 8).
- Output: `BoardReportDto`: total, open, done, overdue, by status, by assignee, finished per week, average completion seconds, `generatedAt`.
- Main flow: 1. Handler checks the board is in the caller's visible set. 2. Work Management aggregates. 3. Handler maps assignee names. 4. Client draws the widgets.
- No-op / rejection / concurrency / retry: unreadable or unknown board is the identical NotFound; weeks out of range fail validation; read only, so no version or key.
- UI states: loading, empty (no items), success, permission denied, error with retry, offline.
- Rules: ANA001, ANA023, ANA029; ARREQ049, ARREQ089.
- Acceptance: Given a board of five items, When the reader opens its report, Then total is five and by status sums to five. Given a board the caller cannot see, When requested, Then NotFound.
- Evidence: BE `GET /api/v1/boards/{boardId}/report`, `GetBoardReport.cs` · FE `work-report-page.tsx`, `work-report-surface.tsx` · Design Final-Reports · Tests `WorkReportQueryTests` (board cases), `WorkReportFactsIntegrationTests` · Real e2e `work-report.real.e2e.spec.ts`
- State: DONE (2026-12-06). The page runs on the real backend with every state drawn: loading (status), empty (no items), success, permission denied, error with Try again; offline reads as the error state (Part 4). The figures state when they were counted and that weeks run on UTC. A person outside the tenant is answered like a made-up id (`AnalyticsReportNonMemberDisclosureTests`), a restricted member and a Guest never count a Board they cannot read (`AnalyticsReportVisibilityAppRoleTests`). Tests: `feature-availability.interaction.component.test.tsx` (`work-report:report`, `:empty`, `:error`, `:scope`), mock e2e `work-report.mock.e2e.spec.ts` (freshness line, period, board, 1440/1024/390 px without sideways scroll, axe). Design: no artboard of its own (Part 4).

### UC-ANA-H02 Read the workspace work report
- Capability: H, ANA-008
- Actors and permission: workspace member (`ViewWorkspace`), figures limited to boards the caller can read.
- Preconditions: member of the workspace.
- Input: workspace id, weeks.
- Output: `WorkspaceReportDto` with `boardCount`, merged status by category, per-assignee, per-week, `generatedAt`.
- Main flow: 1. Handler lists visible board ids. 2. Work Management aggregates over them. 3. Names are mapped.
- No-op / rejection / concurrency / retry: a caller with no readable boards gets a zero-board report, not an error; non-member gets NotFound.
- UI states: loading, empty, success, permission denied, error, offline.
- Rules: ANA023, ANA031; ARREQ049, ARREQ089.
- Acceptance: Given three boards, one hidden from the caller, When the member opens the report, Then `boardCount` is two and figures cover only those two.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/work-report`, `GetWorkspaceReport.cs` · FE `work-report-page.tsx` · Design Final-Reports · Tests `WorkReportQueryTests` (`A_workspace_report_covers_exactly_the_readable_boards`), `WorkReportFactsIntegrationTests` · Real e2e `work-report.real.e2e.spec.ts`
- State: DONE (2026-12-06). A caller with no readable boards gets a zero-board report, not an error (`WorkReportQueryTests.A_caller_with_no_readable_boards_gets_a_zero_board_report_not_an_error`; Integration `AnalyticsReportVisibilityAppRoleTests.AGuestWithNoShareReadsAnEmptyReport_AndABoardSharedAfterwardsShowsOnTheNextRequest`), and the page shows the empty state for it (`feature-availability.interaction.component.test.tsx` `work-report:empty`). Layout and axe proof as H01.

### UC-ANA-H03 Narrow the workspace report to a department space
- Capability: H, ANA-008
- Actors and permission: workspace owner or admin (`ManageSpaces`).
- Preconditions: the space exists and the caller can see it.
- Input: `spaceId`.
- Output: report covering readable boards in that space and its descendants; `spaceId` echoed.
- Main flow: 1. Handler resolves the space subtree. 2. Intersects with visible boards. 3. Aggregates.
- No-op / rejection / concurrency / retry: a plain member asking for a space is refused (never widened); an invisible space is NotFound.
- UI states: loading, empty, success, permission denied.
- Rules: ANA008, ANA023; ARREQ049.
- Acceptance: Given a department with two boards, When an admin narrows to it, Then only those boards count. Given a member, When they pass `spaceId`, Then forbidden.
- Evidence: BE same route with `spaceId` (`GetWorkspaceReportEndpoint.cs`, `GetWorkspaceReport.cs`); `WorkReportQueryTests` (`Narrowing_to_a_department...`, `A_space_the_caller_cannot_see_is_not_found`, `Filtering_by_space_needs_the_space_management_permission`), `WorkReportFactsIntegrationTests` (`Boards_are_found_by_the_spaces_they_are_placed_in...`) · FE space selector in `frontend/apps/web/src/routes/workspaces/$workspaceId/reports/work-report-api.ts` and `work-report-page.tsx` · Design Final-Reports · Real e2e none for space
- State: DONE (2026-12-06). Built: the workspace report narrows to a space subtree among the readable boards; a plain member is refused by the `ManageSpaces` action (`Filtering_by_space_needs_the_space_management_permission`); an invisible space is NotFound. The page shows the space filter when the workspace has department spaces, the server decides, and a refusal is drawn as the forbidden state (`work-report:scope` in `feature-availability.interaction.component.test.tsx` offers the filter and then draws the forbidden state). Part 4 records the decision. No real e2e is required.

### UC-ANA-H04 Choose the report period in weeks
- Capability: H, ANA-008
- Actors and permission: any report reader.
- Preconditions: none.
- Input: `weeks` from 1 to 26.
- Output: finished-per-week buckets for that many weeks, Monday 00:00 UTC each.
- Main flow: 1. User picks a period. 2. Client sends `weeks`. 3. Handler passes it on.
- No-op / rejection / concurrency / retry: out of range is a validation error; the same weeks gives the same shape.
- UI states: loading, success, validation error.
- Rules: ANA012, ANA013; ARREQ020, ARREQ021.
- Acceptance: Given `weeks=12`, When requested, Then twelve buckets return. Given `weeks=0`, Then validation error.
- Evidence: BE `WorkReportPeriod.cs`, `GetWorkspaceReportQueryValidator.cs`, `GetBoardReportQueryValidator.cs`; `WorkReportQueryTests` (`A_workspace_report_asks_for_the_requested_number_of_weeks`, `A_board_report_asks_for_the_requested_number_of_weeks`, the out-of-range and in-range cases) · FE `frontend/apps/web/src/routes/workspaces/$workspaceId/reports/work-report-api.ts` `board(boardId, weeks)` and `work-report-page.tsx` · Design Final-Reports · Real e2e none
- State: DONE (2026-12-06). Built: `weeks` is forwarded by both report routes, validated to 1 to 26 and defaults to 8. The page offers 4, 8, 12 or 26 weeks, so the validation error cannot be produced from the page and is covered by the handler tests; the figures say that weeks start on Monday at 00:00 UTC (`work-report:report`, mock e2e `work-report.mock.e2e.spec.ts` redraws the weekly bars for 26 weeks). Part 4 records the decision.

### UC-ANA-H05 Count work items by placement (work-item-count v1)
- Capability: H, ANA-008
- Actors and permission: workspace member; drill-down needs board and group visibility.
- Preconditions: Metric `work-item-count:v1` registered (B01).
- Input: archive state (active, archived, all), optional board and group grouping.
- Output: counts from the placement projection with `generatedAt` and freshness.
- Main flow: 1. Report `work-placement-overview:v1` reads the projection. 2. Applies visibility. 3. Returns views: active, archived, by board, by group.
- No-op / rejection / concurrency / retry: a date range is a validation error; unavailable projection is not zero (P02).
- UI states: loading, empty, success, permission denied, stale, degraded.
- Rules: ARREQ089; spec section 6.1; ANA012, ANA029.
- Acceptance: Given 7 active and 2 archived items, When the report opens, Then active is 7 and archived is 2. Given the projection is uninitialized, Then the report says unavailable.
- Evidence: BE `MetricCatalog.cs` (`work-item-count:v1`, Projected), `GetWorkItemCount.cs`, `GetWorkItemCountEndpoint.cs` (`GET /api/v1/workspaces/{workspaceId}/metrics/work-item-count?archive=&groupBy=`) · FE none: no screen by lead decision, mock handler only · Design Final-Reports (no board draws it) · Tests `AnalyticsWorkItemCountAppRoleTests.cs` (application role: member counts readable Boards only, creator counts the Private Board, archive and grouping views, empty projection is Unavailable and never another tenant's rows, outsider answered like a made-up workspace, date range and unknown archive state refused), `ListMetricsQueryTests.cs`, `metrics.unit.test.ts` · Real e2e none
- State: DONE (2026-12-14). The Metric sits in the catalog beside the four widget Metrics and has no widget kind; the figure is read by route, with active, archived and by-board or by-group views, `generatedAt`, freshness `Projected` and the newest placement time it includes.

## Capability I: Documents/Collaboration analytics

### UC-ANA-I01 Documents activity report
- Capability: I, ANA-009 Documents/Collaboration analytics
- Actors and permission: workspace member; figures limited to pages the caller can read.
- Preconditions: Documents publishes a reporting contract.
- Input: period.
- Output: pages created and edited over time.
- Main flow: 1. Documents facts feed a projection. 2. Report applies page visibility.
- No-op / rejection / concurrency / retry: a page the caller cannot read is not counted.
- UI states: loading, empty, success, permission denied, stale.
- Rules: product section 58; ARREQ073 to ARREQ080.
- Acceptance: Given ten edits on a private page, When another member views the report, Then those edits are not counted.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/documents-report?weeks=` (`GetDocumentsActivityReportEndpoint.cs`, `GetDocumentsActivityReportQuery`, permission `ViewWorkspace`, then `IResourceVisibility.VisiblePageIdsAsync`), the published fact `IPageActivityFacts` (`Features/Documents/Public/PageActivity`) and its Documents-owned implementation `PageActivityFactsService` (two GROUP BY reads over the given pages), migration `AddActivityReportIndexes` · FE `work-report-api.ts` `documentsActivity`, mock handler in `activity-report.handlers.ts` on the mock clock; no screen (see Lane decisions) · Design none · Tests `ActivityReportQueryTests` (only the readable pages are asked for, a quiet week is zero, Monday window, permission and period bounds), Integration `Rls/DocumentsActivityReportAppRoleTests.cs` (application role: ten edits on a page of a Private Space are not counted for a member and are for its owner, as one edited page; a page in the trash and an edit older than the window are not counted; a Guest with nothing shared reads zeros; another workspace never shows and its report is refused; weeks 27 is refused), mock `activity-report.unit.test.ts` · Real e2e none
- State: DONE (2026-12-24). A member reads, for each of the last 1 to 26 weeks (Monday 00:00 UTC), how many pages were created and how many were edited, over the pages they may read and that are not in the trash. A page counts once a week as edited, in the week its history got an entry: Documents stores no row per save, so an edit shows at most about ten minutes after it is made, and naming a version counts as an edit. A live co-edited page writes no history entry yet, so its edits are not counted until it does. The screen waits for a drawn Final-Reports board.

### UC-ANA-I02 Collaboration activity report
- Capability: I, ANA-009
- Actors and permission: workspace member.
- Preconditions: Collaboration publishes counts, not comment text.
- Input: period.
- Output: comments and mentions per week.
- Main flow: as I01 over Collaboration facts.
- No-op / rejection / concurrency / retry: counts only; no content (ANA-privacy, PII minimization).
- UI states: loading, empty, success, stale.
- Rules: product section 59, section 106.
- Acceptance: Given comments on a hidden board, When the report opens, Then they are excluded.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/collaboration-report?weeks=` (`GetCollaborationActivityReportEndpoint.cs`, `GetCollaborationActivityReportQuery`, permission `ViewWorkspace`, then the readable page and board ids of `IResourceVisibility`), the published fact `ICommentActivityFacts` (`Features/Collaboration/Public/CommentActivity`) and `CommentActivityFactsAdapter` (two GROUP BY reads), which shares the readable-target rule `ReadableCommentTargets` with comment search, migration `AddActivityReportIndexes` · FE `work-report-api.ts` `collaborationActivity`, mock handler in `activity-report.handlers.ts` on the mock clock; no screen (see Lane decisions) · Design none · Tests `ActivityReportQueryTests` (only the readable pages and boards are asked for, a quiet week is zero, permission and period bounds), Integration `Rls/CollaborationActivityReportAppRoleTests.cs` (application role: comments and mentions on an item of a Private Board and on a page of a Private Space are not counted for a member and are for the owner; a deleted comment, a comment on a deleted item and one older than the window are not counted; no comment text in the answer; a Guest with nothing shared reads zeros; another workspace never shows and its report is refused), mock `activity-report.unit.test.ts` · Real e2e none
- State: DONE (2026-12-24). A member reads, for each of the last 1 to 26 weeks (Monday 00:00 UTC), how many comments were written and how many times a person was mentioned, on the pages and board items they may read. Counts only: no text, author, mentioned person or place. A deleted comment is not counted; a mention stays counted when its comment is deleted later, because a mention does not record its comment. Chat is a context of its own and its messages are not in this report. The screen waits for a drawn Final-Reports board.

## Capability J: Automation/Integrations analytics

### UC-ANA-J01 Automation run outcome report
- Capability: J, ANA-010 Automation/Integrations analytics
- Actors and permission: workspace admin.
- Preconditions: Automation publishes execution outcome facts.
- Input: period, automation id optional.
- Output: runs, successes, failures, failure reasons by category.
- Main flow: execution facts feed a projection; report reads it.
- No-op / rejection / concurrency / retry: Automation owns the execution truth; the report never retries a run.
- UI states: loading, empty, success, permission denied, stale.
- Rules: product section 60; ARREQ073 to ARREQ080.
- Acceptance: Given two failed and eight successful runs, When opened, Then the failure rate is 20 percent.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/automation-report?weeks=&ruleId=` (`GetAutomationRunReportEndpoint.cs`, `GetAutomationRunReportQuery`, permission `ManageAutomation`), the published fact `IAutomationRunFacts` (`Features/Automation/Public/RunOutcomes`) and its Automation-owned implementation `AutomationRunFactsService` (two GROUP BY reads over the Workspace's executions) · FE `work-report-api.ts` `automationRuns`, mock handler on the mock clock; no screen (see Lane decisions) · Design none · Tests `GetAutomationRunReportTests` (two failed and eight successful runs read 20 percent, no finished run has no rate, rounding, Monday window, a rule narrows it, permission and period bounds), Integration `Rls/AutomationRunReportAppRoleTests.cs` (application role: 8 and 2 runs read 20 percent with the failed ones grouped by class; a queued run, a skipped run and a run older than the window are not counted; a rule narrows it; weeks 27 is refused; a Member is refused; another workspace's runs never show and its Owner cannot read this workspace), mock `work-report.unit.test.ts` · Real e2e none
- State: DONE (2026-12-14). Owner and Admin read how many runs of the Workspace finished in the last 1 to 26 weeks (Monday 00:00 UTC), as succeeded, failed or cancelled, the failure rate (failed against succeeded plus failed, whole percent, null when no run finished) and the failed runs by the stable failure class. A skipped execution is not a run and one still queued or running is not counted yet. The report carries counts only: no payload, no error text, no response and no secret. Automation stays the owner of the run truth and the report never retries or changes a run. The screen waits for a drawn Final-Reports board.

### UC-ANA-J02 Integration sync health report
- Capability: J, ANA-010
- Actors and permission: workspace admin.
- Preconditions: Integrations publishes sync outcomes.
- Input: period, connection optional.
- Output: sync count, failures, last success per connection.
- Main flow: as J01.
- No-op / rejection / concurrency / retry: no provider secret ever enters the projection.
- UI states: loading, empty, success, stale.
- Rules: product section 61.
- Acceptance: Given a connection failing for two days, When opened, Then it shows two days since last success.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/integration-report?weeks=&connectionId=` (`GetIntegrationSyncReportEndpoint.cs`, `GetIntegrationSyncReportQuery`, permission `ManageIntegrations`), the published fact `IConnectionSyncFacts` (`Features/Integrations/Public/SyncOutcomes`) and its Integrations-owned implementation `ConnectionSyncFactsService` (the listed connections, their calendars, one GROUP BY over the delivery log) · FE `work-report-api.ts` `integrationSync`, mock handler in `activity-report.handlers.ts` on the mock clock; no screen (see Lane decisions) · Design none · Tests `GetIntegrationSyncReportTests` (a connection failing for two days shows two days since its last success, never succeeded and not counted stay null, permission and period bounds), Integration `Rls/IntegrationSyncReportAppRoleTests.cs` (application role: five finished deliveries with two failed; a waiting, retrying, skipped or older delivery is not counted; a disconnected connection is gone; a calendar connection has null counts, its last good sync and its failed state; no secret reference, address or error text in the answer; a Member is refused; another workspace never shows; weeks 27 is refused), mock `activity-report.unit.test.ts` · Real e2e none
- State: DONE (2026-12-24). Owner and Admin read, for each connection the integrations screen lists, how many syncs finished and how many failed in the last 1 to 26 weeks (from Monday 00:00 UTC), when one last succeeded, the whole days since then, and the sync health word that screen shows. A sync is one outgoing delivery (webhook or Slack) once it is delivered or given up on. A calendar connection has no counts (null, never zero): Integrations keeps only the state of its last run, so its last success and health are shown and its number of runs is unknown until a run history exists. The report carries no token, secret, address, error text or payload and never retries a sync. The screen waits for a drawn Final-Reports board.

## Capability K: Billing/usage analytics

### UC-ANA-K01 Seat and usage report from Billing facts
- Capability: K, ANA-011 Billing/usage analytics
- Actors and permission: workspace owner or billing manager.
- Preconditions: Billing publishes seat and usage facts.
- Input: period.
- Output: seats and usage against plan limits, trend.
- Main flow: Analytics reads Billing facts; shows a trend; never charges or changes entitlement.
- No-op / rejection / concurrency / retry: read only.
- UI states: loading, empty, success, permission denied, stale.
- Rules: ANA022; product sections 62 to 64.
- Acceptance: Given 8 of 10 seats used, When opened, Then the report shows 8 of 10 and the trend.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/usage-report?weeks=` (`GetSeatUsageReport.cs`, permission `ViewBilling`, figures from `IBillingCapabilityFacts`, trend from the daily usage rollup) · FE none · Design none · Tests `SeatUsageReportAppRoleTests` (application role) · Real e2e none
- State: DONE (2026-12-29). Back end only; the screen waits for a drawn board. Seats, guests, storage, automation rules and workspaces are account-wide against the plan limit. The trend is members added to this workspace per week, not a history of seats in use: no such history is kept.

## Capability L: Cross-context report composition

### UC-ANA-L01 Compose a multi-source report with completeness
- Capability: L, ANA-012 Cross-context report composition
- Actors and permission: workspace member. Each source keeps its own permission.
- Preconditions: each source has a certified projection, or a live count published by its context.
- Input: the workspace and the number of weeks (1 to 26). There is one composed report, so no report id.
- Output: sections for work, documents, collaboration, automation and integrations over the same weeks (Monday 00:00 UTC), each `ready`, `not_permitted` or `unavailable`, each ready one with its own `generatedAt`; `complete` is false when a source could not be read. Billing seats and usage are not a section: they are the separate seat and usage report (K01), behind `ViewBilling`.
- Main flow: `GET /api/v1/workspaces/{workspaceId}/composed-report?weeks=` sends each source's report query, each with its own authorization and transaction.
- No-op / rejection / concurrency / retry: one source down gives a partial report with that section marked unavailable, never a silent zero. A person outside the workspace gets 404 for the whole report.
- UI states: loading, success, partial, stale, permission denied. No screen until a Final-Reports board is drawn; figures are counted live, so there is no stale state.
- Rules: ANA030; ARREQ081 to ARREQ088.
- Acceptance: Given Automation is unavailable, When the report opens, Then the Automation section says unavailable and the others show.
- Evidence: BE `ComposedReportComposer`, `GetComposedReportEndpoint.cs` · FE none · Design none · Tests `ComposedReportAppRoleTests` (application role) · Real e2e none
- State: DONE (2026-12-29). Back end only, like I01 to J02.

## Capability M: Report/query API (dashboard lifecycle)

Dashboards live in the Analytics context (owner decision 17: a dashboard is an Analytics surface, not a Work Management view). The Domain aggregate exists (`backend/src/Notrelix.Domain/Analytics/Dashboards/Dashboard.cs`); every use case below lacks its Application handler and endpoint, and its frontend runs on the mock backend only. Shared Domain tests: `DashboardTests.cs`, `DashboardWidgetTests.cs`, `DashboardWidgetScopeTests.cs`. Shared mock operations: `reports.*` in `reports.handlers.ts`.

### UC-ANA-M01 List the dashboards and reports I may open
- Capability: M, ANA-013 Report/query API
- Actors and permission: workspace member; Governance visibility.
- Preconditions: member of the workspace.
- Input: workspace id, optional filter by owner, search.
- Output: list with title, owner, visibility, what the viewer may do.
- Main flow: 1. Read dashboards the caller owns or that are shared with the workspace. 2. Filter by source visibility. 3. Page the result.
- No-op / rejection / concurrency / retry: a private dashboard of another user is absent; list is paged (limit and cursor).
- UI states: loading, empty, success, permission denied, offline.
- Rules: ANA007, ANA008; ARREQ049, ARREQ089 to ARREQ091.
- Acceptance: Given one private dashboard of Ann, When Bob lists, Then it is absent. Given 500 dashboards, Then a page returns with a cursor.
- Evidence: BE `backend/src/Notrelix.Application/Features/Analytics/Dashboards/Queries/ListDashboards/ListDashboards.cs`, `ListDashboardsQueryValidator.cs`, `Dashboards/Services/DashboardCursor.cs`, `Dashboards/DTOs/DashboardDtos.cs`, endpoint `backend/src/Notrelix.API/Endpoints/Analytics/Dashboards/Queries/ListDashboardsEndpoint.cs` (`GET .../dashboards?cursor=&limit=`) · FE `report-list-surface.tsx` and `use-reports.ts` · Design Final-Reports · Tests `backend/tests/Notrelix.Application.Tests/Features/Analytics/ListDashboardsQueryTests.cs`, `backend/tests/Notrelix.Integration.Tests/Analytics/DashboardListIntegrationTests.cs` (runs in CI, needs Docker), `reports.interaction.component.test.tsx` · Real e2e none
- State: DONE (2026-12-06). Contract decided (Part 4). Built and proven: the endpoint lists the caller's own Active dashboards in the Workspace, newest first, as a keyset cursor page (default 50, max 200; a bad cursor or limit is 400); another member's private dashboard is absent; another Workspace's dashboards never appear; a non-member is answered like a made-up Workspace. Integration `DashboardListIntegrationTests` ran and passed locally 2026-12-06. Lead decisions (Part 4): archived dashboards are not listed; shared dashboards arrive with M09; the screen is built with M06. Screen: the list of `report-list-surface.tsx` on both backends (the mock backend serves the same routes), tabs Mine, Shared, All and Archived, a row for a dashboard with some boards hidden says so and never counts them; loading, empty, error and forbidden are drawn. Tests `apps/web/src/__tests__/dashboards-api.unit.test.ts`, `frontend/packages/dev/mock-backend/src/__tests__/dashboards.unit.test.ts` (the adapter against the mock backend), `dashboards.states.component.test.tsx`, mock e2e `frontend/e2e/mock/dashboards.mock.e2e.spec.ts` (flows and axe).

### UC-ANA-M02 Open one report or dashboard
- Capability: M, ANA-013
- Actors and permission: viewer of the dashboard.
- Preconditions: dashboard exists and is visible.
- Input: dashboard id.
- Output: configuration, widgets with positions, and the widget figures with freshness.
- Main flow: 1. Read configuration. 2. For each widget, read its Metric under the viewer's authorization. 3. Return.
- No-op / rejection / concurrency / retry: an invisible dashboard is NotFound identical to a missing one; a widget over a source the viewer cannot read shows permission denied for that widget only.
- UI states: loading, success, partial, permission denied, stale, error, offline.
- Rules: ANA008, ANA031; ARREQ045, ARREQ089.
- Acceptance: Given a shared dashboard with one widget over a hidden board, When a member opens it, Then that widget shows access denied and the rest render.
- Evidence: BE `backend/src/Notrelix.Application/Features/Analytics/Dashboards/Queries/GetDashboard/GetDashboard.cs`, `GetDashboardQueryValidator.cs`, `Dashboards/DTOs/DashboardDtos.cs`, endpoint `backend/src/Notrelix.API/Endpoints/Analytics/Dashboards/Queries/GetDashboardEndpoint.cs` (`GET .../dashboards/{dashboardId}`) · FE `report-page.tsx`, `report-dashboard-surface.tsx` and `dashboards-api.ts` · Design Final-Reports · Tests `backend/tests/Notrelix.Application.Tests/Features/Analytics/GetDashboardQueryTests.cs`, `backend/tests/Notrelix.Integration.Tests/Analytics/DashboardOpenIntegrationTests.cs` (runs in CI, needs Docker), `reports.interaction.component.test.tsx` · Real e2e none
- State: DONE (2026-12-06). Contract and sharing decided (Part 4). Built and proven: the endpoint returns one dashboard the caller created with its widgets (type, typed config as JSON, position) in position order; a colleague and a person outside the Workspace get the same refusal as a made-up id. Screen: `report-page.tsx` opens a dashboard on both backends; each widget is drawn from the figures counted for the viewer (status bar, finished against created, workload, overdue table), a widget whose boards the viewer may not read at all draws no figure (never a zero), and a dashboard with hidden boards carries the note "some boards hidden" with no count; forbidden and not found are drawn apart. Tests `apps/web/src/__tests__/dashboards-api.unit.test.ts`, `frontend/packages/dev/mock-backend/src/__tests__/dashboards.unit.test.ts` (the adapter against the mock backend), `dashboards.states.component.test.tsx`, mock e2e `frontend/e2e/mock/dashboards.mock.e2e.spec.ts` (flows and axe).

### UC-ANA-M03 Create a dashboard
- Capability: M, ANA-013
- Actors and permission: workspace member (Lead decision: any member may create a private dashboard; `ManageDashboards` for workspace-visible ones, name to be confirmed with Governance).
- Preconditions: workspace active.
- Input: title (1 to 120), optional layout template, visibility (default private).
- Output: dashboard, owner = caller, status active, event `DashboardCreated`.
- Main flow: 1. User names the dashboard. 2. Command creates it with the owner id. 3. Client opens it empty.
- No-op / rejection / concurrency / retry: the same idempotency key returns the first dashboard; an empty title is rejected.
- UI states: empty start, validation error, pending, permission denied.
- Rules: ANA006, ANA007; ARREQ041 to ARREQ044.
- Acceptance: Given a title, When created twice with one idempotency key, Then one dashboard exists.
- Evidence: BE `backend/src/Notrelix.Application/Features/Analytics/Dashboards/Commands/CreateDashboard/CreateDashboard.cs` (+ `CreateDashboardCommandValidator.cs`), `backend/src/Notrelix.API/Endpoints/Analytics/Dashboards/Commands/CreateDashboardEndpoint.cs` (`POST /api/v1/workspaces/{workspaceId}/dashboards`, Idempotency-Key), Domain `Dashboard.cs` · FE `report-start.tsx`, `report-dialogs.tsx` (mock `reports.create`) · Design Final-Reports · Tests `backend/tests/Notrelix.Application.Tests/Features/Analytics/CreateDashboardCommandTests.cs`, `backend/tests/Notrelix.Integration.Tests/Analytics/DashboardCreateIntegrationTests.cs` (runs in CI, needs Docker), `DashboardTests.cs` · Real e2e none
- State: DONE (2026-12-06). Contract decided (Part 4). Built and proven: the create persists one private, Active, empty dashboard under the caller's tenant; a retry with the same Idempotency-Key returns the first dashboard; a non-member is answered like a made-up Workspace. The creator is the audit creator (`CreatedBy`); the separate `OwnerUserId` and workspace-visible dashboards (`ManageDashboards`) come with M09. Integration `DashboardCreateIntegrationTests` ran and passed locally 2026-12-06. Screen: Create dashboard in the list makes a private dashboard named for the locale's untitled report and opens it (the owner renames it in place). Tests `apps/web/src/__tests__/dashboards-api.unit.test.ts`, `frontend/packages/dev/mock-backend/src/__tests__/dashboards.unit.test.ts` (the adapter against the mock backend), `dashboards.states.component.test.tsx`, mock e2e `frontend/e2e/mock/dashboards.mock.e2e.spec.ts` (flows and axe).

### UC-ANA-M04 Rename a dashboard
- Capability: M, ANA-013
- Actors and permission: dashboard owner or workspace admin.
- Preconditions: dashboard active.
- Input: dashboard id, new title, expected version.
- Output: new title and version; event `DashboardRenamed`.
- Main flow: 1. Owner edits the title. 2. Command checks version. 3. Saves.
- No-op / rejection / concurrency / retry: the same title is a no-op with no version bump and no event; a stale version is rejected as a conflict; an archived dashboard is read only (`Analytics_Dashboard_ArchivedReadOnly`).
- UI states: validation error, conflict, pending, read-only.
- Rules: ANA002; ARREQ044.
- Acceptance: Given version 3, When a rename arrives with version 2, Then 412 and no change.
- Evidence: BE `backend/src/Notrelix.Application/Features/Analytics/Dashboards/Commands/RenameDashboard/RenameDashboard.cs`, `RenameDashboardCommandValidator.cs`, endpoint `backend/src/Notrelix.API/Endpoints/Analytics/Dashboards/Commands/RenameDashboardEndpoint.cs` (`PUT .../dashboards/{dashboardId}`), Domain `Dashboard.cs` rename · FE mock `reports.rename` · Design Final-Reports · Tests `backend/tests/Notrelix.Domain.Tests/Analytics/Dashboards/DashboardTests.cs`, `backend/tests/Notrelix.Application.Tests/Features/Analytics/RenameDashboardCommandTests.cs`, `backend/tests/Notrelix.Integration.Tests/Analytics/DashboardLifecycleIntegrationTests.cs` (runs in CI, needs Docker) · Real e2e none
- State: DONE (2026-12-06). Contract decided (Part 4). Built and proven: the creator renames a dashboard to 1 to 120 characters after trimming, with the expected version; the same title is a no-op with no version bump and no event; a stale version is 412 and changes nothing; an archived dashboard is refused as read only; a colleague or an outsider gets the NotFound of a made-up id. Lead decision (Part 4): rename is the creator's alone in v1; an admin override needs `ManageDashboards` (M09). Integration `DashboardLifecycleIntegrationTests` ran and passed locally 2026-12-06. Screen: the rename dialog of the open dashboard (owner only; a stale version is a conflict toast and a reload). Tests `apps/web/src/__tests__/dashboards-api.unit.test.ts`, `frontend/packages/dev/mock-backend/src/__tests__/dashboards.unit.test.ts` (the adapter against the mock backend), `dashboards.states.component.test.tsx`, mock e2e `frontend/e2e/mock/dashboards.mock.e2e.spec.ts` (flows and axe).

### UC-ANA-M05 Archive, restore or delete a dashboard
- Capability: M, ANA-013
- Actors and permission: dashboard owner or workspace admin.
- Preconditions: dashboard exists.
- Input: dashboard id, action, expected version.
- Output: status archived, active, or removed; widgets go with it; source boards and items are untouched.
- Main flow: 1. Owner chooses the action. 2. Confirm for delete. 3. Command applies it.
- No-op / rejection / concurrency / retry: archiving an archived dashboard is a no-op; delete asks for confirmation and is final (Lead decision: delete is permanent for configuration, snapshots follow retention); stale version rejected.
- UI states: destructive confirmation, pending, conflict, permission denied.
- Rules: ANA006, ANA033; product sections 19, 91, 92.
- Acceptance: Given a dashboard over board B, When it is deleted, Then board B and its items are unchanged.
- Evidence: BE `backend/src/Notrelix.Application/Features/Analytics/Dashboards/Commands/ArchiveDashboard/ArchiveDashboard.cs`, `.../Commands/RestoreDashboard/RestoreDashboard.cs`, `.../Commands/DeleteDashboard/DeleteDashboard.cs`, `.../Dashboards/Services/DashboardOwnership.cs`, endpoints `backend/src/Notrelix.API/Endpoints/Analytics/Dashboards/Commands/ArchiveDashboardEndpoint.cs`, `RestoreDashboardEndpoint.cs`, `DeleteDashboardEndpoint.cs` (`POST .../dashboards/{dashboardId}/archive`, `.../restore`, `DELETE .../dashboards/{dashboardId}?expectedVersion=`), Domain `Dashboard.cs` (`Restore`) · FE mock `reports.delete` · Design Final-Reports · Tests `backend/tests/Notrelix.Domain.Tests/Analytics/Dashboards/DashboardTests.cs`, `backend/tests/Notrelix.Application.Tests/Features/Analytics/DashboardLifecycleCommandTests.cs`, `backend/tests/Notrelix.Integration.Tests/Analytics/DashboardLifecycleIntegrationTests.cs` (runs in CI, needs Docker) · Real e2e none
- State: DONE (2026-12-06). Contract decided (Part 4). Built and proven: the creator archives an Active dashboard (soft: read only afterwards, version bumped), restores an archived one, and deletes one permanently (widgets go by database cascade; sources are untouched); each takes the expected version (stale is 412); anyone else gets the NotFound of a made-up id. Lead decisions (Part 4): creator only in v1, no restore window, delete is final and writes no domain event. Integration `DashboardLifecycleIntegrationTests` ran and passed locally 2026-12-06. Screen: Archive (confirm) and Delete in the more menu, Restore on the archived dashboard's header, and the Archived tab of the list; an archived dashboard is read only with a banner. Tests `apps/web/src/__tests__/dashboards-api.unit.test.ts`, `frontend/packages/dev/mock-backend/src/__tests__/dashboards.unit.test.ts` (the adapter against the mock backend), `dashboards.states.component.test.tsx`, mock e2e `frontend/e2e/mock/dashboards.mock.e2e.spec.ts` (flows and axe).

### UC-ANA-M06 Add and configure a widget
- Capability: M, ANA-013
- Actors and permission: dashboard owner.
- Preconditions: dashboard active; a released Metric exists.
- Input: widget type, Metric id and version, filters, grouping, time range, limit, visual options, expected version.
- Output: widget with a position; event `DashboardWidgetAdded`.
- Main flow: 1. Pick type and Metric. 2. Client validates against the Metric. 3. Command validates the typed config. 4. Saves.
- No-op / rejection / concurrency / retry: an impossible filter, grouping or time range is rejected (`Analytics_Dashboard_InvalidWidgetConfig`); the widget limit is enforced (`Analytics_Dashboard_WidgetLimitExceeded`); idempotent by key.
- UI states: validation error, conflict, pending, permission denied.
- Rules: ANA010, ANA029, ANA032; ARREQ045 to ARREQ048.
- Acceptance: Given a bar widget grouped by a field the Metric does not support, When saved, Then rejected with the rule code.
- Evidence: BE Domain `DashboardWidget.cs`, `WidgetConfigValidator.cs` · FE `report-widgets.tsx`, `report-dialogs.tsx` and `dashboards-api.ts` · Design Final-Reports · Tests `DashboardWidgetTests.cs`; mock component test · Real e2e none
- State: DONE (2026-12-06). Built and proven: `POST .../dashboards/{id}/widgets` adds one of the four kinds (items by status, completed vs created per week, open items per assignee, overdue items) with the one config contract; an unknown key or value is 422, a board or space its owner cannot read is 404 and saves nothing, x + w past twelve columns is 422, a retry under one Idempotency-Key adds one widget, a stale version is 412 (Application `DashboardSharingCommandTests`, `WidgetConfigValidatorTests`; Integration `DashboardSharingAppRoleTests`). Screen: the add dialog offers the four kinds, what they cover (boards and spaces the owner can read, or all) and the period 4, 8, 12 or 26 weeks, and sends the one config contract; a refusal is shown in the dialog. Tests `apps/web/src/__tests__/dashboards-api.unit.test.ts`, `frontend/packages/dev/mock-backend/src/__tests__/dashboards.unit.test.ts` (the adapter against the mock backend), `dashboards.states.component.test.tsx`, mock e2e `frontend/e2e/mock/dashboards.mock.e2e.spec.ts` (flows and axe).

### UC-ANA-M07 Arrange widgets by move and resize
- Capability: M, ANA-013
- Actors and permission: dashboard owner.
- Preconditions: dashboard active.
- Input: widget id, x, y, width, height, expected version; or a layout template.
- Output: positions saved; event `DashboardWidgetMoved`; source order never changes.
- Main flow: 1. Drag or use keyboard. 2. Save on commit. 3. Others see the new layout on reload.
- No-op / rejection / concurrency / retry: same position is a no-op; negative coordinates or zero size are rejected (`Analytics_Widget_CoordinatesMustBeNonNegative`, `Analytics_Widget_DimensionsMustBePositive`); stale version conflicts.
- UI states: pending, conflict, cancelled by Esc, read-only.
- Rules: ANA011; ARREQ045.
- Acceptance: Given a widget moved, When the dashboard reloads, Then it is at the new place and no board item moved.
- Evidence: BE `backend/src/Notrelix.Application/Features/Analytics/Dashboards/Commands/MoveDashboardWidget/MoveDashboardWidget.cs`, `MoveDashboardWidgetCommandValidator.cs`, endpoint `backend/src/Notrelix.API/Endpoints/Analytics/Dashboards/Widgets/MoveDashboardWidgetEndpoint.cs` (`PUT .../dashboards/{dashboardId}/widgets/{widgetId}/position`), Domain `WidgetPosition.cs`, `Dashboard.cs` (`MoveWidget`) · FE `report-dashboard-surface.tsx` · Design Final-Reports · Tests `backend/tests/Notrelix.Domain.Tests/Analytics/Dashboards/DashboardTests.cs`, `backend/tests/Notrelix.Application.Tests/Features/Analytics/DashboardWidgetCommandTests.cs`, `backend/tests/Notrelix.Integration.Tests/Analytics/DashboardWidgetIntegrationTests.cs` (runs in CI, needs Docker) · Real e2e none (mock e2e "moves with the keyboard, cancels, resizes, adds a widget and saves")
- State: DONE (2026-12-06). Contract decided (Part 4). Built and proven: the creator moves or resizes a widget with the expected version (stale is 412); a no-op position changes nothing; a negative coordinate or a zero size is refused; an unknown widget is refused; a colleague is answered like a made-up dashboard; source order is never touched. Lead decision (Part 4): the grid width bound comes from the M06 contract. Integration `DashboardWidgetIntegrationTests` ran and passed locally 2026-12-06. Screen: the layout editor moves and resizes widgets; the save writes only the positions that changed, inside the 12-column grid (wide 8, half 4, side 4 in the last columns). Tests `apps/web/src/__tests__/dashboards-api.unit.test.ts`, `frontend/packages/dev/mock-backend/src/__tests__/dashboards.unit.test.ts` (the adapter against the mock backend), `dashboards.states.component.test.tsx`, mock e2e `frontend/e2e/mock/dashboards.mock.e2e.spec.ts` (flows and axe).

### UC-ANA-M08 Remove a widget
- Capability: M, ANA-013
- Actors and permission: dashboard owner.
- Preconditions: widget exists.
- Input: widget id, expected version.
- Output: widget removed; event `DashboardWidgetRemoved`.
- Main flow: 1. Choose remove from the widget menu. 2. Command removes it.
- No-op / rejection / concurrency / retry: unknown widget is `Analytics_Dashboard_WidgetNotFound`; removing twice is a no-op for the second call by key.
- UI states: pending, conflict, undo hint.
- Rules: ANA006; ARREQ045.
- Acceptance: Given a widget removed, When reloaded, Then it is gone and its Metric is unchanged.
- Evidence: BE `backend/src/Notrelix.Application/Features/Analytics/Dashboards/Commands/RemoveDashboardWidget/RemoveDashboardWidget.cs`, `RemoveDashboardWidgetCommandValidator.cs`, endpoint `backend/src/Notrelix.API/Endpoints/Analytics/Dashboards/Widgets/RemoveDashboardWidgetEndpoint.cs` (`DELETE .../dashboards/{dashboardId}/widgets/{widgetId}?expectedVersion=`, Idempotency-Key), Domain `DashboardWidget.cs`, `Dashboard.cs` (`RemoveWidget`) · FE mock "adds a note and removes a widget from the menu" · Design Final-Reports · Tests `backend/tests/Notrelix.Domain.Tests/Analytics/Dashboards/DashboardTests.cs`, `backend/tests/Notrelix.Application.Tests/Features/Analytics/DashboardWidgetCommandTests.cs`, `backend/tests/Notrelix.Integration.Tests/Analytics/DashboardWidgetIntegrationTests.cs` (runs in CI, needs Docker) · Real e2e none
- State: DONE (2026-12-06). Contract decided (Part 4). Built and proven: the creator removes a widget with the expected version (stale is 412); an unknown widget is `Analytics_Dashboard_WidgetNotFound`; a retry under the same Idempotency-Key replays the first answer and removes nothing twice; the widget's source is untouched. Integration `DashboardWidgetIntegrationTests` ran and passed locally 2026-12-06. Screen: remove from the widget menu, or by dropping it in the editor and saving; the source is untouched. Tests `apps/web/src/__tests__/dashboards-api.unit.test.ts`, `frontend/packages/dev/mock-backend/src/__tests__/dashboards.unit.test.ts` (the adapter against the mock backend), `dashboards.states.component.test.tsx`, mock e2e `frontend/e2e/mock/dashboards.mock.e2e.spec.ts` (flows and axe).

### UC-ANA-M09 Share a dashboard privately or with the workspace
- Capability: M, ANA-013
- Actors and permission: dashboard owner (private to workspace needs the manage permission).
- Preconditions: dashboard active.
- Input: visibility Private or Workspace, expected version.
- Output: visibility changed; event `DashboardVisibilityChanged`; `Public` is not reachable (spec section 6).
- Main flow: 1. Owner opens sharing. 2. Chooses. 3. Command saves; widgets still obey source authorization for each viewer.
- No-op / rejection / concurrency / retry: same visibility is a no-op; choosing Public is rejected.
- UI states: pending, conflict, permission denied, confirmation when widening.
- Rules: ANA008, product section 90; ARREQ049 to ARREQ056.
- Acceptance: Given a workspace-shared dashboard with a widget over Ann's private board, When Bob opens it, Then that widget shows access denied.
- Evidence: BE Domain `DashboardVisibility.cs`, `DashboardVisibilityChangedDomainEvent` · FE `report-dialogs.tsx` (share dialog), `dashboards-api.ts` · Design Final-Reports · Tests `DashboardTests.cs` · Real e2e none
- State: DONE (2026-12-06). Built and proven: `PUT .../dashboards/{id}/visibility` shares with the Workspace (needs `ManageDashboards`: Owner and Admin allowed, Member refused 403) or takes it back (owner only); Public is 400; `OwnerUserId` is stored (expand-only migration); a member opens a shared dashboard and gets figures counted from the boards that member may read, with "some boards hidden" and no count of what is hidden; a private or archived dashboard stays invisible to others (Application `DashboardSharingCommandTests`, `DashboardWidgetFiguresTests`, `WorkspaceRoleBaselineTests`; Integration `DashboardSharingAppRoleTests`). Screen: the share dialog has one target, the workspace: checked means Workspace, unchecked Private; people without `ManageDashboards` (Owner and Admin by default) see it disabled with the reason, and the server still answers 403 if they get past it. Tests `apps/web/src/__tests__/dashboards-api.unit.test.ts`, `frontend/packages/dev/mock-backend/src/__tests__/dashboards.unit.test.ts` (the adapter against the mock backend), `dashboards.states.component.test.tsx`, mock e2e `frontend/e2e/mock/dashboards.mock.e2e.spec.ts` (flows and axe).

### UC-ANA-M10 Duplicate a dashboard (enterprise baseline)
- Capability: M, ANA-013
- Actors and permission: any member who may open it.
- Preconditions: dashboard visible to the caller.
- Input: dashboard id, new title.
- Output: a private copy owned by the caller; widgets whose source the caller cannot read are copied but show denied.
- Main flow: 1. Choose duplicate. 2. Command copies configuration only.
- No-op / rejection / concurrency / retry: idempotent by key; snapshots are not copied.
- UI states: pending, success, permission denied.
- Rules: ANA006, ANA008.
- Acceptance: Given a shared dashboard, When Bob duplicates it, Then Bob owns a private copy and the original is unchanged.
- Evidence: BE `DuplicateDashboardEndpoint.cs` (`POST .../dashboards/{dashboardId}/duplicate`, Idempotency-Key), `DuplicateDashboard.cs`, `Dashboard.Duplicate` · FE `dashboards-api.ts` (`duplicate`), the Duplicate item of the report page's more menu, mock `analytics.dashboards.duplicate` · Design Final-Reports (existing more menu) · Tests `DashboardTests.cs`, `DuplicateDashboardCommandTests.cs`, `backend/tests/Notrelix.Integration.Tests/Rls/DashboardSharingAppRoleTests.cs` (runs in CI, needs Docker), `dashboards-api.unit.test.ts`, `dashboards.unit.test.ts` (mock backend) · Real e2e none
- State: DONE (2026-12-13). Any member who may open the dashboard (own, or Workspace-visible and Active) copies its widgets, with config and position, into a new private Active dashboard the caller owns; no figure, snapshot or sharing state is copied and the original keeps its version. A dashboard the caller may not open, and a Workspace the caller is not in, answer like a made-up id. A widget over a board the caller cannot read is copied and shows the hidden-boards note without a count. A retry under the same key returns the first copy. The page names the copy "{name} (copy)" (cut to fit 80 characters), opens it and says it is private.

## Capability N: Dashboard/report frontend

### UC-ANA-N01 Work report page on the real backend
- Capability: N, ANA-014 Dashboard/report frontend
- Actors and permission: workspace member.
- Preconditions: signed in, workspace active.
- Input: board or space selection, period.
- Output: widgets "Items by status", "Items by assignee", "Finished per week" and totals.
- Main flow: 1. Open `/workspaces/{id}/reports`. 2. Page loads the workspace report. 3. User narrows by board.
- No-op / rejection / concurrency / retry: errors are quiet and shown by the page; reloading is safe.
- UI states: loading, empty, success, permission denied, error, offline.
- Rules: ANA014; ARREQ092 to ARREQ096.
- Acceptance: Given a workspace admin, When they open Reports and select a board, Then the assignee region appears and no console error occurs.
- Evidence: BE the two report routes · FE `work-report-page.tsx`, `work-report-api.ts`, `work-report-surface.tsx` · Design Final-Reports · Tests `frontend/packages/dev/mock-backend/src/__tests__/work-report.unit.test.ts` · Real e2e `work-report.real.e2e.spec.ts`
- State: DONE (2026-12-06). The real-backend page shows the report with all its states and its figures' time; the mock e2e `work-report.mock.e2e.spec.ts` proves no sideways scroll at 1440, 1024 and 390 px and no serious or critical axe violation at each width; the real e2e `work-report.real.e2e.spec.ts` selects a board through the styled Select and asserts the freshness line (written to match the page, not run here). Design: no artboard of its own (Part 4).

### UC-ANA-N02 Report list and builder pages
- Capability: N, ANA-014
- Actors and permission: workspace member; owner edits.
- Preconditions: `backendCapabilities.reports` true (today only the mock backend).
- Input: clicks, keyboard.
- Output: report list, dashboard with widgets, dialogs for name, sharing, widget, layout.
- Main flow: as M01 to M09 in the UI.
- No-op / rejection / concurrency / retry: on the real backend the page shows the work report instead.
- UI states: all of README section 7 line 2 for the mock; none proven against a producer.
- Rules: ANA010, ANA011; ARREQ092 to ARREQ096.
- Acceptance: Given a producer exists, When the capability flag is switched on, Then the same journeys pass against it.
- Evidence: BE the dashboard routes of M01 to M09 and `GET /api/v1/workspaces/{workspaceId}/metrics` · FE `report-list-surface.tsx`, `report-dashboard-surface.tsx`, `report-widgets.tsx`, `report-dialogs.tsx`, `report-start.tsx`, `dashboards-api.ts` · Design Final-Reports · Tests `reports.interaction.component.test.tsx`, `dashboards.states.component.test.tsx`, `apps/web/src/__tests__/dashboards-api.unit.test.ts`, `frontend/packages/dev/mock-backend/src/__tests__/dashboards.unit.test.ts` · Real e2e none
- State: DONE (2026-12-13). Gap list closed: kinds (the eight collapse to the four of W03, decided), starting layouts (an empty dashboard offers Project tracking, Team workload and Deadlines, each a set of the four kinds over every board the viewer may read, each widget pinned to the newest released Metric version), reload (re-reads the dashboard, the figures are counted when it is read), filters (decided: none on dashboards, see Part 4), export (Q01, its own use case).

### UC-ANA-N03 Drill from a figure to the items behind it
- Capability: N, ANA-014
- Actors and permission: board reader (aggregate visibility does not give detail visibility).
- Preconditions: a figure with a person or status bucket.
- Input: widget, bucket.
- Output: a read-only sheet listing the open items the viewer may read; Esc closes; an item opens its page.
- Main flow: 1. Click a figure. 2. Sheet reads items. 3. Click opens the board item.
- No-op / rejection / concurrency / retry: items the viewer cannot read are omitted and the count says so.
- UI states: loading, empty, success, permission denied.
- Rules: ANA031, ANA002.
- Acceptance: Given a person with three open items, one hidden from the viewer, When drilled, Then two show and a note says one is hidden.
- Evidence: BE `GetDashboardWidgetItemsEndpoint.cs` (`GET .../dashboards/{dashboardId}/widgets/{widgetId}/items?assigneeId=|unassigned=true`), `GetDashboardWidgetItems.cs`, `DashboardWidgetFigures.ItemsOfAsync`, `IWorkReportFacts.OpenItemsAsync` · FE `report-drill-sheet.tsx`, `dashboards-api.ts` (`drilldown`) · Design Final-Reports · Tests `backend/tests/Notrelix.Application.Tests/Features/Analytics/DashboardWidgetFiguresTests.cs`, `GetDashboardWidgetItemsQueryTests.cs`, `backend/tests/Notrelix.Integration.Tests/Rls/DashboardSharingAppRoleTests.cs` (runs in CI, needs Docker), `reports.interaction.component.test.tsx` · Real e2e none
- State: DONE (2026-12-13). Gap list closed: endpoint, readable-boards-only list, hidden-boards note without a count, "first 50 of N" note, the sheet on dashboards (a widget over several boards has no single board link), the workload row opens it. Proof on the application role: a member who is assigned an item on a board they cannot read sees neither it nor its count through a shared widget; the unassigned row follows the same rule; a widget of another kind and an unknown widget answer 404; a dashboard taken back to private closes the list to others.

### UC-ANA-N04 The page says reports are not available
- Capability: N, ANA-014
- Actors and permission: workspace member.
- Preconditions: a backend has no producer for dashboards (`backendCapabilities.reports` is false). Both backends have one now, so this is the fallback only.
- Input: none.
- Output: the read-only work report in place of the dashboards; `FeatureUnavailableSurface` is not mounted for reports.
- Main flow: the route checks `backendCapabilities.reports`: with a producer it shows the dashboard list (or one dashboard for `?report=`) and the work report for `?view=work`; without one it shows the work report instead of calling a route with no producer.
- No-op / rejection / concurrency / retry: none.
- UI states: unavailable.
- Rules: ARREQ096.
- Acceptance: Given a backend with no dashboard producer, When a member opens the Reports address, with or without a report id, Then the work report shows and no request goes to a route that has no producer. Given the real backend, Then the dashboard list shows.
- Evidence: BE n/a · FE `frontend/packages/features/workspace/src/web/unavailable/feature-unavailable-surface.tsx` · Design Final-States · Tests `feature-availability.interaction.component.test.tsx` · Real e2e `feature-availability.real.e2e.spec.ts` (asserts billing text; reports text not asserted)
- State: DONE (2026-12-06). The real backend now shows the dashboard list (lead decision, Part 4, revised by the screens). Tests: `frontend/apps/web/src/__tests__/reports-page-capability.component.test.tsx` (with a dashboard producer the list, one dashboard for `?report=` and the work report only for `view=work`; without one the work report for every address) and `backend-capabilities.unit.test.ts`.

## Capability O: Filters/date/timezone semantics

### UC-ANA-O01 Filter a report by board, person or space
- Capability: O, ANA-015 Filters/date/timezone semantics
- Actors and permission: report reader; space needs `ManageSpaces`; a person filter stays inside the boards the reader may read.
- Preconditions: report open.
- Input: board id, person id, space id, period.
- Output: figures narrowed; the filter shows in the export scope text.
- Main flow: 1. Choose a filter. 2. Client asks again. 3. Figures redraw.
- No-op / rejection / concurrency / retry: filters use Metric fields only; an impossible combination is rejected (ANA-filters rule).
- UI states: loading, empty, success, validation error.
- Rules: product section 29; ARREQ020.
- Acceptance: Given a board filter, When applied, Then figures equal that board's report. Given a space filter, When an admin applies it, Then only boards in that space count.
- Evidence: BE routes take `spaceId`, `assigneeId`, `weeks` · FE `work-report-api.ts`, `work-report-page.tsx`, `work-report-surface.tsx` (person select) · Design Final-Reports · Tests as H01, H03; `feature-availability.interaction.component.test.tsx` (person filter shown to a caller who may list members, hidden otherwise), mock e2e `dashboards.mock.e2e.spec.ts` "narrows to a person" · Real e2e `work-report.real.e2e.spec.ts` (board)
- State: DONE (2026-12-06). Lead decision (Part 4, revised): the person filter is part of the real-backend report. Built and proven: both report routes take `assigneeId` and narrow the figures to that person's items inside the boards the caller may read (Application `WorkReportQueryTests`: the board set is decided first and the filter never adds one; Integration `DashboardSharingAppRoleTests`: a person's work on a board the caller cannot read is not counted, for a member and an admin; `WorkReportFactsIntegrationTests`: the filter counts only that person's items among the boards passed). Screen: the work report page has a Person select beside the board, period and space filters; it lists the workspace members (a caller who may not list members has no person filter, the server decides what is counted) and sends `assigneeId`; the mock backend honours it.

### UC-ANA-O02 Time zone and week boundaries
- Capability: O, ANA-015
- Actors and permission: report reader.
- Preconditions: none.
- Input: none (display only in v1).
- Output: the report states that weeks start Monday 00:00 UTC.
- Main flow: the UI prints the zone next to the weekly chart.
- No-op / rejection / concurrency / retry: none.
- UI states: success.
- Rules: ANA013; ARREQ021; Lead decision in Part 4.
- Acceptance: Given the weekly chart, When shown, Then its label names UTC week starts.
- Evidence: BE `WorkReportDto.cs` (`WeekStart` Monday UTC), `backend/tests/Notrelix.Integration.Tests/Analytics/WorkReportFactsIntegrationTests.cs` (the week is the Monday 00:00 UTC) · FE `reports.copy.ts` (`widget.flow.unit`, `definitions.flow`), `work-report-surface.tsx` (`weekStarts`) · Design Final-Reports · Tests `dashboards.states.component.test.tsx` "names the UTC week start beside the weekly chart", `feature-availability.interaction.component.test.tsx` (the work report line) · Real e2e none
- State: DONE (2026-12-13). Both weekly charts name the zone: the work report prints "Weeks start on Monday at 00:00 UTC" under the figures, and the dashboard's finished-against-created chart carries "weeks start Monday 00:00 UTC" in its subtitle and its definition. The "GMT+7 Monday to Sunday" wording is gone from the real-backend widget. The Workspace week-start setting does not change report weeks in v1.

## Capability P: Freshness/staleness contract

### UC-ANA-P01 Show when figures were generated
- Capability: P, ANA-016 Freshness/staleness contract
- Actors and permission: report reader.
- Preconditions: a report response.
- Input: none.
- Output: `generatedAt` on every report, shown under the figures; later also source cutoff and lag.
- Main flow: the page shows the time next to the figures.
- No-op / rejection / concurrency / retry: transactional reports are current at `generatedAt`; projection reports add cutoff.
- UI states: success, stale.
- Rules: ANA014; ARREQ057 to ARREQ060.
- Acceptance: Given a report, When opened, Then `generatedAt` is visible and close to now.
- Evidence: BE `BoardReportDto.GeneratedAt`, `WorkspaceReportDto.GeneratedAt` · FE `work-report-surface.tsx` (verify display) · Design Final-Reports · Tests `WorkReportQueryTests` · Real e2e none
- State: DONE (2026-12-06). `generatedAt` is on both report DTOs and the page shows it ("Figures counted live at HH:mm UTC", `work-report:report`; mock e2e `work-report.mock.e2e.spec.ts` asserts the line; the real e2e asserts it too). Lead decision (Part 4): in v1 the figures are counted when the request is served, so the cutoff is `generatedAt` and the lag is zero; cutoff and lag fields come with the first projection-backed report (P02), which is not a contract change here.

### UC-ANA-P02 Degraded or unavailable is never shown as zero
- Capability: P, ANA-016
- Actors and permission: report reader.
- Preconditions: a projection is uninitialized, lagging or failed.
- Input: none.
- Output: the figure says unavailable or degraded with the reason; zero appears only when the source lane is healthy.
- Main flow: the response carries a status per figure; the UI picks the text.
- No-op / rejection / concurrency / retry: unauthorized is shown as denied, not zero.
- UI states: stale, degraded, unavailable, permission denied.
- Rules: ANA029, ANA014; ARREQ023.
- Acceptance: Given an uninitialized projection, When the report opens, Then the figure shows unavailable and not 0.
- Evidence: BE `DashboardWidgetFigures.ComputeAsync` (state `Unavailable`), `WidgetFiguresDto` · FE `dashboards-api.ts` (`widgetOf`), `report-widgets.tsx` (`UnavailableBody`) · Design Final-States · Tests `backend/tests/Notrelix.Application.Tests/Features/Analytics/DashboardWidgetFiguresTests.cs`, `apps/web/src/__tests__/dashboards-api.unit.test.ts`, `dashboards.states.component.test.tsx` · Real e2e none
- State: DONE (2026-12-13). Gap list closed: a state in the contract (`Ready`, `NoReadableBoards`, `Unavailable`), the server never turns a failed read into a number or fails the whole dashboard (the other widgets still draw), the widget says "could not be read just now" and not "not open to you", zero shows only for a ready source, unauthorized is still its own state. Every widget today counts live from Work Management, so there is no uninitialised projection to show yet; the first projection-backed widget reuses this state for a source that has not caught up.

### UC-ANA-P03 Recompute a stale widget
- Capability: P, ANA-016
- Actors and permission: dashboard viewer.
- Preconditions: widget is stale.
- Input: widget or dashboard id.
- Output: new figures and a new `generatedAt`.
- Main flow: 1. Viewer chooses refresh. 2. Server recomputes. 3. UI replaces the figure.
- No-op / rejection / concurrency / retry: repeated refresh inside a short window returns the cached result; read only.
- UI states: pending, success, error.
- Rules: product section 38; ARREQ058.
- Acceptance: Given a stale widget, When refreshed, Then its time moves forward.
- Evidence: BE `GetDashboardQueryHandler` counts every widget when it is read · FE `dashboards-api.ts` `refresh`, the reload button of the report page · Design Final-Reports · Tests `dashboards-api.unit.test.ts` "moves the data time forward when the dashboard is reloaded" · Real e2e none
- State: DONE (2026-12-13). Reload reads the dashboard again, so every widget is recomputed and its `generatedAt` and the page's data time move forward. No cache exists, so a repeated reload recomputes too.

## Capability Q: Export

### UC-ANA-Q01 Export a report to a file
- Capability: Q, ANA-017 Export
- Actors and permission: report reader; export is a protected action (Lead decision: needs the same report permission plus the export permission, name to be set with Governance).
- Preconditions: report open.
- Input: report id, format (CSV first), the current filters.
- Output: a file with the same figures and filters as the screen, `generatedAt`, and the metric version.
- Main flow: 1. User chooses Export. 2. Server recomputes with the caller's authorization. 3. File downloads.
- No-op / rejection / concurrency / retry: the file never includes rows the screen would hide; a retry with the same key returns the same artifact.
- UI states: pending, success, error, permission denied.
- Rules: ANA026; ARREQ097 to ARREQ104.
- Acceptance: Given a screen of 12 visible items, When exported, Then the file has the same 12 and no more.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/dashboards/{dashboardId}/export?format=csv` (`ExportDashboardEndpoint.cs`, `ExportDashboardQuery`; it opens the dashboard through the same handler as the screen, so it has the same `ViewWorkspace` access and the same NotFound), `DashboardCsv` (pure composer: one line per figure with widget, metric id and version, `generated_at`; formula guard; unavailable never 0; hidden boards flagged, not counted; 10 000 row cap) · FE `dashboards-api.ts` `startExport` (from Q02 on the page asks for the file as a background job and follows it; the synchronous route above stays for API clients), export dialog offers csv only on dashboards (`exportFormats`) · Design Final-Reports · Tests `ExportDashboardTests`, `dashboards-api.unit.test.ts`, `dashboards.states.component.test.tsx`, Integration `Analytics/DashboardExportIntegrationTests.cs` (creator downloads; a colleague on a private dashboard and an outsider are answered like a made-up id; another format is refused) · Real e2e none
- State: DONE (2026-12-12). v1 export needs the same access as opening the dashboard; `ExportReports` stays a follow-up (see Lane decisions). Gap list closed: no endpoint, no file composer, FE capability off, dialog copy promised a 7-day link.

### UC-ANA-Q02 Generate a large export in the background
- Capability: Q, ANA-017
- Actors and permission: report reader.
- Preconditions: result is above the synchronous limit.
- Input: as Q01.
- Output: a job that moves queued, running, completed, failed or expired; a download link for the owner only.
- Main flow: 1. Start job. 2. Poll or receive a notice. 3. Download.
- No-op / rejection / concurrency / retry: idempotent start by key; expired artifacts return a clear expired state; downloads re-check authorization.
- UI states: queued, running, completed, failed, expired.
- Rules: ANA026; product sections 102, 103; ARREQ100 to ARREQ104.
- Acceptance: Given a large report, When started, Then it completes into a link only the requester can use.
- Evidence: BE `DashboardExportJobEndpoints.cs` (`POST .../dashboards/{dashboardId}/exports` with Idempotency-Key, `GET .../exports/{exportId}`, `GET .../exports/{exportId}/content`), `StartDashboardExport.cs`, `GetDashboardExport.cs`, `GetDashboardExportContent.cs`, `DashboardOpener` (opens a dashboard for a named viewer, shared with the screen), `DashboardExportJobs.cs` (job rows on `ops.export_jobs`, job type `dashboard-csv`), `DashboardExportWorker.cs` (claim, build, expiry sweep, rebuild after a stopped worker) · FE `dashboards-api.ts` (`startExport`, `getExport`), the export dialog states queued, running, done, failed, expired · Design Final-Reports · Tests `DashboardExportJobTests.cs`, `backend/tests/Notrelix.Integration.Tests/Analytics/DashboardExportRunnerIntegrationTests.cs`, `Analytics/DashboardExportRecoveryTests.cs` and `Rls/DashboardExportJobAppRoleTests.cs` (run in CI, need Docker), `dashboards-api.unit.test.ts`, `dashboards.unit.test.ts` (mock backend) · Real e2e none
- State: DONE (2026-12-13). Any member who may open a dashboard starts a csv job; a retry under the same key returns the same job. A worker builds the file as the person who asked would see the dashboard (same opening as the screen, so never a board they may not read), stores it for 24 hours and the job moves queued, running, completed, or failed with a code (`no-access` when the person left or lost the dashboard). Only the requester reads the job or downloads the file, the download checks again that the person may still open the dashboard, and an expired file reads as expired and is deleted by the sweep. Proof on the application role: a member who is not the requester, a private dashboard, a person outside the Workspace and an expired file all answer like a made-up id.

### UC-ANA-Q03 Schedule a recurring report (enterprise baseline)
- Capability: Q, ANA-017
- Actors and permission: dashboard owner.
- Preconditions: Collaboration or Platform delivery exists.
- Input: report, cadence, recipients, format.
- Output: scheduled deliveries with a snapshot each time.
- Main flow: 1. Owner creates the schedule. 2. At the time, a snapshot is cut. 3. Each recipient receives a view filtered to what they may read.
- No-op / rejection / concurrency / retry: authorization is re-checked at send time; a removed recipient is skipped; a failed delivery retries by key.
- UI states: success, validation error, permission denied.
- Rules: product section 75; ANA015.
- Acceptance: Given a weekly schedule, When a recipient loses board access, Then the next report omits that board.
- Evidence: BE `ReportScheduleEndpoints.cs` (`POST/GET .../dashboards/{dashboardId}/schedules`, `DELETE .../schedules/{scheduleId}`), `CreateReportSchedule.cs`, `DeleteReportSchedule.cs`, `ListReportSchedules.cs`, domain `ReportSchedule`/`ReportCadences`, table `reporting.report_schedules` (migration `AddReportSchedules`, RLS in 008 and the fast path in 031), `DashboardExportRunner.QueueDueSchedulesAsync` and `NotifyScheduledFile` in `DashboardExportWorker.cs` (the same hosted loop as the file export, so no new worker) · FE `dashboards-api.ts` (`createSchedule`, `listSchedules`, `deleteSchedule`), mock handlers on the mock clock; no screen (see Lane decisions) · Design none · Tests `ReportScheduleTests` (cadence slots, distinct and bounded recipients, a long stop replays no slot), `ReportScheduleCommandTests`, Integration `Analytics/ReportScheduleRunnerIntegrationTests.cs` (a due weekly schedule queues one file per recipient and moves to the next Monday, the same slot never queues a second file, a built file ends with one Inbox notice for its recipient, a recipient who left is skipped with no file and no notice while the others still get theirs, a dashboard turned private reaches its owner only) and `Rls/ReportScheduleAppRoleTests.cs` (application role: owner only, outsider answered like a made-up workspace, recipients must be active members, private goes to the owner, five per dashboard, retry under one key returns the first schedule, deleting the dashboard removes its schedules), mock `dashboards.unit.test.ts` · Real e2e none
- State: DONE (2026-12-14). The owner of a dashboard schedules it daily, weekly (Monday) or monthly (the 1st) at 06:00 UTC for 1 to 20 active members. At each slot the worker queues one file job per recipient, asked for by that recipient, so the file is cut by the same opening of the dashboard as that person's screen and never holds a board they may no longer read; a recipient who left the Workspace or lost the dashboard is skipped (the job ends `no-access`, no file, no notice). A finished file ends with one Inbox notice that opens the dashboard and keeps the file for 24 hours. The job id is made from the schedule, the slot and the recipient, so a retry of a slot never makes a second file; a long stop replays no missed slot. Email is not sent (no mail provider). The owner schedules through the API; the screen for it waits for a drawn Final-Reports board.

## Capability R: Authorization/visibility

### UC-ANA-R01 See only figures from boards I may read
- Capability: R, ANA-018 Authorization/visibility
- Actors and permission: workspace member or guest.
- Preconditions: Governance visibility available.
- Input: any report request.
- Output: figures computed over visible boards only.
- Main flow: handler asks `IResourceVisibility.VisibleBoardIdsAsync` before aggregating.
- No-op / rejection / concurrency / retry: invisible board gives NotFound identical to missing.
- UI states: permission denied, empty.
- Rules: ANA008, ANA023; ARREQ049 to ARREQ056.
- Acceptance: Given a board hidden from Bob, When Bob opens the workspace report, Then it is not counted; When Bob asks for it by id, Then NotFound.
- Evidence: BE `GetBoardReport.cs`, `GetWorkspaceReport.cs` · FE `work-report-page.tsx` · Design Final-States · Tests `WorkReportQueryTests` (`A_board_the_caller_cannot_read_is_not_found`, `...exactly_the_readable_boards`), Integration `Rls/AnalyticsReportVisibilityAppRoleTests.cs` (a member and a Guest on the application role: a Private Board is not counted and its report is refused like a made-up id; a Guest with no share reads an empty report; a share given afterwards shows on the next request; the creator still reads it) and `Rls/AnalyticsReportNonMemberDisclosureTests.cs` (another account and a same-account outsider) · Real e2e `work-report.real.e2e.spec.ts`
- State: DONE (2026-12-06). The restricted-member and Guest cases are proven over HTTP on the application role (`AnalyticsReportVisibilityAppRoleTests`, ran and passed locally 2026-12-06), and a cross-tenant caller is answered like a made-up id (`AnalyticsReportNonMemberDisclosureTests`); a real browser e2e for them is not required.

### UC-ANA-R02 Grouping by person respects confidentiality
- Capability: R, ANA-018
- Actors and permission: report reader.
- Preconditions: a figure grouped by a person.
- Input: none.
- Output: person rows only for people whose items the viewer can read.
- Main flow: aggregation runs after visibility filtering.
- No-op / rejection / concurrency / retry: Lead decision: no small-group suppression inside one workspace in v1.
- UI states: success.
- Rules: ANA023; product section 67.
- Acceptance: Given Ann has items only on a hidden board, When Bob opens by assignee, Then Ann is absent.
- Evidence: BE aggregation in Work Management `IWorkReportFacts` (`WorkReportFactsService.ReportItems` keeps only the boards the handler passes) · FE n/a · Design none · Tests `WorkReportFactsIntegrationTests.A_person_whose_items_are_only_on_a_board_not_passed_is_absent_from_the_assignee_rows` (failed with the board guard removed, passes with it) · Real e2e none
- State: DONE (2026-12-12). The hidden-assignee case is proved on a real database; the handlers pass only boards the caller may read (R01).

### UC-ANA-R03 Derived data stays inside its tenant
- Capability: R, ANA-018
- Actors and permission: system.
- Preconditions: RLS on reporting tables.
- Input: any projection or report query.
- Output: results of one account and workspace only.
- Main flow: request context sets the tenant; RLS enforces it.
- No-op / rejection / concurrency / retry: a missing tenant context fails closed.
- UI states: none.
- Rules: ANA007, ANA024; ARREQ052; platform-and-messaging tenant context.
- Acceptance: Given rows in two tenants, When tenant A queries, Then no row of B appears.
- Evidence: BE RLS policies for dashboards, widgets, sources, snapshots, placements · FE n/a · Design n/a · Tests `WorkspaceScopes_StayIsolated`, `Rebuild_WorkspaceIsolation_...`, `GetWorkspacePlacements_ReadsBoundedCursorPages_AndOnlyBoardsTheCallerMayRead` (C02), `backend/tests/Notrelix.Integration.Tests/Rls/AnalyticsReportNonMemberDisclosureTests.cs` (board and workspace report, another account and a same-account outsider), `AnalyticsReportVisibilityAppRoleTests.cs` · Real e2e `workspace-isolation.real.e2e.spec.ts` (not report specific)
- State: DONE (2026-12-06). The two report read endpoints answer a foreign or unrelated caller with the same status as a made-up id (status compared, never hard-coded), and the placement read (C02) returns only its workspace's rows. The Integration classes `AnalyticsReportNonMemberDisclosureTests`, `AnalyticsReportVisibilityAppRoleTests` and `WorkspacePlacementProjectionIntegrationTests` ran locally against Postgres on 2026-12-06 and passed.

### UC-ANA-R04 Cache keys carry tenant, metric version and audience
- Capability: R, ANA-018
- Actors and permission: system.
- Preconditions: a cache is added to reports.
- Input: tenant, metric id and version, filters, period, audience.
- Output: a key that cannot cross tenant or audience.
- Main flow: key builder composes all parts; shared entries only for audience-safe aggregates.
- No-op / rejection / concurrency / retry: a key without tenant is refused.
- UI states: none.
- Rules: ANA025; product section 72.
- Acceptance: Given two members with different visible boards, When both open the report, Then neither receives the other's cached figures.
- Evidence: BE `backend/src/Notrelix.Domain/Analytics/Reports/ReportCacheKey.cs` (no report cache exists yet) · FE query keys follow `workspaceQueryKey` · Design n/a · Tests `ReportCacheKeyTests.cs` · Real e2e none
- State: DONE (2026-12-12). `ReportCacheKey.Create` is the one way to name a cached figure: account, workspace, Metric id and version, filters, period and audience are all required and escaped, so two audiences or tenants never share a key. A future cache must store under `ToStoreKey()`.

## Capability S: Retention/data lifecycle

### UC-ANA-S01 Capture a reporting snapshot
- Capability: S, ANA-019 Retention/data lifecycle
- Actors and permission: system (scheduled report, export).
- Preconditions: Metric version and source cutoff known.
- Input: type, payload, schema version, cutoff, metric version.
- Output: an immutable snapshot with lineage.
- Main flow: 1. Job runs the Metric. 2. Stores payload with schema version.
- No-op / rejection / concurrency / retry: the same key and cutoff stores once; payload must be a JSON object.
- UI states: none.
- Rules: ANA015, ANA016; ARREQ065 to ARREQ072.
- Acceptance: Given a capture, When read later, Then payload and cutoff are identical.
- Evidence: BE `backend/src/Notrelix.Domain/Analytics/Snapshots/ReportingSnapshot.cs`, `ReportSnapshotLineage.cs`, `backend/src/Notrelix.Application/Features/Analytics/Snapshots/Commands/CaptureDashboardSnapshots/CaptureDashboardSnapshots.cs` · FE none · Design n/a · Tests `ReportingSnapshotTests.cs`, `ReportingSnapshotPersistenceTests.cs`, `CaptureDashboardSnapshotsCommandTests.cs` · Real e2e none
- State: DONE (2026-12-13). A snapshot now records its lineage (the widget counted, the Metric id and version, the source cutoff) and a unique index stores one snapshot per widget, Metric version and cutoff. `CaptureDashboardSnapshotsCommand` is the producer: it counts each widget of an owned dashboard for the owner and stores one snapshot per widget; the same cutoff slot stores nothing new, and a widget with no readable board is skipped, never stored as zero. Rows from before lineage was recorded keep null lineage.

### UC-ANA-S02 Read a historical snapshot by schema version
- Capability: S, ANA-019
- Actors and permission: the owner of the dashboard it was made from.
- Preconditions: snapshot retained.
- Input: snapshot id.
- Output: the payload read with its original schema; a notice if Metric version differs from today.
- Main flow: reader chooses the deserializer by schema version.
- No-op / rejection / concurrency / retry: an unknown schema version fails with a clear error, never a guess.
- UI states: loading, success, expired, permission denied.
- Rules: ANA016, ANA028, ANA038.
- Acceptance: Given a v1 snapshot, When read after v2 ships, Then it renders as v1.
- Evidence: BE `DashboardSnapshotEndpoints.cs` (`POST/GET .../dashboards/{dashboardId}/snapshots`, `GET .../snapshots/{snapshotId}`), `ListDashboardSnapshots.cs`, `GetDashboardSnapshot.cs`, `DashboardWidgetSnapshot.cs` (one reader and one private shape per schema version) · FE `dashboards-api.ts` (`captureSnapshots`, `listSnapshots`, `getSnapshot`), mock `dashboard-snapshots.handlers.ts` · Design none · Tests `DashboardWidgetSnapshotTests` (a schema 1 row reads as schema 1, an unknown schema or type is refused), `DashboardSnapshotAppRoleTests` on the application role (owner only even when shared, another account and a made-up id alike, a schema 1 row beside schema 2, 422 for an unknown schema, a board the owner lost hides the figures, a repeat stores once, paging) · Real e2e none
- State: DONE (2026-12-24). The dashboard owner keeps the figures of every widget with one call, lists the snapshots and reads one with the schema it was stored with; `MetricVersionChanged` says when the Metric means something else today. An expired snapshot answers like a made-up id. No screen: it waits for a drawn board, accepted as for J01, I01 and Q03, with client functions and mock handlers in place.

### UC-ANA-S03 Purge snapshots by retention and privacy
- Capability: S, ANA-019
- Actors and permission: system, with operator override.
- Preconditions: retention policy set.
- Input: policy, age, privacy request.
- Output: expired snapshots and artifacts deleted; source data untouched.
- Main flow: a job purges by policy; counts are logged.
- No-op / rejection / concurrency / retry: purge twice is a no-op; legal hold blocks (Part 4).
- UI states: expired.
- Rules: ANA033; product sections 44, 93, 107.
- Acceptance: Given a snapshot older than the policy, When the job runs, Then it is gone and boards are unchanged.
- Evidence: BE `backend/src/Notrelix.Infrastructure/BackgroundJobs/ReportingSnapshotRetention.cs` (options `Analytics:Snapshots:Retention`, validator, sweeper, hosted service), `backend/docs/operations/configuration-and-runtime.md` · FE none · Design n/a · Tests `ReportingSnapshotRetentionIntegrationTests.cs` (worker connection of the real database: snapshots of two workspaces past 400 days removed, a younger one kept, Boards untouched, a second pass removes nothing, a retention under 30 days is refused at start) · Real e2e none
- State: DONE (2026-12-14). The sweep deletes only `reporting.reporting_snapshots` rows captured before the cutoff; dashboards and source data are never touched. A privacy request that deletes a workspace already removes its snapshots through the deleted-workspace purge (every table keyed by `workspace_id`). The operator override is configuration: `Enabled` false is the hold, `Retention` is tunable above 30 days. A per-workspace legal hold waits for a Governance hold concept, which no use case defines yet.

### UC-ANA-S04 Handle deletion of a source
- Capability: S, ANA-019
- Actors and permission: system.
- Preconditions: a board or item is deleted or anonymized.
- Input: the deletion event.
- Output: live figures recompute without it; retained snapshots follow the explicit policy.
- Main flow: projection removes the row; no SQL cascade from source tables.
- No-op / rejection / concurrency / retry: duplicate delete event is a no-op.
- UI states: none.
- Rules: ANA017, ANA038; ARREQ013.
- Acceptance: Given a deleted board, When the report opens, Then it is not counted; the old snapshot still shows its recorded figures with a note.
- Evidence: BE `GetDashboardSnapshot.cs` (`SourceDeleted`, `SourcesNotRecorded`), `DashboardWidgetSnapshot.cs` (schema 2 records the counted boards), the readable-board rule of every live figure, the placement facts of A02 · FE n/a · Design n/a · Tests `DashboardSnapshotAppRoleTests.ADeletedBoard_LeavesTheLiveFigures_AndTheOldSnapshotKeepsItsOwnWithANote` (dashboard, work report and item count drop the board; the snapshot keeps every figure) and `NoForeignKeyCarriesADeletionFromASourceIntoAnalytics`, `AnalyticsPlacementLiveFactsAppRoleTests` (a deleted and a restored item), `WorkItemPlacementFactsIntegrationTests` (a repeated deletion) · Real e2e none
- State: DONE (2026-12-24). The policy is decided (Lane decisions). A deleted board is noted; a single deleted item is not, because a snapshot holds totals and not items. No real end-to-end run: it is a system rule with no screen, accepted under the 2026-11-19 coordinator DoD as for F01, F02 and S03.

## Capability T: Performance/storage strategy

### UC-ANA-T01 A report stays bounded on a large workspace
- Capability: T, ANA-020 Performance/storage strategy
- Actors and permission: workspace member.
- Preconditions: a workspace with many boards and items.
- Input: report request.
- Output: figures from pre-aggregated or indexed queries; no item is loaded; weeks capped at 26.
- Main flow: Work Management runs one aggregate over visible board ids.
- No-op / rejection / concurrency / retry: board id list is bounded by what the caller sees; a timeout returns an error, not a partial figure.
- UI states: loading, error.
- Rules: ANA021; ARREQ105 to ARREQ112.
- Acceptance: Given 10 000 items, When the report opens, Then it answers within the agreed budget (Part 4).
- Evidence: BE `WorkReportFactsService.cs` (every measure is one aggregate query), `WorkReportPeriod.MaxWeeks`, `054_item_value_read_fast_path.sql` · FE `work-report-surface.tsx` (H01) · Design n/a · Tests `WorkReportScaleIntegrationTests` (10 000 items on 200 boards beside a workspace of 30 000 items, over HTTP on the application role: right totals, the same number of queries as a workspace with 8 items, no read wider than the status options; it writes the times and does not assert them), `TenantPolicyFastPathRlsTests.TheReadPolicyOfAParentScopedTableAgreesWithTheOriginalFunctionOnTheParentRowForRow`, `WorkReportFactsIntegrationTests` · Real e2e `work-report.real.e2e.spec.ts` (the report of H01, at seed size)
- State: DONE (2026-12-24). Measured at the agreed size over HTTP on the application role, 40 requests each, on a busy development machine: workspace report p95 516 ms (7 295 ms before the policy change), one person p95 727 ms (2 301 ms before), one board p95 125 ms, the item count of H05 p95 62 ms. Screen states and the real end-to-end run are those of H01, which draws the same report (`work-report.real.e2e.spec.ts`).

## Capability U: Observability

### UC-ANA-U01 Operator sees projection lag and failures
- Capability: U, ANA-021 Observability
- Actors and permission: platform operator.
- Preconditions: none; the state is read from the delivery records.
- Input: none.
- Output: per projection: a state (Current, Lagging, Drifted, Stalled), the age of the oldest fact it has not applied, per fact how many wait, are dead-lettered, were sent but not applied or were discarded, when it last applied one, and the last reconcile (V01).
- Main flow: 1. The operator opens Projections in the console. 2. The operator login calls two owner-defined functions that count over the outbox and the dedup records. 3. A dead-lettered count links to Dead letters, where the operator settles it (UC-PLT-H05).
- No-op / rejection / concurrency / retry: read only. No workspace, person, payload or figure is returned; the operator login gains no table privilege. Facts older than 7 days are not searched.
- UI states: loading, error, success; a projection with nothing outstanding says so.
- Rules: ANA035; ARREQ109 to ARREQ112.
- Acceptance: Given a stalled consumer, When the oldest fact it has not applied is older than 5 minutes, Then the projection is Lagging, and after 1 hour, or at once for a dead letter, Stalled. Given the consumer catches up, Then it is Current again.
- Evidence: BE `GET /operator/v1/analytics/projections`, `OperatorProjectionHealth.cs`, `053_analytics_projection_health.sql`, `AnalyticsProjections.cs` · FE `frontend/apps/operator/src/screens/projections.tsx` · Design no artboard, built from the console components · Tests `OperatorProjectionHealthIntegrationTests` (stopped consumer, waiting fact, dead letter and discard, drift, no table privilege and no tenant data) · Real e2e `analytics-projections.real.e2e.spec.ts` (as in A02)
- State: DONE (2026-12-24). A fact older than 7 days is outside the lag; a dead letter that old is still on the Dead letters screen.

## Capability V: Data quality/reconciliation

### UC-ANA-V01 Reconcile a projection with its source
- Capability: V, ANA-022 Data quality/reconciliation
- Actors and permission: the worker for every workspace, the platform operator who reads the totals, and a workspace Owner or Admin (`ManageWorkspaceSettings`) for one workspace.
- Preconditions: the producer is readable.
- Input: none for the daily pass; a workspace id for the route.
- Output: counts of missing, extra and stale rows, and for one workspace the rows by name (at most 100, only on boards the caller may read).
- Main flow: 1. Once a day the worker compares each workspace with its boards, one transaction per workspace, and stores the totals. 2. The operator sees them under Projections. 3. The workspace route names the rows. 4. Repair is separate: the rebuild of F01 for one workspace, or the setting `Analytics:Projections:Reconcile:Repair` for all.
- No-op / rejection / concurrency / retry: a comparison changes nothing. An item that changed in the last 5 minutes is counted as settling, not as drift. A workspace that cannot be read is counted and does not stop the others.
- UI states: the operator screen of U01; no workspace screen until a board is drawn.
- Rules: ANA019; ARREQ109.
- Acceptance: Given one missing row, one row of a deleted item and one in the wrong group, When reconciled, Then the report names each with its kind and nothing changes. Given a rebuild, Then the next report is clean.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/work-placements/drift` (`GetPlacementDrift.cs`), `PlacementReconciliation.cs`, `backend/docs/operations/configuration-and-runtime.md` · FE the last comparison on `projections.tsx` · Design n/a · Tests `PlacementReconciliationIntegrationTests` (worker and application logins: report only, repair, settling, due, one failing workspace, names per readable board, member and other account refused) · Real e2e `analytics-projections.real.e2e.spec.ts` (as in A02)
- State: DONE (2026-12-24). Rows written before this change can already differ; the first run with `Repair` on puts them right (see Lane decisions).

## Capability W: Migration/versioning

### UC-ANA-W01 Publish a breaking Metric version
- Capability: W, ANA-023 Migration/versioning
- Actors and permission: Analytics team.
- Preconditions: Metric v1 in use.
- Input: new version with changed meaning.
- Output: v2 beside v1; widgets stay on v1 until moved; charts that span versions show a comparability notice.
- Main flow: publish; notify owners; migrate widgets; retire v1 later.
- No-op / rejection / concurrency / retry: a meaning change without a new version is rejected.
- UI states: notice.
- Rules: ANA003, ANA028; ARREQ024, ARREQ113 to ARREQ120.
- Acceptance: Given v2, When a widget still uses v1, Then it keeps its numbers and shows the version.
- Evidence: BE `MetricRegistry` (v2 registers beside v1, a changed meaning at v1 is refused, `Latest()` names the newest), `WidgetConfigSchema`/`WidgetConfigValidator` (a widget config may name `metricVersion`, which must be a released version of its kind's Metric), `DashboardWidgetDto.Metric` (`Id`, `Version`, `LatestVersion`) · FE `ReportWidgetBody` shows the version under the figure and the not-comparable notice when `Version < LatestVersion`; the add dialog pins the catalog version · Design none · Tests `MetricRegistryTests`, `WidgetConfigSchemaTests` (widget stays on v1 while v2 is released; unreleased version refused, red then green with the check removed), `dashboards.states.component.test.tsx`, `dashboards-api.unit.test.ts`, mock `dashboards.unit.test.ts` · Real e2e none
- State: DONE (2026-12-12). Only v1 of each Metric is released today; the machinery and the notice are proved against a registry holding v1 and v2.

### UC-ANA-W02 Migrate widget config and snapshot payload versions
- Capability: W, ANA-023
- Actors and permission: system migration.
- Preconditions: schema version bump.
- Input: stored config and payload rows.
- Output: rows readable under the new schema; old versions still readable.
- Main flow: expand, backfill, contract.
- No-op / rejection / concurrency / retry: idempotent; no destructive drop before consumers migrate.
- UI states: none.
- Rules: ANA016; ARREQ113.
- Acceptance: Given mixed v1 and v2 rows, When read, Then both load.
- Evidence: BE `WidgetConfigSchema.Read` (schema 1 has no `schemaVersion` and reads as Metric version 1; schema 2 names it; reading is idempotent and never rewrites a stored row), `DashboardWidgetSnapshot.Read` (a snapshot payload is read by the schema it was written under; an unknown schema fails with a clear error) · FE n/a · Design n/a · Tests `WidgetConfigSchemaTests` (mixed schema 1 and 2 rows both load, unknown schema fails), `DashboardWidgetSnapshotTests` (the same for snapshots), `ReportingSnapshotPayloadTests.cs` · Real e2e none
- State: DONE (2026-12-12). No stored value is rewritten, so there is no destructive step; the dashboard read answers every widget in the current schema.

### UC-ANA-W03 Retire the duplicate widget vocabulary
- Capability: W, ANA-023
- Actors and permission: Analytics team.
- Preconditions: two enums coexist.
- Input: code change.
- Output: one canonical widget type list (`Widgets.WidgetType`, four kinds); the other removed.
- Main flow: map, migrate stored values, delete the duplicate.
- No-op / rejection / concurrency / retry: stored rows must map without loss.
- UI states: none.
- Rules: ARREQ046, ARREQ116; `AR-GAP-05`.
- Acceptance: Given stored widgets of both vocabularies, When migrated, Then all map to one type.
- Evidence: BE `Widgets/WidgetType.cs`, `Dashboards/WidgetConfigValidator.cs` · FE `reports-models.ts` (`DRAWN_AS`, `DASHBOARD_WIDGET_KINDS`), `dashboards-api.ts` · Design n/a · Tests `WidgetConfigValidatorTests.cs`, `dashboards-api.unit.test.ts` (each kind drawn) · Real e2e none
- State: DONE (2026-12-06). `DashboardWidgetType` is deleted and `Widgets.WidgetType` is the one list (Lead decision, Part 4). No stored-value migration is needed in the dev-only data: no endpoint could add a widget before this change. The frontend maps each of the four kinds to one drawing (`DRAWN_AS`) and both backends serve only those four; the mock builder's other kinds are retired with it.

## Capability X: Hardening

### UC-ANA-X01 A live number updates and recovers from a gap
- Capability: X, ANA-024 Hardening
- Actors and permission: dashboard viewer.
- Preconditions: realtime gateway connected.
- Input: realtime notice for a Metric or dashboard.
- Output: the widget refetches; a missed or duplicate notice never leaves a wrong number.
- Main flow: notice arrives; client invalidates the query; REST is authoritative.
- No-op / rejection / concurrency / retry: gap triggers refetch (see [platform-foundation](platform-foundation.md) UC-PLT-I04).
- UI states: live, stale, reconnecting.
- Rules: ANA036; ARREQ062 to ARREQ064.
- Acceptance: Given a missed notice, When the stream gap is detected, Then the widget refetches and shows the current number.
- Evidence: BE none (no notice of its own) · FE `workspace-recovery-policy.ts` (every report query is under the `["workspace", id]` prefix), `reports.tsx` (the existing connection notice) · Design none drawn for this screen; the notice is the board's · Tests `realtime-invalidation.integration.test.ts` (report, drill-down, list and work report read again after a missed notice and after a resubscription), `reports-page-capability.component.test.tsx` · Real e2e none
- State: DONE (2026-12-29), version one: recovery by reading again after a gap or a reconnect. No server notice says that a figure changed, so an open report does not move when a board item changes; a gap is seen only when a later notice of the workspace stream arrives, or on reconnect.

### UC-ANA-X02 Cross-tenant administrative analytics
- Capability: X, ANA-024
- Actors and permission: platform operator (the operator principal of 2026-10-31: own sign-in and database login). No tenant token reads it.
- Preconditions: an operator session; the daily usage rollup (G02).
- Input: none. There is no date range or filter.
- Output: one row per completed week (Monday, UTC) and metric over the last 26 weeks: week start, metric, total, number of tenants (accounts). Metrics: new members, boards, items, pages and comments created, attachments added. A week and metric with fewer than 5 contributing tenants has no row, and there is no total across weeks or metrics.
- Main flow: `GET /operator/v1/analytics/usage` writes the audit entry, then reads the owner-defined function that holds the 5-tenant floor.
- No-op / rejection / concurrency / retry: must never reach ordinary users or shared caches (`Cache-Control: no-store`). If the audit entry cannot be stored, nothing is returned.
- UI states: none; the operator API only. A console screen needs a drawn board.
- Rules: ANA024; product sections 68, 69.
- Acceptance: Given the decision is made, When an operator runs it, Then it is audited and invisible to workspace users.
- Evidence: BE `OperatorUsageTotals`, `058_operator_usage_totals.sql` · FE none · Design none · Tests `OperatorUsageTotalsIntegrationTests` (operator and application logins) · Real e2e none
- State: DONE (2026-12-29). Back end only. Limits: a late or replayed fact can change a week already read, and the floor does not guard against one tenant being most of a total.

# 4. Product decisions applied

- Product decision (owner, 2026-10-26): a dashboard is an Analytics surface, not a Work Management view. Used by M01 to M10.
- Product decision (owner, 2026-10-26): mobile Reports are read-only. Used by N01 and N02: mobile offers no builder or export action.
- Lead decision (2026-10-30): any workspace member may create and own a private dashboard; making it workspace-visible needs a manage permission set with Governance; `Public` stays unreachable (M03, M09).
- Lead decision (2026-10-30): deleting a dashboard is final for its configuration; snapshots follow retention, never the dashboard (M05, S03).
- Lead decision (2026-10-30): archived dashboards may be restored by their owner or a workspace admin (M05).
- Lead decision (2026-10-30): reports state their time zone; v1 is UTC with Monday week starts, and a workspace time zone is a later Metric version (O02, W01).
- Lead decision (2026-10-30): no small-group suppression inside one workspace in v1, because per-person counts only cover boards the reader may already read; revisit for tenant-wide people analytics (R02).
- Lead decision (2026-10-30): the report permission is a Governance action separate from `ViewWorkspace`, named `ViewReports`, granted to every workspace member by default and removable per role; export needs `ExportReports` (R01, Q01).
- Lead decision (2026-10-30): the rebuild and backfill of projections run under a platform operator system principal and are audited; no workspace user can trigger them (F01, F02).
- Lead decision (2026-10-30): scheduled report delivery is owned by Collaboration (notification and email) and triggered by an Analytics job; Platform only supplies the job runtime (Q03).
- Lead decision (2026-10-30): the synchronous export limit is 10 000 rows; above it the export runs as a background job and its artifact expires after 7 days (Q01, Q02).
- Lead decision (2026-10-30): a report answers within 3 seconds at the 95th percentile for a workspace of 10 000 items and 200 boards (T01).
- Lead decision (2026-12-06): the placement projection read (`GET .../work-placements`) is a platform read model with no screen: no product surface needs a placement list, because the reports read Work Management aggregates (C02).
- Lead decision (2026-12-06, revised the same day): the work report has a person filter on the real backend (`assigneeId` on the board and workspace report routes). It narrows the figures to that person's items inside the boards the caller may read: the board set is decided first and the filter never adds a board, so a person's work on a board the caller cannot read is not counted. With the filter on, "Items by assignee" lists only that person. This replaces the earlier decision that cut the filter (O01, R02).
- Lead decision (2026-12-06): the work report states that weeks start on Monday at 00:00 UTC under the figures (H04, O02 text); the period is a fixed choice of 4, 8, 12 or 26 weeks, so the 1 to 26 validation error cannot be produced by the page and the server keeps refusing other values; offline is the error state with Try again; the space filter is shown when the workspace has department spaces, the server decides with `ManageSpaces`, and a refusal is drawn as the forbidden state, never a widened report (H01, H03, H04).
- Lead decision (2026-12-06): work report freshness in v1 is `generatedAt`: the figures are counted live when the request is served, so the cutoff is `generatedAt` and the lag is zero. The page says so under the figures. Source cutoff and lag fields arrive with the first projection-backed report (P01, P02).
- Lead decision (2026-12-06): the real-backend work report has no artboard of its own: it is built from the Final shell page head, card and box parts, so its design check is a layout proof at 1440, 1024 and 390 px with no sideways scroll and an axe pass, not a box diff (H01, H02, N01).
- Lead decision (2026-12-06): the dashboard grid width is fixed by the widget contract of M06; until then the server enforces only non-negative positions and positive sizes (M07).
- Lead decision (2026-12-06): dashboard rename, archive, restore and delete are the creator's alone in v1, the stricter answer; a workspace admin override needs the `ManageDashboards` action that arrives with workspace-visible dashboards (M09). This narrows the 2026-10-30 restore line for v1. Archived dashboards are not listed, there is no restore window, delete is final and writes no domain event because nothing consumes one (M01, M04, M05).
- Lead decision (2026-12-06, revised by the screens): the Reports address shows the dashboard list, and one dashboard for `?report=`, on both backends; the read-only work report is at `?view=work` and is linked from the list head. This replaces the earlier "work report is the whole page" line (N04).

- Lead decision (2026-12-06): v1 widget kinds are the four whose data the work report already computes: items by status, completed vs created per week, open items per assignee, overdue items list. They share one config contract, `{ scope: { boardIds?: uuid[], spaceIds?: uuid[] }, weeks: 4|8|12|26 }` (scope required but may be empty; at most 20 ids per list; unknown keys and values are 422 `Analytics_Dashboard_InvalidWidgetConfig`). The two vocabularies are merged into `Widgets.WidgetType`; `DashboardWidgetType` is removed (M06, W03).
- Lead decision (2026-12-06): "created per week" and the overdue list were not in the work report, so Work Management publishes two small extra measures for widgets only (`WidgetFactsAsync`): items created per week, and the 20 longest-overdue open items with the total. The work report itself is unchanged (M06).
- Lead decision (2026-12-06): every widget computes its figures for the viewer over the boards the viewer may read. A board or space the widget names that the viewer cannot read is left out and the widget says some boards are hidden, without any count of what is hidden; the viewer's copy of the config names only boards the viewer can read. A widget whose named boards are all unreadable shows no figure (state `NoReadableBoards`), never a zero. A workspace-wide widget names nothing, so it hides nothing (M02, M09, R01).
- Lead decision (2026-12-06): a widget may only name boards and spaces its owner can read; an unreadable one is answered like a made-up id (404) and nothing is saved (M06).
- Lead decision (2026-12-06): sharing has two levels, Private (owner) and Workspace (every member may open, never change). Making a dashboard Workspace-visible needs the new `ManageDashboards` action, held by Owner and Admin by default (2026-10-30 decision); going back to Private needs only ownership, so a demoted admin can always withdraw. `Public` stays unreachable (400). Rename, archive, restore, delete, add, move, remove and share stay the owner's alone; a member who is not the owner gets the NotFound of a made-up id. An archived dashboard is visible to its owner only (M09, M04, M05).
- Lead decision (2026-12-06): `OwnerUserId` is added to the dashboard with an expand-only migration (nullable column, back-filled from `created_by`; readers fall back to `created_by`). A shared dashboard stays visible when its owner loses `ManageDashboards`; the owner can make it private (M03, M09).
- Lead decision (2026-12-06): the dashboard grid has twelve columns; a widget must satisfy x + w at most 12 (`Analytics_Widget_ExceedsGridWidth`). This replaces the "bound comes from M06" line (M07).
- Lead decision (2026-12-06): archived dashboards are still not in the default list, but `GET .../dashboards?archived=true` lists the caller's own archived dashboards so one can be restored; another member's archived dashboard is never listed (M01, M05).
- Lead decision (2026-12-06, screens): the web screens use one adapter over the real routes on both backends; the mock backend serves the same `Analytics.Dashboards.*` routes, so mock and real agree. The mock builder's eight kinds map to the four: status to items by status, the weekly bars to completed vs created, workload to open items per assignee, the due table to overdue items; number, donut, progress and note have no counterpart and are retired with the builder (W03).
- Lead decision (2026-12-06, screens): a new dashboard is created with the locale's "untitled report" name and the owner renames it in place; the server needs a name and the screen does not ask before it opens. Widgets are added at once when the dialog is confirmed (no preview endpoint exists); move, resize and remove are saved with Save.
- Lead decision (2026-12-06, screens): the Workspace level is offered to a caller whose role is Owner or Admin and who still holds `ManageDashboards`; anyone else sees it disabled with the reason, and the server stays the authority (403).
- Lead decision (2026-12-06, screens): a widget with no status of its own counts as "to do" in the four-bar status widget so the bars add up to the total.

# 5. Canonical updates required

For `docs/product/analytics.md`:

- Add a section "Report permission": `ViewReports` is a Governance action, default granted to every workspace member; `ExportReports` is separate; a report never shows figures from a resource the viewer cannot read.
- Add a section "Dashboard ownership": a Dashboard has an explicit owner user; a member creates private dashboards; workspace visibility needs the manage permission; `Public` is not released; an owner or admin may archive, restore or delete.
- Add to "Time semantics": the v1 weekly report uses Monday 00:00 UTC and says so.
- Add to "Small-group privacy": no suppression threshold inside a single workspace in v1.
- Add to "Export": synchronous export up to 10 000 rows; larger exports run as jobs; artifacts expire after 7 days; downloads re-check authorization.
- Add to "Scheduled report": Collaboration owns delivery; an Analytics job cuts the snapshot.
- Add to "Current source alignment": the two report endpoints exist and are computed by Work Management aggregates; the Dashboard APIs do not exist.
- Add a performance budget line: 3 seconds at the 95th percentile at 10 000 items and 200 boards.

For `docs/product/governance.md`: register `ViewReports` and `ExportReports` in the permission table.

# 6. Not covered

| Product section | Reason |
|---|---|
| Sections 1 to 4 (mission, owns, does not own, language) | Context definition; no behaviour of its own. |
| Sections 5 to 7 (derived state, editing configuration, no hidden mutation) | Rules, exercised by M03 to M09 and N03. |
| Section 12 to 14 (source facts, source event versus query) | Reached through A01, A02. |
| Sections 22 to 23 (Dashboard Source) | Reached through M06 (source binding); Search and External sources stay unreachable by the spec. |
| Section 32 to 34 (time semantics, ranges) | O02 and H04. |
| Sections 47 to 56 (projection, rebuild, backfill, scale) | C01 to F02, T01. |
| Section 57 to 64 (per-source sections) | H01 to K01. |
| Section 76 to 84 (numbers, comparison, null) | P02, W01; no separate comparison use case is added until a comparison widget is specified. |
| Section 85 to 89 (actions, drill-down, compatibility) | N03, M06. |
| Sections 96 to 98 (search versus Analytics, operational telemetry) | Boundary statements; telemetry is in [platform-foundation](platform-foundation.md). |
| Sections 104 to 109 (data residency, PII, retention) | S01 to S04, R03; data residency has no use case because no region rule exists yet. |
| Sections 110 to 124 (alignment, change impact, checklists, testing, stop conditions) | Review aids, not behaviour. |

## Lane decisions

Decisions the Analytics lane made under the lead's delegation. One line each: date, use case, decision, reason.
- 2026-12-12 · UC-ANA-R04 · No report cache is added now; the cache key type is built and tested so any later cache must use it. · Nothing caches reports today, so a key type closes the rule without new infrastructure.
- 2026-12-12 · UC-ANA-B01 · The registry is code, not a database table, and the catalog holds four v1 Metrics, one per widget kind. · Metrics change with a reviewed code change and every figure today is one of the four widget kinds, so a table would add a write path nobody needs.
- 2026-12-12 · UC-ANA-B02 · A Work Management Metric is listed only when the caller can read at least one board. · The catalog must hide, not show empty, a Metric over data the caller cannot read, and board visibility is the one source rule that exists today.
- 2026-12-12 · UC-ANA-F01 · The "operator" who may rebuild is the workspace Owner or Admin (`ManageWorkspaceSettings`) and every run is audited; no platform-wide principal is added. · No platform principal exists, the rebuild touches one workspace of derived rows only, and an audited owner-level trigger gives the needed accountability without new identity infrastructure.
- 2026-12-12 · UC-ANA-Q01 · Export is a synchronous CSV download of one dashboard, built from the same opening of the dashboard as the screen, so it has the same `ViewWorkspace` access, the same NotFound and never a row the screen hides; `ExportReports` is not added and stays a follow-up. · The Governance catalog belongs to another lane, and reusing the dashboard read guarantees the file and the screen cannot disagree.
- 2026-12-12 · UC-ANA-Q01 · The file is one table with a line per figure and a `metric_version` column, the CSV is capped at 10 000 rows with a final `truncated` line, and `generated_at` is the time of the read, so only that column differs between two downloads of unchanged data. · A single flat table opens in any spreadsheet and the cap is the agreed synchronous limit.
- 2026-12-12 · UC-ANA-Q01 · The dialog offers csv only on dashboards, shows no 7-day or Inbox promise for a file that is not stored, and the file is made again at each click. · PDF has no renderer, and a copy line that promises a stored link would be false.
- 2026-12-12 · UC-ANA-Q02 · No background export job is built yet: a dashboard holds at most a few widgets whose lists the server already caps, so the synchronous path cannot pass the 10 000 row limit and a job runtime and artifact store would carry no traffic. Q02 stays DEFINED until a widget kind can return an unbounded list. (Superseded 2026-12-13: built and DONE; see the next entries.) · Building and securing a new job table and its row-level policy for a path nothing can reach is cost without a user.
- 2026-12-12 · UC-ANA-Q03 · Analytics owns the schedule and cuts the snapshot, Collaboration delivers an Inbox notice that carries a link and each recipient sees only what they may read at open time; no email is sent until a mail provider exists. Build after the snapshot lineage (S01). · Matches the 2026-10-30 lead decision on delivery and needs no credentials, but a schedule is only worth sending when a snapshot records which Metric version and cutoff it holds.
- 2026-12-12 · UC-ANA-F02 · Backfill is the same rebuild, one workspace per call, with the producer revision as the cutover rule and no separate cutoff or Metric-version input. · The projection is keyed by producer revision, so a source cutoff adds nothing the revision compare does not already guarantee, and an operator walks a set of workspaces by calling it for each.
- 2026-12-12 · UC-ANA-W01 · A widget config gains `schemaVersion` 2 and `metricVersion`; a widget without it stays on version 1, and a new widget pins the newest version the catalog offers. · A widget must keep its numbers when a breaking version ships, so the version has to live in the config the owner saved, not be looked up at read time.
- 2026-12-12 · UC-ANA-W02 · The dashboard read returns every config in the current schema and no stored row is rewritten. · Readers converge on one shape without a destructive migration, and old rows stay readable until every consumer has moved.
- 2026-12-13 · UC-ANA-S01 · The producer is a command the dashboard owner (or a schedule acting for the owner, Q03) calls with a cutoff slot; it has no HTTP route yet, and the snapshot is counted for the owner's readable boards only. · A snapshot of a figure belongs to one audience, so only the owner may cut it; the route and the schedule come with the UCs that need them (S02, Q03).
- 2026-12-13 · UC-ANA-S01 · A snapshot is one widget's figure, not a whole dashboard, and its identity is the widget, the pinned Metric version and the cutoff. · Lineage names one Metric, and a dashboard mixes Metrics, so the widget is the smallest unit that has exactly one Metric version and one cutoff.
- 2026-12-13 · UC-ANA-S01 · A Live Metric is counted when the slot is captured: the cutoff is the slot the caller names (never in the future) and `CapturedAt` says when it was counted; a Projected Metric will use the projection watermark when one exists. · A live source cannot be counted as of a past instant, so the record says both what was asked and when it was counted.
- 2026-12-13 · UC-ANA-N02 · Dashboards have no filter bar. A widget's saved scope (boards, spaces, weeks) is its filter, edited in the widget dialog; the person filter stays on the work report (O01). The mock builder's board, time and person bar is retired. · The server interprets only the saved config (ANA-032), a viewer-side filter would need a second contract on every widget kind for no use case that asks for it.
- 2026-12-13 · UC-ANA-N02 · A starting layout is three or two widgets of the four kinds over every readable board, eight weeks, added by the page one at a time; a failure midway keeps the widgets already added and the page says the layout was not applied. · A layout is only a shortcut over the add route, so it needs no new server command and every widget keeps its own validation and version check.
- 2026-12-13 · UC-ANA-N02 · Reload re-reads the dashboard; no server-side recompute. · Every figure is counted live when the dashboard is read, so a second read is the recompute; P03 stays for the day a cache exists.
- 2026-12-13 · UC-ANA-N03 · Only the open-items-per-person widget has an item list, one row at a time (a person, or the unassigned row); any other widget kind answers 404 like an unknown widget. The list holds the 50 earliest due items with the total beside it, covers only boards the viewer may read, and says that some boards are hidden without counting them. · It is the one widget whose figure is a list of people, the cap keeps a read bounded, and a count of hidden items would leak what the viewer may not read (ANA-031).
- 2026-12-13 · UC-ANA-P02 · The failed state is one word, `Unavailable`, and has no reason code or retry hint in the contract. The widget names no cause; the page offers Reload. · A cause (timeout, source down) is operator detail, not a reader decision, and a code the page cannot act on would only invite wording that sounds like a number.
- 2026-12-13 · UC-ANA-P02 · A widget that fails to read is isolated: the dashboard still answers 200 with the other widgets, and the failure is logged as a warning with the widget type and workspace, no content. · One bad source should not blank a dashboard the reader can partly use, and an error page would be a worse answer than a stated gap.
- 2026-12-13 · UC-ANA-G01 · Until Governance defines a report permission, the overview needs `ManageWorkspaceSettings` (owner and admin) and anyone else gets NotFound; v1 counts live from the producing contexts' facts, not from a projection. · It is the permission already used for the rebuild (F01) and every source fact exists live, so no new table or permission is needed to ship it.
- 2026-12-13 · UC-ANA-G01 · The overview needs a drawn board before it is built; pages are counted once Documents publishes the I01 fact, and the first release may show members and boards only with a note that pages are coming. · The Final-Reports board covers only the four shipped widget kinds, and the owner rule is that a screen matches a drawn board.
- 2026-12-13 · UC-ANA-G02 · The rollup is back-end only: a named list of outbox events fills `workspace_usage_daily` and `feature_usage_daily`, and no screen reads it until G01 or K01 needs it. · The acceptance asks for a named producer, not a viewer, and Billing meters stay out of it (section 64).
- 2026-12-13 · UC-ANA-I01 and UC-ANA-I02 and UC-ANA-J01 and UC-ANA-J02 · Each report counts only what the viewer may read (I) or needs the admin permission (J) and carries no page text, comment text, payload or secret; each waits for its producing context to publish a counts-only fact. · Reports must never become a side door to content (rules R01, R03).
- 2026-12-29 · UC-ANA-K01 · The report reads Billing capability facts under `ViewBilling` as it is evaluated today. Its trend is members added per week from the usage rollup, labelled as joins. · No history of seats in use exists, and keeping one would need a new snapshot store; joins are recorded already and are not presented as seats.
- 2026-12-13 · UC-ANA-X01 and UC-ANA-X02 · Both stay DEFINED until platform-foundation ships a gap-aware realtime channel (UC-PLT-I04) and an operator principal. · Analytics cannot define either platform primitive itself.
- 2026-12-29 · UC-ANA-X02 · The read is weekly totals per metric over completed weeks, with no input, and the 5-tenant floor is applied per week and metric inside the database function. · A date range, a second granularity or a grand total would let a hidden bucket be worked out by subtraction.
- 2026-12-13 · UC-ANA-P03 · Recompute is a reload of the dashboard read; there is no per-widget recompute route and no result cache, so a repeat inside a short window recomputes. · Every figure is counted live on each read (R04 key is ready for a cache), so a second route would return the same thing as the read.
- 2026-12-29 · UC-ANA-X01 · Version one is recovery by refetch after a gap or a reconnect; no server notice is sent when a metric changes. The reports page shows the connection notice the board already has. · Every figure is counted live on read, so reading again is correct by construction; a change notice needs producers in every source context.
- 2026-12-13 · UC-ANA-Q02 · The export dialog always asks for the file as a background job and the synchronous download route stays for API clients; the job reuses the generic `ops.export_jobs` table (job type `dashboard-csv`, 24 hour file) and a new worker, with no new table. The board export worker now claims only its own job type. · The acceptance asks for a job that ends in a link only the requester can use, one path in the page keeps the queued, running, done, failed and expired states honest, and the existing table already holds who asked, the source, the state, the file key and the expiry, so no migration or row-level policy is added.
- 2026-12-29 · UC-ANA-L01 · One composed report per workspace (no report id), built from the five existing source report queries, each in its own transaction; no screen. · Reusing the queries keeps one authorization rule per source and lets one database error fail one section only, and no board for a composed screen is drawn.
- 2026-12-13 · UC-ANA-O02 · Report weeks stay Monday 00:00 UTC for every Workspace and the label says so; the Workspace week-start and time-zone settings do not move report weeks in v1. · The server counts one UTC week for everyone, so a per-Workspace week would need the zone in every cache key and rollup; saying the truth now is smaller than a setting that silently differs from the numbers.
- 2026-12-13 · UC-ANA-M10 · The copy is made without a name dialog: the page sends "{name} (copy)" and opens the copy, which the owner renames from the same menu; archived dashboards offer no duplicate. · A copy is a shortcut over create plus add-widget, so one click matches the one-step acceptance and the rename route already exists.
- 2026-12-13 · UC-ANA-G02 · Six named facts (board created, item created, page created, comment created, member added, attachment added) are rolled up; the distinct-actor columns and the counters with no named fact yet stay 0 and are not shown. · Each count needs only one fact per signal, while a distinct count needs a per-day actor set that no table holds, so it waits for a consumer that needs it.
- 2026-12-14 · UC-ANA-S03 · Snapshots are kept 400 days from capture, then purged by a hosted sweep every 6 hours in batches of 1000; the value is configuration with a 30 day floor, and the operator override is `Enabled` false (a hold for every workspace) or another value for an environment. No endpoint and no per-workspace hold are added. · 400 days is the figure Automation already uses for run history and covers a year-over-year comparison; deleting early is irreversible, so the default errs long and the floor stops a typo; the operator is already a deployment role (F01), and a hold concept that no use case defines would be invented here.
- 2026-12-14 · UC-ANA-S03 · A privacy request reaches snapshots through workspace deletion, not through a per-snapshot trigger. · The deleted-workspace purge already deletes every table keyed by `workspace_id`, so a second path would only duplicate it.
- 2026-12-14 · UC-ANA-H05 · `work-item-count:v1` is a fifth catalog Metric with no widget kind and no screen; it is read by `GET .../metrics/work-item-count` from the placement projection. The Metric catalog is no longer only "one per widget kind" (B01). · Placement counts need no dashboard widget today, and the lead decision of 2026-12-06 keeps the placement read without a screen, so a route and a catalog entry close the use case without drawing a board.
- 2026-12-14 · UC-ANA-H05 · A workspace whose placement projection holds no row answers `Unavailable` with no counts; once it holds rows, an empty readable set is a real 0. A date range (`from`, `to`) and an unknown archive state or grouping are validation errors. Rows carry board and group ids, not names. · The projection has no "built" marker, so an empty projection is the one signal that cannot be told from a never-built one and must not read as 0 (P02); names would need a Work Management read the placement list does not make either.
- 2026-12-14 · UC-ANA-Q03 · A schedule reuses the dashboard file job: at each slot the worker queues one `dashboard-csv` job per recipient, asked for by that recipient, and the job's existing build (active member, same opening as the screen) decides what they get. The "snapshot" is that file, cut at send time; no `reporting_snapshots` row is written. The schedule lives in a new tenant table `reporting.report_schedules` with RLS, and the queueing runs in the existing file export hosted loop (no new worker). · The access re-check at send time is the job's own, so a lost board or lost membership is handled once, and a lineage row per recipient would store a figure the file already carries.
- 2026-12-14 · UC-ANA-Q03 · Cadences are daily, weekly (Monday) and monthly (the 1st), always 06:00 UTC, like the UTC report week (O02); 1 to 20 recipients who are active members; 5 schedules per dashboard; only the owner creates, lists and stops; a private dashboard can be sent to its owner alone; a long stop replays no missed slot. · No time-zone or custom cron input is asked for, a fixed slot keeps the scan one indexed read, and the caps bound one owner's load.
- 2026-12-14 · UC-ANA-Q03 · Delivery is an Inbox notice only (type `work.export.ready`, opens the dashboard, 24 hours), with the file route in its data; no email until a mail provider exists, and Collaboration owns no code for it because the worker writes the notice in the same transaction as the finished job, as the board export does. · The 2026-12-12 decision named Collaboration delivery without an owner to build it; the board export already sets the pattern for a worker that writes the notice itself.
- 2026-12-14 · UC-ANA-Q03 · No schedule screen is built; the API, client functions and mock handlers exist, the screen waits for a drawn Final-Reports board. · The owner rule is that a screen matches a drawn board, and none shows a schedule dialog.
- 2026-12-14 · UC-ANA-J01 · The report counts live from the Workspace's automation executions through a published Automation fact, not from a projection: Automation owns the implementation, Analytics holds the question and the percentage. Only a finished run counts (succeeded, failed, cancelled); a skipped or in-flight execution does not; the failure rate is failed against succeeded plus failed, null when none finished; failure reasons are the stable failure class names (`Unclassified` for a run before classes were recorded), never error text; the window is the last 1 to 26 weeks from Monday 00:00 UTC, eight by default. · Every fact already exists on the execution row, so a projection and its consumer would copy a row Automation already keeps; a class name is safe to show while an error line could carry a payload.
- 2026-12-14 · UC-ANA-J01 · The report needs `ManageAutomation` (Owner and Admin), the permission that opens the rules and their runs, and no screen is built; the route, client function and mock handler exist and a screen waits for a drawn Final-Reports board. · It is the permission an admin already needs to see these runs, so the report can never show more than the runs list, and the owner rule is that a screen matches a drawn board.
- 2026-12-24 · UC-ANA-I01 · "Edited" means a page whose history got at least one entry in the week, each page once; the report reads the pages and their history live through a published Documents fact, over the page ids Governance says the caller may read. · Documents stores no row per save, and the history entry is the only dated trace of an edit; an edit table or a projection only for this figure would copy content activity Documents already dates, and a count of pages does not depend on how often the history is cut.
- 2026-12-24 · UC-ANA-I02 · Comments and mentions count on pages and board items only, not in chat, which corrects the "channels" of the 2026-12-13 build order; the rule for which target a comment may be counted on is the one comment search uses, moved to one shared place. · Chat messages belong to the Chat context, which publishes no such fact, and a second visibility rule could drift from the first and leak the volume of private content.
- 2026-12-24 · UC-ANA-J02 · A sync is a finished outgoing delivery (sent or failed); the counts of a calendar connection are null. No run history table is added for calendars. · The delivery log has a row per delivery, while a calendar keeps only its last run; a zero would read as "no syncs" and a table only for this figure is an Integrations decision.
- 2026-12-24 · UC-ANA-J02 · The report needs `ManageIntegrations` (Owner and Admin) and lists the connections of the integrations screen, without their address or error text. · It is the permission that already opens the connections and their history, so the report never shows more than those screens.
- 2026-12-24 · UC-ANA-I01 and UC-ANA-I02 · Migration `AddActivityReportIndexes` adds a workspace-and-time index to comments, mentions and page history, built concurrently; no table and no projection is added. · Comments and mentions had no index by workspace, so a report scanned the rows of every workspace, and page history was read whole for the workspace. Measured on synthetic data (a workspace with 1 row in 50 of 1,000,000 comments, 1,000,000 mentions and 500,000 history rows, eight weeks): comments about 175 ms to 75 ms, mentions about 170 ms to 75 ms, history about 37 ms to 3 ms. For a workspace that holds most of the table the indexes save nothing.
- 2026-12-24 · UC-ANA-I01 and UC-ANA-I02 and UC-ANA-J02 · No screen is built; the routes, client functions and mock handlers exist and the screens wait for a drawn Final-Reports board, as UC-ANA-J01. · The owner rule is that a screen matches a drawn board.
- 2026-12-24 · UC-ANA-A02 · A placement fact only names the item; the projection then reads the item's present placement through `IWorkItemProjectionSource` and makes the row equal to it. The payload is no longer applied. · Each fact carries a part of the placement and several raise no revision, so applying payloads in the wrong order kept half of each for good; reading the source is right in any order and repairs a fact that never came.
- 2026-12-24 · UC-ANA-C01 · No generic projection layer is built. What the two projections share is a declaration (`AnalyticsProjections.cs`) that names the facts and consumers of each, for the operator view and an architecture test. · One mirrors current state and the other counts, so a common writer would serve neither.
- 2026-12-24 · UC-ANA-U01 · Lagging from 5 minutes, Stalled from 1 hour or at once for a dead letter, over the facts of the last 7 days; the state is computed from the outbox and the dedup records when the operator asks. No new metric or alert rule is added: report latency is in the existing request-duration histogram and a rebuild is in the audit trail. · Delivery already records what was applied and when, so a second store of the same signal could only disagree with it.
- 2026-12-24 · UC-ANA-V01 · The worker compares every workspace once a day and only reports; repair is `Analytics:Projections:Reconcile:Repair`, off by default. A workspace Owner or Admin reads the difference of one workspace and repairs it with the rebuild of F01. An item that changed in the last 5 minutes is settling, not drift. · A comparison that repairs hides the defect that caused the drift; the setting is there for the first run after this release, because rows written by the earlier consumers can already be wrong.
- 2026-12-24 · UC-ANA-V01 · The operator sees the totals of the comparison and never a workspace id. · The console shows health; which workspace differs is in the worker log and in that workspace's own route.
- 2026-12-24 · UC-ANA-T01 · The read policies of `work.board_item_values` and `work.field_options` get the fast path the other work tables have since `031_tenant_policy_fast_path.sql`; what a caller may read does not change. · The status breakdown called the access function once per item, which was nearly all the time of the report at the agreed size.
- 2026-12-24 · UC-ANA-A01 · The source record is code beside the Metric registry, and a test compares it with the contracts and events Analytics really uses. · A document would drift; the test makes a new source impossible to use before its owner, scope, correction and deletion are written down.
- 2026-12-24 · UC-ANA-S02 · Only the dashboard owner captures, lists and reads snapshots, also when the dashboard is shared. · The figures were counted over the boards the owner may read, so another viewer could learn about boards hidden from them.
- 2026-12-24 · UC-ANA-S02 · A snapshot whose counted boards include one the owner can no longer read shows no figure (`NotReadable`). · Losing access must also close the past figures; a total cannot be split per board afterwards.
- 2026-12-24 · UC-ANA-S04 · A snapshot keeps numbers and ids: no name of a person, no item name, no list of items. A name is looked up when the snapshot is read. · A snapshot lives up to 400 days, so it must not outlive the deletion of a person or an item with their name in it.
- 2026-12-24 · UC-ANA-S04 · After a deletion the recorded figures stay and the read says how many counted boards are gone. A schema 1 row over the whole workspace did not record its boards and says that instead. · What was reported then and what is true now may differ (ANA-038), and the reader must see why.
