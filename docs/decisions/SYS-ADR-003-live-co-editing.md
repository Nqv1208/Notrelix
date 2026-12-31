---
document_id: SYS-ADR-003
document_type: architecture-decision
status: Accepted
owner: architecture
applies_to:
  - documents
  - collaboration
  - realtime-gateway
  - platform
  - backend
  - frontend
evidence:
  - docs/decisions/SYS-ADR-002-chat-rich-media-and-calls.md
  - docs/product/documents.md
  - docs/workstreams/use-cases/documents.md
  - docs/workstreams/use-cases/collaboration.md
  - docs/workstreams/teams/documents-collaboration.md
  - backend/src/Notrelix.API/Realtime/RealtimeProtocol.cs
  - backend/src/Notrelix.API/Realtime/RealtimeAuthorization.cs
  - backend/src/Notrelix.Application/Features/Documents/Blocks/Commands/BatchUpdateBlocks/BatchUpdateBlocks.cs
  - backend/src/Notrelix.Infrastructure/Documents/Blocks/PostgresPageBlockWriteLock.cs
  - frontend/packages/product/docs/web/src/editor/block-mapping.ts
  - frontend/packages/product/docs/web/src/editor/extensions.tsx
  - frontend/packages/product/docs/state/src/editor/doc-block-saver.ts
  - delivery/images.lock.toml
review_on:
  - decision-superseded
  - editor-engine-change
  - document-block-model-change
  - realtime-protocol-change
  - collab-server-runtime-change
  - tiptap-major-upgrade
  - yjs-major-upgrade
---

# SYS-ADR-003: Live co-editing of document pages

## ID

`SYS-ADR-003`

## Status

Accepted on 2026-12-06. The product owner approved building live co-editing now, with a roadmap, and approved the four product questions (one new Node service, contributors recorded on versions, offline edits that merge, cursors for editors only). The implementation is staged and behind flags, so the current architecture documents are aligned phase by phase (see Compatibility / Migration).

## Date

`2026-12-06`

## Owners

- `architecture`
- `documents` (logical owner)

Semantic co-owners: Collaboration (comments, presence, mentions), Platform (realtime gateway, edge, images), Governance (audit, permissions).

## Context

Two people typing in the same block do not edit together today. The editor saves on a 600 ms debounce and sends top-level block changes with an expected version per block. A stale save gets a 412 with the stored block, and the typist re-applies by hand. Other people's changes arrive as a notify-only `page.changed` frame followed by a refetch. This was a deliberate, owner-approved choice: concurrency is an expected version per block, no CRDT or OT, and live co-editing needs "a later ADR" (Documents owner decision 3). Two use cases, typing and cursor indicators and edit together with live cursors, are blocked on that ADR.

This is that ADR. It has to answer what the product rules for documents demand when simultaneous editing is offered: the authoritative state, operation identity, merge, offline and reconnect, permission revocation, version and checkpoint, and the relationship to history.

Constraints that make the choice durable:

- The page editor is tiptap 3.31.4 on ProseMirror. A top-level node is one block row and carries a `blockId` attribute. The pure mapping `docToDrafts` and `draftsToDoc` already exists and is what save, export and the saver planner use.
- Block rows are the read model for search (trigram index), export, versions and history, page events, comment anchors, mentions, permissions, mobile reads and the 5 000 blocks per page cap. None of those readers may change.
- The realtime gateway is JSON text, notify-only, with 4 KB inbound frames, 20 frames per second and a 256-frame send queue that closes slow consumers. It holds no document state.
- Access is enforced per request through the Application pipeline, with tenant isolation by row-level security. Revocation of page access today waits for a 60 s re-authorization pass.
- The target runtime is one ARM64 VM with Docker Compose, with images pinned by digest.
- The product is dev-only, but every phase must ship behind flags and be reversible without losing text.

## Decision

1. **Convergence machinery: Yjs through y-prosemirror, bound by tiptap's first-party `Collaboration` and `CollaborationCaret` extensions.** The shared document is one `Y.XmlFragment` named `blocks`; each top-level node is a child element carrying its `blockId`. Packages are pinned to the repository's tiptap version (3.31.4) with `@tiptap/y-tiptap` 3.3.1 and `yjs` 13.6.x. The Yjs v13 line is the only supported line; the v14 development branch is out of scope.
2. **A Node collab server (Hocuspocus 4.x) runs as a separate compose service.** It holds one in-memory Y document per open page and speaks the public Yjs and Hocuspocus protocol to browsers through a dedicated `/collab` edge route, not through the realtime gateway. It is stateless apart from memory: authorization, storage and block-row writes all go through .NET over a small private HTTP contract. It runs on the pinned `node:22-alpine` image (the pinned digest publishes `linux/arm64/v8`) and is added to the image lock as a runtime image.
3. **Block rows stay the read model.** The collab server derives rows from the Y document with the same TypeScript mapping the browser uses, diffs against the last projected state with the existing saver planner, and sends the operations to a new .NET command that applies them through the same entities, validators, per-page write lock and save tracker as a REST save. Rows lag the document by 2 to 10 seconds. A projection that fails validation or would delete more than half of a large page is not applied; rows stay at the last good state.
4. **Per-page mode.** A page is `classic` (REST block writes with expected versions, unchanged) or `live` (Yjs). One writer path per page at a time. A page converts to `live` on the first ticket in a flagged workspace, and a live page refuses classic block writes with a conflict. A global kill switch, a workspace flag and the page mode give three rollback levels; rows always remain complete up to the last projection, so rollback loses no text.
5. **Server-assigned identity and authorization.** A browser first calls the API for a short-lived signed ticket (60 s, one page, one user, view or edit, epoch, schema version). The ticket is minted only after the same view or edit permission pipeline the REST endpoints use. The collab server calls .NET to verify and consume the ticket (single use), sets the connection read-only for viewers, and replaces any client-supplied awareness identity with the ticket's name and colour. Revocation is pushed from .NET to the collab server and applied to the live connection immediately; a periodic re-check is the backstop.
6. **Persistence goes through .NET, not direct Postgres.** The collab server never connects to Postgres. It appends one merged update batch per second per page, and writes snapshots, through internal endpoints that run under the existing page lock and tenancy context. Compaction replaces the log prefix by a snapshot.
7. **Cursors and selections ride Yjs awareness** for editors only, ephemeral and never stored. Presence avatars stay on the gateway.
8. **Undo is per user** through the Yjs undo manager; the ProseMirror history extension is off in live mode.
9. **Offline edits merge** through a local IndexedDB copy per page and epoch. The classic editor keeps its current offline behaviour behind the flag.
10. **Versions record contributors.** Automatic and named versions after a live session record every contributor, with the last contributor as the single actor existing consumers see.

Ruled out: Automerge, ProseMirror collab, relaying Yjs frames through the realtime gateway, a Yjs host inside the .NET process, direct Postgres access from the collab server, and keeping block-level locking as the only mechanism.

Unchanged: block rows and their validators, the 5 000 block cap, the 20 000 character text cap, REST endpoints and their permissions, comments and anchors, export, search, versions, mobile as a read-only consumer of rows, and the notify-only gateway for everything except typing.

## Alternatives Considered

### Alternative A — Automerge with automerge-prosemirror

**Description**

Use Automerge as the document CRDT with its ProseMirror binding.

**Benefits**

- Strong history and branching model.
- Rust core.

**Costs / risks**

- The ProseMirror binding describes itself as beta quality with an unstable API. The binding is the editor-critical piece.
- No first-party tiptap binding, thinner cursor and undo story, and no .NET implementation of its sync server.

**Why not chosen**

The editor integration is the highest risk part of the project and this option puts a beta component there, while Yjs has a maintained first-party tiptap binding.

### Alternative B — ProseMirror collab with a .NET authority

**Description**

Steps with a central authority in .NET: concurrent steps are rejected and rebased by the client.

**Benefits**

- Small, official, well understood. The authority fits the .NET side and needs no new runtime.

**Costs / risks**

- Offline merge is weak: clients rebase against a linear history, so long offline sessions are the failure case.
- Every keystroke is round-trip gated, undo across rebases is custom work, and the step log, compaction and reconnect catch-up are code we own.

**Why not chosen**

The owner asked for offline merge. This is the documented fallback if the Node service had been refused; it was not.

### Alternative C — Yjs hosted inside .NET (YDotNet or a C# port)

**Description**

Run the Yjs document server in the API or a .NET worker.

**Benefits**

- One runtime, one deployment.

**Costs / risks**

- The binding of the Rust Yjs port describes itself as early and subject to API change; its published native packages list Windows, Linux and macOS without ARM64. The C# port does not support the XML types that y-prosemirror needs.
- The projection and the awareness protocol would have to be written a second time in C#, duplicating the browser's block mapping.

**Why not chosen**

It trades one more small container for a native dependency with unproven ARM64 support and a second implementation of the mapping, which could drift from the editor and export. The public Yjs protocol keeps this reversible: only the server would be swapped.

### Alternative D — Relay Yjs frames through the realtime gateway

**Description**

Carry binary Yjs messages over the existing gateway connection.

**Benefits**

- One socket, existing authorization.

**Costs / risks**

- The gateway is JSON text with a 4 KB inbound cap and a 256-frame queue that closes slow consumers, and it keeps no document state. Document traffic would share limits and queues with chat, boards and presence.

**Why not chosen**

Wrong shape for document traffic. The gateway's authorization pattern is reused; its pipe is not.

### Alternative E — Collab server writes to Postgres directly

**Description**

Give the Node service its own database role and persist updates and snapshots itself.

**Benefits**

- One fewer hop for appends.

**Costs / risks**

- A second implementation of the tenancy session context for row-level security, the page write lock and the epoch rules, outside the Application pipeline, audit and the proof tests that guard them.
- The measured payloads do not need the shortcut (see Evidence): one merged batch of about 330 bytes per second per active page, and snapshots of 0.3 to 1.7 MiB at most every few minutes.

**Why not chosen**

It adds a second database writer and a second tenancy implementation to save an HTTP hop whose cost is negligible at these sizes.

### Alternative F — Block locking plus live cursors only

**Description**

Keep expected versions and add cursors and a "typing in this block" hint.

**Benefits**

- No new infrastructure.

**Why not chosen**

Two people in one block would still get conflict notices. It remains the classic mode behind the flag.

## Consequences

### Positive

- Keystrokes reach other editors within a fraction of a second; same-block edits merge instead of conflicting; offline edits merge; undo is per person; remote cursors exist.
- The projection reuses the browser's own mapping code, so rows cannot drift from what the editor and export produce. Every non-typing reader keeps working unchanged.
- Rollback is a flag flip and never loses text, because rows are complete up to the last projection.

### Negative / trade-offs

- One more runtime and container in staging and production (idle about 55 to 80 MB, up to a few hundred MB on a very large page with many simultaneous connects).
- Rows lag the live document by up to 10 seconds. Readers that need the exact text (named versions, export of the open page, trash and archive, last editor leaving) must flush first.
- Offline merges are deterministic but sometimes surprising. Concurrent splits of the same block at the same position duplicate the tail text (measured, see Evidence); this is inherent to the Yjs ProseMirror binding.
- A client whose schema is older or newer than the server's can delete content for everyone (measured), so schema skew is a hard gate, not a soft warning.
- Per-keystroke history and "who typed this" stay out of scope; history is still the version list.

### New obligations

- tests/gates:
  - Failing-first security tests for the viewer write, revocation, ticket misuse, forged awareness, forged blocks and tenant isolation, run under the application database role, not the owner role.
  - A hostile-network convergence suite (randomized operations over several replicas with disconnects) and a rows-equal-projection check over every block type, run in CI.
  - A rollback drill: edit live, flip the flag, reopen classic, rows and text equal.
- operations:
  - A collab service in compose with a memory limit, health check and graceful drain; sharding by page id at the edge; a pinned runtime image entry in the image lock.
  - Metrics for connections, update bytes, document size, store lag, projection lag, revocation latency and epoch resets; a runbook for sidecar down, projection failing, oversize document, forced reseed and the kill switch.
- security:
  - Exact schema-version equality at ticket time and at every reconnect.
  - Ticket single use enforced by .NET, not by sidecar memory.
  - Security events written through the existing audit service.
- performance:
  - Limits as configuration: 8 MiB document hard limit with a 6 MiB warning, 256 KiB per live update, 50 updates per second per connection, 25 editors and 100 viewers per page.
  - Staggered reconnect so a deploy does not make every client request a full document at once.
- documentation:
  - The canonical architecture documents, the documents product rules and the affected use cases are updated phase by phase (see below).
- ownership:
  - Documents owns the projection and the page mode; Platform owns the collab service runtime and edge route.

## Compatibility / Migration

- **No bulk migration.** A page converts when it is first opened in a workspace with the flag on. Nothing changes for any other page.
- **Additive schema only.** Two tables (collab state and the update log) and two page columns (`edit_mode`, default `classic`) with the same tenancy columns and row-level security as the blocks table. Expand-contract rules apply.
- **Decision 3 is refined, not reversed.** Documents owner decision 3 says no CRDT or OT now and names a later ADR. This ADR is that ADR. Expected versions remain the rule for classic pages and for every writer outside the editor. The use-case text for stale-save rebase and offline editing stays valid for classic mode; the live-mode behaviour is added beside it, not instead of it.
- **Staged alignment (DEC-005).** The canonical current architecture is aligned in the phases that build each part: the use-case catalog entries for typing and cursor indicators and for live editing are rewritten when the web binding and the other writers land, and the documents architecture document gains the live-mode description when the mode switch lands. Until then the catalog states they are blocked, which stays true until the first phase ships.
- **Other writers.** Version restore, template apply, import into a page and public block writes are routed through a server-edit adapter on live pages, so no writer bypasses the document. Classic block writes to a live page are refused with a conflict and the old tab shows a reload message.
- **Mobile and desktop.** Mobile stays a read-only consumer of block rows and refetches on the existing page-changed frame. Desktop has no document editor. Neither changes.
- **Realtime protocol.** The gateway protocol is unchanged. Page-level access signals are added to the existing access-change mechanism so a revoked person is dropped from the collab server immediately, not after the 60 s pass.
- **Old path retirement.** None. The classic editor remains the flag-off mode.

## Evidence

### Canonical current architecture

- `docs/product/documents.md` (concurrency and presence rules)
- `docs/workstreams/use-cases/documents.md` (owner decision 3, the blocked live-editing use case)
- `docs/workstreams/use-cases/collaboration.md` (the blocked typing and cursor indicators use case)
- `docs/decisions/SYS-ADR-002-chat-rich-media-and-calls.md` (precedent: media plane outside the gateway, signalling inside it)

### Source / manifests

- `backend/src/Notrelix.API/Realtime/RealtimeGatewayEndpoint.cs` and `RealtimeAuthorization.cs`: the gateway authenticates the WebSocket upgrade with the access-token cookie and re-validates against the revocation list every interval.
- `backend/src/Notrelix.Application/Features/Documents/Blocks/Commands/BatchUpdateBlocks/BatchUpdateBlocks.cs`: the save path the projection reuses.
- `backend/src/Notrelix.Infrastructure/Documents/Blocks/PostgresPageBlockWriteLock.cs`: the page lock the collab appends and projections share.
- `backend/src/Notrelix.Application/Common/Auditing/IAuditService.cs`: the audit entry for new security events.
- `frontend/packages/product/docs/web/src/editor/block-mapping.ts`, `extensions.tsx` and `docs/state/src/editor/doc-block-saver.ts`: the shared mapping, the id plugin and the saver planner.
- `delivery/images.lock.toml`: the pinned `node:22-alpine` digest.

### Spike results (throwaway code, not committed; run 2026-12-06 on an Apple silicon laptop)

Method: Hocuspocus 4.9.0 server and provider, yjs 13.6.33, tiptap 3.31.4 with `@tiptap/extension-collaboration` 3.31.4 and `@tiptap/y-tiptap` 3.3.1, the repository's real `createDocExtensions`, `docToDrafts`, `draftsToDoc` and `planBlockWrites`, run under the repository's web test runner in jsdom or node. "Typical page" is a seeded generator: 60 percent paragraphs of 60 to 300 characters (15 percent with a bold run), headings, lists, todos, quotes, callouts, code, dividers.

| Question                                                               | Answer and evidence                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                         |
| ---------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Do the repository's tiptap packages support the Collaboration binding? | Yes, no tiptap upgrade needed. `@tiptap/extension-collaboration` and `-collaboration-caret` at 3.31.4 resolve with `@tiptap/y-tiptap` 3.3.1, a single `prosemirror-model` instance, and add 7 packages to the lockfile. The content-check option is already supported at 3.31.4 (an earlier assumption of 3.33.0 was wrong).                                                                                                                                                                                                                                                                                                                                                                                                                                                |
| Does the product's extension set bind to Yjs?                          | Yes. With the history extension off and Collaboration on, two real editors over the product extension set mirror seeded content and remote typing.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| Block rows round trip through Yjs without losing block ids?            | Yes. All 19 backend block types (including table with marks, colours and line breaks, and a block with unknown properties) go draft, ProseMirror JSON, `Y.XmlFragment`, binary update, fresh Y document, JSON, draft with deep equality and identical ids. A seeded 1 000-block page projects back to 0 block writes; a one-character edit projects to exactly 1 write.                                                                                                                                                                                                                                                                                                                                                                                                     |
| Can a Node process build the editor schema?                            | Yes. The real extension set builds a 26-node, 12-mark schema without a DOM (3.9 s import cost under the test transformer). The planner module also imports in node. A production bundle was not built (the bundler binary was not available in the spike install), so bundling the editor extensions, which import UI code, into the service is an open item.                                                                                                                                                                                                                                                                                                                                                                                                               |
| Size of a large page's Y document                                      | 1 000 blocks (160 k characters): 331 KiB. 5 000 blocks (802 k characters): 1.66 MiB. About 2.1 bytes per character. After 10 000 further typing edits on 1 000 blocks the state grew 19.7 percent (394 KiB); garbage collection on or off made no material difference at this edit pattern. Typical 5 000-block pages stay far under the 3 MiB expectation and the 8 MiB limit.                                                                                                                                                                                                                                                                                                                                                                                             |
| Cost of projecting a large page                                        | 5 000 blocks: Y to JSON 3.6 ms, JSON to drafts 14.7 ms, planner 28 ms, about 47 ms in total; 1 000 blocks about 8 ms. A full state encode is 6 ms (1 000) and 20 ms (5 000). The 2 s projection debounce is affordable.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| Server memory, latency and CPU                                         | Idle Hocuspocus process 55 to 82 MB RSS. 1 000-block page, 25 editors (3 typing at 6 keystrokes per second) plus 100 viewers: echo latency p50 4 ms, p95 41 ms, p99 101 ms (probe in its own process, loopback); RSS 52 to 68 MB. Stress, all 25 typing at 6 per second (150 updates per second) plus 100 viewers: p50 8 ms, p95 62 ms, p99 90 ms; RSS 55 to 89 MB; at most about 9 percent of one core over the 45 s window including connection ramp-up. 5 000-block page with 26 editors: p95 echo 3 ms but RSS 67 to 270 MB while 76 connections synchronised the 1.66 MiB document at once, which sizes the reconnect-storm risk. These ran on a laptop core, not the target ARM VM, and the clients were headless Yjs documents, not editors.                         |
| Persistence shape                                                      | 5 400 keystrokes (three typists for five minutes) are 5 400 raw updates of 28 bytes each, but 300 rows when merged once per second (about 331 bytes each). A snapshot of the edited 1 000-block page is 344 KiB and encodes in 8 ms. A paste of 200 one-kilobyte blocks is one single 220 KB update, close to the 256 KiB per-update cap; the provider does not split it, so the client must chunk large pastes.                                                                                                                                                                                                                                                                                                                                                            |
| Direct Postgres or a backend endpoint?                                 | Endpoint. Those payloads make an HTTP hop negligible, and direct access would need a second row-level-security session implementation (the tenancy context is established per request by the existing database role and session scripts) outside the page lock, audit and epoch rules.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                      |
| How does the collab server authenticate with the backend session?      | The gateway authenticates the upgrade with the access-token cookie, which is set for the whole site and re-validated against a revocation list. The collab server instead receives a signed single-use ticket minted after the normal permission pipeline: spike checks passed for a valid ticket, expired, tampered, replayed (single use), a ticket for page A used on page B, and no grant (mint refused). The provider reconnects on its own, so the ticket must be an async function returning a fresh ticket per connect; the spike showed a revoked person's reconnect being refused on the fresh mint.                                                                                                                                                              |
| Per-connection read-only                                               | Yes. A viewer's update is not applied to the server document and not broadcast; the connection stays open and its own local copy diverges, so the UI must also be read-only. Awareness identity forged by a client is replaced by ticket values (`beforeHandleAwareness` rewrites the state map).                                                                                                                                                                                                                                                                                                                                                                                                                                                                           |
| Forced close and downgrade on revocation                               | Possible with Hocuspocus 4.9. Setting the connection's `readOnly` flag takes effect on the next message; a downgraded editor's next update was dropped and the connection kept reading. Closing the connection removes it from the document and tells the client; closing the underlying socket with code 4403 reaches the client as that close code (the document-level close alone does not close the socket, which can carry several documents). After the close the provider reconnects, is refused, and the document is unloaded when the last connection leaves. A single-document `closeConnections` exists but closes everyone on the page.                                                                                                                         |
| Hostile input from an authenticated editor                             | A garbage update is logged by Hocuspocus and ignored, the document is unchanged, the connection stays open (the service must count and close). A 2 MiB frame over a 1 MiB socket limit closes the socket with 1009 and leaves the document intact.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| Duplicate block ids                                                    | Two editors splitting the same block at the same position produce unique block ids that converge on both sides, but the tail text appears twice (both splits copy it). With the id plugin as it is today, a duplicate id written into the shared document is renamed by each editor locally but the rename is not written back to the shared document (the binding ignores changes appended during a remote render), so the editors' views and the shared document disagree and the two editors choose different ids. Skipping remote-origin transactions in the id plugin keeps both editors identical to the shared document; a server-side rename written as a server transaction then converged both editors to one unique id. A server backstop is therefore required. |
| Invalid content written by a client                                    | The binding deletes content its schema cannot represent from the shared document itself (an unknown node and a table inside a paragraph were both removed on every replica), with the content-check option on or off and no content-error event. A client with a different schema can therefore delete content for everyone; exact schema version equality is required.                                                                                                                                                                                                                                                                                                                                                                                                     |
| Undo and offline                                                       | Per-user undo works: one editor's undo removed only their own text in a block both had typed in. Two editors editing the same block while disconnected, plus one splitting it, converged to the same text with both edits present.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| Cold open                                                              | In jsdom only (no layout, relative numbers): building the editor from a loaded Y document took 1.0 s (1 000 blocks) and 2.5 s (5 000), and was not slower than building it from content in the same harness. A real browser measurement is still open.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                      |
| Image                                                                  | The pinned `node:22-alpine` digest publishes `linux/arm64/v8`. Hocuspocus 4.x needs Node 22 or newer. The image lock marks that image as a build image, so a runtime entry must be added.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                   |
| Audit and metrics                                                      | New security events go through the existing audit service (workspace, actor, action, target, severity). The backend publishes .NET meters but no exporter or collector is configured in the repository, so the collab service exposes its own metrics endpoint on a private port and the collector choice is an operations decision.                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| In-process .NET host on ARM64                                          | Not investigated; the decision above does not depend on it.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                 |

### Tests / gates

- Failing-first security tests, the projection contract tests and the convergence suite named in New obligations.
- `scripts/docs/check-metadata.mjs`, `check-links.mjs` and `generate-document-index.mjs` for this record.

### Contracts / migrations / generated evidence

- Additive migration for the collab state table, the update log table and the page mode column (not in this change).
- New internal HTTP contract between the collab service and the API (not public, service-token only).

## Implementation notes

Recorded on 2026-12-30 while building the block row projection. They refine the decision; they do not change it.

- **The collab server sends the whole document, the API writes the difference.** `POST /internal/collab/pages/{id}/projection` takes the top-level nodes in order; the API compares them with the rows, so the service keeps no projection state and a retry or a restart is harmless. A node the schema cannot represent is sent with its id only and its stored block is kept.
- **Read before write.** Before projecting, a collab server applies what is in the log and not yet in its document, so two instances holding one page never drop each other's work. Live delivery between instances still needs sharding by page id.
- **A large removal is recorded, not refused.** When a page of more than 20 blocks loses more than half of them, an automatic history entry is written first and the change is applied. Refusing it would freeze the rows after a deliberate select-all delete.
- **Classic writes.** A live page refuses block writes with `documents.page.live-editing`. With the kill switch off, or an unhealthy shared document, the same write returns the page to classic mode; enabling live editing again seeds a new generation from the rows. Text typed in the last seconds before the switch may be missing from the rows.
- **Version restore replaces the generation.** The rows are restored as before, then the shared document is dropped and seeded again, and everyone on the page reloads. No server-edit adapter is needed.
- **A block is never left out silently.** An id another page holds is answered back and the collab server gives the block a new one, stored like any edit, then projects again. The projected mark moves only when the rows show the whole document.
- **A generation the rows never showed is kept.** When the shared document is replaced (back to live after classic, or a version restore) while the log holds more than was projected, its snapshot and updates stay in the update log under the old epoch. Refusing the reset instead would strand the page: it is classic by then, and projecting the old document would overwrite the classic edits. Recovery is by hand: apply those rows in order with Yjs. Only the newest kept generation of a page stays, so repeated resets cannot grow without end, and there is no retention job; purging the page removes it with the state row.
- **Acting user.** Text people typed is stored only in the name of one of its authors; when none of them may edit any more it is not stored and the document reloads. The server's own changes (new block ids), the projection and the snapshot, which carry only accepted text, go as the first person the API still accepts, and reads as anyone connected.
- **Contributors on versions are not built.** A projection is attributed to the person it runs as.

## Supersedes

`None`

## Superseded By

`None`

## Notes

- Documents owner decision 3 is refined by this ADR and remains authoritative for classic pages.
- Open items carried into the first implementation phase: bundling the editor extensions for the Node service, a real-browser cold-open measurement, the target-VM load test, the chunking of large pastes on the client, the socket-level message limit for large offline merges (a reconnecting client can send a large diff in one message), and the audit event names.
