<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/brand/notrelix-logo-dark.svg">
  <img src="docs/assets/brand/notrelix-logo.svg" alt="Notrelix" width="320">
</picture>

<br>

**One workspace for structured work, documents and conversation, built for teams that need governance.**

<br>

[![CI](https://github.com/Nqv1208/Notrelix/actions/workflows/ci.yml/badge.svg?branch=develop)](https://github.com/Nqv1208/Notrelix/actions/workflows/ci.yml)
[![.NET 9](https://img.shields.io/badge/.NET-9-512BD4?logo=dotnet&logoColor=white)](backend/global.json)
[![React 19](https://img.shields.io/badge/React-19-149ECA?logo=react&logoColor=white)](frontend/pnpm-workspace.yaml)
[![Rust 1.100](https://img.shields.io/badge/Rust-1.100-DEA584?logo=rust&logoColor=white)](desktop/rust-toolchain.toml)
[![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-4169E1?logo=postgresql&logoColor=white)](docker-compose.dev.yml)

[Features](#features) &middot; [Architecture](#architecture) &middot; [Quality](#quality-and-engineering-practice) &middot; [Getting started](#getting-started) &middot; [Documentation](#documentation)

<br>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/board-kanban-dark.png">
  <img src="docs/assets/readme/board-kanban.png" alt="The Notrelix Kanban board with status lanes, assignees, due dates and labels" width="900">
</picture>

</div>

## What is Notrelix

Notrelix is an enterprise work-management platform for teams that outgrow a pile of separate task, wiki and chat tools. Boards, documents, chat and automation share one workspace, one identity and one permission model, so a task, its spec page and the conversation about it stay linked, and a change to the work shows up in every view: Board, Table, Calendar and Timeline.

It is multi-tenant from the database up. Every request is authorized by one access policy engine, and PostgreSQL row-level security enforces tenant isolation a second time underneath the application. Delivery state is tracked use case by use case, not by feature claim: see [Delivery status](#delivery-status).

A staging environment runs at <https://demo.notrelix.me>.

## Screenshots

Captured from the web app running against its mock backend (`pnpm dev:web:mock`), at 1440 px wide, with a dark-mode capture and two 390 px phone captures. The sample workspace is a fictional company whose data is partly in Vietnamese, one of the two shipped languages (Vietnamese and English). The page above switches to the dark capture when GitHub is in dark mode.

<table>
  <tr>
    <td width="50%"><img src="docs/assets/readme/item-popup.png" alt="An item card popup over the Kanban board, with fields, description and comments"><br><sub><b>Item card popup.</b> Fields, description, sub-items, comments and activity in place over the board.</sub></td>
    <td width="50%"><img src="docs/assets/readme/document-editor.png" alt="The block document editor with a page tree"><br><sub><b>Documents.</b> A page tree and a block editor next to the work.</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/assets/readme/chat.png" alt="A chat channel with threads, reactions and a composer"><br><sub><b>Chat.</b> Channels, threads, reactions, mentions and calls.</sub></td>
    <td width="50%"><img src="docs/assets/readme/reports-dashboard.png" alt="A dashboard with completed versus created, status, overdue and workload widgets"><br><sub><b>Analytics.</b> A dashboard of widgets over the boards a person may read.</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/assets/readme/automations.png" alt="The workspace automation page with a rule and its run history, including a failed step with a rerun button"><br><sub><b>Automation.</b> Rules with versions and a run log that shows each step and lets you rerun a failed one.</sub></td>
    <td width="50%"><img src="docs/assets/readme/chat-dark.png" alt="A chat channel in dark mode"><br><sub><b>Dark mode.</b> The theme follows the system setting or a personal choice.</sub></td>
  </tr>
</table>

<table>
  <tr>
    <td align="center"><img src="docs/assets/readme/mobile-board.png" alt="The Kanban board on a 390 px phone" width="260"><br><sub><b>Board, 390 px</b></sub></td>
    <td align="center"><img src="docs/assets/readme/mobile-chat.png" alt="Chat on a 390 px phone" width="260"><br><sub><b>Chat, 390 px</b></sub></td>
  </tr>
</table>

## Features

Everything below is a use case in state `DONE` in the [use-case catalog](docs/workstreams/use-cases/README.md). Items that are `DEFINED`, `IMPLEMENTING` or `BLOCKED` are listed under [Roadmap](#roadmap) or in the status table, not here.

### Work Management

- Board, Table, Calendar and Timeline views over one work model; Kanban lanes with drag and drop.
- Items with assignees, fields, sub-items with derived progress, links between items (waits on, related) and an item card popup that opens in place or as a full page.
- Approvals on items and boards: request, approve, reject, cancel, re-request.
- Bulk edit, saved filters you can share, forms whose questions map to fields, and board templates.
- Boards live in Spaces and carry their own access: members, Teams, external guests on one board, private boards with an impact preview.
- Import tabular data with column mapping, and export a board or a view.
- Archive and trash with a 30-day purge window.

### Documents

- A page tree with nesting, breadcrumbs, favourites, move and a trash.
- A block editor: rich text, structured blocks, images, files and video, references between pages, find and replace, autosave with a visible saved state.
- Named versions, page templates, import of a file as a page, and export of a page, a subtree or a whole workspace.
- Page access that follows Governance: share with a member, and embedding a board never shares it.
- Public page links: a read-only link for one page that ends after 7, 30 or 90 days, is served `noindex`, and works only while a workspace Owner or Admin has turned the workspace switch on (it is off by default). Turning the switch off stops every public link at once.

### Collaboration

- Comments on items and pages, anchored to text, with threads, replies and reactions.
- Mentions that never leak who else exists, follows, and an activity history per item and per page.
- A notification inbox with unread counts, snooze, mark-all-read, preferences, and email notifications.
- Presence: see who else has a page open. New comments arrive live.

### Chat, with voice and video

- Public and private channels, direct messages and group conversations, threads, pins, reactions, mentions and per-space drafts.
- File attachments with upload progress, voice messages, stickers and GIFs, and creating a task from a message.
- Search, retention and purge, role-based channel permissions, moderation, and an email digest for missed mentions.
- One-to-one and group voice and video calls with screen sharing, a call log, and reconnect and recovery (media through LiveKit, see [SYS-ADR-002](docs/decisions/SYS-ADR-002-chat-rich-media-and-calls.md)).

### Automation

- Rules per board or per workspace: triggers (item created, moved to a group, assigned, updated, status changed, deleted, form submitted), conditions, and up to five ordered actions.
- Actions: move, change status, assign, set a field, notify or email, create an item, call an n8n webhook.
- Rules are versioned and every execution freezes the version it ran. Runs show each step, keep what already happened on partial failure, retry within one budget, and allow a failed step to be rerun.
- Safety built in: a rule stops when its runner loses access, chains and runaway rules are bounded, a rule stops after repeated failures, and no reusable secret is stored in a rule.

### Integrations

- Outgoing webhooks with signed deliveries, a delivery log, test deliveries and retry with backoff. Secrets are shown once and can be regenerated.
- Provider connections over OAuth with authorization, re-authorization and an explained refusal; tokens sit behind an opaque reference.
- n8n dispatch for Automation, and bounded, verified inbound calendar webhooks that reject replays and never take the tenant from the payload.
- Outgoing webhooks cannot reach internal networks.

### Analytics

- Work reports for a board or the whole workspace, narrowed by board, person or department space, over a period chosen in weeks, with the time the figures were generated.
- Dashboards: create, rename, archive and restore, add and configure widgets, arrange them by move and resize, share privately or with the workspace.
- A person sees only figures from boards they may read, and derived data stays inside its tenant.

### Governance and access control

- Built-in role baseline plus custom roles, assigned per member.
- Explicit grants of a Board or Page to a member or a Team, with levels, listing and removal; guests reach only what was shared with them.
- One access policy engine decides in a fixed order, and a person without access gets the same `NotFound` as a resource that does not exist.
- "Why can or can't I do this" explanations, audit evidence for every grant and revoke, a workspace Sharing and security page and a switch that turns share links off for the whole workspace.

### Identity, SSO and MFA

- Email and password, and sign-in with GitHub, Google or Microsoft (each provider is enabled by configuration).
- Single sign-on routed by verified organization domain (OIDC).
- Time-based one-time-password MFA with recovery codes, and step-up with a second-factor code, the password or a linked provider for sensitive actions.
- A list of sessions and devices with sign-out of one or all others, bounded absolute session lifetime, and workspace API tokens that can be issued and revoked.

### Workspaces and accounts

- Workspaces inside an Account, each with its own address; archive, restore, delete and transfer ownership.
- Members, invitations, roles, Teams and Spaces, with an organization domain that can be added and verified.
- An administration audit trail for the Account.

### Billing

Billing is specified in depth but mostly not shipped: one use case is `DONE` (admitting a member or guest seat when an invitation is accepted). See the status table below.

### Roadmap

These are not shipped, and the catalog says why.

| Area                        | State                                                                                                                                                                                                    |
| --------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Live co-editing             | Designed in [SYS-ADR-003](docs/decisions/SYS-ADR-003-live-co-editing.md); a Yjs and Hocuspocus sidecar exists behind the `collab` compose profile and a flag. Live cursors (`UC-DCT-K03`) are `BLOCKED`. |
| Mobile app                  | Expo and React Native app in `frontend/apps/mobile`, in development. The web app already lays out down to phone widths.                                                                                  |
| Desktop app                 | Rust and GPUI native app in `desktop/`, early: sign-in, Home, board and chat surfaces exist, and the API client is generated from the OpenAPI contract.                                                  |
| SCIM provisioning           | Directory sync and deprovisioning (`UC-ACC-H15`, `UC-ACC-H16`, `UC-WSP-F10`) are `BLOCKED`. SAML single sign-on is also later: SSO is OIDC first.                                                        |
| Board share links, consoles | Board share links exist on the server only: a visitor cannot open one yet (`UC-GOV-G03` is `BLOCKED`). The workspace and account administration consoles (`UC-GOV-H13`, `UC-GOV-H14`) are `BLOCKED`.     |

### Delivery status

Use cases per bounded context, from `node scripts/docs/uc-counts.mjs` (also `make uc-counts`), as of 2026-12-06. A use case is `DONE` when its behaviour, UI and tests meet the catalog entry.

| Context                 | Use cases |    DONE | Not yet done |
| ----------------------- | --------: | ------: | -----------: |
| Accounts                |        42 |      16 |           26 |
| Identity                |        61 |      59 |            2 |
| Workspaces              |        91 |      89 |            2 |
| Governance              |        75 |      39 |           36 |
| Work Management         |       171 |     165 |            6 |
| Documents               |        82 |      81 |            1 |
| Collaboration           |        85 |      82 |            3 |
| Chat                    |        85 |      85 |            0 |
| Automation              |        79 |      62 |           17 |
| Integrations            |        55 |      32 |           23 |
| Billing                 |        99 |       1 |           98 |
| Analytics               |        61 |      21 |           40 |
| Platform and Foundation |        58 |      38 |           20 |
| **Total**               |  **1044** | **770** |      **274** |

## Architecture

Notrelix is a **modular monolith**: five backend projects that are technical responsibility boundaries, not five services, with one bounded context per product area and explicit contracts between them. Extraction seams are kept clean so a service can be split out when an operational boundary justifies it. See the [system overview](docs/architecture/system-overview.md).

```mermaid
flowchart LR
  subgraph Clients
    Web["Web<br/>React 19"]
    Mobile["Mobile<br/>Expo / React Native"]
    Desktop["Desktop<br/>Rust + GPUI"]
    Site["Marketing<br/>Next.js"]
  end

  Nginx["nginx gateway"]

  subgraph Backend[".NET 9 backend (one image, three roles)"]
    API["API<br/>CQRS / MediatR<br/>access policy engine"]
    RT["Realtime gateway<br/>WebSocket"]
    Worker["Worker<br/>outbox dispatch, consumers"]
  end

  Collab["Collab sidecar<br/>Yjs + Hocuspocus<br/>(behind a flag)"]
  LiveKit["LiveKit<br/>voice and video"]
  N8N["n8n<br/>automation webhooks"]

  subgraph Data["Data plane"]
    PGB["PgBouncer"]
    PG[("PostgreSQL 16<br/>row-level security")]
    Redis[("Redis 7")]
    MQ[["RabbitMQ<br/>MassTransit"]]
  end

  Web & Mobile & Desktop --> Nginx
  Site --> Nginx
  Nginx --> API
  Nginx --> RT
  Web -.-> Collab
  Web -.-> LiveKit
  API --> PGB --> PG
  Worker --> PGB
  API -- "outbox row, same transaction" --> PG
  Worker -- "publish" --> MQ
  MQ --> Worker
  Worker --> Redis
  Redis -- "pub/sub" --> RT
  API --> Redis
  Collab -- "service token" --> API
  Collab --> Redis
  Worker --> N8N
```

PgBouncer fronts PostgreSQL in staging and production; the local development stack connects to PostgreSQL directly. The collab sidecar and LiveKit start only under the `collab` and `calls` compose profiles.

### Multi-tenancy and row-level security

- Tenant data carries its owner (workspace or account) and PostgreSQL row-level security policies filter every read and write to the caller's scope. The policies are applied from versioned SQL scripts under `backend/src/Notrelix.Infrastructure/Data/Rls/`.
- The database has three identities that never share a connection. The owner role runs migrations only. The API serves requests as `notrelix_app`, which is not the owner, not a superuser and has no `BYPASSRLS`. Background processing runs as `notrelix_worker`. At start-up the runtime checks its own role and refuses to run as a role that would bypass the policies. See [ADR-011](backend/docs/decisions/ADR-011-database-principal-model.md).
- The request context comes from trusted credentials, never from a payload, and a denied or foreign resource answers with the same `NotFound`.

### Request pipeline, outbox and idempotency

- Every use case runs through a frozen pipeline of exactly seven MediatR behaviors: exception mapping, tracing, request contract and validation, execution context, data session (the transaction and RLS boundary), access control and idempotency. Architecture tests keep it at seven ([ADR-006](backend/docs/decisions/ADR-006-frozen-seven-behavior-pipeline.md)).
- A domain event is written to the **outbox in the same transaction** as the business change. A worker dispatches outbox messages to RabbitMQ through MassTransit with retry, recovers stale claims and holds a later version of a stream behind a failed earlier one. Realtime fan-out happens after commit.
- Unsafe requests carry an idempotency key: a retry with the same key replays the stored result, a reused key with a different request is refused, and stale writes are rejected with `412`.

### Authorization

- One **access policy engine** in the Governance context decides every action on a resource: workspace role, custom role, space-derived access, explicit grant, guest scope and board or page level are evaluated in a fixed order, and the result is a projection the UI shows rather than a second implementation ([ADR-007](backend/docs/decisions/ADR-007-governance-owned-authorization-evaluator.md), [ADR-009](backend/docs/decisions/ADR-009-space-scoped-authorization.md)).
- Every endpoint declares its resource and action. Architecture tests fail the build when a handler can bypass authorization.
- Collections return exactly what a single read would allow, and realtime subscriptions are authorized and closed when permission is lost.

### Decisions

System-wide ADRs live in [docs/decisions](docs/decisions/README.md), backend ADRs in [backend/docs/decisions](backend/docs/decisions/README.md) and frontend ADRs in [frontend/docs/decisions](frontend/docs/decisions/README.md).

## Tech stack

| Layer          | Technology                                                                 | Why                                                                                                        |
| -------------- | -------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------- |
| Backend        | .NET 9, ASP.NET Core, MediatR 14, FluentValidation, EF Core                | A modular monolith with CQRS-style use cases keeps ownership explicit without paying for services early.   |
| Data           | PostgreSQL 16, row-level security, PgBouncer                               | Tenant isolation enforced in the database as well as in the application.                                   |
| Messaging      | RabbitMQ, MassTransit, transactional outbox                                | Events leave the system only after the business change commits, and retry safely.                          |
| Cache, fan-out | Redis 7                                                                    | Shared state for realtime fan-out and the collab sidecar.                                                  |
| Web            | React 19, Vite, TanStack Router and Query, Tailwind CSS 4, TypeScript, Zod | Typed routes, server-state caching scoped per workspace, and design tokens shared with mobile and desktop. |
| Mobile         | Expo, React Native                                                         | One TypeScript codebase and shared feature packages with the web.                                          |
| Desktop        | Rust 2024, GPUI, reqwest                                                   | A native client whose API client is generated from the same OpenAPI contract.                              |
| Live editing   | Yjs, Hocuspocus                                                            | A CRDT sidecar that authorizes through the API with a service token.                                       |
| Calls          | LiveKit                                                                    | Voice, video and screen sharing without running a media server in the backend.                             |
| Marketing      | Next.js                                                                    | A separate host, so no Next.js code enters the shared packages.                                            |
| Monorepo       | pnpm workspaces, Turborepo                                                 | Feature-sliced packages with an enforced dependency manifest.                                              |
| Delivery       | Docker Compose, nginx, GitHub Actions, `deliveryctl`                       | One required CI gate, images pinned by digest, and a staging-verified promotion path.                      |

Exact versions live in the manifests and lockfiles.

## Quality and engineering practice

The quality bar is enforced by tests and CI, not by convention. The numbers below were counted in the repository on 2026-12-06.

| Practice                         | What it proves                                                                                                                                                                                |
| -------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Architecture tests**           | 624 test methods in `Notrelix.Architecture.Tests` guard layer rules, domain purity, the seven-behavior pipeline, endpoint contracts, event contracts and data access rules.                   |
| **Authorization guards**         | Architecture tests fail when a handler can bypass authorization, when an endpoint lacks a resource and action, or when a use case has no security classification.                             |
| **RLS tests under the app role** | `Notrelix.Integration.Tests` (2,318 test methods) runs against real PostgreSQL as `notrelix_app`, with policy coverage and conformance suites, split into nine CI shards.                     |
| **Contract snapshots**           | The OpenAPI document and the event contract are committed (`backend/contracts/`); CI exports the API and fails on any difference. The web client and the Rust client are generated from them. |
| **Design-fidelity tests**        | 124 Playwright specs dump the box tree of a shipped screen and of its approved design (text runs and painted boxes with position, size and colour) and compare them within 1 px.              |
| **Visual and accessibility**     | Playwright visual baselines and axe checks run over the UI foundation and critical surfaces.                                                                                                  |
| **Mock-backed end to end**       | The web app runs against a typed mock backend, so 239 mock e2e specs run without a database.                                                                                                  |

Test inventory: about 11,400 xUnit test methods across seven backend test projects, about 830 frontend test files, 372 Playwright spec files and about 280 Rust tests.

### CI gates

One workflow, `Notrelix CI`, is the pull-request gate. Jobs run in parallel and only for the side that changed, and branch protection requires a single check, `CI gate`.

- **Fast checks first:** `dotnet format`, architecture tests and the OpenAPI comparison on the backend; typecheck, format, lint, the frontend dependency-rule check, i18n check, mock-surface check and client codegen check on the frontend. A failure keeps the heavy jobs from starting.
- **Heavy jobs:** one build of the solution, unit tests per backend project, nine integration shards, four web component shards and the mobile export for iOS and Android.
- **Security:** dependency audit on every pull request, with CodeQL and image scans on schedule.
- **Delivery:** release candidates are built from `release/**`, run as a full stack on the exact image digests and promoted only after staging verification. Details in [ci-cd-architecture](docs/delivery/ci-cd-architecture.md).

## Getting started

### Prerequisites

- Git and Docker with Compose.
- For local code work: Node.js 22 or newer, pnpm 10 or newer, and the .NET 9 SDK (pinned in `backend/global.json`).
- For the desktop app: the Rust toolchain pinned in `desktop/rust-toolchain.toml`.

### Run the full stack

```bash
git clone https://github.com/Nqv1208/Notrelix.git
cd Notrelix
cp .env.example .env.dev     # then fill in the database, Redis and JWT values it lists
make dev-up                  # PostgreSQL, Redis, RabbitMQ, backend, web, marketing and nginx
make dev-logs                # follow logs
make dev-down                # stop
```

| Service                | URL                   |
| ---------------------- | --------------------- |
| Gateway (use this one) | http://localhost:3080 |
| Web app                | http://localhost:5173 |
| Marketing site         | http://localhost:3000 |
| Backend API            | http://localhost:8000 |

Useful targets (`make help` lists the rest):

| Target                                                                                | What it does                                                         |
| ------------------------------------------------------------------------------------- | -------------------------------------------------------------------- |
| `make db-init`                                                                        | Apply migrations and seed data, as the database owner.               |
| `make db-rls`                                                                         | Apply the row-level security policies.                               |
| `make dev-reset`                                                                      | Drop the volumes and rebuild the database, migrations, seed and RLS. |
| `make dev-tools`                                                                      | Add pgAdmin.                                                         |
| `make be-build` / `make be-test`                                                      | Build and test the backend in the dev container.                     |
| `docker compose -f docker-compose.dev.yml --env-file .env.dev --profile collab up -d` | Add the live co-editing sidecar. Use `--profile calls` for LiveKit.  |

The full walkthrough, including first-run steps and ports, is in [local development](docs/delivery/local-development.md).

### Run one app

```bash
cd frontend
pnpm install --frozen-lockfile

pnpm dev:web:mock     # web app against the in-memory mock backend, no database needed
pnpm dev:web          # web app against a running backend
pnpm dev:mobile       # Expo dev server for the mobile app
pnpm dev:marketing    # marketing site
```

```bash
cd desktop
NOTRELIX_API_URL=http://localhost:3080 NOTRELIX_VAULT_FILE=/tmp/nx-token \
  cargo run -p notrelix-desktop --example live    # the app, signed in from a token kept in a file
cargo xtask openapi                               # regenerate the API client from the OpenAPI contract
cargo test --workspace
```

### Test

```bash
make be-test                         # backend, in the dev container
node scripts/docs/uc-counts.mjs      # use-case status table

cd frontend
pnpm validate:fast                   # typecheck, lint, format and architecture checks
pnpm test:web                        # web component tests
pnpm e2e:mock                        # Playwright against the mock backend
pnpm test:ui:a11y                    # accessibility checks
```

Integration tests start real PostgreSQL containers, so Docker must be running. See the [testing strategy](docs/quality/testing-strategy.md).

## Project structure

```text
backend/              .NET 9 solution: Domain, Application, Infrastructure, Platform, API, and the test projects
  contracts/          committed OpenAPI and event contracts
frontend/             pnpm and Turborepo workspace
  apps/               web, mobile, marketing, operator
  packages/           features, product modules, UI and tokens, foundation, runtimes (collab server), dev (mock backend)
  e2e/                Playwright: mock, real, UI and marketing suites
  tooling/            dependency rules, codegen, ESLint, Storybook, test configs
desktop/              Rust workspace: notrelix-desktop, nx-ui (GPUI), nx-api, nx-realtime, nx-native, xtask
infra/                nginx, PgBouncer, PostgreSQL, Redis and n8n images and configuration
delivery/             delivery catalog, policy and image lock read by deliveryctl
tools/deliveryctl/    delivery validation and architecture guards
scripts/              documentation checks and use-case counts
docs/                 product, architecture, decisions, delivery, quality, governance and workstreams
docker-compose*.yml   dev, staging and production stacks
Makefile              local development commands
```

## Documentation

- [Documentation index](docs/README.md): the canonical map of product, architecture, governance, quality, delivery and operations documents.
- [Use-case catalog](docs/workstreams/use-cases/README.md): every use case, its rules and its delivery state.
- [Architecture decisions](docs/decisions/README.md), plus [backend](backend/docs/decisions/README.md) and [frontend](frontend/docs/decisions/README.md) decisions.
- [Product constitution](PRODUCT.md) and [design constitution](DESIGN.md); [domain language](CONTEXT.md) and [context map](CONTEXT-MAP.md).
- [Design mockups, October 2026](docs/design/mockups/2026-10/README.md): the approved screens the UI is measured against.
- [Delivery and CI/CD](docs/delivery/ci-cd-architecture.md), [local development](docs/delivery/local-development.md) and the [Oracle VM runbook](docs/infrastructure/oracle-vm-runbook.md).

## Contributing

Repository rules, the delivery loop and the guide for coding agents are in [AGENTS.md](AGENTS.md); the definition of done is in [docs/delivery/definition-of-done.md](docs/delivery/definition-of-done.md). Work on a branch from `develop` and open a pull request; the `CI gate` check must pass. Commit messages follow Conventional Commits.
