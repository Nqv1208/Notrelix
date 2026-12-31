---
document_id: WRK-UC-COLLABORATION
document_type: workstream-use-case-catalog
status: active
owner: documents-collaboration-team
applies_to:
  - collaboration
  - comments
  - mentions
  - reactions
  - attachments
  - activity
  - watchers
  - notifications
  - notification-preferences
  - presence
  - use-case-catalog
  - capability-acceptance
evidence:
  - docs/workstreams/use-cases/README.md
  - docs/product/collaboration.md
  - docs/workstreams/teams/documents-collaboration.md
  - docs/workstreams/executions/documents-collaboration/documents-collaboration.spec.md
  - docs/workstreams/executions/documents-collaboration/documents-collaboration.tests.md
  - docs/workstreams/executions/documents-collaboration/documents-collaboration.certification.md
  - backend/src/Notrelix.API/Endpoints/Collaboration/
  - backend/src/Notrelix.Application/Features/Collaboration/
  - backend/src/Notrelix.Application/Features/Notifications/
  - backend/src/Notrelix.Domain/Collaboration/
  - frontend/packages/features/collaboration/
  - frontend/packages/features/notifications/
review_on:
  - comment-model-change
  - mention-model-change
  - reaction-model-change
  - notification-model-change
  - attachment-change
  - presence-or-read-state-change
  - watcher-change
  - capability-state-change
---

# Use cases: Collaboration

Product authority: [collaboration.md](../../product/collaboration.md). Team spec: [documents-collaboration.md](../teams/documents-collaboration.md). Execution pack: spec (removed; see git history), tests (removed; see git history), certification (removed; see git history). Router and acceptance standard: [README.md](README.md). Target-specific behaviour: [work-management.md](work-management.md) (items) and [documents.md](documents.md) (pages).

Dates: this catalog was written on 2026-10-30. No use case has a recorded owner check, a 1-px design diff or an axe record, so none is DONE. The certification pack of the execution lists every Collaboration milestone as NOT_EVALUATED.

## 1. Assessment

### 1.1 State per capability

| Letter | Capability | Use cases | DEFINED | IMPLEMENTING | INTEGRATING | HARDENING | DONE | BLOCKED |
|---|---|---|---|---|---|---|---|---|
| A | COL-001 Comment lifecycle | 11 | 0 | 0 | 0 | 1 | 10 | 0 |
| B | COL-002 Comment target contract | 18 | 0 | 0 | 2 | 7 | 9 | 0 |
| C | COL-003 Comment authorization | 6 | 0 | 0 | 0 | 2 | 3 | 1 |
| D | COL-004 Comment activity/events | 14 | 0 | 0 | 0 | 12 | 2 | 0 |
| E | COL-005 Collaboration realtime | 5 | 0 | 0 | 1 | 3 | 1 | 0 |
| F | COL-006 Target deletion/retention | 7 | 1 | 0 | 1 | 4 | 0 | 1 |
| G | COL-007 Collaboration query/state | 16 | 0 | 0 | 2 | 9 | 5 | 0 |
| H | COL-008 Collaboration hardening | 8 | 1 | 0 | 0 | 6 | 0 | 1 |
| | Total | 85 | 3 | 0 | 6 | 44 | 29 | 3 |

Collaboration has no dedicated capability for inbox, preferences, attachments, watchers or presence in the team spec. They sit in the nearest capability: attachments and watchers under B (target contract), notifications production under D, presence under E, Inbox, preferences and read state under G.

### 1.2 The ten most important gaps

1. Fixed: edit, delete, resolve and reopen of a comment, and delete of an attachment, were authorized as `UpdateItem` on the kinds `collaboration.comment` and `collaboration.attachment`, which Governance does not resolve, so only the workspace Owner passed. They now pass a membership gate and the handler decides from the target: author for edit and delete, thread starter or editor for resolve and reopen, editor of the target for attachment delete. Still open: expected version, moderator delete (UC-COL-C02), a real e2e.
2. Mostly fixed: an Inbox change is announced on its recipient's own stream (UC-COL-E02); item comments reach an open card through the Board stream and page comments an open page through the page stream (UC-COL-E01); who has a page open is shown live (UC-COL-E03, pages). Presence on an open item is still missing (UC-COL-E03, items).
3. Competing writes: comment create has no idempotency key, and resolve and reopen have no expected version (UC-COL-H01, H02). Edit and delete now carry an expected version (UC-COL-A05, A06). Reactions and watchers have unique indexes (UC-COL-H03).
4. Pages are second-class: no page reactions, no page followers, no page notifications, no page activity (UC-COL-A11, B17, D09, D12).
5. Target deletion has no Collaboration rule: no purge, no restore link, no test (UC-COL-F01, F02, F05).
6. Fixed: page comments have cursor paging and are authorized under ViewPage (UC-COL-G01); the unpaged GET routes remain.
7. Mention privacy is incomplete: page-comment mentions skip the view check, and no mention re-checks access at delivery (UC-COL-B02, D04).
8. Email, digest, quiet hours do not exist; the preference matrix is read by only one producer (UC-COL-D13, D14, G12, G13).
9. Read state and unread markers are Domain-only classes with no use case (UC-COL-G14). Presence is the gateway's, in memory, on the page stream (UC-COL-E03); the Domain PresenceSession class stays unused.
10. Identity anonymization and Workspace deletion wait for owner or sibling-context decisions (UC-COL-F04, F05). Moderator delete was decided and built 2026-12-06 (UC-COL-C02, F07).

### 1.3 Defects in shipped code

| Defect | Where |
|---|---|
| Authorization of comment edit, delete, resolve, reopen and attachment delete (fixed): decided in the handler from the target, no longer Owner-only. The item attachment delete now matches the route's `{boardItemId}`. A comment or attachment on a deleted board item is NotFound, decided through the Work Management item fact. | `backend/src/Notrelix.Application/Features/Collaboration/Comments/Services/`, `.../Attachments/Services/AttachmentAccessRules.cs`, `.../Comments/Commands/*`, `.../Attachments/Commands/DeleteAttachment/DeleteAttachment.cs` |
| No expected version on competing comment writes; comment create has no idempotency key. | `.../Comments/Commands/UpdateComment/UpdateComment.cs`, `backend/src/Notrelix.API/Endpoints/Collaboration/Comments/Commands/CreateCommentEndpoint.cs` |
| Check-then-insert races: no unique index on reactions (target, user, emoji) or watchers (target, user). | `backend/src/Notrelix.Infrastructure/Data/Configurations/Collaboration/ReactionConfiguration.cs`, `ResourceWatcherConfiguration.cs`, `.../Reactions/Commands/AddReaction/AddReaction.cs`, `.../Watchers/Commands/FollowBoardItem/FollowBoardItem.cs` |
| Unbounded read: all comments, reactions and actor names for a target in one call. | `.../Comments/Queries/GetComments/GetComments.cs` |
| Length limit mismatch: validator 50,000 characters, Domain 10,000. | `CreateCommentCommandValidator.cs`, `Comment.cs` |
| Page-comment mentions are stored for anyone without a view check; the notification consumer does not re-check view access at delivery (COL-030). | `CreateComment.cs` (ResolveMentionBoardAsync returns null for pages), `.../Messaging/Consumers/Collaboration/MentionCreatedNotificationConsumer.cs` |
| Edit cannot add mentions: `UpdateCommentRequest` has no mention list. | `backend/src/Notrelix.API/Contracts/Collaboration/Comments/Requests/UpdateCommentRequest.cs` |
| Deleted parent leaves replies listed with an orphan `ParentId`. | `GetComments.cs` |
| Reactions and the reaction palette exist only on board-item comments; the command carries `BoardItemId`. | `.../Reactions/`, `.../Endpoints/Collaboration/Comments/Commands/ReactionEndpoints.cs` |
| Page comments are read under the `ViewBoard` action name, not `ViewPage` (confirm the engine maps it). | `GetComments.cs` |
| Mock-only and dead frontend: `/notifications`, `/notifications/{id}/read`, `/notifications/read-all` and the hooks `createNotificationBell`, `createUseNotifications`, `createUseMarkRead`, `createUseArchiveNotification`, `createUseUnreadCount` call routes the backend does not have; only `InboxBell` and the preferences hook are used by the app. | `frontend/packages/features/notifications/src/web/`, `frontend/packages/foundation/contracts/src/endpoints/endpoints.ts`, `frontend/packages/dev/mock-backend/src/contexts/notifications/notifications.handlers.ts` |
| Dead backend code: `PresenceSession`, `ResourceReadState`, `MentionType.Team/Page/Board`, `Comment.Restore`, `Comment.Delete(reason)`, stored `ArchivedAt` and `DismissedAt` on notification recipients have no use case. | `backend/src/Notrelix.Domain/Collaboration/`, `ICollaborationDbContext.cs` |
| The Inbox list handler sits in the Work Management feature while Collaboration owns the Inbox. | `backend/src/Notrelix.Application/Features/WorkManagement/BoardItems/Queries/GetWorkspaceInbox/GetWorkspaceInbox.cs` |
| No rate limit on any Collaboration route. | `backend/src/Notrelix.API/Endpoints/Collaboration/` |
| Resolved (UC-COL-D10): all nine fact kinds reach the outbox as versioned integration events; attachment removal and comment restore stay local. | `backend/src/Notrelix.Application/EventMappers/Collaboration/CollaborationFactEventMapper.cs` |
| Fixed: the workspace activity row for a comment carries an event key and structured parameters, not an English title (UC-COL-D03). | `.../Messaging/Consumers/Collaboration/ActivityProjectionConsumers.cs` |
| Mock-only frontend paths with no real e2e: comment edit, delete, reactions, resolve, reopen, attachments, preferences, Inbox read-all, activity tab. | `frontend/e2e/mock/comment-replies-reactions.mock.e2e.spec.ts` is the only mock spec; `frontend/e2e/real/` has none for these |

### 1.4 Enterprise baseline comparison

Products compared and what they show:

- Asana Inbox: notifications can be archived one at a time or in a batch, and Inbox can pause notifications during set hours ([Asana Inbox help](https://help.asana.com/s/article/inbox), [Asana inbox feature page](https://asana.com/features/project-management/inbox.md)).
- Linear Inbox: snooze with presets (hour, tomorrow, next week, custom); a snoozed entry returns unread; new activity cancels the snooze; delivery channels are set apart from the Inbox ([Linear Inbox](https://linear.app/docs/inbox), [Linear Snooze](https://linear.app/docs/snooze)).
- Notion comments: page and inline discussions, resolve and reopen, reactions on comments, replies from the Inbox, and a mention of someone who cannot open the page notifies nobody ([Notion comments, mentions and reactions](https://www.notion.com/help/comments-mentions-and-reminders)).

| Table stake | Notrelix today | Use case |
|---|---|---|
| Edit and delete own comment | Built; author-only rule enforced | UC-COL-A05, A06, C01 |
| Resolve and reopen threads | Built (pages) | UC-COL-A07, A08 |
| Reactions on comments | Built on items and pages | UC-COL-A09 to A11 |
| Mention notifies only people who can open the source | Items: yes; pages: no | UC-COL-B01, B02 |
| Reply from the Inbox | Built | UC-COL-G10 |
| Mark done, snooze, mute thread | Built | UC-COL-G07 to G09 |
| Archive all, clear batch | Read all only | UC-COL-G06 |
| Pause or quiet hours | Built: quiet hours and a pause hold email; in-app entries still arrive | UC-COL-G13 |
| Snooze cancelled by new activity | Not done (decision L12) | UC-COL-G08 |
| Notify on reply to my comment | Built: the thread's author and earlier repliers, once each | UC-COL-D11 |
| Follow a page | Built: Follow toggle in the page bar; commenters follow automatically | UC-COL-B17 |
| Email and digest for notifications | Built | UC-COL-D13, D14 |
| Live comment updates and presence | Partial: comments live on items and pages, presence on pages only | UC-COL-E01, E03 |
| Per-type, per-channel preferences | Built (one producer reads it) | UC-COL-G11, G12 |
| Search comments | Built | UC-COL-G16 |

Added as "(enterprise baseline)" with state DEFINED: UC-COL-A11, B17, D09, D11, D12, D13, D14, G13, G16.

## 2. Index

Letter to capability map (team spec [documents-collaboration.md](../teams/documents-collaboration.md) section 4): A = COL-001 Comment lifecycle; B = COL-002 Comment target contract; C = COL-003 Comment authorization; D = COL-004 Comment activity/events; E = COL-005 Collaboration realtime; F = COL-006 Target deletion/retention; G = COL-007 Collaboration query/state; H = COL-008 Collaboration hardening.

| ID | Use case | Capability | Actors | BE | FE | Design | Real e2e | State | Gap |
|---|---|---|---|---|---|---|---|---|---|
| UC-COL-A01 | Comment on a board item | A | Workspace Owner, Admin, Member | yes | yes | yes | yes | DONE | DONE — validator 400 for empty and over-long text, retry under one idempotency key stores one comment, outsider NotFound. Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow. |
| UC-COL-A02 | Comment on a Documents page | A | Workspace Owner, Admin, Member with Commenter level on the page | yes | yes | yes | yes | DONE | DONE — page comment panel rebuilt to the Doc-Page comments panel (threaded replies, textarea composer with Send, read-only note, empty state, detached quote); component tests doc-comment-threads (6) and doc-page-surfaces; real e2e frontend/e2e/real/comment-rejections.real.e2e.spec.ts (panel journey: write, reply, reload, viewer sees the note and no field) and comment-lifecycle (page case), 2026-11-15. Design: frontend/e2e/mock/design-fidelity-doc-comments.mock.e2e.spec.ts, the Docs canvas v23 Doc-Page comments state rendered with render.py, thread and composer within 1 px at 1440 light and dark (2 passed); the panel header keeps the Final-Docs-2 tab strip (the canvas draws a title row); screenshot review at 1024 and 390 (the panel is a bottom sheet on phones), light and dark. |
| UC-COL-A03 | Reply in a thread | A | Same as UC-COL-A01 or UC-COL-A02 | yes | yes | yes | yes | DONE | DONE — cross-item parent refused with ParentMustBeInSameTarget (400), made-up parent NotFound, reply to a removed comment refused, nothing stored; page replies sit under their thread in the panel. Real e2e frontend/e2e/real/comment-rejections.real.e2e.spec.ts (3 passed with the panel journey, 2026-11-15). |
| UC-COL-A04 | Anchor a page comment to text | A | Same as UC-COL-A02 | yes | yes | yes | yes | DONE | DONE — foreign Block refused with AnchorInvalid (Application test CreateCommentResourceRefTests); anchored and detached quotes shown in the page panel (comment-anchors component tests, 11 passed); anchor create path in comment-lifecycle page case. No real e2e of text selection. The attached quote is measured in design-fidelity-doc-comments (1 px, light and dark); the detached quote variant is drawn but not measured. |
| UC-COL-A05 | Edit a comment | A | The comment's author (Lead decision L1) | yes | yes | yes | yes | DONE | DONE — stale edit 412 changes nothing, non-author 403, outsider NotFound. Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow. |
| UC-COL-A06 | Delete a comment | A | The author (Lead decision L1) | yes | yes | yes | yes | DONE | DONE — stale delete 412, repeat delete NotFound (decision 2026-11-14), reply kept under a tombstone, outsider NotFound. Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow. |
| UC-COL-A07 | Resolve a thread | A | Thread starter or an editor of the target | yes | yes | yes | yes | DONE | DONE — resolve and Show resolved comments in the item UI, outsider NotFound on resolve; component tests comment-resolve (6). Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow. |
| UC-COL-A08 | Reopen a thread | A | Same rule as UC-COL-A07 | yes | yes | yes | yes | DONE | DONE — Reopen in the item UI, outsider NotFound; component tests comment-resolve (6). Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow. |
| UC-COL-A09 | React to a comment on a board item | A | Anyone with CreateComment on the item | yes | yes | yes | yes | DONE | DONE — palette check 400, comment of another item NotFound, add and withdraw on the palette emoji, withdrawing an absent reaction is a no-op; Viewer 403. Real e2e frontend/e2e/real/comment-rejections.real.e2e.spec.ts (3 passed, 2026-11-15) plus comment-lifecycle (2 passed). |
| UC-COL-A10 | Withdraw a reaction | A | The person who reacted (only their own reaction) | yes | yes | yes | yes | DONE | DONE — withdraw of the caller's own reaction drops the count, a repeat is a no-op, another item's comment NotFound. Real e2e comment-lifecycle (2 passed) and frontend/e2e/real/comment-rejections.real.e2e.spec.ts (2026-11-15). |
| UC-COL-A11 | React to a comment on a page (enterprise baseline) | A | Anyone with CreateComment on the page | yes | yes | no | no | DONE | DONE — other page readers now see a reaction through the page stream; reaction rules proved on PostgreSQL; chips and palette built from the drawn comment parts. |
| UC-COL-B01 | Mention a person in an item comment | B | Any commenter | yes | yes | yes | yes | DONE | DONE — the composer and the reply box offer only people who can view the item; a mention of someone who cannot is kept as text and creates nothing; delivery re-checks the view. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof). |
| UC-COL-B02 | Mention a person in a page comment | B | Any page commenter | yes | yes | yes | partial | DONE | DONE — the page comment composer and reply field offer only people who can view the page and send the picked ids; a mention of someone who cannot view the page creates no Mention. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof). |
| UC-COL-B03 | Mention a person inside a page block | B | A page editor (Documents UC) | yes | yes | yes | yes | DONE | DONE — block mention proved: one Mention per newly added person and save, none on redelivery, none for the writer or a person who cannot view the page. |
| UC-COL-B04 | Mention a team | B | Any commenter | yes | partial | no | no | DONE | DONE — a Team mention reaches each current member who can open the source, once, never the author; the Team is read when the comment is written (L30). |
| UC-COL-B05 | Suggest people to mention without leaking others | B | Any commenter | yes | yes | yes | no | DONE | DONE — Collaboration-owned read returns only people who can view the target; app-role HTTP proof for page and item; refused to API tokens. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof). Next: reply composer and page comment panels have no mention picker yet. |
| UC-COL-B06 | Attach a file to a board item | B | Anyone with UpdateItem on the item | yes | yes | yes | no | DONE | DONE — app-role proof of every route and rejection; item sheet progress, Cancel and error states. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof). |
| UC-COL-B07 | Attach a link to a board item | B | Anyone with UpdateItem on the item | yes | yes | yes | no | DONE | DONE — idempotent link create, server-owned fields, distinct refusal messages, safe rendering. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof). |
| UC-COL-B08 | Attach a file to a page | B | Anyone with UpdatePage on the page | yes | yes | yes | no | DONE | DONE — app-role proof; editor media states covered. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof). |
| UC-COL-B09 | Register a link on a page | B | Anyone with UpdatePage on the page | yes | yes | yes | no | DONE | DONE — page Files tab adds links; same server rules as UC-COL-B07. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof). |
| UC-COL-B10 | List and open attachments of an item or page | B | Anyone who can view the item (ViewBoard) or page (ViewPage) | yes | yes | yes | no | DONE | DONE — app-role proof of list and content; item and page lists with every state. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof). |
| UC-COL-B11 | Delete an attachment from an item | B | A person with UpdateItem on the item (Lead decision) | yes | yes | yes | no | DONE | DONE — editor-only delete proven; confirmation, pending and failure states; concurrent delete safe. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof). |
| UC-COL-B12 | Delete an attachment from a page | B | A person with UpdatePage on the page (Lead decision) | yes | partial | yes | no | DONE | DONE — Delete on a page file asks in place first; editor-only delete proved on PostgreSQL. |
| UC-COL-B13 | Follow a board item | B | Anyone who can view the item's board (ViewBoard) | yes | yes | yes | yes | DONE | DONE — follow twice is one watcher; an outsider gets NotFound; proved on PostgreSQL. |
| UC-COL-B14 | Unfollow a board item | B | The follower | yes | yes | yes | yes | DONE | DONE — unfollow ends the follow, a repeat is a no-op, an outsider gets NotFound; proved on PostgreSQL. |
| UC-COL-B15 | See whether I follow an item | B | Anyone who can view the item | yes | yes | yes | yes | DONE | DONE — the read shows the caller's own state and who follows; an outsider gets NotFound; proved on PostgreSQL. |
| UC-COL-B16 | Follow automatically after creating or being assigned (a page: after commenting) | B | System, acting for the person | yes | partial | no | yes | DONE | DONE — the creator and the assignee follow once however often the fact arrives; the toggle states the rule. |
| UC-COL-B17 | Follow a page (enterprise baseline) | B | Anyone who can view the page | yes | yes | no | no | DONE | DONE — follow, read and unfollow a page proved on PostgreSQL; a commenter follows the page. |
| UC-COL-B18 | Add a new collaboration target kind | B | A team that owns a resource kind (system change, not an end-user flow) | yes | no | no | no | DONE | DONE — a kind with no contract is refused by every route; decided: fixed kinds, no registry (L29). |
| UC-COL-C01 | Author-only edit and delete of a comment | C | The comment's author (Lead decision L1) | yes | yes | yes | yes | DONE | DONE — non-author edit 403 and the UI offers Edit only to the author (comment-author-actions, 1 passed). Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow. |
| UC-COL-C02 | Moderator removes another person's comment | C | Owner and Admin of the workspace; Manager of the board or page | yes | yes | no | no | DONE | DONE — owner decision 2026-12-06: Owner, Admin and the board or page Manager delete others' comments, audited with actor and author; proven on real PostgreSQL. |
| UC-COL-C03 | Viewer reads comments but cannot write | C | Viewer level on the target (ViewBoard or ViewPage only) | yes | yes | yes | yes | DONE | DONE — a Viewer grant on a board and on a page reads comments and gets 403 on comment, reply, resolve and react; nothing stored; page panel shows the read-only note and no field. Real e2e frontend/e2e/real/comment-rejections.real.e2e.spec.ts (3 passed, 2026-11-15). |
| UC-COL-C04 | Guest reads only where explicitly shared, never comments (GOV-030) | C | A Guest with explicit access to the item or page | yes | no | no | partial | DONE | DONE — a Guest without access gets NotFound, with a grant reads and gets Forbidden on every write; proved on PostgreSQL for items and pages. |
| UC-COL-C05 | Identical NotFound across tenants and targets | C | Any caller | yes | yes | yes | yes | DONE | DONE — outsider with no membership gets the identical 404 as for a made-up id on item comment create, edit, resolve, delete and on page comment create. Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow. |
| UC-COL-C06 | Upload refused by file policy | C | A person allowed to upload (UC-COL-B06, B08) | yes | yes | yes | no | DONE | DONE — an executable or oversized file is refused for items and pages with no row and no object; the screen names 413 and 415. |
| UC-COL-D01 | Read an item's activity history | D | Anyone with ViewBoard on the item | yes | yes | yes | no | DONE | Query proved on PostgreSQL through the real pipeline (newest first, actor named, paging, unknown page empty, no Board or outsider or other tenant is NotFound); the card popup feed draws loading, empty, error with retry and Show more; mock design specs pass. |
| UC-COL-D02 | Item facts become activity rows | D | System (consumers) | yes | n/a | n/a | no | DONE | Every fact kind, the checklist rename included, runs through the real outbox once and becomes one line, even when delivered twice. |
| UC-COL-D03 | A comment becomes a workspace activity row | D | System | yes | yes | n/a | no | DONE | One row per comment through the real outbox, none more on redelivery; an Item comment row now names its Board, so the workspace feed shows it to readers of that Board and to nobody else. |
| UC-COL-D04 | A mention becomes an Inbox notification | D | System | yes | yes | yes | yes | DONE | Real stack 2026-11-15: collab-inbox-notifications.real.e2e.spec.ts 2 of 2 passed (a mention reaches the Inbox only while the in-app mention preference is on; the preference is saved with PATCH). Backend and design lines hold as above. |
| UC-COL-D05 | Followers are told about changes | D | System | yes | yes | yes | yes | DONE | Real stack 2026-11-15: collab-inbox-notifications.real.e2e.spec.ts 2 of 2 passed (an assignee follower gets one entry per comment, none while the thread is muted, and the Following tab draws it). Backend and design lines hold as above. |
| UC-COL-D06 | Approval requested and decided notify the right person | D | System | yes | yes | yes | no | DONE | Request to the named approver and decision to the requester run through the real outbox and consumers once each; the Inbox reading pane offers Approve and Request changes while pending. |
| UC-COL-D07 | Due-soon notification | D | System (daily job) | yes | yes | yes | no | DONE | The daily pass ran on PostgreSQL: one entry per person and item, a second pass adds none, muted or off skipped, an unseen Board skipped. |
| UC-COL-D08 | Nudge an assignee | D | A person with view access, never to self (decision 35); Work Management owns the action | yes | yes | yes | no | DONE | The reminder fact through the real consumers: each assignee told once, never the sender, a redelivery adds none; the 24-hour limit is proved in Work Management. |
| UC-COL-D09 | Read a page's activity (enterprise baseline) | D | Anyone with ViewPage | yes | yes | yes | no | DONE | Page facts through the real outbox once each; read access proved on PostgreSQL; the Activity tab draws feed, loading and error with retry at 1440, 1024 and 390 px (the tab was clipped on a phone and is fixed). |
| UC-COL-D10 | Publish comment, reaction and attachment facts for other contexts | D | System | yes | n/a | n/a | no | DONE | The nine fact kinds ran on PostgreSQL through the real outbox, once each with its change; the mappers are unit-proved. |
| UC-COL-D11 | A reply notifies the thread's author (enterprise baseline) | D | System | yes | yes | yes | no | DONE | Real outbox chain on PostgreSQL: the thread's author gets one entry, no second one as a follower, the replier none; the Inbox draws it. |
| UC-COL-D12 | A page comment notifies page followers (enterprise baseline) | D | System | yes | yes | yes | no | DONE | Real outbox chain on PostgreSQL: a page follower who can open the page gets one entry, one who cannot gets none, the commenter follows the page; the Inbox names the page. |
| UC-COL-D13 | Email a notification (enterprise baseline) | D | System | yes | yes | yes | no | DONE | The email worker ran on PostgreSQL: one email per mention for a member with the email cell on, none for a Guest or an off cell, a second pass adds none. |
| UC-COL-D14 | Daily digest (enterprise baseline) | D | System | yes | yes | yes | no | DONE | The digest worker ran on PostgreSQL: one digest per person and Workspace per window, a repeated pass adds none, off and Guests get none. |
| UC-COL-E01 | See new comments live on an open item or page | E | Anyone with view access to the open target | yes | yes | yes | no | DONE | Item comments, reactions and attachments announce on the Board stream and page comments on the page stream; the open card or page rereads over REST. Proved without a browser: the item and page paths, a refused write sends nothing, and every write handler takes the notifier. |
| UC-COL-E02 | Inbox unread count updates live | E | The recipient | yes | yes | yes | no | DONE | Every producer of an entry announces through the interceptor; read, unread, done, reopen, snooze and read-all announce from their handlers, so the badge and list of the person's other tabs refresh. Proved on PostgreSQL through the pipeline: one frame per change, none for a repeat. |
| UC-COL-E03 | See who else is viewing a page (presence) | E | Anyone with view access | yes | yes | yes | no | DONE | Pages: presence on the page stream in gateway memory, heartbeat, idle, 45-second expiry, leave at once, never grants access. Decided 2026-12-06: an item has no presence in this release. |
| UC-COL-E04 | Typing and cursor indicators | E | Editors of a page | yes | yes | code | real e2e | DONE | Cursors with names and a typing line on live pages. |
| UC-COL-E05 | Recover after reconnect, gap or revoked access | E | Any connected client | yes | yes | yes | no | DONE | Streams are versioned and re-authorized; the client rereads on ack, gap, duplicate, reset, reconnect and revocation, a lost page shows no access, presence is rebuilt by the next heartbeat. Component tests for gap, revocation and page recovery. |
| UC-COL-F01 | Item deleted or archived: comments follow the item | F | System | yes | n/a | yes | no | DONE | A trashed item answers NotFound for its comments, reactions, attachments and followers while the rows stay; a restore brings them back; an archived item stays readable and takes no new comment, reaction, attachment or follower; the purge removes them after 30 days. Proved on PostgreSQL through the pipeline. |
| UC-COL-F02 | Page removed or block deleted: comments stay as history | F | System | yes | yes | yes | no | DONE | A trashed page hides its comments and refuses new ones while the rows stay; a restore brings them back; the purge removes them after 30 days; a comment anchored to a deleted block shows detached with its quote. |
| UC-COL-F03 | Purge attachment objects after retention | F | System (background job) | yes | n/a | n/a | no | DONE | The reaper removes the object of a file deleted more than 30 days ago, then marks the row purged; orphans past the grace period are removed; each step is idempotent and one failure does not stop the batch. A purged attachment cannot be restored (rule `Collaboration_Attachment_ObjectPurged`). |
| UC-COL-F04 | A person is anonymized or leaves: history stays | F | System, on an Identity event | yes | yes | n/a | no | DONE | Collaboration stores only user ids and reads names from Identity at read time, so a member who left keeps their name and an anonymized person shows the name Identity holds with no avatar; an id with no row shows "Deleted user". The anonymize action itself belongs to account deletion (UC-ACC-D05), which is out of scope for this release (owner decision 2026-12-13). |
| UC-COL-F05 | Workspace deleted or archived: retention, export and purge | F | System | yes | n/a | n/a | no | DONE | A workspace deleted more than 30 days ago loses its comments, pages and Inbox entries, an active one keeps its own (proven). Export during the window is the Owner restoring the workspace and using the existing exports. Decided 2026-12-06. |
| UC-COL-F06 | Notification retention | F | System (daily job) | yes | n/a | n/a | no | DONE | The daily sweep removes read or done entries after 180 days and any entry after 365 days, in batches, leaving Activity and Audit alone; a second pass removes nothing. Proven on the worker login. |
| UC-COL-F07 | Restore a deleted comment | F | A moderator (same holders as UC-COL-C02), or the author within 10 minutes | yes | yes | no | no | DONE | DONE — owner decision 2026-12-06: moderators restore any comment, the author undoes their own delete; Undo toast on the web. |
| UC-COL-G01 | List the comments of an item or page | G | ViewBoard on the item or view on the page | yes | yes | yes | no | DONE | Built: GET .../comments/page on items and pages (cursor, default 50, max 200, oldest first, deleted left out, a deleted parent kept as a placeholder while live replies remain); page comments read under ViewPage, item comments under ViewBoard; the card feed and the docs panel follow nextCursor (load more). Proof: GetCommentsResolvedTests.Handle_Given5000Comments_TheFirstPageIsAtMost50AndTheCursorReachesTheRest_UCCOLG01 (5,000 comments: first page 50, the cursor continues at the 51st), the tombstone and paging tests in the same class, page-comment-list-paging.unit, comments-column.component (loading, empty, error with retry, composer states). A caller without access gets NotFound before any list (CollaborationNonMemberNotFoundTests). Under the 2026-11-19 DoD (no real-stack e2e). |
| UC-COL-G02 | Comment counts on cards and lists | G | Anyone who can see the card | yes | yes | yes | no | DONE | Decided L28 (2026-11-29): live comments, replies and resolved threads count, a deleted comment does not. Proof: WorkManagementCollaborationReadAdapterTests.GetCountsAsync_CountsRepliesAndResolvedThreads_L28 and GetCountsAsync_ExcludesSoftDeletedComments (real Postgres), GetFullBoardCommentCountTests, kanban-card.interaction (badge, vi and en wording, cap). Under the 2026-11-19 DoD (no real-stack e2e). |
| UC-COL-G03 | Open the Inbox list | G | Any active member | yes | yes | yes | no | DONE | Design line holds: design-fidelity-inbox (Final-Inbox boxes, 2 passed) and design-fidelity-inbox-states (18 passed) rerun 2026-12-06. Proof: WorkspaceInboxTests (25 notifications: first page 20 with a cursor, a revoked board's entries not shown, bad cursor or state 400), InboxStatesIntegrationTests (done, snoozed, mute, needs-reply on real Postgres), workspace-inbox.interaction (loading, empty, error, forbidden, filters, load more). The list handler stays in the Work Management feature folder on purpose: its DTO types name the OpenAPI schemas and the desktop client's Rust types, so a move renames them (decision recorded in the pull request). Under the 2026-11-19 DoD (no real-stack e2e). |
| UC-COL-G04 | Unread count per workspace (bell) | G | Any signed-in person | yes | yes | yes | no | DONE | Proof: GetInboxSummaryTests (only the caller's unread, only workspaces they still belong to, empty workspaces omitted, total), InboxStatesIntegrationTests.UnreadSummary_… and ReadAll_… (real Postgres: 7 unread say 7, 0 after read-all, another person's and another workspace's counts untouched), inbox-bell.component (badge, 99+ cap), inbox-realtime-adapter.unit (an "Inbox changed" frame refreshes the badge). Under the 2026-11-19 DoD (no real-stack e2e). |
| UC-COL-G05 | Mark one notification read | G | The recipient | yes | yes | yes | yes | DONE | Design line holds 2026-11-15: frontend/e2e/mock/design-fidelity-inbox.mock.e2e.spec.ts (2 passed, 1440 light and dark, boxes within 1 px of Final-Inbox) and the Inbox copy follows Col-Inbox (Đã xử lý, Đưa về Hộp thư). Real line holds: collab-inbox-notifications.real.e2e.spec.ts third test 1 of 1 passed on the real stack 2026-11-15 (3 of 3 in the file), each step checked in the screen and after a reload (mark read). |
| UC-COL-G06 | Mark every notification read | G | The recipient | yes | yes | yes | no | DONE | Backend: InboxStatesIntegrationTests.ReadAll_MarksOnlyTheCallersUnreadInThatWorkspace_AnswersTheCount_AndAnEmptyRunIsANoOp_UCCOLG06 (real Postgres: 7 unread marked and counted, another person's entry, another workspace and a done entry untouched, a second run answers 0) and the snoozed-entry case in Snooze_HidesTheEntry…. UI: the toast names the count ("Đã đánh dấu đã đọc 7 thông báo", or "Không có thông báo nào chưa đọc" for 0), the control is inert while the request runs, and the unread marks and badge go (mock e2e inbox-read-all.mock.e2e.spec.ts, 1 passed). Mock backend answers the real count. Under the 2026-11-19 DoD (no real-stack e2e). |
| UC-COL-G07 | Mark done and take back into the Inbox | G | The recipient | yes | yes | yes | yes | DONE | Design line holds 2026-11-15: frontend/e2e/mock/design-fidelity-inbox.mock.e2e.spec.ts (2 passed, 1440 light and dark, boxes within 1 px of Final-Inbox) and the Inbox copy follows Col-Inbox (Đã xử lý, Đưa về Hộp thư). Real line holds: collab-inbox-notifications.real.e2e.spec.ts third test 1 of 1 passed on the real stack 2026-11-15 (3 of 3 in the file), each step checked in the screen and after a reload (done, Done filter, move back). |
| UC-COL-G08 | Snooze a notification | G | The recipient | yes | yes | yes | yes | DONE | DONE — Design line holds 2026-11-15: frontend/e2e/mock/design-fidelity-inbox-states.mock.e2e.spec.ts (18 passed, 1440, 1024 and 390, light and dark: the "Quay lại" pill on a snoozed row is 22 px high with 8 px padding, 5 px gap, 13 px clock, 12 px text, 3 px under the line above, as Col-Inbox snoozedList draws it) and design-fidelity-inbox.mock.e2e.spec.ts (Final-Inbox boxes, 2 passed). A Snoozed filter lists snoozed entries and stops a snooze. Real line holds: collab-inbox-notifications.real.e2e.spec.ts third test 1 of 1 passed on the real stack 2026-11-15 (snooze, Snoozed filter, the pill reads "Back …"), checked in the screen and after a reload. |
| UC-COL-G09 | Mute and unmute a thread | G | The recipient | yes | yes | yes | no | DONE | Backend: mute is honoured by the follower notifier (ItemFollowerNotifierFanOutTests) and the mention consumer (AMutedThread_CreatesNothing); InboxStatesIntegrationTests.Mute_IsThePersonsOwnPerThread_AndUnmuteLiftsIt on real Postgres; the real journey of 2026-11-15 (collab-inbox-notifications.real.e2e.spec.ts 2 of 2). Design line holds: design-fidelity-inbox rerun 2026-12-06. Under the 2026-11-19 DoD (no real-stack e2e). |
| UC-COL-G10 | Reply to a mention from the Inbox | G | The recipient with CreateComment on the target | yes | yes | yes | yes | DONE | Design line holds 2026-11-15: frontend/e2e/mock/design-fidelity-inbox.mock.e2e.spec.ts (2 passed, 1440 light and dark, boxes within 1 px of Final-Inbox) and the Inbox copy follows Col-Inbox (Đã xử lý, Đưa về Hộp thư). Real line holds: collab-inbox-notifications.real.e2e.spec.ts third test 1 of 1 passed on the real stack 2026-11-15 (3 of 3 in the file), each step checked in the screen and after a reload (reply, comment on the item, entry stops needing a reply). |
| UC-COL-G11 | Read my notification preferences | G | The person, only for themself; one matrix for every workspace | yes | yes | yes | no | DONE | Built per person (GET /profile/notification-preferences): NotificationPreferencesHandlerTests, NotificationPreferenceSetTests, NotificationPreferencesIntegrationTests (seven defaults at version 0; the same matrix from another workspace's context; an administrator never reads it) and RlsRuntimeEnforcementTests.NotificationPreferences_AreVisibleOnlyToTheirOwner on real Postgres 2026-12-06. Design line holds: design-fidelity-account-notifications.mock.e2e.spec.ts (Final-Account thong-bao at 1440, light and dark, 3 passed: head, matrix rows, quiet hours card and selects within 1 px; the account-wide line, the missing mobile column and the one-line quiet hours text are recorded and measured as deliberate differences). Final-Account thong-bao is the standard for this page; the Col-Prefs exploration with per-channel switches stays out (decision in the pull request). UI states: loading, error with retry (account-notifications.interaction). Under the 2026-11-19 DoD (no real-stack e2e). |
| UC-COL-G12 | Save my notification preferences | G | The person, only their own matrix | yes | yes | yes | no | DONE | Built per person (PATCH /profile/notification-preferences): partial, all-or-nothing, a stale version is 412 and the page refetches and says the choices changed on another device (new conflict state, account-notifications.interaction `conflict`, vi and en), unknown type 400, no change keeps the version. Proof: NotificationPreferencesHandlerTests, NotificationPreferenceSetTests, NotificationPreferencesIntegrationTests, ItemFollowerNotifierPreferenceTests (a switched-off cell suppresses that kind), the OpenAPI shape test; design line as G11. Under the 2026-11-19 DoD (no real-stack e2e). |
| UC-COL-G13 | Quiet hours and pause (enterprise baseline) | G | The person | yes | yes | yes | no | DONE | Quiet hours (domain, `quietHours` on the preferences, profile time zone) and a pause (decided 2026-12-06: `pause: { until }` on the same PATCH, answered as `pausedUntil`; a future time within 90 days, null clears it, an expired one reads as none, evaluated at send time with no job). NotificationQuietHoursGate holds the notification email (D13) and the digest (D14) for anyone inside quiet hours or a pause; in-app entries still arrive. UI: a pause card under the quiet hours (switch, then a length list that grows in place: 1 hour, 4 hours, 1 day, 1 week, the running end kept as its own option), design-fidelity-account-notifications (the card moves nothing above it). Proof: NotificationQuietHoursTests (window, zone, pause set, cleared, refused past or beyond 90 days), NotificationEmailComposerTests.WhilePaused_TheEmailWaits_AndGoesWhenThePauseEnds_UCCOLG13, NotificationPreferencesHandlerTests (pause set, no-op, cleared, refused, expired reads as none), NotificationPreferencesIntegrationTests.APause_…, OpenAPI shape test, account-notifications.interaction (pause), the mock backend test. Mandatory security mail never goes through this gate. Mobile does not draw the pause yet. Under the 2026-11-19 DoD (no real-stack e2e). |
| UC-COL-G14 | Unread comment markers (read state) | G | Any viewer | yes | yes | yes | no | DONE | Built: GET/PUT `/board-items/{id}/read-state` and `/pages/{id}/read-state` (forward-only boundary, derived unread count, L17), the board read carries each card's unread count, the Kanban card shows the dot and "4 bình luận, 2 chưa đọc", opening an item reads it once and clears the dot in the board cache, the popup draws "Đã đọc đến đây"; pages: a dot on the Comments tab, showing the tab marks them read, "Đã đọc đến đây" above the first thread with something new (artboards Col-Unread-Kanban-Board, Col-Unread-Kanban-Popup, Col-Unread-Page-Comments). Proof: ReadStateMonotonicityTests, GovernanceResourcePermissionFlowTests.ReadState_… and WorkManagementCollaborationReadAdapterTests.GetCountsAsync_CountsUnread_… (real Postgres 2026-12-06), kanban-card.interaction, read-up-to-here.unit, item-comment-read-state.unit, page-read-up-to-here (unit and component), page-read-state.unit. Known limit (L17): two comments created at the same instant cannot be told apart by the boundary. Under the 2026-11-19 DoD (no real-stack e2e). |
| UC-COL-G15 | Switch workspace or account without leaking collaboration state | G | Any signed-in person | yes | yes | yes | no | DONE | Every collaboration read lives in the one QueryClient under a key that carries the workspace or the account (comments, card updates, page comments, read-state boundaries, Inbox lists, the badge, the person's preferences), and the lifecycle drops the whole cache on a workspace or account change and ignores a late response. Proof: collaboration-state-isolation.integration.test.ts (the real key factories: separate entries per workspace and account; a workspace switch leaves no entry; an account switch leaves nothing and a slow comment read of the old workspace never lands), the existing workspace-isolation and account-isolation lifecycle tests, collaboration.unit, notifications-query-keys.unit. The loading state after a switch is each screen's own. Under the 2026-11-19 DoD (no real-stack e2e). |
| UC-COL-G16 | Search comments (enterprise baseline) | G | Anyone, limited to targets they can view | yes | yes | yes | no | DONE | Built 2026-11-30: ⌘K search answers `comments` (five newest, on readable Items of readable Boards and readable Docs, matched without diacritics through the trigram expression index `ix_comments_content_trgm`); the palette lists them after Boards (three on Tất cả, all on the Bình luận tab) and opens the Item on its Board or the Doc (artboards Col-Search-Comments, Col-Search-Comments-Tab). Proof: CommandSearchQueryHandlerTests, CommandSearchVisibilityIntegrationTests.ACommentOnAHiddenBoardsItem_NeverAppears_… (member, owner and guest, real Postgres 2026-12-06), command-build.unit, command-palette-view.unit, use-command-search.unit. Under the 2026-11-19 DoD (no real-stack e2e). |
| UC-COL-H01 | Duplicate comment submit has one effect | H | Any commenter | yes | yes | n/a | no | DONE | Both create routes take an Idempotency-Key: the same key returns the first comment id and stores one comment, a key reused with another body is refused with 409. Items and pages keep one key per draft. Proved on PostgreSQL through the pipeline. |
| UC-COL-H02 | Competing edits carry an expected version | H | Author, resolver | yes | yes | n/a | no | DONE | Edit, delete, resolve and reopen carry the version read; a stale one is 412 and the list is read again to show the current comment. Proven on PostgreSQL (resolve then reopen from one version) and in the unit and component tests. |
| UC-COL-H03 | Concurrent reactions and follows do not duplicate | H | Any person | yes | n/a | n/a | no | DONE | Unique indexes for reactions and watchers settle the race and an advisory lock makes a racing identical request a no-op; 8 racers each for a reaction and a follow leave one row. A violation that bypassed the lock would answer 409, by decision. |
| UC-COL-H04 | Comment content is safe to render | H | Any reader | yes | yes | n/a | no | DONE | One 10,000-character limit for the Domain and both validators; comments render as plain text (a script shows as text); the card Markdown renderer allows only http, https and mailto links with noopener. A URL in a comment stays text, by decision. |
| UC-COL-H05 | Rate limits and abuse controls | H | Any caller | yes | yes | n/a | no | DONE | Comment, reaction and upload handlers count one person in one workspace (30, 60, 20 a minute) and answer 429 with Retry-After; the web app shows a toast naming what was limited and the wait, in English and Vietnamese. |
| UC-COL-H06 | A mention retry notifies once | H | System | yes | n/a | n/a | no | DONE | A mention delivered twice makes one entry: a delivery that loses the insert race on the deduplication key is a no-op and any other violation still throws; concurrent delivery is proven on PostgreSQL. |
| UC-COL-H07 | Provider comment sync maps through Collaboration operations | H | An integration (provider adapter) | no | no | no | no | IMPLEMENTING | The integration execution principal is decided and built (an integration runs as the person who connected it, limited to their own permissions at run time: `IIntegrationExecutionPrincipal`, [automation-integrations.md](automation-integrations.md)). The provider comment adapter that would call it does not exist yet. |
| UC-COL-H08 | Guest and public comments | H | Anonymous or public-link visitors | no | no | no | no | DEFINED | Decision 2026-12-11 (register 8): anonymous commenting stays out until abuse controls exist; the anonymous visitor is the read-only principal of the share-link decision. |

## 3. Use cases

### Capability A: COL-001 Comment lifecycle

### UC-COL-A01 Comment on a board item
- Capability: A, COL-001 Comment lifecycle
- Actors and permission: Workspace Owner, Admin, Member; Guest only with explicit access to the item. Permission CreateComment on the item (Commenter level or above).
- Preconditions: The item exists in the caller's Workspace and is not deleted; the caller can view it.
- Input: ContentMd 1 to 10,000 characters after trim (Domain limit; the validator allows 50,000, see defects); optional MentionedUserIds; optional ParentCommentId.
- Output: A Comment (Active) on the item; comment-created fact in the outbox; follower notifications, activity row and mention notifications follow (UC-COL-D03 to D05). The item is not changed (COL-002).
- Main flow: 1. Caller types in the item's Updates tab and sends. 2. POST /board-items/{id}/comments. 3. Pipeline authorizes CreateComment on the item. 4. Handler builds Comment with target ResourceRef and Workspace from the request context. 5. Mentions are created for people who can view the board. 6. The list refetches.
- No-op / rejection / concurrency / retry: Empty or too long text: 400. No access or other Workspace: identical NotFound. Viewer: 403. Retry or double click: creates two comments (no idempotency key, see UC-COL-H01). No expected version applies to a create.
- UI states: loading, empty (no comments), success, validation error, permission denied, read-only (viewer sees no composer), pending, offline, optimistic temporary id.
- Rules: Product COL-001, COL-002, COL-003, COL-022; spec DCREQ037, DCREQ040 to DCREQ044, DCREQ047.
- Acceptance: Given a Member who can comment, when they send text, then the comment appears for every reader with the author's name and the item is unchanged. Given a Viewer, then the composer is absent and the API returns 403. Given a user of another Workspace, then the API returns the same NotFound as for a missing item.
- Evidence: BE POST /api/v1/board-items/{boardItemId}/comments (Collaboration.Comments.CreateBoardItemComment), CreateCommentCommandHandler (backend/src/Notrelix.Application/Features/Collaboration/Comments/Commands/CreateComment/) · FE frontend/packages/product/work-management/state/src/ (item-comments.api.ts, use-card-comments.ts, mutations); frontend/packages/features/collaboration/src/web/components/resource-comments.tsx · Design WM-Comments, Final-Detail, Final-T-Detail, Final-M-Detail · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/CreateCommentResourceRefTests.cs, CreateCommentTargetPolicyMatrixTests.cs; backend/tests/Notrelix.Domain.Tests/Collaboration/Comments/CommentTests.cs; backend/tests/Notrelix.Integration.Tests/Collaboration/CommentCreatedOutboxEvidenceTests.cs; frontend/e2e/mock/comment-replies-reactions.mock.e2e.spec.ts · Real e2e frontend/e2e/real/inbox.real.e2e.spec.ts (comment POST), follow-notifications.real.e2e.spec.ts
- State: DONE — validator 400 for empty and over-long text, retry under one idempotency key stores one comment, outsider NotFound. Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow.

### UC-COL-A02 Comment on a Documents page
- Capability: A, COL-001 Comment lifecycle
- Actors and permission: Workspace Owner, Admin, Member with Commenter level on the page; Guest with explicit access. Permission CreateComment on the page.
- Preconditions: The page exists in the caller's Workspace, is not in the trash and the caller can view it.
- Input: As UC-COL-A01; optional Anchor (UC-COL-A04); MentionedUserIds.
- Output: A Comment on the page; comment-created fact; activity row. The page's followers are told (UC-COL-D12) and the commenter follows the page (UC-COL-B17).
- Main flow: 1. Caller opens the comments panel of the page and sends. 2. POST /pages/{id}/comments. 3. Authorization on the page. 4. Comment saved. 5. Panel refetches.
- No-op / rejection / concurrency / retry: As UC-COL-A01. A page in the trash is NotFound for comment writes. Mentions of people who cannot view the page are not filtered (defect, UC-COL-B02).
- UI states: loading, empty, success, validation error, permission denied, read-only, pending, offline.
- Rules: Product COL-001, COL-003, COL-022; spec DCREQ040 to DCREQ044; Documents rules in [documents.md](documents.md).
- Acceptance: Given an authorized Member, when they send a comment on a page, then it shows in the panel for all page readers. Given a user with no page access, then NotFound.
- Evidence: BE POST /api/v1/pages/{pageId}/comments (Collaboration.Comments.CreatePageComment), CreateCommentCommandHandler · FE frontend/packages/product/docs/state/src/query/hooks/ (use-page-comments, use-create-comment, ...); frontend/packages/product/docs/web/src/components/doc-page-screen.tsx · Design Final-Docs-2, Final-Docs-2-320-Sheet, Final-M-Docs · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/CreateCommentTargetPolicyMatrixTests.cs; backend/tests/Notrelix.API.Tests/Contracts/PageCommentAnchorContractOpenApiTests.cs; frontend/packages/product/docs/state/src/__tests__/page-comment-resolve.unit.test.ts · Real e2e frontend/e2e/real/inbox-page-reply.real.e2e.spec.ts (page comment POST)
- State: DONE — page comment panel rebuilt to the Doc-Page comments panel (threaded replies, textarea composer with Send, read-only note, empty state, detached quote); component tests doc-comment-threads (6) and doc-page-surfaces; real e2e frontend/e2e/real/comment-rejections.real.e2e.spec.ts (panel journey: write, reply, reload, viewer sees the note and no field) and comment-lifecycle (page case), 2026-11-15. Design: frontend/e2e/mock/design-fidelity-doc-comments.mock.e2e.spec.ts, the Docs canvas v23 Doc-Page comments state rendered with render.py, thread and composer within 1 px at 1440 light and dark (2 passed); the panel header keeps the Final-Docs-2 tab strip (the canvas draws a title row); screenshot review at 1024 and 390 (the panel is a bottom sheet on phones), light and dark.

### UC-COL-A03 Reply in a thread
- Capability: A, COL-001 Comment lifecycle
- Actors and permission: Same as UC-COL-A01 or UC-COL-A02.
- Preconditions: The parent comment exists on the same target, is not deleted and is in the same Account and Workspace.
- Input: ParentCommentId plus the comment fields. A reply to a reply joins the top-level comment (one level deep).
- Output: A reply Comment with ParentId = top-level comment; comment-created fact carrying ParentCommentId.
- Main flow: 1. Caller presses Reply under a comment. 2. POST on the same target route with ParentCommentId. 3. Handler loads the live parent, climbs to the top-level one. 4. Comment.CreateReply checks scope, target and deleted state.
- No-op / rejection / concurrency / retry: Parent missing or deleted: NotFound or CannotReplyToDeleted. Parent on another target: ParentMustBeInSameTarget. Parent in another Workspace: ParentScopeMismatch.
- UI states: loading, success, validation error, permission denied, read-only, folded replies (more than three), pending.
- Rules: Product COL-004, COL-006; decision 60 (one level); spec DCREQ150 to DCREQ152, DCREQ214.
- Acceptance: Given a thread, when a member replies to a reply, then the reply sits under the top-level comment, oldest first. Given a parent of another item, then the API refuses with ParentMustBeInSameTarget.
- Evidence: BE POST .../comments with parentCommentId (same endpoints as A01, A02); Comment.CreateReply · FE frontend/packages/product/work-management/state/src/ (item-comments.api.ts, use-card-comments.ts, mutations); resource-comments.tsx (Show N more replies) · Design WM-Comments · Tests backend/tests/Notrelix.Domain.Tests/Collaboration/Comments/CommentReplyInvariantTests.cs, CommentReplyScopeTests.cs; backend/tests/Notrelix.Application.Tests/Features/Collaboration/GetCommentsResolvedTests.cs (tombstone cases); backend/tests/Notrelix.Integration.Tests/Data/SoftDeleteQueryTranslationTests.cs (GetComments_KeepsADeletedParent…, Docker, CI); frontend/e2e/mock/comment-replies-reactions.mock.e2e.spec.ts · Real e2e none
- State: DONE — cross-item parent refused with ParentMustBeInSameTarget (400), made-up parent NotFound, reply to a removed comment refused, nothing stored; page replies sit under their thread in the panel. Real e2e frontend/e2e/real/comment-rejections.real.e2e.spec.ts (3 passed with the panel journey, 2026-11-15).

### UC-COL-A04 Anchor a page comment to text
- Capability: A, COL-001 Comment lifecycle
- Actors and permission: Same as UC-COL-A02. Only top-level comments on a page.
- Preconditions: The anchored Block is live and belongs to the page.
- Input: Anchor {blockId, quote, start, end}: offsets in UTF-16 code units of the Block's plain text; quote length equals end minus start.
- Output: A Comment with a text-range anchor. The stored anchor is never rewritten.
- Main flow: 1. Caller selects text and chooses Comment. 2. POST /pages/{id}/comments with Anchor. 3. Handler rejects a reply or non-page target, builds the anchor, asks Documents whether the Block belongs to the page. 4. Editor shows the highlight; if the quote is gone it shows the comment as detached with its quote.
- No-op / rejection / concurrency / retry: Anchor on an item comment, on a reply, on a foreign Block, or with a mismatched quote: AnchorInvalid (400/422).
- UI states: loading, success, validation error, detached (stale anchor), read-only, mobile sheet.
- Rules: Product COL-005 and the Comment Anchor section; spec DCREQ147 to DCREQ149.
- Acceptance: Given selected text, when the comment is sent, then the highlight and the panel entry show. Given the text is later deleted, then the comment shows detached with its quote and is never attached to other text.
- Evidence: BE POST /pages/{pageId}/comments (anchor), CreateCommentCommandHandler.ResolveAnchorAsync, CommentAnchor.ForTextRange, IPageBlockFacts · FE frontend/packages/product/docs/web/src/editor/comment-anchors.ts, frontend/packages/product/docs/core/src/types/comment.ts · Design Final-Docs-2 · Tests backend/tests/Notrelix.Domain.Tests/Collaboration/Comments/CommentAnchorTests.cs; backend/tests/Notrelix.Application.Tests/Features/Collaboration/CreateCommentResourceRefTests.cs (foreign Block refused, reply and item anchor refused); backend/tests/Notrelix.API.Tests/Contracts/PageCommentAnchorContractOpenApiTests.cs; frontend/packages/product/docs/core/src/__tests__/comment-anchor.unit.test.ts; frontend/packages/product/docs/state/src/__tests__/page-comment-anchor.unit.test.ts · Real e2e none
- State: DONE — foreign Block refused with AnchorInvalid (Application test CreateCommentResourceRefTests); anchored and detached quotes shown in the page panel (comment-anchors component tests, 11 passed); anchor create path in comment-lifecycle page case. No real e2e of text selection. The attached quote is measured in design-fidelity-doc-comments (1 px, light and dark); the detached quote variant is drawn but not measured.

### UC-COL-A05 Edit a comment
- Capability: A, COL-001 Comment lifecycle
- Actors and permission: The comment's author (Lead decision L1), while the author can still view the target.
- Preconditions: The comment is live and its target is readable by the caller.
- Input: ContentMd (same limits); optional MentionedUserIds for newly added people (Lead decision L2); ExpectedVersion (Lead decision L2).
- Output: Content replaced; version +1; comment-updated domain event; the list shows an edited mark. Same text after trim is a semantic no-op: no version, no event.
- Main flow: 1. Author chooses Edit, changes text, saves. 2. PATCH /comments/{id}. 3. Authorization. 4. Comment.UpdateContent.
- No-op / rejection / concurrency / retry: Not the author: 403. Deleted comment: NotFound. Stale ExpectedVersion: 412 with the current comment. Empty text: 400.
- UI states: loading, success, validation error, permission denied, conflict, pending, edited mark.
- Rules: Product COL-006 area, Comment edit, Edited-comment mentions; spec DCREQ045, DCREQ155.
- Acceptance: Given the author, when they edit, then everyone sees the new text and an edited mark. Given another Member, then 403. Given a stale version, then 412 and the text is unchanged.
- Evidence: BE PATCH /api/v1/comments/{commentId} (Collaboration.Comments.Update), UpdateCommentCommandHandler · FE frontend/packages/product/work-management/state/src/ (item-comments.api.ts, use-card-comments.ts, mutations) (use-update-card-update.ts); frontend/packages/product/work-management/web/src/components/item-page/item-page-activity.tsx and card-detail/task-updates-tab.tsx (canChangeOwnComment: Edit and Delete only to the author, from the viewer's user id); item-page/collaboration-refusal.ts maps the 403 codes and 404 to words (en, vi); the update and delete hooks read the list again after a refusal (no optimistic write) · Design WM-Comments · Tests backend/tests/Notrelix.Domain.Tests/Collaboration/Comments/CommentTests.cs (UpdateContent); backend/tests/Notrelix.Application.Tests/Features/Collaboration/CommentExpectedVersionTests.cs; backend/tests/Notrelix.Integration.Tests/Governance/GovernanceResourcePermissionFlowTests.cs (UpdateComment_WithAStaleVersion…, Docker, CI); backend/tests/Notrelix.Architecture.Tests (ExpectedVersion map); frontend mock handler cards.handlers.ts ; backend/tests/Notrelix.Application.Tests/Features/Collaboration/CommentAuthorizationTests.cs (author edit, other member 403, no view access NotFound); backend/tests/Notrelix.Integration.Tests/Governance/GovernanceResourcePermissionFlowTests.cs (UpdateComment_On*); frontend/packages/product/work-management/web/src/components/comment-thread/__tests__/comment-thread.component.test.tsx (editor sees actions on own comment only); item-page/__tests__/collaboration-refusal.unit.test.ts · Real e2e frontend/e2e/real/comment-author-actions.real.e2e.spec.ts (written, not run)
- State: DONE — stale edit 412 changes nothing, non-author 403, outsider NotFound. Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow.

### UC-COL-A06 Delete a comment
- Capability: A, COL-001 Comment lifecycle
- Actors and permission: The author (Lead decision L1); a moderator of the target may delete too (owner decision 2026-12-06, UC-COL-C02).
- Preconditions: The comment is live.
- Input: Comment id; ExpectedVersion (Lead decision L2).
- Output: Soft delete (DeletedAt); comment-deleted event. A top-level comment with replies stays as a placeholder "This comment was deleted" with its replies (Lead decision L3); without replies it disappears. Delete of a deleted comment is a no-op.
- Main flow: 1. Author chooses Delete and confirms. 2. DELETE /comments/{id}. 3. Authorization. 4. Comment.Delete.
- No-op / rejection / concurrency / retry: Not the author: 403. Unknown: NotFound. Stale version: 412.
- UI states: destructive confirmation, success, permission denied, conflict, pending, placeholder thread.
- Rules: Product COL-006, Comment delete, Thread deletion; spec DCREQ037, DCREQ045, DCREQ214.
- Acceptance: Given the author, when they confirm delete, then the text is gone for all readers and replies stay under a placeholder. Given another Member, then 403.
- Evidence: BE DELETE /api/v1/comments/{commentId} (Collaboration.Comments.Delete), DeleteCommentCommandHandler · FE frontend/packages/product/work-management/state/src/ (item-comments.api.ts, use-card-comments.ts, mutations) (use-delete-card-update.ts); frontend/packages/product/docs/state/src/query/hooks/ (use-page-comments, use-create-comment, ...) (use-delete-comment.ts; the panel offers Delete to the author only); frontend/packages/product/work-management/web/src/components/item-page/item-page-activity.tsx and card-detail/task-updates-tab.tsx (canChangeOwnComment: Edit and Delete only to the author, from the viewer's user id); item-page/collaboration-refusal.ts maps the 403 codes and 404 to words (en, vi); the update and delete hooks read the list again after a refusal (no optimistic write) · Design WM-Comments, Final-Docs-2 · Tests backend/tests/Notrelix.Domain.Tests/Collaboration/Comments/CommentDeletionAtomicityTests.cs ; backend/tests/Notrelix.Application.Tests/Features/Collaboration/GetCommentsResolvedTests.cs (tombstone kept with live replies; omitted without them; paging); backend/tests/Notrelix.Application.Tests/Features/Collaboration/CommentExpectedVersionTests.cs; backend/tests/Notrelix.Application.Tests/Features/Collaboration/CommentAuthorizationTests.cs (author delete, other member 403, no view access NotFound); frontend/packages/product/work-management/web/src/components/comment-thread/__tests__/comment-thread.component.test.tsx (editor sees actions on own comment only); item-page/__tests__/collaboration-refusal.unit.test.ts; frontend/packages/product/docs/web/src/components/__tests__/doc-comment-threads.interaction.component.test.tsx · Real e2e frontend/e2e/real/comment-author-actions.real.e2e.spec.ts (written, not run)
- State: DONE — stale delete 412, repeat delete NotFound (decision 2026-11-14), reply kept under a tombstone, outsider NotFound. Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow.

### UC-COL-A07 Resolve a thread
- Capability: A, COL-001 Comment lifecycle
- Actors and permission: The thread starter, or a person with edit right on the target (Product decision (owner, 2026-10-26) 20, applied to items by Lead decision L1).
- Preconditions: The top-level comment is live.
- Input: Comment id.
- Output: CommentStatus Resolved, version +1, comment-resolved event; the thread hides behind "Show resolved"; resolving a resolved thread is a no-op.
- Main flow: 1. Caller presses Resolve on a thread. 2. POST /comments/{id}/resolve. 3. Comment.Resolve.
- No-op / rejection / concurrency / retry: No right: 403. Deleted or unknown: NotFound.
- UI states: success, permission denied, pending, resolved filter, highlight dimmed in the editor.
- Rules: Product Comment status (CommentStatus is local); decision 20; spec DCREQ045.
- Acceptance: Given a thread, when an allowed person resolves it, then it leaves the default list and shows under resolved. Given a repeat, then nothing changes.
- Evidence: BE POST /api/v1/comments/{commentId}/resolve (Collaboration.Comments.Resolve), ResolveCommentCommandHandler · FE frontend/packages/product/docs/state/src/query/hooks/ (use-page-comments, use-create-comment, ...) (use-resolve-comment.ts); docs side panel (doc-side-panel-surface.tsx) offers Resolve only when the view carries canResolve (viewer is the starter, or host.canEdit; doc-page-mapping.ts); frontend/packages/dev/mock-backend/src/contexts/documents/comments.handlers.ts · Design Final-Docs-2 · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/GetCommentsResolvedTests.cs; frontend/packages/product/docs/state/src/__tests__/page-comment-resolve.unit.test.ts ; backend/tests/Notrelix.Application.Tests/Features/Collaboration/CommentAuthorizationTests.cs (thread starter, editor of the target, plain commenter 403); frontend/packages/product/docs/web/src/components/__tests__/doc-comment-threads.interaction.component.test.tsx and doc-page-mapping.unit.test.ts (starter, editor, neither) · Item thread (added 2026-11-09): frontend/packages/product/work-management/web/src/components/card-popup/comments/comments-column.tsx (Resolve and Reopen for the starter or an editor, via canResolveComment in card-detail/task-detail-types.ts); frontend/packages/product/work-management/state/src/mutations/use-set-card-update-resolved.ts; frontend/packages/product/work-management/web/src/components/item-page/collaboration-refusal.ts (403 and 404 words, shown in a toast from kanban-view.tsx) · Tests frontend/packages/product/work-management/web/src/components/card-popup/comments/__tests__/comment-resolve.component.test.tsx; frontend/packages/product/work-management/web/src/components/item-page/__tests__/collaboration-refusal.unit.test.ts; frontend/packages/product/work-management/state/src/__tests__/item-comment-resolve.unit.test.ts · Real e2e none
- State: DONE — resolve and Show resolved comments in the item UI, outsider NotFound on resolve; component tests comment-resolve (6). Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow.

### UC-COL-A08 Reopen a thread
- Capability: A, COL-001 Comment lifecycle
- Actors and permission: Same rule as UC-COL-A07 (decision 24).
- Preconditions: The thread is Resolved.
- Input: Comment id.
- Output: CommentStatus Active, version +1, comment-reopened event; an Active thread is a no-op.
- Main flow: 1. Caller presses Reopen under Show resolved. 2. POST /comments/{id}/reopen.
- No-op / rejection / concurrency / retry: As UC-COL-A07.
- UI states: success, permission denied, pending.
- Rules: Decisions 20 and 24; spec DCREQ045.
- Acceptance: Given a resolved thread, when an allowed person reopens it, then it returns to the default list.
- Evidence: BE POST /api/v1/comments/{commentId}/reopen (Collaboration.Comments.Reopen), ReopenCommentCommandHandler · FE frontend/packages/product/docs/state/src/query/hooks/ (use-page-comments, use-create-comment, ...) (use-reopen-comment.ts); docs side panel offers Reopen only with canResolve, as UC-COL-A07 · Item thread (added 2026-11-09): frontend/packages/product/work-management/web/src/components/card-popup/comments/comments-column.tsx (Resolve and Reopen for the starter or an editor, via canResolveComment in card-detail/task-detail-types.ts); frontend/packages/product/work-management/state/src/mutations/use-set-card-update-resolved.ts; frontend/packages/product/work-management/web/src/components/item-page/collaboration-refusal.ts (403 and 404 words, shown in a toast from kanban-view.tsx) · Tests frontend/packages/product/work-management/web/src/components/card-popup/comments/__tests__/comment-resolve.component.test.tsx; frontend/packages/product/work-management/web/src/components/item-page/__tests__/collaboration-refusal.unit.test.ts; frontend/packages/product/work-management/state/src/__tests__/item-comment-resolve.unit.test.ts · Design Final-Docs-2 · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/ReopenCommentTests.cs ; backend/tests/Notrelix.Application.Tests/Features/Collaboration/CommentAuthorizationTests.cs (thread starter, editor of the target, plain commenter 403); docs comment-threads interaction test (neither sees Reopen) · Real e2e none
- State: DONE — Reopen in the item UI, outsider NotFound; component tests comment-resolve (6). Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow.

### UC-COL-A09 React to a comment on a board item
- Capability: A, COL-001 Comment lifecycle
- Actors and permission: Anyone with CreateComment on the item; a Viewer sees chips but cannot react (decision 59).
- Preconditions: The comment is live and on this item.
- Input: Emoji from the fixed palette (thumbs up, heart, smile, party, eyes, rocket).
- Output: One Reaction per person per emoji per comment; a repeat is a no-op.
- Main flow: 1. Caller clicks an emoji chip or picks from the palette. 2. PUT /board-items/{id}/comments/{commentId}/reactions/{emoji}. 3. Handler checks the comment sits on the item and adds the Reaction unless it exists.
- No-op / rejection / concurrency / retry: Emoji outside the palette: 400. Comment of another item: NotFound. Viewer: 403.
- UI states: success, optimistic toggle with rollback, permission denied, read-only chips with who reacted.
- Rules: Product COL-009, Reaction retry, Reaction count; decision 59; spec DCREQ158 to DCREQ161.
- Acceptance: Given a Member, when they click an emoji, then the chip count rises and highlights; a second click removes it. Given a Viewer, then the chips are read-only.
- Evidence: BE PUT /api/v1/board-items/{boardItemId}/comments/{commentId}/reactions/{emoji} (Collaboration.Comments.AddReaction), AddReactionCommandHandler · FE frontend/packages/product/work-management/state/src/ (item-comments.api.ts, use-card-comments.ts, mutations) (use-toggle-comment-reaction.ts) · Design WM-Comments · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/CommentReactionTests.cs; backend/tests/Notrelix.Domain.Tests/Collaboration/Reactions/; backend/tests/Notrelix.API.Tests/Contracts/CommentReactionContractOpenApiTests.cs; frontend/e2e/mock/comment-replies-reactions.mock.e2e.spec.ts · Real e2e none
- State: DONE — palette check 400, comment of another item NotFound, add and withdraw on the palette emoji, withdrawing an absent reaction is a no-op; Viewer 403. Real e2e frontend/e2e/real/comment-rejections.real.e2e.spec.ts (3 passed, 2026-11-15) plus comment-lifecycle (2 passed).

### UC-COL-A10 Withdraw a reaction
- Capability: A, COL-001 Comment lifecycle
- Actors and permission: The person who reacted (only their own reaction).
- Preconditions: None beyond item access.
- Input: Emoji.
- Output: The caller's Reaction is removed; removing one that does not exist is a no-op (204).
- Main flow: 1. Caller clicks their highlighted chip. 2. DELETE .../reactions/{emoji}.
- No-op / rejection / concurrency / retry: No access: NotFound. Emoji outside the palette: 400.
- UI states: success, optimistic rollback, permission denied.
- Rules: Product Reaction retry; decision 59; spec DCREQ160.
- Acceptance: Given the caller holds a reaction, when they remove it, then the count drops; a repeat changes nothing.
- Evidence: BE DELETE /api/v1/board-items/{boardItemId}/comments/{commentId}/reactions/{emoji} (Collaboration.Comments.RemoveReaction), backend/src/Notrelix.Application/Features/Collaboration/Reactions/Commands/RemoveReaction/RemoveReaction.cs, backend/src/Notrelix.API/Endpoints/Collaboration/Comments/Commands/ReactionEndpoints.cs · FE frontend/packages/product/work-management/state/src/mutations/use-toggle-comment-reaction.ts · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/CommentReactionTests.cs (removes only the caller's reaction; a missing one is a no-op; palette check) · Real e2e none
- State: DONE — withdraw of the caller's own reaction drops the count, a repeat is a no-op, another item's comment NotFound. Real e2e comment-lifecycle (2 passed) and frontend/e2e/real/comment-rejections.real.e2e.spec.ts (2026-11-15).

### UC-COL-A11 React to a comment on a page (enterprise baseline)
- Capability: A, COL-001 Comment lifecycle
- Actors and permission: Anyone with CreateComment on the page.
- Preconditions: The comment is live on the page.
- Input: Emoji from the same palette.
- Output: As UC-COL-A09, on a page comment.
- Main flow: 1. PUT /pages/{pageId}/comments/{commentId}/reactions/{emoji}. 2. DELETE to withdraw.
- No-op / rejection / concurrency / retry: As UC-COL-A09.
- UI states: As UC-COL-A09.
- Rules: Product COL-009; Lead decision L6; spec DCREQ158 to DCREQ161.
- Acceptance: Given a page comment, when a commenter picks an emoji, then the chip shows for all page readers.
- Evidence: BE backend/src/Notrelix.Application/Features/Collaboration/Reactions/Commands/AddPageCommentReaction/AddPageCommentReaction.cs, RemovePageCommentReaction/RemovePageCommentReaction.cs, ReactionCommentLookup.cs (RequireOnPageAsync and the add/remove shared with items), ReactionEndpoints.MapPageCommentReactions · FE frontend/packages/product/docs/state/src/api/comment.api.ts (setReaction), use-react-to-comment.ts (shows at once, reads again), frontend/packages/product/docs/web/src/components/doc-reaction-bar.tsx · Design none (Final-Docs-2 shows no reaction chips) · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/PageCommentReactionTests.cs; GovernanceResourcePermissionFlowTests.APageCommentReaction_IsStoredOnce_WithdrawnByItsOwner_AndRefusedWhenThePageIsDenied (real Postgres, RLS); page-comment-reactions.unit.test.ts; docs-comment-reactions.unit.test.ts (mock); doc-page-surfaces.interaction.component.test.tsx · Real e2e none · Live push: AddPageCommentReaction.cs and RemovePageCommentReaction.cs add `PageRealtime.Changed` to the IIntegrationEventCollector when a reaction changed (ReactionCommentLookup.AddAsync and RemoveAsync now say whether they changed anything)
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`PageCommentReactionTests` 10 passed; `GovernanceResourcePermissionFlowTests.APageCommentReaction_IsStoredOnce_WithdrawnByItsOwner_AndRefusedWhenThePageIsDenied` on PostgreSQL: stored once, withdrawn by its owner only, refused when the page is denied). GAP closed: other readers saw a reaction only on their next read; add and withdraw now enroll the `page.changed` fact in the same transaction (a repeat or a missing withdrawal enrolls none), so an open page rereads its comments through the page stream (UC-COL-E01); proved by `PageCommentReactionTests.A_change_of_reactions_tells_the_open_page_and_a_no_op_does_not` and `CollaborationFactsOutboxEvidenceTests.APageCommentReaction_StagesOnePageFrame_ThroughTheRealHandlers_AndARepeatOrAMissingWithdrawalStagesNone` (real handlers and outbox, PostgreSQL). FE PASS (`page-comment-reactions.unit`, `docs-comment-reactions.unit`, `doc-page-surfaces.interaction`; the open page rereads comments on `page.changed`). Design: Final-Docs-2 draws no chips, so they stay built from the drawn comment parts; `design-fidelity-doc-comments` (1440, light and dark) passes again with the reaction row between the body and the actions (it failed because the Comments tab sat under the close button of the five-tab strip; the strip now scrolls and clears the button).

### Capability B: COL-002 Comment target contract

### UC-COL-B01 Mention a person in an item comment
- Capability: B, COL-002 Comment target contract
- Actors and permission: Any commenter. The mentioned person must be a Workspace member who can view the item's board.
- Preconditions: Mentioned ids come from the composer's suggestion list (stable user ids, never typed names).
- Input: MentionedUserIds in the comment request; the display text `@name` stays in ContentMd.
- Output: One Mention per distinct person who can view the board; mention-created fact; Inbox notification and activity (UC-COL-D04). A person who cannot view stays as text and gets nothing (COL-030).
- Main flow: 1. Caller types @ and picks a person. 2. Comment is sent with ids. 3. Handler drops empty and repeated ids and people who cannot view the board; creates Mentions. 4. Consumers notify.
- No-op / rejection / concurrency / retry: Unknown id: kept out silently if not visible; a mention in a comment the retry sends twice creates two comments and two mentions (UC-COL-H01).
- UI states: suggestion list with a "will not be notified" mark, success, validation error.
- Rules: Product COL-007, COL-008, COL-030, Mention authorization; decision 42; spec DCREQ153 to DCREQ157.
- Acceptance: Given a Member who cannot view the board, when they are mentioned, then no Mention and no notification exist. Given a viewer of the board, then their Inbox shows the mention.
- Evidence: BE POST .../comments (mentionedUserIds), CreateCommentCommandHandler (ResolveMentionBoardAsync, CanViewBoardAsync), IResourceVisibility, IWorkItemNotificationFacts · FE frontend/packages/product/work-management/state/src/ (item-comments.api.ts, use-card-comments.ts, mutations); frontend/packages/features/collaboration/src/web/components/resource-comments.tsx · Design WM-Comments · Tests backend/tests/Notrelix.Domain.Tests/Collaboration/Mentions/MentionTests.cs; backend/tests/Notrelix.Application.Tests/Features/Collaboration/CreateCommentTargetPolicyMatrixTests.cs; `CreateCommentResourceRefTests` (item reply cases); `CommentMentionsAppRoleTests` (reply over HTTP on the app role); `MentionCreatedNotificationConsumerTests` (delivery re-checks the view); `reply-mention.component.test.tsx` and `mention-composer.component.test.tsx` (picker states) · Real e2e frontend/e2e/real/inbox.real.e2e.spec.ts
- State: DONE — The comment composer and the reply box take their people from the scoped suggestion read (UC-COL-B05); the server creates a Mention only for people who can view the board and re-checks at delivery. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof). A Team, Page or Board mention has no use case (UC-COL-B04).

### UC-COL-B02 Mention a person in a page comment
- Capability: B, COL-002 Comment target contract
- Actors and permission: Any page commenter; the mentioned person must be able to view the page.
- Preconditions: As UC-COL-B01.
- Input: MentionedUserIds.
- Output: A Mention only for people who can view the page (Lead decision L7 adds the missing check).
- Main flow: As UC-COL-B01 with page visibility.
- No-op / rejection / concurrency / retry: A mention of a person who cannot view the page creates no Mention and no notification.
- UI states: As UC-COL-B01.
- Rules: Product COL-030, Mention privacy; decision 12; spec DCREQ157.
- Acceptance: Given a person without page access, when mentioned in a page comment, then no notification exists. Given a viewer, then one notification exists.
- Evidence: BE POST /pages/{pageId}/comments (`mentionedUserIds`), CreateCommentCommandHandler (CanViewPageAsync decides each mention) · FE `doc-side-panel-surface.tsx` (CommentField with the picker), `doc-comment-mention.tsx`, docs `comment.api.ts` (sends `mentionedUserIds`) · Design Final-Docs-2 · Tests `CreateCommentResourceRefTests` (page cases, page reply), `CommentMentionsAppRoleTests` (page comment and page reply over HTTP on the app role), `MentionCreatedNotificationConsumerTests`, `doc-comment-mention.interaction.component.test.tsx` · Real e2e frontend/e2e/real/inbox-page-reply.real.e2e.spec.ts (block mention, UC-COL-B03)
- State: DONE — The page comment composer and the reply field take their people from the scoped suggestion read (UC-COL-B05) and send the picked ids; a mention is created only for a person who can view the page, none otherwise. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-B03 Mention a person inside a page block
- Capability: B, COL-002 Comment target contract
- Actors and permission: A page editor (Documents UC); the mentioned person must be able to view the page; never the writer themself.
- Preconditions: The editor saved blocks containing a mention.
- Input: Block rich text with a mention mark (user id).
- Output: A Mention only when newly added by that save; removing it retracts nothing (decision 12).
- Main flow: 1. Documents publishes page-blocks-saved. 2. PageBlocksSavedMentionConsumer turns each new mention into the same Mention as a comment, keyed by (save, block, person). 3. Notification path as UC-COL-D04.
- No-op / rejection / concurrency / retry: Redelivered save: no new Mention. Person without view: none.
- UI states: Inbox entry naming the page (success); see Documents for the editor.
- Rules: Decision 12; product COL-008; spec DCREQ156. Editor side: [documents.md](documents.md).
- Acceptance: Given a saved edit adds @person, when the consumer runs, then one notification exists; saving again adds none.
- Evidence: BE backend/src/Notrelix.Infrastructure/Messaging/Consumers/Collaboration/PageBlocksSavedMentionConsumer.cs · FE Inbox: workspace-inbox-surface.tsx; editor in Documents · Design Final-Inbox · Tests backend/tests/Notrelix.Infrastructure.Tests/Messaging/Consumers/PageBlocksSavedConsumersTests.cs · Real e2e frontend/e2e/real/inbox-page-reply.real.e2e.spec.ts
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`PageBlocksSavedConsumersTests`, 11 tests: a newly mentioned viewer gets one Mention from the author, a redelivered save adds none, a separate save is another Mention, the writer and a person who cannot view the page get none, one view check per person across blocks, the automatic entry is not repeated). FE PASS: the Inbox entry names the page (`workspace-inbox-surface`); the editor side is Documents'. Design: Final-Inbox. An owner check and a design diff are not part of the DoD.

### UC-COL-B04 Mention a team
- Capability: B, COL-002 Comment target contract
- Actors and permission: Any commenter; Team members who can view the source are notified.
- Preconditions: The Team belongs to the Workspace.
- Input: Team id in the mention list.
- Output: A Mention of type Team; at delivery each member who can view the source gets a notification; others none (COL-030).
- Main flow: 1. Composer lists Teams. 2. Comment sent with team ids. 3. The handler expands the Team into one Mention per current member when the comment is written (Lead decision L30); the consumer notifies each who can still view the source at delivery.
- No-op / rejection / concurrency / retry: Team of another Workspace: refused.
- UI states: suggestion list with Teams, success.
- Rules: Product Mention, COL-030 (Team mention); Lead decision L18; Teams live in [workspaces.md](workspaces.md).
- Acceptance: Given a Team of three where one cannot view the item, when the Team is mentioned, then two notifications exist.
- Evidence: BE CreateComment.cs (MentionedPeopleAsync: Team expanded at write into one User mention per current member, then the per-person view filter; delivery re-checks access as for any mention), CreateCommentCommandValidator (at most 10 Teams), ITeamMembershipFacts.ActiveTeamIdsAsync, CreateCommentRequest.MentionedTeamIds · FE docs comment.api.ts and work-management item-comments.api.ts send `mentionedTeamIds` · Design none · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/TeamMentionTests.cs; GovernanceResourcePermissionFlowTests.MentioningATeam_MentionsEachMemberWhoCanOpenThePage_NeverTheAuthor_AndAForeignTeamIsRefused (real Postgres, RLS); item-comment-team-mention.unit.test.ts; page-comment-team-mention.unit.test.ts · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`TeamMentionTests`; `GovernanceResourcePermissionFlowTests.MentioningATeam_MentionsEachMemberWhoCanOpenThePage_NeverTheAuthor_AndAForeignTeamIsRefused` on PostgreSQL). FE PASS (`team-mentions.unit`, `mention-composer.component`, `doc-comment-mention.interaction`, `item-comment-team-mention.unit`, `page-comment-team-mention.unit`). Design: Col-Mention-Team-Kanban and Col-Mention-Team-Page, built 2026-11-30. GAP closed by decision (Lead decision L30, 2026-12-06): the Team is read once, when the comment is written, so a person who joins it later is not told of an older conversation; a fan-out at delivery would notify people about talk that happened before they joined. The main flow above now says so. The view check still runs at delivery, so a member who lost access is not told.

### UC-COL-B05 Suggest people to mention without leaking others
- Capability: B, COL-002 Comment target contract
- Actors and permission: Any commenter.
- Preconditions: None.
- Input: Typed text after @.
- Output: A list of members who can view the target, with those who cannot marked or left out.
- Main flow: 1. Caller types @. 2. Composer asks the member list of the board or page. 3. List shows only Workspace members.
- No-op / rejection / concurrency / retry: Never lists people outside the Workspace.
- UI states: loading, empty, success, "will not be notified" mark.
- Rules: Product Mention privacy (section 73), COL-030; decision 42.
- Acceptance: Given a user outside the Workspace, then they never appear in the list.
- Evidence: BE `GetMentionSuggestionsQuery` (GET /pages/{id}/mention-suggestions and /board-items/{id}/mention-suggestions; same per-person view decision a mention notification makes; refused to API tokens) · FE `use-mention-suggestions.ts` in features/collaboration, WM `item-page-mention.tsx`, docs `mention-trigger.tsx` · Design WM-Comments · Tests `GetMentionSuggestionsTests` (30), `MentionSuggestionsAppRoleTests` (6, app role over HTTP, page and item), `mention-composer.component.test.tsx` (6), `use-mention-suggestions.component.test.tsx` (7), `mention.component.test.tsx` · Real e2e none
- State: DONE — Viewers only, caller and Guests excluded, cross-tenant never listed, no view access NotFound, token of any scope refused (`MentionSuggestionsAppRoleTests` 6 over HTTP on the app role for page and board item, `ApiTokenCollaborationAppRoleTests`). Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof). Next: the reply composer and page comment panels have no mention picker yet.

### UC-COL-B06 Attach a file to a board item
- Capability: B, COL-002 Comment target contract
- Actors and permission: A person with UpdateItem on the item, whoever uploaded the file. Others who can view the item get 403 `auth.forbidden` (no attachment-specific code; that code belongs to delete); no view access is NotFound; a suspended workspace member gets the same NotFound; a suspended or closed Account gets 403 `account.suspended`; an archived Workspace 403 `workspace.archived`.
- Preconditions: The item exists; fewer than 50 live attachments.
- Input: multipart/form-data file, streamed; Idempotency-Key header. Size cap 100 MB, blocked extensions (exe, msi, dll, bat, cmd, com, scr, ps1, vbs, sh, jar, apk, js, mjs, html, htm), content type sniffed from the first 4096 bytes.
- Output: An Attachment (stored file) with sniffed type; object in storage; 201 with the content route. Image types inline only for png, jpeg, gif, webp; all others download.
- Main flow: 1. Caller picks or drops a file. 2. POST /board-items/{id}/attachments/files. 3. Handler takes the target lock, checks count and policy, streams the object, saves metadata. 4. List refetches.
- No-op / rejection / concurrency / retry: Over size 413; blocked or executable content 415; over count 409; no access NotFound; replay with the same key returns the first result.
- UI states: loading, uploading progress, success, validation error, permission denied, failed upload, offline.
- Rules: Product COL-010, COL-011, Attachment authorization; decision 4; spec DCREQ162 to DCREQ166, DCREQ208.
- Acceptance: Given an editor, when they upload a PDF, then it lists and downloads; given an .exe, then 415 and nothing is stored; given the same key twice, then one attachment.
- Evidence: BE POST /api/v1/board-items/{boardItemId}/attachments/files (Collaboration.Attachments.UploadFile), UploadBoardItemAttachmentCommandHandler, AttachmentContentClassifier, IAttachmentTargetLock · FE frontend/packages/product/work-management/state/src/mutations/use-item-file-uploads.ts; frontend/packages/foundation/contracts/src/client/__tests__/upload.unit.test.ts · Design WM-Sheet-Files · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/UploadBoardItemAttachmentTests.cs, AttachmentFileAuthorizationTests.cs; backend/tests/Notrelix.API.Tests/Collaboration/AttachmentFileEndpointTests.cs; backend/tests/Notrelix.Integration.Tests/Collaboration/AttachmentObjectLifecycleIntegrationTests.cs; backend/tests/Notrelix.Integration.Tests/Rls/CollaborationNonMemberNotFoundTests.cs (cross-tenant upload) · Also `CollaborationAttachmentAppRoleTests` (app role over HTTP: item and page, owner, viewer, outsider, other account, suspended member, suspended and closed Account, archived Workspace, replay, cap, concurrent delete), `ApiTokenCollaborationAppRoleTests` (token scope matrix), `AttachmentLinkTests`, `AttachmentContentClassifierTests`, `AttachmentFileEndpointTests`, `PageAttachmentEndpointTests`; WM `attachments-section-uploads`, `attach-panel` and `use-item-file-uploads` component tests · Real e2e none
- State: DONE — Item file upload proven over HTTP on the app role (success, 413, 415, 409 cap, replay, viewer 403, no access and suspended member NotFound, suspended or closed Account and archived Workspace refused, token scopes); item sheet shows progress, Cancel, each error reason and Retry. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-B07 Attach a link to a board item
- Capability: B, COL-002 Comment target contract
- Actors and permission: Anyone with UpdateItem on the item.
- Preconditions: As UC-COL-B06.
- Input: Filename, Url; the Idempotency-Key header is required. SizeBytes, ContentType and Source are ignored: the server stores size 0, `text/uri-list` and source Link. The name is trimmed, control and bidirectional characters are stripped, and it must be 1 to 256 characters. Only absolute http and https URLs are accepted.
- Output: An Attachment that records a link (metadata only).
- Main flow: 1. Caller pastes a link. 2. POST /board-items/{id}/attachments.
- No-op / rejection / concurrency / retry: Invalid input 400 (also a missing, empty or repeated Idempotency-Key); over count 409; no view access NotFound; Viewer 403; the same key with the same name and URL returns the first result and stores no second link; the same key with another name or URL is 409 `idempotency_payload_mismatch`.
- UI states: success, validation error, permission denied.
- Rules: Product COL-010; spec DCREQ162.
- Acceptance: Given a valid link, then it lists on the item.
- Evidence: BE POST /api/v1/board-items/{boardItemId}/attachments (Collaboration.Attachments.Create), CreateBoardItemAttachmentCommandHandler · FE item sheet Files section (WM) · Design WM-Sheet-Files · Tests backend/tests/Notrelix.Domain.Tests/Collaboration/Attachments/AttachmentTests.cs · Also `AttachmentLinkTests` (server-owned fields, name rule, cap, replay), `CollaborationAttachmentAppRoleTests`; FE the attach panel `LinkRow` in `attach-panel.tsx` (not the Files section), `attach-panel.component.test.tsx`, `use-card-attachment-writes` tests · Real e2e none
- State: DONE — The link create is idempotent (required key), the server owns size, type and source, and the name is sanitised; refusals each show their own message in the attach panel; only http and https links render as links. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-B08 Attach a file to a page
- Capability: B, COL-002 Comment target contract
- Actors and permission: A person with UpdatePage on the page, whoever uploaded the file. Others who can view the page get 403 `auth.forbidden` (no attachment-specific code); no view access is NotFound; suspended member, suspended or closed Account and archived Workspace as UC-COL-B06.
- Preconditions: Fewer than 500 live attachments on the page.
- Input: As UC-COL-B06.
- Output: An Attachment on the page that an image or file block references by id.
- Main flow: 1. Editor inserts an image or file. 2. POST /pages/{id}/attachments/files with Idempotency-Key. 3. Block references the id.
- No-op / rejection / concurrency / retry: As UC-COL-B06; an attachment id of another target is not found through page routes.
- UI states: As UC-COL-B06.
- Rules: Product Attachment authorization (page target); decision 10; spec DCREQ163, DCREQ164.
- Acceptance: Given a page editor, when they upload an image, then the block shows it; given a viewer, then 403 or NotFound.
- Evidence: BE POST /api/v1/pages/{pageId}/attachments/files (Collaboration.PageAttachments.UploadFile), backend/src/Notrelix.Application/Features/Collaboration/Attachments/Commands/UploadPageAttachment/UploadPageAttachment.cs · FE frontend/packages/product/docs/web/src/components/doc-page-screen.tsx (attachmentApi.upload); frontend/packages/product/docs/state/src/query/hooks/use-remember-page-attachment.ts · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/PageAttachmentTests.cs; backend/tests/Notrelix.API.Tests/Collaboration/PageAttachmentEndpointTests.cs (viewer cannot upload; another page's attachment not found); frontend/packages/product/docs/state/src/__tests__/attachment-uploads.unit.test.ts · Also `CollaborationAttachmentAppRoleTests` (app role over HTTP: item and page, owner, viewer, outsider, other account, suspended member, suspended and closed Account, archived Workspace, replay, cap, concurrent delete), `ApiTokenCollaborationAppRoleTests` (token scope matrix), `AttachmentLinkTests`, `AttachmentContentClassifierTests`, `AttachmentFileEndpointTests`, `PageAttachmentEndpointTests`; docs `media.component.test.tsx` · Real e2e none
- State: DONE — Page file upload proven over HTTP on the app role (same matrix as UC-COL-B06) and by the editor media component tests (progress, Retry, Remove, refused, drop, paste, viewer). Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-B09 Register a link on a page
- Capability: B, COL-002 Comment target contract
- Actors and permission: Anyone with UpdatePage on the page.
- Preconditions: As UC-COL-B08.
- Input: Filename, Url; the Idempotency-Key header is required; server-owned fields and name rule as UC-COL-B07.
- Output: A link Attachment on the page.
- Main flow: 1. An editor opens the Files tab of the page panel and adds a link (address, optional name). 2. POST /pages/{id}/attachments.
- No-op / rejection / concurrency / retry: As UC-COL-B07.
- UI states: pending, validation error (not http or https), over the cap, permission denied, offline with Try again, success.
- Rules: Product COL-010.
- Acceptance: Given a valid link, then it lists on the page.
- Evidence: BE POST /api/v1/pages/{pageId}/attachments (Collaboration.PageAttachments.Create), CreatePageAttachmentCommandHandler · FE docs state hooks · Design Final-Docs-2 · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/PageAttachmentTests.cs · Also `AttachmentLinkTests`, `CollaborationAttachmentAppRoleTests`; FE the Files tab in `doc-side-panel-surface.tsx` and `doc-files-panel-surface.tsx`, `use-create-page-link.ts`, `doc-files-panel.component.test.tsx`, `doc-page-attachments.component.test.tsx` · Real e2e none
- State: DONE — New: the page Files tab adds a link (key reused on retry, each refusal worded), shows it safely, and the server rules match UC-COL-B07. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-B10 List and open attachments of an item or page
- Capability: B, COL-002 Comment target contract
- Actors and permission: Anyone who can view the item (ViewBoard) or page (ViewPage).
- Preconditions: None.
- Input: Target id; for content, attachment id.
- Output: List of attachment metadata; content is streamed through the API after authorization; there is no public address and no durable signed URL.
- Main flow: 1. Caller opens Files. 2. GET .../attachments. 3. Caller opens one: GET .../attachments/{id}/content, forced download except safe inline images.
- No-op / rejection / concurrency / retry: An attachment of another target or Workspace: NotFound. A deleted, purged or missing attachment is a plain NotFound (no 410, no existence oracle). Reads stay open for a suspended or closed Account.
- UI states: loading, empty, success, permission denied, not found, error with Retry, failed download.
- Rules: Product COL-011, attachment target kinds; spec DCREQ165.
- Acceptance: Given a viewer, when they open an attachment, then bytes stream; given a user without access, then the same NotFound as a missing id.
- Evidence: BE GET /api/v1/board-items/{boardItemId}/attachments and /{attachmentId}/content (Collaboration.Attachments.Get, GetContent); GET /api/v1/pages/{pageId}/attachments and /{attachmentId}/content (Collaboration.PageAttachments.Get, GetContent) · FE frontend/packages/product/docs/state/src/query/hooks/use-attachment-content.ts; WM item sheet · Design WM-Sheet-Files · Tests backend/tests/Notrelix.API.Tests/Collaboration/PageAttachmentEndpointTests.cs, AttachmentFileEndpointTests.cs; backend/tests/Notrelix.Application.Tests/Features/Collaboration/AttachmentFileAuthorizationTests.cs (ListAttachments_NeedsViewer_AndNoAccessIsNotFound) · Also `CollaborationAttachmentAppRoleTests`, `ApiTokenCollaborationAppRoleTests`; FE WM `attachments-section-list` tests (loading, empty, error with Retry, permission denied, download notice), docs Files tab · Real e2e none
- State: DONE — Item and page lists and content proven over HTTP on the app role (same NotFound as a made-up id, reads open for suspended Accounts, deleted content NotFound); item sheet and the new page Files tab show loading, empty, error with Retry, permission denied and failed download. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-B11 Delete an attachment from an item
- Capability: B, COL-002 Comment target contract
- Actors and permission: Anyone with UpdateItem on the item.
- Preconditions: The attachment is live and belongs to the item.
- Input: Attachment id.
- Output: Soft delete; the stored object stays until the retention job purges it (UC-COL-F03).
- Main flow: 1. Caller removes a file. 2. DELETE /board-items/{id}/attachments/{attachmentId}.
- No-op / rejection / concurrency / retry: Unknown or other target: NotFound; no right: 403 `collaboration.attachment_editor_only`; a Viewer cannot delete even their own upload; a second delete is NotFound and changes nothing; two concurrent deletes give one 204 and one 404 (serialised by the target lock). Delete has no Idempotency-Key and no expected version, deliberately: it is a soft delete and a retry is harmless.
- UI states: destructive confirmation, success, permission denied.
- Rules: Product Attachment deletion; decision 10; spec DCREQ166.
- Acceptance: Given an editor, when they delete, then it leaves the list; given a viewer, then 403.
- Evidence: BE DELETE /api/v1/board-items/{boardItemId}/attachments/{attachmentId} (Collaboration.Attachments.Delete), DeleteAttachmentCommandHandler · FE frontend/packages/product/work-management/state/src/mutations/use-delete-card-file.ts (reads the file list again after a refusal); frontend/packages/product/work-management/web/src/components/card-popup/sections/attachments-section.tsx shows Delete only when canEdit and a refused delete sets the section's failure notice · Design WM-Sheet-Files · Tests backend/tests/Notrelix.Domain.Tests/Collaboration/Attachments/AttachmentTests.cs ; backend/tests/Notrelix.Application.Tests/Features/Collaboration/AttachmentDeleteAuthorizationTests.cs (editor including the Owner, read-only uploader 403, other member 403, no view access NotFound); frontend/packages/product/work-management/web/src/components/card-popup/sections/__tests__/attachments-section.component.test.tsx (Delete for an editor after confirmation, no options menu for a viewer) · Also `CollaborationAttachmentAppRoleTests` (viewer own-upload 403, second delete 404, concurrent double delete), `GovernanceResourcePermissionFlowTests` (item delete code), `attachments-section-delete` component tests · Real e2e none
- State: DONE — Delete is editor-only on item and page, a viewer cannot delete their own upload, a second delete is NotFound, and concurrent deletes give one success; the item sheet confirms, shows pending and failure, and does not carry a stale failure to the next file. Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-B12 Delete an attachment from a page
- Capability: B, COL-002 Comment target contract
- Actors and permission: Anyone with UpdatePage on the page.
- Preconditions: The attachment belongs to exactly this page.
- Input: Attachment id.
- Output: Soft delete; deleting a block does not delete the attachment.
- Main flow: DELETE /pages/{id}/attachments/{attachmentId}.
- No-op / rejection / concurrency / retry: As UC-COL-B11 (viewer cannot delete, second delete NotFound, concurrent deletes one 204 and one 404, no key or version by design).
- UI states: destructive confirmation, success, permission denied.
- Rules: Decision 10; product section 90.
- Acceptance: Given an editor, then the attachment is removed from the page list.
- Evidence: BE DELETE /api/v1/pages/{pageId}/attachments/{attachmentId} (Collaboration.PageAttachments.Delete), DeletePageAttachmentCommandHandler · FE frontend/packages/product/docs/state/src/query/hooks/use-delete-page-attachment.ts (createUseDeletePageAttachment); frontend/packages/product/docs/state/src/api/attachment.api.ts (remove); frontend/packages/product/docs/web/src/editor/media.tsx (Delete on a stored file, editors only; Remove on the block keeps the file); frontend/packages/product/docs/web/src/components/doc-page-screen.tsx (wires the host's remove) · Design Final-Docs-2 · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/PageAttachmentTests.cs ; backend/tests/Notrelix.Application.Tests/Features/Collaboration/AttachmentDeleteAuthorizationTests.cs ; frontend/packages/product/docs/web/src/editor/__tests__/media.component.test.tsx (Delete for an editor, none for a viewer) · Real e2e none · Confirmation: frontend/packages/product/docs/web/src/editor/media.tsx (FileContent, `confirming`), doc-page.copy.ts (media.file.deleteConfirm, delete, deleteKeep)
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`PageAttachmentTests` 16 passed, among them delete removes only an attachment of that page and the lock case; `AttachmentDeleteAuthorizationTests`; `GovernanceResourcePermissionFlowTests.DeletePageAttachment_ByAnEditor_Succeeds_AndByAViewerWhoUploadedIt_IsEditorOnly` on PostgreSQL). GAP closed (FE): Delete on a stored file removed it at once; the file row now asks in place ("Xoá {name} khỏi trang?" with Xoá and Giữ lại, vi and en, the Files tab's wording), both buttons are off while the delete runs, and a failure keeps the notice "Chưa xoá được tệp."; `media.component.test` (25 passed) covers keep, confirm and a viewer who sees no Delete. Design: no artboard draws the control; it reuses the drawn row and the Files tab's confirmation wording.

### UC-COL-B13 Follow a board item
- Capability: B, COL-002 Comment target contract
- Actors and permission: Anyone who can view the item's board (ViewBoard).
- Preconditions: The item is readable.
- Input: Item id; Idempotency-Key header.
- Output: A ResourceWatcher for the caller; following twice is one watcher; the person is told of status changes, comments and assignment (UC-COL-D05).
- Main flow: 1. Caller presses Follow on the item. 2. PUT /board-items/{id}/following.
- No-op / rejection / concurrency / retry: No access: NotFound. Replay: same result.
- UI states: success, optimistic toggle, permission denied.
- Rules: Product COL-016, Watchers; decision 78.1; spec DCREQ175, DCREQ177, DCREQ178.
- Acceptance: Given a reader, when they follow, then the item appears under Following in My work and they get follower notifications.
- Evidence: BE PUT /api/v1/board-items/{boardItemId}/following (Collaboration.Watchers.Follow), FollowBoardItemCommandHandler · FE frontend/packages/product/work-management/web/src/components/card-detail/use-item-sheet-extras.ts · Design Final-Detail · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/FollowBoardItemTests.cs; backend/tests/Notrelix.Domain.Tests/Collaboration/Watchers/ · Real e2e frontend/e2e/real/following.real.e2e.spec.ts
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`FollowBoardItemTests`, 5 passed; the unique index and watcher lock under concurrent calls in `ConcurrentCollaborationInsertIntegrationTests`). GAP closed: no rejection was proved through the real pipeline; `GovernanceResourcePermissionFlowTests.FollowBoardItem_TwiceIsOneFollow_ReadsBack_UnfollowEndsIt_AndAnOutsiderGetsTheSameNotFoundOnEveryRoute` (PostgreSQL, real pipeline) follows twice and finds one follower, and an outsider gets NotFound on follow, unfollow and read. FE PASS: the item actions menu draws Follow and Unfollow and sends the next state (`item-actions.interaction.component.test`, FUI[wm.watch:menu]); the host toggles through `useItemFollowing`. Design: the entry sits in the existing item actions menu; no separate artboard. The real e2e `following.real.e2e.spec.ts` exists and is not part of the DoD.

### UC-COL-B14 Unfollow a board item
- Capability: B, COL-002 Comment target contract
- Actors and permission: The follower.
- Preconditions: None.
- Input: Item id; Idempotency-Key.
- Output: The watcher is removed; no comment, access or notification history is touched; a repeat is a no-op.
- Main flow: DELETE /board-items/{id}/following.
- No-op / rejection / concurrency / retry: No access: NotFound.
- UI states: success, optimistic toggle.
- Rules: Product Unwatch (section 51); spec DCREQ177.
- Acceptance: Given a follower, when they unfollow, then no new follower notification arrives and old ones stay.
- Evidence: BE DELETE /api/v1/board-items/{boardItemId}/following (Collaboration.Watchers.Unfollow), UnfollowBoardItemCommandHandler · FE item sheet extras · Design Final-Detail · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/FollowBoardItemTests.cs · Real e2e frontend/e2e/real/following.real.e2e.spec.ts
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`FollowBoardItemTests`: unfollow removes only the caller's row, an unfollowed item changes nothing). GAP closed: `GovernanceResourcePermissionFlowTests.FollowBoardItem_TwiceIsOneFollow_ReadsBack_UnfollowEndsIt_AndAnOutsiderGetsTheSameNotFoundOnEveryRoute` (PostgreSQL, real pipeline) unfollows, repeats it as a no-op and shows an outsider the same NotFound. FE PASS (`item-actions.interaction.component.test`).

### UC-COL-B15 See whether I follow an item
- Capability: B, COL-002 Comment target contract
- Actors and permission: Anyone who can view the item.
- Preconditions: None.
- Input: Item id.
- Output: Whether the caller follows (and how many follow, if exposed).
- Main flow: GET /board-items/{id}/following.
- No-op / rejection / concurrency / retry: No access: NotFound.
- UI states: loading, success.
- Rules: Product COL-016.
- Acceptance: Given a follower, then the toggle shows on.
- Evidence: BE GET /api/v1/board-items/{boardItemId}/following (Collaboration.Watchers.GetFollowing), GetBoardItemFollowingQueryHandler · FE item sheet extras; My work Following list (WM) · Design Final-Detail · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/FollowBoardItemTests.cs · Real e2e frontend/e2e/real/following.real.e2e.spec.ts
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE GAP closed: the query had no test of its own; `GovernanceResourcePermissionFlowTests.FollowBoardItem_TwiceIsOneFollow_ReadsBack_UnfollowEndsIt_AndAnOutsiderGetsTheSameNotFoundOnEveryRoute` (PostgreSQL, real pipeline) reads back the caller's state and the followers (the owner who never followed sees off), and an outsider gets NotFound. FE PASS: the toggle state and My work's Following list read it (`useItemFollowing`, `item-actions.interaction.component.test`).

### UC-COL-B16 Follow automatically after creating or being assigned (a page: after commenting)
- Capability: B, COL-002 Comment target contract
- Actors and permission: System, acting for the person.
- Preconditions: A committed item fact.
- Input: board-item-created, member-assigned and comment-created facts.
- Output: The creator and the assignee become followers, once per message identity (decision 78.1); the explanation is the rule written on the item's follow toggle ("Whoever creates the card or is assigned to it follows it"). Commenting on an Item does not follow it (Lead decision L31); commenting on a page follows the page (UC-COL-B17).
- Main flow: Consumers BoardItemCreatedFollowConsumer, BoardItemMemberAssignedFollowConsumer and CommentCreatedFollowConsumer call ItemFollowerNotifier.
- No-op / rejection / concurrency / retry: A redelivered fact adds nothing.
- UI states: Following state visible on the toggle with the rule as its hint.
- Rules: Product COL-016 and Automatic watching (rule must be explicit); decision 78.1.
- Acceptance: Given an assignment, then the assignee follows the item without pressing Follow.
- Evidence: BE backend/src/Notrelix.Infrastructure/Messaging/Consumers/Collaboration/ItemFollowerConsumers.cs, ItemFollowerNotifier.cs · FE none beyond the toggle · Design none · Tests backend/tests/Notrelix.Infrastructure.Tests/Messaging/Consumers/ItemActivityConsumersTests.cs (activity); follow consumers covered by e2e · Real e2e frontend/e2e/real/follow-notifications.real.e2e.spec.ts · Tests (2026-12-06) backend/tests/Notrelix.Infrastructure.Tests/Messaging/Consumers/ItemFollowConsumersTests.cs
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE GAP closed: the follow consumers had only e2e cover; `ItemFollowConsumersTests` (3 passed) proves the creator follows once on a redelivery, a creation with no actor follows nobody, the assignee follows once and is told unless they assigned themselves; the real outbox chain `ItemFollowerNotificationRuntimeChainIntegrationTests.AnAssignmentMakesTheAssigneeFollowAndNotifiesOnceEvenWhenRedelivered` was already on PostgreSQL. FE PASS: the toggle's hint states the rule in vi and en, "Whoever creates the card or is assigned to it follows it" (`item-actions.interaction.component.test`, FUI[wm.watch:menu]), so no per-person reason is stored. GAP closed by decision (Lead decision L31, 2026-12-06): owner decision 78.1 names the creator and the assignee, so commenting on an Item does not follow it; the title said "commenting" for pages only and now says so. The rule is written in section 50 of the product document.

### UC-COL-B17 Follow a page (enterprise baseline)
- Capability: B, COL-002 Comment target contract
- Actors and permission: Anyone who can view the page.
- Preconditions: The page is readable.
- Input: Page id; Idempotency-Key.
- Output: A ResourceWatcher on the page; the person is told of new page comments (UC-COL-D12).
- Main flow: PUT and DELETE /pages/{id}/following; GET to read.
- No-op / rejection / concurrency / retry: No access: NotFound.
- UI states: success, optimistic toggle, permission denied.
- Rules: Product COL-016; Lead decision L7; Notion and Asana let people follow pages and tasks.
- Acceptance: Given a page reader, when they follow, then a later page comment notifies them.
- Evidence: BE backend/src/Notrelix.Application/Features/Collaboration/Watchers/Commands/FollowPage/FollowPage.cs, UnfollowPage/UnfollowPage.cs, Queries/GetPageFollowing/GetPageFollowing.cs, backend/src/Notrelix.API/Endpoints/Collaboration/Watchers/MapPageWatcherEndpoints.cs, CommentThreadNotifier.EnsureFollowingPageAsync (auto-follow) · FE frontend/packages/product/docs/state/src/api/page-following.api.ts, use-page-following.ts, doc-page-bar-surface.tsx (Follow toggle) · Design none · Tests GovernanceResourcePermissionFlowTests.FollowPage_TwiceIsOneFollow_UnfollowEndsIt_AndADeniedPageIsRefused; ItemFollowerNotificationRuntimeChainIntegrationTests.APageCommentTellsTheFollowersWhoCanOpenThePage_AndTheCommenterFollowsIt; page-following.unit.test.ts; doc-page-surfaces.interaction.component.test.tsx (toggle) · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`GovernanceResourcePermissionFlowTests.FollowPage_TwiceIsOneFollow_UnfollowEndsIt_AndADeniedPageIsRefused` and `ItemFollowerNotificationRuntimeChainIntegrationTests.APageCommentTellsTheFollowersWhoCanOpenThePage_AndTheCommenterFollowsIt`, both on PostgreSQL). The engine answers an explicit ViewPage deny with Forbidden, not NotFound; that is the engine's rule for every page route and is kept. FE PASS (`page-following.unit`, `doc-page-surfaces.interaction`: Follow toggle in the page bar). Design: no artboard draws the toggle; it is the bar's existing control.

### UC-COL-B18 Add a new collaboration target kind
- Capability: B, COL-002 Comment target contract
- Actors and permission: A team that owns a resource kind (system change, not an end-user flow).
- Preconditions: The owner context states scope, authorization, deep link, deletion behaviour and realtime scope.
- Input: Resource kind string, owner context, permissions.
- Output: The kind is accepted by comments, attachments, watchers and activity routes only after the contract is reviewed.
- Main flow: 1. Owner writes the target contract. 2. Collaboration adds factories and routes. 3. Governance maps permissions. 4. Tests cover scope and revocation.
- No-op / rejection / concurrency / retry: An unregistered kind is refused; a naked id is never trusted.
- UI states: not applicable.
- Rules: Product COL-001, COL-021; spec DCREQ041.
- Acceptance: Given a new kind without a contract, then no route accepts it.
- Evidence: BE backend/src/Notrelix.Application/Features/Collaboration/Comments/.. ResourceKind factories (CreateCommentCommand.ForBoardItem, ForPage); AttachmentTargets; ResourceLocator (unknown kinds resolve to null, so every route fails closed) · FE none · Design none · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/ResourceKindFactoriesTests.cs; backend/tests/Notrelix.Architecture.Tests/Contracts/CollaborationReadBoundaryArchitectureTests.cs; backend/tests/Notrelix.Infrastructure.Tests/Services/ResourceLocatorUnknownKindTests.cs · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`ResourceLocatorUnknownKindTests`: an unregistered kind resolves to nothing even for an existing id, so every route fails closed; `ResourceKindFactoriesTests`; the Architecture tests, 689 passed, including `CollaborationReadBoundaryArchitectureTests`). The use case is a system change, not a flow: Lead decision L29 (2026-11-29) fixes the kinds (board item, page) and makes a new kind a code change with its contract and a locator test, so no registry is built. No UI.

### Capability C: COL-003 Comment authorization

### UC-COL-C01 Author-only edit and delete of a comment
- Capability: C, COL-003 Comment authorization
- Actors and permission: The comment's author (Lead decision L1).
- Preconditions: The caller can still view the target.
- Input: Comment id.
- Output: Edit and delete succeed only for the author; another person gets 403 (target readable) or NotFound (target not readable).
- Main flow: 1. Application loads the comment. 2. Handler compares CreatedBy to the caller before calling the Domain. 3. Pipeline authorization stays on the target (CreateComment level).
- No-op / rejection / concurrency / retry: Not the author: 403 with a stable problem code. Comment of another Workspace: NotFound.
- UI states: Edit and Delete actions shown only to the author; permission denied toast if raced.
- Rules: Product Author versus moderator (section 72), COL-003 of the team spec; spec DCREQ045, DCREQ052; decision 20 (UI offers delete only to the author, the backend still authorizes).
- Acceptance: Given Member A's comment, when Member B sends PATCH or DELETE, then 403 and the comment is unchanged. Given A, then both succeed.
- Evidence: BE UpdateCommentCommandHandler and DeleteCommentCommandHandler call CommentAccessRules.RequireAuthorAsync (CreatedBy against the caller; view access to the target through CommentTargetAccess); pipeline gate is ViewBoard on the comment · FE frontend/packages/product/work-management/web (comment actions: frontend/packages/product/work-management/web/src/components/item-page/item-page-activity.tsx and card-detail/task-updates-tab.tsx (canChangeOwnComment: Edit and Delete only to the author, from the viewer's user id); item-page/collaboration-refusal.ts maps the 403 codes and 404 to words (en, vi); the update and delete hooks read the list again after a refusal (no optimistic write)); docs panel shows delete to the author only · Design WM-Comments · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/CommentAuthorizationTests.cs; backend/tests/Notrelix.Integration.Tests/Governance/GovernanceResourcePermissionFlowTests.cs (UpdateComment_On*); frontend/packages/product/work-management/web/src/components/comment-thread/__tests__/comment-thread.component.test.tsx (editor sees actions on own comment only); item-page/__tests__/collaboration-refusal.unit.test.ts · Real e2e frontend/e2e/real/comment-author-actions.real.e2e.spec.ts (written, not run)
- State: DONE — non-author edit 403 and the UI offers Edit only to the author (comment-author-actions, 1 passed). Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow.

### UC-COL-C02 Moderator removes another person's comment
- Capability: C, COL-003 Comment authorization
- Actors and permission: A moderator of the comment's target (owner decision 2026-12-06): the workspace Owner and Admin, and the Manager of the board (for a comment on one of its items) or the page the comment belongs to. A Member, Commenter, Viewer or Guest does not hold it, a board Manager holds it on their own board only, and a person of another tenant gets the answer for a missing comment. A moderator needs view access to the target, as every comment change does.
- Preconditions: The comment is live.
- Input: Comment id and the version the reader saw.
- Output: Comment deleted with the moderator as actor; the author is not notified; an audit fact `ModerateDeleteComment` names the moderator (actor) and the original author, and never the comment text.
- Main flow: The reader's comment list says per comment whether Delete is theirs (`canDelete`); Delete asks for a confirmation, then `DELETE /api/v1/comments/{id}`; a toast offers Undo (UC-COL-F07).
- No-op / rejection / concurrency / retry: Not a moderator: 403 with the stable code `collaboration.comment_author_only`; no view of the target: 404, the same as a missing comment; stale version: 412.
- UI states: destructive confirmation (no reason field: the decision names none), undo toast, Delete hidden for people who may not moderate.
- Rules: Product Author versus moderator, section 106 (Governance owns moderation policy), COL-003 team capability; owner decision 2026-12-06 (authorization widening), superseding the author-only rule of Lead decision L1 for moderators only. Edit stays with the author alone.
- Acceptance: Given a moderator, when they delete another member's comment, then it disappears, the Domain records the moderator as the actor and the audit fact names the author; a Member is refused.
- Evidence: BE `Comments/Services/CommentTargetAccess.cs` (`Moderate`: Owner and Admin by workspace role, board Manager by `ManageBoard`, page Manager by `ManagePagePermission`, a Guest never), `CommentAccessRules.RequireAuthorOrModeratorAsync`, `DeleteCommentCommand`, `CommentModerationAudit`, `CommentDto.CanDelete` · FE docs comment panel (Delete for `canDelete`, with the confirmation) and the card popup comment (`canDelete` from the server beside the board-manager capability) · Design none (the card and page comment surfaces) · Tests Application `CommentAuthorizationTests` and `CommentTargetAccessModeratorTests` (41 together: roles, audit actor and author, no fact for the author's own delete or a refusal), Integration `CommentModeratorAppRoleTests` (10 on real PostgreSQL through the production host: a Member, a Guest and another tenant refused, a board Manager on their own board only, a page Manager on their page only, Owner and Admin, the audit row, `canDelete` per reader), frontend `doc-public-link.interaction.component.test.tsx` (Delete for a moderator after a confirmation, hidden otherwise), `comments-column.component.test.tsx` · Real e2e none
- State: DONE — owner decision (2026-12-06, authorization widening): the workspace Owner and Admin and the Manager of the board or page that the comment belongs to may delete another person's comment; Members, Commenters, Viewers and Guests may not. Lead decisions in this build: a moderator still needs view access to the target (an Admin who cannot see a private board cannot reach its comments); a Guest never moderates even with a Manager grant; no reason is asked. Proof, failing-first: reverting the role rule and the page mapping fails the page-Manager, Owner/Admin and `canDelete` tests; removing the audit call fails the audit assertions.


### UC-COL-C03 Viewer reads comments but cannot write
- Capability: C, COL-003 Comment authorization
- Actors and permission: Viewer level on the target (ViewBoard or ViewPage only).
- Preconditions: None.
- Input: Any write request.
- Output: Reads succeed; comment, reply, react, attach and resolve refuse with 403.
- Main flow: Pipeline compares the required rank (Commenter for CreateComment, Editor for UpdateItem and UpdatePage) with the caller's effective level.
- No-op / rejection / concurrency / retry: 403; NotFound when the target is not visible.
- UI states: read-only: composer hidden, chips visible with who reacted.
- Rules: Product Target authorization (section 71); decision 59; spec DCREQ044, DCREQ192.
- Acceptance: Given a Viewer, then the composer and reaction picker are absent, and each write API call returns 403.
- Evidence: BE Governance AccessPolicyEngine (CreateComment rank), Collaboration command Action declarations · FE resource-comments-surface.tsx read-only state · Design WM-Comments · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/CreateCommentTargetPolicyMatrixTests.cs (BoardItem_ObserverBoardRole_IsForbiddenFromCommenting, Page_ViewerGrant_OnRestrictedAudience_IsForbiddenFromCommenting); backend/tests/Notrelix.Application.Tests/Features/Collaboration/CommentAuthorizationTests.cs (PlainCommenter_IsForbiddenFromResolvingOrReopening); frontend/e2e/mock/comment-replies-reactions.mock.e2e.spec.ts (viewer case); frontend/e2e/mock/work-management-roles.mock.e2e.spec.ts · Real e2e none
- State: DONE — a Viewer grant on a board and on a page reads comments and gets 403 on comment, reply, resolve and react; nothing stored; page panel shows the read-only note and no field. Real e2e frontend/e2e/real/comment-rejections.real.e2e.spec.ts (3 passed, 2026-11-15).

### UC-COL-C04 Guest collaborates only where explicitly shared
- Capability: C, COL-003 Comment authorization
- Actors and permission: A Guest with explicit access to the item or page.
- Preconditions: Guest has a resource permission on the target.
- Input: Comment or read request.
- Output: A Guest without explicit access gets NotFound; with access they read the target and a comment is Forbidden (GOV-030, L26).
- Main flow: AccessPolicyEngine: guest without explicit resource permission is NotFound for CreateComment on items.
- No-op / rejection / concurrency / retry: NotFound (never 403) so existence is not revealed.
- UI states: as C03.
- Rules: Product Target authorization; [governance.md](../../product/governance.md) guests and sharing; spec DCREQ044.
- Acceptance: Given a Guest without access, then NotFound; given shared access, then they read and a comment is Forbidden.
- Evidence: BE backend/src/Notrelix.Application/Features/Governance/Authorization/AccessPolicyEngine.cs (CreateComment branch); Guest cap, GOV-030 (docs/product/governance.md) · FE none specific · Design none · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/CreateCommentTargetPolicyMatrixTests.cs (Page_Guest_WithExplicitResourcePermission_IsForbidden_GOV030, Page_Guest_WithoutExplicitAccess_IsNotFound); frontend/e2e/real/guest-permission.real.e2e.spec.ts · Real e2e frontend/e2e/real/guest-permission.real.e2e.spec.ts (guest sees shared page only)
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`CreateCommentTargetPolicyMatrixTests`, the Guest cases for items and pages; `GovernanceResourcePermissionFlowTests.CreateComment_OnBoardItem_Guest_WithoutExplicitAccess_IsDenied` and `..._WithResourcePermission_IsDenied_GuestsAreViewOnly` on PostgreSQL). GAP closed: the page branch had no PostgreSQL proof and reading as a Guest was untested; `GovernanceResourcePermissionFlowTests.CreateComment_OnPage_Guest_WithoutExplicitAccess_IsNotFound_AndWithAGrant_IsForbidden_GuestsNeverComment` (NotFound without a grant, Forbidden with a Commenter grant, nothing stored) and `AGuestWithAGrant_ReadsTheCommentsOfTheSharedPage_ButCannotReactOrReply` (NotFound before the grant, the comments listed after it, Forbidden on reaction and reply, no reaction stored) now prove the rejections on the real pipeline. FE PASS: a Guest's level is capped at Viewer, so the composer and the reaction picker are not drawn (the read-only state of UC-COL-C03, `comment-replies-reactions.mock.e2e.spec.ts` viewer case). Nothing was widened.

### UC-COL-C05 Identical NotFound across tenants and targets
- Capability: C, COL-003 Comment authorization
- Actors and permission: Any caller.
- Preconditions: None.
- Input: A comment, attachment, reaction or watcher id or target id from another Workspace or Account, or an id that does not exist.
- Output: The same 404 body in both cases; no data from the other tenant; RLS blocks reads even if the Application check slipped.
- Main flow: Target authorization locates the resource; the handler filters by the request's Workspace.
- No-op / rejection / concurrency / retry: Never 403 for a foreign tenant.
- UI states: permission denied or not found page.
- Rules: Product COL-001, COL-022, Cross-Workspace target; spec DCREQ042, DCREQ047.
- Acceptance: Given an id of another Workspace, then the response equals the response for a random GUID.
- Evidence: BE Governance pipeline; ResourceLocator (collaboration.comment, collaboration.attachment); RLS policies · FE none · Design Final-States · Tests backend/tests/Notrelix.Integration.Tests/Integration/TenantIsolationTests.cs, CrossTenantIsolationTests.cs, RlsRuntimeEnforcementTests.cs; backend/tests/Notrelix.Domain.Tests/Collaboration/*/*WorkspaceScopeTests.cs; backend/tests/Notrelix.Integration.Tests/Rls/CollaborationNonMemberNotFoundTests.cs · Real e2e frontend/e2e/real/workspace-isolation.real.e2e.spec.ts (not collaboration specific)
- State: DONE — outsider with no membership gets the identical 404 as for a made-up id on item comment create, edit, resolve, delete and on page comment create. Real e2e frontend/e2e/real/comment-lifecycle.real.e2e.spec.ts (2 passed on the real stack, 2026-11-14). design-fidelity-card-popup-comments (1440, light and dark, with axe; 17 passed, the loading-skeleton case is timing-flaky under load and fails the same on the commit before). frontend/e2e/mock/comment-touch-targets.mock.e2e.spec.ts (390 px: each action hit in a 44 px band; the glyph and layout stay as drawn). Screenshot review 2026-11-14 at 1024 and 390, light and dark, Vietnamese: no overflow.

### UC-COL-C06 Upload refused by file policy
- Capability: C, COL-003 Comment authorization
- Actors and permission: A person allowed to upload (UC-COL-B06, B08).
- Preconditions: None.
- Input: A file that is too big, has a blocked extension or executable content, or a mismatched type.
- Output: Nothing stored; a clear problem (413, 415, 409); the declared Content-Type is never trusted.
- Main flow: The upload handler reads the first 512 bytes, classifies, applies the blocked list and the size cap while streaming.
- No-op / rejection / concurrency / retry: 413 over size; 415 blocked type; 409 attachment limit.
- UI states: validation error with the reason and the limit, failed upload row with retry.
- Rules: Product COL-010, Attachment authorization (file policy); spec DCREQ162, DCREQ164.
- Acceptance: Given an .exe renamed .pdf, then 415; given a 101 MB file, then 413 and no object remains.
- Evidence: BE UploadBoardItemAttachment and UploadPageAttachment handlers, AttachmentContentClassifier, AttachmentUploadOptions (Collaboration:Attachments) · FE upload client (frontend/packages/foundation/contracts/src/client) · Design WM-Sheet-Files · Tests backend/tests/Notrelix.API.Tests/ProblemDetails/AttachmentProblemDetailsTests.cs; backend/tests/Notrelix.Application.Tests/Features/Collaboration/AttachmentFileAuthorizationTests.cs · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS for items (`UploadBoardItemAttachmentTests`: an .exe or a MZ or shebang signature under any name is 415 with no object, over the cap is 413 with no row, the declared Content-Type is never trusted; `AttachmentContentClassifierTests`; `AttachmentProblemDetailsTests` maps 413, 415 and 409). GAP closed: the page route had only the extension case; `PageAttachmentTests.Upload_ExecutableByExtensionOrSignature_IsRefusedOnAPage_WithNoObject` (an .exe, a PDF carrying an MZ header, a .txt with a shebang) and `Upload_LargerThanTheCap_IsRefusedOnAPage_WithNoRowAndNoObject` (16 passed). FE PASS: `refuseItemFile` and `refusePageFile` refuse an empty, too large or blocked file before it is sent, and the file row names the server's 413 and 415 (`item-file-rules.unit`, `item-file-upload.unit`, `media.component.test`).

### Capability D: COL-004 Comment activity/events

### UC-COL-D01 Read an item's activity history
- Capability: D, COL-004 Comment activity/events
- Actors and permission: Anyone with ViewBoard on the item.
- Preconditions: The item exists.
- Input: page (default 1), pageSize (default 20, max 100).
- Output: A typed page, newest first: stable type (work.item-*), actor name and avatar resolved at read time, English fallback phrase and a language-neutral change. Sensitive and long fields record that they changed, never the value.
- Main flow: 1. Caller opens the History tab. 2. GET /board-items/{id}/activity. 3. Reader returns rows for the Workspace and item.
- No-op / rejection / concurrency / retry: No access: NotFound. Unknown page: empty list.
- UI states: loading, empty, success, permission denied, load more.
- Rules: Product COL-019, COL-020 (Activity is not Audit); decision 56; spec DCREQ185 to DCREQ187.
- Acceptance: Given an item with edits, then the tab lists them newest first with the actor; given no access, then NotFound.
- Evidence: BE GET /api/v1/board-items/{boardItemId}/activity (Collaboration.Activity.GetResourceActivity), GetResourceActivityQueryHandler, ResourceActivityReader · FE frontend/packages/product/work-management/web/src/components/card-popup/comments/comments-column.tsx (EventEntry, the feed merged with comments; Show details for the diff), card-detail/activity-words.ts, state use-card-activity · Design Final-Detail, Final-T-Detail · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/GetResourceActivityTests.cs, ItemChangeWordsTests.cs; backend/tests/Notrelix.API.Tests/Contracts/ItemActivityContractOpenApiTests.cs; backend/tests/Notrelix.Infrastructure.Tests/CrossContext/WorkItemActivityFactsAdapterTests.cs; frontend comments-column.component.test.tsx ("item activity history": newest first among comments, failure with retry, loading), activity-words.unit.test.ts, activity-mapper.unit.test.ts, card-activity-page.unit.test.ts · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (GetResourceActivityTests; new `ResourceActivityReadIntegrationTests` on PostgreSQL through the real pipeline, 3 passed: a member reads the Item history newest first with the actor named, by page, and an unknown page is an empty list; a member without the Board, an outsider and another tenant get NotFound, the same as for a made-up id). FE PASS (`comments-column.component.test.tsx`, 18 passed: newest first among comments, failure with retry, loading, and the new empty and Show more cases). Permission denied is the popup's own gone and no-access state, not a feed state. Design PASS: Final-Detail is retired, so the popup column is held by `design-fidelity-card-popup-comments` and the history states by `card-popup-activity-states` (feed, loading, error with retry; 1440, 1024 and 390, light and dark, axe, 44 px targets): passed in all three worlds.

### UC-COL-D02 Item facts become activity rows
- Capability: D, COL-004 Comment activity/events
- Actors and permission: System (consumers).
- Preconditions: Work Management committed the fact through the outbox.
- Input: Item created, renamed, field changed, moved, moved to board, assigned, unassigned, label added or removed, archived, unarchived, deleted, restored, checklist events.
- Output: One append-only row per source event id; a redelivery adds nothing.
- Main flow: One consumer per fact, declared ordering not applicable, writes through ItemActivityRecorder.
- No-op / rejection / concurrency / retry: Duplicate event id: ignored.
- UI states: none (read in D01).
- Rules: Product COL-020; decision 56; spec DCREQ186, DCREQ190.
- Acceptance: Given a redelivered event, then one row exists.
- Evidence: BE backend/src/Notrelix.Infrastructure/Messaging/Consumers/Collaboration/ItemActivityConsumers.cs, ItemActivityRecorder.cs · FE none · Design none · Tests backend/tests/Notrelix.Infrastructure.Tests/Messaging/Consumers/ItemActivityConsumersTests.cs; the recorder's once-per-event rule on real Postgres in WorkChecklistIntegrationTests (checklist facts) and PageActivityChainIntegrationTests (page facts); backend/tests/Notrelix.Integration.Tests/Collaboration/ItemActivityChainIntegrationTests.cs (real Postgres outbox: created, renamed, moved to a group, dates, field changed, assigned, unassigned, label added and removed, archived, unarchived, deleted, restored, moved to a board; each staged once, one line each in order, group, field and board names read from Work Management, a second delivery adds nothing); BoardItemMemberUnassignmentTests · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: the checklist rename was the one fact not in a real-outbox chain; `WorkChecklistIntegrationTests.ChecklistMutations_BecomeItemHistoryLines_AndARedeliveryAddsNothing` now renames a checklist through the real handler and expects its line once with everything delivered twice (5 passed in the class). `ItemActivityChainIntegrationTests` (real Postgres outbox, every other kind, one line each in order, redelivery adds nothing) and `ItemActivityConsumersTests` passed. No UI of its own: the lines are read by D01. Events before release have no rows (decision 56).

### UC-COL-D03 A comment becomes a workspace activity row
- Capability: D, COL-004 Comment activity/events
- Actors and permission: System.
- Preconditions: comment-created fact.
- Input: CommentCreatedIntegrationEvent.
- Output: A WorkspaceActivityLog row "collab.comment-created" keyed by the event id; shown in the Workspace activity feed (owned by [workspaces.md](workspaces.md)).
- Main flow: CommentCreatedActivityConsumer.
- No-op / rejection / concurrency / retry: No workspace on the event: skipped.
- UI states: Workspace activity feed.
- Rules: Product COL-020; spec DCREQ186.
- Acceptance: Given a comment, then one activity row exists even after redelivery.
- Evidence: BE backend/src/Notrelix.Infrastructure/Messaging/Consumers/Collaboration/ActivityProjectionConsumers.cs (CommentCreatedActivityConsumer, MentionCreatedActivityConsumer, WorkspaceMemberAddedActivityConsumer, BoardCreatedActivityConsumer) · FE Workspace activity (Workspaces) · Design none · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/CommentActivityTests.cs (event key and parameters); the consumer runs under Docker only · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`CommentCreatedScopedTenantRuntimeChainIntegrationTests`, 2 passed: one row keyed by the outbox event, a redelivery adds none, written under the Workspace tenant; the row now carries the Item's Board as its resource). GAP closed: the workspace feed hid every Item comment because the row named only the Item; `CommentCreatedActivityConsumer` now reads the Board from Work Management's notification facts and `WorkspaceActivityScopes` resolves it, so `WorkspaceActivityIntegrationTests` (4 passed) shows the line to a member of a shared Board and hides it for a Private Board, and a row without a Board stays unresolved. The feed's old note that it returns no entries is stale: the Workspace feed is UC-WSP-N03, DONE. FE PASS: its words `collab.comment-created` ("commented" and "đã bình luận") are in the Home feed copy and tested under N03. A mention row still names no Board and stays out of the feed.

### UC-COL-D04 A mention becomes an Inbox notification
- Capability: D, COL-004 Comment activity/events
- Actors and permission: System; recipient is the mentioned person.
- Preconditions: mention-created fact; the person turned in-app mention on for the Workspace (default on); the thread is not muted.
- Input: MentionCreatedIntegrationEvent.
- Output: One NotificationItem and one recipient row, keyed mention-created:{mentionId}:{userId}; type mention; the self-mention is never created.
- Main flow: 1. Consumer reads the dedupe key. 2. Checks the in-app preference and the thread mute. 3. Creates the notification.
- No-op / rejection / concurrency / retry: Duplicate: no second notification. Preference off or muted: none, the Mention and activity stay.
- UI states: Inbox entry with excerpt and "needs reply".
- Rules: Product COL-008, COL-017, COL-018, COL-030, Preferences (producers); spec DCREQ156, DCREQ180 to DCREQ184.
- Acceptance: Given a mention, then one Inbox entry exists; given a redelivery, still one; given the preference off, none.
- Evidence: BE backend/src/Notrelix.Infrastructure/Messaging/Consumers/Collaboration/MentionCreatedNotificationConsumer.cs · FE frontend/packages/features/workspace/src/web/inbox/, frontend/apps/web/src/routes/workspaces/$workspaceId/inbox.tsx · Design Final-Inbox, Final-M-Inbox · Tests backend/tests/Notrelix.Integration.Tests/Collaboration/NotificationPreferencesIntegrationTests.cs; backend/tests/Notrelix.Application.Tests/Features/Collaboration/NotificationExcerptTests.cs · Real e2e frontend/e2e/real/inbox.real.e2e.spec.ts; `backend/tests/Notrelix.Infrastructure.Tests/Messaging/Consumers/MentionCreatedNotificationConsumerTests.cs`; Real e2e `frontend/e2e/real/collab-inbox-notifications.real.e2e.spec.ts`
- State: DONE — Backend: delivery re-checks view access (item via the Board audience, page via ViewPage) and drops a self-mention, a muted thread and an off preference; `MentionCreatedNotificationConsumerTests` (10 passed, 2026-11-15). Real stack 2026-11-15: `collab-inbox-notifications.real.e2e.spec.ts` 2 of 2 passed (a mention reaches the Inbox only while the in-app mention preference is on). The Inbox design line holds (design-fidelity-inbox mock spec, 2 passed).

### UC-COL-D05 Followers are told about changes
- Capability: D, COL-004 Comment activity/events
- Actors and permission: System; recipients are followers except the actor.
- Preconditions: A committed item fact (status changed, assigned, comment created) and a follower who left the in-app preference of the type on.
- Input: Item facts.
- Output: One in-app notification per follower, keyed by the message identity; the actor is skipped.
- Main flow: ItemFollowerNotifier.NotifyFollowersAsync after the follow rules ran (UC-COL-B16). A comment also marks the author's own earlier mentions as replied.
- No-op / rejection / concurrency / retry: Duplicate: none. Muted thread or preference off: none.
- UI states: Inbox entries.
- Rules: Product Audience fan-out, COL-017; decision 78.2; spec DCREQ184.
- Acceptance: Given a follower and a later comment by another member, then the follower has one Inbox entry.
- Evidence: BE ItemFollowerConsumers.cs (BoardItemStatusChangedFollowConsumer, CommentCreatedFollowConsumer, BoardItemMemberAssignedFollowConsumer), ItemFollowerNotifier.cs · FE frontend/packages/features/workspace/src/web/inbox/, frontend/apps/web/src/routes/workspaces/$workspaceId/inbox.tsx · Design Final-Inbox · Tests covered by e2e only · Real e2e frontend/e2e/real/follow-notifications.real.e2e.spec.ts; unit `backend/tests/Notrelix.Infrastructure.Tests/Messaging/Consumers/ItemFollowerNotifierFanOutTests.cs`, `ItemFollowerNotifierPreferenceTests.cs`, `ItemFollowConsumersTests.cs`; Real e2e `frontend/e2e/real/collab-inbox-notifications.real.e2e.spec.ts`
- State: DONE — Backend: fan-out skips the actor, a muter and a person who lost the Board; redelivery adds nothing; `ItemFollowerNotifierFanOutTests` (4 passed) and `ItemFollowerNotifierPreferenceTests` (3 passed), 2026-11-15. Real stack 2026-11-15: `collab-inbox-notifications.real.e2e.spec.ts` 2 of 2 passed (an assignee follower gets one entry per comment, none while the thread is muted, and the Following tab draws it). The Inbox design line holds (design-fidelity-inbox mock spec, 2 passed).

### UC-COL-D06 Approval requested and decided notify the right person
- Capability: D, COL-004 Comment activity/events
- Actors and permission: System; the approver, then the requester.
- Preconditions: Work Management approval facts.
- Input: ApprovalRequested and ApprovalDecided events.
- Output: An approval.requested notification to each named approver and a decision notification to the requester; the Inbox entry carries the request status.
- Main flow: ApprovalRequestedNotificationConsumer, ApprovalDecidedNotificationConsumer. Approval rules belong to [work-management.md](work-management.md).
- No-op / rejection / concurrency / retry: Duplicate: none.
- UI states: Inbox entry with approve and reject actions while pending.
- Rules: Product COL-017; decision 78.2.
- Acceptance: Given a request, then the approver sees one entry; after the decision, the requester is told.
- Evidence: BE backend/src/Notrelix.Infrastructure/Messaging/Consumers/Collaboration/ApprovalNotificationConsumers.cs · FE frontend/packages/features/workspace/src/web/inbox/, frontend/apps/web/src/routes/workspaces/$workspaceId/inbox.tsx · Design WM-Approval, Final-Inbox · Tests covered by e2e · Real e2e frontend/e2e/real/approvals.real.e2e.spec.ts
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS, now through the real outbox and consumers, `ItemFollowerNotificationRuntimeChainIntegrationTests.AnApprovalRequestTellsTheApprover_AndTheDecisionTheRequester_OnceEvenWhenRedelivered` (passed): the approver has one entry, the requester is not asked, the decision gives the requester one entry, the decider none, a redelivery adds nothing; the approval in-app preference is read by the notifier (UC-COL-G12). FE PASS: `inbox-view.unit.test.ts` (approver may decide while pending, none once decided, the requester told with the approver's words) and the new `workspace-inbox.approval.component.test.tsx` (3 passed: Approve and Request changes call the host with that entry, both held while the write runs, inert with a reason when the host has no write). Design PASS: `design-fidelity-inbox`, `design-fidelity-inbox-states` and `design-fidelity-approval` pass.

### UC-COL-D07 Due-soon notification
- Capability: D, COL-004 Comment activity/events
- Actors and permission: System (daily job); recipients are the item's followers and assignees.
- Preconditions: Item due within 24 hours (decision 78.2).
- Input: The daily due-date job.
- Output: One notification per person per item per day, keyed by a deduplication scope.
- Main flow: The job names its own dedupe scope and calls the notifier.
- No-op / rejection / concurrency / retry: Duplicate: none.
- UI states: Inbox entry.
- Rules: Decision 78.2; product COL-017.
- Acceptance: Given an item due tomorrow, then followers get one entry; a second run adds none.
- Evidence: BE backend/src/Notrelix.Infrastructure/Messaging/Consumers/Collaboration/ItemFollowerNotifier.cs (deduplicationScope overload); the daily pass lives in Work Management · FE frontend/packages/features/workspace/src/web/inbox/inbox-list.tsx · Tests backend/tests/Notrelix.Integration.Tests/Collaboration/DueDateNotificationsIntegrationTests.cs (one entry each, a second pass adds none, muted or off skipped, unseen board skipped; Docker, CI) · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE was read, not run; now `DueDateNotificationsIntegrationTests` ran and passed (4: assignees of items due tomorrow or overdue get one entry each and a second pass adds none; a member who muted the item or turned the preference off is skipped; nobody who cannot see the Board is told; the options default to an hourly batched pass). FE PASS: `inbox-view.unit.test.ts` draws a due reminder as an Inbox row; the Inbox shell holds `design-fidelity-inbox` and `design-fidelity-inbox-states`.

### UC-COL-D08 Nudge an assignee
- Capability: D, COL-004 Comment activity/events
- Actors and permission: A person with view access, never to self (decision 35); Work Management owns the action.
- Preconditions: Item open, assignee other than the sender; at most once per item per sender per 24 hours.
- Input: Item id.
- Output: An Inbox notification to each assignee naming the sender.
- Main flow: Work Management raises the reminder fact; BoardItemOwnersRemindedNotificationConsumer delivers.
- No-op / rejection / concurrency / retry: Within 24 hours: explained, nothing sent.
- UI states: Inbox entry; toast on the sender's side.
- Rules: Decision 35; link [work-management.md](work-management.md).
- Acceptance: Given an assignee, when nudged, then one entry exists; a second press within 24 hours sends none.
- Evidence: BE ItemFollowerConsumers.cs (BoardItemOwnersRemindedNotificationConsumer); backend/tests/Notrelix.Infrastructure.Tests/Messaging/Consumers/BoardItemOwnersRemindedNotificationConsumerTests.cs (never-to-self filter) · FE WM My work (see Work Management file) · Design WM-Actions-Remind · Tests backend/tests/Notrelix.Application.Tests/Features/WorkManagement/BoardItems/RemindBoardItemOwnersTests.cs (24-hour limit) · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS, now through the real outbox and consumers, `ItemFollowerNotificationRuntimeChainIntegrationTests.ANudgeTellsEachAssignee_NeverTheSender_AndOnceWhenRedelivered` (passed: one entry for the assignee naming the sender, none for the sender even when listed, a redelivery adds none); `BoardItemOwnersRemindedNotificationConsumerTests` and `RemindBoardItemOwnersTests` (the 24-hour limit) passed. FE PASS: the Inbox row (`inbox-view.unit.test.ts`) and the sender's toast under Work Management; Design PASS: `design-fidelity-item-remind` (WM-Actions-Remind) and the Inbox specs pass.

### UC-COL-D09 Read a page's activity (enterprise baseline)
- Capability: D, COL-004 Comment activity/events
- Actors and permission: Anyone with ViewPage.
- Preconditions: None.
- Input: page, pageSize.
- Output: Typed activity for page created, renamed, restored, comment added, resolved.
- Main flow: GET /pages/{id}/activity (new).
- No-op / rejection / concurrency / retry: No access: NotFound.
- UI states: loading, empty, success, permission denied.
- Rules: Product Activity source (section 62); Notion and Confluence show page history of actions; spec DCREQ187 (query must be real or explicitly unsupported).
- Acceptance: Given a page with edits, then the panel lists them newest first.
- Evidence: BE GET /api/v1/pages/{pageId}/activity (GetPageActivityQueryHandler), PageActivityConsumers.cs (created, renamed, moved, trashed, restored; PageCommentedActivityConsumer and PageCommentResolvedActivityConsumer read comment.created and comment.resolved for page targets only, never the comment text) · FE docs doc-activity-panel-surface.tsx, doc-activity-mapping.ts (vi and en for every type) · Design none · Tests backend/tests/Notrelix.Integration.Tests/Collaboration/PageActivityChainIntegrationTests.cs (real Postgres: each fact staged once, one row each in order, a second delivery adds nothing); doc-activity-panel.component.test.tsx; doc-activity-mapping.unit.test.ts · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`PageActivityChainIntegrationTests`, real outbox, each fact once, a second delivery adds nothing; new `ResourceActivityReadIntegrationTests.APagesActivity_IsReadByAViewer_ForbiddenToADeniedMember_AndNotFoundForAnOutsiderAndAnotherTenant` passed: a viewer reads it newest first, a member the Page is denied to is forbidden, an outsider and another tenant get NotFound). FE PASS: `doc-activity-panel.component.test.tsx`, `doc-activity-mapping.unit.test.ts`. GAP closed: the Activity tab was half clipped behind the close button at 390 px and could not be pressed; the tab strip now scrolls and clears the button. Design: no artboard draws the tab, which sits in the Final-Docs-2 side panel; the new `doc-activity-states` mock spec checks feed, loading and error with Try again at 1440, 1024 and 390 px, light and dark, axe, 44 px retry. The mock backend now answers a fixed sample feed.

### UC-COL-D10 Publish comment, reaction and attachment facts for other contexts
- Capability: D, COL-004 Comment activity/events
- Actors and permission: System.
- Preconditions: A committed Collaboration change.
- Input: comment-updated, comment-deleted, comment-resolved, comment-reopened, reaction, attachment and watcher domain events.
- Output: Integration events with tenant identity and versioning so Automation, Integrations and Analytics can consume them; today only comment-created and mention-created are mapped.
- Main flow: CommentEventMapper maps domain to integration events through the outbox.
- No-op / rejection / concurrency / retry: Never carry notification templates or automation fields.
- UI states: none.
- Rules: Product Automation, Integrations (sections 102, 103); spec DCREQ055 to DCREQ058; team DCX-03 and DCX-04.
- Acceptance: Given a resolved comment, then a comment-resolved integration event exists once.
- Evidence: BE CommentEventMapper.cs (created, mention) and CollaborationFactEventMapper.cs (the seven others; the comment lifecycle domain events now carry their target, an older targetless one maps to nothing); contracts in backend/contracts/events/notrelix.events.json · FE none · Design none · Tests CommentEventMapperTests.cs; CollaborationFactEventMapperTests.cs; backend/tests/Notrelix.Integration.Tests/Collaboration/CollaborationFactsOutboxEvidenceTests.cs (real Postgres: each fact staged once with its change, no-op resolve and same-text edit stage nothing, account envelope kept); DocumentsCollaborationEventPinningArchitectureTests.cs · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`CollaborationFactsOutboxEvidenceTests` ran and passed: each fact staged once with its change, a no-op resolve and a same-text edit stage nothing, the account envelope kept; `CommentEventMapperTests`, `CollaborationFactEventMapperTests` and `DocumentsCollaborationEventPinningArchitectureTests` hold). The acceptance (a resolved comment gives one comment-resolved event) holds. No FE or design. Consumers of the seven newer kinds belong to Automation and Analytics, outside this use case.

### UC-COL-D11 A reply notifies the thread's author (enterprise baseline)
- Capability: D, COL-004 Comment activity/events
- Actors and permission: System; recipient is the author of the parent comment.
- Preconditions: A reply by someone else; recipient not muted.
- Input: comment-created with ParentCommentId.
- Output: One in-app notification of type watching to the parent's author and earlier participants (Lead decision L8).
- Main flow: A new consumer on comment-created reads the parent and participants.
- No-op / rejection / concurrency / retry: Self-reply: none; duplicate: none.
- UI states: Inbox entry "replied to your comment".
- Rules: Product Audience fan-out; Asana, Notion and Linear notify participants of a thread.
- Acceptance: Given Anna's comment and Ben's reply, then Anna has one entry.
- Evidence: BE backend/src/Notrelix.Infrastructure/Messaging/Consumers/Collaboration/CommentThreadNotifier.cs (ReplyRecipientsAsync), ItemFollowerConsumers.cs (CommentCreatedFollowConsumer), NotificationTypes.CommentRepliedProducedType (Watching) · FE apps/web/src/shell/workspace/work-feed-bridge.ts (`comment_reply`), inbox-view.ts, workspace-inbox.copy.ts (en, vi) · Design none · Tests ItemFollowerNotificationRuntimeChainIntegrationTests.AReplyTellsTheThreadsAuthorOnce_AndNotAgainAsAFollower (real Postgres, worker role, RLS); inbox-view.unit.test.ts · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`ItemFollowerNotificationRuntimeChainIntegrationTests.AReplyTellsTheThreadsAuthorOnce_AndNotAgainAsAFollower` passed on the worker role with RLS). FE PASS: `inbox-view.unit.test.ts` draws `collaboration.comment.replied` as a reply to a thread. Design: the entry uses the Final-Inbox row; `design-fidelity-inbox` passes. Note: the test waits up to 30 s per step and one run under load missed that once, then passed.

### UC-COL-D12 A page comment notifies page followers (enterprise baseline)
- Capability: D, COL-004 Comment activity/events
- Actors and permission: System; recipients are page followers and the page owner's mentions.
- Preconditions: UC-COL-B17 exists.
- Input: comment-created on a page.
- Output: One notification per follower with view access at delivery.
- Main flow: Consumer extended from CommentCreatedFollowConsumer, which returns early for non-item targets.
- No-op / rejection / concurrency / retry: As D05.
- UI states: Inbox entry naming the page.
- Rules: Product Notification source (section 55); Lead decision L7.
- Acceptance: Given a page follower, when another member comments, then they have one entry.
- Evidence: BE CommentCreatedFollowConsumer handles page targets; CommentThreadNotifier.NotifyOnPageAsync checks IPageViewAccess per recipient; NotificationFanOut.cs (shared writer: dedup by event and person, mutes, preferences) · FE Inbox names pages (GetWorkspaceInbox page titles); `documents.page.commented` draws as a followed comment · Design Final-Inbox · Tests ItemFollowerNotificationRuntimeChainIntegrationTests.APageCommentTellsTheFollowersWhoCanOpenThePage_AndTheCommenterFollowsIt; inbox-view.unit.test.ts · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: BE PASS (`ItemFollowerNotificationRuntimeChainIntegrationTests.APageCommentTellsTheFollowersWhoCanOpenThePage_AndTheCommenterFollowsIt` passed: a follower denied the page hears nothing, the author none). FE PASS: `inbox-view.unit.test.ts` draws `documents.page.commented` as a followed comment naming the page. Design: the Final-Inbox row; `design-fidelity-inbox` passes.

### UC-COL-D13 Email a notification (enterprise baseline)
- Capability: D, COL-004 Comment activity/events
- Actors and permission: System; recipient who left email on for the type.
- Preconditions: Preference email on (defaults on for assigned, mention, approval, invitation) and a delivery path exists.
- Input: A created notification.
- Output: One email per notification with its own delivery state; failure never removes the notification.
- Main flow: A Platform delivery consumer reads the recipient row and sends through the provider adapter.
- No-op / rejection / concurrency / retry: Provider failure: retried, dead-lettered; notification stays.
- UI states: Preference page already offers the email column.
- Rules: Product COL-018, Delivery channels (section 57), Preferences (no email path today); spec DCREQ182, DCREQ210.
- Acceptance: Given a mention with email on, then one email is sent; given a retry, still one.
- Evidence: BE `NotificationEmailService` (backend/src/Notrelix.Infrastructure/BackgroundJobs/NotificationEmailJob.cs), `NotificationEmailComposer`, `NotificationEmailMessage` on the shared email outbox · FE account notifications route (the email column, UC-COL-G12) · Design Col-Email-Notification (canvas) · Tests backend/tests/Notrelix.Integration.Tests/Collaboration/NotificationEmailIntegrationTests.cs; NotificationEmailMessageTests, NotificationEmailComposerTests · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: the catalog block was stale (it said no consumer read the email choice). BE PASS: `NotificationEmailService` (in `NotificationEmailJob.cs`) and `NotificationEmailComposer` queue one email per notification on the shared email outbox; `NotificationEmailIntegrationTests` ran and passed (a mention on a Doc is one email to the member, a Guest and a person who turned it off get none, a second pass adds none, every row is settled; the pending index is partial); `NotificationEmailMessageTests` and `NotificationEmailComposerTests` passed. Delivery, retry and dead-lettering of a failed send belong to the shared email outbox (Platform); the notification stays. UI: the preference page's email column is UC-COL-G12 and G13; the artboard is Col-Email-Notification on the canvas (the mail has no web screen).

### UC-COL-D14 Daily digest (enterprise baseline)
- Capability: D, COL-004 Comment activity/events
- Actors and permission: System; recipient who turned digest on.
- Preconditions: Digest type on, email path (D13).
- Input: Unread, undone notifications of the last day.
- Output: One digest email per person per Workspace per day.
- Main flow: Daily job.
- No-op / rejection / concurrency / retry: Nothing unread: no email.
- UI states: Preference row digest exists.
- Rules: Product Preferences (digest has no producer).
- Acceptance: Given 5 unread items, then one digest lists them.
- Evidence: BE `NotificationDigestService` (backend/src/Notrelix.Infrastructure/BackgroundJobs/NotificationEmailJob.cs), `NotificationDigestComposer`, `NotificationDigestMessage` (the digest window of the chat digest) · FE account notifications route (the digest row, UC-COL-G12) · Design Col-Email-Digest (canvas) · Tests backend/tests/Notrelix.Integration.Tests/Collaboration/NotificationDigestIntegrationTests.cs; NotificationDigestMessageTests · Real e2e none
- State: DONE — Closed 2026-12-06 under the 2026-11-19 DoD (no real e2e). Gap list, all closed: the catalog block was stale (it said no digest producer exists). BE PASS: `NotificationDigestService` (in `NotificationEmailJob.cs`) and `NotificationDigestComposer` queue one email per person and Workspace per 24-hour UTC window listing the unread non-chat entries, for people who turned the digest on; `NotificationDigestIntegrationTests` ran and passed (yesterday's unread are one digest, a repeated pass adds nothing, off and Guests get none); `NotificationDigestMessageTests` passed. UI: the digest row of the preference page is UC-COL-G12; the artboard is Col-Email-Digest on the canvas.

### Capability E: COL-005 Collaboration realtime

### UC-COL-E01 See new comments live on an open item or page
- Capability: E, COL-005 Collaboration realtime
- Actors and permission: Anyone with view access to the open target.
- Preconditions: Realtime connection authorized for the item or page scope.
- Input: Comment facts.
- Output: The list converges without reload; duplicates, out-of-order and gaps are safe because the client refetches.
- Main flow: A change mapper publishes RealtimeResourceChangedV1 for the item or page channel; the client patches or invalidates.
- No-op / rejection / concurrency / retry: After access is lost no more events arrive.
- UI states: live update, offline, reconnect, conflict free.
- Rules: Product COL-024, Realtime (sections 76 to 79); decision 59 (no push in the first cut); spec DCREQ059 to DCREQ065, DCREQ061.
- Acceptance: Given two members on one item, when one comments, then the other sees it within seconds without reload.
- Evidence: BE items: CreateComment, UpdateComment, DeleteComment, ResolveComment, ReopenComment, AddReaction, RemoveReaction and the attachment commands call IBoardRealtimeNotifier, so an item comment notifies its Board stream (a page comment notifies nothing) · FE work-management-realtime-adapter.ts invalidates the "cards" query family on a board frame, which holds cardComments; every item route sits under /boards/$boardId, so the open card is subscribed · Design BC-Realtime-1440 (board realtime only) · Tests none specific to comments · Real e2e none
- Evidence (pages, 2026-11-27): BE `PageRealtimeInterceptor` enrolls one `page.changed` fact per page when a save writes the page, one of its blocks or a comment whose target is `documents.page`; the gateway grants `page:<id>` only with ViewPage (`AuthorizePageRealtimeSubscriptionQuery`) · FE `watchDocumentChanges` subscribes `{ workspaceId, pageId }`; `useRefreshPageBlocks` rereads blocks, detail and comments · Tests `PageRealtimeInterceptorTests`, `MediatorRealtimeSubscriptionAuthorizerTests`, `NonMemberDisclosureTests` (page scope), `realtime-gateway.unit.test.ts`, `docs-collaboration.unit.test.ts`
- Closing proof (2026-12-06): `CommentBoardRealtimeTests` (an item comment announces on `board:Board:<id>` with change kind CreateComment, a page comment announces on no Board, a refused comment announces nothing, and the ten comment, reaction and attachment write handlers all take the Board notifier); `work-management-realtime-adapter.unit.test.ts` (a Board frame marks the open card's comments, files and activity stale and nothing of another workspace); the page side by `PageRealtimeInterceptorTests` and `MediatorRealtimeSubscriptionAuthorizerTests` as above.
- State: DONE — Two members on one item or one page converge without reload: an item comment stages a notify-only frame on its Board stream and a page comment on the page stream, the open card or page rereads over REST (where access is checked again), a duplicate or out-of-order frame only asks for the same reread, and after access is lost no frame arrives. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-E02 Inbox unread count updates live
- Capability: E, COL-005 Collaboration realtime
- Actors and permission: The recipient.
- Preconditions: Connected on the user's notification channel.
- Input: Notification created, read, done or snoozed.
- Output: The bell badge and the Inbox list refresh.
- Main flow: Publish to user:{id}:notifications after commit: the interceptor for new and tracked entries, the handler for ExecuteUpdate writes.
- No-op / rejection / concurrency / retry: Never delivers another person's entry.
- UI states: badge, list.
- Rules: Product COL-024; spec DCREQ061.
- Acceptance: Given a new mention, then the badge rises without reload.
- Evidence: BE backend/src/Notrelix.Infrastructure/Data/Interceptors/InboxRealtimeInterceptor.cs enrolls one InboxRealtime.Changed fact (inbox.changed, contract inbox.changed.v1, payload workspaceId) per recipient and Workspace whenever a NotificationRecipientRecord is added or changed; it runs ahead of DomainEventInterceptor, so the fact is written to the outbox in the same transaction as the entry and covers every producer (mention, followed item, form response, chat handoff, board transfer) · Contract artifacts/contracts/realtime.v1.json user/{userId} InboxChanged · FE apps/web/src/realtime/inbox-realtime-adapter.ts invalidates the account Inbox summary (badges) and, for the open Workspace, its Inbox lists; registered in providers/realtime-lifecycle.tsx on the per-user subscription · Design Final-Inbox · Tests backend/tests/Notrelix.Infrastructure.Tests/Data/InboxRealtimeInterceptorTests.cs (one frame per recipient on their own stream, one per person and Workspace, a tracked change announces, nothing without entries); apps/web/src/realtime/__tests__/inbox-realtime-adapter.unit.test.ts (only inbox.changed, badge plus open list, another Workspace refreshes only the badge, no person no work) · Real e2e none
- Closing proof (2026-12-06): `InboxStateRealtimeTests` (Application: each of the five writes announces on `user:notifications:<caller>` with the Workspace in the payload when a row changed and nothing when none did; read-all announces once and only when something was marked); `CollaborationLifecycleRealtimeAppRoleTests.InboxReadDoneSnoozeAndReopen_EachStageOneFrameOnTheCallersStream_AndARepeatStagesNone` (PostgreSQL, application role, real pipeline: read, done, reopen and snooze each stage one frame in the outbox, a repeated read stages none); the earlier `InboxRealtimeInterceptorTests` and `inbox-realtime-adapter.unit.test.ts` still hold.
- State: DONE — The bell badge and the Inbox list refresh on the recipient's own stream for a new entry (the interceptor, every producer) and for read, unread, done, reopen, snooze and read-all (each handler stages one `inbox.changed` fact in the request's transaction, only when a row changed), so the person's other tabs no longer wait for their next read. A frame never reaches anyone but its recipient. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-E03 See who else is viewing a page (presence)
- Capability: E, COL-005 Collaboration realtime
- Actors and permission: Anyone with view access to the page; shown to others with view access.
- Preconditions: Authorized join of the target's presence channel.
- Input: Join, heartbeat every 20 seconds, leave (Lead decision L16).
- Output: A list of avatars; entries expire after 45 seconds without a heartbeat; nothing is stored as content or authority.
- Main flow: 1. Client joins after the page or item loads. 2. Gateway tracks connection ids per user and target. 3. Changes are broadcast within the Workspace and target scope.
- No-op / rejection / concurrency / retry: No access: join refused. Duplicate connections of one user count once.
- UI states: avatar stack, away, offline, reconnect.
- Rules: Product COL-012, COL-013, Presence scope, status and cleanup; spec DCREQ167 to DCREQ170; decision 19 (auto-snapshot waits for this signal).
- Acceptance: Given two members on a page, then each sees the other; given one closes the tab, then the avatar is gone within 45 seconds; presence never grants access.
- Evidence: BE `RealtimeConnection` carries presence (not typing) on page subscriptions over the ephemeral bus, in gateway memory (L16: no table); a page subscription is authorized by ViewPage; leaving the page announces offline to its other readers at once, a silent person expires after the TTL; the Domain PresenceSession class is not used · FE `RealtimeTransport.subscribePagePresence`; `useDocPresence` reports online, idle after a minute or a hidden tab, a heartbeat every 30 s, and lists the others; the docs toolbar shows them · Design docs toolbar collaborators · Tests `RealtimeTypingPresenceTests` (page presence reaches page readers, closing announces offline, no typing on a page, never reaches a chat channel), `realtime-ephemeral.unit.test.ts` (page presence routing, stop on leave), `use-doc-presence.component.test.tsx` · Real e2e none
- State: DONE — Pages carry presence end to end: the gateway tracks it in memory on the page subscription (ViewPage), duplicate connections count once, closing the page tells the others at once, a silent person expires after the TTL, and the docs toolbar shows the avatars with idle for a hidden tab or a minute without input. Lead decision (2026-12-06): an item shows no presence in this release. Item routes have no stream of their own, the card popup has no collaborators artboard and nothing waits on an item signal (decision 19's auto-snapshot is a page matter), so the use case is the page. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-E04 Typing and cursor indicators
- Capability: E, COL-005 Collaboration realtime
- Actors and permission: Editors of a page.
- Preconditions: the page is edited live (UC-DCT-K03).
- Input: Cursor and typing signals.
- Output: Ephemeral indicators, never stored.
- Main flow: Part of presence.
- No-op / rejection / concurrency / retry: the typing flag changes at most when typing starts and three seconds after it stops; the collab server limits messages per connection and drops everything a viewer publishes.
- UI states: cursor with the person's name, selection tint, "… is typing".
- Rules: Product Cursor/typing (section 42); spec DCREQ209; decision 3 (no CRDT now).
- Acceptance: Given two editors on a live page, when one types, then the other sees their named cursor and that they are typing; nothing of it is stored.
- Evidence: BE none (awareness is held by the collab server) · FE `renderLiveCaret`, `useCollabSession`, `rewriteAwareness` · Design none · Tests `awareness.unit.test.ts` · Real e2e `live-editing.real.e2e.spec.ts`
- State: DONE — named cursors and the typing line are seen between two people on the real stack (`live-editing.real.e2e.spec.ts`); identity comes from the ticket and viewers publish nothing (`awareness.unit.test.ts`).

### UC-COL-E05 Recover after reconnect, gap or revoked access
- Capability: E, COL-005 Collaboration realtime
- Actors and permission: Any connected client.
- Preconditions: A live subscription.
- Input: Reconnect, missed stream version, access revoked.
- Output: Durable state is refetched by query; presence is rebuilt; events stop after revocation and the client shows a protected state.
- Main flow: Gateway versions per stream; the client compares and refetches.
- No-op / rejection / concurrency / retry: Out-of-order or duplicate event: no visible change.
- UI states: offline banner, reconnecting, permission denied.
- Rules: Product COL-024, sections 78 and 79; spec DCREQ063 to DCREQ065, DCREQ190.
- Acceptance: Given a dropped connection, then after reconnect the comment list equals the server list.
- Evidence: BE gateway versions each stream and re-authorizes subscriptions (periodic and on access signals), revoking with `subscription_revoked` · FE the client emits recovery on ack, gap, duplicate, reset and permission loss; board and workspace scopes revalidate `["workspace", id]` (item comments included); an open page rereads its blocks, detail and comments (`watchDocumentChanges`) and its recovery never revalidates the whole workspace; a page whose reread is 404 or 403 shows the no-access state and stops its live and presence subscriptions · Design BC-Realtime-1440, BC-Realtime-768-320 · Tests `realtime-lifecycle.component.test.tsx` (gap, revocation, page recovery stays on the page), `doc-page-lost-while-open.component.test.tsx`, gateway tests in `Notrelix.API.Tests` · Real e2e none
- State: DONE — After a dropped connection the comment lists equal the server's: the gateway versions each stream and re-authorizes subscriptions, the client rereads durable state by query on every recovery signal, an out-of-order or duplicate frame changes nothing visible, presence is rebuilt by the next heartbeat (a person who stopped expires after 45 seconds), and a page whose reread is 404 or 403 shows the no-access state and ends its live and presence subscriptions. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### Capability F: COL-006 Target deletion/retention

### UC-COL-F01 Item deleted or archived: comments follow the item
- Capability: F, COL-006 Target deletion/retention
- Actors and permission: System; Work Management owns the item lifecycle.
- Preconditions: Item moved to trash, archived, restored or purged.
- Input: Item lifecycle facts.
- Output: While the item is in the trash its comments, reactions, attachments and followers are hidden with it and return on restore (an archived item stays readable and takes no new one); at purge (after 30 days) Collaboration purges them (Lead decision L9). Activity rows and sent notifications stay; Inbox hides entries the person can no longer read.
- Main flow: A Collaboration consumer on item-deleted and item-purged keeps or removes state according to the rule.
- No-op / rejection / concurrency / retry: No comment writes on an unavailable target.
- UI states: NotFound or archived notice; trash restore brings comments back.
- Rules: Product COL-026, Item deletion (87), Target deletion (84); spec DCREQ048, DCREQ049, DCREQ189; decision 50 (comments stay with a moved item).
- Acceptance: Given a deleted item, then its comments are unreachable; after restore they return; after purge they are gone.
- Evidence: BE reads fail with NotFound while the item is not visible; `ICollaborationTargetPurge` (`PostgresCollaborationTargetPurge`) called by `DeletedBoardPurger` for a purged item or every item of a purged board · FE none needed · Design Final-States · Tests `DeletedBoardsIntegrationTests.Purge_RemovesItemsAndFieldsDeletedMoreThanThirtyDaysAgo_AndKeepsTheRest` (comments and followers of the purged item gone, kept items keep theirs) · Real e2e none
- Closing proof (2026-12-06): `CollaborationLifecycleRealtimeAppRoleTests.ATrashedItem_HidesItsComments_KeepsThemStored_AndARestoreBringsThemBack` (PostgreSQL, application role: read 200, trash, read, write, attachments and followers 404, comment still stored, restore, read 200 and write 200 or 201) and `AnArchivedItem_KeepsItsCommentsReadable_TakesNoNewOne_AndAnUnarchiveReopensIt`; `CollaborationTargetAvailabilityTests` (trashed: NotFound for a read and a write; archived: read passes, write refused with its rule code; active passes; a page is not asked); the purge by `DeletedBoardsIntegrationTests.Purge_RemovesItemsAndFieldsDeletedMoreThanThirtyDaysAgo_AndKeepsTheRest` as above.
- State: DONE — Trash hides: every comment, reaction, attachment and follower route of a trashed item answers NotFound (new check, `ICollaborationTargetAvailability`, over Work Management's item fact), the rows stay stored, and a restore brings them back. The purge job removes them after 30 days in its own transaction. An archived item stays readable, as its card shows, and takes no new comment, reaction, attachment or follower (rule code `Collaboration_Target_Archived`). Decision (2026-12-06): archive is read-only, not hidden, because the shipped card opens an archived item with a read-only note, and Work Management already refuses every change to it. Before this, a trashed item's comments were still readable and writable by id. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-F02 Page removed or block deleted: comments stay as history
- Capability: F, COL-006 Target deletion/retention
- Actors and permission: System; Documents owns pages and blocks.
- Preconditions: Page trashed, restored or deleted; block deleted.
- Input: Documents facts.
- Output: Comments of a trashed page are hidden and return on restore; after page purge they are purged like F01; a comment anchored to a deleted block shows detached with its quote and is never moved to other text.
- Main flow: Reader-side detach is built in the editor; lifecycle consumer to be built.
- No-op / rejection / concurrency / retry: No new comment on a trashed page.
- UI states: detached comment with quote, trash notice.
- Rules: Product Page/Block deletion (86), COL-005, COL-026; spec DCREQ189, DCREQ220; team DCX-01.
- Acceptance: Given a deleted block, then its comment shows detached; given a restored page, then comments return.
- Evidence: BE `DeletedPagePurger` calls `ICollaborationTargetPurge` in its transaction · FE frontend/packages/product/docs/web/src/editor/comment-anchors.ts (detached) · Design Final-Docs-2 · Tests frontend comment-anchor unit tests, `DeletedPagePurgeIntegrationTests` (the purged page's comments and followers go, the active page keeps its own) · Real e2e none
- Closing proof (2026-12-06): `CollaborationLifecycleRealtimeAppRoleTests.ATrashedPage_HidesItsComments_KeepsThemStored_AndARestoreBringsThemBack` (PostgreSQL, application role: read 200, trash, read and write refused, comment still stored, restore, read and write succeed); `DeletedPagePurgeIntegrationTests` and the comment-anchor tests as above.
- State: DONE — A trashed page answers no comment read or write (its view permission fails) while its comments stay stored, and a restore brings them back; the page purge removes them in its transaction after 30 days; a comment whose block was deleted shows detached with its quote and is never moved to other text. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-F03 Purge attachment objects after retention
- Capability: F, COL-006 Target deletion/retention
- Actors and permission: System (background job).
- Preconditions: An attachment soft-deleted longer than the retention, or an orphan object past the grace period.
- Input: Retention options.
- Output: The object is removed, then the row is marked purged; orphan objects with no row are deleted; each step is idempotent.
- Main flow: AttachmentObjectReaper runs on a schedule.
- No-op / rejection / concurrency / retry: A failure on one object is logged and retried on the next pass.
- UI states: A purged attachment returns ObjectPurged.
- Rules: Product COL-010, Attachment retention (90), Attachment deletion; spec DCREQ166.
- Acceptance: Given a deleted attachment past retention, then the object is gone and the row says purged.
- Evidence: BE backend/src/Notrelix.Infrastructure/BackgroundJobs/AttachmentObjectReaper.cs, AttachmentObjectReaperService.cs · FE none · Design none · Tests backend/tests/Notrelix.Infrastructure.Tests/Storage/AttachmentObjectReaperTests.cs; backend/tests/Notrelix.Integration.Tests/Collaboration/AttachmentObjectLifecycleIntegrationTests.cs · Real e2e none
- Closing proof (2026-12-06): `AttachmentObjectReaperTests` (retention boundary, idempotence, crash between steps, one failing object, tenant prefix, orphans, grace period, two instances, claim skip), `AttachmentObjectLifecycleIntegrationTests`, and `AttachmentStoredFileTests.Restore_OfAPurgedAttachment_IsRejected_BecauseTheObjectIsGone`.
- State: DONE — 30 days after deletion (owner decision 3) the reaper deletes the stored object and marks the row purged; objects with no row past the grace period are deleted; the cutoff is exclusive, a crash between delete and mark just repeats the delete, a failure on one object is logged and retried next pass, two instances never take the same object, and a key outside the row's tenant prefix is never deleted. A purged attachment is never reachable again: its row is deleted, and a restore is refused with `Collaboration_Attachment_ObjectPurged`. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-F04 A person is anonymized or leaves: history stays
- Capability: F, COL-006 Target deletion/retention
- Actors and permission: System, on an Identity event.
- Preconditions: Identity deletes or anonymizes a user; or a member leaves a Workspace.
- Input: Identity lifecycle fact.
- Output: Comments, reactions and mentions stay with a stable tombstoned author; a member who only left keeps their name on history.
- Main flow: None in Collaboration: it keeps the user id and reads the display facts from Identity when it lists.
- No-op / rejection / concurrency / retry: Not applicable.
- UI states: "Former member" or "Deleted user" in place of a name.
- Rules: Product COL-027, Identity deletion (91); team COL-006 historical attribution; spec DCREQ050.
- Acceptance: Given an erased user, then their comments remain readable with a placeholder author and no profile data.
- Evidence: BE partial: GetCommentsQueryHandler shows "Unknown" when the actor cannot be resolved; no lifecycle rule · FE comment surface shows the name returned · Design none · Tests none · Real e2e none
- Closing proof (2026-12-06): `CollaborationLifecycleRealtimeAppRoleTests.AMemberWhoLeft_KeepsTheirName_AnAnonymizedPersonShowsTheNewName_AndNoCommentIsLost` (PostgreSQL, application role: a removed member's comment shows their name; after the person's name is set to "Deleted user" and the avatar cleared, their comment still lists with that placeholder and a null avatar and all three comments are stored).
- State: DONE — Comments, reactions, mentions, watchers and notifications hold the user id only; names and avatars are read live from Identity, so history never needs a Collaboration-side rewrite. A member who only left keeps their name on history (the display lookup resolves any membership state); a person Identity anonymizes (name "Deleted user", profile data gone, owner decision 3) shows that placeholder and no avatar on every comment and reaction they left, and nothing is lost; an id that resolves to no row shows "Deleted user" too (it showed "Unknown"). Decision (2026-12-06): no Collaboration lifecycle consumer is built, because there is nothing to rewrite; the Identity-side anonymize action is owned by account deletion (UC-ACC-D05, out of scope for this release, owner decision 2026-12-13). Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-F05 Workspace deleted or archived: retention, export and purge
- Capability: F, COL-006 Target deletion/retention
- Actors and permission: System; Workspaces owns the workflow.
- Preconditions: Workspace deletion or archive.
- Input: Workspace lifecycle fact.
- Output: Explicit retention, export and purge of all Collaboration data of the Workspace.
- Main flow: DeletedWorkspacePurger removes every table with a `workspace_id` column (all Collaboration, Documents and Inbox tables) for a workspace deleted more than 30 days ago.
- No-op / rejection / concurrency / retry: Not applicable.
- UI states: none.
- Rules: Product Workspace deletion (93); spec DCREQ213.
- Acceptance: Given a workspace deleted 31 days ago, then its comments, pages and Inbox entries are gone; an active workspace keeps its own.
- Evidence: BE backend/src/Notrelix.Infrastructure/BackgroundJobs/DeletedWorkspacePurge.cs · FE none · Design none · Tests backend/tests/Notrelix.Integration.Tests/Workspaces/DeletedWorkspaceIntegrationTests.cs (Purge_RemovesTheDataOfAnExpiredWorkspaceOnly: collab.comments, docs.pages and both Inbox tables emptied for the expired workspace, kept for the active one) · Real e2e none
- State: DONE — Retention and purge follow the workspace rule (owner decision 3) and are proven: the purge removes every Collaboration, Documents and Inbox table of a workspace deleted more than 30 days ago and keeps an active workspace's own. Decision (2026-12-06): export during the 30-day window is the Owner restoring the workspace from Recently deleted (UC-WSP-D04) and then using the shipped exports, the whole-workspace ZIP of pages (UC-DCT-A14) and the board export (UC-WM-B31); the exports do not carry comments, and a comment export is a later roadmap item the owner can ask for. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-F06 Notification retention
- Capability: F, COL-006 Target deletion/retention
- Actors and permission: System (daily job).
- Preconditions: Read or done notifications older than 180 days, any notification older than 365 days (Lead decision L10).
- Input: Retention options.
- Output: Recipient rows and items are removed; Activity and Audit are untouched.
- Main flow: Daily job in batches.
- No-op / rejection / concurrency / retry: None.
- UI states: Older entries vanish.
- Rules: Product Activity retention (65), COL-028; spec DCREQ189.
- Acceptance: Given a notification read 181 days ago, then it no longer lists.
- Evidence: BE backend/src/Notrelix.Infrastructure/BackgroundJobs/NotificationRetention.cs (NotificationRetentionSweeper, NotificationRetentionService; options `Collaboration:Notifications:Retention`, documented in backend/docs/operations/configuration-and-runtime.md) · FE none (the Inbox simply no longer lists the entry) · Design none · Tests backend/tests/Notrelix.Integration.Tests/Rls/NotificationRetentionWorkerTests.cs (real Postgres, worker login: read 181 days ago and arrived 366 days ago go with their notifications; unread at 200 days and read yesterday stay; a second pass removes nothing) · Real e2e none
- State: DONE — The daily job removes recipient rows and items for entries read or done more than 180 days ago and any entry older than 365 days, in batches, and touches no Activity or Audit row; an unread entry at 200 days and one read yesterday stay, a second pass removes nothing. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-F07 Restore a deleted comment
- Capability: F, COL-006 Target deletion/retention
- Actors and permission: A moderator of the target (owner decision 2026-12-06, the same holders as UC-COL-C02) for any deleted comment; the author only for their own delete, within 10 minutes of deleting it. The author cannot undo a delete a moderator made.
- Preconditions: Comment soft-deleted.
- Input: Comment id.
- Output: Comment returns; comment-restored event; an audit fact `ModerateRestoreComment` (moderator as actor, original author named, no text) when someone other than the author restores it.
- Main flow: After a delete a toast offers Undo for a few seconds (docs page and card popup); Undo calls `POST /api/v1/comments/{id}/restore`.
- No-op / rejection / concurrency / retry: Purged, live or unknown: 404; no view of the target: 404; not a moderator and not the author within the window: 403 with `collaboration.comment_author_only`.
- UI states: Undo toast after delete.
- Rules: Product Comment delete; Domain Restore; owner decision 2026-12-06.
- Acceptance: Given an undo within 10 seconds, then the comment returns.
- Evidence: BE `RestoreCommentCommand` (`POST /api/v1/comments/{id}/restore`), `ICommentTombstoneReader.FindDeletedAsync`, `CommentModerationAudit`, `Comment.Restore` · FE Undo on the delete toast in the docs page (`createUseRestoreComment`) and the card popup (`useRestoreCardUpdate`) · Design none · Tests Application `CommentAuthorizationTests` (author within the window, after it, after a moderator's delete; moderator any time with the audit fact; a Member refused; live, missing and hidden are 404), Integration `CommentModeratorAppRoleTests` (restore by the author, by a moderator, refused for a Member and for the wrong manager, audit row) · Real e2e none
- State: DONE — owner decision (2026-12-06): the same moderator holders as UC-COL-C02 may bring a deleted comment back; the author may undo their own delete. Lead decision in this build: the author's window is 10 minutes (the web toast offers Undo for a few seconds), a moderator has no window, and an author cannot undo a moderator's delete.


### Capability G: COL-007 Collaboration query/state

### UC-COL-G01 List the comments of an item or page
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: ViewBoard on the item or view on the page.
- Preconditions: None.
- Input: Target id. Proposed: cursor and limit 50 threads (Lead decision L4).
- Output: Comments oldest first with author, edited mark, resolved time, reactions with who, and the anchor; deleted comments are left out.
- Main flow: 1. Panel mounts. 2. GET .../comments. 3. Handler loads all live comments, reactions and actor names.
- No-op / rejection / concurrency / retry: No access: NotFound.
- UI states: loading, empty, success, permission denied, load more.
- Rules: Product Comment query; spec DCREQ051 to DCREQ053; team COL-007.
- Acceptance: Given 3 comments, then they list oldest first. Given 5,000 comments, then the first page is at most 50 threads.
- Evidence: BE GET /api/v1/board-items/{boardItemId}/comments and GET /api/v1/pages/{pageId}/comments (Collaboration.Comments.GetBoardItemComments, GetPageComments), GetCommentsQueryHandler · FE frontend/packages/features/collaboration/src/web/query/hooks/use-comments.ts; WM use-card-comments.ts; docs use-page-comments.ts · Design WM-Comments, Final-Docs-2 · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/GetCommentsResolvedTests.cs; frontend/packages/product/docs/state/src/__tests__/page-comment-list-paging.unit.test.ts; backend/tests/Notrelix.Application.Tests/Features/WorkManagement/Boards/GetFullBoardCommentCountTests.cs · Real e2e frontend/e2e/real/inbox-page-reply.real.e2e.spec.ts (reads the page comments)
- State: DONE — Built: GET .../comments/page on items and pages (cursor, default 50, max 200, oldest first, deleted left out, a deleted parent kept as a placeholder while live replies remain); page comments read under ViewPage, item comments under ViewBoard; the card feed and the docs panel follow nextCursor (load more). Proof: GetCommentsResolvedTests.Handle_Given5000Comments_TheFirstPageIsAtMost50AndTheCursorReachesTheRest_UCCOLG01 (5,000 comments: first page 50, the cursor continues at the 51st), the tombstone and paging tests in the same class, page-comment-list-paging.unit, comments-column.component (loading, empty, error with retry, composer states). A caller without access gets NotFound before any list (CollaborationNonMemberNotFoundTests). Under the 2026-11-19 DoD (no real-stack e2e).

### UC-COL-G02 Comment counts on cards and lists
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: Anyone who can see the card.
- Preconditions: None.
- Input: Board read.
- Output: A comment count per item added to the board items projection.
- Main flow: ICollaborationResourceSummary answers counts to Work Management through a published port.
- No-op / rejection / concurrency / retry: No access: item not returned.
- UI states: badge on the card (decision 39).
- Rules: Decision 39; team DCX-02.
- Acceptance: Given an item with two comments, then the card shows 2.
- Evidence: BE backend/src/Notrelix.Application/Features/Collaboration/Public/ResourceSummary/, Infrastructure/CrossContext/Collaboration/ResourceSummary/PostgresCollaborationResourceSummary.cs · FE kanban-card.tsx · Design Kanban-Card-States · Tests backend/tests/Notrelix.Application.Tests/Features/WorkManagement/Boards/GetFullBoardCommentCountTests.cs · Real e2e none
- State: DONE — Decided L28 (2026-11-29): live comments, replies and resolved threads count, a deleted comment does not. Proof: WorkManagementCollaborationReadAdapterTests.GetCountsAsync_CountsRepliesAndResolvedThreads_L28 and GetCountsAsync_ExcludesSoftDeletedComments (real Postgres), GetFullBoardCommentCountTests, kanban-card.interaction (badge, vi and en wording, cap). Under the 2026-11-19 DoD (no real-stack e2e).

### UC-COL-G03 Open the Inbox list
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: Any active member; only their own notifications.
- Preconditions: None.
- Input: unreadOnly, cursor, limit (1 to 50, default 20), state inbox, done or snoozed.
- Output: Newest first, one page at a time; each entry has type, actor, excerpt, target (item or page title when readable), unread, needsReply, muted, snoozedUntil and approval status. Entries about targets the caller can no longer read are not shown. A snoozed entry whose time passed is back, unread.
- Main flow: 1. Inbox route loads. 2. GET /workspaces/{id}/inbox. 3. Reader scans up to 100 rows, filters by readability, returns a page and a cursor.
- No-op / rejection / concurrency / retry: Bad cursor or state: 400. Not a member: NotFound.
- UI states: loading, empty, success, error, permission denied, done and snoozed filters.
- Rules: Product COL-017, COL-023, Notification privacy (74); decision 34; spec DCREQ180, DCREQ183.
- Acceptance: Given 25 notifications, then the first page has 20 and a cursor; given a revoked board, then its entries do not show.
- Evidence: BE GET /api/v1/workspaces/{workspaceId}/inbox (Collaboration.Notifications.GetWorkspaceInbox), GetWorkspaceInboxQueryHandler (backend/src/Notrelix.Application/Features/WorkManagement/BoardItems/Queries/GetWorkspaceInbox/) · FE frontend/packages/features/workspace/src/web/inbox/, frontend/apps/web/src/routes/workspaces/$workspaceId/inbox.tsx · Design Final-Inbox, Final-M-Inbox · Tests backend/tests/Notrelix.Application.Tests/Features/WorkManagement/BoardItems/WorkspaceInboxTests.cs; backend/tests/Notrelix.Integration.Tests/Collaboration/InboxStatesIntegrationTests.cs; frontend/packages/features/workspace/src/web/inbox/__tests__/workspace-inbox.interaction.component.test.tsx · Real e2e frontend/e2e/real/inbox.real.e2e.spec.ts, inbox-states.real.e2e.spec.ts
- State: DONE — Design line holds: design-fidelity-inbox (Final-Inbox boxes, 2 passed) and design-fidelity-inbox-states (18 passed) rerun 2026-12-06. Proof: WorkspaceInboxTests (25 notifications: first page 20 with a cursor, a revoked board's entries not shown, bad cursor or state 400), InboxStatesIntegrationTests (done, snoozed, mute, needs-reply on real Postgres), workspace-inbox.interaction (loading, empty, error, forbidden, filters, load more). The list handler stays in the Work Management feature folder on purpose: its DTO types name the OpenAPI schemas and the desktop client's Rust types, so a move renames them (decision recorded in the pull request). Under the 2026-11-19 DoD (no real-stack e2e).

### UC-COL-G04 Unread count per workspace (bell)
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: Any signed-in person.
- Preconditions: None.
- Input: None.
- Output: Unread counts per Workspace the caller is an active member of, and the total; empty Workspaces omitted.
- Main flow: GET /inbox/summary.
- No-op / rejection / concurrency / retry: Only the caller's rows are counted.
- UI states: badge with 99+ cap.
- Rules: Product COL-014, COL-015 (count derived from recipient rows).
- Acceptance: Given 3 unread in one Workspace, then the summary says 3.
- Evidence: BE GET /api/v1/inbox/summary (Collaboration.Notifications.GetInboxSummary), GetInboxSummaryQueryHandler, PostgresNotificationInbox · FE frontend/packages/features/notifications/src/web/components/inbox-bell.tsx; apps/web/src/shell/workspace/workspace-shell.tsx · Design Final-Inbox, Final-M-Inbox · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/GetInboxSummaryTests.cs; frontend inbox-bell.component.test.tsx · Real e2e none
- State: DONE — Proof: GetInboxSummaryTests (only the caller's unread, only workspaces they still belong to, empty workspaces omitted, total), InboxStatesIntegrationTests.UnreadSummary_… and ReadAll_… (real Postgres: 7 unread say 7, 0 after read-all, another person's and another workspace's counts untouched), inbox-bell.component (badge, 99+ cap), inbox-realtime-adapter.unit (an "Inbox changed" frame refreshes the badge). Under the 2026-11-19 DoD (no real-stack e2e).

### UC-COL-G05 Mark one notification read
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: The recipient.
- Preconditions: None.
- Input: Notification id.
- Output: ReadAt set; a notification that is not theirs or already read changes nothing and still answers success.
- Main flow: POST /workspaces/{id}/inbox/{notificationId}/read.
- No-op / rejection / concurrency / retry: None.
- UI states: success, optimistic.
- Rules: Product Notification read/dismiss (59), COL-014; mutates Collaboration state only; spec DCREQ212.
- Acceptance: Given an unread entry, when opened, then it shows read and the badge drops.
- Evidence: BE POST /api/v1/workspaces/{workspaceId}/inbox/{notificationId}/read (Collaboration.Notifications.MarkInboxEntryRead), backend/src/Notrelix.Application/Features/Collaboration/Notifications/Commands/MarkInboxEntryRead/ · FE frontend/packages/features/workspace/src/web/inbox/, frontend/apps/web/src/routes/workspaces/$workspaceId/inbox.tsx · Design Final-Inbox · Tests backend/tests/Notrelix.Integration.Tests/Collaboration/InboxStatesIntegrationTests.cs · Real e2e frontend/e2e/real/inbox.real.e2e.spec.ts
- State: DONE — Design line holds 2026-11-15: frontend/e2e/mock/design-fidelity-inbox.mock.e2e.spec.ts (2 passed, 1440 light and dark, boxes within 1 px of Final-Inbox) and the Inbox copy follows Col-Inbox (Đã xử lý, Đưa về Hộp thư). Real line holds: collab-inbox-notifications.real.e2e.spec.ts third test 1 of 1 passed on the real stack 2026-11-15 (3 of 3 in the file), each step checked in the screen and after a reload (mark read). Mark as unread (POST .../inbox/{notificationId}/unread, own rows only through the same recipient check as read) keeps the entry in the list unread: MarkUnread integration test and the real journey (the entry stays in All, shows the unread dot, survives a reload), 2026-11-15.

### UC-COL-G06 Mark every notification read
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: The recipient.
- Preconditions: None.
- Input: Workspace id.
- Output: All the caller's unread entries in the Workspace become read; answers the count; zero is a no-op.
- Main flow: POST /workspaces/{id}/inbox/read-all.
- No-op / rejection / concurrency / retry: None.
- UI states: success with count, pending.
- Rules: As G05.
- Acceptance: Given 7 unread, then 7 are marked and the badge is 0.
- Evidence: BE POST /api/v1/workspaces/{workspaceId}/inbox/read-all (Collaboration.Notifications.MarkWorkspaceInboxRead), backend/src/Notrelix.API/Endpoints/Collaboration/Notifications/MapInboxEndpoints.cs, backend/src/Notrelix.Application/Features/Collaboration/Notifications/Commands/MarkWorkspaceInboxRead/ · FE frontend/apps/web/src/shell/workspace/work-feed-bridge.ts (inbox.readAll), frontend/apps/web/src/routes/workspaces/$workspaceId/inbox.tsx · Design Final-Inbox · Tests backend/tests/Notrelix.Integration.Tests/Collaboration/InboxStatesIntegrationTests.cs (read-all leaves a snoozed entry alone); backend/tests/Notrelix.Application.Tests/Features/WorkManagement/BoardItems/WorkspaceInboxTests.cs · Real e2e none (mock: work-feed handler only)
- State: DONE — Backend: InboxStatesIntegrationTests.ReadAll_MarksOnlyTheCallersUnreadInThatWorkspace_AnswersTheCount_AndAnEmptyRunIsANoOp_UCCOLG06 (real Postgres: 7 unread marked and counted, another person's entry, another workspace and a done entry untouched, a second run answers 0) and the snoozed-entry case in Snooze_HidesTheEntry…. UI: the toast names the count ("Đã đánh dấu đã đọc 7 thông báo", or "Không có thông báo nào chưa đọc" for 0), the control is inert while the request runs, and the unread marks and badge go (mock e2e inbox-read-all.mock.e2e.spec.ts, 1 passed). Mock backend answers the real count. Under the 2026-11-19 DoD (no real-stack e2e).

### UC-COL-G07 Mark done and take back into the Inbox
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: The recipient.
- Preconditions: None.
- Input: Notification id.
- Output: Done: read, leaves the default list, appears under Done, no longer needs a reply. Reopen: clears done and snooze. Repeats are no-ops.
- Main flow: POST .../done and POST .../reopen.
- No-op / rejection / concurrency / retry: Not theirs: success, no change.
- UI states: success, toast with undo, Done filter.
- Rules: Product Notification read/dismiss, Delivery channels separate from read state (57); decision 34.
- Acceptance: Given a mention, when done, then it shows under Done; when reopened, it returns.
- Evidence: BE POST .../inbox/{notificationId}/done and /reopen (Collaboration.Notifications.MarkInboxEntryDone, ReopenInboxEntry) · FE frontend/packages/features/workspace/src/web/inbox/, frontend/apps/web/src/routes/workspaces/$workspaceId/inbox.tsx · Design Final-Inbox · Tests backend/tests/Notrelix.Integration.Tests/Collaboration/InboxStatesIntegrationTests.cs · Real e2e frontend/e2e/real/inbox-states.real.e2e.spec.ts
- State: DONE — Design line holds 2026-11-15: frontend/e2e/mock/design-fidelity-inbox.mock.e2e.spec.ts (2 passed, 1440 light and dark, boxes within 1 px of Final-Inbox) and the Inbox copy follows Col-Inbox (Đã xử lý, Đưa về Hộp thư). Real line holds: collab-inbox-notifications.real.e2e.spec.ts third test 1 of 1 passed on the real stack 2026-11-15 (3 of 3 in the file), each step checked in the screen and after a reload (done and move back). The Done toast offers "Hoàn tác" for 5 s and the undo takes the entry back (real journey "Undo" step, 2026-11-15; the toast is the app toast, measured by design-fidelity-inbox-states, not Col-Inbox's centred 44 px variant, a recorded gap).

### UC-COL-G08 Snooze a notification
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: The recipient.
- Preconditions: None.
- Input: Until: a future time within 365 days.
- Output: The entry leaves the default list and returns unread when the time passes; evaluated at read time, no scheduler. New activity does not cancel the snooze (Lead decision L12).
- Main flow: POST /workspaces/{id}/inbox/{notificationId}/snooze.
- No-op / rejection / concurrency / retry: Past time or beyond a year: 400.
- UI states: presets (1 hour, tomorrow, next week, pick a date), snoozed filter, success.
- Rules: Product Notification read/dismiss; Linear returns a snoozed entry unread.
- Acceptance: Given a snooze to tomorrow, then it is hidden today and shows unread tomorrow.
- Evidence: BE POST /api/v1/workspaces/{workspaceId}/inbox/{notificationId}/snooze (Collaboration.Notifications.SnoozeInboxEntry), SnoozeInboxEntryCommandHandler · FE frontend/packages/features/workspace/src/web/inbox/, frontend/apps/web/src/routes/workspaces/$workspaceId/inbox.tsx; apps/web/src/shell/workspace/inbox-view.ts (snoozeUntil) · Design Final-Inbox · Tests backend/tests/Notrelix.Integration.Tests/Collaboration/InboxStatesIntegrationTests.cs; frontend inbox-view.unit.test.ts · Real e2e frontend/e2e/real/inbox-states.real.e2e.spec.ts
- State: DONE — Design line holds 2026-11-15: frontend/e2e/mock/design-fidelity-inbox-states.mock.e2e.spec.ts (18 passed, 1440, 1024 and 390, light and dark: the "Quay lại" pill on a snoozed row is 22 px high with 8 px padding, 5 px gap, 13 px clock, 12 px text, 3 px under the line above, as Col-Inbox snoozedList draws it) and design-fidelity-inbox.mock.e2e.spec.ts (Final-Inbox boxes, 2 passed). A Snoozed filter lists snoozed entries and stops a snooze. Real line holds: collab-inbox-notifications.real.e2e.spec.ts third test 1 of 1 passed on the real stack 2026-11-15 (snooze, Snoozed filter, the pill reads "Back …"), checked in the screen and after a reload.

### UC-COL-G09 Mute and unmute a thread
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: The recipient.
- Preconditions: The notification has a thread (an item or page).
- Input: Notification id.
- Output: No new notification from that item or page reaches the person; earlier ones stay; repeats are no-ops.
- Main flow: POST .../mute and .../unmute; consumers check NotificationThreadMutes.
- No-op / rejection / concurrency / retry: No thread: success, no change.
- UI states: success, muted mark.
- Rules: Product Preferences (type by channel), Notification read/dismiss.
- Acceptance: Given a muted item, then a later comment adds no entry.
- Evidence: BE POST .../inbox/{notificationId}/mute and /unmute (Collaboration.Notifications.MuteInboxThread, UnmuteInboxThread) · FE frontend/packages/features/workspace/src/web/inbox/, frontend/apps/web/src/routes/workspaces/$workspaceId/inbox.tsx · Design Final-Inbox · Tests backend/tests/Notrelix.Integration.Tests/Collaboration/InboxStatesIntegrationTests.cs · Real e2e frontend/e2e/real/inbox-states.real.e2e.spec.ts
- State: DONE — Backend: mute is honoured by the follower notifier (ItemFollowerNotifierFanOutTests) and the mention consumer (AMutedThread_CreatesNothing); InboxStatesIntegrationTests.Mute_IsThePersonsOwnPerThread_AndUnmuteLiftsIt on real Postgres; the real journey of 2026-11-15 (collab-inbox-notifications.real.e2e.spec.ts 2 of 2). Design line holds: design-fidelity-inbox rerun 2026-12-06. Under the 2026-11-19 DoD (no real-stack e2e).

### UC-COL-G10 Reply to a mention from the Inbox
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: The recipient with CreateComment on the target.
- Preconditions: A mention entry on an item or page.
- Input: Reply text.
- Output: A comment on the same target through UC-COL-A01 or A02, plus Inbox read; no separate reply endpoint.
- Main flow: Reading pane composer posts the comment then marks the entry read.
- No-op / rejection / concurrency / retry: As A01 and A02.
- UI states: composer in reading pane, success, permission denied.
- Rules: Decision 34; product COL-017.
- Acceptance: Given a mention, when the person replies, then a comment exists on the item and the entry is read and no longer needs a reply.
- Evidence: BE A01 and A02 routes; MarkMentionsRepliedAsync in ItemFollowerNotifier · FE frontend/packages/features/workspace/src/web/inbox/, frontend/apps/web/src/routes/workspaces/$workspaceId/inbox.tsx · Design Final-Inbox · Tests see A01 · Real e2e frontend/e2e/real/inbox-page-reply.real.e2e.spec.ts
- State: DONE — Design line holds 2026-11-15: frontend/e2e/mock/design-fidelity-inbox.mock.e2e.spec.ts (2 passed, 1440 light and dark, boxes within 1 px of Final-Inbox) and the Inbox copy follows Col-Inbox (Đã xử lý, Đưa về Hộp thư). Real line holds: collab-inbox-notifications.real.e2e.spec.ts third test 1 of 1 passed on the real stack 2026-11-15 (3 of 3 in the file), each step checked in the screen and after a reload (reply).

### UC-COL-G11 Read my notification preferences
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: The person, only for themself (owner decision 2026-11-15: one matrix per account, applied in every workspace; no workspace role reaches it, administrators included).
- Preconditions: Signed in.
- Input: none.
- Output: Seven types by two channels; untouched cells show defaults; Version 0 until the first save.
- Main flow: GET /profile/notification-preferences.
- No-op / rejection / concurrency / retry: Another person's matrix is not addressable; the database policy shows a row only to its owner.
- UI states: loading, success, error.
- Rules: Product Preferences (D15); spec DCREQ211.
- Acceptance: Given a new member, then in-app is on for all seven and email on for assigned, mention, approval and invitation. Given the same person in a second workspace, then the same matrix.
- Evidence: BE GET /api/v1/profile/notification-preferences (Collaboration.Preferences.GetNotificationPreferences), backend/src/Notrelix.Application/Features/Collaboration/Preferences/Queries/GetNotificationPreferences/ · FE frontend/apps/web/src/routes/workspaces/$workspaceId/account/notifications.tsx; frontend/packages/features/notifications/src/web/query/hooks/use-notification-preferences.ts · Design Final-Account · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/NotificationPreferencesHandlerTests.cs (seven default rows at version 0; in-app on, email on for assigned, mention, approval, invitation); backend/tests/Notrelix.Domain.Tests/Collaboration/Preferences/NotificationPreferenceSetTests.cs ; migration 20261115013339_AccountNotificationPreferences; backend/tests/Notrelix.Integration.Tests/Collaboration/NotificationPreferencesIntegrationTests.cs (same matrix from another workspace's context, an administrator never reads it); Integration/RlsRuntimeEnforcementTests.cs (NotificationPreferences_AreVisibleOnlyToTheirOwner: read, update and delete by another person) · Real e2e frontend/e2e/real/notification-preferences.real.e2e.spec.ts
- State: DONE — Built per person (GET /profile/notification-preferences): NotificationPreferencesHandlerTests, NotificationPreferenceSetTests, NotificationPreferencesIntegrationTests (seven defaults at version 0; the same matrix from another workspace's context; an administrator never reads it) and RlsRuntimeEnforcementTests.NotificationPreferences_AreVisibleOnlyToTheirOwner on real Postgres 2026-12-06. Design line holds: design-fidelity-account-notifications.mock.e2e.spec.ts (Final-Account thong-bao at 1440, light and dark, 3 passed: head, matrix rows, quiet hours card and selects within 1 px; the account-wide line, the missing mobile column and the one-line quiet hours text are recorded and measured as deliberate differences). Final-Account thong-bao is the standard for this page; the Col-Prefs exploration with per-channel switches stays out (decision in the pull request). UI states: loading, error with retry (account-notifications.interaction). Under the 2026-11-19 DoD (no real-stack e2e).

### UC-COL-G12 Save my notification preferences
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: The person, only their own matrix (one for every workspace).
- Preconditions: ExpectedVersion from the last read.
- Input: ExpectedVersion and rows [{type, inApp, email}] naming only the cells to change.
- Output: Partial, all-or-nothing change; full matrix answered; values that already hold are a no-op that keeps the version.
- Main flow: PATCH /profile/notification-preferences.
- No-op / rejection / concurrency / retry: Stale version: 412 and a refetch; unknown type, unknown channel or no change: 400 or 422.
- UI states: saving, saved, error, conflict (refetched).
- Rules: Product Preferences (D15); spec DCREQ211.
- Acceptance: Given the mention in-app switched off, then a later mention creates no entry for that person (UC-COL-D04).
- Evidence: BE PATCH /api/v1/profile/notification-preferences (Collaboration.Preferences.UpdateNotificationPreferences), NotificationPreferenceSet · FE account/notifications.tsx, createUseNotificationPreferences · Design Final-Account · Tests backend/tests/Notrelix.Integration.Tests/Collaboration/NotificationPreferencesIntegrationTests.cs; backend/tests/Notrelix.Domain.Tests/Collaboration/Preferences/NotificationPreferenceSetTests.cs; backend/tests/Notrelix.Infrastructure.Tests/Messaging/Consumers/ItemFollowerNotifierPreferenceTests.cs (approval cell off suppresses an approval request; assigned cell off suppresses an assigned notification; the other kind is kept) ; the follow, form, mention and chat digest producers read the person's one set (ItemFollowerNotifierPreferenceTests, MentionCreatedNotificationRuntimeChainIntegrationTests) · Real e2e frontend/e2e/real/notification-preferences.real.e2e.spec.ts (switch the mention in-app cell off through the page, save, reload, read it from a second workspace)
- State: DONE — Built per person (PATCH /profile/notification-preferences): partial, all-or-nothing, a stale version is 412 and the page refetches and says the choices changed on another device (new conflict state, account-notifications.interaction `conflict`, vi and en), unknown type 400, no change keeps the version. Proof: NotificationPreferencesHandlerTests, NotificationPreferenceSetTests, NotificationPreferencesIntegrationTests, ItemFollowerNotifierPreferenceTests (a switched-off cell suppresses that kind), the OpenAPI shape test; design line as G11. Under the 2026-11-19 DoD (no real-stack e2e).

### UC-COL-G13 Quiet hours and pause (enterprise baseline)
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: The person.
- Preconditions: None.
- Input: Pause until a time, or daily quiet hours with a time zone.
- Output: Email and push are held; in-app entries still arrive; mandatory security mail is never held.
- Main flow: Extension of the preference set.
- No-op / rejection / concurrency / retry: Invalid range: 400.
- UI states: pause toggle and hours editor.
- Rules: Product Preferences (later decision), COL-018 last line; Asana pauses notifications by hours and days.
- Acceptance: Given quiet hours, then no email is sent in the window.
- Evidence: BE NotificationQuietHours, NotificationQuietHoursGate · FE account notifications page · Design Final-Account "Giờ yên lặng" · Tests domain, composer, PostgreSQL integration, OpenAPI shape, interaction · Real e2e none
- State: DONE — Quiet hours (domain, `quietHours` on the preferences, profile time zone) and a pause (decided 2026-12-06: `pause: { until }` on the same PATCH, answered as `pausedUntil`; a future time within 90 days, null clears it, an expired one reads as none, evaluated at send time with no job). NotificationQuietHoursGate holds the notification email (D13) and the digest (D14) for anyone inside quiet hours or a pause; in-app entries still arrive. UI: a pause card under the quiet hours (switch, then a length list that grows in place: 1 hour, 4 hours, 1 day, 1 week, the running end kept as its own option), design-fidelity-account-notifications (the card moves nothing above it). Proof: NotificationQuietHoursTests (window, zone, pause set, cleared, refused past or beyond 90 days), NotificationEmailComposerTests.WhilePaused_TheEmailWaits_AndGoesWhenThePauseEnds_UCCOLG13, NotificationPreferencesHandlerTests (pause set, no-op, cleared, refused, expired reads as none), NotificationPreferencesIntegrationTests.APause_…, OpenAPI shape test, account-notifications.interaction (pause), the mock backend test. Mandatory security mail never goes through this gate. Mobile does not draw the pause yet. Under the 2026-11-19 DoD (no real-stack e2e).

### UC-COL-G14 Unread comment markers (read state)
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: Any viewer.
- Preconditions: None.
- Input: Mark read up to a comment id.
- Output: ResourceReadState keyed by user and resource with a monotonic last-read boundary; unread count is derived (comments after the boundary, not own, not deleted).
- Main flow: PUT /board-items/{id}/read-state and /pages/{id}/read-state (proposed).
- No-op / rejection / concurrency / retry: An older marker never moves the boundary back.
- UI states: New comments divider, unread dot on cards.
- Rules: Product COL-014, COL-015, Mark read (47); spec DCREQ171 to DCREQ174; Lead decision L17.
- Acceptance: Given 3 comments after the boundary, then the marker says 3; given an older mark, then it stays 3.
- Evidence: BE ResourceReadState.AdvanceTo (boundary = the read comment's creation time, forward only); MarkCommentsReadCommand (the comment must be on the authorized target; serialized per person and target by IWatcherWriteLock) and GetCommentReadStateQuery (unread = live comments by someone else after the boundary), each under ViewPage or ViewBoard; MapCommentReadStateEndpoints; refused to API tokens like following · FE docs page-read-state.api.ts; mock page-read-state.handlers.ts · Design none · Tests ReadStateMonotonicityTests.AdvanceTo_MovesForwardOnly; GovernanceResourcePermissionFlowTests.ReadState_CountsOthersCommentsAfterTheBoundary_AnOlderMarkNeverMovesItBack_AndADeniedPageIsRefused (real Postgres, RLS: 3 after the boundary say 3, an older mark stays 3, own comments never count, a denied page is Forbidden); page-read-state.unit.test.ts · Real e2e none
- State: DONE — Built: GET/PUT `/board-items/{id}/read-state` and `/pages/{id}/read-state` (forward-only boundary, derived unread count, L17), the board read carries each card's unread count, the Kanban card shows the dot and "4 bình luận, 2 chưa đọc", opening an item reads it once and clears the dot in the board cache, the popup draws "Đã đọc đến đây"; pages: a dot on the Comments tab, showing the tab marks them read, "Đã đọc đến đây" above the first thread with something new (artboards Col-Unread-Kanban-Board, Col-Unread-Kanban-Popup, Col-Unread-Page-Comments). Proof: ReadStateMonotonicityTests, GovernanceResourcePermissionFlowTests.ReadState_… and WorkManagementCollaborationReadAdapterTests.GetCountsAsync_CountsUnread_… (real Postgres 2026-12-06), kanban-card.interaction, read-up-to-here.unit, item-comment-read-state.unit, page-read-up-to-here (unit and component), page-read-state.unit. Known limit (L17): two comments created at the same instant cannot be told apart by the boundary. Under the 2026-11-19 DoD (no real-stack e2e).

### UC-COL-G15 Switch workspace or account without leaking collaboration state
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: Any signed-in person.
- Preconditions: None.
- Input: Workspace or account change.
- Output: Query keys carry workspace and target so no comment, Inbox or preference list of the old scope shows in the new one; late responses are dropped.
- Main flow: collaborationKeys include workspace and target; the Inbox keys include workspace.
- No-op / rejection / concurrency / retry: None.
- UI states: loading after switch.
- Rules: Product COL-025; spec DCREQ219; team COL-007.
- Acceptance: Given a switch, then the comment panel never shows the previous target's comments.
- Evidence: BE none · FE frontend/packages/features/collaboration/src/core/query/keys.ts (comments keyed by workspace and target); frontend/packages/features/notifications/src/query/keys.ts; frontend/packages/product/docs/state/src/query/keys.ts and frontend/packages/product/work-management/state/src/queries/keys.ts (already workspace-scoped) · Design none · Tests frontend/packages/features/collaboration/src/__tests__/collaboration.unit.test.ts (comment cache per Workspace); frontend/packages/features/notifications/src/__tests__/notifications-query-keys.unit.test.ts; frontend/packages/features/notifications/src/__tests__/notifications-service.unit.test.ts · Real e2e none
- State: DONE — Every collaboration read lives in the one QueryClient under a key that carries the workspace or the account (comments, card updates, page comments, read-state boundaries, Inbox lists, the badge, the person's preferences), and the lifecycle drops the whole cache on a workspace or account change and ignores a late response. Proof: collaboration-state-isolation.integration.test.ts (the real key factories: separate entries per workspace and account; a workspace switch leaves no entry; an account switch leaves nothing and a slow comment read of the old workspace never lands), the existing workspace-isolation and account-isolation lifecycle tests, collaboration.unit, notifications-query-keys.unit. The loading state after a switch is each screen's own. Under the 2026-11-19 DoD (no real-stack e2e).

### UC-COL-G16 Search comments (enterprise baseline)
- Capability: G, COL-007 Collaboration query/state
- Actors and permission: Anyone, limited to targets they can view.
- Preconditions: None.
- Input: Query text.
- Output: Comments whose target the caller can view, derived from the comment table at query time.
- Main flow: A Search context read that filters by visible boards and pages (Lead decision L20).
- No-op / rejection / concurrency / retry: None.
- UI states: command palette group.
- Rules: Product Search (100); spec DCREQ217.
- Acceptance: Given a hidden board, then its comments never appear.
- Evidence: BE `ICommentSearchFacts` / `CommentSearchFactsAdapter` (a parameterized `(content #>> '{}') ~ pattern` match on live comments of the workspace, joined to live, unarchived pages the caller can read and to live items of unarchived Boards the caller can read; newest first, at most five; excerpt `SearchExcerpt.Around` on the comment's plain text), `CommandSearch` returns `comments` with the author, target key and title, Board and Space, migration `AddCommentContentSearchIndex` (GIN trigram on the expression, created CONCURRENTLY) · FE `buildPalette` comment group and filter tab (`PALETTE_ALL_COMMENT_LIMIT` 3 on Tất cả), `commentRow` (author: “excerpt”, “trên KEY title” or “trên trang title”, time at the end, “↵ Mở bình luận”), `toSearchComments` destinations, mock `commandSearch` comments · Design Col-Search-Comments, Col-Search-Comments-Tab (canvas v267) · Tests `CommandSearchQueryHandlerTests.CommentsAreMapped_…_UCCOLG16`, Integration `ACommentOnAHiddenBoardsItem_NeverAppears_…_UCCOLG16` (member, owner and guest; index definition; excerpt), `command-build.unit.test.ts`, `command-palette-view.unit.test.ts`, `use-command-search.unit.test.ts`, mock `command-search.unit.test.ts` · Real e2e none
- State: DONE — Built 2026-11-30: ⌘K search answers `comments` (five newest, on readable Items of readable Boards and readable Docs, matched without diacritics through the trigram expression index `ix_comments_content_trgm`); the palette lists them after Boards (three on Tất cả, all on the Bình luận tab) and opens the Item on its Board or the Doc (artboards Col-Search-Comments, Col-Search-Comments-Tab). Proof: CommandSearchQueryHandlerTests, CommandSearchVisibilityIntegrationTests.ACommentOnAHiddenBoardsItem_NeverAppears_… (member, owner and guest, real Postgres 2026-12-06), command-build.unit, command-palette-view.unit, use-command-search.unit. Under the 2026-11-19 DoD (no real-stack e2e).

### Capability H: COL-008 Collaboration hardening

### UC-COL-H01 Duplicate comment submit has one effect
- Capability: H, COL-008 Collaboration hardening
- Actors and permission: Any commenter.
- Preconditions: A client-generated Idempotency-Key per submit (Lead decision L5).
- Input: Idempotency-Key header.
- Output: The same key returns the first comment id; no second comment, mention or notification.
- Main flow: WithIdempotencyKey on the comment create routes and IIdempotentRequest on the command, as follow and upload already do.
- No-op / rejection / concurrency / retry: A key reused with a different body: 409 (platform rule).
- UI states: pending state disables Send; offline retry is safe.
- Rules: Product COL-008, COL-025; team COL-008; spec DCREQ159, DCREQ219.
- Acceptance: Given a double click, then one comment exists.
- Evidence: BE `CreateCommentEndpoint` maps both create routes `.WithIdempotencyKey()` and `CreateCommentCommand` is `IIdempotentRequest`, so a key replays the first result · FE items: `update-composer.tsx` keeps one key per draft for two minutes; pages: `useCreateComment` takes its key from `createCommentActionKeys` (one key per text, place, reply target and mentions until a success) · Design none · Tests `comment-draft.component.test.tsx` (items), `comment-action-keys.unit.test.ts` (pages: a repeat reuses the key, a success forgets it, another text is another action, the key is sent) · Real e2e none
- Closing proof (2026-12-06): `CollaborationLifecycleRealtimeAppRoleTests.ADoubleSubmitUnderOneKey_IsOneComment_AndTheKeyWithAnotherBodyIsRefused` (PostgreSQL, application role, items and pages: two posts under one key answer the same status and body and store one comment; the key with another text answers 409 and stores none).
- State: DONE — A double submit has one effect: both create routes take an Idempotency-Key, a replay answers what the first call answered (the same comment id, one stored comment, one mention and notification), and a key reused with a different body is refused with 409 (the platform rule for a payload mismatch, `IdempotencyPayloadMismatch`; the use case said 422). The item composer keeps one key per draft and the page composer one per text, place, reply target and mentions until a success, so a double click or an offline retry is safe. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-H02 Competing edits carry an expected version
- Capability: H, COL-008 Collaboration hardening
- Actors and permission: Author, resolver.
- Preconditions: The client sends the version it read.
- Input: ExpectedVersion on edit, delete, resolve and reopen.
- Output: A stale write changes nothing and answers 412 with the current comment.
- Main flow: CommentDto gains Version; commands check it.
- No-op / rejection / concurrency / retry: 412.
- UI states: conflict state with the current text.
- Rules: Product Comment edit; RULE concurrency (NRX); team COL-008.
- Acceptance: Given two edits from version 3, then the second gets 412.
- Evidence: BE `UpdateCommentCommand`, `DeleteCommentCommand`, `ResolveCommentCommand` and `ReopenCommentCommand` are `IExpectedVersionRequest` (resolve and reopen take `expectedVersion` in the query since 2026-11-28; `ExpectedVersionTargetMap` binds all four to `collaboration.comment`); `CommentDto.Version` is read by the clients · FE docs (`comment.api.ts`, `use-resolve-comment`, `use-reopen-comment`, read again on settle) and items (`setCardUpdateResolved`, `comments-column.tsx` passes `update.version`) send the version they read · Design none · Tests `CommentExpectedVersionTests`, `ExpectedVersionArchitectureTests`, `GovernanceResourcePermissionFlowTests.ResolveThenReopen_FromTheSameVersion_TheSecondIsRefusedAsStale_AndTheThreadStaysResolved` (PostgreSQL), `page-comment-resolve.unit.test.ts`, `item-comment-resolve.unit.test.ts`, `comment-resolve.component.test.tsx` · Real e2e none
- State: DONE — All four writes carry the expected version and a stale one changes nothing and answers 412; the clients read again on settle and show the current comment, the page and item resolve paths send the version they read, and the architecture test pins the four commands to `collaboration.comment`. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-H03 Concurrent reactions and follows do not duplicate
- Capability: H, COL-008 Collaboration hardening
- Actors and permission: Any person.
- Preconditions: None.
- Input: Two simultaneous identical requests.
- Output: One row. A unique index on (target, user, emoji) for reactions and (target, user) for watchers settles the race.
- Main flow: Migration plus insert that treats a unique violation as success.
- No-op / rejection / concurrency / retry: None.
- UI states: none.
- Rules: Product COL-009, Reaction retry, COL-016; spec DCREQ159, DCREQ177.
- Acceptance: Given two parallel PUT requests, then the count is 1.
- Evidence: BE unique indexes ux_reactions_user_target_emoji (migration 20261028120000_AddReactionUniqueness) and ux_resource_watchers_user_target (migration 20261025105721_AddResourceWatcherUniqueness); PostgresReactionWriteLock and PostgresWatcherWriteLock take an advisory lock before the existence check; FollowBoardItemCommandHandler, AddReactionCommandHandler · FE none · Design none · Tests backend/tests/Notrelix.Integration.Tests/Collaboration/ConcurrentCollaborationInsertIntegrationTests.cs (8 racers for a reaction, 8 for a follow); backend/tests/Notrelix.Application.Tests/Features/Collaboration/FollowBoardItemTests.cs; backend/tests/Notrelix.Domain.Tests/Collaboration/Reactions/ReactionDuplicateTests.cs (Domain only) · Real e2e none
- State: DONE — Two simultaneous identical requests leave one row: the unique indexes (`ux_reactions_user_target_emoji`, `ux_resource_watchers_user_target`) are the backstop and an advisory lock before the existence check makes the racing request wait, see the committed row and succeed as a no-op, so the client never sees an error. Decision (2026-12-06): the lock is the success path and the unique violation stays an error (409), because it can then only mean something bypassed the lock. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-H04 Comment content is safe to render
- Capability: H, COL-008 Collaboration hardening
- Actors and permission: Any reader.
- Preconditions: None.
- Input: ContentMd.
- Output: Content is Markdown text; raw HTML is never rendered; links get rel noopener and only http, https and mailto schemes; mentions render from ids.
- Main flow: Server trims and limits length; clients render through one safe renderer (Lead decision L22).
- No-op / rejection / concurrency / retry: Over 10,000 characters: 400.
- UI states: rendered text (a URL stays text; link chips are not offered).
- Rules: Product COL-029, Content sanitization (98).
- Acceptance: Given `<script>` in a comment, then it shows as text.
- Evidence: BE backend/src/Notrelix.Domain/Collaboration/Comments/Comment.cs (MaxContentLength), CreateCommentCommandValidator.cs, UpdateCommentCommandValidator.cs · FE packages/product/work-management/web/src/components/card-popup/markdown.tsx (links), comments/comments-column.tsx (plain text) · Design none · Tests backend/tests/Notrelix.Application.Tests/Features/Collaboration/CommentContentLengthTests.cs; frontend/packages/product/work-management/web/src/components/card-popup/__tests__/markdown-link-safety.unit.test.tsx; .../card-popup/comments/__tests__/comments-column.component.test.tsx · Real e2e none
- State: DONE — Content is safe to render: the server trims and limits to 10,000 characters (400 beyond), comments render as plain text so `<script>` shows as text, mentions render from ids, and the shared Markdown renderer used by the card allows only http, https and mailto links with `rel=noopener` (javascript:, data:, vbscript: and file: are not links). Decision (2026-12-06): a URL in a comment stays plain text and link chips are not offered; plain text is the safe renderer and nothing asked for chips. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-H05 Rate limits and abuse controls
- Capability: H, COL-008 Collaboration hardening
- Actors and permission: Any caller.
- Preconditions: None.
- Input: Bursts of comments, reactions or uploads.
- Output: 429 with retry-after beyond 30 comments, 60 reactions and 20 uploads per person per minute per Workspace (Lead decision L15).
- Main flow: Rate limit policies on the Collaboration routes.
- No-op / rejection / concurrency / retry: 429.
- UI states: toast with wait time.
- Rules: Product Abuse controls (97); spec DCREQ216.
- Acceptance: Given 31 comments in a minute, then the 31st gets 429.
- Evidence: BE `CollaborationRateLimiter` (`Features/Collaboration/RateLimits/`) on the shared `IRateLimitService`, partition `person:{user}:workspace:{workspace}`, defaults bound from `RateLimiting:Collaboration` (Comment 30, React 60, Upload 20 per 60 s), fail open when the store cannot answer; called first in `CreateCommentCommandHandler`, `AddReactionCommandHandler`, `UploadBoardItemAttachmentCommandHandler` and `UploadPageAttachmentCommandHandler` (a keyed replay is answered by the pipeline and not counted); `TooManyRequestsException` maps to 429 with Retry-After and rule code `rate-limited` · FE none: the composers keep the text on a failed send · Design none · Tests `CollaborationRateLimiterTests` (policy names, L15 limits, partition, refusal with the store's wait, fail open), `CommentReactionTests` (a refused comment or reaction stores nothing; an allowed one is counted once), `CollaborationRateLimitWiringTests` (the API container builds all four handlers with the limiter); the API suite raises the limits through `RateLimitTestSettings.Generous` after the shipped 20-upload limit refused the 21st upload of `AttachmentFileEndpointTests` · Real e2e none
- Closing proof (2026-12-06): `collaboration-rate-limit.component.test.tsx` (the toast names the limited action and the wait, reads a long wait in minutes rounded up, speaks Vietnamese, and stays quiet for another feature's 429 and any other refusal); the limiter itself by `CollaborationRateLimiterTests`, `CommentReactionTests` and `CollaborationRateLimitWiringTests` as above.
- State: DONE — Beyond 30 comments, 60 reactions or 20 uploads a minute for one person in one Workspace the handler answers 429 with `Retry-After`, the problem body carrying the policy and the wait, and the web app shows one toast that names what was limited and how long to wait ("You are commenting too fast", "Try again in 12 s.", vi and en); the composer keeps the person's text. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-H06 A mention retry notifies once
- Capability: H, COL-008 Collaboration hardening
- Actors and permission: System.
- Preconditions: Redelivery of mention-created.
- Input: Same event twice.
- Output: One notification per (mention, person) by deduplication key.
- Main flow: MentionCreatedNotificationConsumer reads the key before insert.
- No-op / rejection / concurrency / retry: Second delivery ignored.
- UI states: none.
- Rules: Product COL-008, COL-018.
- Acceptance: Given two deliveries, then one entry.
- Evidence: BE MentionCreatedNotificationConsumer (dedupe by DeduplicationKey); unique index not confirmed · FE none · Design none · Tests none direct · Real e2e none
- Closing proof (2026-12-06): `MentionCreatedNotificationConsumerTests` (race and non-dedup violation) and `ConcurrentCollaborationInsertIntegrationTests` (concurrent delivery on PostgreSQL, run in CI).
- State: DONE — A redelivery of a mention notifies once per (mention, person): the consumer treats a unique violation on `ux_notifications_items_dedup` (SQLSTATE 23505) as a no-op and still throws on any other violation; the unique index is in the schema baseline. Accepted under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-COL-H07 Provider comment sync maps through Collaboration operations
- Capability: H, COL-008 Collaboration hardening
- Actors and permission: An integration (provider adapter).
- Preconditions: Approved provider mapping.
- Input: External comment and identity.
- Output: A Collaboration comment created through the normal command with an integration actor.
- Main flow: Owned by Integrations.
- No-op / rejection / concurrency / retry: Unmapped identity: refused.
- UI states: none.
- Rules: Product Integrations (103), Activity actor (64); spec DCREQ218.
- Acceptance: Not defined.
- Evidence: BE none · FE none · Design none · Tests none · Real e2e none
- State: IMPLEMENTING — The integration execution principal is decided and built (an integration runs as the person who connected it, limited to their own permissions at run time: `IIntegrationExecutionPrincipal`, [automation-integrations.md](automation-integrations.md)). The provider comment adapter that would call it does not exist yet.

### UC-COL-H08 Guest and public comments
- Capability: H, COL-008 Collaboration hardening
- Actors and permission: Anonymous or public-link visitors.
- Preconditions: None.
- Input: Comment through a share link.
- Output: Not offered.
- Main flow: None.
- No-op / rejection / concurrency / retry: Refused.
- UI states: none.
- Rules: Product Abuse controls (97); owner-only question: anonymous public execution principal.
- Acceptance: Not defined.
- Evidence: BE none · FE none · Design none · Tests none · Real e2e none
- State: DEFINED — owner decision 2026-12-11 (register 8): anonymous commenting stays out until abuse controls exist; the anonymous principal is the read-only share-link visitor.

### Endpoints with no use case

None. Every route under `backend/src/Notrelix.API/Endpoints/Collaboration/` (35 routes) appears in an Evidence line above. `backend/src/Notrelix.Application/Features/Notifications/` holds only the email-verification and workspace-invitation link builders; they belong to Identity and Workspaces, not to this context. The workspace activity route `/api/v1/workspaces/{workspaceId}/activity` is owned by Workspaces ([workspaces.md](workspaces.md)).

Design ids are file names of artboards on the owner's canvas (`18L4jUXGfdXh7Wn9YQvA2x`); where no Collaboration artboard exists the line says none.

## 4. Product decisions applied

- Product decision (owner, 2026-10-12): COL-030, a mention of someone who cannot view the source notifies nobody and grants nothing (collaboration.md already records it).
- Product decision (owner, 2026-10-23): D15, the notification preference matrix is Collaboration-owned, with seven types and two channels and the defaults in collaboration.md (already recorded there).
- Product decision (owner, 2026-10-26): item 4 and item 10, page images and files are Collaboration attachments with target `documents.page`; upload and delete need edit on the page; list and content need view; no base64 and no public URL.
- Product decision (owner, 2026-10-26): item 12, a mention inside a page block notifies the person once when newly added in a saved edit, only if they can view the page, never the writer; removing it retracts nothing.
- Product decision (owner, 2026-10-26): item 19, the last-editor-leaves snapshot waits for a presence signal.
- Product decision (owner, 2026-10-26): items 20 and 24, comment delete is offered only to the author in the docs panel while the backend still authorizes; resolved threads hide behind Show resolved; reopen is a real command with the same permission as resolve (resolver, comment author or page editor), no expected version, no-op on an active thread.
- Product decision (owner, 2026-10-26): item 34, replying to a mention is a comment on its thread plus Inbox read; the phone bell shows the workspace Inbox unread count and opens the Inbox.
- Product decision (owner, 2026-10-26): item 35, nudge sends each assignee an Inbox notification, at most once per item per sender per 24 hours, never to self.
- Product decision (owner, 2026-10-26): item 39, the card shows the comment count.
- Product decision (owner, 2026-10-26): item 42, item-comment @ suggestions list only people who can view the board; a mention of someone who cannot is kept as text and sends nothing.
- Product decision (owner, 2026-10-26): item 50, comments and attachments move with an item moved to another board.
- Product decision (owner, 2026-10-27): item 56, item history is Collaboration-owned, append-only, one row per source event id, read by GET /board-items/{id}/activity with ViewBoard, page size capped at 100; sensitive values are never copied; comments stay in the Updates tab.
- Product decision (owner, 2026-10-28): items 59 and 60, reactions use a fixed palette of six emoji, one per emoji per person per comment, toggled by click, commenter and up, no realtime push in the first cut; replies are one level deep.
- Product decision (owner, 2026-10-30): item 78.1 and 78.2, being assigned makes the person a watcher; item notifications with a producer are mention, assigned to me, comment on a watched item, status change on a watched item, due within 24 hours, approval requested or decided, nudge and new form submission.
- Lead decision (2026-10-30) L1: only the author edits or deletes a comment; resolve and reopen need the thread starter, a previous resolver or edit right on the target; deleting another person's comment (moderation) is BLOCKED on Governance (UC-COL-C02).
- Lead decision (2026-10-30) L2: comment edit, delete, resolve and reopen carry the expected version (412 on stale); edit accepts MentionedUserIds, and only newly added people are notified.
- Lead decision (2026-10-30) L3: deleting a top-level comment that has replies keeps the thread under the placeholder "This comment was deleted"; without replies it disappears; the deleted text is never returned.
- Lead decision (2026-10-30) L4: comment lists page by cursor, 50 top-level threads per page with their replies.
- Lead decision (2026-10-30) L5: comment create takes an Idempotency-Key header like follow and upload.
- Lead decision (2026-10-30) L6: page comments get the same reactions and palette as item comments.
- Lead decision (2026-10-30) L7: a person may follow a page; commenting on or being mentioned in a page follows it; page comment mentions need view access to the page; page followers are notified of new comments.
- Lead decision (2026-10-30) L8: a reply notifies the parent comment's author and earlier participants with type watching, never the replier.
- Lead decision (2026-10-30) L9: a trashed or archived item or page hides its comments, reactions, attachments and watchers and brings them back on restore; at purge Collaboration purges them; Activity rows and sent notifications stay.
- Lead decision (2026-10-30) L10: read or done notifications are deleted after 180 days, any notification after 365 days.
- Lead decision (2026-10-30) L12: a snooze lasts up to 365 days and new activity does not cancel it; presets are one hour, tomorrow, next week and a date.
- Lead decision (2026-10-30) L13: quiet hours and pause hold email and push only; in-app entries still arrive. Built after email exists.
- Lead decision (2026-10-30) L14: email and digest delivery stay out of the current cut until Platform or Integrations names a provider path.
- Lead decision (2026-10-30) L15: rate limits per person per Workspace per minute: 30 comments, 60 reactions, 20 uploads.
- Lead decision (2026-10-30) L16: presence lives in the realtime gateway (memory or Redis), heartbeat 20 seconds, expiry 45 seconds; the PresenceSession table is not used for live presence.
- Lead decision (2026-10-30) L17: read state is a per-user, per-target monotonic boundary on the last read comment; the unread count is derived (comments after it, not own, not deleted).
- Lead decision (2026-10-30) L18: a Team mention fans out at delivery time to members who can view the source.
- Lead decision (2026-10-30) L19: mentions of a Page or a Board are not offered; only User and Team.
- Lead decision (2026-10-30) L20: comment search is derived at query time and filtered by the caller's visible boards and pages.
- Lead decision (2026-10-30) L21: the comment length limit is 10,000 characters after trim, in Domain and validator alike.
- Lead decision (2026-10-30) L22: comment content is Markdown text; raw HTML is never rendered; links allow http, https and mailto and open with noopener.
- Lead decision (2026-10-30) L23: attachments stay attached to the item or page, not to a single comment; no malware scan in this cut; link attachments accept only http and https.
- Lead decision (2026-10-30) L24: archive and dismiss of a notification are the same as Done; the stored ArchivedAt and DismissedAt columns stay unused.
- Lead decision (2026-11-29) L25 (closes the UC-COL-F01 and F02 questions): the purge, not the trash, removes collaboration data. Each purge job (items, boards, pages) calls Collaboration's published purge port for the targets it hard-deletes, inside its own transaction, so a purge can never leave orphans or be lost; the port deletes the targets' comments with their reactions, their attachments (stored objects queued for deletion), watchers and read states, idempotently. Soft-deleted items get their own purge job on the same 30-day window (owner decision 3). No purge integration event is published. A deleted block needs no event: its comments stay on the page as history, without the block anchor.
- Lead decision (2026-11-29, revised 2026-11-30) L26 (closes the UC-COL-C04 question): GOV-030 stands as the owner tightened it on 2026-10-31 (security first). A Guest reads what was explicitly shared with them and never comments, on an item or a page alike: without access the target is NotFound, with access a comment is Forbidden. Comments by outside people come only with the future catalog flag GOV-030 names, as its own use case.
- Lead decision (2026-11-29) L27 (closes the UC-COL-C06 question): C06 is the size and type policy only; a malware scan is a separate future use case and does not hold C06.
- Lead decision (2026-11-29) L28 (closes the UC-COL-G02 question): a card or list counts live comments, replies and resolved threads included; a deleted comment, a placeholder kept for its replies included, is not counted. Unread (L17) uses the same live set minus the viewer's own.
- Lead decision (2026-11-29) L29 (closes the UC-COL-B18 question): no target-contract registry. Collaboration keeps its fixed kinds; a new kind is a code change that adds its contract and a locator test (YAGNI until a third kind exists).

## 5. Canonical updates required

Text that [collaboration.md](../../product/collaboration.md) must absorb (the owner decisions 20, 24, 34, 56, 59, 60 and 78 are not yet in it):

- Comment authorization: the author edits and deletes own comments; resolve and reopen need the thread starter, a previous resolver or edit right on the target; moderation delete needs a Governance permission still to be named. Edit, delete, resolve and reopen carry the expected version (L1, L2).
- Comment delete: a top-level comment with replies stays as a placeholder; without replies it disappears (L3). This closes COL-006 for threads.
- Comment query: cursor pages of 50 threads (L4). Create takes an Idempotency-Key (L5). Length 10,000 (L21). Content is safe Markdown (L22).
- Reactions: fixed palette of six, one per emoji per person per comment, items and pages (decisions 59 and L6); uniqueness is enforced by a unique index.
- Watchers: assigned and creator become watchers (decision 78.1); a person may follow a page, commenting on a page follows it (L7).
- Notifications: producers are mention, assigned, comment on watched item, status change on watched item, due within 24 hours, approval, nudge, page comment to followers, reply to my comment (decisions 78.2, L7, L8). Mention delivery re-checks view access (COL-030). Email, digest and quiet hours wait (L13, L14).
- Inbox: states inbox, done and snoozed; snooze up to 365 days and not cancelled by new activity; mute by thread; archive and dismiss mean Done (decision 34, L12, L24).
- Target deletion: hide on trash or archive, restore on restore, purge at purge; Activity and sent notifications stay (L9). Notification retention 180 and 365 days (L10).
- Presence: gateway-held, heartbeat 20 seconds, expiry 45 seconds (L16). Read state: monotonic boundary, derived count (L17).
- Mentions: User and Team only; Team fans out at delivery (L18, L19).
- Attachments: item and page targets, not comment-level; link schemes http and https; rate limits (L15, L23).
- Activity: item history is Collaboration-owned (decision 56), read-only, English fallback phrase plus a language-neutral change.
- Move the Inbox list query from Work Management to Collaboration (code placement, not a product change).

Fix in code before the catalog can reach DONE: the authorization defects in section 1.3, the missing unique indexes (RLS-safe migration), the page mention view check and the delivery-time recheck.

## 6. Not covered

Free-standing chat (channels, direct and group conversations, messages, threads) is owned by Chat: see `docs/workstreams/use-cases/chat.md`. Chat unread and presence are UC-CHT-C08, C09 and D01, not UC-COL-E02 and E03.


| Product section or checklist | Disposition |
|---|---|
| Sections 1 to 7 (mission, owns, does not own, target, COL-001, COL-002) | Covered as rules by UC-COL-A01, A02, B18, C05. |
| Sections 8 to 19 (comment, content, reply, anchor, edit, delete, status) | UC-COL-A01 to A08, H04. |
| Sections 20 to 25 (mentions) | UC-COL-B01 to B05, D04, H06. |
| Sections 26 to 29 (reactions) | UC-COL-A09 to A11, H03. |
| Sections 30 to 35 (attachments) | UC-COL-B06 to B12, C06, F03. Upload states pending, uploaded, failed, removed: only the failed row and the stored result exist in the UI; a durable pending state is deliberately not modelled (an upload is one request). Signed upload URLs are not used (decision L23). |
| Sections 36 to 42 (presence, cursor) | UC-COL-E03, E04. |
| Sections 43 to 47 (read state) | UC-COL-G14. |
| Sections 48 to 51 (watchers) | UC-COL-B13 to B17. |
| Sections 52 to 59 (notifications, preferences) | UC-COL-D04 to D14, G03 to G13. Provider delivery state separate from read state: UC-COL-D13 (no delivery path yet). |
| Sections 60 to 65 (activity) | UC-COL-D01 to D03, D09. Activity actor kinds Automation, Integration and System: only User actors exist today; listed under UC-COL-D10 and H07. |
| Sections 66 to 71 (target registry, scope, authorization) | UC-COL-B18, C01 to C05. |
| Sections 72 to 75 (author versus moderator, privacy) | UC-COL-C01, C02, B05, G03. |
| Sections 76 to 83 (realtime, optimistic) | UC-COL-E01 to E05, G15, H01. Optimistic reaction and comment: UC-COL-A09, A10 UI states. |
| Sections 84 to 95 (deletion, retention, identity, thread, edit history) | UC-COL-F01 to F07, A06. Comment edit history (section 95, DCREQ215) is deliberately not built: only an edited mark is shown; add a use case if the owner asks for history. |
| Sections 96 to 99 (histories purpose-specific, abuse, sanitization) | UC-COL-H04, H05, H08; histories are separate by design (D01 and G07 do not merge them). |
| Sections 100 to 108 (search, analytics, automation, integrations, neighbours) | UC-COL-G16, D10, H07. Analytics consumption is Analytics' use case ([analytics.md](analytics.md)). |
| Sections 109 to 123 (source alignment, change impact, checklists, stop conditions) | Not use cases. The comment checklist maps to A01 to A08; the notification checklist to D04 to D14; the presence checklist to E03; the read and watch checklist to B13 to B17 and G14. |
| Mentions of type Page and Board | Deliberately not offered (decision L19). |
| Comment-level attachments | Deliberately not offered (decision L23); attachments belong to the item or page. |
| Account-level policy over notification types and urgency (section 58) | Not built; needs an Account policy owner ([accounts.md](accounts.md)). |

## Lane decisions

Decisions taken by the delivery lanes under the owner's delegation, one line each: date, use case, decision, reason.

- 2026-12-13, UC-COL-E04: not built and stays DEFINED; build order is the document project of UC-DCT-K03 first (ADR, Yjs document server, editor binding), then this use case as the Yjs awareness channel on the existing realtime gateway: only people who can edit the page may join it, access is re-read at join and on revoke, the signal is rate limited and never stored, and the cursor label needs a drawn board before any screen. Reason: a cursor or typing signal has nothing to point at until a shared document exists, and the owner scheduled that project after the Billing money path (register 9), which has not started.
- 2026-12-31, UC-COL-E04: built on Yjs awareness in the collab server, not on the realtime gateway (SYS-ADR-003), with the cursor drawn from existing tokens without a board.
- 2026-12-13, UC-COL-H07: stays IMPLEMENTING and is not built here; build order is (1) the provider comment adapter in the Integrations catalog with its identity map from an external author to a workspace member, (2) a Collaboration command that creates the comment through the normal create path under `IIntegrationExecutionPrincipal` with an integration actor in Activity, (3) the refusal of an unmapped author. Reason: the principal exists, but Collaboration has no caller and no provider offers comment sync yet, so a command without its adapter could not be exercised end to end, and the adapter belongs to the Integrations lane.
- 2026-12-13, UC-COL-H08: stays DEFINED and is not built; build order is the share-link visitor principal (UC-GOV-G03), then the per-link and per-IP rate limit, then the abuse controls (spam handling and a moderation queue), and only then an anonymous comment command. Reason: the owner decided on 2026-12-11 (register 8) that anonymous commenting stays out until abuse controls exist, and none of the three exists.
