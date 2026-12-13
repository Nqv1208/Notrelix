---
document_id: WRK-UC-PLATFORM-FOUNDATION
document_type: workstream-use-case-catalog
status: active
owner: platform-foundation-team
applies_to:
  - platform
  - foundation
  - system-use-cases
  - use-case-catalog
  - capability-acceptance
evidence:
  - docs/workstreams/use-cases/README.md
  - docs/workstreams/teams/platform-foundation.md
  - docs/workstreams/executions/platform-foundation/platform-foundation.spec.md
  - docs/workstreams/executions/platform-foundation/platform-foundation.tests.md
  - docs/workstreams/executions/platform-foundation/platform-foundation.certification.md
  - docs/workstreams/executions/backend-team-architecture-closure/backend-team-architecture-closure.spec.md
  - docs/workstreams/executions/backend-team-architecture-closure/backend-team-architecture-closure.certification.md
  - docs/architecture/events-realtime-and-delivery-boundary.md
  - docs/architecture/data-ownership-and-consistency.md
  - backend/docs/architecture/platform-and-messaging.md
  - backend/src/Notrelix.API/Endpoints/Health/
  - backend/src/Notrelix.Platform/
  - backend/src/Notrelix.Infrastructure/Messaging/
  - frontend/packages/foundation/
  - frontend/packages/runtimes/
review_on:
  - messaging-delivery-change
  - tenancy-context-change
  - realtime-foundation-change
  - frontend-runtime-change
  - health-or-observability-change
  - capability-state-change
---

# Use cases: Platform and Foundation (system use cases)

Product meaning: Platform has no product bounded context (`PFREQ001`). Its meaning comes from [system overview](../../architecture/system-overview.md), [events, realtime and delivery boundary](../../architecture/events-realtime-and-delivery-boundary.md), [data ownership and consistency](../../architecture/data-ownership-and-consistency.md) and [platform and messaging](../../../backend/docs/architecture/platform-and-messaging.md). Team: [platform-foundation](../teams/platform-foundation.md). Execution packs: spec (removed; see git history), tests (removed; see git history), certification (removed; see git history), and the backend closure spec (removed; see git history) and certification (removed; see git history). Context code: PLT. Requirement ids are `PFREQ001` to `PFREQ128`; message rules are the `BE-PLT` rules of the platform doc, written `BE-PLT-0nn`.

Actors here are the system, operators, background workers and the frontend runtime. A product user appears only where a mechanism is visible to them (sign-in, a stale screen).

# 1. Assessment

## 1.1 Capability map

Letters follow the capability lanes of the team spec (section 6): PF-01 is A, PF-02 is B, and so on to PF-16 which is P.

| Letter | Capability | Use cases | DEFINED | IMPLEMENTING | INTEGRATING | HARDENING | DONE | BLOCKED |
|---|---|---|---|---|---|---|---|---|
| A | Session and CSRF transport | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| B | Actor/account/workspace context propagation | 4 | 0 | 0 | 0 | 0 | 4 | 0 |
| C | Authorization enforcement pipeline | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| D | Persistence foundation (data session, RLS, cache) | 4 | 0 | 3 | 0 | 0 | 1 | 0 |
| E | Migration, runtime initialization and configuration | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| F | Idempotency | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
| G | Outbox/inbox, message identity, background jobs | 8 | 0 | 0 | 0 | 0 | 8 | 0 |
| H | Ordered delivery and poison handling | 5 | 2 | 1 | 0 | 0 | 2 | 0 |
| I | Realtime connection and recovery | 5 | 0 | 0 | 0 | 0 | 5 | 0 |
| J | API, OpenAPI and generated contracts | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| K | Frontend query/server-state foundation | 3 | 0 | 0 | 0 | 0 | 3 | 0 |
| L | Frontend runtime and host composition | 4 | 0 | 0 | 0 | 0 | 4 | 0 |
| M | UI tokens and primitive foundation | 1 | 0 | 0 | 0 | 0 | 1 | 0 |
| N | Observability and health | 7 | 0 | 0 | 0 | 0 | 7 | 0 |
| O | Architecture/dependency enforcement | 1 | 0 | 0 | 0 | 0 | 1 | 0 |
| P | CI, container, security and packaging evidence | 2 | 0 | 0 | 0 | 0 | 2 | 0 |
|  | Total | 58 | 2 | 4 | 0 | 0 | 52 | 0 |

Seventeen use cases are DONE (A01 to A03, C01, C02, D03, F01, G01, G02, G08, I01 to I04, K01 to K03), set by the 0.1.0 foundation lane pull request on 2026-11-03 under the four lines of DEL-003: their Evidence lines name the backend tests, the real e2e journeys and the reason a design line does not apply. Design fidelity does not apply to most system use cases. State rules used here: HARDENING means a `frontend/e2e/real` spec exercises the mechanism, directly or because every real spec signs in (so sign-in, CSRF, context, authorization, idempotent writes and the outbox are exercised by all of them); IMPLEMENTING means the mechanism exists with its own unit, integration or architecture tests but no real spec shows it from outside, including tooling gates that are not browser subjects; INTEGRATING means backend and frontend both exist but end-to-end proof or a state is missing. Design columns are "n/a" for mechanisms without a screen. The platform hardening lane then set the 14 use cases that were HARDENING or INTEGRATING (B01, B03, B04, E03, F02, G04, G07, H01, I05, N01 to N04, O01) to DONE under the 2026-11-19 coordinator DoD; each State line names its evidence, and the counts come from `make uc-counts`.

## 1.2 Source posture today

The spec's preparation-time posture table (spec section 5) is a snapshot; where the source has moved, this catalog follows the source:

- Stale `Processing` claim recovery now exists: `MessageDeduplicationStore.TryReclaimStaleProcessingAsync`, `DeduplicationConsumeFilter` and the outbox claim lease (`OutboxClaimReclaimTests`). The spec lists it as the remaining PF-07 gap.
- The `@notrelix/ui-tokens` `./css` export now resolves: `frontend/packages/ui/tokens/src/css/index.css` and `build-css.ts` exist. The spec lists the absent path as a PF-13 gap.
- Ordering: one consumer is `OrderingRequired` (the call participant permission consumer, `OrderedDeliveryConsumeFilter`, H04); every other production consumer carries `OrderingNotApplicableAttribute` (an Architecture test enforces exactly one of the two). `Platform.ConsumerHost`, `OrderingEnforcer` and `PoisonDetector` are tested mechanism but are not in the production delivery graph (MassTransit plus the ordered-delivery and dedup filters). The outbox orders by stream version at claim time (`Claim_FailedEarlierVersion_BlocksLaterVersionOfSameStream`).
- Account scope in the browser is a documented TEMPORARY MODEL: Account equals the principal id (`frontend/packages/foundation/query/src/account-scope.ts`).

## 1.3 The ten most important gaps

1. FIXED: readiness and full health now answer 503 when a check is Unhealthy (Degraded stays 200), so a load balancer can take a broken instance out (`HealthEndpoints.cs`). N03, N04.
2. FIXED: the web app shows an offline banner, keeps reads on cached data, never queues a write, and says a write that could not reach the server was not saved, with a retry (`offline-bridge.tsx`, `offline-banner-host.tsx`). L02.
3. Account is not a first-class id in the browser (TEMPORARY MODEL), so an account switch cannot be told apart from a user change. B04.
4. Ordered delivery is undecided for any consumer that needs it: no stream identity or contiguous sequence exists on integration events, and the Platform ordering and poison classes are not in the production graph. H03, H04.
5. Replay and forced replay (`ReplayEngine` and strategies) have no operator trigger, no audit and no production wiring. H05.
6. Dead-lettered outbox messages raise a health signal but there is no operator action to inspect, requeue or discard them. H02, H05.
7. No production realtime proof from a browser: gateway tests are backend-only; mock e2e covers network isolation; no real spec shows reconnect or gap recovery. I03, I04.
8. Workspace realtime recovery invalidates the whole workspace key prefix on any gap (`workspace-recovery-policy.ts`): correct but coarse; no checkpoint reconciliation test for repeated gaps (spec `AR` lane PF-09). I04.
9. Background jobs have no shared tenant-scope rule documented per job and no job run history; failure is only a log line. G06, G07.
10. Configuration validation covers CSRF, realtime, OAuth, MFA, email only; other options bind without `ValidateOnStart`. E03.

## 1.4 Defects in shipped code

- Readiness lies: `backend/src/Notrelix.API/Endpoints/Health/HealthEndpoints.cs` `Ready` returns `Results.Ok` for any report status; its `catch` never fires because `CheckHealthAsync` does not throw. An Unhealthy database still answers 200. `GetHealth` also answers 200 for Unhealthy.
- `GetHealth` is mapped with `MapInternalGet`; the readiness probe is also internal, so an external probe needs the internal credential. `Live` is public. Confirm the load-balancer contract before changing.
- Health report leaks no exception text, which is correct, but it returns check names and durations to any internal caller; acceptable, noted.
- No expected version or idempotency applies to health (read only).
- Outbox dispatcher constants (batch size 20, 60 second processing timeout, 5 retries, 60 second max backoff) are compile-time constants in `OutboxDispatcher.cs`, not options, so operators cannot tune them.
- Dead code: `DevNullRealtimePublisher.cs` and the whole `Notrelix.Platform` consumer, ordering, poison and replay classes are outside the production graph (Part 1.2).
- Mock-only frontend path: `frontend/e2e/mock/network-isolation.mock.e2e.spec.ts` is the only browser test of realtime isolation.
- Unbounded read: `OutboxHealthCheck` runs `MinAsync` and `CountAsync` over the outbox table on every readiness probe; fine with an index, but no index proof is cited in tests.

## 1.5 Enterprise baseline

Searched 2026-10-30. The search returned no usable vendor platform pages, so the baseline below is established practice, stated without URLs and to be confirmed against each vendor's status and engineering pages: the transactional outbox pattern with at-least-once delivery and consumer idempotency (Microsoft, "Enterprise Integration Patterns", Hohpe and Woolf); Kubernetes liveness, readiness and startup probes that return a non-2xx status when not ready; per-tenant isolation with database row-level security; WebSocket heartbeats with jittered reconnect and resync-on-gap; correlation ids on every request; structured, redacted logs; a public status page. Table-stakes use cases added as "(enterprise baseline)", state DEFINED: a startup probe (N06), operator dead-letter inspect and requeue (H05), offline banner and write queue policy (L02).

# 2. Index

| ID | Use case | Capability | Actors | BE | FE | Design | Real e2e | State | Gap |
|---|---|---|---|---|---|---|---|---|---|
| UC-PLT-A01 | Issue a session and its CSRF pair at sign-in | A | Frontend runtime, API | yes | yes | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-A02 | Reject an unsafe browser request without a valid CSRF pair | A | API middleware | yes | yes | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-A03 | Handle an expired session in the browser | A | Frontend runtime | yes | yes | Final-States | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-B01 | Resolve the request context from trusted credentials | B | API middleware | yes | n/a | n/a | yes | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-B02 | Rebuild tenant and principal for a background consumer | B | Consumer host | yes | n/a | n/a | no | DONE | set DONE by the platform consumer principal lane, see the Evidence line |
| UC-PLT-B03 | Switch workspace without leaking state | B | Frontend runtime | n/a | yes | n/a | yes | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-B04 | Switch account or principal and reset the cache | B | Frontend runtime | no | yes | n/a | no | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-C01 | Run every protected request through the pipeline | C | Application pipeline | yes | n/a | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-C02 | Answer a denied resource with the same NotFound | C | Application pipeline | yes | yes | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-C03 | Run a worker as a bounded principal | C | Consumer host | yes | n/a | n/a | no | DONE | set DONE by the platform consumer principal lane, see the Evidence line |
| UC-PLT-D01 | Open a tenant-scoped data session per request | D | Application pipeline | yes | n/a | n/a | no | IMPLEMENTING | owner question: runtime role proof per deploy |
| UC-PLT-D02 | Refuse to run with an unsafe database role | D | Host startup | yes | n/a | n/a | no | IMPLEMENTING | owner question: production role proof |
| UC-PLT-C03 | Run a worker as a bounded principal | C | Consumer host | yes | n/a | n/a | no | IMPLEMENTING | owner question: worker principal list and grants |
| UC-PLT-D01 | Open a tenant-scoped data session per request | D | Application pipeline | yes | n/a | n/a | no | DONE | set DONE by the platform lane; the role proof per deploy is decided in Lane decisions |
| UC-PLT-D02 | Refuse to run with an unsafe database role | D | Host startup | yes | n/a | n/a | no | DONE | set DONE by the platform lane; the production role proof is decided in Lane decisions |
| UC-PLT-D03 | Reject a stale write with 412 | D | Application pipeline | yes | yes | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-D04 | Use the cache as derived state | D | Application | yes | n/a | n/a | no | IMPLEMENTING | owner question: derived cache or security state |
| UC-PLT-E01 | Apply migrations at deploy | E | Operator, CI | yes | n/a | n/a | no | DONE | set DONE by the platform migrations lane, see the Evidence line |
| UC-PLT-E02 | Recover a dev database that failed a migration | E | Operator | yes | n/a | n/a | no | DONE | set DONE by the platform migrations lane, see the Evidence line |
| UC-PLT-D04 | Use the cache as derived state | D | Application | yes | n/a | n/a | no | DONE | set DONE by the platform lane; derived cache and fail-closed security state are separated, see Lane decisions |
| UC-PLT-E01 | Apply migrations at deploy | E | Operator, CI | yes | n/a | n/a | no | IMPLEMENTING | owner question: upgrade-path proof per release |
| UC-PLT-E02 | Recover a dev database that failed a migration | E | Operator | yes | n/a | n/a | no | IMPLEMENTING | owner question: is the documented recreate enough |
| UC-PLT-E03 | Validate configuration at startup | E | Host startup | yes | n/a | n/a | no | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-F01 | Replay the stored result for a retry with the same key | F | API, Application | yes | yes | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-F02 | Refuse a reused key with a different request | F | API, Application | yes | n/a | n/a | no | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-G01 | Record a domain event in the outbox with the business change | G | Application, data session | yes | n/a | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-G02 | Dispatch outbox messages with retry and a wake signal | G | Outbox dispatcher | yes | n/a | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-G03 | Deduplicate a consumer effect by event and consumer | G | Consumer filter | yes | n/a | n/a | no | DONE | set DONE by the platform lane; provider-effect identity is decided in Lane decisions |
| UC-PLT-G04 | Recover a stale processing claim | G | Consumer filter, dispatcher | yes | n/a | n/a | no | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-G05 | Send queued email from the email outbox | G | Email dispatcher | yes | n/a | n/a | no | DONE | set DONE by the platform lane, see the Evidence line |
| UC-PLT-G06 | Run housekeeping jobs under a tenant-safe scope | G | Background jobs | yes | n/a | n/a | no | DONE | set DONE by the platform lane; run history and occurrence identity are decided in Lane decisions |
| UC-PLT-G07 | Sweep due-date and onboarding drafts | G | Background jobs | yes | n/a | n/a | no | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-G08 | Realtime fan-out after commit | G | Realtime publisher | yes | n/a | n/a | yes | DONE | set DONE by the foundation finish lane pull request, see the Evidence line |
| UC-PLT-H01 | Hold a later version behind a failed earlier one in a stream | H | Outbox dispatcher | yes | n/a | n/a | no | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-H02 | Retry with backoff, then dead-letter | H | Outbox dispatcher | yes | n/a | n/a | no | IMPLEMENTING | owner question: operator action on dead letters (H05) |
| UC-PLT-H03 | Declare ordering for every consumer | H | Architecture test | yes | n/a | n/a | no | DEFINED | no consumer needs ordering |
| UC-PLT-H04 | Deliver in order a consumer that needs it | H | Platform | yes | n/a | n/a | no | DONE | set DONE by the platform ordered-delivery lane, see the Evidence line |
| UC-PLT-H05 | Inspect, requeue or replay dead letters (enterprise baseline) | H | Operator | no | no | n/a | no | DEFINED | no tool |
| UC-PLT-H02 | Retry with backoff, then dead-letter | H | Outbox dispatcher | yes | n/a | n/a | no | DONE | set DONE by the platform lane; the operator action on a dead letter (H05) is built, see the State line |
| UC-PLT-H03 | Declare ordering for every consumer | H | Architecture test | yes | n/a | n/a | no | DONE | set DONE by the platform lane, see the Evidence line |
| UC-PLT-H04 | Deliver in order a consumer that needs it | H | Platform | partial | n/a | n/a | no | DEFINED | Decision 2026-12-11 (register 14): the producing context owns the order; the stream is the aggregate id; the sequence is the per-aggregate outbox sequence; consumers park out-of-order events. |
| UC-PLT-H05 | Inspect, requeue or replay dead letters (enterprise baseline) | H | Operator | no | no | n/a | no | DONE | set DONE by the platform lane; bounded replay of Processed messages is a PROPOSAL in Lane decisions |
| UC-PLT-I01 | Open an authenticated realtime connection | I | Frontend runtime, gateway | yes | yes | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-I02 | Subscribe to a scope with authorization | I | Gateway | yes | yes | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-I03 | Keep the connection alive and reconnect | I | Gateway, client | yes | yes | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-I04 | Recover from a gap, duplicate or reset | I | Client | n/a | yes | BC-Realtime-1440 | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-I05 | Close a subscription when permission is lost | I | Gateway | yes | yes | n/a | no | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-J01 | Export OpenAPI and regenerate the client | J | CI, developer | yes | yes | n/a | yes | DONE | set DONE by the platform web lane; codegen runs on every pull request |
| UC-PLT-J02 | Return one error shape for every failure | J | API | yes | yes | n/a | yes | DONE | set DONE by the platform web lane; 412 and idempotency mismatch problems proven |
| UC-PLT-J03 | Rate-limit before and after authentication | J | API middleware | yes | n/a | n/a | no | DONE | set DONE by the platform web lane, see the State line |
| UC-PLT-K01 | Scope every cached query by global, account or workspace | K | Frontend runtime | n/a | yes | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-K02 | Roll back an optimistic mutation on rejection | K | Frontend runtime | n/a | yes | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-K03 | Ignore a late response from a previous scope | K | Frontend runtime | n/a | yes | n/a | yes | DONE | set DONE by the foundation lane pull request, see the Evidence line |
| UC-PLT-L01 | Bootstrap the session and providers | L | Frontend runtime | yes | yes | Final-Auth | yes | DONE | set DONE by the platform web lane; verifying screen is the shared primitive, axe clean |
| UC-PLT-L02 | Behave sensibly offline (enterprise baseline) | L | Frontend runtime | n/a | yes | Final-States | no | DONE | set DONE by the platform web lane; banner, not-saved notice and retry; no queue |
| UC-PLT-L03 | Run the mobile runtime with bearer tokens | L | Mobile runtime | yes | partial | Final-M-Auth | no | DONE | the host is `frontend/apps/mobile` |
| UC-PLT-L04 | Show a recoverable error instead of a blank screen | L | Frontend runtime | n/a | yes | Final-States | no | DONE | set DONE by the platform web lane; one mounted boundary, localized, retry remounts |
| UC-PLT-M01 | Serve design tokens from one package | M | Frontend build | n/a | yes | Themes | no | DONE | set DONE by the platform web lane, see the State line |
| UC-PLT-N01 | Carry a correlation id on every request and log | N | API middleware | yes | yes | n/a | no | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-N02 | Answer a liveness probe | N | Orchestrator | yes | n/a | n/a | no | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-N03 | Answer a readiness probe | N | Orchestrator | yes | n/a | n/a | no | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-N04 | Show full health with each check | N | Operator | yes | n/a | n/a | no | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-N05 | Report outbox age and dead letters | N | Operator | yes | n/a | n/a | no | DONE | set DONE by the platform lane; the consumers of the signal are named in Lane decisions |
| UC-PLT-N06 | Answer a startup probe (enterprise baseline) | N | Orchestrator | no | n/a | n/a | no | DONE | set DONE by the platform lane, see the Evidence line |
| UC-PLT-N07 | Redact telemetry in the browser | N | Frontend runtime | n/a | yes | n/a | no | DONE | set DONE by the platform lane; the three owner questions are decided in Lane decisions |
| UC-PLT-O01 | Fail the build on a forbidden dependency | O | CI | yes | yes | n/a | no | DONE | set DONE by the platform hardening lane, see the Evidence line |
| UC-PLT-P01 | Run code checks before every push | P | Developer, hook | yes | yes | n/a | no | DONE | set DONE by the platform lane; the use case now describes the shipped pre-push hook |
| UC-PLT-P02 | Produce container and packaging evidence | P | CI | yes | yes | n/a | no | DONE | set DONE by the platform lane; the callers of container-ci.yml are named in the Evidence line |

Endpoints with no use case: none. `GET /health`, `GET /health/live` and `GET /health/ready` appear in N02 to N04. The realtime route `GET /api/v1/realtime` (`RealtimeGatewayEndpoint.cs`, excluded from OpenAPI) appears in I01 to I05.

# 3. Use cases

Common evidence. Backend: `backend/src/Notrelix.API/Middleware/`, `backend/src/Notrelix.Application/Common/Behaviors/` (seven behaviors), `backend/src/Notrelix.Infrastructure/Messaging/`, `backend/src/Notrelix.Infrastructure/BackgroundJobs/`, `backend/src/Notrelix.Platform/`. Frontend: `frontend/packages/foundation/` (contracts, kernel, observability, platform, query, realtime), `frontend/packages/runtimes/web`, `frontend/packages/runtimes/mobile`, `frontend/apps/web/src/composition/`. Real e2e support: `frontend/e2e/real/support/real-session.ts` (sign-in used by every real spec). Design canvas has no Platform artboards; the artboards `Final-Auth`, `Final-States`, `BC-Realtime-1440` and `BC-Realtime-768-320` show the user-visible states.

## Capability A: Session and CSRF transport

### UC-PLT-A01 Issue a session and its CSRF pair at sign-in
- Capability: A, PF-01 Session and CSRF transport
- Actors and permission: the browser runtime and the API; no permission (pre-authentication).
- Preconditions: valid credentials; CSRF options valid at startup (`CsrfOptionsValidator`).
- Input: sign-in request.
- Output: session cookie (HTTP only) and a CSRF token pair the client reads; token is never logged or stored in web storage.
- Main flow: 1. Identity authenticates. 2. API sets the cookie and CSRF pair. 3. Client keeps the token in memory.
- No-op / rejection / concurrency / retry: wrong credentials set nothing; a second sign-in replaces the pair.
- UI states: pending, validation error, success.
- Rules: PFREQ009, PFREQ011, PFREQ014; BE-PLT none (transport).
- Acceptance: Given valid credentials, When the user signs in, Then the next write carries the CSRF header and succeeds.
- Evidence: BE `backend/src/Notrelix.Infrastructure/Auth/Csrf/`, `CsrfValidationMiddleware.cs` · FE `frontend/packages/foundation/contracts/src/client/csrf.ts` · Design Final-Auth · Tests `csrf-transport.unit.test.ts`, `backend/tests/Notrelix.API.Tests/Contracts/CsrfEnabledApiFactory.cs` · Real e2e every spec via `real-session.ts` · Foundation lane proof: `frontend/e2e/real/session-bootstrap.real.e2e.spec.ts` tests 1 and 3
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: API `CsrfProtectionTests` and the Architecture applicability inventory. Real: every real spec signs in through the cookie and CSRF pair, and `frontend/e2e/real/session-bootstrap.real.e2e.spec.ts` shows the pair is rotated per read and the stale token is recovered once. Design and frontend states: the sign-in screen is the Identity use cases (`design-fidelity-auth.mock.e2e.spec.ts`); this transport draws no screen. The cross-origin production policy (PFREQ014) needs a deployed host and is not a state of this use case.

### UC-PLT-A02 Reject an unsafe browser request without a valid CSRF pair
- Capability: A, PF-01
- Actors and permission: API middleware.
- Preconditions: request uses an unsafe method with cookie authentication.
- Input: method, cookie, CSRF header.
- Output: 403 problem for a missing or wrong pair; no handler runs.
- Main flow: 1. Middleware classifies the request. 2. Compares the pair. 3. Passes or rejects.
- No-op / rejection / concurrency / retry: safe methods and bearer-token clients are exempt by the applicability inventory; a retry with a fresh pair succeeds.
- UI states: error with a prompt to retry, session-expired path (A03).
- Rules: PFREQ010, PFREQ012, PFREQ015.
- Acceptance: Given a valid cookie and no header, When a POST is sent, Then 403 and no change.
- Evidence: BE `CsrfValidationMiddleware.cs` · FE `csrf.ts` · Design n/a · Tests `backend/tests/Notrelix.Architecture.Tests/EndpointContracts/CsrfApplicabilityInventoryArchitectureTests.cs`, `csrf-transport.unit.test.ts` · Real e2e valid-pair path only · Foundation lane proof: `frontend/e2e/real/session-bootstrap.real.e2e.spec.ts` test 3
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: Architecture `CsrfApplicabilityInventoryArchitectureTests`, API `CsrfProtectionTests`. Real: `frontend/e2e/real/session-bootstrap.real.e2e.spec.ts` test 3: no header and a wrong header answer 403 `security.csrf_validation_failed` and the session stays valid; a stale cookie is refused once, the client reads a new token and retries once, the write lands once. Design: not applicable.

### UC-PLT-A03 Handle an expired session in the browser
- Capability: A, PF-01
- Actors and permission: frontend runtime.
- Preconditions: signed in; a request returns the terminal session-expired signal.
- Input: session-expired event with an id.
- Output: cache cleared, realtime disconnected, user sent to the signed-out route once.
- Main flow: 1. API client emits the event on the session bus. 2. Lifecycle handles it once per event id. 3. Navigates.
- No-op / rejection / concurrency / retry: a duplicate event id is ignored; a normal token refresh does not clear the cache.
- UI states: signed-out, pending.
- Rules: PFREQ013, PFREQ020.
- Acceptance: Given two expiry events with one id, When both arrive, Then the cache is cleared once and one navigation happens.
- Evidence: BE session endpoints (Identity owns meaning) · FE `frontend/apps/web/src/composition/application-lifecycle.ts`, `frontend/packages/runtimes/web/src/runtime/session-event-bus.ts` · Design Final-States · Tests `session-lifecycle.integration.test.ts` (LIFE-001 to LIFE-008) · Real e2e none · Foundation lane proof: `frontend/e2e/real/session-bootstrap.real.e2e.spec.ts` test 1
- State: DONE: set by the foundation lane pull request 2026-11-03. Frontend: `session-lifecycle.integration.test.ts` LIFE-001 to LIFE-008 (a duplicate event id clears the cache once). Real: `frontend/e2e/real/session-bootstrap.real.e2e.spec.ts` test 1 (a session revoked from another device ends at sign-in with the page remembered). Design: `Final-States` draws no session-ended screen; the surface is the sign-in page, measured with the Identity use cases.

## Capability B: Actor/account/workspace context propagation

### UC-PLT-B01 Resolve the request context from trusted credentials
- Capability: B, PF-02 Actor/account/workspace context propagation
- Actors and permission: API middleware.
- Preconditions: authenticated request.
- Input: credentials and route workspace id.
- Output: an immutable execution context: actor, account, workspace, credential kind; never taken from a client body.
- Main flow: 1. `HttpRequestContextMiddleware` resolves identities. 2. `ExecutionContextBehavior` snapshots them. 3. Handlers read the snapshot.
- No-op / rejection / concurrency / retry: a workspace id the actor does not belong to yields NotFound later in the pipeline.
- UI states: n/a.
- Rules: PFREQ016 to PFREQ018.
- Acceptance: Given a token for account A, When it names a workspace of account B, Then NotFound.
- Evidence: BE `HttpRequestContextMiddleware.cs`, `ExecutionContextBehavior.cs` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Application.Tests/Common/Behaviors/PipelineOrderTests.cs`, `PipelineRuntimeOrderTests.cs` · Real e2e `workspace-isolation.real.e2e.spec.ts`
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). Proof added to the named tests: `ExecutionContextBehaviorTests` (`Resource_request_located_in_another_account_is_hidden_and_n...`, `Api_token_cannot_reach_a_resource_outside_its_bound_workspa...`, `Api_token_cannot_reach_a_resource_of_another_account`) and the frozen-pipeline architecture tests (`AuthPipelineArchitectureTests`, `PipelineFreezeArchitectureTests`) show every route runs the same context behavior, so a per-route matrix adds no case. Gap that was open: one cross-workspace real spec; no per-route cross-tenant matrix.

### UC-PLT-B02 Rebuild tenant and principal for a background consumer
- Capability: B, PF-02
- Actors and permission: consumer host acting as a worker principal.
- Preconditions: the event envelope carries tenant identity.
- Input: integration event.
- Output: tenant context restored before the handler runs; a missing tenant is a failure.
- Main flow: 1. `TenantContextConsumeFilter` reads the envelope. 2. `WorkerPrincipalConsumeFilter` sets the principal. 3. Handler runs under RLS.
- No-op / rejection / concurrency / retry: an envelope without tenant raises `IntegrationEventTenantEnvelopeException` and is not guessed.
- UI states: n/a.
- Rules: PFREQ019; BE-PLT-027, BE-PLT-048.
- Acceptance: Given an event for tenant A, When consumed, Then the handler sees only tenant A rows.
- Evidence: BE `TenantContextConsumeFilter.cs`, `WorkerPrincipalConsumeFilter.cs` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Infrastructure.Tests/Messaging/TenantContextConsumeFilterScopedEventTests.cs`, `ScopedEventTenantEnvelopeReplayCompatibilityTests.cs`, `ConsumerWorkerAuthorityTests.cs`, `backend/tests/Notrelix.Architecture.Tests/Authorization/InternalPrincipalArchitectureTests.cs`, `backend/tests/Notrelix.Integration.Tests/Rls/WorkerPrincipalTests.cs` · Real e2e none
- State: DONE: set by the platform consumer principal lane. Built and tested: `TenantContextConsumeFilter` restores the workspace, account or system tenant per event type from the envelope alone (`TenantContextConsumeFilterScopedEventTests`); a missing or empty tenant raises `IntegrationEventTenantEnvelopeException` before the handler and leaves no tenant (`ScopedEventTenantEnvelopeReplayCompatibilityTests`); a failed attempt clears the tenant and the retry rebuilds it from its own envelope (`ConsumerWorkerAuthorityTests`, 3 new cases with the worker filter, 6 passed with `ConsumerRetryAuthorityTests`). `InternalPrincipalArchitectureTests` pins the filter order: the worker principal filter is registered before every filter that touches the database. The handler-sees-only-tenant-A-rows line rests on the existing RLS tests under the worker login (`WorkerPrincipalTests`, run by CI; not run locally in this lane). Decision (lead, product gap): the principal list is the closed `DatabasePrincipalKind` set; see the Lane decisions section. Real e2e: none, the mechanism has no browser subject.

### UC-PLT-B03 Switch workspace without leaking state
- Capability: B, PF-02
- Actors and permission: frontend runtime; the user chooses the workspace.
- Preconditions: signed in; a different workspace selected.
- Input: next workspace id.
- Output: cache cleared, realtime for the old workspace disconnected with a switch reason, new scope initialized.
- Main flow: 1. Router changes workspace. 2. `prepareWorkspaceTransition`. 3. Queries refetch under the new key.
- No-op / rejection / concurrency / retry: switching to the same workspace is a no-op; A to B to C clears each time; dispose stops further transitions.
- UI states: loading, success.
- Rules: PFREQ020, PFREQ021; FE-STATE-038, FE-STATE-039.
- Acceptance: Given workspace A open, When B is selected, Then no A data shows in B and A realtime is closed.
- Evidence: BE n/a · FE `application-lifecycle.ts`, `frontend/apps/web/src/providers/workspace-provider.tsx` · Design n/a · Tests `workspace-isolation.integration.test.ts` (LIFE-020 to LIFE-026) · Real e2e `workspace-isolation.real.e2e.spec.ts`
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). The late-response gap is closed by `workspace-isolation.integration.test.ts` LIFE-027 (a slow read of workspace A that settles after the switch to B leaves B without A data; 7 passed). Gap that was open: no test of a late response arriving after the switch (K03).

### UC-PLT-B04 Switch account or principal and reset the cache
- Capability: B, PF-02
- Actors and permission: frontend runtime.
- Preconditions: a different principal signs in.
- Input: next account scope id.
- Output: the whole cache and in-flight requests dropped.
- Main flow: 1. Auth state changes. 2. `prepareAccountTransition`. 3. `resetCacheForAccountTransition`.
- No-op / rejection / concurrency / retry: same principal is a no-op.
- UI states: loading.
- Rules: PFREQ020, PFREQ022.
- Acceptance: Given user A signs out and B signs in, When B opens a screen, Then no A cache entry exists.
- Evidence: BE none (no Account id exposed) · FE `frontend/packages/foundation/query/src/account-scope.ts`, `application-lifecycle.ts` · Design n/a · Tests `account-scope.unit.test.tsx` · Real e2e none
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). Decision (lead, product gap): the browser's account scope is the principal id; the backend exposes no separate Account id, so no signal beyond the auth-state change is needed. `account-scope.unit.test.tsx` (5 passed) and `account-key-scan.unit.test.ts` prove the cache and in-flight requests are dropped on a principal change and a same-principal change is a no-op. When the backend exposes an Account id, the scope key changes in `account-scope.ts` only. Gap that was open: TEMPORARY MODEL: Account equals the principal until the backend exposes an Account id and a switch signal. Owner question: which Account id does the backend expose (and when), and which signal tells the browser an account switch happened? Until then the state stays INTEGRATING.

## Capability C: Authorization enforcement pipeline

### UC-PLT-C01 Run every protected request through the pipeline
- Capability: C, PF-03 Authorization enforcement pipeline
- Actors and permission: Application pipeline; Governance owns the policy.
- Preconditions: a request marked `IRequirePermission`.
- Input: request, actor, resource.
- Output: handler runs only after tracing, request contract, exception mapping, execution context, access control, idempotency and data session behaviors in the frozen order.
- Main flow: 1. Behaviors run in order. 2. `AccessControlBehavior` asks `AccessPolicyEngine` with facts from `PostgresAccessFactsProvider`. 3. Handler runs.
- No-op / rejection / concurrency / retry: denial stops before the handler; order is frozen by tests.
- UI states: permission denied.
- Rules: PFREQ023 to PFREQ029; BE-PLT none (Application model).
- Acceptance: Given an actor without the permission, When the command is sent, Then the handler never runs.
- Evidence: BE `AccessControlBehavior.cs` · FE n/a · Design n/a · Tests `AccessControlBehaviorTests.cs`, `backend/tests/Notrelix.Architecture.Tests/Pipeline/PipelineFreezeArchitectureTests.cs`, `AuthPipelineArchitectureTests.cs`, `RenameAccountPipelineAuthorizationTests.cs` · Real e2e `guest-permission.real.e2e.spec.ts` · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1 (the Owner lists roles 200, a Member and a Guest get 403, a person outside the workspace gets the answer of a made-up workspace, byte shape equal)
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: Application `AccessControlBehaviorTests` (513 passed in the filtered Application run with Billing, Governance and invitation tests), Architecture `PipelineFreezeArchitectureTests`, `AuthPipelineArchitectureTests`. Real: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1 (the Owner lists roles 200, a Member and a Guest get 403, a person outside the workspace gets the answer of a made-up workspace, byte shape equal). Frontend and design: not applicable.

### UC-PLT-C02 Answer a denied resource with the same NotFound
- Capability: C, PF-03
- Actors and permission: Application pipeline.
- Preconditions: the actor may not see the resource.
- Input: resource id.
- Output: NotFound identical to a missing resource.
- Main flow: access facts yield no visibility; the pipeline maps to NotFound.
- No-op / rejection / concurrency / retry: timing and body match the missing case.
- UI states: permission denied or not found.
- Rules: PFREQ025, PFREQ026; GOV-029.
- Acceptance: Given a hidden board, When requested by id, Then the response equals one for a random id.
- Evidence: BE pipeline + visibility · FE not-found surfaces · Design Final-States · Tests `WorkReportQueryTests` (example) · Real e2e `guest-permission.real.e2e.spec.ts` · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1 (a Guest without a grant: the board, its item and a write answer 404 with the same body shape as a made-up id; the board list is empty for the Guest and holds the board for a Member)
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: per-context tests plus `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 1 (a Guest without a grant: the board, its item and a write answer 404 with the same body shape as a made-up id; the board list is empty for the Guest and holds the board for a Member). The workspace gate, board, item and write answers are measured for equal status and equal body shape. Design: not applicable (the not-found surfaces belong to each product).

### UC-PLT-C03 Run a worker as a bounded principal
- Capability: C, PF-03
- Actors and permission: worker principal.
- Preconditions: a consumer or job runs without a user.
- Input: tenant context.
- Output: the work runs with only the rights the job needs; revoked authority is never turned into permission by a retry (BE-PLT-048).
- Main flow: principal set by the consume filter; database role limited by RLS.
- No-op / rejection / concurrency / retry: a retry re-checks authority.
- UI states: n/a.
- Rules: PFREQ019; BE-PLT-027, BE-PLT-048.
- Acceptance: Given a consumer for a removed member, When it retries, Then it cannot act for that member.
- Evidence: BE `WorkerPrincipalConsumeFilter.cs`, `backend/src/Notrelix.Infrastructure/Data/DatabasePrincipal.cs` · FE n/a · Design n/a · Tests `RuntimeDatabaseRoleGuardTests.cs`, `backend/tests/Notrelix.Infrastructure.Tests/Messaging/ConsumerWorkerAuthorityTests.cs`, `backend/tests/Notrelix.Infrastructure.Tests/Messaging/Consumers/ConsumerRetryAuthorityTests.cs`, `backend/tests/Notrelix.Infrastructure.Tests/Data/DatabasePrincipalTests.cs` · Real e2e none
- State: DONE: set by the platform consumer principal lane. `WorkerPrincipalConsumeFilter` switches the consume scope to the worker login before the next filter, refuses a scope whose connection already resolved as the application login, and never turns an operator scope into the worker (`ConsumerWorkerAuthorityTests`, `DatabasePrincipalTests`). The envelope actor is attribution only and grants nothing: a consumer reaches a person only through a current visibility read, so a message whose first attempt failed and whose recipient lost the Board before the retry does not reach that recipient, while the others are still served (`ConsumerRetryAuthorityTests`; the Board-visibility rule itself is `ItemFollowerNotifierFanOutTests` and `ApprovalNotificationAudienceTests`). Decision (lead, product gap): BE-PLT-048 is met per consumer, authority is re-read at each attempt and never carried from a failed one; see the Lane decisions section. Gap that was open: the worker principal list and grants were not written in one place, and no consumer test refused a removed member's retry.

## Capability D: Persistence foundation

### UC-PLT-D01 Open a tenant-scoped data session per request
- Capability: D, PF-04 Persistence and tenant-isolation foundation
- Actors and permission: Application pipeline.
- Preconditions: execution context exists.
- Input: request.
- Output: one transaction with the tenant set for RLS; commit owned by the pipeline.
- Main flow: `DataSessionBehavior` opens `EfRequestDataSession`, sets tenant, handler runs, commit enrolls the outbox.
- No-op / rejection / concurrency / retry: a handler must not commit itself; failure rolls back business and outbox together.
- UI states: n/a.
- Rules: PFREQ030 to PFREQ036; BE-PLT-011.
- Acceptance: Given a failing handler, When the request ends, Then neither the change nor its outbox row exists.
- Evidence: BE `DataSessionBehavior.cs`, `backend/src/Notrelix.Infrastructure/Data/EfRequestDataSession.cs` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Integration.Tests/Rls/AppRoleConformanceTests.cs` · Real e2e none
- State: DONE — accepted by the platform lane under the 2026-11-19 coordinator DoD. Built and tested: `DataSessionBehaviorTests` (Application unit) and `OutboxAtomicityTests.Rollback_RemovesBusinessAndOutboxRowsTogether` (integration, CI only) show a failed request leaves neither the change nor its outbox row. The role proof each deploy records is decided in Lane decisions: the application and worker logins the data session runs under are verified by the startup role guard, which stops the host in Enforce mode. RLS is defense in depth and is proven by integration tests, not from a browser.

### UC-PLT-D02 Refuse to run with an unsafe database role
- Capability: D, PF-04
- Actors and permission: host startup.
- Preconditions: connection configured.
- Input: configured database role.
- Output: the app refuses to serve when the runtime role can bypass RLS.
- Main flow: `RuntimeDatabaseRoleGuard` checks the role at start.
- No-op / rejection / concurrency / retry: fail closed; no retry loop hides it.
- UI states: n/a.
- Rules: PFREQ031; BE-PLT-056.
- Acceptance: Given an owner role, When the host starts, Then it stops with a clear message.
- Evidence: BE `backend/src/Notrelix.Infrastructure/Data/Rls/RuntimeDatabaseRoleGuard.cs` · FE n/a · Design n/a · Tests `RuntimeDatabaseRoleGuardTests.cs`, `RuntimeDatabaseRoleGuardIntegrationTests.cs` · Real e2e none
- State: DONE — accepted by the platform lane under the 2026-11-19 coordinator DoD. Built and tested: `RuntimeDatabaseRoleGuardTests` (unit: superuser, BYPASSRLS, table owner, SET ROLE from a privileged login, worker membership, shipped appsettings resolve to Enforce, and the staging and production compose files declare Enforce with the `notrelix_app` and `notrelix_worker` logins, `DeployCompose_DeclaresEnforceAndTheUnprivilegedRuntimeLogins`) and `RuntimeDatabaseRoleGuardIntegrationTests` (CI only). The production role setup and who records the proof are decided in Lane decisions; the logins are created by `infra/postgres/init/20-create-runtime-logins.sh` and the container smoke in `container-ci.yml` runs with Enforce (`tools/deliveryctl/architecture.py` fails the build if it does not).

### UC-PLT-D03 Reject a stale write with 412
- Capability: D, PF-04
- Actors and permission: Application pipeline.
- Preconditions: a competing write carries an expected version.
- Input: expected version.
- Output: a stale write changes nothing and returns precondition failed.
- Main flow: the data session compares versions at save.
- No-op / rejection / concurrency / retry: an unsupported lookup path fails closed, never skips the check.
- UI states: conflict.
- Rules: PFREQ034; AGENTS expected-version rule.
- Acceptance: Given version 4 stored, When a write arrives with 3, Then 412 and no change.
- Evidence: BE `EfRequestDataSession.cs` · FE conflict UI in feature packages · Design Final-States · Tests `EfRequestDataSessionExpectedVersionTests.cs`, `ExpectedVersionConcurrencyIntegrationTests.cs`, `ExpectedVersionArchitectureTests.cs`, `PreconditionFailedProblemTests.cs` · Real e2e `approvals.real.e2e.spec.ts` (indirect) · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` tests 2 and 5
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: `EfRequestDataSessionExpectedVersionTests`, `ExpectedVersionConcurrencyIntegrationTests`, `ExpectedVersionArchitectureTests`, `PreconditionFailedProblemTests`. Real: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` tests 2 and 5 (a write on an old item version answers 412 and the item keeps its version; a grant on an old version answers 412). Not every competing write of every context carries a version; each context's catalog owns that gap. Design: not applicable.

### UC-PLT-D04 Use the cache as derived state
- Capability: D, PF-04
- Actors and permission: Application services.
- Preconditions: Redis available.
- Input: key, value, expiry.
- Output: faster reads; never the source of truth.
- Main flow: read through `IRedisCacheService`; on miss read the database; invalidate after commit.
- No-op / rejection / concurrency / retry: a cache failure falls back to the database; a key without tenant or audience is refused by the caller's rule.
- UI states: n/a.
- Rules: PFREQ035; data ownership doc (cache is derived).
- Acceptance: Given Redis down, When a read runs, Then it still answers from the database.
- Evidence: BE `backend/src/Notrelix.Infrastructure/Caching/RedisCacheService.cs`, `CacheRegistration.cs`, `RedisHealthCheck.cs`, `backend/src/Notrelix.Application/Common/Caching/DerivedCacheExtensions.cs` (`GetOrLoadAsync`) · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Infrastructure.Tests/Services/DerivedCacheExtensionsTests.cs` · Real e2e none
- State: DONE — accepted by the platform lane under the 2026-11-19 coordinator DoD. The derived read cache is `IRedisCacheService.GetOrLoadAsync`: a read goes through the cache, falls back to the source on a miss and on any cache failure, and a failed store is ignored, so Redis down makes a read slower, never wrong. The caller names the key (it carries the tenant or audience) and invalidates it after the commit. Security state (OAuth state, step-up proofs, MFA challenges, refresh rotation ledger, MFA code-use guard) stays on the other `IRedisCacheService` methods and fails closed; that split is decided in Lane decisions. Tests `DerivedCacheExtensionsTests` (hit skips the source, miss loads and stores, Redis down still answers and a failed store is ignored, a cancelled read is not swallowed). Gap list: no feature reads through it yet; the first read cache names its key and its invalidation when it adopts the helper.

## Capability E: Migration, runtime initialization and configuration

### UC-PLT-E01 Apply migrations at deploy
- Capability: E, PF-05 Migration and database initialization
- Actors and permission: operator or CI, using the owner role (the runtime role cannot migrate).
- Preconditions: migration files committed.
- Input: migration set.
- Output: schema at the latest version, RLS policies in place.
- Main flow: 1. CI or operator runs migrations. 2. Host starts with the runtime role.
- No-op / rejection / concurrency / retry: a failed migration rolls back as a whole; applied migrations are never edited.
- UI states: n/a.
- Rules: PFREQ037 to PFREQ043; `docs/` migration owner (backend operations).
- Acceptance: Given a database with policies, When the newest migration runs, Then it succeeds and policies remain.
- Evidence: BE `backend/src/Notrelix.Infrastructure/Data/Migrations/`, `--migrate` and `--rls-apply` modes (`backend/src/Notrelix.API/Extensions/DatabaseStartupExtensions.cs`) · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Integration.Tests/Rls/PolicyCoverageTests.cs` (forced RLS and a policy on every table, after migrations), `backend/tests/Notrelix.Integration.Tests/Integration/RlsRuntimeEnforcementTests.cs` (`MigrateAsync` then policy apply), `backend/tests/Notrelix.Integration.Tests/Rls/MigrationUpgradeAndRecoveryTests.cs` (`NewestMigration_UpgradesADatabaseThatAlreadyHasPolicies_AndPoliciesRemain`: migrate to the previous migration, apply the pack, migrate to the newest, apply again, every table keeps forced RLS and a policy) · docs deploy order in `backend/docs/operations/migrations-and-data-change.md` section 12 · Real e2e none
- State: DONE (2026-12-13) under the 2026-11-19 coordinator DoD (feature built, focused test passes, merge gate; no real-stack run). The upgrade path is proved on every run: a scratch database is held one migration behind the chain with the pack applied, then the newest migration runs and the pack is applied again. Not done: a migrate-from-the-previous-release run per release boundary, because no release tag exists yet (see Lane decisions).

### UC-PLT-E02 Recover a dev database that failed a migration
- Capability: E, PF-05
- Actors and permission: developer or operator.
- Preconditions: a development database is stuck.
- Input: none.
- Output: a fresh database with all migrations.
- Main flow: recreate the database and re-run migrations (the failed migration rolled back as a whole).
- No-op / rejection / concurrency / retry: never used on shared data; development is not deployed.
- UI states: n/a.
- Rules: PFREQ040.
- Acceptance: Given a stuck database, When recreated, Then the app starts.
- Evidence: BE migration tooling · docs `backend/docs/operations/migrations-and-data-change.md` (recovery for a stuck development database, section 8), `Makefile` targets `dev-reset` and `dev-reset-full` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Integration.Tests/Rls/MigrationUpgradeAndRecoveryTests.cs` (`FailedMigration_RollsBackAsAWhole_AndARecreatedDatabaseStartsClean`) · Real e2e none
- State: DONE (2026-12-13) under the 2026-11-19 coordinator DoD (no real-stack run). `make dev-reset` is the accepted procedure (section 8 of the migrations doc says so). The test poisons the newest migration so it fails after its first statement, asserts nothing from it remains and it is not in the history, then migrates and applies the pack on a fresh database. Not done: starting the API process after the recreate; the fixture proves the database half only.

### UC-PLT-E03 Validate configuration at startup
- Capability: E, PF-05
- Actors and permission: host startup.
- Preconditions: options bound from configuration.
- Input: options for CSRF, realtime gateway, OAuth, MFA, email.
- Output: the host refuses to start on invalid options.
- Main flow: `IValidateOptions` and `ValidateOnStart` run before the first request.
- No-op / rejection / concurrency / retry: fail closed; message names the option, never the secret.
- UI states: n/a.
- Rules: PFREQ014, PFREQ040.
- Acceptance: Given an empty allowed-origin list with wildcard off, When started, Then the realtime options fail validation.
- Evidence: BE `CsrfOptionsValidator.cs`, `RealtimeGatewayOptionsValidator` (`RealtimeGatewayOptions.cs`), `OAuthRegistration.cs`, `MfaRegistration.cs`, `EmailRegistration.cs`, `RateLimitingOptionsValidator.cs`, `OutboxDispatchOptionsValidator` (`BackgroundJobsRegistration.cs`, `MessagingRegistration.cs`), `IntegrationsOptionsValidator` (`Integrations/Connections/IntegrationsOptions.cs`) · FE `frontend/apps/web/src/config/env.ts` · Design n/a · Tests `RealtimeGatewayUnitTests.cs`, `backend/tests/Notrelix.Infrastructure.Tests/Options/OutboxDispatchOptionsValidatorTests.cs`, `backend/tests/Notrelix.Infrastructure.Tests/Options/IntegrationsOptionsValidatorTests.cs`, `backend/tests/Notrelix.API.Tests/RateLimiting/RateLimitPolicyCatalogTests.cs` · Real e2e none
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). Startup validators added in this pass for the remaining options: `SecurityHeaderOptionsValidator` and `OAuthRedirectOptionsValidator` (`backend/src/Notrelix.API/Options/HostOptionsValidators.cs`, 15 tests in `HostOptionsValidatorTests`), `OutboxHealthCheckOptionsValidator` (`OutboxHealthCheck.cs`, 6 tests in `OutboxHealthCheckOptionsValidatorTests`), all with `ValidateOnStart`; the host still starts (`HealthEndpointTests` and `CorrelationIdProblemTests`, 12 passed on the real API factory). Forwarded-header settings already fail registration in non-Development when no proxy is configured (`AddApiForwardedHeaders`). Earlier note: Built: the options with a startup-breaking range or shape now use `ValidateOnStart` with a validator. The integrations webhook timeout gained one in this pass (1 to 120 seconds; 6 tests passed locally). Not validated, and they bind with their defaults: `SecurityHeaderOptions`, `OAuthRedirectOptions` URLs, forwarded-header settings, and the `OutboxHealthCheckOptions` thresholds.

## Capability F: Idempotency

### UC-PLT-F01 Replay the stored result for a retry with the same key
- Capability: F, PF-06 Idempotency
- Actors and permission: API filter and Application behavior.
- Preconditions: an unsafe request carries one `Idempotency-Key`.
- Input: key header, request body.
- Output: the first result is returned again; no second effect.
- Main flow: 1. `HttpIdempotencyEndpointFilter` checks the header. 2. `IdempotencyBehavior` claims the key under the actor and partition. 3. Stores the result.
- No-op / rejection / concurrency / retry: a missing, empty or repeated header is a typed 4xx; an in-flight duplicate answers "retry shortly with the same key".
- UI states: pending, success.
- Rules: PFREQ044 to PFREQ050.
- Acceptance: Given a create with key K, When it is sent twice, Then one record exists and both calls return it.
- Evidence: BE `backend/src/Notrelix.API/Idempotency/HttpIdempotencyEndpointFilter.cs`, `IdempotencyBehavior.cs` · FE api client sends keys · Design n/a · Tests `backend/tests/Notrelix.API.Tests/Idempotency/IdempotencyEndpointContractTests.cs` · Real e2e none specific · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 2
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: API `IdempotencyEndpointContractTests` (121 passed in the API filter with realtime, CSRF and precondition tests), Architecture `IdempotencyEndpointContractTests`. Real: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 2 (the same key twice returns the same item id and the board holds one; a write without a key answers a 4xx and creates nothing). Design: not applicable.

### UC-PLT-F02 Refuse a reused key with a different request
- Capability: F, PF-06
- Actors and permission: Application behavior.
- Preconditions: key stored with a fingerprint.
- Input: same key, different body.
- Output: conflict problem, no effect.
- Main flow: compare the request fingerprint; mismatch rejects.
- No-op / rejection / concurrency / retry: identical body is F01.
- UI states: error.
- Rules: PFREQ046; BE-PLT-016.
- Acceptance: Given key K used for body A, When K is sent with body B, Then conflict.
- Evidence: BE `IdempotencyBehavior.cs`, `IdempotencyPayloadMismatchException.cs`, `ProblemDetailsMapper.cs` · FE `frontend/packages/foundation/contracts/src/client/api-client.ts` · Design n/a · Tests `backend/tests/Notrelix.API.Tests/Idempotency/IdempotencyEndpointContractTests.cs` (`PayloadMismatch_Returns409TypedConflict`), `backend/tests/Notrelix.Application.Tests/Features/WorkManagement/BoardItems/UpdateBoardItemIdempotencyTests.cs`, `backend/tests/Notrelix.Integration.Tests/WorkManagement/WorkIdempotencyIntegrationTests.cs` (`SameKeyDifferentPayload_IsRejected_WithNoSecondEffect`, CI only) · FE `frontend/packages/foundation/contracts/src/client/__tests__/api-client.unit.test.ts` (conflict kind and code, one write sent) · Real e2e none
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). Earlier note: Built: a reused key with a different body answers 409 `idempotency_payload_mismatch` (API test: 10 passed locally; the integration test runs in CI), and the client maps it to a conflict AppError with its code (contracts node tests: 43 passed locally). No real e2e.

## Capability G: Outbox/inbox, message identity, background jobs

### UC-PLT-G01 Record a domain event in the outbox with the business change
- Capability: G, PF-07 Outbox, consumer deduplication and message identity
- Actors and permission: Application pipeline and `DomainEventInterceptor`.
- Preconditions: an aggregate raised a domain event in a committed transaction.
- Input: domain events.
- Output: a `MessagingOutboxMessage` row with a logical event id, in the same transaction; nothing is published before commit.
- Main flow: the interceptor maps events with `IntegrationEventCatalog`; the row is saved with the change.
- No-op / rejection / concurrency / retry: rollback drops both; the event id is stable across retries.
- UI states: n/a.
- Rules: PFREQ051, PFREQ052; BE-PLT-002, BE-PLT-005, BE-PLT-011, BE-PLT-055.
- Acceptance: Given a committed change, When the transaction ends, Then one outbox row with a stable id exists.
- Evidence: BE `backend/src/Notrelix.Infrastructure/Data/Interceptors/DomainEventInterceptor.cs`, `MessagingOutboxMessage.cs` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Integration.Tests/Data/OutboxDispatchContractTests.cs` · Real e2e `follow-notifications.real.e2e.spec.ts` (indirect) · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` tests 3 and 4
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: Integration `OutboxAtomicityTests`, `OutboxDispatchContractTests` (13 outbox tests passed 2026-11-03). Real: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` tests 3 and 4 (a committed item reaches another browser through outbox, consumer, Redis and gateway without a reload). Design and frontend: not applicable.

### UC-PLT-G02 Dispatch outbox messages with retry and a wake signal
- Capability: G, PF-07
- Actors and permission: `OutboxDispatcher` (background worker).
- Preconditions: pending rows.
- Input: batch of 20, poll every second or on the wake signal.
- Output: rows marked dispatched; failures retried with backoff.
- Main flow: 1. Claim a batch with a lease. 2. Publish. 3. Mark done or schedule retry.
- No-op / rejection / concurrency / retry: up to 5 retries with backoff to 60 seconds; broker outage does not erase committed intent.
- UI states: n/a.
- Rules: PFREQ053; BE-PLT-018, BE-PLT-019, BE-PLT-055.
- Acceptance: Given a broker outage, When it ends, Then pending rows are delivered once.
- Evidence: BE `backend/src/Notrelix.Infrastructure/BackgroundJobs/OutboxDispatcher.cs`, `Messaging/OutboxWakeSignal.cs` · FE n/a · Design n/a · Tests `OutboxDispatchContractTests.cs`, `OutboxClaimReclaimTests.cs`, `ProductionGraphTests.cs` · Real e2e `follow-notifications.real.e2e.spec.ts` (indirect) · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` tests 3 and 4; Infrastructure `OutboxDispatchOptionsValidatorTests` 7
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: Integration `OutboxDispatchContractTests` (retry with backoff then dead letter, expired lease reclaim, dedup, atomic completion), `OutboxClaimReclaimTests`, `ProductionGraphTests`. The unordered batch size, the lease and the poll interval are now validated options (`OutboxDispatchOptionsValidatorTests` 7). The retry budget and backoff stay row properties. Real: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` tests 3 and 4. Design and frontend: not applicable.

### UC-PLT-G03 Deduplicate a consumer effect by event and consumer
- Capability: G, PF-07
- Actors and permission: `DeduplicationConsumeFilter`.
- Preconditions: a consumer with a stable name.
- Input: message with event id.
- Output: effect runs once per `(EventId, ConsumerName)`.
- Main flow: claim in `MessagingProcessedEvent`; run; mark processed; a duplicate finds it processed and skips.
- No-op / rejection / concurrency / retry: duplicate delivery is expected, not corruption; a claim in flight raises `MessageClaimInFlightException` and retries; an identity conflict is distinct from a duplicate.
- UI states: n/a.
- Rules: PFREQ054 to PFREQ056; BE-PLT-007, BE-PLT-014 to BE-PLT-017.
- Acceptance: Given the same event twice, When consumed, Then the effect happens once.
- Evidence: BE `DeduplicationConsumeFilter.cs`, `MessageDeduplicationStore.cs` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Integration.Tests/Messaging/DeduplicationConsumeFilterIntegrationTests.cs`, `DeduplicationConsumeFilterClaimLeaseTests.cs` · Real e2e none
- State: DONE — accepted by the platform lane under the 2026-11-19 coordinator DoD. Built and tested for consumer effects: `DeduplicationConsumeFilterIntegrationTests` (duplicate claim and concurrent claims, one winner; CI only) and `DeduplicationConsumeFilterClaimLeaseTests`. The owner question (which external provider effects need their own claim and what identity) is decided: an effect that leaves the database and cannot roll back with the consumer's transaction owns its claim through `IProviderEffectClaimStore` under the identity `(message id, consumer endpoint name)`, or, where the receiver can dedupe, sends a stable delivery id. Today that is the n8n dispatch consumer (claim store) and the outgoing webhook consumer (`X-Notrelix-Delivery` delivery id); see Lane decisions.

### UC-PLT-G04 Recover a stale processing claim
- Capability: G, PF-07
- Actors and permission: consumer filter and dispatcher.
- Preconditions: a worker crashed holding a claim.
- Input: claim older than its lease.
- Output: the claim is taken over once; an active lease is never taken.
- Main flow: `TryReclaimStaleProcessingAsync` updates only a stale `Processing` row, one winner.
- No-op / rejection / concurrency / retry: concurrent reclaimers affect zero rows except one.
- UI states: n/a.
- Rules: BE-PLT-013; PFREQ057.
- Acceptance: Given a claim older than the lease, When two workers race, Then exactly one resumes it.
- Evidence: BE `MessageDeduplicationStore.cs` · FE n/a · Design n/a · Tests `OutboxClaimReclaimTests.cs` (`Claim_ReclaimsExpiredLease_ButNeverActiveLease`), `DeduplicationConsumeFilterClaimLeaseTests.cs` · Real e2e none
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). Earlier note: Built: the lease reclaim is tested at the store and consume-filter level: `OutboxClaimReclaimTests` (`CrashAfterClaim_BeforeEffect_StaleClaimIsReclaimedAndEffectRunsOnce`, `CrashAfterEffectCommit_BeforeCompletion_ReclaimDoesNotDuplicateEffect`, `Claim_ReclaimsExpiredLease_ButNeverActiveLease`) and `DeduplicationConsumeFilterClaimLeaseTests` (`OnlyOneRedeliveryWinsTheReclaim_TheOtherSeesRenewedLease`). Crash points are simulated in code, not through a live broker; that is not an e2e subject.

### UC-PLT-G05 Send queued email from the email outbox
- Capability: G, PF-07
- Actors and permission: `EmailDispatcher`.
- Preconditions: `EmailOutboxMessage` rows.
- Input: pending email rows.
- Output: sent mail and delivery attempts recorded.
- Main flow: claim, send, record the attempt, retry on failure.
- No-op / rejection / concurrency / retry: a repeated send is guarded by the row state.
- UI states: n/a.
- Rules: BE-PLT-018, BE-PLT-045.
- Acceptance: Given a failing mail server, When it recovers, Then the mail is sent once.
- Evidence: BE `BackgroundJobs/EmailDispatcher.cs`, `Data/Notifications/EmailOutboxMessage.cs` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Infrastructure.Tests/Notifications/EmailOutboxMessageTests.cs` (`SentMessage_CannotBeSettledAgain_SoTheMailIsNotSentTwice`, `FailedAttempt_IsRetried_AndTheRecoveredAttemptSendsOnce`, `StaleLease_CannotSettleAMessageTakenOverByAnotherWorker`) · Real e2e `email-confirmation.real.e2e.spec.ts` (indirect) Tests `backend/tests/Notrelix.Integration.Tests/Messaging/EmailDispatcherLoopIntegrationTests.cs` (`A_queued_mail_is_sent_once_and_its_attempt_is_recorded`, `A_mail_whose_first_send_fails_is_retried_on_the_next_poll_and_sent_once`).
- State: DONE — accepted by the platform lane under the 2026-11-19 coordinator DoD. The row rules are unit-tested (`EmailOutboxMessageTests`). The gap, that the dispatcher's claim and send loop had no test, is closed by `EmailDispatcherLoopIntegrationTests` (CI only, real database as the worker login, the hosted dispatcher itself): a queued mail is sent once and its attempt is recorded even after a further poll, and a mail whose first send fails is retried by the next poll and sent once, with its attempts recorded as Failed then Sent.

### UC-PLT-G06 Run housekeeping jobs under a tenant-safe scope
- Capability: G, PF-07 (background work, BE-PLT-027)
- Actors and permission: hosted services: attachment and avatar object reapers, security activity retention.
- Preconditions: services registered in `BackgroundJobsRegistration.cs`.
- Input: schedule.
- Output: orphan objects and expired security activity removed.
- Main flow: each job scans in bounded batches and deletes by policy.
- No-op / rejection / concurrency / retry: nothing to do is a no-op; a failure is logged and the next tick retries; scale-out needs occurrence identity (BE-PLT-040).
- UI states: n/a.
- Rules: BE-PLT-027, BE-PLT-040, BE-PLT-041.
- Acceptance: Given an orphan object older than its grace period, When the job runs, Then it is deleted and a live object is kept.
- Evidence: BE `AttachmentObjectReaperService.cs`, `AvatarObjectReaperService.cs`, `SecurityActivityRetention.cs` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Infrastructure.Tests/Storage/AttachmentObjectReaperTests.cs` (orphan past grace removed, in-flight upload kept, second run deletes nothing, other tenant's prefix kept), `backend/tests/Notrelix.Infrastructure.Tests/Storage/AvatarObjectReaperTests.cs` · Real e2e none
- State: DONE — accepted by the platform lane under the 2026-11-19 coordinator DoD. The attachment reaper, avatar reaper and security activity retention now each state in their class comment their tenant scope, batch bound and occurrence identity, and each pass writes one 'pass finished' log record with its counts, even when they are all zero (`AttachmentObjectReaperTests.Pass_WritesOneRunRecordWithTheCounts_EvenWhenNothingWasToDo`). Occurrence identity and run history are decided: see Lane decisions. The idempotent, bounded deletes and the two-instance safety stay proven by the earlier tests.

### UC-PLT-G07 Sweep due-date and onboarding drafts
- Capability: G, PF-07
- Actors and permission: `DueDateNotificationService`, `OnboardingDraftSweepService`.
- Preconditions: items with due dates; abandoned drafts.
- Input: schedule.
- Output: due-date notifications created once; stale drafts removed.
- Main flow: scan per tenant, create notification through the owning context's port, mark done.
- No-op / rejection / concurrency / retry: the same occurrence is created once (occurrence identity); a failure retries.
- UI states: notification shows in the inbox.
- Rules: BE-PLT-027, BE-PLT-040.
- Acceptance: Given an item due tomorrow, When the sweep runs twice, Then one notification exists.
- Evidence: BE `DueDateNotificationSweep.cs`, `OnboardingDraftSweep.cs` · FE inbox · Design Final-Inbox · Tests `backend/tests/Notrelix.Integration.Tests/Collaboration/DueDateNotificationsIntegrationTests.cs` (`Pass_NotifiesAssigneesOfItemsDueTomorrowAndOverdue_OnceEach_AndASecondPassAddsNothing`, `Pass_TellsNobodyWhoCannotSeeTheItemsBoard`), `backend/tests/Notrelix.Integration.Tests/Workspaces/OnboardingIntegrationTests.cs` (`DraftSweep_DeletesOnlyExpiredDrafts_InBatches_UnderTheWorkerScope_...`) · Real e2e none
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). Earlier note: Built: a due item notifies each assignee once, a second pass adds nothing, members who cannot see the board are not told, and expired drafts are swept in batches under the worker scope. Integration tests run in CI; they were read, not run here.

### UC-PLT-G08 Realtime fan-out after commit
- Capability: G, PF-07
- Actors and permission: realtime publisher.
- Preconditions: a committed fact worth notifying.
- Input: notification with stream key and version.
- Output: a notify-only message to connected clients; no resource data.
- Main flow: after commit the publisher writes to Redis; the gateway delivers to authorized subscribers.
- No-op / rejection / concurrency / retry: a publish failure never changes source truth (BE-PLT-059); clients recover by REST.
- UI states: live, stale.
- Rules: BE-PLT-059; PFREQ065.
- Acceptance: Given Redis down, When a change commits, Then the change stands and clients recover on reconnect.
- Evidence: BE `backend/src/Notrelix.Infrastructure/Realtime/RedisRealtimePublisher.cs`, `Messaging/DevNullRealtimePublisher.cs` · FE realtime client · Design n/a · Tests `backend/tests/Notrelix.API.Tests/Realtime/RealtimeGatewayEndpointTests.cs` · Real e2e none · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` tests 3 and 4 (fan-out after commit and recovery by REST on the real stack); Integration `OutboxAtomicityTests`, `OutboxDispatchContractTests`, `RealtimeResourceChangedConsumerIntegrationTests.Publisher_Failure_Propagates_Out_Of_Consumer` · Redis-outage proof (2026-11-03, owner decision: revocation stays fail-closed, the answer is 503 `auth.revocation_unavailable`, retryable): API `RevocationStoreUnavailableTests` 2 (real JwtBearer pipeline and the real revocation service over a Redis that throws: 503 with the problem shape and `Retry-After`, no handler ran; the same token with Redis up reaches the handler), `GlobalExceptionHandlerTests` 1, Infrastructure `JwtBlacklistServiceTests` 1 (the three revocation reads raise the typed exception, never read as not revoked); web `auth-guard.component.test.tsx` 1 (a 503 of this kind is the session-could-not-be-read screen with a retry, never sign-in); real stack `platform-foundations.real.e2e.spec.ts` test 7: Redis container stopped, a read and a write answer 503 with `Retry-After`, the write changes nothing, the reloaded app shows the retry screen and stays signed in, and with Redis back the retry opens the board
- State: DONE: set by the foundation finish lane pull request 2026-11-03. Owner decision 2026-11-03: with Redis down the token revocation check stays fail-closed (a request is never let through when revocation cannot be read) and the answer is a retryable 503 `auth.revocation_unavailable` with `Retry-After` instead of 500. A change committed before the outage stands and clients recover by REST (the outbox suites and tests 3 and 4 of `platform-foundations.real.e2e.spec.ts`); while Redis is down no authenticated request can commit, by that decision. The cost is a 5 s wait per request before the 503 (the Redis connect backlog); shortening it is an operations setting, not a contract.

## Capability H: Ordered delivery and poison handling

### UC-PLT-H01 Hold a later version behind a failed earlier one in a stream
- Capability: H, PF-08 Ordered delivery and poison handling
- Actors and permission: outbox dispatcher.
- Preconditions: messages carry a stream and a version.
- Input: claim attempt.
- Output: a failed earlier version blocks later versions of the same stream; other streams continue.
- Main flow: the claim query skips a stream with an earlier failed or unprocessed version.
- No-op / rejection / concurrency / retry: processed earlier versions release the stream.
- UI states: n/a.
- Rules: PFREQ058 to PFREQ064; BE-PLT-023, BE-PLT-024.
- Acceptance: Given version 1 failed, When version 2 is ready, Then version 2 waits.
- Evidence: BE `OutboxDispatcher.cs` claim · FE n/a · Design n/a · Tests `OutboxClaimReclaimTests.cs` (`Claim_FailedEarlierVersion_BlocksLaterVersionOfSameStream`, `Claim_ProcessedEarlierVersion_ReleasesLaterVersion_AndUnrelatedStreams`) · Real e2e none
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). Earlier note: Built: the outbox claim skips a stream with an earlier failed or unprocessed version and releases it when that version is processed (`OutboxClaimReclaimTests`, `Claim_FailedEarlierVersion_BlocksLaterVersionOfSameStream`, `Claim_ProcessedEarlierVersion_ReleasesLaterVersion_AndUnrelatedStreams`). This covers the outbox leg only; broker consumer ordering is an owner decision (H03, H04).

### UC-PLT-H02 Retry with backoff, then dead-letter
- Capability: H, PF-08
- Actors and permission: outbox dispatcher.
- Preconditions: a message fails.
- Input: failure.
- Output: retries up to the limit, then `Failed` with `RetryCount` at the limit (dead letter); it is kept, not deleted.
- Main flow: transient failures retry; exhausted rows stay as evidence.
- No-op / rejection / concurrency / retry: a retry keeps the logical id; the circuit breaker is degraded, not fake success.
- UI states: n/a.
- Rules: BE-PLT-018 to BE-PLT-022.
- Acceptance: Given a permanent failure, When retries are exhausted, Then the row is dead-lettered and visible to health.
- Evidence: BE `OutboxDispatcher.cs`, `OutboxHealthCheck.cs` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Integration.Tests/Data/OutboxDispatchContractTests.cs` (`PublisherFailure_StaysRetryable_WithBackoff_ThenDeadLetters`), `backend/tests/Notrelix.Infrastructure.Tests/Observability/OutboxHealthCheckTests.cs` (a dead letter answers Unhealthy) · Real e2e none
- State: DONE — accepted by the platform lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). Built: retry with backoff, dead-lettering at the limit and the health signal (`OutboxDispatchContractTests`, `OutboxHealthCheckTests`), and the operator action the earlier owner question asked for: a dead letter is listed, requeued or discarded from the operator console (H05, `OperatorDeadLetterIntegrationTests`, CI only). Gap list: only the missing operator action, now closed. See Lane decisions.

### UC-PLT-H03 Declare ordering for every consumer
- Capability: H, PF-08
- Actors and permission: Architecture test (CI).
- Preconditions: every `IConsumer<T>` in Infrastructure.
- Input: source.
- Output: the build fails when a consumer lacks `OrderingNotApplicableAttribute` with a reason.
- Main flow: the architecture test scans consumers.
- No-op / rejection / concurrency / retry: a consumer that needs ordering declares `OrderedDeliveryAttribute` instead (H04); it carries exactly one of the two, and its registry entry sets `OrderingRequired` to match.
- UI states: n/a.
- Rules: PFREQ058; BE-PLT-023.
- Acceptance: Given a new consumer without the attribute, When CI runs, Then it fails.
- Evidence: BE `OrderingNotApplicableAttribute.cs` · FE n/a · Design n/a · Tests Architecture tests for consumers (`backend/tests/Notrelix.Architecture.Tests/Events/PublicEventContractArchitectureTests.cs` and neighbours) · Real e2e none
- State: DONE — accepted by the platform lane. The enforcing test is `backend/tests/Notrelix.Architecture.Tests/PlatformMessaging/ConsumerOrderingDeclarationTests.cs` (`EveryProductionConsumer_DeclaresOrderingExplicitly`: every `IConsumer<T>` in Infrastructure carries `OrderingNotApplicableAttribute` with a reason of at least 40 characters, over more than 40 real consumers, so it cannot pass on an empty set; the rule's own violation finder is also tested). The earlier gap, that the exact test name was not confirmed, is closed by naming it here.

### UC-PLT-H04 Deliver in order a consumer that needs it
- Capability: H, PF-08
- Actors and permission: Platform.
- Preconditions: a consumer whose invariant depends on order, declared `OrderedDeliveryAttribute`, whose events carry `OrderedStreamAttribute`.
- Input: stream identity (the aggregate id) and a contiguous sequence (the per-aggregate outbox sequence).
- Output: in-order effect; gaps observable (a log line when an event is parked, rows in `messaging.parked_events`, dead letters with a reason).
- Main flow: 1. In the producing transaction the outbox interceptor reserves the next versions of the aggregate's stream through `ops.next_stream_versions` and writes `stream_key` (`Call:{id}`) and `stream_version` on the outbox row; the dispatcher already publishes a stream in version order and now carries both on the message as headers. 2. `OrderedDeliveryConsumeFilter` (after the tenant filter, before deduplication) reads the consumer's durable cursor for the stream. 3. Version = cursor + 1: the consumer runs, then the cursor moves. 4. Version <= cursor: a duplicate, dropped. 5. Version > cursor + 1: the event is parked durably and acknowledged; when the cursor reaches its predecessor it is sent back to the consumer's own endpoint and applied in order. 6. First consumer: `ChatCallParticipantPermissionChangedConsumer` (stream = the call), whose last applied right to publish wins.
- No-op / rejection / concurrency / retry: a failed consumer leaves the cursor, so the retry is the same version; a crash after the consumer and before the cursor redelivers and deduplication skips the effect; a duplicate of the last applied event also releases a parked successor (heals a crash before the release); a delivery that parks while its predecessor finishes re-checks the cursor and releases itself. A gap that never closes: after 300 s (`Messaging:OrderedDelivery:GapTimeoutSeconds`) the sweeper dead-letters the parked events with reason `GapTimeout`, and a stream holds at most 64 parked events per consumer (`MaxParkedPerStream`), the next one is dead-lettered at once with `ParkedCapExceeded`; the cursor stays, so a late predecessor is still applied in order. A message of an ordered consumer without a stream position is refused.
- UI states: n/a.
- Rules: BE-PLT-023 to BE-PLT-025; PFREQ059.
- Acceptance: Given the decision, When events arrive out of order, Then the effect is applied in order or the gap is raised.
- Evidence: BE `OrderedDeliveryConsumeFilter.cs`, `PostgresOrderedStreamStore.cs`, `OrderedStreamGapSweeper.cs`, `StreamVersionAllocator.cs` with `DomainEventInterceptor.cs`, `045_ordered_delivery.sql` (`ops.next_stream_versions`, worker-only tables), migration `AddOrderedDelivery` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Infrastructure.Tests/Messaging/OrderedDeliveryConsumeFilterTests.cs` (in order, early event parked then released in order, payload survives the round trip, duplicate dropped, failed consumer keeps the cursor, gap timeout dead-letters and a late predecessor still applies, parked cap, park/finish race, missing position refused, non-ordered endpoint untouched), `OrderedStreamResolverTests.cs`, Integration `Rls/OrderedDeliveryRealRoleTests.cs` (the store under the worker login; the application login reads and writes none of the three tables; contiguous versions for a member, refused for a non-member and a foreign stream, a concurrent writer waits for the commit and a rollback returns its versions; the interceptor gives a call's permission changes versions 1, 2, 3), Architecture `ConsumerOrderingDeclarationTests.cs` (exactly one declaration, registry `OrderingRequired` matches, ordered consumers consume only `[OrderedStream]` events, registry endpoint equals the MassTransit endpoint) · Real e2e none
- State: DONE — accepted by the platform ordered-delivery lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). Not covered: the outbox, broker and filter chain was not run together on a real broker (the filter is proven against a simulated endpoint and the store and allocation on the real roles); operator requeue of a dead-lettered parked event is H05; one consumer is ordered so far.

### UC-PLT-H05 Inspect, requeue or replay dead letters (enterprise baseline)
- Capability: H, PF-08
- Actors and permission: platform operator with an audited system principal.
- Preconditions: dead-lettered rows exist.
- Input: selection, action (requeue, discard with reason, replay window).
- Output: rows handled; every action audited; replay is not "republish everything".
- Main flow: operator lists by age and consumer, inspects metadata before payload, acts.
- No-op / rejection / concurrency / retry: requeue keeps the logical id; a replay advances its checkpoint only after success; forced replay is a governed operation.
- UI states: operator tooling (no product UI).
- Rules: BE-PLT-032 to BE-PLT-035, BE-PLT-044, BE-PLT-053.
- Acceptance: Given a dead letter, When requeued, Then it is delivered once and the action is audited.
- Evidence: BE `backend/src/Notrelix.Platform/Messaging/Operations/ReplayEngine.cs` (not wired) · FE none · Design n/a · Tests `backend/tests/Notrelix.Platform.Tests/` · Real e2e none Built 2026-12-13: BE `backend/src/Notrelix.Infrastructure/Operators/OperatorDeadLetters.cs`, `Data/Rls/RlsSqlScripts/047_operator_dead_letters.sql`, `Endpoints/Operator/OperatorEndpointMappings.cs` · FE `frontend/apps/operator/src/screens/dead-letters.tsx` · Tests `backend/tests/Notrelix.Integration.Tests/Operators/OperatorDeadLetterIntegrationTests.cs`.
- State: DONE — accepted by the platform lane under the 2026-11-19 coordinator DoD. Built end to end in the operator console: `GET /operator/v1/outbox/dead-letters` (metadata and a masked error, never a payload), `POST .../{id}/requeue` (status Pending, fresh budget, same event id so a consumer's dedup record still applies and the effect happens once) and `POST .../{id}/discard` (row kept as evidence, an ordered stream it blocked moves on). Each needs an operator token and a reason, and writes an operator audit row in the same transaction; the operator login has no table privilege on the outbox, only two owner-defined functions (`047_operator_dead_letters.sql`). The Dead letters screen in `frontend/apps/operator` lists them with Requeue and Discard. Tests (CI only) `OperatorDeadLetterIntegrationTests`. Gap list: list, requeue, discard, audit, no workspace exposure all closed; bounded replay of already Processed messages is not built, see the PROPOSAL in Lane decisions.

## Capability I: Realtime connection and recovery

### UC-PLT-I01 Open an authenticated realtime connection
- Capability: I, PF-09 Realtime transport and recovery
- Actors and permission: web or mobile runtime and the gateway (`GET /api/v1/realtime`, authenticated, WebSocket).
- Preconditions: signed in; origin allowed; per-user connection limit (8) not exceeded.
- Input: WebSocket upgrade with credentials.
- Output: a `ready` frame; notify-only frames after that.
- Main flow: 1. Origin policy. 2. Credential validation. 3. Limit lease. 4. `ready`.
- No-op / rejection / concurrency / retry: a bad origin is refused; bad credentials close with 4401; over the limit refuses.
- UI states: connecting, connected, offline.
- Rules: PFREQ065, PFREQ066; realtime doc.
- Acceptance: Given a disallowed origin, When it upgrades, Then it is refused.
- Evidence: BE `backend/src/Notrelix.API/Realtime/RealtimeGatewayEndpoint.cs`, `RealtimeConnection.cs` · FE `frontend/packages/foundation/realtime/src/transport/`, `frontend/packages/runtimes/web/src/realtime/` · Design BC-Realtime-1440 · Tests `backend/tests/Notrelix.API.Tests/Realtime/RealtimeGatewayEndpointTests.cs`, `RealtimeConnectionTests.cs`, `realtime-gateway.unit.test.ts` · Real e2e none · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 3
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: API `RealtimeGatewayEndpointTests`, `RealtimeConnectionTests` (in the 121). Frontend: `realtime-gateway.unit.test.ts`. Real: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 3 (a foreign origin is refused 403, no credentials 401, the member's own cookie and origin upgrade 101, and a change by the owner shows on the member's open board). Design: `BC-Realtime-*` is the board connection notice, owned by the Work Management connection-state use case; this use case draws no screen.

### UC-PLT-I02 Subscribe to a scope with authorization
- Capability: I, PF-09
- Actors and permission: client; gateway authorizes each subscription.
- Preconditions: connection ready.
- Input: `subscribe` frame with id and scope.
- Output: `subscribed`, or `subscription-error` with a code (`subscription_denied`, `unsupported_scope`, `subscription_limit`).
- Main flow: authorizer checks the scope; the subscription is added; events arrive.
- No-op / rejection / concurrency / retry: a duplicate subscription id conflicts; limit 50 per connection.
- UI states: subscribed, denied.
- Rules: PFREQ067; BE-PLT-059.
- Acceptance: Given a workspace the user cannot read, When subscribed, Then `subscription_denied`.
- Evidence: BE `RealtimeAuthorization.cs`, `RealtimeProtocol.cs` · FE `frontend/apps/web/src/providers/realtime-lifecycle.tsx` · Design BC-Realtime-1440 · Tests `RealtimeGatewayHarness.cs`, `RealtimeGatewayUnitTests.cs` · Real e2e none · Foundation lane proof: `frontend/e2e/real/workspace-read-and-lists.real.e2e.spec.ts` realtime test
- State: DONE: set by the foundation lane pull request 2026-11-03. Backend: `RealtimeGatewayHarness`, `RealtimeGatewayUnitTests`. Real: `frontend/e2e/real/workspace-read-and-lists.real.e2e.spec.ts` (a stranger's subscription is `subscription_denied` with no event frame; a member's is acknowledged and ends when the member is removed). Design: not applicable.

### UC-PLT-I03 Keep the connection alive and reconnect
- Capability: I, PF-09
- Actors and permission: gateway and client.
- Preconditions: connected.
- Input: pings every 25 seconds, idle timeout 75 seconds, lifetime 1 hour.
- Output: a live connection, or a close code (1013 slow consumer, 4408 heartbeat timeout) followed by a reconnect.
- Main flow: client answers pings; on close it reconnects with a jittered backoff.
- No-op / rejection / concurrency / retry: reconnect resubscribes and then resyncs (I04).
- UI states: connected, reconnecting, offline.
- Rules: PFREQ068, PFREQ069.
- Acceptance: Given a dropped network, When it returns, Then the client reconnects and resubscribes.
- Evidence: BE `RealtimeGatewayOptions.cs`, `RealtimeConnection.cs` · FE `frontend/packages/foundation/realtime/src/connection/reconnect-policy.ts` · Design BC-Realtime-768-320 · Tests `reconnect-policy.unit.test.ts`, `realtime-client.unit.test.ts` · Real e2e none · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 4
- State: DONE: set by the foundation lane pull request 2026-11-03. Frontend: `reconnect-policy.unit.test.ts`, `realtime-client.unit.test.ts` RT-006 to RT-013. Real: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 4 (the socket is closed from the network side; the client reconnects, subscribes again and shows an item written while it was away without a reload). Design: the `BC-Realtime-768-320` pill is the board connection notice of the Work Management connection-state use case; this use case draws no screen.

### UC-PLT-I04 Recover from a gap, duplicate or reset
- Capability: I, PF-09
- Actors and permission: client.
- Preconditions: the client keeps the last `streamVersion` per `streamKey`.
- Input: an event whose version is not previous plus one, or a resubscription ack.
- Output: the workspace scope is revalidated over REST; a duplicate is ignored.
- Main flow: 1. Checkpoint compares versions. 2. Gap or reset triggers recovery. 3. `handleWorkspaceRecovery` invalidates the workspace query prefix and the unread count.
- No-op / rejection / concurrency / retry: realtime is never durable truth; permission loss shows as a forbidden REST answer.
- UI states: stale, reconnecting, refreshed.
- Rules: PFREQ070, PFREQ071; FE-RT-027.
- Acceptance: Given version 5 then 8, When the gap is seen, Then the workspace refetches and shows current data.
- Evidence: BE `RealtimeProtocol.cs` · FE `frontend/apps/web/src/realtime/workspace-recovery-policy.ts`, `stream-checkpoint` · Design BC-Realtime-1440 · Tests `stream-checkpoint.unit.test.ts` · Real e2e none · Foundation lane proof: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 4; `realtime-invalidation.integration.test.ts` 3
- State: DONE: set by the foundation lane pull request 2026-11-03. Frontend: `stream-checkpoint.unit.test.ts`; new `realtime-invalidation.integration.test.ts` case: three gaps in a row while the server keeps changing converge the open screen to the latest state with no refetch loop. Real: `frontend/e2e/real/platform-foundations.real.e2e.spec.ts` test 4 (one event frame is withheld from the page; the next one shows the gap and the board is read again over REST, so both items show). The whole workspace prefix still refetches on every gap (an efficiency choice, not a correctness gap). Design: as UC-PLT-I03.

### UC-PLT-I05 Close a subscription when permission is lost
- Capability: I, PF-09
- Actors and permission: gateway.
- Preconditions: an active subscription.
- Input: re-authorization every 60 seconds.
- Output: `subscription_revoked` for a lost scope; credential failure closes the connection.
- Main flow: periodic re-check; revoke frames; client recovers by REST.
- No-op / rejection / concurrency / retry: authorization unavailable gives `authorization_unavailable`, not an open door.
- UI states: denied, stale.
- Rules: PFREQ067; BE-PLT-048.
- Acceptance: Given a removed member, When the next check runs, Then their subscription is revoked.
- Evidence: BE `RealtimeAuthorization.cs`, `RealtimeConnection.cs` · FE recovery policy · Design BC-Realtime-1440 · Tests `backend/tests/Notrelix.API.Tests/Realtime/RealtimeConnectionTests.cs` (`Revoked_membership_ends_the_subscription_at_the_next_reauthorization`, `A_workspace_access_signal_revokes_the_subscription_at_once_without_waiting_for_the_periodic_pass`, `Reauthorization_failure_fails_closed_and_drops_the_subscription`, `Revoked_credentials_close_the_connection_with_4401`) · Real e2e none
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). Earlier note: Built: a removed member's subscription is revoked at the next reauthorization with `subscription_revoked`, a failed check drops it (fail closed), and revoked credentials close with 4401 (gateway tests; the revocation is not shown in a browser, which is not required here).

## Capability J: API, OpenAPI and generated contracts

### UC-PLT-J01 Export OpenAPI and regenerate the client
- Capability: J, PF-10 API, OpenAPI and generated contracts
- Actors and permission: CI and developers.
- Preconditions: an endpoint change.
- Input: source.
- Output: tracked OpenAPI artifact and a regenerated `frontend/packages/foundation/contracts/src/generated/rest/schema.ts`; a drift check fails when they differ.
- Main flow: export, generate, check drift.
- No-op / rejection / concurrency / retry: generated files are never hand-edited.
- UI states: n/a.
- Rules: PFREQ072 to PFREQ078; NRX-008.
- Acceptance: Given a new route, When the producer is regenerated, Then the frontend type exists and the drift check passes.
- Evidence: BE `backend/tests/Notrelix.Architecture.Tests/EndpointContracts/OpenApiConventionTests.cs` · FE `pnpm codegen:check` · Design n/a · Tests `backend/tests/Notrelix.API.Tests/Contracts/` · Real e2e used by all (typed client)
- State: DONE — Lane 2026-12-06 (branch feat/platform-web). Backend: Architecture `OpenApiConventionTests` and `IdempotencyEndpointContractTests` (8 passed) and the API `Notrelix.API.Tests.Contracts` namespace (293 passed: OpenAPI shape tests per route family). Frontend: `turbo codegen --force` regenerates `schema.ts` with no diff (`git diff --exit-code` exit 0), and `pnpm codegen:check` runs on every pull request (`.github/workflows/ci.yml` step "codegen:check"), not only per release candidate. Design: not applicable.

### UC-PLT-J02 Return one error shape for every failure
- Capability: J, PF-10
- Actors and permission: API.
- Preconditions: any failure.
- Input: exception or validation result.
- Output: a problem-details body with a stable code; no stack or secret.
- Main flow: `GlobalExceptionHandler` and `ProblemDetailsMapper` map; the client maps to a toast or an inline state.
- No-op / rejection / concurrency / retry: 412 and idempotency conflicts have typed problems.
- UI states: error, conflict, permission denied.
- Rules: PFREQ074.
- Acceptance: Given a validation failure, When returned, Then it lists field errors in problem-details.
- Evidence: BE `backend/src/Notrelix.API/ErrorHandling/ProblemDetailsMapper.cs` · FE `frontend/packages/foundation/contracts/src/client/api-client.ts`, `frontend/apps/web/src/providers/query-error-policy.ts` · Design Final-States · Tests `GlobalExceptionHandlerTests.cs`, `api-client.unit.test.ts` · Real e2e every spec indirectly
- State: DONE — Lane 2026-12-06 (branch feat/platform-web). Backend: `GlobalExceptionHandlerTests` now also proves a stale `If-Match` answers 412 with its own stable code and type, and an idempotency key reused with another payload answers 409 `idempotency_payload_mismatch` (not the plain conflict code); validation lists field errors, unknown failures answer 500 without a stack, and `traceId` and `instance` are present (28 passed with the rate-limit classes). Frontend: `api-client.unit.test.ts` and the query error policy (node suite passed). Design: the error, conflict and permission states use the shared feedback primitives (axe scan passed, see L01).

### UC-PLT-J03 Rate-limit before and after authentication
- Capability: J, PF-10
- Actors and permission: API middleware.
- Preconditions: any request.
- Input: client address, credential, policy tier.
- Output: 429 with retry information above the limit.
- Main flow: `PreAuthenticationRateLimitMiddleware` then `AuthenticatedRateLimitMiddleware`.
- No-op / rejection / concurrency / retry: retry after the window.
- UI states: error with wait time.
- Rules: PFREQ076.
- Acceptance: Given the limit exceeded, When another request arrives, Then 429.
- Evidence: BE `Middleware/PreAuthenticationRateLimitMiddleware.cs`, `AuthenticatedRateLimitMiddleware.cs` · FE error policy · Design Final-States · Tests `backend/tests/Notrelix.API.Tests/RateLimiting/RateLimitTiersTests.cs`, `RateLimitPolicyCatalogTests.cs` · Real e2e none
- State: DONE — Lane 2026-12-06 (branch feat/platform-web). Backend: `RateLimitTiersTests` and `RateLimitPolicyCatalogTests` pass: the credential and CSRF tiers answer 429 with `Retry-After` per client address (`PreAuthenticationRateLimitMiddleware`), the sensitive tier answers 429 per signed-in user (`AuthenticatedRateLimitMiddleware`) and answers 401, not a failure, without a session. Frontend: the query error policy retries a `rate_limited` answer at most twice and shows the wait through the problem body. Real e2e runs with limits relaxed, which is not a gap here.

## Capability K: Frontend query/server-state foundation

### UC-PLT-K01 Scope every cached query by global, account or workspace
- Capability: K, PF-11 Frontend query/server-state foundation
- Actors and permission: frontend runtime.
- Preconditions: a query is defined.
- Input: owner, scope, resource.
- Output: a key with the scope; workspace keys include the workspace id.
- Main flow: helpers `workspaceQueryKey` and account helpers build keys.
- No-op / rejection / concurrency / retry: a key without scope is a lint or test failure.
- UI states: n/a.
- Rules: PFREQ079 to PFREQ085; FE-STATE rules.
- Acceptance: Given two workspaces, When the same list is loaded, Then entries are separate.
- Evidence: BE n/a · FE `frontend/packages/foundation/query/src/query-key-scope.ts` · Design n/a · Tests `query-key-scope.unit.test.ts` · Real e2e `workspace-isolation.real.e2e.spec.ts` · Foundation lane proof: `workspace-isolation.real.e2e.spec.ts` run 2026-11-03
- State: DONE: set by the foundation lane pull request 2026-11-03. Frontend: `query-key-scope.unit.test.ts` (QRY-004 to QRY-008); the account key already takes the account id (`accountQueryKey`, `query-key-scope.ts:28`), so the earlier gap note was stale. Real: `frontend/e2e/real/workspace-isolation.real.e2e.spec.ts`. Backend and design: not applicable.

### UC-PLT-K02 Roll back an optimistic mutation on rejection
- Capability: K, PF-11
- Actors and permission: frontend runtime.
- Preconditions: a mutation eligible for optimism.
- Input: snapshot, patch, request.
- Output: patch applied, then reconciled on success or rolled back on rejection or conflict.
- Main flow: `optimistic-command.ts` snapshots, patches, sends, reconciles.
- No-op / rejection / concurrency / retry: not every mutation is optimistic; a conflict refetches.
- UI states: pending, conflict, error.
- Rules: PFREQ082; NRX-014.
- Acceptance: Given a rejected write, When the response arrives, Then the UI returns to the server state.
- Evidence: BE n/a · FE `frontend/packages/foundation/query/src/optimistic-command.ts` · Design n/a · Tests `optimistic-command.unit.test.ts` · Real e2e `item-lifecycle.real.e2e.spec.ts` (indirect) · Foundation lane proof: `table-item-writes.real.e2e.spec.ts` run 2026-11-03
- State: DONE: set by the foundation lane pull request 2026-11-03. Frontend: `optimistic-command.unit.test.ts`. Real: `frontend/e2e/real/table-item-writes.real.e2e.spec.ts` (a refused write rolls back and nothing of it is kept). Each feature's own coverage is owned by its context. Backend and design: not applicable.

### UC-PLT-K03 Ignore a late response from a previous scope
- Capability: K, PF-11
- Actors and permission: frontend runtime.
- Preconditions: a request is in flight during a scope change.
- Input: a late response or event.
- Output: it does not overwrite the new scope.
- Main flow: transitions cancel in-flight requests and drop the cache; keys carry the scope.
- No-op / rejection / concurrency / retry: a late realtime event for the old workspace is ignored.
- UI states: n/a.
- Rules: PFREQ020, PFREQ021.
- Acceptance: Given a slow response for workspace A after switching to B, When it arrives, Then B shows no A data.
- Evidence: BE n/a · FE `application-lifecycle.ts`, query keys · Design n/a · Tests `workspace-isolation.integration.test.ts` (cancel and clear) · Real e2e none · Foundation lane proof: LIFE-027; `workspace-isolation.real.e2e.spec.ts` run 2026-11-03
- State: DONE: set by the foundation lane pull request 2026-11-03. Frontend: new `workspace-isolation.integration.test.ts` LIFE-027 delivers a slow read of workspace A after the switch to B on purpose and finds B holding only its own data; `realtime-gateway.unit.test.ts` (a late event of the previous workspace is ignored). Real: `frontend/e2e/real/workspace-isolation.real.e2e.spec.ts`. Backend and design: not applicable.

## Capability L: Frontend runtime and host composition

### UC-PLT-L01 Bootstrap the session and providers
- Capability: L, PF-12 Frontend runtime and host composition
- Actors and permission: web runtime.
- Preconditions: the page loads.
- Input: cookie session.
- Output: runtime started, session profile loaded, providers mounted, router ready, or the signed-out route.
- Main flow: 1. `app-runtime.tsx` builds services. 2. Auth provider verifies the session. 3. Workspace provider selects the workspace. 4. Realtime lifecycle starts.
- No-op / rejection / concurrency / retry: a failed profile query shows a recoverable state, not a blank page.
- UI states: verifying session, signed out, error, success.
- Rules: PFREQ086 to PFREQ092.
- Acceptance: Given a valid session, When the app loads, Then the shell shows without a second sign-in.
- Evidence: BE session profile endpoint (Identity) · FE `frontend/packages/runtimes/web/src/runtime/app-runtime.tsx`, `frontend/apps/web/src/providers/app-providers.tsx` · Design Final-Auth · Tests `application-services.unit.test.ts` · Real e2e every spec via sign-in
- State: DONE — Lane 2026-12-06 (branch feat/platform-web). Frontend: `auth-guard.component.test.tsx` (7: the verifying state is announced as a status, the page opens once the person is read, a rejected session goes to sign-in and remembers the page, an unreachable server and a 503 keep the person on the page with a retry and never read as signed out, a later failed read keeps the page, Vietnamese with no English fallback); `account-scope-bridge.component.test.tsx` (10: loading, failure with retry, no Account, re-key on a change of person); `application-services.unit.test.ts`; composition integration tests (6 files, 29 passed). Design: the verifying and error screens are the shared `LoadingState` and `ErrorState` primitives, whose axe scan passes (`foundation-gallery--feedback-states`, `ui-web-critical-surfaces--feedback-states`: 0 serious or critical); there is no per-screen 1-px box-tree diff for the verifying state, which no board draws on its own (decision: the primitive freeze is the design line).

### UC-PLT-L02 Behave sensibly offline (enterprise baseline)
- Capability: L, PF-12
- Actors and permission: frontend runtime.
- Preconditions: the browser reports offline or requests fail on the network.
- Input: connectivity change.
- Output: a visible offline state, paused refetch, a clear retry on return; no silent loss of an edit.
- Main flow: detect, show the state, keep reads from cache, block or queue writes by a stated rule.
- No-op / rejection / concurrency / retry: mobile is read-cache only offline (owner decision 47); the web policy for writes is a Lead decision.
- UI states: offline, reconnecting, pending.
- Rules: README section 7 line 2 (offline state); FE-RT rules.
- Acceptance: Given the network drops, When the user edits, Then a message says the edit was not saved and offers retry.
- Evidence: BE n/a · FE `frontend/apps/web/src/providers/offline-bridge.tsx`, `frontend/apps/web/src/shell/workspace/offline-banner-host.tsx`, `frontend/packages/foundation/query/src/query-client.ts` · Design Final-States (queued changes replaced by Part 4 decision 6) · Tests `frontend/apps/web/src/__tests__/offline-policy.component.test.tsx`, `frontend/packages/foundation/query/src/__tests__/offline-policy.unit.test.ts` · Real e2e none
- State: DONE — Lane 2026-12-06 (branch feat/platform-web). Web policy of Part 4 built: reads stay on cached data (the query client pauses refetching offline and resumes on return: `offline-policy.unit.test.ts`); a visible banner says the browser is offline (`OfflineBannerHost` in the workspace shell, status role, vi and en); a write is never held back and replayed (`createQueryClient` sets mutations to `networkMode: "always"`), so one that cannot reach the server fails at once and `OfflineWriteBridge` says "Not saved" once, with a Try again that sends the same write again, while the form keeps its input (`offline-policy.component.test.tsx`, 4 passed; stays quiet for a refused write). Not built: a separate reconnecting state; the banner leaves when the network is back and stale queries refetch. Design: Final-States draws the Detail page with queued changes ("will save when the network is back"), which Part 4 decision 6 replaces for v1; the banner follows the shipped warning banners.

### UC-PLT-L03 Run the mobile runtime with bearer tokens
- Capability: L, PF-12
- Actors and permission: mobile runtime.
- Preconditions: the mobile client header selects bearer mode.
- Input: rotating refresh token in the body; tokens in secure storage.
- Output: a signed-in native session; workspace lifecycle like web.
- Main flow: native client signs in, stores tokens in Keychain or Keystore, refreshes.
- No-op / rejection / concurrency / retry: rotation replaces the token; reuse revokes the chain (Identity rule).
- UI states: signed out, offline read cache.
- Rules: PFREQ086; owner decision 47.
- Acceptance: Given a refresh, When used twice, Then the second is refused.
- Evidence: BE `RefreshTokenEndpoint.cs`, `NativeExchangeEndpoint.cs`, `NativeClientRequest.cs`, `RefreshTokenCommandHandler` · FE `frontend/packages/runtimes/mobile/src/runtime/mobile-runtime.ts`, `mobile-workspace-lifecycle.ts`, session store `frontend/packages/foundation/platform/src/session/session-store.ts`, host `frontend/apps/mobile/src/providers/mobile-app-providers.tsx`, Keychain vault `frontend/apps/mobile/src/session/native-session-ports.ts` · Design Final-M-Auth · Tests `backend/tests/Notrelix.API.Tests/Identity/Auth/MobileTokenTransportTests.cs`, `MobileBearerAuthTests.cs`, `NativeProviderSignInTests.cs`, `backend/tests/Notrelix.Integration.Tests/Auth/MobileTokenTransportHttpFlowTests.cs`, `backend/tests/Notrelix.Application.Tests/Features/Identity/Auth/Commands/RefreshTokenTests.cs`, `NativeAuthExchangeTests.cs`, `frontend/packages/runtimes/mobile/src/__tests__/mobile-runtime.mobile.test.ts`, `session-http.mobile.test.ts`, `frontend/packages/foundation/platform/src/__tests__/session-store.unit.test.ts`, `frontend/apps/mobile/src/auth/__tests__/native-sign-in.mobile.test.ts`, `sign-in-gateway.mobile.test.ts` · Real e2e none
- State: DONE — Lane 2026-12-13 (branch feat/platform-mobile-bearer). The owner question was stale: the host app is `frontend/apps/mobile` (Expo), which builds the runtime with the Keychain vault (`expo-secure-store`, `WHEN_UNLOCKED_THIS_DEVICE_ONLY`) and sends `X-Notrelix-Client: mobile`. Proved without new code: a refresh used twice is refused (a replay past the 10 second grace gets 401 and ends the session for both holders, `MobileRefresh_RotatesByBody_AndAReplayedTokenEndsTheSessionForBothHolders`; handler `RefreshTokenTests`; API `MobileRefresh_OfAReplayedToken_IsRefusedWith401`); a bearer is validated as the cookie is (revoked session, expired, wrong audience and wrong key all 401, `MobileBearerAuthTests`; a browser header with a cookie is still CSRF checked); the native sign-in exchanges the code with the PKCE verifier once (`native-sign-in.mobile.test.ts`, `NativeAuthExchangeTests`); the session store rotates, keeps one refresh in flight for concurrent callers and writes the new token to the vault before use (`session-store.unit.test.ts`, 14 passed); a workspace switch clears the query cache and the socket (`mobile-runtime.mobile.test.ts`). Runs this lane: mobile runtime and app tests 131 passed, session store 14 passed, API tests 55 passed, Application tests 27 passed. Not built: the offline read cache is the in-memory query cache with the online and focus managers bound to the network and app state (`bindAppLifecycle`), so reads stay on cached data while offline but are not persisted across a cold launch; no real-device run.

### UC-PLT-L04 Show a recoverable error instead of a blank screen
- Capability: L, PF-12
- Actors and permission: frontend runtime.
- Preconditions: a render or query error.
- Input: error.
- Output: an error boundary with retry and a safe message.
- Main flow: `global-error-boundary.tsx` catches, reports with redaction and renders.
- No-op / rejection / concurrency / retry: retry remounts the subtree; the error is reported with redaction (N07).
- UI states: error.
- Rules: PFREQ090.
- Acceptance: Given a thrown render error, When it happens, Then the page shows an error state with retry.
- Evidence: BE n/a · FE `frontend/apps/web/src/components/global-error-boundary.tsx` (mounted by `app-providers.tsx`), `global-error-boundary.copy.ts` · Design Final-States · Tests `frontend/apps/web/src/components/__tests__/global-error-boundary.component.test.tsx` · Real e2e none
- State: DONE — Lane 2026-12-06 (branch feat/platform-web). The boundary in the tree was a different component from the one the evidence named (`providers/runtime-error-boundary.tsx` was never mounted, and the mounted `components/global-error-boundary.tsx` had no test, English only and a full reload as its only way out). One boundary now: an alert with a safe message (details redacted in production), Vietnamese or English by the document language, a Try again that mounts the subtree again, a report with the release and component stack, and the failure shown again when the retry fails too (`global-error-boundary.component.test.tsx`, 5 passed). Design: same shared primitives and card as the other error states; no 1-px diff.

## Capability M: UI tokens and primitive foundation

### UC-PLT-M01 Serve design tokens from one package
- Capability: M, PF-13 UI tokens and primitive foundation
- Actors and permission: frontend build.
- Preconditions: tokens defined in `frontend/packages/ui/tokens`.
- Input: token source.
- Output: `./css` export (`src/css/index.css`) built by `build-css.ts`, consumed by hosts; light and dark.
- Main flow: build tokens to CSS; hosts import the export.
- No-op / rejection / concurrency / retry: hosts do not define their own copies.
- UI states: light, dark.
- Rules: PFREQ093 to PFREQ099.
- Acceptance: Given the build, When a host imports `@notrelix/ui-tokens/css`, Then the tokens resolve.
- Evidence: BE n/a · FE `frontend/packages/ui/tokens/package.json` export `./css`, `src/css/build-css.ts`, host import `frontend/apps/web/src/styles/globals.css` line 9 · Design Themes · Tests `frontend/packages/ui/tokens/src/__tests__/tokens.unit.test.ts` (generator match, `./css` export, every role in every appearance, OKLCH only) · Real e2e none
- State: DONE — Lane 2026-12-06 (branch feat/platform-web). Frontend: `tokens.unit.test.ts` and the token package tests pass (generator match, `./css` export resolves to `src/css/index.css`, every role in every appearance, OKLCH only; node run 2350 passed, 2 skipped); the web host imports the export with no own colour definitions; the Storybook axe scan of `tokens--colors` and `tokens--motion-and-semantics` shows 0 serious or critical. Primitive inventory stays out of scope (Part 6).

## Capability N: Observability and health

### UC-PLT-N01 Carry a correlation id on every request and log
- Capability: N, PF-14 Observability
- Actors and permission: API middleware and frontend client.
- Preconditions: any request.
- Input: optional incoming id.
- Output: one correlation id in logs, traces, problem bodies; kept distinct from message id and idempotency key.
- Main flow: `CorrelationIdMiddleware` assigns; behaviors tag spans.
- No-op / rejection / concurrency / retry: an unsafe incoming id is replaced.
- UI states: error pages may show the id.
- Rules: PFREQ100 to PFREQ106; BE-PLT-029, BE-PLT-042.
- Acceptance: Given a request, When it fails, Then the problem body and log share one id.
- Evidence: BE `Middleware/CorrelationIdMiddleware.cs` (stores the id on `HttpContext.Items`), `ErrorHandling/ProblemDetailsMapper.cs`, `ProblemDetailsWriter.cs`, `ProblemDetailsOptionsSetup.cs` (write `correlationId` into problem bodies), `ApplicationTracingBehavior.cs` · FE `frontend/packages/foundation/observability/src/tracing.ts` · Design n/a · Tests `backend/tests/Notrelix.API.Tests/Middleware/CorrelationIdProblemTests.cs` (CSRF refusal and unknown resource: header and body carry one id; unsafe incoming id replaced), `backend/tests/Notrelix.API.Tests/ProblemDetails/NotFoundProblemDetailsTests.cs` (`NotFoundException_CarriesTheRequestCorrelationId`), `PipelineObservabilityTests.cs`, `PipelineTelemetryIntegrationTests.cs` · Real e2e none
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). Earlier note: Built: a failing request answers with one correlation id in the `X-Correlation-Id` header and in the problem body `correlationId` (API tests: 5 passed locally with the NotFound unit test). Problem bodies written by `EndpointExtensions` helpers without an HTTP context are covered only where the central customizer runs; not separately proven.

### UC-PLT-N02 Answer a liveness probe
- Capability: N, PF-14
- Actors and permission: orchestrator, public (no credentials).
- Preconditions: process running.
- Input: `GET /health/live`.
- Output: 200 `{status: alive, timestamp}`.
- Main flow: returns without touching any dependency.
- No-op / rejection / concurrency / retry: never fails because a dependency is down.
- UI states: n/a.
- Rules: PFREQ100.
- Acceptance: Given the process runs, When probed, Then 200.
- Evidence: BE `backend/src/Notrelix.API/Endpoints/Health/HealthEndpoints.cs` `Live` (`MapPublicGet`) · FE n/a · Design n/a · Tests `backend/tests/Notrelix.API.Tests/Contracts/HealthEndpointTests.cs` (`GetLive_WhenNotAuthenticated_ShouldReturnAlive`, `GetLive_WhenDependencyIsUnhealthy_ShouldStillReturnAlive`) · Real e2e none
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). Earlier note: Built: anonymous `GET /health/live` answers 200 `alive` and stays 200 with an Unhealthy dependency (API route tests, run locally). No compose probe proof.

### UC-PLT-N03 Answer a readiness probe
- Capability: N, PF-14
- Actors and permission: orchestrator with the internal credential (`MapInternalGet`).
- Preconditions: checks tagged `ready`: database, Redis, outbox.
- Input: `GET /health/ready`.
- Output: 200 when ready; Lead decision: 503 when any ready check is Unhealthy (Part 4).
- Main flow: run the `ready` checks and return status.
- No-op / rejection / concurrency / retry: Degraded stays 200 with the status in the body.
- UI states: n/a.
- Rules: PFREQ100; BE-PLT-038.
- Acceptance: Given the database down, When probed, Then 503.
- Evidence: BE `HealthEndpoints.cs` `Ready`, `DatabaseHealthCheck.cs`, `RedisHealthCheck.cs`, `OutboxHealthCheck.cs`, registration in `backend/src/Notrelix.API/DependencyInjection.cs` · FE n/a · Design n/a · Tests `HealthEndpointTests.cs` (`Probe_ShouldMapReportStatusToHttpStatus`, `/health/ready` rows) · Real e2e none
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). A compose probe run is not required under the DoD; the route test is the evidence. Earlier note: 503 when Unhealthy, 200 when Healthy or Degraded; no probe proof against the real compose stack yet.

### UC-PLT-N04 Show full health with each check
- Capability: N, PF-14
- Actors and permission: platform operator (internal credential).
- Preconditions: signed internal call.
- Input: `GET /health`.
- Output: overall status and each check's name, status and duration.
- Main flow: run all checks and list them.
- No-op / rejection / concurrency / retry: unauthenticated callers get 401 (tested).
- UI states: n/a.
- Rules: PFREQ100.
- Acceptance: Given an unauthenticated call, When made, Then 401. Given Redis down, When called by an operator, Then the body shows Redis Unhealthy.
- Evidence: BE `HealthEndpoints.cs` `GetHealth` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.API.Tests/Contracts/HealthEndpointTests.cs` (`GetHealth_WhenNotAuthenticated_ShouldReturnUnauthorized`, `Probe_ShouldMapReportStatusToHttpStatus`) · Real e2e none
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). A compose probe run is not required under the DoD; the route test is the evidence. Earlier note: 503 when Unhealthy, 200 when Healthy or Degraded; no probe proof against the real compose stack yet.

### UC-PLT-N05 Report outbox age and dead letters
- Capability: N, PF-14
- Actors and permission: operator through health and metrics.
- Preconditions: outbox in use.
- Input: none.
- Output: Degraded after 5 minutes of oldest pending, Unhealthy after 15 minutes or on any dead letter; backlog counts as metrics.
- Main flow: `OutboxHealthCheck` and `OutboxDiagnosticsService` read the table and publish `MetricsService` gauges.
- No-op / rejection / concurrency / retry: read only; metadata, never payload.
- UI states: n/a.
- Rules: BE-PLT-043, BE-PLT-047.
- Acceptance: Given a pending row 20 minutes old, When checked, Then Unhealthy.
- Evidence: BE `Observability/HealthChecks/OutboxHealthCheck.cs`, `OutboxDiagnosticsService.cs`, `Metrics/MetricsService.cs`, gauges fed by `BackgroundJobs/OutboxDispatcher.cs` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.Infrastructure.Tests/Observability/OutboxHealthCheckTests.cs` (thresholds: empty Healthy, 1 min Healthy, 6 min Degraded, 20 min Unhealthy, dead letter Unhealthy, retryable Failed Healthy), `MetricsServiceTests.cs` (gauge names and values), `PipelineTelemetryIntegrationTests.cs` (related) · Real e2e none
- State: DONE — accepted by the platform lane under the 2026-11-19 coordinator DoD. Built and tested: Degraded after 5 minutes of oldest pending, Unhealthy after 15 minutes or on any dead letter (`OutboxHealthCheckTests`), gauges fed by the dispatcher (`MetricsServiceTests`). The owner question (which alert rule consumes the signal) is decided: the consumer is the worker's readiness and the full health status, which answer 503 on Unhealthy so the orchestrator takes the process out of rotation and a deploy check fails, and the operator Dead letters screen (H05) is where an operator acts on the dead letters that status points at. No metrics exporter exists in the product yet, so the `outbox_*` gauges stay in-process; see Lane decisions.

### UC-PLT-N06 Answer a startup probe (enterprise baseline)
- Capability: N, PF-14
- Actors and permission: orchestrator.
- Preconditions: slow start (migration check, role guard).
- Input: `GET /health/startup`.
- Output: non-2xx until startup guards have passed, then 200.
- Main flow: a flag set after the role guard and option validation.
- No-op / rejection / concurrency / retry: none.
- UI states: n/a.
- Rules: BE-PLT-038.
- Acceptance: Given the role guard has not finished, When probed, Then not ready.
- Evidence: BE `backend/src/Notrelix.API/Endpoints/Health/HealthEndpoints.cs` (`Startup`), `backend/src/Notrelix.Infrastructure/Observability/StartupProgress.cs`, `RuntimeDatabaseRoleGuard.cs` · FE n/a · Design n/a · Tests `backend/tests/Notrelix.API.Tests/Contracts/HealthEndpointTests.cs`, `backend/tests/Notrelix.Infrastructure.Tests/Observability/StartupProgressTests.cs`. · Real e2e none
- State: DONE — accepted by the platform lane under the 2026-11-19 coordinator DoD. `GET /health/startup` (public, names no dependency) answers 503 `starting` until the host has started, which means option validation passed, and the database role guard has finished, then 200 `started`. A guard that fails in Enforce mode stops the host, so a process that answers 200 has had its application, background and operator logins read back. Tests `HealthEndpointTests.GetStartup_WhenTheHostHasStarted_ShouldReturnStartedWithoutCredentials`, `StartupProgressTests` (not done until both the application has started and the guard has reported; a guard switched off reports Skipped). Gap list: none left.

### UC-PLT-N07 Redact telemetry in the browser
- Capability: N, PF-14
- Actors and permission: frontend runtime.
- Preconditions: telemetry enabled.
- Input: events, errors.
- Output: events without tokens, emails or content.
- Main flow: the observability package redacts before sending.
- No-op / rejection / concurrency / retry: unknown fields are dropped.
- UI states: n/a.
- Rules: PFREQ105; AGENTS observability protocol.
- Acceptance: Given an error holding a token, When reported, Then the token is masked.
- Evidence: BE n/a · FE `frontend/packages/foundation/observability/src/telemetry/redaction.ts`, `adapters.ts` (the web runtime uses `ConsoleTelemetryAdapter`, `frontend/packages/runtimes/web/src/runtime/app-runtime.tsx`) · Design n/a · Tests `frontend/packages/foundation/observability/src/__tests__/observability.unit.test.ts` (key-based redaction, context merge) · Real e2e none · Also built 2026-12-13: FE `frontend/packages/foundation/observability/src/telemetry/redaction.ts` (`redactTelemetryValue`, `redactTelemetryString`), `adapters.ts`.
- State: DONE — accepted by the platform lane under the 2026-11-19 coordinator DoD. Redaction now masks values as well as keys: a bearer credential, a JWT, an email address and `key=value` secrets (token, secret, password, api key, signature) inside any string property, and an `Error` is reported as a plain record of its name, message and stack with the same masking (nested objects and arrays are walked, depth bounded). Applied by the console, recording and production adapters. Tests `observability.unit.test.ts` (an error holding a bearer token and a JWT is masked in message and stack, emails and query secrets are masked with the key name kept, nested keys and values and the depth bound). Gap list: value masking closed; the allow-list and the send target are decided in Lane decisions, not built.

## Capability O: Architecture/dependency enforcement

### UC-PLT-O01 Fail the build on a forbidden dependency
- Capability: O, PF-15 Architecture and dependency enforcement
- Actors and permission: CI.
- Preconditions: a code change.
- Input: source and manifests.
- Output: failing check for a forbidden backend reference or frontend package edge.
- Main flow: `Notrelix.Architecture.Tests` and `pnpm check:architecture`.
- No-op / rejection / concurrency / retry: generated boundaries are regenerated, not hand-edited.
- UI states: n/a.
- Rules: PFREQ107 to PFREQ113; NRX-006.
- Acceptance: Given Domain referencing Infrastructure, When CI runs, Then the architecture test fails.
- Evidence: BE `backend/tests/Notrelix.Architecture.Tests/LayerRules/DependencyArchitectureTests.cs` (`Domain_ShouldNotReference_Infrastructure`, `Application_ShouldNotReference_Infrastructure`) · FE `frontend/docs/generated/package-boundaries.md`, `pnpm check:architecture` · CI `.github/workflows/ci.yml` (architecture test shard and `check:architecture` step) · Design n/a · Real e2e none
- State: DONE: accepted by the platform hardening lane under the 2026-11-19 coordinator DoD (feature built, focused tests pass, merge gate; no real-stack run). Earlier note: Built: the layer rules fail on a forbidden reference (architecture test project 666 passed locally; `pnpm check:architecture` 0 violations). Not an e2e subject.

## Capability P: CI, container, security and packaging evidence

### UC-PLT-P01 Run code checks before every push
- Capability: P, PF-16 CI, container, security and packaging evidence
- Actors and permission: a developer, through the git hook `.githooks/pre-push` (the earlier `scripts/pre-push.sh` of #225 is gone; this hook replaced it).
- Preconditions: `git config core.hooksPath .githooks`, set by `pnpm install` in `frontend/` and by `make dev-up`.
- Input: pushed commits.
- Output: the touched stacks' CI code checks run locally; a failure blocks the push.
- Main flow: the hook reads the pushed range and runs only the cheap CI fast checks of the side that changed, side by side. Backend: `dotnet format --verify-no-changes` over the whole solution and the Architecture tests. Frontend: prettier on the changed files, typecheck of the affected packages and `check:architecture`. Everything heavy stays in CI. A failure names the check and the command that fixes it.
- No-op / rejection / concurrency / retry: untouched stacks are skipped.
- UI states: n/a.
- Rules: PFREQ114.
- Acceptance: Given a failing frontend check, When pushing, Then the push is blocked.
- Evidence: BE/FE `.githooks/pre-push` · Tests `.githooks/test/pre-push.test.sh` (a throw-away repo; run by the `Pre-push hook self-test` step of `ci.yml`) · Real e2e none
- State: DONE — accepted by the platform lane under the 2026-11-19 coordinator DoD. The use case text described the hook removed in #225; the hook was rebuilt as `.githooks/pre-push` and its self-test runs in CI on every pull request. This commit rewrites the use case to the hook that ships. Gap list: the stale 'removed in #225' text, closed. See Lane decisions.

### UC-PLT-P02 Produce container and packaging evidence
- Capability: P, PF-16
- Actors and permission: CI.
- Preconditions: a release candidate.
- Input: candidate commit.
- Output: CodeQL, CI, container build and package checks on that commit.
- Main flow: workflows run on the head commit.
- No-op / rejection / concurrency / retry: a skipped job is reported as unrun, not green.
- UI states: n/a.
- Rules: PFREQ114 to PFREQ120; NRX-016.
- Acceptance: Given a candidate, When CI ends, Then each required job has a result on that commit.
- Evidence: BE CI workflows · FE CI workflows · Design n/a · Tests CI · Real e2e none. Workflow facts: `.github/workflows/codeql.yml` runs on push and pull request; `.github/workflows/container-ci.yml` (image build, Trivy gate, SBOM) is `workflow_call` only and has two callers: the `release-images` job of `ci.yml` for a release candidate on a `release/**` push, and `nightly-image-scan.yml` against develop (build only).
- State: DONE — accepted by the platform lane under the 2026-11-19 coordinator DoD. The owner question (call `container-ci.yml` from the candidate path?) was already answered in the workflows: `release-images` calls it for every release candidate, then `release-candidate`, `release-stack` and `release-seal` follow on exactly those image digests, and the nightly scan runs the same gates on develop. `docs/delivery/ci-cd-architecture.md` still said no caller existed; this commit corrects it. Not run here (a release push is needed). Gap list: the stale 'no caller' statement, closed. See Lane decisions.

# 4. Product decisions applied

- Product decision (owner, 2026-10-26): mobile uses a bearer token and a rotating refresh token in the body, selected by `X-Notrelix-Client: mobile`; the web stays on cookie plus CSRF; tokens live only in Keychain or Keystore; offline on mobile is a read cache; Reports and Automation are read-only on mobile. Used by L03, L02.
- Lead decision (2026-10-30): readiness (`/health/ready`) answers 503 when any check tagged `ready` is Unhealthy and 200 for Healthy or Degraded; `/health` answers the same status code; `/health/live` never depends on a dependency (N02, N03, N04).
- Lead decision (2026-10-30): a startup probe `/health/startup` is added and answers non-2xx until the role guard and option validation pass (N06).
- Lead decision (2026-10-30): outbox batch size, processing timeout, retry limit and backoff cap become validated options with the current values as defaults (G02, E03).
- Lead decision (2026-10-30): operator actions on dead letters (list, requeue, discard with a reason, bounded replay) run under a platform operator system principal, are audited, and are never exposed to workspace users (H05).
- Lead decision (2026-10-30): web offline policy: reads stay on cached data with an offline banner; writes are not queued in v1; a write attempted offline fails with a clear message and keeps the user's input for retry (L02).
- Lead decision (2026-10-30): a consumer that needs ordered delivery is blocked until its owner decides a stream identity and a sequence producer; the default stays "order does not matter" with a written reason (H03, H04).
- Lead decision (2026-10-30): every background job lists its tenant scope, its batch bound and its occurrence identity in its own class comment, and logs a start and end record with counts (G06, G07).

# 5. Canonical updates required

For `backend/docs/architecture/platform-and-messaging.md`:

- State the readiness, full-health and startup status-code contract of Lead decision 2 and 3.
- State that outbox dispatch settings are validated options.
- State the operator dead-letter contract of Lead decision 5 under the dead-letter and replay sections.
- State that each background job documents tenant scope, batch bound and occurrence identity.

For `frontend/docs/architecture/realtime.md` and `frontend/docs/architecture/state-query-mutations.md`: state the web offline policy of Lead decision 6.

For `docs/workstreams/executions/platform-foundation/platform-foundation.spec.md` (posture table, section 5): mark the stale processing claim recovery and the `ui-tokens` `./css` export as present in source.

# 6. Not covered

| Source section | Reason |
|---|---|
| Team spec sections 1 to 5 (purpose, ownership, non-scope, boundaries) | Context definition; no behaviour. |
| Team spec "Known source debt", "Forbidden fixes", "Required evidence" per lane | Execution guidance, not use cases; their debts appear as gaps above. |
| PF-04 aggregate and persistence details beyond the data session | Owned by each context's persistence; D01 to D04 cover the shared mechanism. |
| Transport adapters (`InMemoryTransportAdapter`, `NullTransportAdapter`), compatibility evaluators, upcasters, governance policies in `Notrelix.Platform` | Outside the production delivery graph today (Part 1.2); they become use cases when wired. |
| Replay throttle and schedule occurrence identity | Part of H05 and G06; no separate behaviour exists yet. |
| UI primitive inventory (PF-13 beyond tokens) | Visual primitives are covered by design fidelity work of each product context, not a system use case. |
| Backend closure pack (`tac-v26.execution-status.md`, plan, tests) | Historical execution evidence; the closure spec and certification are cited, the status log is not turned into use cases. |
| Account, workspace and session product meaning | Owned by [identity](identity.md), [accounts](accounts.md) and workspaces catalogs; Platform covers transport only. |

## Lane decisions

Decisions the Platform lane made under the lead's delegation. One line each: date, use case, decision, reason.
- 2026-12-13 · UC-PLT-H04 · The stream version is reserved in the producing transaction by `ops.next_stream_versions` over one counter row per aggregate, for events marked `[OrderedStream]` only; the application login has no access to the counter tables. · The row lock gives contiguous versions in commit order and returns a rolled-back reservation, without reading the outbox, which the application role cannot read.
- 2026-12-13 · UC-PLT-H04 · The first ordered consumer is `ChatCallParticipantPermissionChangedConsumer`, with the call as the stream. · Its last-applied right to publish wins, so a reordered pair left the older right in force (its old declaration said so), and no other consumer reads that event.
- 2026-12-13 · UC-PLT-H04 · The cursor and the parked events are durable, per consumer endpoint and stream, in worker-only tables. · The process-local `OrderingEnforcer` state would report a false gap after every restart.
- 2026-12-13 · UC-PLT-H04 · An early event is parked and acknowledged, and released by sending it back to the consumer's own endpoint with its stream position. · The filter cannot run the consumer on another message, and a send-back reuses the whole pipeline, so deduplication sees a first delivery.
- 2026-12-13 · UC-PLT-H04 · A gap older than 300 s dead-letters the parked events with reason `GapTimeout`, and more than 64 parked events per stream dead-letter the next with `ParkedCapExceeded`; the cursor stays. · A stream must not block or grow forever, and keeping the cursor lets a late predecessor still apply in order while the dead letters wait for the operator action of H05.
- 2026-12-13 · UC-PLT-H04 · An ordered consumer must handle every `[OrderedStream]` event type of its aggregate, and a consumer carries exactly one of `OrderingNotApplicable` and `OrderedDelivery`. · A consumer that sees only some of the stream's versions would read the missing ones as a gap that is not real.
- 2026-12-13, UC-PLT-L03: DONE although no device run exists, because the host app, Keychain vault, rotation and reuse refusal are all in the repo and tested at every layer; a persisted offline cache is a separate product choice.
- 2026-12-13, UC-PLT-B02: the principal list is the closed `DatabasePrincipalKind` set (Application login for requests, one Worker login for every consumer, dispatcher, sweep and reaper, Operator login for the operator console only), with no per-consumer or per-job login, because one worker login keeps the grants auditable and the tenant bound comes from the envelope.
- 2026-12-13, UC-PLT-C03: a consumer re-reads current authority at each attempt (a visibility read, never the envelope actor) and a failed attempt carries nothing to its retry, because BE-PLT-048 leaves the decision to the consumer and the read at delivery is the only rule that cannot turn revoked authority into permission.
- 2026-12-13, UC-PLT-E01: the upgrade fixture is the chain one migration behind the newest, rebuilt on every run, not a recorded prior-release database; no release tag exists yet, so a per-release boundary record starts with the first tag.
- 2026-12-13, UC-PLT-E02: `make dev-reset` is the accepted recovery procedure and no separate scripted app-start check is added; the integration fixture already recreates, migrates and applies the pack from empty on every run.
Decisions taken by the delivery lanes under the owner's delegation, one line each: date, use case, decision, reason.
- 2026-12-13, PLT-D01: the runtime role proof of a deploy is the startup role guard in Enforce mode plus the deploy's own health check: a release whose application or worker login the guard rejects stops the host, the health check never passes, and the deploy rolls back; the success line in the host `deploy.log` is the record. Reason: the repo already has no manual proof step, and a recorded line that only exists after the guard passed cannot disagree with the guard.
- 2026-12-13, PLT-D02: the production role setup is the unprivileged `notrelix_app` application login, the `notrelix_worker` background login, the optional `notrelix_operator` login, and the owner login only in the migration string, all declared in the staging and production compose files and locked by a unit test. Reason: the compose files are what a deploy applies, so a test over them catches a Warn, Off or owner-login change before it ships.
- 2026-12-13, PLT-D04: Redis state is split in two. Derived read data goes through `GetOrLoadAsync` and falls back to the database; security state stays fail-closed and never falls back. Reason: a database fallback for an OAuth state or an MFA code-use guard would let a Redis outage weaken a check, so the derived-cache rule must not cover it.
- 2026-12-13, PLT-G03: an effect that leaves the database and cannot roll back with the consumer's transaction owns a provider-effect claim, `IProviderEffectClaimStore`, under the identity `(message id, consumer endpoint name)`; where the receiver can dedupe itself, the consumer sends a stable delivery id instead. Reason: the dedup filter commits with the consumer's transaction, so it cannot guard a call to an outside system. Today: the n8n dispatch consumer uses the claim store, the outgoing webhook consumer sends `X-Notrelix-Delivery`.
- 2026-12-13, PLT-G06: occurrence identity for the housekeeping jobs is the row, not the schedule tick: each pass is idempotent and claims rows with SKIP LOCKED (or elects one sweeper by an advisory lock), so two instances may run the same pass at once without double work. Reason: a tick identity would need a shared job table to prevent what the row claim already prevents.
- 2026-12-13, PLT-G06: run history is one structured "pass finished" log record per pass with its counts, not a database table. Reason: Lead decision 8 of part 4 asks for a start and end record with counts; a table would add a write per pass and no reader exists for it.
- 2026-12-13, PLT-H05: the operator settles a dead letter through two owner-defined SQL functions, not through table grants on the outbox, so the operator login still holds no privilege on `messaging.outbox_messages` beyond the earlier insert and the allow-list test stays unchanged. Reason: the functions can return metadata only and change a row only while it is still a dead letter.
- 2026-12-13, PLT-H05: a discarded dead letter is saved as status Processed with error code `OperatorDiscarded`, not as a new status. Reason: the claim query, the partial indexes and the health gauges already treat Processed as settled and release a blocked ordered stream, so no dispatcher SQL changes; the audit row says it was a discard.
- 2026-12-13, PLT-H05: PROPOSAL for the owner, not applied. Remove "bounded replay" from H05 (Lead decision 5 of part 4). Reason: a replay re-publishes a Processed message, but every consumer's dedup record `(EventId, ConsumerName)` makes it a no-op, so a replay only works together with a governed dedup-record reset per consumer, which is a separate use case with its own risk. Until the owner decides, H05 covers list, requeue and discard.
- 2026-12-13, PLT-H03: DONE on the existing Architecture test, named in the State line. Reason: the earlier gap was only that the test name was not confirmed.
- 2026-12-13, PLT-N05: the consumer of the outbox age and dead-letter signal is the worker's readiness and the full health status (503 on Unhealthy), plus the operator Dead letters screen where an operator acts on them. No separate alert rule file is added. Reason: the repo has no metrics exporter or alerting stack, so a rules file would read nothing; the health status is the signal an orchestrator and a deploy check already act on.
- 2026-12-13, PLT-N06: the startup probe is public and answers only `starting` or `started`. Reason: like liveness it names no dependency, and an orchestrator calls it without the internal credential.
- 2026-12-13, PLT-N07: redaction masks string values by pattern (bearer, JWT, email, key=value secrets) and walks errors, objects and arrays. Reason: key-only masking let a token inside an error message through.
- 2026-12-13, PLT-N07: unknown fields are kept, not dropped. Reason: an allow-list would silently discard whatever a developer names in an event, and sensitive keys and values are already masked; a stricter allow-list can be added when a real telemetry sink exists.
- 2026-12-13, PLT-N07: no network telemetry sink is built. Reason: the web runtime logs to the console and `ProductionTelemetryAdapter` takes its sink from the caller; choosing a vendor and a send endpoint is a product and privacy decision that does not change what redaction guarantees.
- 2026-12-13, PLT-P01: the use case is rebuilt to describe the shipped `.githooks/pre-push` rather than retired. Reason: the hook exists again with a CI self-test, so retiring the use case would remove a live gate from the catalog.
- 2026-12-13, PLT-P02: the container build and Trivy gate stay called from the release candidate path (`release-images`) and the nightly scan, not from every pull request. Reason: a candidate commit already gets a container and SBOM result; an image build on every pull request is the slow path the fast-CI rule rejects.
