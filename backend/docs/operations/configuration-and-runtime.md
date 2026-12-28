---
document_id: BE-CONFIGURATION-RUNTIME
document_type: operations
status: active
owner: backend-runtime-operations
applies_to:
  - backend
  - backend-runtime
  - backend-configuration
  - backend-secrets
  - backend-startup
  - backend-dependencies
  - backend-local-development
evidence:
  - backend/src/Notrelix.API/Program.cs
  - backend/src/Notrelix.API/appsettings.json
  - backend/src/Notrelix.API/appsettings.Development.json
  - backend/src/Notrelix.API/appsettings.Staging.json
  - backend/src/Notrelix.API/appsettings.Production.json
  - backend/src/Notrelix.Infrastructure/DependencyInjection.cs
  - .env.example
  - docker-compose.dev.yml
  - docker-compose.yml
  - docker-compose.staging.yml
  - docker-compose.prod.yml
  - infra/pgbouncer/pgbouncer.ini
  - infra/nginx/nginx.prod.conf
  - backend/src/Notrelix.API/Endpoints/Health/HealthEndpoints.cs
  - backend/src/Notrelix.Infrastructure/Options/RuntimeRoles.cs
  - Makefile
review_on:
  - backend-configuration-source-change
  - runtime-dependency-change
  - startup-validation-change
  - secret-delivery-change
  - environment-model-change
  - runtime-command-change
  - provider-configuration-change
---

# Configuration and Runtime

> **Runtime configuration selects and binds technical mechanisms. It must not silently redefine product semantics, security rules, tenant ownership, or business invariants.**
>
> Backend configuration is environment-aware, typed, validated, secret-safe, and fail-safe. The host owns binding/composition. Application/Domain consume explicit contracts/facts rather than ambient environment variables.

This document is the canonical backend operational owner for:

- backend configuration precedence and ownership;
- `appsettings*.json` usage;
- environment variables and secret delivery;
- typed options and startup validation;
- local/dev/staging/production runtime differences;
- backend runtime dependencies;
- startup/database command modes;
- data-protection runtime behavior;
- provider/runtime enablement;
- messaging transport selection;
- safe local reset/runtime commands;
- configuration drift and operational diagnostics.

It does not define product feature semantics, schema migration policy, deployment-provider topology, or frontend public configuration.

---

# 1. Runtime configuration model

Backend runtime configuration conceptually flows through:

```text
committed non-secret defaults
        ↓
environment-specific appsettings
        ↓
environment variables / secret delivery
        ↓
typed options
        ↓
validation
        ↓
Infrastructure/API composition
        ↓
runtime dependency behavior
```

The exact .NET configuration precedence remains executable host behavior.

The architecture requirement is that higher-precedence runtime sources can safely override lower-precedence non-secret defaults without turning documentation into a competing config source.

---

# 2. BE-OPS-CFG-001 — Configuration is technical input, not product authority

Environment/runtime config MAY select:

```text
database endpoint
Redis endpoint
messaging transport
provider credential
provider endpoint
logging level
health thresholds
HTTPS behavior
runtime capacity
```

It MUST NOT silently decide:

```text
Workspace owner semantics
Billing entitlement meaning
resource permission semantics
Domain lifecycle
```

unless the product explicitly models a configurable product fact through the owning context.

---

# 3. Base appsettings

`appsettings.json` provides shared/default host configuration.

Current source includes sections such as:

```text
Database
Rls
DataProtection
SeedData
JwtSettings
ForwardedHeaders
Cors
HealthChecks
RateLimiting
HttpsRedirection
N8n
Email
Smtp
Messaging
OAuth
Security
```

This is current evidence, not a permanent complete section registry.

---

# 3.1. Automation runaway guards

Section `Automation:Guards` (validated on start; all optional, conservative defaults):

```text
MaxChainDepth            3    maximum depth of Automation-caused execution chains (1..10)
MaxExecutionsPerWindow   60   executions one Rule may start per window (1..10000)
RateWindowSeconds        60   length of that window (1..3600)
ConsecutiveFailureLimit  5    most recent finished executions that must all fail to auto-disable a Rule (1..100)
```

These are technical safety limits owned by Automation (AUT-022); they never change what a Rule means.

## Reporting snapshot retention

Section `Analytics:Snapshots:Retention` (validated on start; hosted sweep, `ReportingSnapshotRetentionOptions`):

```text
Enabled     true   when false the sweep deletes nothing (the operator's hold)
Retention   400d   how long a snapshot is kept, from capture (at least 30 days)
Interval    6h     time between sweeps (10 seconds to 1 day)
BatchSize   1000   most snapshots deleted per transaction (1..10000)
```

The sweep deletes `reporting.reporting_snapshots` rows captured before the cutoff, in every workspace, and nothing else: dashboards, projections and the source contexts are untouched. It runs over the worker connection under the system context with `FOR UPDATE SKIP LOCKED`, so several instances can sweep at once and a second pass finds nothing (UC-ANA-S03).

## Analytics projection reconcile

Section `Analytics:Projections:Reconcile` (validated on start; hosted sweep, `PlacementReconciliationOptions`):

```text
Enabled     true    when false no pass runs and the operator keeps seeing the last one
Interval    24h     time between passes (10 minutes to 7 days)
Repair      false   when true a workspace that differs is rebuilt in the same pass
```

A pass compares `reporting.workspace_work_item_placements` with the boards of every workspace over the worker connection, one workspace per transaction, and stores the totals in `analytics.projection_checks`. An item that changed in the last 5 minutes is not counted as a difference. The operator console shows the result under Projections (`GET /operator/v1/analytics/projections`). To repair every workspace, set `Repair` to `true` and restart the worker: a pass that only reported drift makes the next one due at once. To repair one workspace, its Owner or an Admin calls `POST /api/v1/workspaces/{workspaceId}/work-placements/rebuild`.

The first release with this sweep will usually report drift, because until then deleted, restored, unarchived and moved-to-another-board items were not followed. Run it once with `Repair` on.

## Automation history retention

Section `Automation:History:Retention` (validated on start; hosted sweep, `AutomationHistoryRetentionOptions`):

```text
Enabled     true   when false the sweep deletes nothing
Retention   400d   how long the finished runs of a live rule are kept (at least 91 days)
Interval    1h     time between sweeps (10 seconds to 1 day)
BatchSize   1000   most runs deleted per transaction (1..10000)
```

The sweep deletes a finished run (Succeeded, Failed, Cancelled or Skipped) of a live rule once it is older than `Retention`, and the finished runs of a rule deleted for more than the 90 days its history stays readable. A Queued or Running run is never selected. It runs over the worker connection under the system context with `FOR UPDATE SKIP LOCKED`, so several instances can sweep at once and a second pass finds nothing (UC-AUT-J04).

## Stuck provider claim (Automation runbook)

An Automation Webhook step claims its dispatch in `messaging.processed_events` (consumer `N8nDispatchConsumer`, `status = 'Processing'`) before it calls n8n. The system never calls n8n again by itself for a claim, however old it is: after `N8n:ProviderEffectClaimStaleAfterSeconds` (300 by default) a redelivery may only reconcile the stored state, never fire the call (UC-AUT-G04, UC-AUT-H05, UC-AUT-N03).

1. Find the run. A Running run needs nothing from you to settle: within about a minute after the stale window the worker ends it, with the outcome on record for a Slack message or as Failed with "outcome unknown, reconciliation required" (UC-INT-F07). A Queued run with a `Processing` claim older than the stale window is left for this procedure.
2. Ask n8n, by the stable operation identity (the execution id), whether the call was received. Never infer it from the claim age.
3. Decide, and record who decided and why in the incident or change record: **received** means the run is done, so set the claim `Succeeded` and the execution `Succeeded`; **not received** means set the execution `Failed` (a person then repeats the action by hand from the rule, since there is no automatic re-fire) and the claim `Succeeded` so the next delivery is not blocked.
4. Make the change in one transaction on the owner connection under the change process, and keep the transaction text with the record. There is no in-app operator action in version one; the run log shows the run as "outcome unknown" until the change is made.

---

# 4. BE-OPS-CFG-002 — Base defaults are safe, not production credentials

Committed base configuration MAY contain:

```text
disabled feature/provider default
safe local host
empty required secret placeholder
non-secret timeout/port/default
```

It MUST NOT contain a usable production secret or credential.

---

# 5. Environment-specific appsettings

Current backend has:

```text
appsettings.Development.json
appsettings.Staging.json
appsettings.Production.json
```

These override technical runtime behavior.

Do not treat one environment file as the universal architecture.

---

# 6. BE-OPS-CFG-003 — Environment difference changes mechanism, not product meaning

Allowed differences:

```text
logging verbosity
dependency endpoint
transport
HTTPS
seed enablement
migration startup policy
provider credential
capacity
```

Forbidden implicit difference:

```text
Production has stronger authorization rule than Development
Development ignores tenant ownership
Staging uses a different product lifecycle
```

Core product semantics should remain environment-independent.

---

# 7. Current environment evidence

Current source currently expresses differences including:

```text
Development:
- Database.MigrateOnStartup = true
- Rls.Enabled = true
- Rls.SetSessionContext = true
- SeedData enabled/run-on-startup
- Messaging RabbitMQ
- HTTPS redirect disabled
- Security:Csrf:Enabled = false (documented exception)

Testing:
- Security:Csrf:Enabled = false (documented exception; CSRF suites opt in per host)

Staging:
- MigrateOnStartup = false
- Seed enabled but not run-on-startup
- HTTPS redirect enabled
- RabbitMQ transport
- Security:Csrf:Enabled = true (compose-pinned, not env-overridable)

Production:
- MigrateOnStartup = false
- Seed disabled
- HTTPS redirect enabled
- RabbitMQ transport
- Security:Csrf:Enabled = true (compose-pinned, not env-overridable)
```

Browser CSRF enforcement (ADR-005) is fail-safe: the base `appsettings.json` and the
`CsrfOptions.Enabled` code default are `true`. Only the Development and Testing appsettings
turn it off. `CsrfOptionsValidator` (`ValidateOnStart`) fails startup when enforcement is
disabled in any other environment, and, when enforced, when `Cors:AllowedOrigins` is empty,
contains `*`, or contains a non-absolute-http(s) origin. The cookie and header names
(`csrf_token`, `X-CSRF-Token`) are protocol constants, not configuration.

Anonymous credential lockout (`Security:LoginThrottle`, validated at startup by
`LoginThrottleOptionsValidator`): `MaxFailuresPerAccount` (10), `AccountWindow` (00:15:00),
`MaxFailuresPerIp` (50), `IpWindow` (00:15:00), `LockDuration` (00:15:00). The defaults are the
product policy accepted on 2026-10-23 and are also set in `appsettings.json`; every value is
overridable per environment. The MFA wrong-code budget per challenge (5) is a code constant.

`Security:Activity:Retention` (Infrastructure, `SecurityActivityRetentionOptions`, validated on start by
`SecurityActivityRetentionOptionsValidator`) configures the sweep of the user security activity feed
(`SecurityActivityRetentionService`, a hosted service):

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | When false nothing is deleted. |
| `Retention` | `90.00:00:00` (90 days) | Age after which an entry is deleted. Minimum 1 day. |
| `Interval` | `01:00:00` (1 hour) | Time between sweeps. Range 10 seconds to 1 day. |
| `BatchSize` | 1000 | Rows deleted per transaction. Range 1 to 10000. |

`Collaboration:Notifications:Retention` (Infrastructure, `NotificationRetentionOptions`, validated on start by
`NotificationRetentionOptionsValidator`) configures the Inbox sweep (`NotificationRetentionService`, a hosted
service, UC-COL-F06). The numbers are Lead decision L10. It removes Inbox entries (`notification_recipients`), then
notifications nobody holds any more (`notification_items`); Activity and Audit are other tables and are untouched:

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | When false nothing is deleted. |
| `ReadRetention` | `180.00:00:00` (180 days) | An entry read or done this long ago is deleted. Minimum 1 day. |
| `MaxRetention` | `365.00:00:00` (365 days) | Any entry that arrived this long ago is deleted, read or not. At least `ReadRetention`. |
| `Interval` | `1.00:00:00` (1 day) | Time between sweeps. Range 10 seconds to 1 day. |
| `BatchSize` | 1000 | Rows deleted per transaction. Range 1 to 10000. |

`Documents:Pages:Purge` (Infrastructure, `DeletedPagePurgeOptions`, validated on start by
`DeletedPagePurgeOptionsValidator`) configures the Documents trash purge (`DeletedPagePurgeService`, a hosted
service, UC-DCT-A17, owner decision 3). A page trashed or deleted more than `Window` ago, with no page under it, is
removed for good with every `docs` row naming it and one `PurgePage` audit fact. It is irreversible, so it is
**off** by default, like the board purge:

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `false` | When false nothing is purged. |
| `Window` | `30.00:00:00` (30 days) | How long a trashed or deleted page stays recoverable. Minimum 1 day. |
| `Interval` | `01:00:00` (1 hour) | Time between passes. Range 10 seconds to 1 day. |
| `BatchSize` | 50 | Pages purged per pass, each in its own transaction. Range 1 to 1000. |

`Governance:AccessChanges:Retention` (Infrastructure, `ResourceAccessChangeRetentionOptions`, validated on
start by `ResourceAccessChangeRetentionOptionsValidator`) configures the retention sweep of the Board access-change
log (`ResourceAccessChangeRetentionService`, a hosted service). A change is kept 90 days counted from when it occurred
(the owner's rule). Older rows are deleted oldest first in batches, each in its own short transaction under the worker
scope, at most `MaxBatchesPerRun` batches per pass. A pass that deleted rows writes one system audit entry
(`AccessChangeLogPruned`, count and cutoff date only). The application login has no DELETE policy on the table
(migration script `041_access_change_log_worker_delete.sql`).

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | When false nothing is deleted. |
| `Retention` | `90.00:00:00` (90 days) | How long a change is kept. Minimum 30 days; zero or negative is refused on start. |
| `Interval` | `01:00:00` (1 hour) | Time between passes. Range 10 seconds to 1 day. |
| `BatchSize` | 1000 | Rows deleted per transaction. Range 1 to 10000. |
| `MaxBatchesPerRun` | 100 | Batches per pass (at most 100000 rows at the default batch size). Range 1 to 10000. |

`Workspaces:Onboarding:DraftSweep` (Infrastructure, `OnboardingDraftSweepOptions`, validated on start by
`OnboardingDraftSweepOptionsValidator`) configures the sweep of expired onboarding drafts
(`OnboardingDraftSweepService`, a hosted service; the retention itself is the Domain constant of 30 days after the last
save, `OnboardingDraft.Retention`). The sweep runs under the system context with the RLS worker scope and claims rows
with `FOR UPDATE SKIP LOCKED`:

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | When false nothing is deleted. |
| `Interval` | `01:00:00` (1 hour) | Time between sweeps. Range 10 seconds to 1 day. |
| `BatchSize` | 500 | Rows deleted per transaction. Range 1 to 10000. |

Several API instances may sweep at once (rows are claimed with `FOR UPDATE SKIP LOCKED`). The sweep runs
under the explicit system (worker) tenant context and RLS worker scope and touches only
`identity.user_security_activity`.

`Workspaces:Deletion:Purge` (Infrastructure, `DeletedWorkspacePurgeOptions`, validated on start by
`DeletedWorkspacePurgeOptionsValidator`) configures the purge of deleted workspaces
(`DeletedWorkspacePurgeService`, a hosted service; the window itself is the Domain constant of 30 days after the
delete, `Workspace.RestoreWindow`). Each pass claims, under the system context with the RLS worker scope, one workspace
deleted more than 30 days ago with `FOR UPDATE SKIP LOCKED` and, in one transaction, empties every table outside the
`audit`, `billing`, `messaging`, `events`, `ops` and `operators` schemas that has a uuid `workspace_id` column (children
before parents, ordered from the live foreign keys; a cycle stops the pass), clears the default-workspace pointers,
deletes the workspace row and writes an audit fact `PurgeWorkspace` (actor type System, Critical). A failure rolls the
whole workspace back and the next pass retries; a purged workspace is gone, so a second pass finds nothing. Files in
object storage are reclaimed by the attachment orphan sweep once no row references them.

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | When false nothing is purged. |
| `Interval` | `01:00:00` (1 hour) | Time between passes. Range 10 seconds to 1 day. |
| `BatchSize` | 10 | Workspaces purged per pass, each in its own transaction. Range 1 to 1000. |

`Storage` (Infrastructure, `StorageOptions`, validated on start by `StorageOptionsValidator`) selects the object storage
provider with `Provider`: `FileSystem` (default, development and tests; bytes stream through the API and no URL is ever
issued) or `S3` (an S3-compatible private bucket: AWS S3, MinIO or Cloudflare R2). The S3 provider serves the byte port
and the pre-signed capability (`IPresignedObjectStorage`); the filesystem provider reports no pre-signed support, and
the two-step upload and the signed download answer 409 there, so clients use the streaming routes.

| Key | Default | Meaning |
|---|---|---|
| `Storage:Provider` | `FileSystem` | `FileSystem` or `S3`. `S3` requires `S3:Bucket`. |
| `Storage:S3:Bucket` | empty | The private bucket that holds every object. Required for `S3`. |
| `Storage:S3:ServiceUrl` | empty | Endpoint of an S3-compatible service (`http` or `https`). Empty for AWS S3. |
| `Storage:S3:Region` | `us-east-1` | Signing region. |
| `Storage:S3:ForcePathStyle` | `true` | Path-style addressing (MinIO and most self-hosted services). |
| `Storage:S3:AccessKeyId` / `SecretAccessKey` | empty | A static key pair, set together. When both are empty the SDK default credential chain applies. Runtime secrets only; never committed and never logged. |

`Storage:Presign` (`PresignedUrlOptions`, validated on start) bounds the pre-signed URLs the S3 provider issues. The
upload window is the lifetime of a signed PUT and the download window that of a signed GET. Both default to 300 seconds
and must be between 1 and 3600 seconds. A signed URL is a bearer secret for its window: it is issued only after the
owning use case has authorized the caller, and it is neither logged nor cached.

`Collaboration:Attachments:PendingUploadLifetimeSeconds` (default 900, range 60 to 86400) is how long a declared two-step
upload may wait for its bytes. A pending upload past that window is refused at commit (`attachment-upload-expired`) and
the attachment object reaper removes its row and its object on its next pass (the expiry sweep runs before the purge and
orphan sweep in each pass). A bucket that serves browsers must allow `PUT` and `GET` from the web origin with the
`Content-Type` and `Content-Length` headers (CORS).

`Billing:Stripe` (Infrastructure, `StripeBillingOptions`) holds the payment provider: `SecretKey` and `WebhookSecret` are secrets and are
empty by default (every payment action then answers `billing.payments.not-configured`, and a webhook is refused), and `Prices` maps a plan
family to a provider price. The provider reports to `POST /api/v1/billing/webhooks/stripe`. The endpoint must be subscribed to
`customer.subscription.created`, `customer.subscription.updated`, `customer.subscription.deleted`, `invoice.finalized`, `invoice.paid`,
`invoice.payment_failed`, `invoice.voided`, `invoice.marked_uncollectible`, `payment_method.attached`, `payment_method.detached`,
`payment_method.updated`, `payment_method.automatically_updated` and `customer.updated`. Without `invoice.finalized` an issued invoice is not
listed until a payment settles or fails, and without `invoice.voided` or `invoice.marked_uncollectible` it stays payable here. Without the last
five, a card changed on the provider's own pages is not mirrored. Any other type is stored and ignored.

`Billing:Plans:Grace:PastDueGraceDays` (Application, `BillingPlanGraceOptions`, default 14) is how many whole UTC days after the day of the
first failed payment an account may still take in new members and guests. 0 stops them at the first failure. It restricts nothing else: an
overdue account keeps its plan, its data and its members.

`Chat:Calls` (Application, `ChatCallOptions`, validated on start by `ChatCallOptionsValidator`) holds the call settings:
`Enabled` (default `true`; false answers 503 `chat.calls.unavailable` on every call operation), `SfuUrl`, `TokenTtlSeconds` (60, at most 600),
`RingSeconds` (45), `EmptyCallSeconds` (60), `Region` (`ap-southeast-1`, copied to `chat.calls.region` by the server; a client never
supplies it) and `LogRetentionMonths` (12, not applied yet). `Chat:CallSweep` (Infrastructure, `ChatCallSweepOptions`) configures the
job `Chat.Calls.Sweep` (`ChatCallSweepService`, a hosted service; `Enabled`, `Interval` default 5 seconds; `ReconcileInterval` default 30 seconds removes people a media room holds without an open participation): a call still Ringing after
`RingSeconds` ends as Missed, and an Active call with nobody in it for `EmptyCallSeconds` ends as Completed, each in its own
transaction under the system context with the RLS worker scope and a transaction advisory lock on the call, writing the one call
message.

`Chat:Calls:Media` (Infrastructure, `ChatCallMediaOptions`, validated on start by `ChatCallMediaOptionsValidator`) picks the adapter behind
`IChatCallMediaGateway`: `Provider` is `InMemory` (default; tests and the mock stack; signs nothing real) or `LiveKit`
(`LiveKitChatCallMediaGateway`; self-hosted LiveKit and LiveKit Cloud are this one adapter with another address and key pair). With
`LiveKit`: `ApiUrl` (server to server, for example `http://livekit:7880`, absolute http or https), `ApiKey`, `ApiSecret` (at least 32
characters), `RequestTimeoutSeconds` (5; the media plane counts as unreachable after it, which the handlers answer as
`chat.calls.unavailable`) and `RoomEmptyTimeoutSeconds` (120). `Chat:Calls:SfuUrl` stays the address browsers connect to. The local dev
key pair (`devkey-notrelix-local` and the secret in `docker-compose.dev.yml`) is refused when the host is not Development or Testing; staging
and production carry their own key pair and never reuse the dev one. The dev compose starts the media server only under the profile
`calls` (`docker compose --profile calls up -d livekit`, image `livekit/livekit-server:v1.13.0`, ports 7880, 7881 and 50000-50100/udp) and
the backend selects it with `CHAT_CALLS_MEDIA_PROVIDER=LiveKit` (`LIVEKIT_API_KEY`, `LIVEKIT_API_SECRET`, `LIVEKIT_API_URL`,
`LIVEKIT_CLIENT_URL`, `LIVEKIT_PORT`; see `.env.example`).

The media server reports to `POST /api/v1/chat/calls/media-webhook` (the compose profile configures the address). The route has no user
and no CSRF token: its only authority is the JWT in the `Authorization` header, signed with the media key, whose `sha256` claim is the
digest of the exact body. A missing, tampered, wrongly keyed or expired request is 401 and nothing is read or written. The event id is
claimed in the shared idempotency table (system scope), so a replay is a no-op; `participant_left` leaves the call and `room_finished`
ends it, each in one transaction under the worker login with an advisory lock on the room. The rate policy `CallMediaWebhookByIp`
(1200 per minute per address) is wider than `WebhookIntakeByIp` because a media server posts an event for every join, leave and track.

`Chat:Retention` (Infrastructure, `ChatRetentionOptions`, validated on start by `ChatRetentionOptionsValidator`)
configures the Chat retention job `Chat.Retention.Apply` (`ChatRetentionService`, a hosted service; UC-CHT-H05). Each
pass lists the Workspaces that have a retention window, and for
each space that is not deleted applies the rule (tombstone or purge) to the messages past the window in batches of 200
(`ChatLimits.RetentionBatchSize`), each batch in its own transaction under the system context with the RLS worker scope.
A batch takes a transaction advisory lock on the space (two instances never work on one space together), writes one Audit fact `ChatRetentionApplied` (actor type System, counts only) and one `chat.space.changed`
frame with the change `retention`. A failed batch rolls back and the next pass selects the same rows again. A space
deleted and still inside its recovery window is skipped.

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | When false nothing is retained or purged. |
| `Interval` | `01:00:00` (1 hour) | Time between passes. Range 10 seconds to 1 day. |
| `MaxBatchesPerSpace` | 50 | Batches one space gets per pass; the rest waits for the next pass. Range 1 to 10000. |

The export of a person's chat data (UC-CHT-H06) uses a worker (`ChatExportService`) with no options of its own: it
builds the JSON file into platform object storage (`IStorageService`), bounded to 50,000 messages or 20 MiB
(`ChatLimits.ExportMaxMessages`, `ExportMaxBytes`), keeps it for 24 hours (`ExportLifetimeHours`), and its sweep expires
files. The request is limited by the chat rate limit policy `Export` (`RateLimiting:Chat:Export`, default 5 per person
and 20 per Workspace per hour).

The three workers that build a file for a person (`ChatExportService`, `DashboardExportService` and the exports of
`BoardTransferService`) recover from a stopped process the same way. A build keeps the row of its job locked until it
commits, and stores its file under a storage key that its claim reserved on the row and no other build uses. The sweep
(every 5 minutes, when the worker is idle) queues again a job that has been running for more than 15 minutes and whose row
nobody holds; the next claim deletes the file the stopped build may have stored and builds a new one, with the access check
run again. A build that is still alive keeps its job however long it takes. When a host disappears without closing its
connection, the job waits until PostgreSQL drops that connection (`tcp_keepalives_idle` and its companions on the server).
A board import holds its row the same way, but it is never queued again: after 30 minutes the sweep closes one that nobody
holds as failed, with nothing created, and deletes its source file. The source file of an import that ended, or that nobody
confirmed, goes 24 hours after the upload.
`Chat:Digest` (Infrastructure, `ChatDigestOptions`, validated on start by `ChatDigestOptionsValidator`) configures the missed-mention email digest
`Chat.Notifications.Digest` (`ChatDigestService`, a hosted service; UC-CHT-H09). Each pass looks at the unread chat notifications
(mention, direct message, thread reply, broadcast) created in the latest completed window (and the `CatchUpWindows` before it), and for each person who turned the `digest` email
preference on queues ONE email on the shared email outbox (the same `EmailDispatcher` and retries as every other mail; no second mail path). The
deduplication key `chat-digest:{workspace}:{user}:{window}` makes a repeated pass add nothing, and a failed send is retried by the dispatcher.
Chat supplies the facts through `IChatDigestFacts` (membership, level, mute, read and permission are re-checked at send); the address comes from
Identity's `IMemberDeliveryAddresses` (a Guest has none). It runs under the system context with the RLS worker scope.

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | When false nothing is queued. |
| `Interval` | `00:15:00` | Time between passes. Range 10 seconds to 1 day. |
| `Window` | `1.00:00:00` | Length of one digest window (a person gets at most one digest per window). |
| `CatchUpWindows` | 3 | Completed windows before the latest that a pass also sends when they were missed; one mail per person and window, never twice. Range 0 to 30. |
| `MaxItems` | 10 | Message lines in one digest; the rest read "and N more". Range 1 to 50. |
| `BatchSize` | 200 | People looked at per batch. Range 1 to 5000. |

`Collaboration:NotificationEmail` (Infrastructure, `NotificationEmailOptions`, validated on start by `NotificationEmailOptionsValidator`) configures
the per-notification email `Collaboration.Notifications.Email` (`NotificationEmailService`, a hosted service; UC-COL-D13). Each pass takes the
notification recipient rows not yet settled (`notification_recipients.email_handled_at IS NULL`, partial index
`ix_notifications_recipients_email_pending`), oldest first, and settles each one: it queues ONE email on the shared email outbox when the
person's email cell for the type is on (default on for assigned, mention, approval and invitation), or stamps the row without an email when the
notification is gone or cancelled, already read, done, archived or dismissed, is a chat notification (chat has its digest), the person has no
delivery address (a Guest), or it is older than `MaxAge`. The deduplication key `notification-email:{recipient row}` is unique, so a repeated pass
or a second instance queues one email at most. The email is in the person's locale (vi or en) and links to the item, Doc or board, and to the
notification settings. It runs under the system context with the RLS worker scope. Rows that existed before this job were stamped by the migration.

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | When false nothing is queued or settled. |
| `Interval` | `00:00:30` | Time between passes; a full batch runs again at once. Range 5 seconds to 1 hour. |
| `MaxAge` | `1.00:00:00` | A notification older than this is settled without an email. Range 5 minutes to 7 days. |
| `BatchSize` | `200` | Recipient rows per pass. Range 1 to 5000. |

`Collaboration:NotificationDigest` (Infrastructure, `NotificationDigestOptions`, validated on start by `NotificationDigestOptionsValidator`)
configures the daily notification digest `Collaboration.Notifications.Digest` (`NotificationDigestService`, a hosted service; UC-COL-D14). Each
pass takes the latest completed 24-hour UTC window (the same window as the chat digest, so both arrive together) and the `CatchUpWindows`
before it, finds each person and Workspace with non-chat notifications created in the window and still unread (not read, done, archived,
dismissed or snoozed), and for each person who turned the `digest` email on (off by default) queues ONE email on the shared email outbox: the
count, the newest `MaxItems` lines and "and N more", with a button to the Inbox. The key `notification-digest:{workspace}:{user}:{window}` makes
a repeated pass add nothing; a Guest (no address) gets none. It runs under the system context with the RLS worker scope.

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | When false nothing is queued. |
| `Interval` | `00:15:00` | Time between passes. Range 10 seconds to 6 hours. |
| `CatchUpWindows` | `1` | Windows before the latest still sent when the job missed one. Range 0 to 7. |
| `MaxItems` | `10` | Lines listed before "and N more". Range 1 to 50. |
| `BatchSize` | `200` | People looked at per query. Range 1 to 5000. |

Quiet hours (UC-COL-G13) hold both jobs above for a person who turned them on: a notification email is left unsettled and a digest is
skipped while the person is inside their window, read in their profile time zone (UTC when unset); the first pass after the window sends
them. A window over midnight belongs to the day it starts. In-app notifications are never held. A notification email still older than
`MaxAge` when the window ends is settled without mail, so keep `MaxAge` longer than the longest window (the default 24 hours is).

The chat search (UC-CHT-H07) reads `Search` (`RateLimiting:Chat:Search`, default 30 per minute per person and 300 per minute per Workspace). It has no other options: it reads the live message table, with no index and no worker.

`Workspaces:Spaces:Purge` (Infrastructure, `DeletedSpacePurgeOptions`, validated on start by
`DeletedSpacePurgeOptionsValidator`) configures the purge of deleted Spaces (`DeletedSpacePurgeService`, a hosted
service; the window is `Space.RestoreWindow`, 30 days after the delete). On by default (`Enabled` true, `Interval`
1 hour, `BatchSize` 20, same ranges as the board purge). Each pass claims, under the system context with the RLS
worker scope, one Space deleted more than 30 days ago that has no child Space row (`FOR UPDATE SKIP LOCKED`) and, in
one transaction, removes its member entries, its closure rows (`space_paths`), the Space row, and writes an audit fact
`PurgeSpace` (actor type System, Critical). A Space holds no content when deleted, so nothing else is removed.

`WorkManagement:Boards:Purge` (Infrastructure, `DeletedBoardPurgeOptions`, validated on start by
`DeletedBoardPurgeOptionsValidator`) configures the purge of deleted boards (`DeletedBoardPurgeService`, a hosted
service; the window is the Domain constant of 30 days after the delete, `Board.RestoreWindow`, and restore after it is
refused with `WorkManagement_Board_RestoreWindowElapsed` whether or not the purge runs). It is off by default: the
first release keeps every deleted board until an owner turns the purge on. Each pass claims, under the system context
with the RLS worker scope, one board deleted more than 30 days ago with `FOR UPDATE SKIP LOCKED` and, in one
transaction, removes every row of a `work` table that names the board in a uuid `board_id` or `*_board_id` column,
every row (outside the retained schemas) whose cascading or blocking foreign key points at a removed row, children
before parents by the live foreign keys (a cycle or a multi-column blocking key stops the pass), then the board row,
and writes an audit fact `PurgeBoard` (actor type System, Critical). The same pass purges items and fields deleted more than 30 days ago (`PurgeItem`, `PurgeField`, same options, same rules, rows that follow by foreign key only). Rows of other contexts that name the board without
a foreign key (comments, activity, reporting projections, automation rules, field permissions) follow their own
retention. A failure rolls the board back and the next pass retries; a purged board is gone, so a second pass finds
nothing.

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `false` | When false nothing is purged. |
| `Interval` | `01:00:00` (1 hour) | Time between passes. Range 10 seconds to 1 day. |
| `BatchSize` | 20 | Boards purged per pass, each in its own transaction. Range 1 to 1000. |

`Chat:Spaces:Purge` (Infrastructure, `DeletedChatSpacePurgeOptions`, validated on start by `DeletedChatSpacePurgeOptionsValidator`) configures the
purge of deleted Chat channels (`DeletedChatSpacePurgeService`, a hosted service; UC-CHT-H05). The window is the Domain constant of 30 days after
the delete, `Space.RestoreWindow`. It is off by default: an operator turns it on, because removing a channel is irreversible. Each pass claims,
under the system context with the RLS worker scope, one channel deleted more than 30 days ago with `FOR UPDATE SKIP LOCKED` and, in one transaction,
removes every row of a `chat` table that names it in `space_id` (messages, members, threads, pins, reactions, mentions, calls), the rows that follow
those by foreign key, then the channel row, and writes an audit fact `PurgeChatSpace` (actor type System, Critical). Rows of other contexts that
name the channel without a foreign key (Inbox notifications) follow their own retention. The files of the channel (the Collaboration attachment rows of its messages) are removed in the same transaction, and their storage objects are deleted after the commit; a failed object delete is logged and the orphan sweep of the attachment reaper removes the object later. There is no
legal hold in the platform, so none can skip a channel. A failure rolls the channel back and the next pass retries it.

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `false` | When false nothing is purged. |
| `Interval` | `01:00:00` (1 hour) | Time between passes. Range 10 seconds to 1 day. |
| `BatchSize` | 20 | Channels purged per pass, each in its own transaction. Range 1 to 1000. |

`Collaboration:DueDateNotifications` (Infrastructure, `DueDateNotificationOptions`, validated on start by
`DueDateNotificationOptionsValidator`) configures the due-date notifications (`DueDateNotificationService`, a hosted
service): an assignee of an open, unarchived Item gets one in-app notification that it is due tomorrow and one that it
became overdue, by the calendar days of the Workspace's own time zone. Each pass reads Items in keyset batches, honours
the member's `overdue` in-app preference and muted threads, and is idempotent by `{type}:{itemId}:{dueDay}:{userId}`, so
repeat passes add nothing. It runs under the system (worker) context with the RLS worker scope:

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | When false nobody is notified. |
| `Interval` | `01:00:00` (1 hour) | Time between passes. Range 10 seconds to 1 day. |
| `BatchSize` | 500 | Items read per batch. Range 1 to 5000. |
| `OverdueGraceDays` | 3 | Local days after the due day an Item can still be reported overdue. Range 1 to 14. |

`Documents:QuietVersionSweep` (Infrastructure, `PageQuietVersionSweepOptions`, validated on start by
`PageQuietVersionSweepOptionsValidator`) configures the automatic version taken when editing goes quiet
(`PageQuietVersionSweepService`, a hosted service; no delayed-message transport exists, so the delay is a sweep): a page
with no block save for five minutes (`IPageVersionRecorder.QuietPeriod`) gets an Automatic history entry, as the editor of
its newest block save, unless its content equals the newest entry. It is idempotent, runs beside the ten-minute rule that
still captures long continuous sessions, and runs under the system (worker) context with the RLS worker scope:

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | When false nothing is captured by the sweep. |
| `Interval` | `00:01:00` (1 minute) | Time between passes. Range 10 seconds to 1 hour. |
| `Lookback` | `00:30:00` (30 minutes) | How far past the quiet period a page is still looked at. Range the interval to 1 day. |
| `BatchSize` | 200 | Pages captured per pass, each in its own transaction. Range 1 to 5000. |

Session cookies: `CookieService` marks the access and refresh cookies `Secure` (and `SameSite=None`)
only when the environment is `Production`. The staging Compose overlay in this repository serves plain
HTTP behind its own nginx (default origins `http://localhost`), so staging cookies are intentionally not
`Secure`; if staging is published over HTTPS the cookie condition must be changed in the same step.

Database connections and the serving role (`ConnectionStrings`, `Rls:RoleEnforcement`):

| Key | Default | Meaning |
|---|---|---|
| `ConnectionStrings:NotrelixDb` | none (required) | The application login (`notrelix_app`): every request. `--rls-apply` takes this login's password from it. |
| `ConnectionStrings:NotrelixMigrationDb` | none (required while `Rls:RoleEnforcement` is `Enforce`) | The owner connection used only by `--migrate`, `--rls-apply`, `--seed` and the Development startup migrate/seed. A host that opted out of enforcement (`Warn` or `Off`: the test hosts on one privileged login) falls back to the runtime string and the initialiser logs it. |
| `ConnectionStrings:NotrelixWorkerDb` | none (required while `Rls:RoleEnforcement` is `Enforce`; the host refuses to start without it) | The background login (`notrelix_worker`) used by the outbox and email dispatchers, the deduplication store, message consumers, sweeps, reapers and job locks. Only a host that opted out of enforcement falls back to the application string. The unbounded worker scope is honoured only on a connection logged in as a member of `notrelix_worker`. `--rls-apply` takes this login's password from it. |
| `Rls:RoleEnforcement` | `Enforce` | `Enforce` fails startup when either login is a superuser, a BYPASSRLS role, a login that can `RESET ROLE` into one, or holds the owner's privileges on the tenant tables; when the application login is a member of `notrelix_worker`; when the background login is not; or when `ConnectionStrings:NotrelixWorkerDb` is unset. `Warn` logs the same findings and continues. `Off` does not inspect the roles (the OpenAPI export and the owner control hosts of the tests only). Every Compose stack (development, staging, production, real-e2e) and the container smoke run `Enforce`. |

Platform operator console (optional; off, answering 404, while `Operator:Jwt:SigningKey` is empty):

| Key | Default | Meaning |
|---|---|---|
| `ConnectionStrings:NotrelixOperatorDb` | none | The operator login (`notrelix_operator`) used only by `/operator/*`. `--rls-apply` provisions the login with its password. Never defaulted and never falling back to another login. |
| `Operator:Jwt:SigningKey` | none | At least 32 characters; must differ from `JwtSettings:SecretKey`. |
| `Operator:Jwt:Issuer` / `Audience` | `notrelix-operator-console` | The audience must differ from `JwtSettings:Audience`. |
| `Operator:Jwt:ExpireMinutes` | `30` | 1 to 120. |
| `Operator:Seed:Email` / `Password` / `DisplayName` | none | The one operator seeded in advance; the password is at least 12 characters, hashed, never logged, and an existing email is never overwritten. |
| `RateLimiting:Policies:OperatorSignInByIp` | 10 per minute | Operator sign-in throttle. |

Compose variables: `NOTRELIX_OPERATOR_DB_CONNECTION`, `OPERATOR_JWT_SIGNING_KEY`, `OPERATOR_JWT_AUDIENCE`, `OPERATOR_SEED_EMAIL`,
`OPERATOR_SEED_PASSWORD` (empty by default; the real-e2e stack carries test-only values). The operator host's origin goes
into `Cors:AllowedOrigins` like the web origin.

Compose variables behind these strings: `POSTGRES_USER` / `POSTGRES_PASSWORD` are the owner,
`NOTRELIX_APP_DB_PASSWORD` and `NOTRELIX_WORKER_DB_PASSWORD` the two runtime logins (required by the staging overlay;
production carries full strings in `CONNECTIONSTRINGS_NOTRELIXDB`, `CONNECTIONSTRINGS_NOTRELIXWORKERDB` and
`CONNECTIONSTRINGS_NOTRELIXMIGRATIONDB`). Passwords must not contain `;` or `=`. `notrelix_app` and `notrelix_worker`
are LOGIN roles created idempotently by `--rls-apply` (the user name in each string must be exactly the role name and
the password in each string is the role's password; the server quotes it and it is never logged) and, on a fresh
compose-managed volume, by `infra/postgres/init/20-create-runtime-logins.sh`. Rotate by changing the secret and
running `--rls-apply`.

The owner connection must stay a superuser or BYPASSRLS role: data-migration guards such as the item-key
backfill refuse to run as a plain non-bypass owner under FORCE ROW LEVEL SECURITY. The serving connection is
meant to be the non-owner `notrelix_app` login. The guard (`RuntimeDatabaseRoleGuard`, a hosted service
registered before the background workers) does not run in the command modes, which use the owner
connection. The guard connects at startup, so a host whose database is unreachable does not begin serving.

These values are current executable evidence.

They are not timeless architecture constants.

---

# 8. BE-OPS-CFG-004 — Current environment values are source facts, not duplicated policy

If source values change legitimately:

```text
update runtime source
update this document only when the operational model changes
```

Do not maintain every numeric/default value here as a second configuration file.

---

# 9. Environment variables

Repository `.env.example` is the current environment-variable template.

It includes categories for:

```text
PostgreSQL
Redis
backend/frontend ports
JWT
email/SMTP
OAuth
RabbitMQ
n8n
pgAdmin
```

A template documents names/intent, not secret values.

---

# 10. BE-OPS-CFG-005 — Example environment file contains placeholders only

`.env.example` MUST NOT contain:

```text
live production key
real customer/provider secret
real DB password
usable OAuth secret
```

Synthetic local examples must be unmistakably non-production.

---

# 11. Local environment file

Current repository workflow commonly copies:

```text
.env.example
→ .env.dev
```

for local Compose usage.

Local developer values are disposable runtime state.

Do not commit `.env.dev`.

---

# 12. BE-OPS-CFG-006 — Local env file is not architecture

A local `.env.dev` can differ by developer machine.

Do not encode product decisions in it.

Do not cite one developer's local values as canonical docs.

---

# 13. Secret sources

Secrets belong in:

```text
environment variables
secret store
orchestrator secret mechanism
approved encrypted credential store
```

depending on runtime architecture.

They do not belong in:

```text
source
docs
committed appsettings
container layers
generated frontend assets
logs
```

---

# 14. BE-OPS-CFG-007 — Secret delivery and source deployment have separate lifecycles

A secret SHOULD be rotatable without changing product source code.

A source release SHOULD not require embedding a secret into the artifact.

---

# 15. Secret names versus values

A committed configuration/template can name:

```text
JwtSettings:SecretKey
OAuth:Providers:Google:ClientSecret
Messaging:RabbitMQ:Password
```

without storing the real value.

Documentation may discuss the key contract.

Never publish the real credential value.

---

# 16. BE-OPS-CFG-008 — Secret value never becomes diagnostic output

Resolved configuration/logging/health output MUST redact:

```text
password
token
API key
OAuth secret
JWT signing material
webhook secret
```

Do not print full `IConfiguration` for debugging in production.

---

# 17. Typed options

Infrastructure/API SHOULD bind related configuration into typed options.

Benefits:

```text
known type
known required fields
validation
testability
clear ownership
```

Do not read arbitrary string keys throughout feature code.

---

# 18. BE-OPS-CFG-009 — Runtime options are validated near composition

Required production values SHOULD fail during startup/config validation before serving traffic.

Do not delay a missing critical secret until the first customer request discovers it.

---

# 19. ValidateOnStart

Current API uses `.ValidateOnStart()` for Data Protection options and a custom environment-aware validator.

This is an example of the required pattern.

Not every options class must use identical implementation.

---

# 20. BE-OPS-CFG-010 — Critical option invalidity fails safe

Examples:

```text
invalid signing key
invalid database configuration
invalid RLS mode
invalid credentialed CORS
missing required provider secret for enabled provider
```

should not silently fall back to an insecure/partial mode.

---

# 21. Disabled capability

Optional technical capability can be disabled explicitly.

Examples:

```text
Email.Enabled = false
OAuth provider disabled
N8n disabled
RabbitMQ transport; broker started with the default dev stack
```

When disabled, the owning use case must have an explicit supported degradation/path.

---

# 22. BE-OPS-CFG-011 — Disabled provider is explicit state

Do not treat:

```text
missing key
provider initialization failed
```

as the same as intentionally disabled.

Configuration error and deliberate disabled state require different diagnostics.

---

# 23. Runtime composition

Current Infrastructure composition root delegates registration to capability-specific registrations:

```text
persistence
messaging
background jobs
caching
auth/security
governance
storage
email
realtime
integrations
billing
operations
observability
OAuth
```

This keeps the root thin.

---

# 23A. Realtime gateway options

`Realtime:Gateway` (`RealtimeGatewayOptions`, validated on start): `Enabled`, `Path`, `AllowedOrigins` (defaults to `Cors:AllowedOrigins`; wildcard only in Development/Testing), `MaxSubscriptionsPerConnection`, `MaxConnectionsPerUser`, `MaxInboundMessageBytes`, `MaxInboundMessagesPerSecond`, `SendQueueCapacity`, `PingInterval`, `IdleTimeout` (must exceed `PingInterval`), `ReauthorizationInterval`, `MaxConnectionLifetime`, `SendTimeout`. Development/Testing compose an in-process notification source; other environments use Redis.

---

# 24. BE-OPS-CFG-012 — Composition binds implementations, not product policy

Dependency registration MAY select:

```text
Redis cache adapter
RabbitMQ transport
provider client
PostgreSQL implementation
```

It MUST NOT become the only place a product permission/lifecycle rule exists.

---

# 25. Runtime dependency classification

Each dependency should have an authority class.

Examples:

```text
PostgreSQL
→ authoritative relational persistence

Redis
→ derived cache/coordination where architecture defines

RabbitMQ
→ transport mechanism

provider API
→ external authority for provider-owned state

object storage
→ binary/object durability mechanism
```

This affects degradation/recovery.

---

# 26. BE-OPS-CFG-013 — Dependency outage behavior follows authority class

Do not respond to a cache outage the same way as authoritative DB outage.

Do not fabricate provider success when provider outcome is unknown.

---

# 27. Database configuration

Database runtime config includes:

```text
connection string
migration/startup policy
pool/provider options
```

Product data semantics remain outside configuration.

---

# 28. BE-OPS-CFG-014 — Database connection secret is runtime-only

Never copy production connection strings into:

```text
docs
test snapshots
OpenAPI
frontend environment
```

Use placeholders/references.

---

# 29. MigrateOnStartup

Current source supports:

```text
Database:MigrateOnStartup
```

and current environment profiles differ.

Startup migration is a runtime mechanism choice.

Migration correctness remains owned by `migrations-and-data-change.md`.

---

# 30. BE-OPS-CFG-015 — MigrateOnStartup does not authorize unsafe production DDL

Even if the switch exists:

```text
production migration privilege
rollout compatibility
migration review
```

must still satisfy migration/deployment policy.

---

# 31. Database command mode

Current API `Program.cs` supports early database command execution through:

```text
RunDatabaseCommandsAsync(args)
```

before normal host startup.

Repository Makefile currently uses commands such as:

```text
--migrate
--seed
--rls-apply
```

This gives explicit operational invocation paths.

---

# 32. BE-OPS-CFG-016 — Administrative database command exits instead of serving traffic

A migration/seed/RLS command invocation should perform its declared operation and terminate, rather than accidentally starting the full API host afterward.

---

# 33. Local database commands

Current repository exposes:

```text
make db-migrate
make db-seed
make db-init
make db-rls
make db-psql
```

These are local/operator conveniences.

The Makefile is the executable command authority.

---

# 34. BE-OPS-CFG-017 — Docs route to commands; Makefile defines exact implementation

Do not duplicate long shell command implementations here.

If exact command changes, update Makefile/help and route accordingly.

---

# 35. Seed configuration

Current seed options include concepts such as:

```text
Enabled
RunOnStartup
Profile
ResetBeforeSeed
```

Seed is data bootstrap/development support.

It is not a product data authority.

---

# 36. BE-OPS-CFG-018 — Seed and reset are environment-safe

Production MUST NOT run destructive development reset/seed silently.

Seed/reset operations SHOULD be explicit and guarded.

---

# 37. Current seed evidence

Current Production config disables seed.

Current Development enables seed and startup seeding.

Staging currently enables the seed capability but does not run it on startup.

Treat this as current environment evidence only.

---

# 38. Seed system scope

Current initialiser temporarily sets system tenant context while seeding, then clears it.

This is a privileged operational mechanism.

---

# 39. BE-OPS-CFG-019 — Seed privileged scope is bounded and always cleared

A failed seed MUST NOT leave a global/system tenant context active in a reused scope/process.

Use `try/finally` or equivalent lifecycle.

---

# 40. Reset semantics

Current local reset can delete/recreate local volumes and run:

```text
restore
migration
seed
RLS apply
startup
```

This is explicitly destructive local behavior.

---

# 41. BE-OPS-CFG-020 — Reset command cannot ambiguously target production

A destructive reset command MUST make environment/context unambiguous.

Do not create a generic `reset-db` that can operate on production from ambient credentials without an explicit guard.

---

# 42. RLS runtime configuration

Current RLS options include concepts such as:

```text
Enabled
ApplyPoliciesOnStartup
SetSessionContext
```

These control persistence security mechanics.

The security architecture determines required production posture.

---

# 43. BE-OPS-CFG-021 — Security config cannot silently disable required RLS

If a protected environment requires RLS, invalid/missing config SHOULD fail safe rather than run broad tenant queries.

Development/test exceptions must be explicit and scoped.

---

# 44. ApplyPoliciesOnStartup

Applying policies during normal startup can require elevated DB privilege.

This may be useful in controlled environments.

It is not automatically suitable for production.

---

# 45. BE-OPS-CFG-022 — Policy-application privilege is separable from normal runtime

Prefer an explicit migration/RLS operation identity where production least privilege requires it.

Normal API runtime should not need broad schema-policy administration merely because policy scripts exist.

---

# 46. Messaging transport

Current base/default and environment-specific config can select transport such as:

```text
InMemory
RabbitMQ
```

Transport choice is a technical runtime mechanism.

Platform owns logical delivery semantics.

---

# 47. BE-OPS-CFG-023 — Transport selection cannot change message correctness

Switching:

```text
InMemory ↔ RabbitMQ
```

MUST preserve the intended:

```text
logical identity
idempotency
ordering
retry/poison
contract
```

for any environment claiming equivalent behavior.

---

# 48. Local messaging

Local development may use optional or enabled RabbitMQ depending on current Compose/profile/config.

A developer can use a lower-fidelity transport only when the property under development does not require real broker behavior.

---

# 49. BE-OPS-CFG-024 — Lower-fidelity runtime is declared

If local/test uses InMemory transport:

```text
do not claim RabbitMQ-specific behavior proven
```

Use production-like integration for broker-specific claims.

---

# 50. RabbitMQ options

Current config exposes technical settings including:

```text
host
port
vhost
username/password
SSL
prefetch
retry/circuit-breaker values
```

Exact numeric values are runtime tuning, not canonical architecture constants.

---

# 51. BE-OPS-CFG-025 — Runtime tuning is environment/workload-driven

Do not hard-code universal:

```text
prefetch
retry count
pool size
circuit threshold
```

into architecture docs.

Validate/tune with capacity/reliability evidence.

---

# 52. Redis configuration

Redis endpoint/password/port are runtime settings.

Redis is not product truth.

If Redis is unavailable, behavior follows cache/rate-limit/coordination authority and failure mode.

---

# 53. BE-OPS-CFG-026 — Redis outage cannot broaden security

Security-sensitive cache/rate-limit failure modes MUST follow approved security architecture.

Do not default to broad authorization because Redis is unavailable.

---

# 54. Email/SMTP

Current backend can configure email/provider mechanics.

Provider enablement and credential belong to Infrastructure runtime.

Product decides when an email/notification should exist.

---

# 55. BE-OPS-CFG-027 — Provider enablement does not move recipient semantics into config

Do not encode a list of privileged business recipients/permission rules in provider options unless product explicitly owns that configurable fact.

---

# 56. OAuth provider config

OAuth runtime config can include:

```text
Enabled
ClientId
ClientSecret
AuthorizationEndpoint
TokenEndpoint
UserInfoEndpoint
JwksUri
RedirectUri
Scopes
```

Provider-specific technical details remain at the Infrastructure/API edge.

---

# 57. BE-OPS-CFG-028 — OAuth redirect/provider config is environment-scoped

Development/staging/production callbacks MUST NOT accidentally cross environments.

A staging callback MUST NOT authenticate into production state.

---

# 58. Frontend redirect URLs

Backend can need frontend success/failure URLs for OAuth flows.

These are environment routing config, not product authorization.

Validate allowed targets.

---

# 59. BE-OPS-CFG-029 — Redirect target is trusted configuration

Do not accept arbitrary client-provided post-auth redirect URL without a safe allowlist/contract.

Avoid open redirect.

Current contract (`OAuth` section, `OAuthRedirectOptions`):

```text
FrontendSuccessUrl   where a completed OAuth sign-in lands (/auth/callback)
FrontendFailureUrl   where a failed OAuth sign-in lands (/sign-in)
FrontendMfaUrl       where an OAuth sign-in that needs a second factor lands (/sign-in?step=mfa)
```

A start for an unknown, disabled or unconfigured provider redirects to `FrontendFailureUrl` with `error=identity.oauth.provider-unavailable`; the browser never lands on a JSON answer for it.

The only client-influenced part is the person's return path. `returnUrl` on `GET /auth/oauth/{provider}/start`
is validated (an internal root-relative path: one leading slash, no backslash, no control character,
no percent-encoded variant of those, at most 512 characters) and stored in the OAuth state. The callback
appends it as `?returnTo=<path>` to the success or MFA URL only when it passes the same check
(`SafeReturnPath`); otherwise it is dropped. The frontend repeats the check before navigating.

An OAuth sign-in of an MFA-enabled user issues no session. The challenge travels in the `mfaChallenge`
cookie, never in a URL: httpOnly, SameSite=Lax, Secure when the request is HTTPS, path `/api/v1/auth/mfa`,
lifetime at most the challenge lifetime and five minutes. `POST /auth/mfa/verify` reads it when the body
has no challenge (a body challenge wins), clears it on success and when the challenge is expired or
exhausted, and answers `identity.mfa.challenge-invalid` when neither exists. The five-wrong-codes limit
per challenge is unchanged.

---

# 60. JWT settings

Current config includes:

```text
Audience
Issuer
SecretKey
expiration settings
```

Signing material is secret.

Issuer/audience define trust context.

---

# 61. BE-OPS-CFG-030 — JWT signing config fails safe

An enabled JWT authentication host MUST NOT silently start with:

```text
empty/weak placeholder production secret
wrong issuer/audience
```

Startup validation/security tests should detect this.

---

# 62. Data Protection

Current API binds Data Protection options and can persist keys to a configured filesystem path.

Data Protection key continuity affects:

```text
cookies/tokens/protected payloads
```

depending on use.

---

# 63. BE-OPS-CFG-031 — Data Protection key lifecycle matches deployment topology

If multiple instances/restarts must decrypt the same protected data, key persistence/shared availability must support that contract.

Ephemeral instance-local keys are only valid when losing decryptability is acceptable.

---

# 64. Data Protection path

A filesystem path is runtime mechanism.

In containers, ensure:

```text
writable path
persistence if required
least privilege
secret/key protection
```

Do not assume container filesystem is durable.

---

# 65. BE-OPS-CFG-032 — Container filesystem is not durable business/key storage by default

Use explicit mounted/persistent/key service when durability is required.

---

# 66. Forwarded headers

Current config supports:

```text
TrustAllInDevelopment
ForwardLimit
KnownProxies
KnownNetworks
```

Proxy trust affects:

```text
scheme
source IP
rate limiting
security audit
```

---

# 67. BE-OPS-CFG-033 — Forwarded headers are trusted only from configured proxy boundary

Do not trust arbitrary internet-supplied `X-Forwarded-*` values.

Development convenience MUST NOT leak into production trust policy.

---

# 68. CORS

Allowed origins are environment-specific runtime configuration.

They must match the actual frontend deployment origins requiring browser access.

CORS is not resource authorization.

---

# 69. BE-OPS-CFG-034 — Credentialed origin config has no permissive production fallback

Missing production origins SHOULD fail or deny rather than switch to wildcard.

---

# 70. HTTPS redirection/HSTS

Current environment profiles differ in HTTPS-redirection behavior.

Host security can rely on proxy/TLS topology.

Do not infer actual public TLS termination from one local setting.

---

# 71. BE-OPS-CFG-035 — TLS/forwarding behavior is resolved with deployment topology

Avoid redirect loops or false secure-scheme assumptions behind reverse proxy.

Production proxy/trusted-forwarding config must be coherent.

---

# 72. Health thresholds

Current config contains health thresholds for outbox/dead-letter age/count.

Numeric thresholds are operational values.

Do not freeze them in architecture.

---

# 73. BE-OPS-CFG-036 — Health threshold has an operational owner and meaning

A threshold SHOULD correspond to:

```text
degraded
unhealthy
actionable backlog
```

not arbitrary numbers copied across environments.

---

# 74. OpenAPI export mode

Current `Program.cs` supports OpenAPI export mode and injects safe dummy connection/security values to build endpoint metadata without normal runtime dependency connections.

This is a tooling mode, not a production runtime mode.

---

# 75. BE-OPS-CFG-037 — Export/tooling mode cannot be reachable as normal production service behavior

Tooling configuration MAY bypass normal runtime connections only to generate deterministic artifacts and terminate.

It MUST NOT serve customer traffic with dummy credentials/config.

---

# 76. DI validation in export mode

Current export mode disables some service-provider validation because endpoint metadata generation does not require normal runtime resolution.

This exception is scoped to export mode.

---

# 77. BE-OPS-CFG-038 — Tooling exception does not become runtime precedent

Do not disable DI scope/build validation in normal host merely because export mode does.

---

# 78. Startup middleware/runtime order

Program startup currently orders host middleware explicitly:

```text
forwarded headers
exception handling
correlation
CSRF
security headers
pre-auth rate limiting
HSTS/dev Swagger
CORS
HTTPS redirect
authentication
request context
authenticated rate limit
security audit
authorization
endpoints
```

Exact implementation is source evidence.

Dependency/trust ordering is architectural.

---

# 79. BE-OPS-CFG-039 — Runtime middleware ordering follows prerequisite state

Examples:

```text
authenticated rate limit
→ after authentication

request execution context
→ after principal

endpoint execution
→ after host security pipeline
```

Do not reorder without security/API review.

---

# 80. Startup dependency readiness

A service should not report ready before dependencies/config required for its workload are safe.

Do not block liveness on every optional provider.

Distinguish readiness from liveness per operations architecture.

---

# 81. BE-OPS-CFG-040 — Optional dependency failure does not automatically fail whole process

If a capability is safely disabled/degraded:

```text
service can remain ready for unaffected workloads
```

provided health/degradation is observable and product semantics remain honest.

---

# 82. Runtime shutdown

Current host sets a bounded shutdown timeout.

Shutdown must allow:

```text
request drain
consumer stop
lease/claim cleanup
flush/commit boundaries
```

as mechanisms require.

Exact timeout is tuning.

---

# 83. BE-OPS-CFG-041 — Graceful shutdown preserves delivery correctness

Do not acknowledge/abandon in-flight durable work in a way that makes it unrecoverable.

Crash/restart remains a supported failure mode.

---

# 84. Local Compose

Current local runtime uses `docker-compose.dev.yml`.

It provides development topology for dependencies and app hosts.

Local Compose reproduces protocols and workflows.

It does not claim production scale/topology.

---

# 85. BE-OPS-CFG-042 — Local runtime prioritizes protocol fidelity, not production topology symmetry

Use real PostgreSQL/Redis/RabbitMQ where their semantics matter.

Do not reproduce every production infrastructure component merely for symmetry.

---

# 86. Staging/production Compose

Current repository has staging/production Compose overlays.

They are current deployment evidence. They run the backend as three roles (`backend-api`, `backend-realtime`, `backend-worker`) behind PgBouncer; sections 23C to 23G describe that split, its health probes, the pooler and the shared key ring.

Repository Infrastructure docs own the canonical deployment-runtime model.

Backend docs only describe how backend configuration participates.

---

# 87. BE-OPS-CFG-043 — Backend runtime does not assume one deployment provider

Configuration contracts should survive migration from Compose to another orchestrator/provider.

Provider/orchestrator-specific secret injection belongs to deployment/IaC evidence.

---

# 88. Configuration drift

Potential drift surfaces:

```text
appsettings
env template
Compose env mapping
typed options
startup validation
provider registration
tests
```

A rename/change must update all required producers/consumers.

---

# 89. BE-OPS-CFG-044 — Configuration key rename is compatibility work

During overlapping old/new deployment, support or coordinate:

```text
old env key
new env key
rollout order
deprecation/removal
```

when the runtime platform can contain mixed revisions.

Do not rename a production secret key casually.

---

# 90. Unknown configuration

Unused/stale configuration should be removed after consumer inventory.

Do not keep dead production secret names indefinitely because no one knows if they matter.

Removal should be evidence-based.

---

# 91. BE-OPS-CFG-045 — Configuration has one logical owner

For every setting know:

```text
who binds it
who validates it
what capability consumes it
whether secret
binding time
failure behavior
```

Avoid duplicate differently-named settings controlling the same mechanism.

---

# 92. Build-time versus startup/runtime config

Backend server configuration is normally startup/runtime bound.

Do not confuse it with frontend public build-time variables.

If a backend value becomes build-time, justify because it reduces deployment flexibility.

---

# 93. BE-OPS-CFG-046 — Secret is never compile-time baked into backend artifact by default

Runtime injection is preferred so artifacts can be promoted unchanged across environments.

---

# 94. Environment promotion

A release artifact should be promotable with environment-specific runtime config/secrets.

Product behavior remains the same.

Deployment rollout details belong to repository Delivery/Infrastructure.

---

# 95. BE-OPS-CFG-047 — Promotion changes environment binding, not source identity

Do not rebuild application source differently for staging/prod merely to embed secrets.

Use the same tested artifact where release architecture supports it.

---

# 96. Configuration diagnostics

Operators need to diagnose effective non-secret config.

Expose safe categories/state such as:

```text
provider enabled/disabled
transport type
RLS enabled
migration-on-startup mode
environment name
release identity
```

without secret values.

---

# 97. BE-OPS-CFG-048 — Effective configuration is inspectable safely

If a runtime failure depends on configuration, operators should not need to dump all environment variables to discover the mode.

Use safe structured startup/health diagnostics.

---

# 98. Logging level

Logging verbosity varies by environment.

Do not enable sensitive EF/provider detail in production merely to match Development diagnostics.

Use temporary controlled escalation if needed.

---

# 99. BE-OPS-CFG-049 — Diagnostic verbosity does not leak secrets/private data

Higher log level must still honor redaction/privacy rules.

Debug mode is not authorization to print credentials.

---

# 100. Runtime config tests

Tests should cover critical option validation and mode-specific registration where failure could create:

```text
security bypass
wrong provider
data loss
partial startup
```

Do not test every simple scalar default with low value.

---

# 101. BE-OPS-CFG-050 — Test config boundary at the point of risk

Examples:

```text
missing production JWT secret fails
invalid RLS option fails
provider disabled selects supported fallback
RabbitMQ config maps correctly
```

Use targeted tests.

---

# 102. Configuration change classification

Typical:

```text
non-secret logging tweak
→ C7 low risk

new provider/runtime option
→ C7

JWT/CORS/RLS/CSRF/rate-limit
→ C6 + C7

database/migration runtime policy
→ C4 + C7

secret key rename
→ C7 + rollout compatibility
```

---

# 103. Operational review checklist

```text
[ ] setting owner
[ ] secret/non-secret
[ ] source/default
[ ] environment override
[ ] typed binding
[ ] startup validation
[ ] binding time
[ ] failure mode
[ ] local/staging/prod behavior
[ ] rollout compatibility
[ ] safe diagnostics
[ ] tests
```

---

# 104. Provider config checklist

```text
[ ] enabled state
[ ] endpoint
[ ] credential source
[ ] timeout
[ ] retry/failure policy
[ ] callback/redirect
[ ] environment isolation
[ ] secret redaction
[ ] startup validation
```

---

# 105. Database runtime checklist

```text
[ ] connection secret
[ ] migration mode
[ ] RLS mode
[ ] seed mode
[ ] system privilege
[ ] pool/session assumptions
[ ] startup/readiness
[ ] explicit admin commands
```

---

# 106. Stop conditions

Stop runtime/config implementation if:

- product behavior is being changed through ambient environment instead of owning product contract;
- production secret would be committed;
- missing security config would fail open;
- provider missing credential is indistinguishable from intentionally disabled;
- local reset can ambiguously target production;
- RLS required environment can silently start disabled;
- migration/admin privilege is being given permanently to steady-state runtime without need;
- callback/redirect can cross environments unexpectedly;
- config rename has no mixed-version rollout plan;
- OpenAPI export/tooling dummy config could serve normal traffic;
- a config dump would expose secret values;
- development trust/defaults are being copied to production.

---

# 107. Executable evidence

Current primary evidence:

```text
backend/src/Notrelix.API/Program.cs
backend/src/Notrelix.API/appsettings*.json
backend/src/Notrelix.Infrastructure/DependencyInjection.cs
.env.example
docker-compose*.yml
Makefile
```

Useful local commands are defined by the Makefile, including:

```text
make dev-up
make dev-down
make db-migrate
make db-seed
make db-init
make db-rls
make be-build
make be-test
make config-dev
```

---

# 108. Related canonical owners

Backend architecture:

```text
../architecture/application-model.md
../architecture/infrastructure-and-data.md
../architecture/platform-and-messaging.md
../architecture/api-and-contracts.md
../architecture/security-tenancy-authorization.md
```

Repository:

```text
../../../docs/infrastructure/environment-model.md
../../../docs/infrastructure/deployment-runtime.md
../../../docs/infrastructure/containerization-and-local-services.md
../../../docs/delivery/local-development.md
../../../docs/operations/service-degradation.md
```

---

# 109. Non-responsibilities

This document does not define:

```text
schema/data migration semantics
exact production cloud provider
Kubernetes/Terraform manifests
frontend VITE/NEXT public config architecture
product feature flags/entitlement semantics
exact SLO/RPO/RTO values
```

Use the owning documents.

---

# 110. Final runtime rule

A healthy backend runtime can be stated as:

```text
promoted artifact
+
validated environment configuration
+
external secret delivery
+
explicit dependency selection
+
least-privilege runtime identity
        ↓
safe composition/startup
        ↓
honest readiness/degradation
        ↓
server-authoritative use cases
```

with:

```text
no committed production secret
no ambient product semantics
no permissive security fallback
no ambiguous destructive command
no accidental environment crossover
no hidden provider mode
no tooling dummy config serving traffic
```

The objective is a runtime whose technical variability is explicit and replaceable while the product/security/data contracts remain stable.

---

# 23B. Storage and attachment upload options

`Storage` (Infrastructure, `StorageOptions`, validated on start):

| Key | Default | Meaning |
|---|---|---|
| `Storage:BasePath` | `storage` | Local-filesystem root of `LocalStorageProvider`. Objects are never served by a static route; they are read only through authorised API operations. |

`Collaboration:Attachments` (Application, `AttachmentUploadOptions`, validated on start by `AttachmentUploadOptionsValidator`):

| Key | Default | Meaning |
|---|---|---|
| `MaxFileSizeBytes` | 104857600 (100 MB) | Hard per-file cap, enforced while the body is streamed. Allowed range 1024 to 1 GiB. The API raises the request-body limit for the upload route only, to this value plus 1 MiB of multipart framing. |
| `MaxAttachmentsPerItem` | 50 | Maximum non-deleted attachments (links included) per board item. Range 1 to 1000. Checked early (fail fast) and authoritatively under a short advisory lock right before the row is added, for files and links alike. |
| `BlockedExtensions` | executable and script extensions (exe, msi, dll, bat, cmd, com, scr, ps1, vbs, sh, jar, apk, js, mjs, html, htm) | Lower case, no dot. Executable content signatures are refused independently of the extension. |

`Collaboration:Attachments:Retention` (Infrastructure, `AttachmentRetentionOptions`, validated on start by `AttachmentRetentionOptionsValidator`) configures the attachment object reaper (`AttachmentObjectReaperService`, a hosted service):

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | When false the reaper deletes nothing. |
| `DeletedFileRetention` | `30.00:00:00` (30 days) | How long the object of a soft-deleted stored-file attachment is kept, counted from the deletion time, before it is purged and the row marked purged. Minimum 1 hour. |
| `OrphanGracePeriod` | `1.00:00:00` (24 hours) | Minimum age (provider last-modified time) of an object with no referencing row before it is removed as an orphan. Must be longer than the longest upload; minimum 1 hour. |
| `Interval` | `01:00:00` (1 hour) | Time between passes. Range 10 seconds to 1 day. |
| `BatchSize` | 100 | Rows/objects handled per claim transaction. Range 1 to 1000. |

Several API instances may run the reaper at the same time: purge rows are claimed with `FOR UPDATE SKIP LOCKED` and the orphan sweep is elected with a transaction-scoped try-advisory lock. The reaper runs under the explicit system (worker) tenant context and RLS worker scope; it touches only `collab.attachments`.

Known gap (slice 1): no malware scanning. Mitigations: server-derived content type, forced `Content-Disposition: attachment` and `nosniff` for everything except sniffed raster images, executable refusal. A scan hook needs its own decision.

# 23C. Runtime roles (`Runtime:Roles`)

One image runs every process role. `Runtime:Roles` selects the planes a process serves (`RuntimeRoles`, `Notrelix.Infrastructure.Options`):

| Role | Serves | Hosted services | Readiness depends on |
|---|---|---|---|
| `api` | every REST endpoint (`MapEndpoints` → API endpoints) and the health probes | none | database, Redis |
| `realtime` | the WebSocket gateway (`Realtime:Gateway:Path`, default `/api/v1/realtime`) and the health probes | none | database, Redis |
| `worker` | the health probes; the 14 background jobs (outbox relay, email dispatch, retention and purge sweeps, Chat retention, export and digest, board transfers, due-date notices, object reapers); the MassTransit consumers | all 14 | database, Redis, outbox backlog, broker reachability |

Rules:

- Absent `Runtime:Roles` means every role, so a single process behaves as it did before roles existed.
- Forms: `Runtime__Roles=api,realtime` (comma-separated scalar) or `Runtime__Roles__0=api` (list). Names are case-insensitive and trimmed.
- Unknown names, an empty value or an empty list stop the host at startup with an `InvalidOperationException` that names the bad value and lists the valid roles. Validation runs before any service is registered.
- Without the `worker` role no background hosted service is registered, and MassTransit registers no consumers, so the process publishes to the bus but creates no receive endpoints. Options, validators and the scoped runners stay registered in every role; they start no work.
- `RuntimeDatabaseRoleGuard` (registered by the persistence layer, not by the worker) is the one hosted service every role keeps. It refuses a serving login that row-level security cannot constrain; it is a safety check for a process that touches the database, not a background job.
- The OpenAPI export always describes every role, whatever `Runtime:Roles` says.

Verification: `Notrelix.Infrastructure.Tests/Runtime/RuntimeRolesTests` (parsing, failure cases) and `RuntimeRolesRegistrationTests` (no worker hosted service without `worker`, fourteen with it). Route mapping follows the same switch in `EndpointRouteBuilderExtensions.MapEndpoints`.

BE-OPS-CFG-051: a role is a deployment decision, not a product one. The same endpoint code and the same bounded contexts run in every role; a role only decides which planes are mounted in a process.

---

# 23D. Health probes

| Probe | Path | Meaning | Checks |
|---|---|---|---|
| Liveness | `/health/live` | the process is up and serving HTTP | none (never calls a dependency) |
| Startup | `/health/startup` | the process has finished starting: option validation passed (it runs while the host builds) and the database role guard (`RuntimeDatabaseRoleGuard`) has finished | none (public, names no dependency); 503 `starting` until then, 200 `started` after |
| Readiness | `/health/ready` | the process can take traffic for the roles it runs | the checks tagged `ready` whose role tag matches a running role |
| Full status | `/health` | every registered check, for operators | all checks; 503 only when a check is Unhealthy |

Checks and the roles that need them (tags `role:api`, `role:realtime`, `role:worker`):

| Check | Tags | Registered when | Unhealthy means |
|---|---|---|---|
| `database` | `ready`, every role | always | `ApplicationDbContext` cannot reach PostgreSQL |
| `redis` | `ready`, every role | always | Redis ping fails |
| `outbox` | `role:worker` | the worker role runs | the outbox backlog passes `HealthChecks:Outbox` thresholds. An alert, not a dependency: it shows on `/health` only |
| `automation` | `role:worker` | the worker role runs | Degraded when an Automation run waits, or stays unfinished, for 5 minutes; Unhealthy after 1 hour. An alert like `outbox` |
| `broker` | `ready`, `role:worker` | the worker role runs and `Messaging:Transport=RabbitMQ` | a TCP connect to `Messaging:RabbitMQ:Host`:`Port` fails within 2 s (reachability only; MassTransit reconnects by itself) |
| `masstransit-bus` | `ready`, every role | always; MassTransit registers it itself | the bus is not started or has lost its transport |

Readiness is role-aware on purpose, and it holds dependencies only: the database, Redis and the broker. A backlog or a dead letter does not stop a worker from working, and taking the worker out makes a backlog worse, so no backlog check carries the `ready` tag.

Alerts: every process runs its own checks each 30 seconds and writes one log line when a check changes state (`Health check outbox went from Healthy to Unhealthy: Dead-letter count: 3`; Warning for Degraded, Error for Unhealthy, Information for a recovery; logger `HealthStatusLog`). A check that stays bad is not repeated. The repository ships no alert receiver: watching this line and sending it to somebody belongs to the monitoring of the installation. `/health` and `/health/ready` ask for the `InternalService` role, and the only credential that carries it is accepted under `/internal/collab` only, so today no caller reads either path and the log line is the signal.

An `outbox` alert for dead letters clears when an operator requeues or discards them on the Dead letters screen of the operator console. The Automation screen shows what the `automation` alert is about; a run that never finishes is settled with the "Stuck provider claim" procedure above.

`/health/startup` is the deploy proof of the database role setup (UC-PLT-D01, D02): in Enforce mode a guard that finds an owner, superuser, BYPASSRLS or worker-fallback login stops the host, so a process that answers 200 has had its application, background and operator logins read back and constrained; the same step logs their role names once (`Runtime database roles are constrained by row-level security`). A startup probe gives a slow start time before the liveness probe may restart it.

The backend image's `HEALTHCHECK` calls `/health/live`. Compose does not gate `depends_on` on readiness for the backend services; nginx starts after them and returns 502 until the upstream answers. The `/health/` prefix is routed to `backend-api` at the edge in both gateways.

BE-OPS-CFG-052: a probe answers for the process it runs in. Liveness never depends on a dependency, so a database outage restarts nothing; readiness removes a process from rotation without restarting it.

---

# 23E. Connection pooling (PgBouncer) and the migration path

Production and staging send application traffic through PgBouncer (`edoburu/pgbouncer`, pinned in `delivery/images.lock.toml` as `images.pgbouncer` and in the overlays by `NOTRELIX_PGBOUNCER_IMAGE`). Configuration: `infra/pgbouncer/pgbouncer.ini`.

| Setting | Value | Why |
|---|---|---|
| `pool_mode` | `transaction` | a server connection serves one transaction at a time, so the server-side pool is far smaller than the sum of the Npgsql pools |
| `auth_type` | `scram-sha-256` | the userlist holds the two runtime passwords in plain text, which PgBouncer accepts for any server-side password method |
| `default_pool_size` | 30 per login | two runtime logins give 60 server connections, leaving headroom under PostgreSQL's default `max_connections` of 100 for owner-direct work |
| `max_client_conn` | 600 | three backend processes, each with an Npgsql pool of up to 100 |
| `max_prepared_statements` | 0 | the backend uses no protocol-level prepared statements (Npgsql auto-prepare is off) |
| `ignore_startup_parameters` | `extra_float_digits` | the parameter Npgsql sends that PgBouncer would otherwise reject |

Npgsql keys on the two runtime strings (`ConnectionStrings__NotrelixDb`, `ConnectionStrings__NotrelixWorkerDb`): `Host=pgbouncer;Port=6432`, `No Reset On Close=true` (transaction pooling makes the reset commands meaningless, and everything the backend sets is transaction-scoped), `Max Auto Prepare=0`.

What transaction pooling requires of the backend, all true today:

- RLS session values use `set_config(..., true)` (transaction-local). They are set inside the request transaction and do not outlive it.
- Advisory locks are the `pg_advisory_xact_lock` form only.
- No session `SET`, `LISTEN`, temp tables or `SET ROLE` in application code. The function-level `SET search_path` clauses in the RLS scripts are per function and safe.

BE-OPS-CFG-053: a change that adds a session-scoped feature (a session advisory lock, a temp table, `LISTEN`, a session `SET`, a named prepared statement) breaks under transaction pooling. It must run on the owner connection, or move the pooler to session mode for that login.

Migration path (bypasses the pooler on purpose):

- `ConnectionStrings__NotrelixMigrationDb` points straight at `postgres:5432` with the owner login. `--migrate`, `--seed` and `--rls-apply` use it, and the `backend-api` service runs `--migrate` from the release.
- The pooler and the runtime logins never run DDL.

Password rule: the runtime passwords must not contain `;`, `=` or `"`. The pooler writes them into its userlist in a tmpfs at start, with `printf`, so nothing is persisted.

---

# 23F. Shared Data Protection key ring across roles

`api`, `realtime` and `worker` decrypt what another role wrote: integration secrets (`DataProtectionIntegrationSecretStore`) are written by the API and read by the worker, and MFA secrets and OAuth state use the same ring. All three services therefore set `DataProtection__PersistKeys=true` and mount one named volume at `/var/lib/notrelix/dataprotection-keys` (created in the backend image, owned by `notrelix`). `DataProtectionOptionsValidator` requires `PersistKeys` in Production; the overlays set it.

Keys are stored as files, not encrypted at rest by this setting. Protecting the key volume is part of the host's secret handling (section 13 and BE-OPS-CFG-032).

---

# 23G. Compose topology after the split (staging and production)

| Service | Role | Public route | Networks |
|---|---|---|---|
| `backend-api` | `api` | nginx `/api/` (except realtime), `/health` | backend, egress |
| `backend-realtime` | `realtime` | nginx `/api/v1/realtime` (WebSocket upgrade, 3700 s timeouts) | backend |
| `backend-worker` | `worker` | none | backend, egress |
| `pgbouncer` | pooler | none | backend |

The three backend services share one image: `image: ${NOTRELIX_BACKEND_IMAGE:-notrelix-backend:local}` with `build` on each. The release generator pins `backend-api` by compose service name (`delivery/catalog.toml`), and the worker and realtime services take the same digest from `NOTRELIX_BACKEND_IMAGE`. `scripts/ci/validate-infra.py` checks the topology: one image, each role's `Runtime__Roles`, pgbouncer on every application login, the migration login straight to postgres, the shared key volume, and the realtime route.

Development (`docker-compose.dev.yml`) is unchanged: one backend, no pooler, all roles.
