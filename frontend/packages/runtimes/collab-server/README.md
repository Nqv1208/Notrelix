# @notrelix/collab-server

The live co-editing sidecar: a Hocuspocus server that holds the open shared document of each live page in memory.
It is stateless apart from memory. Every read and write of stored state goes through the .NET internal contract
(`/internal/collab/*`); it never talks to Postgres.

## Run

Needs the backend with live editing on (`Collab__Enabled=true`, `Collab__TicketKey`, `Collab__ServiceToken` starting
with `ncs_`, and the same `ServiceToken` here). In the dev compose: `docker compose -f docker-compose.dev.yml --profile collab up backend-collab`.

| Variable               | Meaning                                                              |
| ---------------------- | -------------------------------------------------------------------- |
| `COLLAB_API_URL`       | Base URL of the API (private network).                               |
| `COLLAB_SERVICE_TOKEN` | Bearer secret for every internal call (`ncs_...`). Required.         |
| `COLLAB_REDIS_URL`     | Redis that carries the access-change signals.                        |
| `COLLAB_PORT`          | WebSocket port, path `/collab` (default 1234).                       |
| `COLLAB_METRICS_PORT`  | Private `/metrics` and `/healthz` port (default 9464, never public). |

## Contract with the API

- `onAuthenticate` posts the client's ticket to `POST /internal/collab/authorize`; the API verifies and consumes it
  (single use), re-decides access as the ticket's person and answers the mode (`edit` or `view`).
- State loads from `GET .../state` (with a `seed` of the block rows while the page has no shared document),
  `GET .../snapshot` and `GET .../updates`; merged update batches go to `POST .../updates` at most once a second;
  compaction goes to `POST .../snapshot`.
- Revocation: a 30 second batched `POST /internal/collab/recheck` per open page, and an immediate recheck on a `Page`
  or `Workspace` access signal on `notrelix:realtime:workspace:*:access`.
- The editor schema version in `src/schema.ts` must equal `Collab:SchemaVersion` on the API; the sidecar is built from
  the same commit as the web bundle.

## Checks

`pnpm typecheck`, `pnpm lint`, `pnpm test`, `pnpm build` (one `dist/server.mjs`), `pnpm smoke` (starts that bundle
against a stub API).
