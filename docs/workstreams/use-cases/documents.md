---
document_id: WRK-UC-DOCUMENTS
document_type: workstream-use-case-catalog
status: active
owner: documents-collaboration-team
applies_to:
  - documents
  - pages
  - blocks
  - document-versions
  - document-templates
  - use-case-catalog
  - capability-acceptance
evidence:
  - docs/workstreams/use-cases/README.md
  - docs/product/documents.md
  - docs/workstreams/teams/documents-collaboration.md
  - docs/workstreams/executions/documents-collaboration/documents-collaboration.spec.md
  - docs/workstreams/executions/documents-collaboration/documents-collaboration.tests.md
  - docs/workstreams/executions/documents-collaboration/documents-collaboration.certification.md
  - backend/src/Notrelix.API/Endpoints/Documents/
  - backend/src/Notrelix.Application/Features/Documents/
  - backend/src/Notrelix.Domain/Documents/
  - frontend/packages/product/docs/
  - frontend/e2e/real/documents.real.e2e.spec.ts
  - frontend/e2e/real/documents-trash-links.real.e2e.spec.ts
review_on:
  - page-lifecycle-change
  - block-type-change
  - hierarchy-or-ordering-change
  - document-versioning-change
  - document-template-change
  - capability-state-change
---

# Use cases: Documents

Product meaning: [documents](../../product/documents.md). Team: [documents-collaboration](../teams/documents-collaboration.md). Execution pack: spec (removed; see git history), tests (removed; see git history), certification (removed; see git history). Permission and role meaning: [governance](../../product/governance.md). Comments, mentions delivery, attachments, presence and notifications are Collaboration use cases: see [collaboration.md](collaboration.md). Board items and the links from items to pages are Work Management use cases: see [work-management.md](work-management.md).

Id note: the product doc has rules `DCT-001` to `DCT-031`, and the team spec reuses `DCT-001` to `DCT-012` as capability numbers. In this file "product rule DCT-n" always means the product rule and "capability n" means the team capability. Requirement ids `DCREQ001` to `DCREQ191` are cited from the pack, not restated.

# 1. Assessment

## 1.1 Capability map

Letters follow the Documents list in the team spec (section 4): A Page lifecycle, B Page hierarchy, C Page move / reparent, D Block lifecycle, E Block types and content contract, F Block ordering, G Document query and loading, H Editor state reconciliation, I Document permissions, J Document events and activity, K Document realtime, L Recovery and conflict hardening. The product doc also covers versions and history, templates, import and export, resource links, search and mobile reading; they sit under the capability that owns their behaviour (versions under J and L, templates, import and export under A, search and links under G, mobile under H).

| Letter | Capability                       | Use cases | DEFINED | IMPLEMENTING | INTEGRATING | HARDENING | DONE | BLOCKED |
| ------ | -------------------------------- | --------- | ------- | ------------ | ----------- | --------- | ---- | ------- |
| A      | Page lifecycle                   | 17        | 0       | 0            | 5           | 0         | 10   | 2       |
| B      | Page hierarchy                   | 5         | 0       | 0            | 1           | 1         | 3    | 0       |
| C      | Page move / reparent             | 3         | 0       | 0            | 0           | 0         | 3    | 0       |
| D      | Block lifecycle                  | 6         | 0       | 0            | 1           | 1         | 4    | 0       |
| E      | Block types and content contract | 9         | 1       | 0            | 3           | 1         | 4    | 0       |
| F      | Block ordering                   | 4         | 0       | 0            | 0           | 0         | 4    | 0       |
| G      | Document query and loading       | 7         | 0       | 0            | 1           | 6         | 0    | 0       |
| H      | Editor state reconciliation      | 8         | 0       | 0            | 2           | 5         | 1    | 0       |
| I      | Document permissions             | 7         | 1       | 0            | 1           | 2         | 3    | 0       |
| J      | Document events and activity     | 8         | 0       | 0            | 2           | 4         | 2    | 0       |
| K      | Document realtime                | 3         | 0       | 0            | 0           | 2         | 1    | 0 |
| L      | Recovery and conflict hardening  | 5         | 1       | 0            | 1           | 3         | 0    | 0       |
|        | Total                            | 82        | 3       | 0            | 17          | 25        | 35   | 2 |

The table above is counted from the rows below (recounted 2026-11-30); a use case is DONE only when the owner has checked it. History: on 2026-11-09 no use case was DONE, and 20 were HARDENING because a `frontend/e2e/real` spec drives them against the real backend: `documents.real.e2e.spec.ts` (create, write a block, rename, reload, share, guest sees it only after sharing), `documents-trash-links.real.e2e.spec.ts` (trash, restore, delete for good, page reference and backlink) and `documents-structure.real.e2e.spec.ts` (move a page under another with its version, a stale or circular move refused, trash with children and restore, reorder and delete a block against its version; this spec calls the routes, it does not click the screens). Everything else that has both backend and frontend code is INTEGRATING. On 2026-11-09 six more moved to HARDENING on code reading alone (E02, E03, F03, H06, H08, K02); no e2e was run for them, and their State lines say so. The same day nine more moved to HARDENING on tests (B03, B05, D03, D05, F01, I02, I04, L02, L03): the Application tests were run, the integration tests were written for CI, and no e2e was run.

## 1.2 The ten most important gaps

1. Real end-to-end proof covers 20 of 82 use cases. Versions, restore, templates, import, export, move to space, search, stale-write rebase and mobile have only unit, component and mock e2e proof.
2. Trashing a page leaves its child pages active; the tree then shows them as roots. Subtree trash, restore and delete are undefined in code (UC-DCT-A08).
3. Moving a page under another parent cannot be done: the handler throws `NotImplementedException` and there is no route (UC-DCT-C02). The cycle rule is therefore unreachable (UC-DCT-B04).
4. Competing writes without an expected version: block reorder, page rename and single block delete are fixed (UC-DCT-F02, A02, D04). Reorder also accepts client-made sort keys, which breaks "ordering is server-authoritative", and announces no page save, so reorders create no automatic version and no live refresh.
5. Rename is authorized with `ManageBoard`, a Work Management action, and three stubs do the same (UC-DCT-I02).
6. No bounds: block count per page, page count per list and tree, version list, trash list and backlinks are all unbounded reads (UC-DCT-G02, G06, J05).
7. No idempotency for creates (page, template, version, page from template) (UC-DCT-L04).
8. Page visibility Public was decided and built 2026-12-06 (UC-DCT-A15) and favorites were decided 2026-12-06 (UC-DCT-A16); live co-editing (UC-DCT-K03) is decided 2026-12-11 (register 9): a separate Yjs project after the Billing money path; the retention rule for A17 and L05 is decided 2026-11-01 and not built; live co-editing needs an ADR (UC-DCT-K03).
9. Only three integration events exist (`PageCreated`, `PageArchived`, `PageBlocksSaved`); rename, move, restore, delete and block facts reach no consumer, so Automation, Analytics and page activity cannot be built (UC-DCT-J02, J08). The page's realtime frame is produced since 2026-11-27 (UC-DCT-K01); writes made with ExecuteUpdate still send none.
10. Import and convert-to-task are multi-write client orchestrations that can leave an empty page or an unlinked line; offline editing, unknown block types and revoked-access behaviour have no UI (UC-DCT-A13, D06, H04, E09, I07). The canvas has no artboard for the trash dialog, version history, templates, import and export dialogs, table and media blocks or the conflict notice.

## 1.3 Defects in shipped code

| #   | Defect                                                                                                                                                                   | Where                                                                                                                                                                                    |
| --- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 1   | Fixed for rename: `UpdatePage` (owner decision 2026-10-30), expected version, dead request fields removed; the page icon is still UC-DCT-A03                             | `backend/src/Notrelix.Application/Features/Documents/Pages/Commands/UpdatePage/UpdatePage.cs`, `backend/src/Notrelix.API/Endpoints/Documents/Pages/Commands/UpdatePageEndpoint.cs`       |
| 2   | Dead handlers that throw `NotImplementedException` (the move handler is now built, UC-DCT-C02)                                                                           | `.../PublishPage/PublishPage.cs`, `.../SetPageDeadline/SetPageDeadline.cs` (under `backend/src/Notrelix.Application/Features/Documents/`)                                                |
| 3   | `GET /pages/{pageId}/history` always returns an empty list; the frontend still calls it                                                                                  | `.../Pages/Queries/GetPageHistory/GetPageHistory.cs`, `frontend/packages/product/docs/state/src/api/history.api.ts`                                                                      |
| 4   | Fixed: reorder names the version of each block, the server makes the key (a client key must lie between the siblings named), and one page save is announced (UC-DCT-F02) | `.../Blocks/Commands/ReorderBlocks/ReorderBlocks.cs`                                                                                                                                     |
| 5   | Fixed: single block delete takes the expected version and deletes the blocks under it, like the batch (UC-DCT-D04)                                                       | `.../Blocks/Commands/DeleteBlock/DeleteBlock.cs`                                                                                                                                         |
| 6   | Fixed: trash, restore and permanent delete work on the subtree (UC-DCT-A08)                                                                                              | `.../Pages/Commands/ArchivePage/ArchivePage.cs`, `.../Pages/Queries/GetPageTree/GetPageTree.cs`                                                                                          |
| 7   | Fixed for create, edit, delete, batch and reorder: the handler refuses a trashed page (UC-DCT-D05)                                                                       | `.../Blocks/Commands/*`                                                                                                                                                                  |
| 8   | Unbounded reads                                                                                                                                                          | `.../Pages/Queries/GetWorkspacePages`, `GetPageTree`, `GetTrashedPages`, `GetPageBacklinks`, `.../Versions/Queries/ListPageVersions`, `.../Blocks/Queries/GetPageBlocks`                 |
| 9   | No idempotency on creates                                                                                                                                                | `CreatePage`, `CreatePageFromTemplate`, `CreatePageTemplate`, `CreatePageVersion` handlers                                                                                               |
| 10  | Removed (LD29): `ResourceLink` aggregate, table and events had no command, query or route                                                                                               | `backend/src/Notrelix.Domain/Documents/ResourceLinks/`, `backend/src/Notrelix.Infrastructure/Data/Configurations/Documents/ResourceLinkConfiguration.cs`                                 |
| 11  | Template aggregate can archive and publish, but no command or route exists; templates can only be created and listed                                                     | `backend/src/Notrelix.Domain/Documents/Templates/`                                                                                                                                       |
| 12  | `PageCreated` and `PageArchived` consumers only log                                                                                                                      | `backend/src/Notrelix.Infrastructure/Messaging/Consumers/Documents/DocumentsStubConsumers.cs`                                                                                            |
| 13  | Frontend: favorite toggle is a no-op that logs a warning; permission read falls back to a `/pages/{id}/permissions` route that does not exist                            | `frontend/packages/product/docs/state/src/api/favorite.api.ts`, `.../api/page-extras.api.ts`                                                                                             |
| 14  | Frontend: import, duplicate and convert-to-task are several writes; a failure part-way leaves an empty page or an unlinked line                                          | `frontend/packages/product/docs/state/src/api/import.api.ts`, `.../api/page-extras.api.ts`, `onDuplicatePage` in `frontend/packages/product/docs/web/src/components/doc-page-screen.tsx` |

Mock-only frontend paths: none of the Docs screens depends on a mock-only endpoint except the dead calls in defect 13; the mock e2e specs (`docs-page`, `documents`, `design-fidelity-docs`, `real-pages-detail-docs-command`) run against mock handlers and do not prove the backend.

## 1.4 Enterprise baseline

Compared with Notion, Confluence and Google Docs (public help pages; features beyond what these pages state were not verified):

| Capability                                                                                                                                                                            | Leaders | Notrelix today                                                                                               |
| ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------- | ------------------------------------------------------------------------------------------------------------ |
| Export a page as PDF, HTML or Markdown; with subpages; whole workspace in the background ([Notion: export your content](https://www.notion.com/help/export-your-content))             | yes     | Page export in the browser (Markdown, HTML, print to PDF); subtree and workspace export missing (UC-DCT-A14) |
| Page history listing every saved version, compare two versions, restore (Confluence: [view page information](https://confluence.atlassian.com/doc/view-page-information-139408.html)) | yes     | List, view, restore with a guard; compare missing (UC-DCT-J07)                                               |
| Named versions that can be filtered (Google Docs: [version history essentials](https://www.techrepublic.com/article/version-history-essentials-for-google-docs-sheets-and-slides/))   | yes     | Named and automatic entries exist; no filter, rename or delete of a named entry                              |
| Page-level restrictions shown on the page (Confluence page information)                                                                                                               | yes     | Share dialog through Governance (UC-DCT-I03)                                                                 |
| Templates managed by an owner                                                                                                                                                         | yes     | Create and use only (UC-DCT-A12)                                                                             |
| Search inside page text                                                                                                                                                               | yes     | Title only (UC-DCT-G07)                                                                                      |
| Live co-editing                                                                                                                                                                       | yes | Shared document (SYS-ADR-003), cursors and typing (UC-DCT-K03, UC-COL-E04) |

Table-stakes use cases added from this comparison: UC-DCT-A12, A14 (subtree and workspace part), G06, G07, J07.

# 2. Index

Capability letters: see section 1.1. Columns BE and FE say whether code exists: `yes` (route or screen exists and is used), `partial` (part exists or is a stub), `none`. Design names the canvas artboard (the canvas is [claude.ai artifact 18L4jUXGfdXh7Wn9YQvA2x](https://claude.ai/artifact/18L4jUXGfdXh7Wn9YQvA2x)); `none` means no artboard draws it. The Docs artboards are Final-Docs-2, Final-Docs-2-Dem (night), Final-Docs-2-320, Final-Docs-2-320-Sheet, Final-Docs-2-Notes (measures), Final-M-Docs, Final-Share, Final-M-Share and Final-Command; Final-Docs is superseded by Final-Docs-2 (decision 75) and was removed from the canvas on 2026-11-03. Real e2e is `real` when a `frontend/e2e/real` spec drives the use case.

| ID         | Use case                                                   | Capability | Actors                                          | BE      | FE      | Design                  | Real e2e | State       | Gap                                                                                                                                                                                                                                                                                            |
| ---------- | ---------------------------------------------------------- | ---------- | ----------------------------------------------- | ------- | ------- | ----------------------- | -------- | ----------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| UC-DCT-A01 | Create a page                                              | A          | Editor of the parent or space, workspace member | yes     | yes     | Final-Docs-2            | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-A02 | Rename a page                                              | A          | Editor                                          | partial | yes     | Final-Docs-2            | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-A03 | Set a page icon                                            | A          | Editor                                          | yes     | partial | Final-Docs-2            | none     | DONE | Icon picker on the page head; pending, offline, 400, 412, read-only and trashed states drawn |
| UC-DCT-A04 | Move a page to the trash                                   | A          | Editor                                          | yes     | yes     | Final-Docs-2            | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-A05 | Restore a page from the trash                              | A          | Editor                                          | yes     | yes     | Final-Docs-2            | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-A06 | Delete a trashed page permanently                          | A          | Manager                                         | yes     | yes     | Final-Docs-2            | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-A07 | Browse the trash                                           | A          | Viewer of a trashed page                        | yes     | yes     | none                    | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-A08 | Trash or delete a page that has children                   | A          | Editor, Manager                                 | yes     | yes     | none                    | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-A09 | Duplicate a page                                           | A          | Editor                                          | yes     | yes     | none                    | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-A10 | Save a page as a template                                  | A          | Editor                                          | yes     | yes     | none                    | none     | DONE | Lead decision: a template is visible to every workspace member; the dialog says so before saving |
| UC-DCT-A11 | Create a page from a template                              | A          | Editor of the target                            | yes     | yes     | none                    | real     | DONE | Template gallery loading, error with retry, empty, 403 and dropped-block notice drawn |
| UC-DCT-A12 | Rename, archive or delete a template (enterprise baseline) | A          | Template creator, Workspace Admin               | yes     | yes     | none                    | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-A13 | Import a file as a new page                                | A          | Editor of the target                            | partial | yes     | none                    | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-A14 | Export a page, a subtree or a workspace                    | A          | Viewer; Admin for workspace                     | none    | partial | none                    | none     | DONE | Lead decision (revises LD22): subtree and workspace export are a browser-built ZIP of Markdown from the caller's own reads |
| UC-DCT-A15 | Set page visibility                                        | A          | Whoever may share the page; Owner/Admin for the switch | yes     | yes     | Final-Share (Governance) | none     | DONE | Owner decision 2026-12-06: public read-only page link (link-only, noindex, 256-bit token stored hashed, workspace switch off by default); proven on real PostgreSQL |
| UC-DCT-A16 | Favorite a page                                            | A          | Any viewer                                      | none    | partial | none                    | none     | DONE | Lead decision: a favorite is a Workspaces navigation pin (WX-DEC-011); star in the page bar; dead Documents stub removed |
| UC-DCT-A17 | Retain and purge deleted pages | A | System | yes | none | none | none | DONE | Pages, docs rows and Collaboration rows purged; no search projection exists; backups age out |
| UC-DCT-B01 | Show the page tree                                         | B          | Workspace member                                | yes     | yes     | Final-Docs-2            | none     | DONE | Tree from the page list (LD30 revised); loading and failed rows with Retry drawn; list refetches on tab focus. Lazy children by parent ship with paged G02 reads |
| UC-DCT-B02 | Create a child page                                        | B          | Editor of the parent                            | yes     | yes     | Final-Docs-2            | none     | DONE        | none |
| UC-DCT-B03 | Show the breadcrumb                                        | B          | Viewer                                          | yes     | yes     | Final-Docs-2            | none     | DONE | Handler tests cover path, hidden and collapsed crumbs; title-only fallback while loading or failed |
| UC-DCT-B04 | Refuse a cycle or a foreign parent                         | B          | System                                          | yes     | partial | none                    | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-B05 | Limit nesting depth                                        | B          | System                                          | yes     | partial | none                    | none     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-C01 | Move a root page and its subtree to a space                | C          | Editor of the page and of the space             | yes     | yes     | Final-Docs-2            | none     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-C02 | Move a page under another parent                           | C          | Editor of the page, Editor of the new parent    | yes     | yes     | none                    | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-C03 | Refuse a move to another workspace                         | C          | System                                          | none    | none    | none                    | none     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-D01 | Add a block                                                | D          | Editor                                          | yes     | yes     | Final-Docs-2            | real     | DONE        | set DONE by the document blocks pull request, see the Evidence line                                                                                                                                                                                                                            |
| UC-DCT-D02 | Edit a block                                               | D          | Editor                                          | yes     | yes     | Final-Docs-2            | real     | DONE        | set DONE by the document blocks pull request, see the Evidence line                                                                                                                                                                                                                            |
| UC-DCT-D03 | Save several blocks as one change                          | D          | Editor                                          | yes     | yes     | Final-Docs-2            | none     | DONE        | set DONE by the document blocks pull request, see the Evidence line                                                                                                                                                                                                                            |
| UC-DCT-D04 | Delete a block                                             | D          | Editor                                          | yes     | yes     | Final-Docs-2            | real     | DONE | Block menu with Delete and an Undo toast; version-checked cascade delete |
| UC-DCT-D05 | Refuse edits to a trashed page                             | D          | System                                          | yes     | partial | none                    | none     | DONE        | set DONE by the document blocks pull request, see the Evidence line                                                                                                                                                                                                                            |
| UC-DCT-D06 | Convert a checklist line to a task                         | D          | Editor with item-create right                   | partial | yes     | Final-Docs-2            | none     | DONE | Lead decision: three separate writes kept (product doc section 20); retry finishes without a second task |
| UC-DCT-E01 | Write rich text with marks                                 | E          | Editor                                          | yes     | yes     | Final-Docs-2            | real     | DONE        | set DONE by the document blocks pull request, see the Evidence line                                                                                                                                                                                                                            |
| UC-DCT-E02 | Change a block's type                                      | E          | Editor                                          | yes     | yes     | Final-Docs-2            | none     | DONE        | set DONE by the document blocks pull request, see the Evidence line                                                                                                                                                                                                                            |
| UC-DCT-E03 | Use structured blocks                                      | E          | Editor                                          | yes     | yes     | Final-Docs-2            | none     | DONE        | set DONE by the document blocks pull request, see the Evidence line                                                                                                                                                                                                                            |
| UC-DCT-E04 | Use a table block                                          | E          | Editor                                          | yes     | yes     | none                    | none     | DONE | Table menu, cell runs and stale-table recovery tested |
| UC-DCT-E05 | Add an image, file or video block                          | E          | Editor                                          | yes     | yes     | none                    | none     | DONE | Video block built; upload progress, error, retry, forbidden and read-only drawn for image, file and video |
| UC-DCT-E06 | Embed a board in a page                                    | E          | Editor                                          | yes     | yes     | none                    | none     | DONE | Lead decision: no write-time target check (LD7, LD27); reader re-check shows unavailable |
| UC-DCT-E07 | Reference another page                                     | E          | Editor                                          | yes     | yes     | Final-Docs-2            | real     | DONE | Lead decision: page id shape checked at write time only; reader sees unavailable for any other target |
| UC-DCT-E08 | Mention a person in a page                                 | E          | Editor                                          | yes     | yes     | Final-Docs-2            | none     | DONE | DONE — suggestion list comes from the Collaboration read and offers only people who can view the page (UC-COL-B05). Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof) |
| UC-DCT-E09 | Open a block type this client does not know                | E          | Any viewer                                      | partial | partial | none                    | none     | DONE | Unknown type kept as an unsupported block; read-only placeholder on web and mobile; never written |
| UC-DCT-F01 | Insert a block between two blocks                          | F          | Editor                                          | yes     | yes     | Final-Docs-2            | none     | DONE        | set DONE by the document blocks pull request, see the Evidence line                                                                                                                                                                                                                            |
| UC-DCT-F02 | Reorder blocks                                             | F          | Editor                                          | yes     | yes     | none                    | real     | DONE        | set DONE by the document blocks pull request, see the Evidence line                                                                                                                                                                                                                            |
| UC-DCT-F03 | Nest or un-nest a block                                    | F          | Editor                                          | yes     | yes     | none                    | none     | DONE        | set DONE by the document blocks pull request, see the Evidence line                                                                                                                                                                                                                            |
| UC-DCT-F04 | Insert many blocks densely                                 | F          | Editor                                          | yes     | none    | none                    | none     | DONE        | set DONE by the document blocks pull request, see the Evidence line                                                                                                                                                                                                                            |
| UC-DCT-G01 | Open a page                                                | G          | Viewer                                          | yes     | yes     | Final-Docs-2            | real     | DONE        | Blocks read in one answer (cap 5 000 holds); trashed page still opens; 1-px diff                                                                                                                                                                                                               |
| UC-DCT-G02 | List the pages of a workspace                              | G          | Workspace member                                | yes     | yes     | none                    | none     | DONE        | Built: cursor paging; real e2e owner                                                                                                                                                                                                                                                           |
| UC-DCT-G03 | Search pages by title                                      | G          | Workspace member                                | yes     | yes     | Final-Command           | none     | DONE        | Decision 2026-11-15: keep the title match as it is; the index follows the body-search projection (UC-DCT-G07). Real e2e none                                                                                                                                                                   |
| UC-DCT-G04 | Read the pages that reference this page                    | G          | Viewer                                          | yes     | yes     | Final-Docs-2            | real     | DONE        | Bounded at 200; 1-px diff of the Liên kết tab                                                                                                                                                                                                                                                  |
| UC-DCT-G05 | Show the tasks and boards linked to a page                 | G          | Viewer                                          | yes     | yes     | Final-Docs-2            | none     | DONE        | ResourceLink removed (LD29): the aggregate, its events and the `docs.resource_links` table are gone (migration `DropDocumentsResourceLinks`); links stay Work Management's                                                                                                                                                                                                                                      |
| UC-DCT-G06 | Load a very large page (enterprise baseline)               | G          | Viewer                                          | yes     | yes     | none                    | none     | DONE        | Cap of 5 000, cursor of 1 000 and first-window render built (web, mobile, mock); owner check, no real e2e                                                                                                                                                                                      |
| UC-DCT-G07 | Search inside page text (enterprise baseline)              | G          | Workspace member                                | yes     | yes     | Command palette         | none     | DONE        | Built 2026-11-30: ⌘K finds pages by their text after title matches, with an excerpt; owner check, no real e2e                                                                                                                                                                                  |
| UC-DCT-H01 | Autosave edits and show the saved state                    | H          | Editor                                          | yes     | yes     | Final-Docs-2            | real     | DONE        | Real e2e passed (autosave, refused write with Retry, offline); axe clean; undrawn bar states only partly reviewed                                                                                                                                                                              |
| UC-DCT-H02 | Rebase after a stale save                                  | H          | Editor                                          | yes     | yes     | none                    | real     | DONE        | Real e2e with a second session passed; conflict notice undrawn and not reviewed                                                                                                                                                                                                                |
| UC-DCT-H03 | Roll back a failed optimistic write                        | H          | Editor                                          | yes     | yes     | none                    | none     | DONE        | Built: create, delete and reorder hooks patch the list at once and roll back (`block-mutation-rollback.unit.test.ts`). Decision 2026-11-15: the editor keeps a rejected block until Retry; no artboard for the error toast                                                                     |
| UC-DCT-H04 | Edit while offline                                         | H          | Editor                                          | none    | yes     | none                    | real     | DONE        | Offline bar, import off and resend proven in a real e2e; bar frames partly reviewed                                                                                                                                                                                                            |
| UC-DCT-H05 | Find and replace in a page                                 | H          | Editor                                          | none    | yes     | none                    | real     | DONE        | Real e2e passed (replace all in one batch, no matches); undrawn, partly reviewed                                                                                                                                                                                                               |
| UC-DCT-H06 | Read a page on a phone app                                 | H          | Viewer                                          | yes     | yes     | Final-M-Docs            | none     | DONE        | Built (verified by reading code 2026-11-09, not run): GetPageEndpoint.cs, ListPageBlocksEndpoint.cs, mobile-document-screen.tsx, docs-mobile-screen.mobile.test.tsx. Remaining: owner tests by hand.                                                                                           |
| UC-DCT-H07 | Use the 320 px page and its overflow sheet                 | H          | Viewer, Editor                                  | yes     | yes     | Final-Docs-2-320        | none     | DONE        | Panel closed by default on a phone; 320 chrome measured against the board and does not match (44 px targets, menu row)                                                                                                                                                                         |
| UC-DCT-H08 | Edit with keyboard and screen reader                       | H          | Editor                                          | none    | yes     | Final-Docs-2            | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-I01 | See a page only when allowed                               | I          | Viewer                                          | yes     | yes     | Final-Docs-2            | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-I02 | Edit only with edit permission                             | I          | Editor                                          | yes     | yes     | Final-Docs-2            | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-I03 | Share a page with a member                                 | I          | Manager                                         | yes     | yes     | Final-Share             | real     | DONE | Owned and proven by Governance; the dead /pages/{id}/permissions fallback is deleted |
| UC-DCT-I04 | Creator becomes Manager                                    | I          | Creator                                         | yes     | none    | none                    | real     | DONE        | none                                                                                                                                                                                                                                                                                           |
| UC-DCT-I05 | Embedding a board never shares it                          | I          | System                                          | partial | partial | none                    | none     | DONE | Proven on real Postgres on the app role: page access, edit or share never opens an embedded board |
| UC-DCT-I06 | Read-only and trashed page states                          | I          | Viewer                                          | partial | partial | Final-Docs-2            | none     | DONE | Trashed page stays readable with a trash banner and Restore for ArchivePage; writes refused |
| UC-DCT-I07 | Lose access while the page is open                         | I          | Editor                                          | none    | yes     | Doc-Page-Var-LostAccess | none     | DONE | Lost access locks the editor, keeps text copyable, stops live; accepted under the 2026-11-19 DoD |
| UC-DCT-J01 | Announce a saved or created page | J | System | yes | none | none | none | DONE | Proven on the real outbox: create, edit and reorder stage one page.blocks-saved; a no-op save stages none |
| UC-DCT-J02 | Announce rename, move, restore and delete | J | System | yes | none | none | none | DONE | Rename, move, Space change, restore and delete proven once each on the real outbox |
| UC-DCT-J03 | Capture an automatic version                               | J          | System                                          | yes     | yes     | none                    | none     | DONE | 10-minute and five-quiet-minutes capture proven on the real stack; no artboard needed under the DoD |
| UC-DCT-J04 | Save a named version                                       | J          | Editor                                          | yes     | yes     | Doc-Ver                 | real     | DONE | Retry with the same key returns the same entry; one key per save (block already DONE) |
| UC-DCT-J05 | Browse the version history                                 | J          | Viewer                                          | yes     | yes     | Doc-Ver                 | real     | DONE        | set DONE by the version history pull request, see the Evidence line                                                                                                                                                                                                                            |
| UC-DCT-J06 | View a version                                             | J          | Viewer                                          | yes     | yes     | Doc-Ver                 | real     | DONE        | set DONE by the version history pull request, see the Evidence line                                                                                                                                                                                                                            |
| UC-DCT-J07 | Compare two versions (enterprise baseline)                 | J          | Viewer                                          | yes     | yes     | Doc-Version-Compare     | none     | DONE | Side-by-side compare (LD21) built; accepted under the 2026-11-19 DoD |
| UC-DCT-J08 | Read page activity | J | Viewer | yes | yes | none | none | DONE | Activity feed proven (#879); empty history route retired; header reads the newest activity |
| UC-DCT-K01 | See other people's changes on an open page                 | K          | Viewer                                          | yes     | yes     | none                    | none     | DONE | Page stream authorized by ViewPage; a block save announces page:<id>; accepted under the 2026-11-19 DoD |
| UC-DCT-K02 | Recover after a dropped connection                         | K          | Viewer                                          | partial | yes     | none                    | none     | DONE | Reconnect refetches the stored blocks; unit-tested |
| UC-DCT-K03 | Edit together with live cursors                            | K          | Editor                                          | yes | yes | code | real e2e | DONE | Two editors write one page at once through a shared document; the stored page follows it. |
| UC-DCT-L01 | Restore a version with the guard                           | L          | Editor                                          | yes     | yes     | Doc-Ver                 | real     | DONE | Restore checks today's schema and replays once per key (block already DONE) |
| UC-DCT-L02 | Refuse a stale block write                                 | L          | Editor                                          | yes     | yes     | none                    | none     | DONE | Stale 412 for update, delete, reorder, batch and restore; nothing changed |
| UC-DCT-L03 | Apply a batch completely or not at all                     | L          | Editor                                          | yes     | yes     | none                    | none     | DONE | Batch rolls back as a whole on PostgreSQL |
| UC-DCT-L04 | Retry a create without a second effect                     | L          | Editor                                          | yes     | yes     | none                    | none     | DONE | Page create replays per key; repeated block id with the same content answers the stored block |
| UC-DCT-L05 | Retain and delete the dependents of a page                 | L          | System                                          | none    | none    | none                    | none     | DONE | Page and workspace purges remove every dependent row; templates outlive the page; backups age out |

## 2.1 Endpoint coverage

Every route under `backend/src/Notrelix.API/Endpoints/Documents/` appears in at least one use case.

| Route                                                                     | Use cases                 |
| ------------------------------------------------------------------------- | ------------------------- |
| `GET /api/v1/workspaces/{workspaceId}/pages`                              | UC-DCT-G02                |
| `GET /api/v1/workspaces/{workspaceId}/pages/tree`                         | UC-DCT-B01                |
| `GET /api/v1/workspaces/{workspaceId}/pages/search`                       | UC-DCT-G03                |
| `GET /api/v1/workspaces/{workspaceId}/pages/trash`                        | UC-DCT-A07                |
| `POST /api/v1/workspaces/{workspaceId}/pages`                             | UC-DCT-A01, B02, A09, A13 |
| `GET /api/v1/pages/{pageId}`                                              | UC-DCT-G01, I01, I06      |
| `PATCH /api/v1/pages/{pageId}`                                            | UC-DCT-A02, A03           |
| `POST /api/v1/pages/{pageId}/archive`                                     | UC-DCT-A04, A08           |
| `POST /api/v1/pages/{pageId}/restore`                                     | UC-DCT-A05                |
| `DELETE /api/v1/pages/{pageId}`                                           | UC-DCT-A06, A08           |
| `GET /api/v1/pages/{pageId}/breadcrumb`                                   | UC-DCT-B03                |
| `GET /api/v1/pages/{pageId}/history`                                      | UC-DCT-J08                |
| `GET /api/v1/pages/{pageId}/activity`                                     | UC-DCT-J08                |
| `GET /api/v1/pages/{pageId}/backlinks`                                    | UC-DCT-G04, E07           |
| `POST /api/v1/pages/{pageId}/move`                                        | UC-DCT-C02, B04, B05      |
| `POST /api/v1/pages/{pageId}/move-to-space`                               | UC-DCT-C01, C03           |
| `GET /api/v1/pages/{pageId}/blocks`                                       | UC-DCT-G01, G06           |
| `POST /api/v1/pages/{pageId}/blocks`                                      | UC-DCT-D01, F01           |
| `POST /api/v1/pages/{pageId}/blocks/batch`                                | UC-DCT-D03, L03           |
| `PATCH /api/v1/pages/{pageId}/blocks/{blockId}`                           | UC-DCT-D02, E01, E02, L02 |
| `DELETE /api/v1/pages/{pageId}/blocks/{blockId}`                          | UC-DCT-D04                |
| `POST /api/v1/blocks/reorder`                                             | UC-DCT-F02, F03           |
| `GET /api/v1/pages/{pageId}/versions`                                     | UC-DCT-J05                |
| `GET /api/v1/pages/{pageId}/versions/{versionId}`                         | UC-DCT-J06                |
| `POST /api/v1/pages/{pageId}/versions`                                    | UC-DCT-J04                |
| `POST /api/v1/pages/{pageId}/versions/{versionId}/restore`                | UC-DCT-L01                |
| `GET /api/v1/workspaces/{workspaceId}/page-templates`                     | UC-DCT-A11                |
| `POST /api/v1/workspaces/{workspaceId}/page-templates`                    | UC-DCT-A10                |
| `POST /api/v1/workspaces/{workspaceId}/page-templates/{templateId}/pages` | UC-DCT-A11                |

Endpoints with no use case: none.

# 3. Use cases

## Capability A: Page lifecycle

Team capability 1 (team id DCT-001). Requirements `DCREQ001` to `DCREQ005`, `DCREQ113` to `DCREQ116`, `DCREQ135`, `DCREQ138`, `DCREQ139`, `DCREQ142` to `DCREQ146`.

### UC-DCT-A01 Create a page

- Capability: A Page lifecycle
- Actors and permission: a workspace member. `CreatePage` on the parent page when a parent is named, else on the Space, else on the workspace.
- Preconditions: the workspace is active; the parent is an active page of the same workspace; the Space is active.
- Input: `title` (1 to 500 characters after trim), optional `parentId`, optional `spaceId`. A parent decides the Space; `spaceId` is ignored when a parent is named.
- Output: a new page with a new id, version 1, status Active, in the caller's workspace and account; the creator is granted Manager on it; `PageCreated` is announced. The response is the new page id with `201`.
- Main flow: 1. The person chooses New page in the sidebar, a Space, or under a page. 2. The client posts the title. 3. The server authorizes against the placement, creates the page and the Manager grant in one unit of work. 4. The client opens the new page and focuses the title.
- No-op / rejection / concurrency / retry: an empty or over-long title is `400`; a missing, archived or foreign parent is `404`; a person without the right gets the same `404` as for a missing page; an archived Space is refused. Create is never a no-op. A retry of the same request creates a second page today (see UC-DCT-L04).
- UI states: loading (creating), validation error (title), permission denied (hidden New page), pending, conflict not applicable, offline (create disabled with a notice).
- Rules: product doc sections 7 to 9 (product rules DCT-001, DCT-002, DCT-005); GOV-028 placement authorization.
- Acceptance: Given an Editor of a Space, When they create a page in it, Then the page exists in that Space and they are its Manager. Given a viewer of the Space, When they post a create, Then the answer is `404` and nothing is stored. Given a parent in another workspace, When posted, Then `404`.
- Evidence: BE `POST /api/v1/workspaces/{workspaceId}/pages` (requires `Idempotency-Key`; `[IdempotencyOperation("documents.pages.create-page.v1")]` on `CreatePageCommand`, replay for 24 hours), `CreatePageCommandHandler` · FE `useCreatePage`, `DocPageScreen`, `useCreateResource` (one key per creation attempt, reset when the name changes) · Design Final-Docs-2 · Tests `CreatePageTargetPolicyMatrixTests`, `PageTests`, `PageCreatedOutboxEvidenceTests` · Real e2e `documents.real.e2e.spec.ts`
- State: DONE (2026-11-16). Real e2e on the real stack 2026-11-16: `frontend/e2e/real/documents-move-dialogs.real.e2e.spec.ts` 4 of 4 and `frontend/e2e/real/documents-page-lifecycle.real.e2e.spec.ts` 3 of 3 (create replay with one key, conflicting body refused, title bounds 400, rename +1, same title no-op, stale 412, outsider and guest identical 404 with the same body). Unit and handler tests: `CreatePageTargetPolicyMatrixTests`, `UpdatePageHandlerTests`; the Final-Docs-2 frame is held by `frontend/e2e/mock/design-fidelity-docs.mock.e2e.spec.ts` (no new UI).

### UC-DCT-A02 Rename a page

- Capability: A Page lifecycle
- Actors and permission: Editor of the page. Target permission `UpdatePage`; shipped code asks for `ManageBoard` (defect, see Part 1).
- Preconditions: the page is active (not in the trash).
- Input: `title` (1 to 500 characters after trim), `expectedVersion` (the page version the editor read, lead decision LD6).
- Output: the page title changes, page version +1, `PageRenamed` raised; breadcrumb, tree and search results show the new title after refetch.
- Main flow: 1. The person edits the page title in place. 2. On blur or Enter the client patches the title with the version it read. 3. The server renames and returns. 4. The client updates the tree and breadcrumb.
- No-op / rejection / concurrency / retry: the same title (after trim) is a semantic no-op: no version bump, no event. A trashed page is refused (`Documents_Page_CannotRenameArchived`). A stale `expectedVersion` is `412` with the current page; the client reloads the title and tells the person. Retry with the same body after success is a no-op.
- UI states: loading, validation error, read-only, conflict, pending, permission denied, offline.
- Rules: product doc section 9 and product rule DCT-025; `DCREQ113`, `DCREQ136`, `DCREQ137`.
- Acceptance: Given a title change, When patched, Then version +1 and one `PageRenamed`. Given the same title, Then no version change. Given a stale version, Then `412` and the title is unchanged. Given a Viewer, Then `404`.
- Evidence: BE `PATCH /api/v1/pages/{pageId}` (body `title`, `expectedVersion`; the dead `iconType`, `iconValue`, `coverUrl` fields are gone), `UpdatePageCommand` is authorized as `UpdatePage` and adds `IExpectedVersionRequest` (registered in `ExpectedVersionTargetMap`), `UpdatePageCommandHandler` · FE `useDocEditor.updateTitle` (sends the cached page version; on 412 it reads the page, treats an already applied rename as success, otherwise shows the stored title and the notice `header.titleConflict`) · Design Final-Docs-2 · Tests `PageTests`, `PageRulesTests`, `ExpectedVersionArchitectureTests` · Real e2e `documents.real.e2e.spec.ts`
- State: DONE (2026-11-16). Real e2e on the real stack 2026-11-16: `frontend/e2e/real/documents-move-dialogs.real.e2e.spec.ts` 4 of 4 and `frontend/e2e/real/documents-page-lifecycle.real.e2e.spec.ts` 3 of 3 (create replay with one key, conflicting body refused, title bounds 400, rename +1, same title no-op, stale 412, outsider and guest identical 404 with the same body). Unit and handler tests: `CreatePageTargetPolicyMatrixTests`, `UpdatePageHandlerTests`; the Final-Docs-2 frame is held by `frontend/e2e/mock/design-fidelity-docs.mock.e2e.spec.ts` (no new UI).

### UC-DCT-A03 Set a page icon

- Capability: A Page lifecycle
- Actors and permission: Editor of the page (`UpdatePage`).
- Preconditions: the page is active.
- Input: `icon` (one emoji or icon token, at most 32 characters; empty clears it), `expectedVersion`. Cover images are deferred (lead decision LD8).
- Output: icon stored on the page, version +1, shown in tree, breadcrumb, backlinks and page head.
- Main flow: 1. The person opens the icon picker on the page head. 2. The client patches `icon`. 3. Tree and head update.
- No-op / rejection / concurrency / retry: the same icon is a no-op; unknown or over-long token is `400`; stale version is `412`; trashed page refused.
- UI states: loading, validation error, read-only, conflict, pending.
- Rules: product doc section 7 (Page title and metadata); `DCREQ113`.
- Acceptance: Given an Editor, When they pick an icon, Then the tree and head show it after reload. Given a Viewer, Then no picker is offered.
- Evidence: BE `PATCH /api/v1/pages/{pageId}` (request has `icon` and `cover` fields that the endpoint does not forward), `Page.Icon` · FE `UpdatePagePayload` · Design Final-Docs-2 (icon shown, picker not drawn) · Tests `UpdatePageHandlerTests`, `page-update-icon.unit.test.ts` · Real e2e `documents-page-lifecycle.real.e2e.spec.ts` (icon steps)
- State: DONE — the page head draws the icon above the title; an Editor opens an emoji popover from it (or from "Add icon" on hover or focus when the page has the default icon) with Remove icon; the write carries `expectedVersion`; pending, offline, invalid (`400`), conflict (`412`, the stored page replaces the cached one), forbidden and trashed are each said in the popover; a Viewer sees the icon and no picker; head, tree, list and breadcrumb refresh (`useDocEditor.updateIcon`). Lead decision: the server default icon reads as no icon. Tests `doc-page-icon.interaction.component.test.tsx` (7), `doc-icon-editor.component.test.tsx` (9), `UpdatePageHandlerTests`, `page-update-icon.unit.test.ts`.

### UC-DCT-A04 Move a page to the trash

- Capability: A Page lifecycle
- Actors and permission: Editor of the page (`ArchivePage`).
- Preconditions: the page is active.
- Input: none (page id in the route).
- Output: status Archived, version +1, `PageArchived` announced; the page leaves the tree, lists, search and page reads; it appears in the trash list.
- Main flow: 1. File menu, Move to trash. 2. The client posts archive. 3. The page disappears from the sidebar and the client opens the workspace docs home.
- No-op / rejection / concurrency / retry: an already trashed page is a no-op (no version, no event). A person without the right gets `404`. Retry is safe.
- UI states: pending, permission denied, offline, destructive confirmation not required (reversible), undo toast with Restore.
- Rules: product doc sections 10, 11 (product rule DCT-003); `DCREQ004`; decision LD1 for children.
- Acceptance: Given an active page, When trashed, Then `GET /pages/{id}` is `404` and the trash list holds it. Given it is trashed again, Then no second event.
- Evidence: BE `POST /api/v1/pages/{pageId}/archive`, `ArchivePageCommandHandler` archives the page and every active descendant with one archive time in one unit of work through `IPageSubtreeStore`; `IPageSubtreeAuthorizer` first evaluates `ArchivePage` for every descendant it would change and one refused page refuses the whole operation (`403` `documents.page.subtree-not-permitted`, generic message, no count); an already trashed page is a no-op · FE `useArchivePage`, File menu, `pagesBelow` count, `DocTrashConfirmDialogSurface` when pages sit under the page, toast with Undo (`host.notify` action restores and reopens the page) · Design Final-Docs-2 (confirmation and toast not drawn) · Tests `ArchivePageCommandHandlerTests`, `PageTrashHandlerTests`, `PageArchivedOutboxEvidenceTests` · Real e2e `documents-trash-links.real.e2e.spec.ts`
- State: DONE (2026-11-14). Real e2e on the real stack: `documents-move-dialogs.real.e2e.spec.ts` 4 of 4 (Move to dialog, breadcrumb, refused Space, depth limit by create and by move, create replay, rename), `documents-structure.real.e2e.spec.ts` 3 of 3 and `documents-trash-links.real.e2e.spec.ts` 2 of 2 (trash, restore, permanent delete). Undrawn dialogs (move, trash and delete confirmations) checked at 1440, 1024 and 390 px, light and dark, in Vietnamese by the dialog journey: inside the viewport, no horizontal overflow, 44 px targets at 390 px (the dialog buttons and close were 32 px and now are 44 px below the small breakpoint); the screenshots were attached to the run and not eyeballed. Remaining gap outside this line: sidebar drag is not built.

### UC-DCT-A05 Restore a page from the trash

- Capability: A Page lifecycle
- Actors and permission: Editor of the page (`ArchivePage`, same right as trashing).
- Preconditions: the page is in the trash and not deleted for good.
- Input: none.
- Output: status Active, version +1, `PageRestored`; the page is back in the tree under its parent (or at the root when the parent is trashed).
- Main flow: 1. File menu, Open trash. 2. The person chooses the page. 3. The client posts restore and closes the dialog. 4. The page is readable again.
- No-op / rejection / concurrency / retry: restoring an active page is a no-op. A parent that is trashed or gone: the page is restored at the root of its Space (lead decision LD1). Retry is safe.
- UI states: loading, empty trash, pending, permission denied, offline.
- Rules: product doc sections 94, 95 (product rule DCT-030: restore validates current constraints).
- Acceptance: Given a trashed page, When restored, Then `GET /pages/{id}` is `200` and the trash list no longer holds it.
- Evidence: BE `POST /api/v1/pages/{pageId}/restore`, `RestorePageCommandHandler` restores the page and the archived pages that went to the trash with it (same archive time as the page) in one unit of work, after `IPageSubtreeAuthorizer` evaluated `RestorePage` for each of them; a parent that is trashed, deleted or missing brings the page back at the root of its Space (`Page.Unarchive(detachFromParent)`), an archived Space is refused with `409` `workspaces.space.inactive`; an active page is a no-op · FE `useRestorePage`, trash dialog · Design Final-Docs-2 (trash dialog not drawn) · Tests `PageTrashHandlerTests`, `PageTrashTests` · Real e2e `documents-trash-links.real.e2e.spec.ts`
- State: DONE (2026-11-14). Real e2e on the real stack: `documents-move-dialogs.real.e2e.spec.ts` 4 of 4 (Move to dialog, breadcrumb, refused Space, depth limit by create and by move, create replay, rename), `documents-structure.real.e2e.spec.ts` 3 of 3 and `documents-trash-links.real.e2e.spec.ts` 2 of 2 (trash, restore, permanent delete). Undrawn dialogs (move, trash and delete confirmations) checked at 1440, 1024 and 390 px, light and dark, in Vietnamese by the dialog journey: inside the viewport, no horizontal overflow, 44 px targets at 390 px (the dialog buttons and close were 32 px and now are 44 px below the small breakpoint); the screenshots were attached to the run and not eyeballed. Remaining gap outside this line: sidebar drag is not built.

### UC-DCT-A06 Delete a trashed page permanently

- Capability: A Page lifecycle
- Actors and permission: Manager of the page (`DeletePage`).
- Preconditions: the page is in the trash.
- Input: none; the client asks for a second confirmation.
- Output: the page is deleted: reads answer `404`, it leaves the trash list, `PageDeleted` is raised. Rows are marked deleted; physical purge is a separate retention step (UC-DCT-A17).
- Main flow: 1. Trash dialog, Delete permanently. 2. Confirm. 3. The page is gone from the list.
- No-op / rejection / concurrency / retry: an active page is refused (`Documents_Page_NotInTrash`, `400`-class business rule). A repeat on a deleted page is `404`. Retry is safe.
- UI states: destructive confirmation, pending, permission denied, offline.
- Rules: product doc sections 11, 89, 90 (product rules DCT-003, DCT-028); `DCREQ004`.
- Acceptance: Given a trashed page and a Manager, When deleted, Then `GET` is `404`. Given an active page, Then refused and unchanged. Given an Editor who is not Manager, Then `404`.
- Evidence: BE `DELETE /api/v1/pages/{pageId}`, `DeletePageCommandHandler` deletes the page and the pages that went to the trash with it (same archive time) in one unit of work, after `IPageSubtreeAuthorizer` evaluated `DeletePage` for each of them (an active page or a page trashed on its own below it is left alone) · FE `useDeletePage`, trash dialog (note names the subtree) · Design Final-Docs-2 (confirm step not drawn) · Tests `PageTrashHandlerTests`, `PageTrashTests` · Real e2e `documents-trash-links.real.e2e.spec.ts`
- State: DONE (2026-11-14). Real e2e on the real stack: `documents-move-dialogs.real.e2e.spec.ts` 4 of 4 (Move to dialog, breadcrumb, refused Space, depth limit by create and by move, create replay, rename), `documents-structure.real.e2e.spec.ts` 3 of 3 and `documents-trash-links.real.e2e.spec.ts` 2 of 2 (trash, restore, permanent delete). Undrawn dialogs (move, trash and delete confirmations) checked at 1440, 1024 and 390 px, light and dark, in Vietnamese by the dialog journey: inside the viewport, no horizontal overflow, 44 px targets at 390 px (the dialog buttons and close were 32 px and now are 44 px below the small breakpoint); the screenshots were attached to the run and not eyeballed. Remaining gap outside this line: sidebar drag is not built.

### UC-DCT-A07 Browse the trash

- Capability: A Page lifecycle
- Actors and permission: any person who could view the page before it was trashed (`ViewPage` evaluated on the trashed page); the route needs `ViewWorkspace`.
- Preconditions: none.
- Input: none.
- Output: trashed pages the caller may see, newest change first, each with title, Space and trashed time.
- Main flow: 1. File menu, Open trash. 2. The dialog lists the pages.
- No-op / rejection / concurrency / retry: pages the caller may not see are absent, never counted. The list is not paged today.
- UI states: loading, empty ("Trash is empty"), permission denied, offline, error with retry.
- Rules: product doc section 10; `DCREQ025`.
- Acceptance: Given two trashed pages and a person who can see one, When listing, Then one row.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/pages/trash?cursor&limit` answers a `CursorPage<PageDto>` (default 50, at most 200, keyset over last change and id), `GetTrashedPagesQueryHandler` · FE `useTrashedPages` (infinite query), trash dialog with Load more and a list-failed state with retry · Design none · Tests `PageTrashHandlerTests` · Real e2e `documents-trash-links.real.e2e.spec.ts`
- State: DONE (2026-11-14). Real e2e on the real stack: `documents-move-dialogs.real.e2e.spec.ts` 4 of 4 (Move to dialog, breadcrumb, refused Space, depth limit by create and by move, create replay, rename), `documents-structure.real.e2e.spec.ts` 3 of 3 and `documents-trash-links.real.e2e.spec.ts` 2 of 2 (trash, restore, permanent delete). Undrawn dialogs (move, trash and delete confirmations) checked at 1440, 1024 and 390 px, light and dark, in Vietnamese by the dialog journey: inside the viewport, no horizontal overflow, 44 px targets at 390 px (the dialog buttons and close were 32 px and now are 44 px below the small breakpoint); the screenshots were attached to the run and not eyeballed. Remaining gap outside this line: sidebar drag is not built.

### UC-DCT-A08 Trash or delete a page that has children

- Capability: A Page lifecycle
- Actors and permission: Editor (trash), Manager (delete) of the page being acted on.
- Preconditions: the page has child pages.
- Input: as UC-DCT-A04 and UC-DCT-A06.
- Output (lead decision LD1): the whole subtree goes to the trash as one unit, each child keeps its own id and place; restoring the parent restores the subtree; deleting the parent permanently deletes the subtree. A child can be restored alone only when its parent is active.
- Main flow: 1. Trash a page with children. 2. The confirmation (trash) names the count ("and 4 pages under it"). 3. The server marks the page and descendants archived in one unit of work. 4. Restore reverses it.
- No-op / rejection / concurrency / retry: the caller needs the right on the page acted on; a descendant the caller cannot see is still trashed with it and is not named. A page created under it meanwhile is included. Retry is safe.
- UI states: destructive confirmation with count, pending, permission denied.
- Rules: product doc sections 89, 90 (product rule DCT-028: lifecycle workflow, not ORM cascade); `DCREQ004`, `DCREQ006`. New rule in Part 5.
- Acceptance: Given a page with two children, When trashed, Then neither child is in the tree or readable. When the parent is restored, Then both are back.
- Evidence: BE `ArchivePageCommandHandler`, `RestorePageCommandHandler`, `DeletePageCommandHandler` apply the subtree through `IPageSubtreeStore` and `IPageSubtreeAuthorizer` · FE confirmation with the count of visible active pages below (`pagesBelow`, the set the trash changes), undo toast, trash note, the refusal message · Design none · Tests Application `ArchivePageCommandHandlerTests` (5), `PageTrashHandlerTests` (6); Integration `PageTreeShapeIntegrationTests` (7), `PageArchivedOutboxEvidenceTests` (5) · Real e2e `frontend/e2e/real/documents-structure.real.e2e.spec.ts` test 1 (trashing the parent puts the child in the trash list; restoring the parent brings the child back under it)
- State: DONE (2026-11-14). Real e2e on the real stack: `documents-move-dialogs.real.e2e.spec.ts` 4 of 4 (Move to dialog, breadcrumb, refused Space, depth limit by create and by move, create replay, rename), `documents-structure.real.e2e.spec.ts` 3 of 3 and `documents-trash-links.real.e2e.spec.ts` 2 of 2 (trash, restore, permanent delete). Undrawn dialogs (move, trash and delete confirmations) checked at 1440, 1024 and 390 px, light and dark, in Vietnamese by the dialog journey: inside the viewport, no horizontal overflow, 44 px targets at 390 px (the dialog buttons and close were 32 px and now are 44 px below the small breakpoint); the screenshots were attached to the run and not eyeballed. Remaining gap outside this line: sidebar drag is not built.

### UC-DCT-A09 Duplicate a page

- Capability: A Page lifecycle
- Actors and permission: a person who can read the page (`ViewPage`, pipeline) and create a page where the page sits (handler, the rule creating a page there has); outsiders get the identical NotFound.
- Preconditions: the page is active.
- Input: optional `title`; the server default is "Copy of <title>" (lead decision LD7) and the client sends its localized title; `Idempotency-Key` required.
- Output: `{ pageId, droppedBlockCount }`: a new page next to the original with new page and block ids, same Space, parent and icon; the page only, never its subpages (lead decision 2026-11-16: "with subpages" is a later option); text, table and embed blocks copied; images, files and videos not copied (as UC-DCT-A11); comments, versions, attachments and permissions not copied; page references and board embeds still point at their original targets; the caller is Manager of the copy.
- Main flow: 1. File menu, Make a copy. 2. The client saves open edits, then calls `POST /api/v1/workspaces/{workspaceId}/pages/{pageId}/duplicate` once. 3. The copy opens.
- No-op / rejection / concurrency / retry: the page and its blocks are written in one transaction, so a failure leaves no half-made copy. A trashed page or one of another workspace is `404`; a caller who cannot create where the page sits is refused (`403`). A retry with the same key returns the same copy; a new key makes another. A notice names how many blocks were left out.
- UI states: pending toast, notice for dropped blocks, error toast, permission-denied toast, offline (the menu item is unavailable).
- Rules: product doc section 85 (resource links in a copy), product rule DCT-018 analogue; `DCREQ145`; decisions 17.
- Acceptance: Given a page with a table and an image, When duplicated, Then the copy has the table, no image, a notice, and different block ids.
- Evidence: BE `POST /api/v1/workspaces/{workspaceId}/pages/{pageId}/duplicate` (requires `Idempotency-Key`, `documents.pages.duplicate-page.v1`), `DuplicatePageCommandHandler`, `PageBlockCopier` shared with create-from-template · FE `useDuplicatePage` (`createUseDuplicatePage`), `onDuplicatePage` in `DocPageScreen`, copy keys `makeCopyPending`, `makeCopyDone`, `makeCopyDropped`, `makeCopyFailed`, `makeCopyForbidden` · Design the entry point is the drawn File menu item, no new surface; the toasts are the shared component · Tests Application `DuplicatePageHandlerTests` (6); Integration `DuplicatePageIntegrationTests` (3) and the `DocumentsNonMemberNotFoundTests` row "duplicate a page"; FE `page-duplicate.unit.test.ts` (2), mock-backend `docs-history-templates.unit.test.ts` duplicate cases (2) · Real e2e `frontend/e2e/real/documents-duplicate.real.e2e.spec.ts` 1 of 1 (File menu, Make a copy opens the copy titled in Vietnamese with new block ids, the subpage is not copied, a retry by key makes one copy, a new key makes another, an unknown page is `404`, a guest is refused)
- State: DONE (2026-11-16). Remaining limits: toast states were asserted by text on the real stack, not reviewed as screenshots at 1024 and 390 px.

### UC-DCT-A10 Save a page as a template

- Capability: A Page lifecycle
- Actors and permission: Editor of the source page (`UpdatePage`), decision 14.
- Preconditions: the page is active, in the caller's workspace.
- Input: `pageId`, `name`, optional `description`.
- Output: a Published workspace template holding a snapshot of the title, icon and blocks as the page is now; visible to every workspace member in the template list.
- Main flow: 1. File menu, Save as template. 2. Name it. 3. Confirm; a toast says it is saved.
- No-op / rejection / concurrency / retry: empty name is `400`; a page of another workspace is `404`. A second save makes a second template (names need not be unique). Later edits of the page never change the template (product rule DCT-018).
- UI states: validation error, pending, permission denied, offline.
- Rules: product doc sections 53 to 57; `DCREQ135`, `DCREQ138`, `DCREQ139`.
- Acceptance: Given an Editor, When they save, Then the template is listed with the snapshot taken at that time.
- Evidence: BE `POST /api/v1/workspaces/{workspaceId}/page-templates` (requires `Idempotency-Key`, `documents.templates.create-page-template.v1`), `CreatePageTemplateCommandHandler` · FE `useCreatePageTemplate` · Design none · Tests `PageTemplateHandlerTests`, `PageTemplateTests`, `PageHistoryAndTemplatesContractOpenApiTests` · Real e2e none
- State: DONE — lead decision (2026-12-06): a saved template is a snapshot visible to every workspace member in the template list, also to members who cannot read the source page; the Save as template dialog says so in one line before saving. Validation error, pending, permission denied (`403`, save disabled), offline (save blocked) and the success toast are drawn. Tests `doc-save-template.interaction.component.test.tsx` (5), `PageTemplateHandlerTests`, `PageTemplateTests`, `PageHistoryAndTemplatesContractOpenApiTests`.

### UC-DCT-A11 Create a page from a template

- Capability: A Page lifecycle
- Actors and permission: `CreatePage` on the chosen placement.
- Preconditions: the template is Published in the same workspace.
- Input: `templateId` in the route, optional `title`, `parentId`, `spaceId`.
- Output: an ordinary page and ordinary blocks with new ids; the template icon is carried to the page (decision 23); images, files and videos are not copied and `droppedBlockCount` says how many; the caller is Manager.
- Main flow: 1. New page, From template. 2. Pick a template and placement. 3. The page opens; a notice names dropped blocks.
- No-op / rejection / concurrency / retry: unknown, archived or foreign template is `404`. Retry makes another page.
- UI states: loading (gallery), empty (no templates), notice, permission denied, error.
- Rules: product doc section 54 (product rule DCT-018); `DCREQ135`; decisions 14, 17, 23.
- Acceptance: Given a template with an image and a paragraph, When used, Then the page has the paragraph and the result reports 1 dropped block.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/page-templates`, `POST /api/v1/workspaces/{workspaceId}/page-templates/{templateId}/pages` (requires `Idempotency-Key`, `documents.templates.create-page-from-template.v1`), `CreatePageFromTemplateCommandHandler`, `ListPageTemplatesQueryHandler` · FE `useCreatePageFromTemplate`, `usePageTemplates`, `useCreateResource` (one key per attempt, dropped-block toast) · Design none · Tests `PageTemplateHandlerTests` · Real e2e `documents-templates.real.e2e.spec.ts`
- State: DONE — the From template picker of the create dialog draws loading, a failed read with Retry (a blank page stays possible), no templates ("No page template yet. This creates a blank page."), permission denied ("You cannot create a page here.") and the dropped-block notice after create. Tests `create-doc-from-template.interaction.component.test.tsx` (5), `PageTemplateHandlerTests`, real spec `documents-templates.real.e2e.spec.ts`.

### UC-DCT-A12 Rename, archive or delete a template (enterprise baseline)

- Capability: A Page lifecycle
- Actors and permission: the template's creator or a Workspace Admin (lead decision LD9); the permission name is added to Governance.
- Preconditions: the template exists in the workspace.
- Input: new `name` or `description`; archive; delete.
- Output: renamed template; an archived template leaves the gallery but pages already made from it are unchanged; delete removes it.
- Main flow: 1. Template gallery, manage. 2. Choose rename, archive or delete. 3. Confirm delete.
- No-op / rejection / concurrency / retry: same name is a no-op; archiving an archived template is a no-op; stale `expectedVersion` is `412`.
- UI states: destructive confirmation, validation error, permission denied, pending.
- Rules: product doc section 55 (template lifecycle separate from page lifecycle), section 59; `DCREQ138`.
- Acceptance: Given an archived template, When listing, Then it is absent and earlier pages are unchanged.
- Evidence: BE `PATCH /api/v1/workspaces/{workspaceId}/page-templates/{templateId}`, `POST /api/v1/workspaces/{workspaceId}/page-templates/{templateId}/archive`, `DELETE /api/v1/workspaces/{workspaceId}/page-templates/{templateId}?expectedVersion=` (version guarded, `documents.page-template` in `ExpectedVersionTargetMap`), `UpdatePageTemplateCommandHandler`, `ArchivePageTemplateCommandHandler`, `DeletePageTemplateCommandHandler`, `PageTemplateManagers` (creator or active Owner or Admin), list carries `version` and `canManage` · FE `DocTemplatesDialogSurface` (File, Page templates), `createUseManagePageTemplates` · Design none (Work Management has WM-Template-Manage for board templates); undrawn states reviewed in Vietnamese at 1440, 1024 and 390, light and dark: 42 frames (7 states) in `docs-templates-manage.mock.e2e.spec.ts` · Tests `PageTemplateManageHandlerTests` (11), `PageTemplateManageIntegrationTests` (2), `DocumentsNonMemberNotFoundTests` (3 template routes), `PageHistoryAndTemplatesContractOpenApiTests`, `doc-templates-dialog.interaction.component.test.tsx` (5), `docs-history-templates.unit.test.ts` · Real e2e `documents-template-manage.real.e2e.spec.ts`
- State: DONE — Creator or Admin renames, archives and deletes in the gallery; a stale version is 412; another member is refused; the real stack proves the main flow and the rejections.

### UC-DCT-A13 Import a file as a new page

- Capability: A Page lifecycle
- Actors and permission: `CreatePage` on the placement.
- Preconditions: a file of at most 10 MB (lead decision LD14) of type `.md`, `.txt`, `.html` or `.docx`.
- Input: the file, read in the browser; the server sees ordinary page and block writes.
- Output: a new page; a leading `# heading` becomes the title; nested Markdown lists flatten; `.txt` is read as Markdown; Word images are dropped with a notice; all content passes the rich-text v1 validation and import sanitizing (decisions 15, 18).
- Main flow: 1. File menu, Import. 2. Choose a file. 3. The client converts, creates the page, saves blocks. 4. The page opens with a notice.
- No-op / rejection / concurrency / retry: unsupported type or unreadable file is a validation error shown in the dialog; script and event-handler content is stripped. A failure after the page exists leaves an empty page today (should be removed, as UC-DCT-A09).
- UI states: validation error, progress, notice, permission denied, offline.
- Rules: product doc sections 82, 84 (product rule DCT-026); `DCREQ142`; decisions 15, 18.
- Acceptance: Given a Markdown file with a heading and a list, When imported, Then a page titled by the heading with a list block. Given a file with a script tag, Then it is not stored.
- Evidence: BE `POST /api/v1/workspaces/{workspaceId}/pages`, `POST /api/v1/pages/{pageId}/blocks/batch` · FE `useImportPage` (trashes the page when a block write fails), `read-import-file.ts` (10 MB limit, one constant shared with the dialog), `import-markdown.ts`, `sanitize-import.ts` · Design none · Tests `page-transfer.unit.test.ts`, `import-file.component.test.ts`, `import-page.unit.test.ts` · Real e2e `documents-import.real.e2e.spec.ts`
- State: DONE (2026-11-16) — Real e2e `frontend/e2e/real/documents-import.real.e2e.spec.ts` 1 of 1 on the real stack: a Markdown file with a heading, a list and a script tag makes a page titled by the heading with two list blocks and no script text; a `.pdf` is refused inside the dialog; the undrawn import dialog was measured in 6 of 6 frames (1440, 1024 and 390 px, light and dark, Vietnamese): inside the viewport, no horizontal overflow, 44 px targets at 390 px. The frames were attached to the run, measured and not eyeballed. Defect fixed: the Markdown reader stored a script tag as literal text; `parseMarkdown` now removes script and style elements and event-handler tags outside code fences (`page-transfer.unit.test.ts`). The 5 MB assertion gap was already closed (tests use `IMPORT_MAX_BYTES`, 10 MB).

### UC-DCT-A14 Export a page, a subtree or a workspace

- Capability: A Page lifecycle
- Actors and permission: Viewer of the page for page export; Workspace Admin for workspace export (enterprise baseline, lead decision LD22).
- Preconditions: the page is readable.
- Input: format Markdown, HTML or PDF; scope page, page with subpages, or workspace.
- Output: a file the browser downloads. Page export is built in the browser from the loaded blocks: Markdown, sanitized HTML, and PDF through the print stylesheet (decision 15). Subtree and workspace export (Markdown plus files in a ZIP, built by a background job and sent as a download link to the Admin) are not built. Export includes only pages the caller may read.
- Main flow: 1. File menu, Download, choose a format. 2. The browser saves the file.
- No-op / rejection / concurrency / retry: unreadable pages are left out silently; a round trip is guaranteed only for Markdown text blocks (product rule DCT-026).
- UI states: pending, error, permission denied.
- Rules: product doc sections 83, 84, 96; `DCREQ143`; enterprise baseline (Notion and Confluence export).
- Acceptance: Given a page with a heading and a table, When exported to Markdown, Then the file has both. Given a subtree export by a Viewer who cannot read one child, Then that child is absent.
- Evidence: BE none · FE `export-markdown.ts`, `export-html.ts`, File menu Download · Design none · Tests `page-transfer.unit.test.ts`, `format-contract.unit.test.ts` · Real e2e none
- State: DONE — File menu, Download: This page (Markdown, HTML, PDF), This page and subpages (.zip) and, for Workspace Owners and Admins only, Whole workspace (.zip). Lead decision (2026-12-06, revises LD22 for low backend risk): the ZIP is built in the browser, one `.md` per page in folders that mirror the tree, from the page list the caller can view and per-page block reads, so an unreadable page is never read or written (`buildPagesZip`, `@notrelix/docs-core/export-zip`, jszip 3.10.2); a page whose parent is unreadable sits at the top; progress "Exporting 12 of 40 pages", cancel, failure with retry, permission denied and offline are drawn. Shortcut: memory-bound for very large workspaces, move to the LD22 background job past about 2 000 pages. Tests `export-zip.unit.test.ts` (7), `doc-export-zip.interaction.component.test.tsx` (6), `page-transfer.unit.test.ts`, `format-contract.unit.test.ts`.

### UC-DCT-A15 Set page visibility

- Capability: A Page lifecycle
- Actors and permission: Whoever may share the page (`SharePage`, Editor level and above, the Governance share-link capability G: UC-GOV-G01, G02) makes or turns off its public link; a workspace Owner or Admin turns "Allow public page links" on or off for the whole workspace.
- Preconditions: the page is active (not in the trash); for a public link, the workspace switch is on (off by default).
- Input: Private, Workspace or Public. Public is a read-only link that ends after 7, 30 or 90 days (a public link always has an expiry).
- Output: for Private and Workspace the intent is expressed as Governance sharing (share dialog, UC-DCT-I03). Public is a Governance share link of mode Public: an unguessable token of 256 random bits, stored only as its SHA-256 digest and shown once at creation, opens `GET /api/v1/public/pages/{linkToken}` and the web page `/p/{linkToken}` with no sign-in.
- Main flow: 1. Open Share. 2. In "Public link" choose how long it lasts and Create. 3. Copy the address (shown once). 4. Later the section lists the open links with "Turn off" (confirmed); a lost address means making a new link. A workspace Owner or Admin turns the switch in Sharing and security.
- No-op / rejection / concurrency / retry: a wrong, turned-off, ended or unknown token, a trashed or deleted page, a suspended or closed account, or the switch off are all the same `404` (the body does not say which). Turning the switch off stops every public link at once; turning it back on revives only links that were not turned off and have not ended. Making a link while the switch is off is refused (`ShareLinksTurnedOff`); turning one off still works. A person who may not share the page gets `403` on create, list and revoke. A public link on a board, at Commenter level or without an expiry is `400`. The public read is limited per address and per link (60 and 300 a minute) before anything runs.
- UI states: Share dialog section: loading, error with retry, switch off, empty, created (address and Copy), list with confirmed Turn off, busy, create failed, revoke failed; the section is absent for a person who may not share. Public page: loading, unavailable (404), failed with retry, ready.
- Rules: product doc sections 12, 13 (product rules DCT-004, DCT-019); `DCREQ114` to `DCREQ116`; Governance G (GOV-010, GOV-011, GOV-032); owner decision E (2026-10-30: disabling a link is authorized on the shared resource); owner decision (2026-12-06, authorization widening).
- Acceptance: Given a page manager, When they create a public link, Then anyone with the address reads the page read-only without signing in, and Given the link is turned off, the switch is off, or the page is trashed, Then the same address is a `404`.
- Evidence: BE `GET /api/v1/public/pages/{linkToken}` (`MapPublicPageEndpoints`, `GetPublicPageQuery`, `PublicPageScope`, `PublicPageContent`), `GET|POST /api/v1/resources/documents.page/{id}/share-links` and `DELETE .../{linkId}` (`ListShareLinksQuery`, `CreateShareLinkCommand` with `AccessMode` Public, `DisableShareLinkCommand`), database principal `037_public_page_scope.sql` (`ops.enter_public_page_scope`, read-only on one page and its blocks), `IPublicShareLinkFacts`, unique index `ux_share_links_token_hash` (migration `AddShareLinkTokenHashIndex`), rate-limit policies `PublicPageReadByIpAndLink` and `PublicPageByLink`, security-event path redaction · FE `DocPublicLinkSection` in the Share dialog (`doc-public-link-section.tsx`), `DocPublicPageSurface` and the route `/p/$linkToken` (no app chrome, "Made with Notrelix" footer, robots and referrer meta, `X-Robots-Tag` and no-referrer headers on `/p/*` in `nginx.conf` and `vercel.json`), the admin switch copy "Allow public page links" (Sharing and security, workspace settings) · Design Final-Share (Governance) · Tests Integration `PublicPageLinkAppRoleTests` (14, real PostgreSQL on the application login), Application `PublicPageTests` (18), API `SecurityAuditMiddlewareTests` (token redaction), frontend `page-public-link.unit.test.ts`, `doc-public-link.interaction.component.test.tsx`, `doc-public-page.component.test.tsx`, `public-page-route.component.test.tsx` · Real e2e none
- State: DONE — owner decision (2026-12-06, authorization widening): a page may be read without sign-in through a public link, link-only and never indexed (no sitemap lists it; `X-Robots-Tag: noindex, nofollow` and a robots meta tag), and a workspace Admin can turn public links off for the whole workspace (the setting is off by default). Lead decisions in this build: (1) a public reader sees the page title, icon and its text-like blocks only (text, headings, lists, to-dos, toggles, quotes, callouts, code, dividers, tables); no comment, member, cover, workspace name, attachment, board embed or page reference, and a text run keeps its formatting and safe links but never a person or page mention; (2) child pages are not served, a link opens one page (share a child to give it its own link); (3) a link ends after 7, 30 or 90 days, the existing share-link rule that a public link always has an expiry; (4) one switch (`AllowPublicSharing`, already used by public forms) governs every public link of the workspace, now labelled "Allow public page links"; (5) a public link is for a page only and read-only (Viewer). Proof, each failing-first: a wrong token, a revoked token, the switch off, an expired link, a trashed page, a suspended account and a forged cross-tenant link row are the same `404`; no write route answers the token (as a bearer or with no sign-in); another workspace's page is unreachable and the database principal reads one page and its blocks only (no comments, links, members or boards, and no write); a viewer of a private page cannot make, list or revoke a link; the token and its digest appear in no log line and the token is not stored.

### UC-DCT-A16 Favorite a page

- Capability: A Page lifecycle
- Actors and permission: any person who can view the page.
- Preconditions: none.
- Input: page id.
- Output: the page appears in the person's favorites in the sidebar.
- Main flow: not available; the client logs a warning and does nothing.
- No-op / rejection / concurrency / retry: not defined.
- UI states: not applicable.
- Rules: not in the product doc.
- Acceptance: not writable until the owner context is decided.
- Evidence: BE none · FE `createFavoriteApi` (toggle is a stub; list filters `isFavorited` of the page list) · Design none · Tests none · Real e2e none
- State: DONE — lead decision (2026-12-06): Favorite a page is pinning the Doc in the Workspaces navigation pins (WX-DEC-011, ruling R6), per person, shared with Boards, 50 at most; Documents stores no favorites and the dead favorite stub is deleted. The page bar star (`doc-page-bar-surface.tsx`, `aria-pressed`, "Pin this page" / "Unpin this page") toggles the pin with an optimistic update, rollback and a toast on failure, and waits while saving; the sidebar Pinned section reads the same cache entry. Pinning an unreadable page is `404` (`RecordRecentAndPin_AResourceTheCallerCannotRead_IsNotFoundAndStoresNothing`); a pin of a page no longer visible is not listed (`GetPins_OmitsReferencesTheCallerCanNoLongerSee`). Web test: shows a star that pins and unpins the page, waits while saving, and hides without pins.

### UC-DCT-A17 Retain and purge deleted pages

- Capability: A Page lifecycle
- Actors and permission: system job.
- Preconditions: a page was deleted (UC-DCT-A06).
- Input: retention window.
- Output: rows, versions, search projections, exports and backups of the page are physically removed after the window.
- Main flow: DeletedPagePurgeService runs DeletedPagePurger each hour: a page trashed (status Archived, trash time `updated_at`) or deleted more than 30 days ago, with no page under it, is claimed with `FOR UPDATE SKIP LOCKED` and removed with every `docs` row naming it and the rows following those by foreign key, in one transaction, with one `PurgePage` audit fact.
- No-op / rejection / concurrency / retry: a page inside the window or still holding a child stays; a failure rolls back that page and the next pass retries; a second pass finds nothing.
- UI states: not applicable.
- Rules: product doc sections 11, 96 (product rule DCT-003).
- Acceptance: Given a subtree trashed 31 days ago, then the child goes before the parent with its versions; a page trashed yesterday and an active page stay.
- Evidence: BE backend/src/Notrelix.Infrastructure/BackgroundJobs/DeletedPagePurge.cs (options `Documents:Pages:Purge`, off by default, documented in backend/docs/operations/configuration-and-runtime.md) · FE none · Design none · Tests backend/tests/Notrelix.Integration.Tests/Documents/DeletedPagePurgeIntegrationTests.cs (real Postgres, worker login, RLS on) · Real e2e none
- State: DONE — DeletedPagePurger removes pages trashed or deleted more than 30 days ago (leaves first) with every `docs` row and, through `PostgresCollaborationTargetPurge` (#809), the page's comments, reactions, mentions, watchers, read states and pending uploads, marking its attachments deleted for the attachment sweep. Lead decisions (2026-12-06): there is no search projection to purge (LD13 search reads page titles from `docs.pages`); exports are built in the browser, so the server keeps no export copy; backups are not rewritten, a purged page leaves the backups when the backup retention expires. The job stays behind `Documents:Pages:Purge:Enabled` (off by default) as an operator switch. Tests `DeletedPagePurgeIntegrationTests` (real Postgres, worker login, RLS on).

## Capability B: Page hierarchy

Team capability 2 (team id DCT-002). Requirements `DCREQ006`, `DCREQ007`, `DCREQ010`, `DCREQ025`.

### UC-DCT-B01 Show the page tree

- Capability: B Page hierarchy
- Actors and permission: a workspace member (`ViewWorkspace`); each page is filtered by the per-page `ViewPage` decision.
- Preconditions: none.
- Input: workspace id.
- Output: the active pages the caller may see, each with id, title, icon, parent id, "has children", version and Space; sorted by title (lead decision LD3: case and mark insensitive; manual sibling order is not offered). A visible page under a parent the caller cannot see is shown as a root and the hidden parent's id is never sent.
- Main flow: 1. The sidebar asks for the tree. 2. It builds the nested list; the open page is highlighted and its ancestors expanded.
- No-op / rejection / concurrency / retry: trashed and deleted pages are absent. A person with no visible page gets an empty list, not an error. The whole list is returned (see UC-DCT-G02 for paging).
- UI states: loading, empty ("No pages yet" with New page), permission denied, error with retry, realtime refresh.
- Rules: product doc sections 14, 16, 17 (product rule DCT-005); `DCREQ006`, `DCREQ025`; GOV-029.
- Acceptance: Given a private child under a visible parent, When a person without access lists, Then the child is absent and the parent shows no child marker for it.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/pages/tree?parentId`, `GetPageTreeQueryHandler` (sorted by `PageTitleOrder`, case and marks ignored; whole tree up to 2 000 visible pages, beyond that root pages only, and `parentId` answers the visible children of that page, a hidden or missing parent is `404`; `hasChildren` counts visible children only) · FE `docs-sidebar-tree.ts`, `usePageList` (the sidebar builds its tree from the page list, not from this endpoint, so no client reads the one-level mode yet) · Design Final-Docs-2 (sidebar) · Tests `PageViewAccessTests`, `PageHierarchyTests` · Real e2e none
- State: DONE — the sidebar tree is built from the page list the shell already holds (LD30 revised), complete at any size. States drawn: while the page list loads the Docs row shows a "Loading pages…" row, a failed read shows "Pages couldn't load." with Retry (`SidebarDocsTreeNav`, `SidebarDocsTree.status`, test `FUI[workspace.sidebar:docs-tree] draws a loading row, then a failed row whose Retry reads the pages again`); a workspace with no visible page shows no tree (the tree only opens under an open page, so the empty state is the Space view). Refresh: own create, rename, icon, move and trash update the shared list in the cache; pages others change arrive when the person returns to the tab (`usePageList` refetches on window focus once stale, lead decision: no workspace-wide page stream exists, UC-DCT-K01 covers the open page). Lazy children by parent ship together with paged G02 reads (artboard Doc-Tree-Lazy). Accepted under the 2026-11-19 DoD (no e2e).

### UC-DCT-B02 Create a child page

- Capability: B Page hierarchy
- Actors and permission: `CreatePage` on the parent page.
- Preconditions: the parent is active and in the same workspace; depth is below the limit (UC-DCT-B05).
- Input: as UC-DCT-A01 with `parentId`.
- Output: a child page in the parent's Space; the tree shows it under the parent.
- Main flow: 1. In the sidebar, "Add a page" on a row. 2. The client posts with `parentId`. 3. The tree expands and the new page opens.
- No-op / rejection / concurrency / retry: a trashed, missing or foreign parent is `404`; over the depth limit is `400`.
- UI states: as UC-DCT-A01.
- Rules: product doc section 14; `DCREQ006`.
- Acceptance: Given a parent page, When a child is created, Then the child's `parentId` is the parent and its Space equals the parent's.
- Evidence: BE `POST /api/v1/workspaces/{workspaceId}/pages` and the from-template route refuse a parent that would put the page deeper than 10 levels (`PageTreeRules.EnsureCanNestUnder`, `IPageSubtreeStore.DepthOfAsync`, `400` `Documents_PageTree_MaxDepthExceeded`) · FE `useCreatePage` (optimistic child row in the page list, rolled back when refused), the sidebar tree row action `docsAddChild` and the page header action `addSubpage`, both posting `parentId` with an idempotency key and never a Space with it; refusals say why (403, 404, 400 depth) · Design Final-Docs-2 (the two actions are not drawn) · Tests `CreatePageTargetPolicyMatrixTests`, `PageHierarchyTests`, `CreateChildPageTests`, `PageNestingDepthTests`, `create-child-page.unit.test.ts`, the `docs-add-child` and `add-subpage` interaction tests · Real e2e none · Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof); row action placement is a lead decision (board draws none)
- State: DONE — Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof); row action placement is a lead decision (board draws none).

### UC-DCT-B03 Show the breadcrumb

- Capability: B Page hierarchy
- Actors and permission: Viewer of the page (`ViewPage`).
- Preconditions: none.
- Input: page id.
- Output: the chain of ancestor pages from the root, then the page; ancestors the caller cannot see are shown as one "page unavailable" crumb without title or id.
- Main flow: the page head loads it with the page.
- No-op / rejection / concurrency / retry: a move or rename refreshes it (derived state, product section 17).
- UI states: loading, error.
- Rules: product doc sections 16, 17; `DCREQ025`.
- Acceptance: Given a page two levels deep, When opened, Then the crumb shows root, parent, page.
- Evidence: BE `GET /api/v1/pages/{pageId}/breadcrumb`, `GetPageBreadcrumbQueryHandler` climbs one parent at a time inside the workspace (it read every page of the tenant before), evaluates `ViewPage` for each ancestor through `IPageViewAccess`, and answers one `unavailable` crumb without id, title or icon for a run of hidden or missing ancestors · FE `usePageBreadcrumb`, `mapBreadcrumb`, crumb text `crumbUnavailable` · Design Final-Docs-2 · Tests `PageHierarchyTests`, `PageBreadcrumbHandlerTests` · Real e2e none
- State: DONE — `PageBreadcrumbHandlerTests` covers the path from the root, one unavailable crumb with no id, title or icon for a hidden ancestor, the collapse of a run of hidden ancestors, a missing parent and a page outside the workspace. Web: while the breadcrumb loads or if it fails the head shows the page title alone (`doc-page-screen.tsx`), rename, icon and move invalidate it (`use-doc-editor.ts`, `use-move-page.ts`). The owner hand check is not required under the 2026-11-19 DoD.

### UC-DCT-B04 Refuse a cycle or a foreign parent

- Capability: B Page hierarchy
- Actors and permission: system rule on any move or create.
- Preconditions: none.
- Input: a requested parent.
- Output: refused when the page would be its own parent or descendant (`Documents_PageTree_CannotBeOwnParent`, `Documents_PageTree_MoveWouldCreateCycle`), or the parent is in another workspace or archived.
- Main flow: the Application supplies the ancestor chain; the Domain validates.
- No-op / rejection / concurrency / retry: two concurrent moves that together make a cycle: the second one fails on the ancestry it reads inside the same transaction (target rule, with the page version).
- UI states: validation error ("Cannot move a page into itself").
- Rules: product doc sections 14, 15 (product rule DCT-005); `DCREQ007`, `DCREQ010`.
- Acceptance: Given pages A > B, When A is moved under B, Then refused and unchanged.
- Evidence: BE `Page.Move`, `PageTreeRules.EnsureNoCycle`, reached through `POST /api/v1/pages/{pageId}/move` (the handler supplies the new parent's ancestry; a parent in another workspace, trashed or deleted is `404`) · FE the Move to dialog lists only places that are not the page, its own pages or its current parent, and words a `400` as a rule message · Design none · Tests Domain `PageTreeRulesTests` (5), `PageHierarchyTests` (10); Integration `PageTreeShapeIntegrationTests` (7: concurrent moves that form a cycle, a move under a descendant behind a deleted page, a parent in an archived Space) · Real e2e `frontend/e2e/real/documents-structure.real.e2e.spec.ts` test 1 (a move under the page's own child is `400`, a stale move is `412`, both change nothing)
- State: DONE (2026-11-14). Real e2e on the real stack: `documents-move-dialogs.real.e2e.spec.ts` 4 of 4 (Move to dialog, breadcrumb, refused Space, depth limit by create and by move, create replay, rename), `documents-structure.real.e2e.spec.ts` 3 of 3 and `documents-trash-links.real.e2e.spec.ts` 2 of 2 (trash, restore, permanent delete). Undrawn dialogs (move, trash and delete confirmations) checked at 1440, 1024 and 390 px, light and dark, in Vietnamese by the dialog journey: inside the viewport, no horizontal overflow, 44 px targets at 390 px (the dialog buttons and close were 32 px and now are 44 px below the small breakpoint); the screenshots were attached to the run and not eyeballed. Remaining gap outside this line: sidebar drag is not built.

### UC-DCT-B05 Limit nesting depth

- Capability: B Page hierarchy
- Actors and permission: system rule.
- Preconditions: none.
- Input: a create or move that would put a page deeper than 10 levels (lead decision LD2).
- Output: refused with a business-rule error naming the limit.
- Main flow: the Application supplies the depth of the new parent.
- No-op / rejection / concurrency / retry: moving a subtree checks the deepest descendant.
- UI states: validation error.
- Rules: new rule in Part 5; team spec section 7 "maximum nesting if product-defined".
- Acceptance: Given a page at depth 10, When a child is created, Then refused.
- Evidence: BE `PageTreeRules.MaxDepth` and `EnsureCanNestUnder(parentDepth, subtreeDepth)` applied on create, create from template and move (the move passes the level of the deepest descendant) · FE the Move to dialog words the `400` as a rule message · Design none · Tests `PageNestingDepthTests` (create under a page at the limit refused, one level below allowed, a subtree move past the limit refused, a subtree that fits allowed) · Real e2e none
- State: DONE (2026-11-14). Real e2e on the real stack: `documents-move-dialogs.real.e2e.spec.ts` 4 of 4 (Move to dialog, breadcrumb, refused Space, depth limit by create and by move, create replay, rename), `documents-structure.real.e2e.spec.ts` 3 of 3 and `documents-trash-links.real.e2e.spec.ts` 2 of 2 (trash, restore, permanent delete). Undrawn dialogs (move, trash and delete confirmations) checked at 1440, 1024 and 390 px, light and dark, in Vietnamese by the dialog journey: inside the viewport, no horizontal overflow, 44 px targets at 390 px (the dialog buttons and close were 32 px and now are 44 px below the small breakpoint); the screenshots were attached to the run and not eyeballed. Remaining gap outside this line: sidebar drag is not built.

## Capability C: Page move / reparent

Team capability 3 (team id DCT-003). Requirements `DCREQ008` to `DCREQ010`, `DCREQ034`.

### UC-DCT-C01 Move a root page and its subtree to a space

- Capability: C Page move / reparent
- Actors and permission: `UpdatePage` on the page and permission to place content in the target Space (GOV-028).
- Preconditions: the page is a root page (no parent) and active.
- Input: `spaceId` (or null for the workspace root), `expectedVersion` of the root page.
- Output: the root page and every descendant take the new Space; versions +1; the tree shows them under the new Space.
- Main flow: 1. The person picks Move to space on a root page. 2. The client posts the target and version. 3. The server authorizes both ends, moves, and answers `204`.
- No-op / rejection / concurrency / retry: the same Space is a no-op. A nested page is refused (`Documents_Page_NestedPageFollowsRootSpace`). A trashed page or archived Space is refused. A stale version is `412` and nothing moves. A target Space the caller cannot see answers `404`.
- UI states: pending, conflict, permission denied, validation error, offline.
- Rules: product doc sections 16, 86; `DCREQ008`, `DCREQ034`, `DCREQ010`.
- Acceptance: Given a root page with two children, When moved to Space S, Then all three show Space S. Given a stale version, Then `412` and no change.
- Evidence: BE `POST /api/v1/pages/{pageId}/move-to-space`, `MovePageToSpaceCommandHandler` (now evaluates `UpdatePage` for every page below the root through `IPageSubtreeAuthorizer` before any page changes Space, and skips deleted pages that used to make the move throw) · FE `useMovePageToSpace`, the dialog shows a specific message when a page below is refused · Design Final-Docs-2 · Tests `page-move-to-space.unit.test.ts`, `PageHierarchyTests` · Real e2e none
- State: DONE (2026-11-14). Real e2e on the real stack: `documents-move-dialogs.real.e2e.spec.ts` 4 of 4 (Move to dialog, breadcrumb, refused Space, depth limit by create and by move, create replay, rename), `documents-structure.real.e2e.spec.ts` 3 of 3 and `documents-trash-links.real.e2e.spec.ts` 2 of 2 (trash, restore, permanent delete). Undrawn dialogs (move, trash and delete confirmations) checked at 1440, 1024 and 390 px, light and dark, in Vietnamese by the dialog journey: inside the viewport, no horizontal overflow, 44 px targets at 390 px (the dialog buttons and close were 32 px and now are 44 px below the small breakpoint); the screenshots were attached to the run and not eyeballed. Remaining gap outside this line: sidebar drag is not built.

### UC-DCT-C02 Move a page under another parent

- Capability: C Page move / reparent
- Actors and permission: `UpdatePage` on the page and `CreatePage` on the new parent (lead decision LD4).
- Preconditions: the page and the new parent are active, same workspace.
- Input: `parentId` (null for the Space root), `expectedVersion` of the page.
- Output: the page takes the new parent; the subtree follows the Space of the new root; versions +1; `PageMoved` raised; breadcrumb and tree refresh.
- Main flow: 1. Drag in the sidebar or Move to in the menu. 2. The client posts the target. 3. The server supplies ancestry to the Domain and commits.
- No-op / rejection / concurrency / retry: same parent is a no-op; cycle, foreign parent, trashed page, depth over the limit are refused; stale version is `412`; hidden destination is `404`.
- UI states: pending, conflict, validation error, permission denied, offline.
- Rules: product doc sections 14 to 16 (product rule DCT-005); `DCREQ008`, `DCREQ010`, `DCREQ034`; team spec section 8 lists what a move must define.
- Acceptance: Given pages A and B, When A is moved under B, Then A's breadcrumb is B > A and a stale second move is `412`.
- Evidence: BE `POST /api/v1/pages/{pageId}/move` (body `parentId`, `expectedVersion`), `MovePageCommand` is `UpdatePage` plus `IExpectedVersionRequest` (in `ExpectedVersionTargetMap`); `MovePageCommandHandler` authorizes `CreatePage` on the new parent (`IPageSpacePlacement.AuthorizeParentAsync`) or in the Space for a root page, refuses a trashed, deleted or foreign parent (`404`), a cycle and a nesting beyond 10 levels (`400`), puts the page and its subtree in the new parent's Space with one version bump (`Page.Move` with Space) and, when the Space changes, first evaluates `UpdatePage` for every page below · FE File menu Move to, `DocMovePageDialogSurface`, `useMovePage` (refreshes lists, tree, page and breadcrumb; conflict, subtree and rule messages), drag in the sidebar not built · Design none · Tests Domain `PageHierarchyTests` (10), `PageTreeRulesTests` (5); Integration `PageTreeShapeIntegrationTests` (7) · Real e2e `frontend/e2e/real/documents-structure.real.e2e.spec.ts` test 1 (move under another page: parent changes and the version rises; the stale second move is `412` and the parent stays)
- State: DONE (2026-11-14). Real e2e on the real stack: `documents-move-dialogs.real.e2e.spec.ts` 4 of 4 (Move to dialog, breadcrumb, refused Space, depth limit by create and by move, create replay, rename), `documents-structure.real.e2e.spec.ts` 3 of 3 and `documents-trash-links.real.e2e.spec.ts` 2 of 2 (trash, restore, permanent delete). Undrawn dialogs (move, trash and delete confirmations) checked at 1440, 1024 and 390 px, light and dark, in Vietnamese by the dialog journey: inside the viewport, no horizontal overflow, 44 px targets at 390 px (the dialog buttons and close were 32 px and now are 44 px below the small breakpoint); the screenshots were attached to the run and not eyeballed. Remaining gap outside this line: sidebar drag is not built.

### UC-DCT-C03 Refuse a move to another workspace

- Capability: C Page move / reparent
- Actors and permission: system rule.
- Preconditions: none.
- Input: any attempt to put a page under a parent or Space of another workspace.
- Output: refused; to bring content over the person exports and imports it, or duplicates it into the other workspace (product rule DCT-027: a cross-workspace move is a migration, not a tree move; lead decision LD5).
- Main flow: not offered in the UI; the API refuses.
- No-op / rejection / concurrency / retry: the answer is `404` for a destination the caller cannot see, else a business-rule error.
- UI states: validation error where a picker could offer it.
- Rules: product doc sections 87, 88; `DCREQ009`.
- Acceptance: Given a page and a Space of another workspace, When moved, Then refused and unchanged.
- Evidence: BE `MovePageToSpaceCommandHandler` (reads the caller's workspace) · FE none · Design none · Tests none · Real e2e none
- State: DONE (2026-11-14). Real e2e on the real stack: `documents-move-dialogs.real.e2e.spec.ts` 4 of 4 (Move to dialog, breadcrumb, refused Space, depth limit by create and by move, create replay, rename), `documents-structure.real.e2e.spec.ts` 3 of 3 and `documents-trash-links.real.e2e.spec.ts` 2 of 2 (trash, restore, permanent delete). Undrawn dialogs (move, trash and delete confirmations) checked at 1440, 1024 and 390 px, light and dark, in Vietnamese by the dialog journey: inside the viewport, no horizontal overflow, 44 px targets at 390 px (the dialog buttons and close were 32 px and now are 44 px below the small breakpoint); the screenshots were attached to the run and not eyeballed. Remaining gap outside this line: sidebar drag is not built.

## Capability D: Block lifecycle

Team capability 4 (team id DCT-004). Requirements `DCREQ011` to `DCREQ013`, `DCREQ117` to `DCREQ121`.

### UC-DCT-D01 Add a block

- Capability: D Block lifecycle
- Actors and permission: Editor of the page (`UpdatePage` on the page; a block has no permission of its own).
- Preconditions: the page is active; the parent block, if any, is a live block of the same page.
- Input: `type` (closed set), optional `id` chosen by the editor, `content`, `properties`, optional `afterBlockId`, `parentBlockId`.
- Output: a block with version 1 in the page's account and workspace, placed after the named sibling or last; the page announces a save (UC-DCT-J01).
- Main flow: 1. The person types in the empty page, uses `/`, or presses Enter. 2. The client creates the block with its own id. 3. The block shows saved.
- No-op / rejection / concurrency / retry: unknown type, invalid content or properties is `400`; a parent in another page is `404`; an id already used is `409` (UC-DCT-L04 for replay). Create is not a no-op.
- UI states: pending, validation error, read-only, permission denied, offline, conflict.
- Rules: product doc sections 18, 19, 25 (product rules DCT-006, DCT-009); `DCREQ011`, `DCREQ012`, `DCREQ118`.
- Acceptance: Given an Editor, When a block is created, Then it is listed with version 1 after the named sibling. Given a parent block of another page, Then `404`.
- Evidence: BE `POST /api/v1/pages/{pageId}/blocks`, `CreateBlockCommandHandler` (refuses a trashed page, refuses a page past 5 000 live blocks with `Documents_Page_BlockLimitReached` through `PageRules.EnsureBlockCountWithinLimit`, answers the stored block when the id repeats with the same type, content and properties through `Block.IsRetryOfCreate`, else `409 documents.block.id-taken`) · FE `useCreateBlock`, `DocEditorSurface` · Design Final-Docs-2 · Tests `BlockEditingHandlerTests`, `BlockTests`, `BlockCreateChildScopeTests` · Real e2e `documents.real.e2e.spec.ts`
- State: DONE. Set by the document blocks pull request. Backend: `BlockEditingHandlerTests`, `BatchUpdateBlocksHandlerTests`, `ReorderBlocksHandlerTests`, `PageTrashedRefusalTests` and the block validators (Application filter `Features.Documents`: 129 passed). Design: `design-fidelity-docs.mock.e2e.spec.ts` against Final-Docs-2, light and dark (2 of 2 passed). Real e2e on the real stack 2026-11-15: `documents-blocks.real.e2e.spec.ts` (2 journeys) and `documents-structure.real.e2e.spec.ts` (3), 5 of 5 passed; they cover the main flow and the rejections (conflicting replay 409, unknown anchor 404, stale 412, missing version 400, bad mark, link and property 400, unknown type 400, cycle and foreign parent refused, failing batch stores nothing, trashed page refused).

### UC-DCT-D02 Edit a block

- Capability: D Block lifecycle
- Actors and permission: Editor of the page (`UpdatePage`).
- Preconditions: the block is live in that page.
- Input: `expectedVersion` (required, positive), optional `type`, `content`, `properties`.
- Output: the block changes, its version +1, and the stored block returns; mentions added by this save are announced once (UC-DCT-E08).
- Main flow: 1. The person types. 2. The saver sends the changed block after a short pause or on leaving the block. 3. The server answers the new version.
- No-op / rejection / concurrency / retry: an edit that changes nothing leaves the version and emits nothing. A missing or non-positive `expectedVersion` is `400`; a stale one is `412` carrying `currentBlock`. Retry with the new version after a rebase (UC-DCT-H02).
- UI states: saved, saving, conflict, validation error, read-only, offline.
- Rules: product doc sections 31, 32, 78, 79 (product rules DCT-011, DCT-025); `DCREQ028` to `DCREQ030`, `DCREQ137`.
- Acceptance: Given version 3, When a write carries 3, Then version 4. When another write still carries 3, Then `412`, block unchanged.
- Evidence: BE `PATCH /api/v1/pages/{pageId}/blocks/{blockId}`, `UpdateBlockCommandHandler`, `PageBlockSet.EnsureVersion` · FE `useUpdateBlock`, `doc-block-saver.ts` · Design Final-Docs-2 · Tests `BlockEditingHandlerTests`, `BlockEditTests`, `doc-block-saver.unit.test.ts` · Real e2e `documents.real.e2e.spec.ts`
- State: DONE. Set by the document blocks pull request. Backend: `BlockEditingHandlerTests`, `BatchUpdateBlocksHandlerTests`, `ReorderBlocksHandlerTests`, `PageTrashedRefusalTests` and the block validators (Application filter `Features.Documents`: 129 passed). Design: `design-fidelity-docs.mock.e2e.spec.ts` against Final-Docs-2, light and dark (2 of 2 passed). Real e2e on the real stack 2026-11-15: `documents-blocks.real.e2e.spec.ts` (2 journeys) and `documents-structure.real.e2e.spec.ts` (3), 5 of 5 passed; they cover the main flow and the rejections (conflicting replay 409, unknown anchor 404, stale 412, missing version 400, bad mark, link and property 400, unknown type 400, cycle and foreign parent refused, failing batch stores nothing, trashed page refused).

### UC-DCT-D03 Save several blocks as one change

- Capability: D Block lifecycle
- Actors and permission: Editor of the page.
- Preconditions: as D01 and D02.
- Input: up to 500 operations: `upsert` (create with the caller's id, or edit with `expectedVersion`) or `delete` (with `expectedVersion`), each with optional placement.
- Output: all operations apply in order or none; the answer lists the saved, not deleted blocks; the page announces one save.
- Main flow: the editor saver and the importer send batches (typing bursts, paste, import, restore, duplicate).
- No-op / rejection / concurrency / retry: any failing operation fails the whole batch and nothing is stored; a new block needs its type; an id used by a block of another page is `409`; over 500 operations is `400`.
- UI states: saving, conflict, validation error, offline.
- Rules: product doc section 21A ("a batch applies completely or not at all"); `DCREQ028`.
- Acceptance: Given a batch whose third operation is stale, When sent, Then the first two are not stored and the answer is `412`.
- Evidence: BE `POST /api/v1/pages/{pageId}/blocks/batch`, `BatchUpdateBlocksCommandHandler` (refuses a trashed page and a result past 5 000 live blocks; an upsert with a type and no version for an id the page already holds answers the stored block when type, content and properties match, so a retried save does not fail, and is `409` otherwise; delete goes through `PageBlockSet.Delete`) · FE `batch-block-writer.ts`, `useDocSaver` · Design Final-Docs-2 · Tests `BatchUpdateBlocksHandlerTests` (retry of a whole batch, the 5 000-block limit, a failing later operation), `BatchRollbackIntegrationTests` (PostgreSQL), `doc-block-saver.unit.test.ts` · Real e2e none
- State: DONE. Set by the document blocks pull request. Backend: `BlockEditingHandlerTests`, `BatchUpdateBlocksHandlerTests`, `ReorderBlocksHandlerTests`, `PageTrashedRefusalTests` and the block validators (Application filter `Features.Documents`: 129 passed). Design: `design-fidelity-docs.mock.e2e.spec.ts` against Final-Docs-2, light and dark (2 of 2 passed). Real e2e on the real stack 2026-11-15: `documents-blocks.real.e2e.spec.ts` (2 journeys) and `documents-structure.real.e2e.spec.ts` (3), 5 of 5 passed; they cover the main flow and the rejections (conflicting replay 409, unknown anchor 404, stale 412, missing version 400, bad mark, link and property 400, unknown type 400, cycle and foreign parent refused, failing batch stores nothing, trashed page refused).

### UC-DCT-D04 Delete a block

- Capability: D Block lifecycle
- Actors and permission: Editor of the page.
- Preconditions: the block is live.
- Input: block id; in a batch also `expectedVersion`.
- Output: the block and every block under it are deleted (lead decision LD10, product rule DCT-029); the page announces a save; the blocks stay recoverable through version history.
- Main flow: 1. The person deletes a line or a block from its menu. 2. The client sends a batch delete (or the single route). 3. The line disappears.
- No-op / rejection / concurrency / retry: deleting a deleted block is `404`. Batch delete needs `expectedVersion`; the single `DELETE` route has none and does not delete the children (defect, Part 1).
- UI states: pending, undo toast, conflict, read-only.
- Rules: product doc sections 91, 92, 93 (product rule DCT-029); `DCREQ013`, `DCREQ121`.
- Acceptance: Given a toggle with two children, When it is deleted, Then no live block remains under it.
- Evidence: BE `DELETE /api/v1/pages/{pageId}/blocks/{blockId}?expectedVersion=` (`DeleteBlockCommandHandler`: version checked, `412` with the current block when stale, trashed page refused, the blocks under it deleted through `PageBlockSet.Delete`, one page save announced); batch delete in `BatchUpdateBlocksCommandHandler` uses the same cascade · FE `useDocEditor.deleteBlock` sends the cached version and treats `404` and `412` as "show what is stored" (no failed save), `useDeleteBlock` · Design Final-Docs-2 · Tests Application `BlockEditingHandlerTests` (12), `BatchUpdateBlocksHandlerTests` (18); FE `docs-blocks-trash.unit.test.ts` · Real e2e `frontend/e2e/real/documents-structure.real.e2e.spec.ts` test 3 (a stale single delete is `412` and the block stays; a delete at the read version removes it)
- State: DONE — the hover grip opens a block menu with Delete (also Alt+Shift+M for the block under the caret and Edit, Delete block); the editor saver sends the version-checked batch delete that removes the blocks under it (LD10), a stale delete shows the stored block (`412`), a block already gone (`404`) is not read as lost access; a toast offers Undo, which puts back a copy of the block with its content (blocks removed under it come back through version history); viewers and unsupported blocks get no Delete. Tests `block-delete.component.test.tsx` (5), `doc-block-saver.unsupported.unit.test.ts`, `BlockEditingHandlerTests`, `BatchUpdateBlocksHandlerTests`, `docs-blocks-trash.unit.test.ts`, real spec `documents-structure.real.e2e.spec.ts` test 3.

### UC-DCT-D05 Refuse edits to a trashed page

- Capability: D Block lifecycle
- Actors and permission: system rule on every block write.
- Preconditions: the page is in the trash.
- Input: any create, edit, delete, reorder or batch write.
- Output: refused with `Documents_Page_CannotEditArchived` (lead decision LD12); nothing changes.
- Main flow: the handler checks the page status before applying.
- No-op / rejection / concurrency / retry: today the authorization layer treats a trashed page as not active, so the call is refused as not found; no handler checks the status and no test proves it. Version restore and version save do check.
- UI states: read-only banner "This page is in the trash".
- Rules: product doc section 77; `DCREQ003`, `DCREQ004`.
- Acceptance: Given a trashed page, When a block is created, Then refused and no block exists.
- Evidence: BE `PageRules.EnsureCanEdit` called by `CreateBlockCommandHandler`, `UpdateBlockCommandHandler`, `DeleteBlockCommandHandler` and `BatchUpdateBlocksCommandHandler` before anything changes, and by `Page.RecordBlocksSaved`; `PostgresPageAuthorizationFacts` still hides a trashed page first; `CreatePageVersionCommandHandler` (checks) · FE none · Design none · Tests `PageTrashedRefusalTests` (rename, one block edit, create, delete, batch, version restore, page move), `ReorderBlocksHandlerTests` (reorder) · Real e2e none
- State: DONE. Set by the document blocks pull request. Backend: `BlockEditingHandlerTests`, `BatchUpdateBlocksHandlerTests`, `ReorderBlocksHandlerTests`, `PageTrashedRefusalTests` and the block validators (Application filter `Features.Documents`: 129 passed). Design: `design-fidelity-docs.mock.e2e.spec.ts` against Final-Docs-2, light and dark (2 of 2 passed). Real e2e on the real stack 2026-11-15: `documents-blocks.real.e2e.spec.ts` (2 journeys) and `documents-structure.real.e2e.spec.ts` (3), 5 of 5 passed; they cover the main flow and the rejections (conflicting replay 409, unknown anchor 404, stale 412, missing version 400, bad mark, link and property 400, unknown type 400, cycle and foreign parent refused, failing batch stores nothing, trashed page refused).

### UC-DCT-D06 Convert a checklist line to a task

- Capability: D Block lifecycle
- Actors and permission: Editor of the page and the right to create an item on the chosen board (Work Management).
- Preconditions: the line is a checklist line with text; the person can see at least one board with a group.
- Input: board and group; the line text becomes the item name.
- Output: a board item, a link from the item to the page, and the line marked with a `[[task:<id>]]` chip. Each write is separate (product doc section 20); a failure after the item exists leaves the line unlinked, and asking again finishes the conversion without creating another item (the item and the link are sent under keys derived from one attempt key, and a line that already holds the chip counts as done).
- Main flow: 1. "Convert to task" on a line. 2. Pick board and group. 3. The line becomes a chip of the task.
- No-op / rejection / concurrency / retry: board without rights is not offered; a stale line version is `412` and the item stays; the dialog names the step that failed (item, link or line) and says no second task is made on retry.
- UI states: pending, error naming the step that failed, permission denied.
- Rules: product doc section 20 (editor orchestration), product rule DCT-020; `DCREQ122`. Work Management owns the item: [work-management.md](work-management.md).
- Acceptance: Given a checklist line, When converted, Then the item exists on the board and the line shows its chip.
- Evidence: BE `POST /api/v1/boards/{boardId}/items` and `POST /api/v1/board-items/{itemId}/pages` (Work Management), `PATCH` block · FE `useConvertTodo` (keeps the attempt key of a failed conversion until it succeeds), `convertTodo` in `page-extras.api.ts` (`ConvertTodoFailed` names the step), `DocConvertView.failedStep` and the `convert.failedLink` / `failedLine` copy in the dialog · Design Final-Docs-2 · Tests `ItemPageLinkTests` · Real e2e none
- State: DONE — lead decision (2026-12-06): no single server call; the three writes stay separate as product doc section 20 says, and a retry finishes the conversion under keys derived from one attempt key (`attempt:item`, `attempt:link`), a stale line that already holds the chip counts as done, and the dialog names the failed step. Tests `docs-blocks-trash.unit.test.ts`: creates, links and marks; leaves the line unlinked when linking fails; finishes a retried conversion under the same keys; names the line step when a stale line does not hold the chip.

## Capability E: Block types and content contract

Team capability 5 (team id DCT-005). Requirements `DCREQ014` to `DCREQ017`, `DCREQ139`, `DCREQ144` to `DCREQ146`. The closed type set is `BlockType` in the Domain: Text, Heading1 to Heading3, BulletList, NumberedList, ToDo, Toggle, Quote, Divider, Code, Image, File, Video, Board, Table, Callout, PageReference, TableOfContents.

### UC-DCT-E01 Write rich text with marks

- Capability: E Block types and content contract
- Actors and permission: Editor of the page.
- Preconditions: the block is a text-like type.
- Input: `{"v":1,"runs":[{"text","marks":[]}]}`; marks `bold`, `italic`, `underline`, `strike`, `code`, `link` (`http`, `https`, `mailto`), `color`, `highlight`, `mention`, `pageRef`; at most 20 000 characters per block.
- Output: the server normalises (empty runs dropped, equal neighbours merged, marks ordered, `code` keeps only `link`) and stores; the editor shows the stored form.
- Main flow: the person types and formats; the saver writes the block (UC-DCT-D02).
- No-op / rejection / concurrency / retry: an unknown mark, a bad link scheme, a mention that is not a user id, content over the limit or an unknown field is `400` with a rule code (`Documents_Block_MarkInvalid`, `Documents_Block_LinkHrefInvalid`, `Documents_Block_ContentTooLarge`, `Documents_Block_ContentInvalid`) and nothing is stored.
- UI states: saved, validation error on the block, read-only.
- Rules: product doc section 21A (product rules DCT-007, DCT-008); `DCREQ015`, `DCREQ016`; decision 2.
- Acceptance: Given two adjacent runs with the same marks, When saved, Then one run. Given a `javascript:` link, Then `400`.
- Evidence: BE `PATCH /api/v1/pages/{pageId}/blocks/{blockId}`, `RichText`, `BlockRules` · FE `use-doc-rich-editor.ts`, `block-mapping.ts`, rich-text types in docs-core · Design Final-Docs-2 · Tests `BlockContentValidatorTests`, `BlockPropertiesValidatorTests`, `rich-text.unit.test.ts`, `block-mapping.unit.test.ts`, `format-commands.component.test.tsx` · Real e2e `documents.real.e2e.spec.ts`
- State: DONE. Set by the document blocks pull request. Backend: `BlockEditingHandlerTests`, `BatchUpdateBlocksHandlerTests`, `ReorderBlocksHandlerTests`, `PageTrashedRefusalTests` and the block validators (Application filter `Features.Documents`: 129 passed). Design: `design-fidelity-docs.mock.e2e.spec.ts` against Final-Docs-2, light and dark (2 of 2 passed). Real e2e on the real stack 2026-11-15: `documents-blocks.real.e2e.spec.ts` (2 journeys) and `documents-structure.real.e2e.spec.ts` (3), 5 of 5 passed; they cover the main flow and the rejections (conflicting replay 409, unknown anchor 404, stale 412, missing version 400, bad mark, link and property 400, unknown type 400, cycle and foreign parent refused, failing batch stores nothing, trashed page refused).

### UC-DCT-E02 Change a block's type

- Capability: E Block types and content contract
- Actors and permission: Editor of the page.
- Preconditions: the block is live.
- Input: new `type` on an edit with `expectedVersion`.
- Output: the block keeps its id; text carries over between text-like types; a change to or from any other type starts empty (product doc section 20).
- Main flow: the person picks Turn into in the block menu or types a markdown shortcut.
- No-op / rejection / concurrency / retry: the same type is a no-op; unknown type is `400`; stale version is `412`.
- UI states: saved, conflict, validation error.
- Rules: product doc sections 20, 21; `DCREQ014`, `DCREQ016`.
- Acceptance: Given a paragraph with text, When turned into Heading 2, Then the id is unchanged and the text kept.
- Evidence: BE `UpdateBlockCommandHandler`, `Block.Edit` · FE `editor-commands.ts`, `slash-menu.tsx` · Design Final-Docs-2 · Tests `BlockChangeTypeTests`, `format-commands.component.test.tsx` · Real e2e none · Verified by reading code 2026-11-09 (not run): UpdateBlock.cs, BlockChangeTypeTests.cs, BlockEditingHandlerTests.cs, editor-commands.ts, slash-menu.tsx, format-commands.component.test.tsx
- State: DONE. Set by the document blocks pull request. Backend: `BlockEditingHandlerTests`, `BatchUpdateBlocksHandlerTests`, `ReorderBlocksHandlerTests`, `PageTrashedRefusalTests` and the block validators (Application filter `Features.Documents`: 129 passed). Design: `design-fidelity-docs.mock.e2e.spec.ts` against Final-Docs-2, light and dark (2 of 2 passed). Real e2e on the real stack 2026-11-15: `documents-blocks.real.e2e.spec.ts` (2 journeys) and `documents-structure.real.e2e.spec.ts` (3), 5 of 5 passed; they cover the main flow and the rejections (conflicting replay 409, unknown anchor 404, stale 412, missing version 400, bad mark, link and property 400, unknown type 400, cycle and foreign parent refused, failing batch stores nothing, trashed page refused).

### UC-DCT-E03 Use structured blocks

- Capability: E Block types and content contract
- Actors and permission: Editor.
- Preconditions: none.
- Input: lists, checklist lines (`checked`), toggle (`collapsed`), quote, callout (`tone`, `icon`), code (`language`), divider, table of contents; heading levels and alignment as typed properties.
- Output: stored with closed-set properties; the table of contents block renders the outline of the page's headings; checklist state and toggle collapse are saved properties.
- Main flow: slash menu, markdown shortcuts, toolbar.
- No-op / rejection / concurrency / retry: a property outside the closed set is `400` (`Documents_Block_PropertiesInvalid`).
- UI states: saved, validation error, read-only.
- Rules: product doc sections 20, 21, 23, 99, 102; `DCREQ014`, `DCREQ015`.
- Acceptance: Given a code block with language `ts`, When reloaded, Then the language is kept and highlighted.
- Evidence: BE `BlockProperties`, `BlockRules` · FE `extensions.tsx`, `code-block.tsx`, `toggle-collapse.ts`, `doc-table-of-contents.tsx` · Design Final-Docs-2 · Tests `BlockPropertiesTests`, `code-fence.component.test.tsx`, `list-continuation.component.test.tsx`, `toggle-collapse.component.test.tsx`, `table-of-contents.component.test.tsx`, `outline.component.test.tsx` · Real e2e none · Verified by reading code 2026-11-09 (not run): BlockProperties.cs, BlockRules.cs, BlockPropertiesTests.cs, extensions.tsx, code-block.tsx, toggle-collapse.ts, doc-table-of-contents.tsx
- State: DONE. Set by the document blocks pull request. Backend: `BlockEditingHandlerTests`, `BatchUpdateBlocksHandlerTests`, `ReorderBlocksHandlerTests`, `PageTrashedRefusalTests` and the block validators (Application filter `Features.Documents`: 129 passed). Design: `design-fidelity-docs.mock.e2e.spec.ts` against Final-Docs-2, light and dark (2 of 2 passed). Real e2e on the real stack 2026-11-15: `documents-blocks.real.e2e.spec.ts` (2 journeys) and `documents-structure.real.e2e.spec.ts` (3), 5 of 5 passed; they cover the main flow and the rejections (conflicting replay 409, unknown anchor 404, stale 412, missing version 400, bad mark, link and property 400, unknown type 400, cycle and foreign parent refused, failing batch stores nothing, trashed page refused).

### UC-DCT-E04 Use a table block

- Capability: E Block types and content contract
- Actors and permission: Editor.
- Preconditions: none.
- Input: rows of rich-text cells in the block's properties; add and remove rows and columns, header row.
- Output: the table is saved as typed properties; cells obey rich-text v1.
- Main flow: slash menu, Table; edit cells; table menu for rows and columns.
- No-op / rejection / concurrency / retry: an invalid cell is `400`; the whole table is one block, so two people editing different cells conflict on the block version (`412`).
- UI states: saved, conflict, validation error, read-only.
- Rules: product doc section 21A; `DCREQ015`.
- Acceptance: Given a 2 by 2 table, When a row is added and saved, Then reload shows 3 rows.
- Evidence: BE `BlockProperties` (table rows) · FE `table.ts`, `table-commands.ts`, `table-menu.tsx`, `block-wire.ts`; a table edit refused as stale keeps the member's cells in the recovery panel row by row (`draftRecoveryText`) under the note "A table is one block, so two people editing different cells still conflict" (`recovery.bodyTable`) · Design none · Tests `table-commands.component.test.tsx`, `table-mapping.unit.test.ts`, `block-wire-table.unit.test.ts` · Real e2e none
- State: DONE — table insert, rows and columns, header row, cell background, cell runs and delete (`table-commands.component.test.tsx`), wire mapping (`table-mapping.unit.test.ts`, `block-wire-table.unit.test.ts`), and a table refused as stale keeps the member's cells row by row in the recovery panel under `recovery.bodyTable` (`doc-page-text.unit.test.ts` draft recovery text). Accepted under the 2026-11-19 DoD (no artboard needed, no e2e).

### UC-DCT-E05 Add an image, file or video block

- Capability: E Block types and content contract
- Actors and permission: Editor of the page (upload and delete need edit; list and read need view, decision 10).
- Preconditions: a file of at most 100 MB with an allowed extension.
- Input: the file is uploaded as a Collaboration attachment of the page (target `documents.page`); the block stores only `attachmentId` and a caption (never base64, decision 4).
- Output: the block shows the file by an authorized content read; deleting the block does not hard-delete the object.
- Main flow: slash menu or drop; progress; the block appears.
- No-op / rejection / concurrency / retry: a blocked extension or oversize file is refused in the dialog; the upload retries with the same idempotency key; a person who can view the page can read the file, nobody gets a public URL.
- UI states: progress, error, retry, permission denied, read-only.
- Rules: product doc sections 69 to 71 (product rule DCT-022); `DCREQ144` to `DCREQ146`; decisions 4, 10. Attachments are Collaboration use cases: see [collaboration.md](collaboration.md).
- Acceptance: Given an image, When inserted and the page reloaded, Then it renders through an authorized read; a person without page access gets `404` for the file.
- Evidence: BE Collaboration page-attachment routes (see collaboration.md) · FE `media.tsx`, `media-commands.ts`, `attachment-uploads.ts`, `usePageAttachments` · Design none · Tests `media.component.test.tsx`, `attachment-uploads.unit.test.ts`, `page-attachments.unit.test.ts`, `PageAttachmentEndpointTests`, `PageAttachmentTests` · Real e2e none
- State: DONE — the client now has a video block: slash and Insert entries, an uploaded mp4 or webm becomes a video block, `<video controls>` plays the authorized content read (no public URL), caption, remove, loading, error with retry and read-only (`media.tsx` `VideoBlock`, `media-commands.ts`, `isPageVideo`, Video in the wire maps, HTML and Markdown export, version compare); the server accepts `attachmentId` and `caption` on Video (`BlockRules`). Image, file and video draw progress, error, retry under the same idempotency key, permission denied and read-only. Limit: a video is read whole as a blob, no range streaming. Tests `media.component.test.tsx` (video block, forbidden upload), `attachment-uploads.unit.test.ts`, `block-wire-unsupported.unit.test.ts`, `BlockPropertiesValidatorTests.Video_AcceptsAttachmentAndCaption_NotAWidth`, `PageAttachmentEndpointTests`, `PageAttachmentTests`.

### UC-DCT-E06 Embed a board in a page

- Capability: E Block types and content contract
- Actors and permission: Editor of the page to place it; the viewer's own right on the board to see it.
- Preconditions: the board exists and the editor can view it.
- Input: `boardId` and optional `viewId` in the block's properties.
- Output: a live view of the board shown inside the page for people who can view the board; others see "unavailable" without a hint whether it exists (decision 11).
- Main flow: slash menu, Board; choose a board and view.
- No-op / rejection / concurrency / retry: a deleted or archived target shows "unavailable"; the stored reference is kept.
- UI states: loading, unavailable, read-only, permission denied.
- Rules: product doc sections 38 to 44 (product rules DCT-014, DCT-015, DCT-020); `DCREQ122` to `DCREQ127`.
- Acceptance: Given a page that embeds a private board, When a person without access opens the page, Then they see "unavailable" and no board data.
- Evidence: BE block type `Board`; board reads in Work Management · FE `doc-embeds` tests, `media-host.ts` · Design none · Tests `doc-embeds.component.test.tsx`, `doc-embeds.unit.test.ts` · Real e2e none
- State: DONE — lead decision (2026-12-06): the server checks only the shape of `boardId` at write time and never whether the board exists or the writer can view it, because LD7 keeps embeds of a duplicated page pointing at the original board and LD27 makes every reader re-check their own right; a missing, archived, foreign or unreadable board shows "unavailable" without its name (decision 11). Tests `doc-embeds.component.test.tsx` (summary, unreadable fallback, loading, choose, read-only, filter) and `doc-embeds.unit.test.ts`.

### UC-DCT-E07 Reference another page

- Capability: E Block types and content contract
- Actors and permission: Editor places it; the reader sees the target's name only when the reader may read it.
- Preconditions: the target is an active page of the same workspace.
- Input: a `PageReference` block (`pageId`) or a `pageRef` mark.
- Output: a chip with the target's title and icon; unreadable, trashed or missing targets show one generic "page unavailable" (decisions 11, LD28); the target lists the referrer under backlinks (UC-DCT-G04).
- Main flow: type `[[` or use the slash menu; pick a page. Plain click opens the page in read-only mode; while editing Cmd or Ctrl+click opens it and Alt+Enter opens the chip under the caret (decision 21).
- No-op / rejection / concurrency / retry: a malformed page id is refused (`Documents_Block_PageReferenceTargetInvalid`); a target in another workspace is stored and reads as "page unavailable".
- UI states: loading, unavailable, read-only.
- Rules: product doc sections 20, 38 to 45; `DCREQ122` to `DCREQ127`; decisions 11, 21.
- Acceptance: Given a reference to a page the reader cannot see, When rendered, Then "page unavailable" with no title.
- Evidence: BE `BlockRules`, `GetPageBacklinks` · FE `mark-chips.tsx`, `doc-embeds` · Design Final-Docs-2 · Tests `mark-chips.component.test.tsx`, `BlockContentValidatorTests` · Real e2e `documents-trash-links.real.e2e.spec.ts`
- State: DONE — lead decision (2026-12-06): as for board embeds (UC-DCT-E06), the server checks only the shape of `pageId` (`BlockRules`, `Documents_Block_PageReferenceTargetInvalid` for a malformed id); a target in another workspace, trashed, deleted or unreadable is never in the reader's page list, so the chip reads "page unavailable" and nothing else (LD28). Tests `mark-chips.component.test.tsx` (Cmd-click opens a readable page, unavailable for any other), `doc-embeds.unit.test.ts` (never says whether an unreadable page exists; title and icon of a readable page), `BlockContentValidatorTests`, real spec `documents-trash-links.real.e2e.spec.ts`.

### UC-DCT-E08 Mention a person in a page

- Capability: E Block types and content contract
- Actors and permission: Editor.
- Preconditions: the person is a workspace member who can view the page.
- Input: a `mention` mark with the user id; suggestions list only people who can view the page (decisions 12, 42).
- Output: the person is notified once, when the mention is newly added in a saved edit, never for self-mentions and not on every save; removing the mention does not retract it. The notification path is Collaboration's.
- Main flow: type `@`, choose a person.
- No-op / rejection / concurrency / retry: a mention of someone who cannot view the page stays as text and sends nothing; the same mention saved again sends nothing.
- UI states: suggestion list loading and empty, saved.
- Rules: product doc sections 35, 63; `DCREQ153` to `DCREQ157`; decision 12. See [collaboration.md](collaboration.md).
- Acceptance: Given a new mention, When saved, Then one notification; When saved again unchanged, Then none.
- Evidence: BE `BlockMentions`, `BlockSaveTracker`, `PageBlocksSavedMentionConsumer` · FE `mention-trigger.tsx` · Design Final-Docs-2 · Tests `BlockMentionsTests`, `PageBlocksSavedTests`, `PageBlocksSavedConsumersTests`, `mention.component.test.tsx` (suggestion list: server people only, loading, empty, error with retry), `GetMentionSuggestionsTests`, `MentionSuggestionsAppRoleTests` · Real e2e none
- State: DONE — The suggestion list comes from the Collaboration read and offers only people who can view the page (UC-COL-B05). Accepted by the lead under the 2026-11-19 DoD (no e2e, no pixel proof).

### UC-DCT-E09 Open a block type this client does not know

- Capability: E Block types and content contract
- Actors and permission: any viewer.
- Preconditions: the server stores a type the client's decoder lacks (older web build, mobile).
- Input: a block with an unknown type.
- Output (lead decision LD24): the client shows a read-only placeholder "This block type is not supported in this app", keeps the block's id, type, content and properties untouched, never turns it into a paragraph, and never rewrites it; a save of other blocks leaves it as stored. The server refuses a write with an unknown type (`400`).
- Main flow: automatic on load.
- No-op / rejection / concurrency / retry: mobile and web share one decoder in docs-core (decision 26).
- UI states: read-only placeholder.
- Rules: product doc sections 81, 100 (product rule DCT-007); `DCREQ017`.
- Acceptance: Given a block of type `Whiteboard`, When opened in this client, Then a placeholder appears and the block is unchanged after any save.
- Evidence: BE `PageBlockSet.ParseType` (rejects unknown on write) · FE `block-wire.ts` in docs-core · Design none · Tests `docs-mobile-contract.mobile.test.ts` · Real e2e none
- State: DONE — `blockFromWire` in docs-core keeps an unknown wire type, content and properties as an `unsupported` block (it used to become a paragraph that a save could rewrite); the saver never updates, creates or retypes it; web draws a read-only placeholder "This block type is not supported in this app" that cannot be selected, retyped, dragged or deleted; mobile reads it through the same decoder (decision 26). Tests `block-wire-unsupported.unit.test.ts`, `doc-block-saver.unsupported.unit.test.ts`, `media.component.test.tsx` (a block type this client does not know), `docs-mobile-contract.mobile.test.ts`, `docs-mobile-renderer.mobile.test.tsx`.

## Capability F: Block ordering

Team capability 6 (team id DCT-006). Requirements `DCREQ018` to `DCREQ022`. Ordering uses `FractionalIndex` and `FractionalIndexGenerator` (product rule DCT-010).

### UC-DCT-F01 Insert a block between two blocks

- Capability: F Block ordering
- Actors and permission: Editor.
- Preconditions: the sibling named by `afterBlockId` is a live sibling under the same parent.
- Input: `afterBlockId`, `parentBlockId` on create; or placement on a batch upsert.
- Output: the server computes the sort key between the named block and the next one; the block shows exactly there after any reload.
- Main flow: Enter in the middle of a list, or the plus handle between blocks.
- No-op / rejection / concurrency / retry: an `afterBlockId` that is a block of this page but not a sibling under the parent is `400`; an `afterBlockId` that is not a block of this page is `404`; two people inserting after the same block get two distinct keys and both blocks stay.
- UI states: saved, conflict.
- Rules: product doc sections 28, 29; `DCREQ018` to `DCREQ021`.
- Acceptance: Given blocks A and B, When C is inserted after A, Then the order is A, C, B for every reader.
- Evidence: BE `PageBlockSet.PositionFor` (bounds from the named neighbours; `afterBlockId` that is not a sibling is `400`, a key from the client only between the named siblings), `FractionalIndexGenerator` · FE `block-insert.ts` · Design Final-Docs-2 · Tests `BlockEditingHandlerTests`, `BlockTreeRulesTests`, `block-mapping.unit.test.ts` · Real e2e none
- State: DONE. Set by the document blocks pull request. Backend: `BlockEditingHandlerTests`, `BatchUpdateBlocksHandlerTests`, `ReorderBlocksHandlerTests`, `PageTrashedRefusalTests` and the block validators (Application filter `Features.Documents`: 129 passed). Design: `design-fidelity-docs.mock.e2e.spec.ts` against Final-Docs-2, light and dark (2 of 2 passed). Real e2e on the real stack 2026-11-15: `documents-blocks.real.e2e.spec.ts` (2 journeys) and `documents-structure.real.e2e.spec.ts` (3), 5 of 5 passed; they cover the main flow and the rejections (conflicting replay 409, unknown anchor 404, stale 412, missing version 400, bad mark, link and property 400, unknown type 400, cycle and foreign parent refused, failing batch stores nothing, trashed page refused).

### UC-DCT-F02 Reorder blocks

- Capability: F Block ordering
- Actors and permission: Editor.
- Preconditions: the blocks are live in the page.
- Input: `{ pageId, items: [{ blockId, position, parentId }] }`; the client sends the sort keys (a hover grip, or Alt+Shift+Arrow Up or Down; moves are announced in a live region, decision 22).
- Output: blocks take the new keys and parents.
- Main flow: drag the grip or press the keys.
- No-op / rejection / concurrency / retry: lead decision LD11: the server accepts a key only when it lies between the siblings the request names, carries the block `expectedVersion`, treats an unchanged place as a no-op, and announces one page save. Shipped code takes the client's key as is, has no expected version, and does not announce a save (so no automatic version or live refresh). A block of another page is `404`.
- UI states: moving, conflict, announced result, read-only.
- Rules: product doc sections 27, 28, 30 (product rule DCT-010: ordering is server-authoritative); `DCREQ018`, `DCREQ021`.
- Acceptance: Given three blocks, When the third moves to the top, Then every reader sees it first and one page save is announced.
- Evidence: BE `POST /api/v1/blocks/reorder` body `{pageId, items: [{blockId, expectedVersion, parentId, afterBlockId, beforeBlockId, position}]}`, `ReorderBlocksCommandHandler` (one transaction through `PageBlockSet.Place`: version checked per item with `412` and the current block, trashed page refused, the key made by the server or a client key kept only between the named siblings, a block already between them is left alone, one page save announced when something moved, answers the moved blocks) · FE `createBlockApi.reorder` and `useReorderBlocks` send the new body (`ReorderBlocksInput.moves`); the editor's own moves (`block-move.ts`, `block-handle.tsx`, Alt+Shift+Arrow with a live-region announcement) still travel in `batch` through the same placement · Design none · Tests Application `ReorderBlocksHandlerTests` (8); Integration `BlockOrderConcurrencyIntegrationTests` (3); FE `block-move.component.test.tsx` (5), `BlockMoveFailureAtomicityTests` · Real e2e `frontend/e2e/real/documents-structure.real.e2e.spec.ts` test 2 (a block moves after a sibling at its version; a stale move is `412` and the order stays; a trashed page's block cannot be moved)
- State: DONE. Set by the document blocks pull request. Backend: `BlockEditingHandlerTests`, `BatchUpdateBlocksHandlerTests`, `ReorderBlocksHandlerTests`, `PageTrashedRefusalTests` and the block validators (Application filter `Features.Documents`: 129 passed). Design: `design-fidelity-docs.mock.e2e.spec.ts` against Final-Docs-2, light and dark (2 of 2 passed). Real e2e on the real stack 2026-11-15: `documents-blocks.real.e2e.spec.ts` (2 journeys) and `documents-structure.real.e2e.spec.ts` (3), 5 of 5 passed; they cover the main flow and the rejections (conflicting replay 409, unknown anchor 404, stale 412, missing version 400, bad mark, link and property 400, unknown type 400, cycle and foreign parent refused, failing batch stores nothing, trashed page refused).

### UC-DCT-F03 Nest or un-nest a block

- Capability: F Block ordering
- Actors and permission: Editor.
- Preconditions: the new parent is a live block of the same page and not a descendant of the moved block.
- Input: new parent and position (reorder or batch placement).
- Output: parent and position change together as one move (product doc section 27); a cross-page or cyclic state never commits.
- Main flow: Tab or Shift+Tab in a list; drag onto a parent.
- No-op / rejection / concurrency / retry: cycle is refused (`Documents_BlockTree_MoveWouldCreateCycle`); parent in another page is refused (`Documents_BlockTree_ParentMustBeInSamePage`); a failed move leaves the tree unchanged.
- UI states: moving, validation error.
- Rules: product doc sections 25 to 27 (product rules DCT-006, DCT-009); `DCREQ117` to `DCREQ120`.
- Acceptance: Given a block, When moved under its own child, Then refused and unchanged.
- Evidence: BE `Block.MoveUnder`, `BlockTreeRules` · FE `block-move.ts` · Design none · Tests `BlockHierarchyTests`, `BlockTreeRulesTests`, `BlockMoveFailureAtomicityTests` · Real e2e none · Verified by reading code 2026-11-09 (not run): Block.cs, block-move.ts, BlockHierarchyTests.cs, BlockMoveFailureAtomicityTests.cs, block-move.component.test.tsx
- State: DONE. Set by the document blocks pull request. Backend: `BlockEditingHandlerTests`, `BatchUpdateBlocksHandlerTests`, `ReorderBlocksHandlerTests`, `PageTrashedRefusalTests` and the block validators (Application filter `Features.Documents`: 129 passed). Design: `design-fidelity-docs.mock.e2e.spec.ts` against Final-Docs-2, light and dark (2 of 2 passed). Real e2e on the real stack 2026-11-15: `documents-blocks.real.e2e.spec.ts` (2 journeys) and `documents-structure.real.e2e.spec.ts` (3), 5 of 5 passed; they cover the main flow and the rejections (conflicting replay 409, unknown anchor 404, stale 412, missing version 400, bad mark, link and property 400, unknown type 400, cycle and foreign parent refused, failing batch stores nothing, trashed page refused).

### UC-DCT-F04 Insert many blocks densely

- Capability: F Block ordering
- Actors and permission: Editor.
- Preconditions: none.
- Input: repeated inserts at the same place, paste of long content, import.
- Output: keys stay valid and ordered; key length stays bounded.
- Main flow: automatic.
- No-op / rejection / concurrency / retry: a key that cannot be generated between two neighbours is a defined server rebalance of that sibling set (not defined yet); malformed keys are `400`.
- UI states: none.
- Rules: product doc section 28; team spec section 11 required tests; `DCREQ020`, `DCREQ022`.
- Acceptance: Given 1 000 inserts after the same block, When listed, Then order is the insert order reversed and every key is valid.
- Evidence: BE `FractionalIndexGenerator` · FE none · Design none · Tests none for Documents (Work Management has `WorkOrderingRebalancerTests` for its own ordering) · Real e2e none
- State: DONE. Set by the document blocks pull request. Backend: `BlockEditingHandlerTests`, `BatchUpdateBlocksHandlerTests`, `ReorderBlocksHandlerTests`, `PageTrashedRefusalTests` and the block validators (Application filter `Features.Documents`: 129 passed). Design: `design-fidelity-docs.mock.e2e.spec.ts` against Final-Docs-2, light and dark (2 of 2 passed). Real e2e on the real stack 2026-11-15: `documents-blocks.real.e2e.spec.ts` (2 journeys) and `documents-structure.real.e2e.spec.ts` (3), 5 of 5 passed; they cover the main flow and the rejections (conflicting replay 409, unknown anchor 404, stale 412, missing version 400, bad mark, link and property 400, unknown type 400, cycle and foreign parent refused, failing batch stores nothing, trashed page refused).

## Capability G: Document query and loading

Team capability 7 (team id DCT-007). Requirements `DCREQ023` to `DCREQ026`, `DCREQ122` to `DCREQ127`, `DCREQ140`, `DCREQ141`.

### UC-DCT-G01 Open a page

- Capability: G Document query and loading
- Actors and permission: Viewer of the page (`ViewPage`).
- Preconditions: the page is active.
- Input: page id.
- Output: the page (title, icon, Space, status, version), its breadcrumb and its live blocks in order, each with id, type, content, properties and version.
- Main flow: 1. The route loads the page, breadcrumb and blocks. 2. The editor renders; the title and the first blocks show.
- No-op / rejection / concurrency / retry: a missing, deleted, other-workspace or unreadable page gives the identical `404`; the client shows one "no access" state for all of them. A trashed page stays readable to the people who may view it so it can show its trash state, and every write to it is refused with the rule code (decision recorded in UC-DCT-I06).
- UI states: loading skeleton, error with retry, no access, read-only, empty page ("Type / to add").
- Rules: product doc sections 7, 8, 99; `DCREQ023`, `DCREQ025`, `DCREQ026`.
- Acceptance: Given a readable page, When opened, Then title and blocks render in order. Given an unreadable page and a missing page, Then the same `404` body.
- Evidence: BE `GET /api/v1/pages/{pageId}`, `GET /api/v1/pages/{pageId}/blocks`, `GetPageQueryHandler`, `GetPageBlocksQueryHandler` · FE route `/workspaces/$workspaceId/docs/$docId`, `usePage`, `usePageBlocks`, `DocPageScreen` · Design Final-Docs-2, Final-Docs-2-Dem, Final-Docs-2-320 · Tests `PageReadVersionTests`, `DocumentsOpenApiShapeTests` · Real e2e `documents.real.e2e.spec.ts`
- State: DONE (2026-12-06). Line 1: `OpenPageNotFoundTests` (a missing page and a page deleted for good give the same not found on the page and block reads; an empty page opens as an empty list), `PageReadVersionTests`, `PageTrashedRefusalTests`; Application filter `Features.Documents` 210 of 210; `DocumentsNonMemberNotFoundTests` (Integration on the application role, 4 of 4, 2026-12-06): an outsider of the same or another account gets the same refusal as for a made-up id on every page route. The trashed-page line of the catalog contradicted the UC-DCT-I06 decision and is aligned to it. Line 2: route, loading, error with retry (`doc-page-load-failure.component.test.tsx`), no access (`docs-no-access.mock.e2e.spec.ts`), read-only and empty states; docs web 280 of 280. Line 3: `design-fidelity-docs.mock.e2e.spec.ts` at 1440, light and dark, passes against Final-Docs-2 within 1 px (2 of 2, 2026-12-06). Found and fixed: the page bar wrapped to two rows (75 px against 49) since Follow and Add subpage joined it, which pushed every box below by 26 px; the bar now keeps one row and the breadcrumb gives way. The side-panel tab row, which gained Files and Activity after the board, scrolls sideways instead of running under the close button; the spec finds the Comments tab by name. Line 4: `documents.real.e2e.spec.ts`; real e2e not required by the coordinator DoD of 2026-11-19.

### UC-DCT-G02 List the pages of a workspace

- Capability: G Document query and loading
- Actors and permission: workspace member (`ViewWorkspace`), per-page `ViewPage` filter.
- Preconditions: none.
- Input: workspace id; cursor and page size 200 (lead decision LD15).
- Output: the active pages the caller may see, by title; trashed pages absent.
- Main flow: used by pickers, search seeds, favorites and import targets.
- No-op / rejection / concurrency / retry: an empty result is `200` with an empty list. Built: a cursor page in id order, default 50, at most 200 (`cursor`, `limit`; a bad cursor or limit is `400`); the client follows `nextCursor` to the end, and sorts by title, because the tree, pickers and search seeds show the whole list.
- UI states: loading, empty, error.
- Rules: product doc sections 7, 8; `DCREQ024`, `DCREQ025`.
- Acceptance: Given 450 pages, When listed, Then 3 pages of results of at most 200 each, none hidden-page data.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/pages`, `GetWorkspacePagesQueryHandler`, `DocumentCursor` · FE `usePageList`, `page.api.ts` `getList`, `read-all-pages.ts` · Design none · Tests `PageListPagingTests`, `PageReadVersionTests`, `PageViewAccessTests`, `DocumentsOpenApiShapeTests`, `page-list-paging.unit.test.ts`, `contract-conformance.unit.test.ts` · Real e2e none
- State: DONE (2026-12-06). Line 1: cursor paging, 50 by default and at most 200, a bad cursor or limit is 400 (`PageListPagingTests`, `PageViewAccessTests`, `PageReadVersionTests`; Application filter `Features.Documents` 210 of 210). Line 2: the client follows `nextCursor` to the end and sorts by title (`page-list-paging.unit.test.ts`, `contract-conformance.unit.test.ts`; docs node suite 238 of 238). Line 3: no board draws the list on its own; it feeds the tree, pickers and search seeds, which are drawn and measured with their screens. Line 4: real e2e not required by the coordinator DoD of 2026-11-19; owner tests by hand.

### UC-DCT-G03 Search pages by title

- Capability: G Document query and loading
- Actors and permission: workspace member; results filtered by `ViewPage`.
- Preconditions: query of at least 2 characters.
- Input: `query`.
- Output: up to 25 active pages whose title contains the text (case insensitive; mark-insensitive is a later index step, decision 33), by title. Command search (⌘K) shows at most 5 docs, by title only.
- Main flow: the docs search box and the command palette call it.
- No-op / rejection / concurrency / retry: a shorter query returns an empty list; a page the caller cannot read never appears (not even by count). Search is derived state and never decides access (product rule DCT-021).
- UI states: loading, empty ("No match"), error.
- Rules: product doc section 67; `DCREQ140`, `DCREQ141`; decision 33.
- Acceptance: Given a private page "Salary plan", When another member searches "salary", Then no result.
- Evidence: BE `GET /api/v1/workspaces/{workspaceId}/pages/search`, `SearchPagesQueryHandler`, `PageSearchFactsAdapterTests` · FE `useDocsSearch`, `search.api.ts` · Design Final-Command · Tests `PageSearchFactsAdapterTests`, `PageViewAccessTests`, `PageReadVersionTests` · Real e2e none
- State: DONE (2026-12-06). Line 1: `SearchPagesQueryHandler` inside one workspace after the ViewPage filter, at most 25 by title (`PageSearchFactsAdapterTests`, `PageViewAccessTests`, `PageReadVersionTests`; Application filter `Features.Documents` 210 of 210); the lead decision of 2026-11-15 keeps `lower(title) LIKE`. Line 2: the docs search box and the command palette (`useDocsSearch`, `command-palette-view.unit.test.ts`). Line 3: Final-Command. Line 4: real e2e not required by the coordinator DoD of 2026-11-19.

### UC-DCT-G04 Read the pages that reference this page

- Capability: G Document query and loading
- Actors and permission: Viewer of the page.
- Preconditions: none.
- Input: page id.
- Output: pages that name this page, readable by the caller only, with title, icon and Space (the department name is shown only when the caller can see that Space).
- Main flow: the editor side panel Links tab lists them.
- No-op / rejection / concurrency / retry: trashed referrers are absent; unreadable referrers are absent without a count.
- UI states: loading, empty ("No page links here"), error.
- Rules: product doc sections 20, 38, 40 (product rule DCT-014); `DCREQ122`, `DCREQ125`.
- Acceptance: Given page A references B, When B is opened, Then A is listed in B's backlinks; a reader who cannot see A does not see it.
- Evidence: BE `GET /api/v1/pages/{pageId}/backlinks`, `GetPageBacklinksQueryHandler` · FE `usePageBacklinks` · Design Final-Docs-2 (Liên kết tab) · Tests `PageBacklinksHandlerTests`, `PageViewAccessTests`, `GovernanceResourcePermissionFlowTests` · Real e2e `documents-trash-links.real.e2e.spec.ts`
- State: DONE (2026-12-06). Line 1: `PageBacklinksHandlerTests` (5: an unreadable referrer is absent and its title appears nowhere, a trashed referrer is absent, an empty list, a missing page is not found, the cut at 200), `PageViewAccessTests`; Application filter `Features.Documents` 210 of 210; `DocumentsNonMemberNotFoundTests` (Integration, 4 of 4, 2026-12-06) gives an outsider the same refusal as a made-up id on the backlinks route. Line 2: the Links tab lists them (`usePageBacklinks`, docs web suite 280 of 280). Line 3: Final-Docs-2 Liên kết tab, measured at 1440 in `design-fidelity-docs.mock.e2e.spec.ts` (rbody, rh3, rli1 entries). Line 4: `documents-trash-links.real.e2e.spec.ts`.

### UC-DCT-G05 Show the tasks and boards linked to a page

- Capability: G Document query and loading
- Actors and permission: Viewer of the page; each task or board shown only if the viewer may see it.
- Preconditions: items were linked to the page from Work Management.
- Input: page id.
- Output: "Related work" card with linked tasks and boards; unreadable ones show a locked row without title.
- Main flow: the page loads links owned by Work Management (the page stores no copy; link create and remove belong to Work Management, product rule DCT-020).
- No-op / rejection / concurrency / retry: removing a link removes the relation only (`DCREQ126`); a deleted target shows unavailable (`DCREQ127`). The Documents `ResourceLink` aggregate and its table were dead code and are removed (LD29, migration `DropDocumentsResourceLinks`).
- UI states: loading, empty, locked row, error.
- Rules: product doc sections 38 to 45 (product rules DCT-014, DCT-015); `DCREQ122` to `DCREQ127`. Owner: [work-management.md](work-management.md).
- Acceptance: Given a page linked to two items and one is on a board the reader may not see, Then the reader sees one row and one locked row without a name.
- Evidence: BE `GET /api/v1/pages/{pageId}/linked-items` (`WorkManagement.BoardItems.ListPageLinkedItems`, `ListPageLinkedItemsQueryHandler`: asks ViewPage on the page; names only items on boards the reader may see, counts the rest and deleted items in `hiddenCount`; at most 200 links), `POST /api/v1/board-items/{itemId}/link-page` (Work Management) · FE docs-state `getLinkedItems`, `createUsePageLinkedItems`; `DocPageScreen` adds the linked items to the tasks the host resolves and draws one locked row per hidden item in the Links tab; mock-backend `wm.boardItems.pageLinkedItems` · Design Final-Docs-2 (Liên kết tab rows, locked row) · Tests `PageLinkedItemsTests` (4), `ItemPageLinkTests`, `DocumentsNonMemberNotFoundTests` (Integration), `doc-page-related-work.component.test.tsx`, mock-backend `card-actions.unit.test.ts` · Real e2e none
- State: DONE (2026-12-06). Line 1: the page side had no read of the links (the panel only showed tasks named in the text); built `GET /pages/{pageId}/linked-items` in Work Management, which owns the link. `PageLinkedItemsTests` 4 of 4: an item on a board the reader cannot see and a deleted item are counted, never named; links of another workspace are never read; the query asks ViewPage on the page. Failing-first proof: with the board filter removed, the visibility test fails (1 of 4). `DocumentsNonMemberNotFoundTests` (Integration on the application role, 4 of 4): an outsider of the same or another account gets the same refusal on the new route as for a made-up id, and the page owner reads it (200). Line 2: the Links tab lists linked items with the tasks named in the text, a hidden one as the locked row (`doc-page-related-work.component.test.tsx`: the host resolves the linked item, one locked row for one hidden item). Line 3: the rows are the drawn Liên kết tab rows of Final-Docs-2 (mentioned task and locked row); the default mock page has no linked item, so the 1440 measure is unchanged. Line 4: real e2e not required by the coordinator DoD of 2026-11-19.

### UC-DCT-G06 Load a very large page (enterprise baseline)

- Capability: G Document query and loading
- Actors and permission: Viewer.
- Preconditions: none.
- Input: page id.
- Output (lead decision LD14): a page holds at most 5 000 live blocks (a create beyond it is refused); the block read returns them in order with a cursor of 1 000 blocks; the client renders the first window at once and loads the rest while scrolling.
- Main flow: automatic.
- No-op / rejection / concurrency / retry: the cap is a business-rule error with the limit named.
- UI states: loading more, error with retry.
- Rules: product doc section 99; `DCREQ024`; AGENTS.md section 25.
- Acceptance: Given a page with 5 000 blocks, When opened, Then the first window renders before the rest is fetched. When a 5 001st block is created, Then refused.
- Evidence: BE `PageRules.MaxBlocksPerPage` (5 000), enforced by `CreateBlockCommandHandler` and `PageBlockSet.EnsureWithinLimit`; `GetPageBlocksQueryHandler` answers a cursor page of at most 1 000 (`DocumentCursor.ClampBlockLimit`) · FE docs-state `block.api.ts` `getWindow`, `use-page-blocks.ts` (the first window resolves the read so the page renders, the rest is appended in the background), `load-block-windows.ts` (three tries per window, then a retry from where it stopped); docs-web `doc-article-surface.tsx` shows "Không tải được phần còn lại · Thử lại"; mobile `apps/mobile/src/docs/document-api.ts` follows every window; mock-backend `documents/blocks.handlers.ts` pages the same way · Design none (one inline retry line) · Tests `BatchUpdateBlocksHandlerTests.ABatchThatWouldPassTheBlockLimit_IsRefused_ButOneThatReachesIt_Succeeds`, `PageBlockPagingTests` (3: 2 500 blocks in three windows in order, a limit never above 1 000, a block added before the cursor does not shift the next window), docs-state `load-block-windows.unit.test.ts` (2), docs-web `doc-page-surfaces.interaction.component.test.tsx` (retry line), mobile `document-api.mobile.test.ts` · Real e2e none
- State: DONE (2026-12-06). Line 1: the 5 000-block cap on create and batch (`BatchUpdateBlocksHandlerTests`), cursor windows of at most 1 000 in order (`PageBlockPagingTests` 3); Application filter `Features.Documents` 210 of 210. Line 2: the first window renders at once and the rest loads in the background with an inline retry (`load-block-windows.unit.test.ts`, `doc-page-surfaces.interaction.component.test.tsx`; docs web 280 of 280, node 238 of 238; mobile `document-api.mobile.test.ts`, mobile 46 of 46). Line 3: one inline retry line, no board. Line 4: real e2e not required by the coordinator DoD of 2026-11-19.

### UC-DCT-G07 Search inside page text (enterprise baseline)

- Capability: G Document query and loading
- Actors and permission: workspace member.
- Preconditions: a derived search projection of block text exists.
- Input: query.
- Output: pages whose body matches, with a snippet; filtered by `ViewPage`; index lag never changes content (product rule DCT-021).
- Main flow: the docs search and ⌘K show body matches after title matches once built (ADR-010 keeps title-only for now, decision 33).
- No-op / rejection / concurrency / retry: a deleted page leaves the index; a revoked reader stops seeing the snippet.
- UI states: loading, empty, error.
- Rules: product doc sections 67, 68; `DCREQ140`, `DCREQ141`; Notion and Confluence search body text.
- Acceptance: Given the word "payroll" inside a readable page, When searched, Then the page with a snippet; for an unreadable page, nothing.
- Evidence: BE `Block.SearchText` kept by the domain from the content (`BlockSearchText`: every text in reading order, groups parted by a space, task tokens left out), column `docs.blocks.search_text` with the trigram index `ix_blocks_search_text_trgm` (migration `AddBlockSearchText` fills existing blocks and builds the index CONCURRENTLY); `PageSearchFactsAdapter` returns title matches first, then pages whose live blocks match, newest change first, inside the readable set, each with `SearchExcerpt` of its first matching block; the command search answers `match.kind = "content"` with the excerpt · FE the command palette's "khớp trong nội dung: “…”" note (`command-palette-view.ts` `toSearchDocs`), mock-backend `mock-command-search.ts` answers the same shape · Design the command palette boards · Tests `BlockSearchTextTests` (3), `PageSearchFactsAdapterTests` (3 new: text after titles with the excerpt; unreadable, archived page and deleted block never returned; text matches fill only the room left), `CommandSearchVisibilityIntegrationTests.APageWhoseTextMatches_…_UCDCTG07` on PostgreSQL (the index exists, the order and the excerpt), web `command-palette-view.unit.test.ts` · Real e2e none
- State: DONE (2026-12-06). Line 1: `Block.SearchText` with the trigram index, title matches first then text matches with the excerpt, inside the readable set (`BlockSearchTextTests` 3, `PageSearchFactsAdapterTests`; Application filter `Features.Documents` 210 of 210; `CommandSearchVisibilityIntegrationTests` on PostgreSQL in CI). Line 2: the command palette's content-match note (`command-palette-view.unit.test.ts`). Line 3: the command palette boards. Line 4: real e2e not required by the coordinator DoD of 2026-11-19. Page search in the docs sidebar stays title only (decision 33).

## Capability H: Editor state reconciliation

Team capability 8 (team id DCT-008). Requirements `DCREQ027` to `DCREQ031`. Decisions 1, 3, 5, 25, 26 and 75. The editor engine is TipTap 3 inside `docs-web` (decision 1); server state stays in the query cache, never in a second document store.

### UC-DCT-H01 Autosave edits and show the saved state

- Capability: H Editor state reconciliation
- Actors and permission: Editor.
- Preconditions: the page is open and editable.
- Input: typing, formatting, block moves.
- Output: edits are sent as block writes with their versions; the page bar shows "Saving" then "Saved" with the last editor and time; the word count updates.
- Main flow: the saver collects changed blocks, sends them (batch or single), takes the new versions from the answer, and keeps unsent typing in the editor.
- No-op / rejection / concurrency / retry: unchanged blocks are not sent; a failed write keeps the text, shows "Not saved" with Retry, and retries with the same payload.
- UI states: saving, saved, not saved with retry, offline, conflict, read-only.
- Rules: product doc section 99; `DCREQ027`, `DCREQ028`.
- Acceptance: Given typing, When the person leaves the block, Then the block is stored and the bar says Saved. Given the network drops, Then the bar says Not saved and the text stays.
- Evidence: BE block routes (D02, D03) · FE `doc-block-saver.ts`, `useDocSaver`, `doc-page-bar-surface.tsx` · Design Final-Docs-2 · Tests `doc-block-saver.unit.test.ts`, `doc-editor.component.test.tsx` · Real e2e `documents.real.e2e.spec.ts`, `documents-editor-state.real.e2e.spec.ts`
- State: DONE (2026-12-06). Line 1: block routes with versions (D02, D03). Line 2: the saver sends only changed blocks, keeps failed text with "Not saved" and Retry, retries the same payload (`doc-block-saver.unit.test.ts`, `doc-editor.component.test.tsx`, `doc-page-surfaces.interaction.component.test.tsx` `docs.page.bar:saving`; docs node 238 of 238, web 280 of 280). Line 3: normal state measured at 1440 light and dark (`design-fidelity-docs.mock.e2e.spec.ts`); the saving, not-saved and offline bar states have no board and were reviewed as screenshots on 2026-11-16 (18 frames). Line 4: `documents-editor-state.real.e2e.spec.ts` 4 of 4 (2026-11-16). The 390 bar wrap belongs to UC-DCT-H07.

### UC-DCT-H02 Rebase after a stale save

- Capability: H Editor state reconciliation
- Actors and permission: Editor.
- Preconditions: another person (or another tab) changed the same block.
- Input: a `412` carrying the current block.
- Output: the editor replaces the block with the stored one and keeps the person's text in a visible conflict notice so nothing typed is lost; at most 5 rebases per save, then the save stops with a message.
- Main flow: the saver catches `BlockVersionConflict`, applies the stored block, re-applies the person's change when it does not overlap, otherwise raises `onConflict`.
- No-op / rejection / concurrency / retry: the person chooses to keep theirs (resend with the new version) or take the stored one.
- UI states: conflict notice with both texts, saving.
- Rules: product doc sections 31, 32 (product rule DCT-011); `DCREQ030`, `DCREQ031`; decision 3 (no CRDT, no OT).
- Acceptance: Given two editors on one block, When both save, Then the second sees the first's text, keeps their own in the notice, and no text is lost.
- Evidence: BE `PageBlockSet.Stale` (`412` with `currentBlock`) · FE `BlockVersionConflict`, `onConflict` in `doc-block-saver.ts` · Design none (notice not drawn) · Tests `doc-block-saver.unit.test.ts`, `BlockEditingHandlerTests` · Real e2e `documents-editor-state.real.e2e.spec.ts`
- State: DONE (2026-12-06). Line 1: `PageBlockSet.Stale` answers 412 with the current block (`BlockEditingHandlerTests`, Application filter `Features.Documents` 210 of 210). Line 2: the saver takes the stored block, hands the member's text to the "Your unsaved edit" notice (Re-apply, Copy, Dismiss) and stops after 5 rebases (`doc-block-saver.unit.test.ts` "takes the stored block on a 412…", docs node 238 of 238). Line 3: the notice has no board; reviewed as screenshots with the editor states. Line 4: `documents-editor-state.real.e2e.spec.ts` (2026-11-16): nothing typed is lost.

### UC-DCT-H03 Roll back a failed optimistic write

- Capability: H Editor state reconciliation
- Actors and permission: Editor.
- Preconditions: an optimistic block create, delete, move or type change was shown before the server answered.
- Input: a rejected write (`400`, `404`, `412`, network).
- Output: the editor reverts that change to the last stored state and shows why; a temporary client id is replaced by the stored block's id (the editor chooses the id up front, so there is none to swap).
- Main flow: snapshot, optimistic patch, request, reconcile or roll back, refetch.
- No-op / rejection / concurrency / retry: a late answer from an earlier page or workspace never changes the current page.
- UI states: pending, error toast, conflict.
- Rules: product doc section 99; team spec section 13 "mutation reconciliation"; `DCREQ028`, `DCREQ029`.
- Acceptance: Given a block write the server refuses, Then the text stays in the editor with "Not saved" and Retry (or, when the page turned read-only, in "Your unsaved text"), nothing is stored, and the person sees why.
- Evidence: BE block routes · FE `doc-block-saver.ts`, `useDocSaver`, `doc-page-bar-surface.tsx` · Design none · Tests `doc-block-saver.unit.test.ts`, `doc-page-surfaces.interaction.component.test.tsx`, `docs-blocks-trash.unit.test.ts` · Real e2e `documents-editor-state.real.e2e.spec.ts`, `documents-refused-write.real.e2e.spec.ts` 5 of 5
- State: DONE (2026-12-06). Lead decision 2026-12-06: the editor is the only screen that writes blocks, and the decision of 2026-11-15 keeps a refused block with its text until Retry, so the acceptance now says what the editor does; the three list-style rollback hooks (`useCreateBlock`, `useDeleteBlock`, `useReorderBlocks`) were used by no screen and are removed with their test. Line 1: the block routes refuse with the rule code. Line 2: `doc-block-saver.unit.test.ts` (a failure keeps the text pending and retries the same writes; a lost right stops retrying), docs node 238 of 238. Line 3: the not-saved bar state, reviewed as screenshots (no board). Line 4: `documents-editor-state.real.e2e.spec.ts` and `documents-refused-write.real.e2e.spec.ts` 5 of 5 (2026-11-16). A late answer cannot reach another page: every docs query key carries the workspace and page id.

### UC-DCT-H04 Edit while offline

- Capability: H Editor state reconciliation
- Actors and permission: Editor.
- Preconditions: the connection is lost with the page open.
- Input: typing while offline.
- Output (lead decision LD16): true offline editing is not supported. The bar says "Offline, changes not saved yet", unsent edits stay in the open tab, and the browser warns before the tab closes; on reconnect the saver sends them with their expected versions and conflicts follow UC-DCT-H02. Structural actions (create page, move, trash, import) are disabled while offline.
- Main flow: automatic on connection change.
- No-op / rejection / concurrency / retry: access is checked again when the writes arrive; revoked access follows UC-DCT-I07.
- UI states: offline banner, not saved, saving after reconnect.
- Rules: product doc section 101; `DCREQ031`.
- Acceptance: Given an offline typing session of one minute, When the connection returns, Then the text is saved or shown as a conflict, never silently dropped.
- Evidence: BE none · FE `useOnline`, the `offline` save state of `doc-page-bar-surface.tsx`, the `beforeunload` warning and the resend on reconnect in `doc-page-screen.tsx` · Design none (Doc-Page states on the Docs canvas v23) · Tests `use-online.component.test.tsx`, `doc-page-surfaces.interaction.component.test.tsx` (`docs.page.bar:offline`) · Real e2e `documents-editor-state.real.e2e.spec.ts`
- State: DONE (2026-12-06). Line 1: no backend part (writes carry their versions on reconnect). Line 2: `useOnline`, the offline bar state, the `beforeunload` warning and the resend on reconnect (`use-online.component.test.tsx`, `doc-page-surfaces.interaction.component.test.tsx` `docs.page.bar:offline`; docs web 280 of 280). Line 3: the offline bar has no board; reviewed at 1440 light and 1024 dark. Line 4: `documents-editor-state.real.e2e.spec.ts` (2026-11-16): offline bar, Import disabled, text stored after reconnect; a stale block after reconnect follows the saver's 412 path proven in UC-DCT-H02.

### UC-DCT-H05 Find and replace in a page

- Capability: H Editor state reconciliation
- Actors and permission: Editor (replace), Viewer (find).
- Preconditions: none.
- Input: search text, case and whole-word options, replacement.
- Output: matches highlighted; replace one or all as normal block edits.
- Main flow: Edit menu, Find; panel with next and previous.
- No-op / rejection / concurrency / retry: replace-all is one batch; a stale block is rebased as UC-DCT-H02.
- UI states: no matches, read-only (replace hidden).
- Rules: product doc section 99.
- Acceptance: Given three matches, When Replace all runs, Then three runs change in one save.
- Evidence: BE batch route · FE `find-replace.ts`, `find-panel.tsx` · Design none · Tests `find-replace.component.test.tsx` · Real e2e `documents-editor-state.real.e2e.spec.ts`
- State: DONE (2026-12-06). Line 1: the batch route. Line 2: `find-replace.component.test.tsx` (find, case, whole word, replace one and all, Replace hidden for a viewer); replace-all edits the editor and saves through the same saver, which does not know where an edit came from, so a stale block in a replace takes the UC-DCT-H02 path proven in `doc-block-saver.unit.test.ts`. Line 3: no board; screenshots reviewed at 1440 light and dark and 390 dark. Line 4: `documents-editor-state.real.e2e.spec.ts` (2026-11-16): three matches, one batch, "No results".

### UC-DCT-H06 Read a page on a phone app

- Capability: H Editor state reconciliation
- Actors and permission: Viewer.
- Preconditions: a mobile host with a session.
- Input: page id.
- Output (decisions 25, 26): read-only rendering of all block types known to the shared decoder; toggles always expanded; images and files through the host's `renderAttachment` (placeholder otherwise); a missing, forbidden or other-workspace page shows one identical "no access" state. The Expo route fetches blocks in the host.
- Main flow: open from the host's route.
- No-op / rejection / concurrency / retry: unknown types show the placeholder (UC-DCT-E09); no writes exist.
- UI states: loading, error, no access, empty.
- Rules: product doc sections 100, 102; `DCREQ017`; decisions 25, 26.
- Acceptance: Given a page with a table and a toggle, When opened on mobile, Then both render and nothing is editable.
- Evidence: BE `GET /api/v1/pages/{pageId}`, `GET /api/v1/pages/{pageId}/blocks` · FE `MobileDocumentScreen` in `docs-mobile` · Design Final-M-Docs · Tests `docs-mobile-screen.mobile.test.tsx`, `docs-mobile-renderer.mobile.test.tsx`, `docs-mobile-layout.mobile.test.tsx`, `docs-mobile-contract.mobile.test.ts` · Real e2e none · Verified by reading code 2026-11-09 (not run): GetPageEndpoint.cs, ListPageBlocksEndpoint.cs, mobile-document-screen.tsx, docs-mobile-screen.mobile.test.tsx
- State: DONE (2026-12-06). Line 1: the page and block reads. Line 2: `MobileDocumentScreen` read-only, toggles open, attachments through the host, one no-access state (`docs-mobile` suites, mobile 46 of 46 on 2026-12-06). Line 3: Final-M-Docs. Line 4: the host is a native app; real e2e not required by the coordinator DoD of 2026-11-19, owner tests by hand.

### UC-DCT-H07 Use the 320 px page and its overflow sheet

- Capability: H Editor state reconciliation
- Actors and permission: Viewer, Editor.
- Preconditions: viewport 320 to 480 px.
- Input: taps.
- Output (decision 75): Back to Docs, Comments with count and More; the side panel is a bottom sheet (Links, Contents, Comments) at most 85 percent of the viewport; Share, Approve, Contents and History live in the More sheet; no extra tab bar; the global bottom bar is hidden on Docs; menu and tool rows scroll sideways with a fade; every control is at least 44 px.
- Main flow: automatic by viewport.
- No-op / rejection / concurrency / retry: none.
- UI states: sheet open and closed, loading, read-only.
- Rules: product doc sections 99, 102; decision 75.
- Acceptance: Given 320 px, When the page opens, Then no horizontal page scroll and the sheet reaches Links, Contents and Comments.
- Evidence: BE none · FE `doc-page-bar-surface.tsx` (phone bar: Back, title, Comments with count, More; save line under it), `doc-more-sheet-surface.tsx` (More sheet: Share, Approve disabled with its reason, Contents, History, then Follow, Add subpage and Discuss so no header action is lost), `use-doc-phone.ts` (below 640 px, the side-panel sheet breakpoint), `doc-menu-bar-surface.tsx` and `doc-toolbar-surface.tsx` (44 px rows that scroll sideways with an edge fade, menus open as fixed panels), `doc-side-panel-surface.tsx`, `use-doc-panel-open.ts` · Design Final-Docs-2-320, Final-Docs-2-320-Sheet, Final-M-Docs, Final-Docs-2-Notes · Tests `doc-phone-bar.component.test.tsx` (6), `use-doc-panel-open.component.test.tsx`, `doc-page-surfaces.interaction.component.test.tsx`, `design-fidelity-docs-320.mock.e2e.spec.ts` (14), `design-fidelity-docs.mock.e2e.spec.ts`, `docs-page.mock.e2e.spec.ts` · Real e2e none
- State: DONE (2026-12-06). Line 1: no backend part. Line 2: the phone chrome is rebuilt: a 52 px bar with Back, the title, Comments with its count and More; More opens a bottom sheet under 85 percent of the screen with 44 px rows (Share, Approve disabled with its reason, Contents, History, and Follow, Add subpage and Discuss, which had no other place on a phone); Escape or Close dismisses it and focus returns to More; the menu and tool rows are 44 high, scroll sideways without wrapping, every control at least 44 px, the paragraph select 132 by 44 (`doc-phone-bar.component.test.tsx` 6 of 6, docs web suite 255 of 255). Line 3: `design-fidelity-docs-320.mock.e2e.spec.ts` 14 of 14, light and dark: header, Back, Comments, More, save line, menu row, first and last menu, tool row, Undo and the paragraph select within 1 px of Final-Docs-2-320; no sideways page scroll at 320 and 390; the side-panel sheet reaches Links, Contents and Comments; the desktop page at 1440 is unchanged (`design-fidelity-docs.mock.e2e.spec.ts` light and dark pass). The web app has no global bottom bar to hide. Line 4: real e2e not required by the coordinator DoD of 2026-11-19. Noted, not changed: Back leads to workspace Home (there is no Docs index route); Escape does not close the side-panel sheet; presence avatars and word counts are not shown on a phone; the More sheet has no Copy link row (the use case names four rows).

### UC-DCT-H08 Edit with keyboard and screen reader

- Capability: H Editor state reconciliation
- Actors and permission: Editor.
- Preconditions: none.
- Input: keys: formatting and block shortcuts from the shortcut catalog, Alt+Shift+Arrow to move a block, Alt+Enter on a page chip, Cmd or Ctrl+click on a chip.
- Output: every action has a keyboard route; moves and saves are announced in a live region; headings, lists, checklists and code keep their semantics; no shortcut hint appears on buttons (tooltips, `aria-keyshortcuts` and the shortcut sheet carry them).
- Main flow: automatic.
- No-op / rejection / concurrency / retry: none.
- UI states: focus visible, announcements, reduced motion.
- Rules: product doc section 102; `docs/quality/accessibility-standard.md`.
- Acceptance: Given the editor, When a block moves by keyboard, Then the new place is announced and no axe serious violation is reported.
- Evidence: BE none · FE `shortcut-catalog.ts`, `doc-keys.ts`, `block-handle.tsx` · Design Final-Docs-2 · Tests `block-move.component.test.tsx`, `doc-menu-bar.component.test.tsx`, `docs-keyboard-move.mock.e2e.spec.ts` · Real e2e `documents-keyboard.real.e2e.spec.ts` 5 of 5
- State: DONE — Real e2e `documents-keyboard.real.e2e.spec.ts` passed 5 runs in a row on the real stack (2026-11-16): click a block, Alt+Shift+ArrowDown then ArrowUp with no wait, the place is announced ("Block moved to position 2 of 3"), the stored order follows, a reload keeps it. Root cause of the old failure (the caret stayed at the start after a click, so the key moved nothing): ProseMirror reads a click's caret on the browser `selectionchange` event, which a busy page delivers after the next key; the shortcut ran on the old caret. `moveBlockBy` in `block-move.ts` now reads the page's selection first. Reproduced before the fix in `docs-keyboard-move.mock.e2e.spec.ts` (the key sent in the same task as the click, 5 of 5 failed; with `VITE_MOCK_LATENCY=slow`, 2 of 10), after the fix 20 of 20 including slow. Axe finds no serious or critical violation after a move at 1440 and 390 (same spec) and on the open editor in the real stack. `block-move.component.test.tsx` 5 of 5. Drawn: Final-Docs-2 (the editor); no new visual is added, the grip uses the focus-ring token. Not owner-checked by hand yet.

## Capability I: Document permissions

Team capability 9 (team id DCT-009). Requirements `DCREQ032` to `DCREQ035`, `DCREQ114` to `DCREQ116`, `DCREQ125`, `DCREQ191`. Permission meaning and roles are in [governance](../../product/governance.md). Documents names the actions: `ViewPage`, `CreatePage`, `UpdatePage` (all block writes, versions, templates), `ArchivePage` (trash and restore), `DeletePage` (permanent). Roles: Viewer reads, Editor edits and trashes, Manager also deletes and shares.

### UC-DCT-I01 See a page only when allowed

- Capability: I Document permissions
- Actors and permission: any person; `ViewPage` is decided per page by Governance (inherited from Space or workspace, explicit, shared).
- Preconditions: none.
- Input: any read of a page, its blocks, versions, breadcrumb, backlinks, tree, list, search or trash.
- Output: allowed reads return data; every other case returns the identical `404` (missing, other workspace, no access), and lists leave such pages out without counts. Visibility is one input, not the decision (product rules DCT-004, DCT-019).
- Main flow: the pipeline authorizes before the handler; list handlers filter with the visible-page set.
- No-op / rejection / concurrency / retry: a person in another tenant gets `404` and never an existence hint.
- UI states: one "no access" state, empty lists.
- Rules: product doc sections 12, 13, 59, 60; `DCREQ032` to `DCREQ035`; GOV-029; NRX-003, NRX-004.
- Acceptance: Given a page and a member without access, When they request it, Then `404` identical to a random id. Given a user of another account, Then the same.
- Evidence: BE `IRequirePermission` on every Documents request, `PostgresPageAuthorizationFacts`, `IResourceVisibility` · FE no-access state in `DocPageScreen` · Design Final-Docs-2 · Tests `PageViewAccessTests`, `PageSearchFactsAdapterTests` · Real e2e `documents.real.e2e.spec.ts` (guest sees it only once shared)
- State: DONE. Line 1: `DocumentsNonMemberNotFoundTests` (every Documents route as another-account and same-account outsiders, same status and body as a made-up id; 3 of 3, Integration). Line 2: the no-access state is the shared not-found state with a title and a back button (`doc-page-screen-surface.tsx`); component test `doc-page-surfaces.interaction.component.test.tsx` (19 of 19). Line 3: Final-Docs-2 draws no such state; `docs-no-access.mock.e2e.spec.ts` (7 of 7) at 1440, 1024 and 390 px, light and dark, in Vietnamese: fits the viewport, no sideways scroll, axe finds nothing serious or critical; all 6 frames were viewed (6 of 6). Line 4: `documents-permissions.real.e2e.spec.ts` (1 of 1 on the real stack, 2026-11-16): a Guest with no access reads the same 404 as a made-up id (identical body apart from the trace and correlation ids), sees the no-access state with the way back, and reads the page once it is shared.

### UC-DCT-I02 Edit only with edit permission

- Capability: I Document permissions
- Actors and permission: Editor (`UpdatePage`).
- Preconditions: none.
- Input: any block write, version save or restore, template save, move to space.
- Output: refused with `403` for a person who can read the page but not edit it, and `404` for a person who cannot read it; read-only editor for Viewers.
- Main flow: the pipeline authorizes; the client hides write controls from the permission state (UX only).
- No-op / rejection / concurrency / retry: stale gap, checked: rename (`UpdatePageCommand`) already asks `UpdatePage` (lead decision LD6), the Editor right, and so does `MovePage`. `PublishPage` and `SetPageDeadline` still ask for `ManageBoard` but throw before use.
- UI states: read-only, permission denied.
- Rules: product doc section 59; `DCREQ032`, `DCREQ033`, `DCREQ191`.
- Acceptance: Given a Viewer, When they patch a block, Then `404` and no change. Given an Editor who is not a board manager, When they rename the page, Then it succeeds.
- Evidence: BE `UpdatePageCommand`, `CreateBlockCommand` and the other commands (`Action`) · FE permission state in `usePagePermissions` · Design none · Tests `ResourceLevelEnforcementMatrixTests` (every page request against its action; rename: Editor allowed, Viewer forbidden), `ArchivePageCommandHandlerTests`, `BlockEditingHandlerTests` · Real e2e none
- State: DONE (2026-11-16). Built: `EveryPageRequest_IsAllowedExactlyFromTheLevelOfItsAction` (Viewer, Editor, Manager); the page read now carries `canEdit`, the decision a write of the page gets (`PageEditAccess`, `PageEditAccessTests`: allowed, each refusal, trashed page; Application filter `Features.Documents` 173 passed), and the editor takes it instead of the workspace role (`use-doc-page-host.ts`; `page-can-edit.unit.test.ts`). `documents-permissions.real.e2e.spec.ts` (1 of 1 on the real stack, 2026-11-16): a Viewer Guest reads `canEdit` false, sees the read-only note, the editor is not editable, and block create, block edit and rename answer 403 with nothing changed; a plain Member (Editor by default) edits and reads `canEdit` true. Design review: the Final-Docs-2 boards draw no Viewer state, so every frame was reviewed in the mock world as the Viewer (guest) persona, in Vietnamese, at 1440, 1024 and 390 px, light and dark (`frontend/e2e/mock/docs-read-only-review.mock.e2e.spec.ts`, 6 of 6): the note "Bạn chỉ có quyền xem trang này." sits above the page bar inside the viewport, never cut off, no sideways page scroll, text contrast at least 4.5:1, formatting buttons disabled, every textbox read-only. Defect fixed: the editor body carried no `aria-readonly`, so a read-only page was announced as editable; it now does (`use-doc-rich-editor.ts`, `doc-editor.component.test.tsx` "read-only editor (canEdit false)": contenteditable false and aria-readonly true, then editable again when `canEdit` turns true).

### UC-DCT-I03 Share a page with a member

- Capability: I Document permissions
- Actors and permission: Manager of the page.
- Preconditions: the person is a workspace member (outside people are guests, Governance).
- Input: person and level (view, comment, edit, manage as the share dialog offers).
- Output: an explicit permission on `documents.page`; the person can then open the page; revoking removes it.
- Main flow: Share button, add person, choose level. Governance owns the grant and its rules.
- No-op / rejection / concurrency / retry: see [governance.md](governance.md).
- UI states: share dialog states from Final-Share; permission denied for non-Managers.
- Rules: product doc sections 59, 107; `DCREQ115`, `DCREQ116`.
- Acceptance: Given a page and a guest without access, When the owner shares it, Then the guest can open it; before that they get `404`.
- Evidence: BE `POST /api/v1/resources/documents.page/{pageId}/permissions` (Governance) · FE `useSharePage`, `usePagePermissions`, `doc-share-dialog-surface.tsx` · Design Final-Share, Final-M-Share · Tests `design-fidelity-share.mock.e2e.spec.ts` · Real e2e `documents.real.e2e.spec.ts`
- State: DONE — owned and proven by Governance (`POST`/`GET /api/v1/resources/documents.page/{pageId}/permissions`); the dead fallback read of `/pages/{id}/permissions` (no backend route) is deleted from `page-extras.api.ts`, and the mock now serves the real Governance list route (`docs-page-extras.unit.test.ts`, `design-fidelity-share.mock.e2e.spec.ts`, real spec `documents.real.e2e.spec.ts`).

### UC-DCT-I04 Creator becomes Manager

- Capability: I Document permissions
- Actors and permission: the person who creates a page (or a page from a template).
- Preconditions: none.
- Input: create.
- Output: a Manager grant on the page in the same unit of work, so the creator can share and manage it.
- Main flow: automatic.
- No-op / rejection / concurrency / retry: if the grant fails, the page is not created.
- UI states: none.
- Rules: product doc section 59; `DCREQ032`.
- Acceptance: Given a new page, When the creator opens its Share dialog, Then they are Manager.
- Evidence: BE `IResourceCreatorGrant.GrantManager` in `CreatePageCommandHandler`, `CreatePageFromTemplateCommandHandler` · FE none · Design none · Tests `CreatePageTargetPolicyMatrixTests`, `PageCreatorGrantTests`, Integration `GovernanceResourcePermissionFlowTests` (the stored Manager entry) · Real e2e none
- State: DONE. Line 1: the stored Manager entry is asserted by `GovernanceResourcePermissionFlowTests` (CI) and the grant call by `PageCreatorGrantTests`. Lines 2 and 3 do not apply (no UI). Line 4: `documents-permissions.real.e2e.spec.ts` (1 of 1 on the real stack, 2026-11-16): a plain workspace Member creates a page, the stored Manager entry is listed for them, and a person without access cannot share it (404).

### UC-DCT-I05 Embedding a board never shares it

- Capability: I Document permissions
- Actors and permission: system rule.
- Preconditions: a page embeds or references another resource.
- Input: a reader opens the page.
- Output (lead decision LD27): access to the page never grants access to an embedded board, item or page; the embed re-checks the reader's own right on the target at render; Public visibility (if ever enabled) never reaches a private target (product rule DCT-015).
- Main flow: the embed host calls the target's own read as the reader.
- No-op / rejection / concurrency / retry: unauthorized targets show "unavailable".
- UI states: unavailable.
- Rules: product doc sections 40, 41 (product rule DCT-015); `DCREQ125`.
- Acceptance: Given a shared page that embeds a private board, When the guest opens it, Then no board data is sent.
- Evidence: BE none dedicated · FE `doc-embeds` · Design none · Tests `doc-embeds.component.test.tsx` · Real e2e none
- State: DONE — `DocumentsBoardEmbedAppRoleTests` (production host on the application role, real Postgres, 3 passed): a member with Editor on the page but no right on the private board gets the board read refused with the same status as a made-up board id, and the page's block read returns only `properties.boardId` with no board title or content; neither the page share nor the page edit writes a board permission or membership; a Guest with a page Viewer share gets the same; a control test shows the page owner reads the board, so the refusals are real. A guard test of existing behaviour (LD27); the web side re-checks as the reader (`doc-embeds.component.test.tsx`). No e2e under the 2026-11-19 DoD.

### UC-DCT-I06 Read-only and trashed page states

- Capability: I Document permissions
- Actors and permission: Viewer; any person on a trashed page.
- Preconditions: none.
- Input: open a page without edit right, or follow a link to a trashed page.
- Output: Viewers get the editor without write controls and a note "You can read this page"; a trashed page is not readable (`404`); people who may restore it reach it from the trash list.
- Main flow: automatic.
- No-op / rejection / concurrency / retry: right changes while open follow UC-DCT-I07.
- UI states: read-only, no access.
- Rules: product doc section 77.
- Acceptance: Given a Viewer, When the page opens, Then every write control is absent and typing is blocked.
- Evidence: BE `GET /api/v1/pages/{pageId}`, `UpdatePageCommandHandler`, `UpdateBlockCommandHandler`, `RestorePageVersionCommandHandler` · FE read-only note in `DocPageScreen` · Design Final-Docs-2 ("Bạn thấy trang…" note) · Tests `PageTrashedRefusalTests` (rename and block edit of a trashed page refused, rename of a removed page not found), `PageVersionHandlerTests` (restore refused), `PageTests` (rename and move refused when archived), `doc-page-surfaces.interaction.component.test.tsx` (read-only state, `aria-readonly`), `docs-page.mock.e2e.spec.ts` · Real e2e none
- State: DONE — the page read carries `trashedAt` (the trash time, null when active) and `canRestore` (the ArchivePage decision of restore, trashed page only, `IPageEditAccess.CanRestoreAsync`); the doc page shows "This page is in the trash." with the trash time in the `DocAccessNoticeSurface` style, Restore only when `canRestore`, busy and failed states, text only for viewers, the editor read-only; every write stays refused with `Documents_Page_CannotEditArchived`. Tests `PageReadVersionTests.GetPage_OfATrashedPage_CarriesWhenItWasTrashed_AndAnActivePageCarriesNone`, `PageEditAccessTests.CanRestore_IsTheArchivePageDecision_OfTheTrashedPage`, `doc-access-notice-trashed.component.test.tsx` (3), `PageTrashedRefusalTests`, `PageVersionHandlerTests`, `PageTests`. No e2e under the 2026-11-19 DoD.

### UC-DCT-I07 Lose access while the page is open

- Capability: I Document permissions
- Actors and permission: Editor whose right is revoked.
- Preconditions: the page is open.
- Input: the next write or refresh after revocation.
- Output (lead decision LD25): the write is `404`; the editor goes read-only or to the "no access" state, copies unsent text to a "Copy my unsaved text" action first, and stops live updates; a realtime frame or the next read triggers the check.
- Main flow: automatic.
- No-op / rejection / concurrency / retry: none.
- UI states: no access, unsaved text notice.
- Rules: product doc section 76 (permission revocation while connected); `DCREQ035`.
- Acceptance: Given an Editor typing, When access is revoked, Then the next save is refused, the editor locks, and their last text is copyable.
- Evidence: BE authorization pipeline (answers `404`); the gateway revokes the page stream when ViewPage is gone · FE `DocBlockSaver.onAccessLost`, `DocAccessNoticeSurface`; `doc-page-screen.tsx` treats a reread refused with 404 or 403 as lost: with nothing unsent it shows the no-access state instead of the stored copy, and it ends the page's live and presence subscriptions · Design Doc-Page-Var-LostAccess · Tests `doc-block-saver.unit.test.ts`, `doc-page-surfaces.interaction.component.test.tsx`, `doc-page-lost-while-open.component.test.tsx` (revoked stream, reread 404, no-access state, subscriptions stopped; fails without the change) · Real e2e none
- State: DONE — a save refused with 403 or 404 locks the editor and keeps the unsaved text copyable; a page lost while open stops live updates and presence and leaves the screen (LD25, 2026-11-27). Accepted by the lead under the 2026-11-19 DoD (no e2e).

## Capability J: Document events and activity

Team capability 10 (team id DCT-010). Requirements `DCREQ128` to `DCREQ134`, `DCREQ136`, `DCREQ137`. Version history is user-facing document history; it is not the Governance audit trail (product rule DCT-031). A history entry never changes a page or block concurrency version (product rule DCT-016).

### UC-DCT-J01 Announce a saved or created page

- Capability: J Document events and activity
- Actors and permission: system.
- Preconditions: a committed change.
- Input: page create, trash, and every block save that changed something.
- Output: integration events `PageCreated`, `PageArchived`, `PageBlocksSaved` (page, actor, mentions added) through the outbox after commit; consumers: automatic version (J03), mention notification (E08); the created and archived consumers only log. A save that changed nothing announces nothing.
- Main flow: the Domain raises, the outbox publishes, consumers run once per message.
- No-op / rejection / concurrency / retry: duplicates are ignored by consumer identity; events carry facts, not trees (product rule DCT-023).
- UI states: none.
- Rules: product doc sections 72, 73 (product rules DCT-023, DCT-025); `DCREQ137`.
- Acceptance: Given a block edit, When committed, Then one `PageBlocksSaved`; given a no-op edit, Then none.
- Evidence: BE `PageEventMapper`, `PageBlocksSavedIntegrationEvent`, `BlockSaveTracker` · FE none · Design none · Tests `PageBlocksSavedTests`, `PageBlocksSavedConsumersTests`, `PageCreatedOutboxEvidenceTests`, `PageArchivedOutboxEvidenceTests`, `DocumentsCollaborationEventPinningArchitectureTests`, `PageBlocksSavedOutboxIntegrationTests` (real handlers, Postgres page lock and outbox: create, edit and reorder stage one `page.blocks-saved` each; the same text saved again stages none) · Real e2e none
- State: DONE — proven on the real outbox: create, edit and reorder each stage one `page.blocks-saved`; a save that changes nothing stages none. Accepted under the 2026-11-19 DoD.

### UC-DCT-J02 Announce rename, move, restore and delete

- Capability: J Document events and activity
- Actors and permission: system.
- Preconditions: a committed change.
- Input: page rename, move, space change, restore, permanent delete; block create, change, move, delete.
- Output: integration events with stable names and versions for the facts Automation, Analytics and Collaboration activity consume. Page rename, move, space change, restore and permanent delete are mapped to versioned integration events through the outbox (commit 38d08681d).
- Main flow: map each domain event to a versioned integration event with a consumer list.
- No-op / rejection / concurrency / retry: contracts follow the compatibility policy of NRX-007 and NRX-008.
- UI states: none.
- Rules: product doc section 72; `DCREQ137`; team spec section 15.
- Acceptance: Given a rename, When committed, Then `PageRenamed` is published once with old and new title.
- Evidence: BE `PageEventMapper`, the pinned event contracts under `backend/contracts/events`, the Collaboration page-activity consumers · FE none · Design none · Tests `PageTests` (domain events), the Collaboration event pinning architecture test, `PageActivityChainIntegrationTests` (real Postgres outbox: `page.renamed` once with the old and new title, `page.moved`, `page.restored`, `page.deleted` once each) · Real e2e none
- State: DONE — built and proven on the real outbox (`PageActivityChainIntegrationTests`): `page.renamed` once with the old and new title, `page.moved`, `page.restored`, `page.deleted` once each, and `page.space-changed` once when a root page is placed in a seeded Space, with `pageId`, `oldSpaceId`, `newSpaceId`, `accountId`, `workspaceId` and `actorUserId`; a repeat placement in the same Space stages nothing (`MovingARootPageToASeededSpace_StagesOnePageSpaceChangedMessage_WithThePinnedFields`).

### UC-DCT-J03 Capture an automatic version

- Capability: J Document events and activity
- Actors and permission: system, as the editor of the save.
- Preconditions: the page has unsnapshotted edits and either at least 10 minutes passed since the last entry (decision 13) or the page got no block save for 5 minutes (lead decision 2026-11-15).
- Input: a `PageBlocksSaved` message (10-minute rule), and the quiet-version sweep (5-minute rule).
- Output: an Automatic history entry holding the page title and live blocks; no entry when the content equals the newest entry; history is kept in full for now (decision 16). The 5-minute rule is the session-end signal; when Collaboration presence (UC-COL-E03) ships, "last viewer left" may trigger the same capture earlier with no rule change.
- Main flow: the consumer calls `CaptureAutomaticAsync`; `PageQuietVersionSweeper` (a hosted sweep every minute, `Documents:QuietVersionSweep`) names pages whose newest block save is 5 to 35 minutes old and calls `CaptureWhenQuietAsync`, which captures as the editor of that save.
- No-op / rejection / concurrency / retry: duplicate messages create no second entry for the same content.
- UI states: the entry appears in history marked Automatic.
- Rules: product doc sections 46 to 51 (product rules DCT-016, DCT-017); `DCREQ128` to `DCREQ131`; decisions 13, 16, 19.
- Acceptance: Given edits after 10 quiet minutes, When saved, Then one Automatic entry; given identical content, Then none. Given edits and then 5 minutes without a block save, Then one Automatic entry even when the last entry is younger than 10 minutes; a second pass adds none.
- Evidence: BE `PageBlocksSavedConsumers`, `PageVersionRecorder.CaptureAutomaticAsync`, `CaptureWhenQuietAsync`, `PageQuietVersionSweeper` · FE history list shows it · Design none · Tests `PageVersionHandlerTests`, `PageQuietVersionTests` (7: quiet window, newest save keeps a page out, idempotent repeat, ten-minute rule untouched), `PageQuietVersionSweepOptionsTests`, `PageQuietVersionSweepIntegrationTests` (PostgreSQL, worker scope), `PageBlocksSavedConsumersTests`, `DocumentVersionTests`, `PageBlocksSavedOutboxIntegrationTests.ASave_CapturesOneAutomaticEntry_ThenNothingInsideTenMinutes_ThenOneMoreAfter` (real block handlers, `PageBlocksSavedVersionConsumer` and `PageVersionRecorder` on PostgreSQL: one entry, none on a repeat, none inside ten minutes, one more after) · Real e2e none
- Decision (lead, 2026-11-15, owner decisions file §3): Google Docs groups edits into revisions by editing session and time, Figma checkpoints after activity and on close, Notion snapshots periodically while a page is edited; all approximate "session end" without live presence. A page with no block save for 5 minutes after unsnapshotted edits gets an Automatic version, idempotent and skipped when the content equals the newest entry. No delayed-message transport exists (in-memory and RabbitMQ run without a scheduler), so the delay is the hosted sweep, as every other timed rule.
- State: DONE — the 10-minute rule and the five-quiet-minutes capture are built and proven on the real stack through the real consumer; the Automatic marker uses the existing Doc-Ver entry style (no separate artboard required under the 2026-11-19 DoD).

### UC-DCT-J04 Save a named version

- Capability: J Document events and activity
- Actors and permission: Editor (`UpdatePage`).
- Preconditions: the page is active.
- Input: `name` (required, at most the domain limit).
- Output: a Named entry with the next number holding the page as it is now.
- Main flow: File menu, Save version; name it.
- No-op / rejection / concurrency / retry: empty or too long name is `400` (`Documents_Version_NameRequired`, `Documents_Version_NameTooLong`); a trashed page is refused. A retry with the same `Idempotency-Key` returns the same entry and adds none; a new key adds a new entry (built, proven on PostgreSQL).
- UI states: validation error, pending, permission denied.
- Rules: product doc sections 48, 49; `DCREQ129`, `DCREQ130`; decision 13.
- Acceptance: Given a page, When "Before launch" is saved, Then the list shows it newest first.
- Evidence: BE `POST /api/v1/pages/{pageId}/versions` (requires `Idempotency-Key`; `[IdempotencyOperation("documents.versions.create-page-version.v1")]`), `CreatePageVersionCommandHandler` · FE `useCreateVersion`, `DocSaveVersionDialogSurface` in `doc-history-dialogs-surface.tsx`, opened from the panel's "Lưu phiên bản có tên" (the dialog is a bottom sheet at 390 px) · Design Doc-Ver `named` and `namedInvalid`: `design-fidelity-doc-versions.mock.e2e.spec.ts` against Doc-Ver (list, view, empty, error, named, named invalid, restore and restore conflict at 1440, 1024 and 390 px, light and dark, 48 of 48 passed; box tree compared entry by entry with the board render in `e2e/support/artboards/doc-versions.json`, 1 px, type and colours; named differences are in the spec header). The undrawn loading of the list and of a version, and a version that fails to load, are built on the pattern of the drawn states and were opened in contact sheets at 1440, 1024 and 390 px, light and dark: no overflow, clipping or squeezed column · Tests `PageVersionHandlerTests`, `PageVersionRestoreIntegrationTests` (same key twice, one entry; other key, a new one), `page-versions.unit.test.ts` (one `Idempotency-Key` per call), `doc-history-dialogs.interaction.component.test.tsx` · Real e2e `documents-version-history.real.e2e.spec.ts` 1 of 1 passed on the real stack 2026-11-15 (compose project notrelix-fe-real-e2e): save a named version (an empty name refused in the dialog and by the producer with 400), list, view read-only with the saved wording, a stale restore refused with 412 and nothing changed, restore after a confirm (the blocks equal what was saved), history shows the "Before restoring" and "Restored from" entries, an unknown entry and an outsider get 404
- State: DONE — Lines 1 to 4 hold: a retried save with the same key returns the same entry, and the client sends one key per save.

### UC-DCT-J05 Browse the version history

- Capability: J Document events and activity
- Actors and permission: Viewer.
- Preconditions: none.
- Input: page id.
- Output: entries newest first with number, kind (Automatic, Named, Restore), name, author and time.
- Main flow: File menu or More, Version history.
- No-op / rejection / concurrency / retry: built: a cursor page, newest first, default 50, at most 200 (`cursor` is the number of the last entry it returned; a bad cursor or limit is `400`). The client reads to the end.
- UI states: loading, empty, error.
- Rules: product doc section 48; `DCREQ132`.
- Acceptance: Given three saves, When opened, Then three entries newest first.
- Evidence: BE `GET /api/v1/pages/{pageId}/versions`, `ListPageVersionsQueryHandler`, `ListPageVersionsQueryValidator` · FE `usePageVersions`, `version.api.ts` `list`, `DocVersionPanelSurface` in `doc-versions-surface.tsx` (a column at 1440 px, a sheet over the page at 1024 and 390 px; "Chỉ bản đã đặt tên" filters the list; the newest entry is tagged "Hiện tại") · Design Doc-Ver `list`, `empty` and `error`: `design-fidelity-doc-versions.mock.e2e.spec.ts` against Doc-Ver (list, view, empty, error, named, named invalid, restore and restore conflict at 1440, 1024 and 390 px, light and dark, 48 of 48 passed; box tree compared entry by entry with the board render in `e2e/support/artboards/doc-versions.json`, 1 px, type and colours; named differences are in the spec header). The undrawn loading of the list and of a version, and a version that fails to load, are built on the pattern of the drawn states and were opened in contact sheets at 1440, 1024 and 390 px, light and dark: no overflow, clipping or squeezed column · Tests `PageListPagingTests`, `PageVersionHandlerTests`, `ResourceLevelEnforcementMatrixTests`, `page-versions.unit.test.ts`, `page-list-paging.unit.test.ts`, `PageHistoryAndTemplatesContractOpenApiTests`, `doc-versions-panel.interaction.component.test.tsx`; mock spec `docs-page.mock.e2e.spec.ts` (versions) · Real e2e `documents-version-history.real.e2e.spec.ts` 1 of 1 passed on the real stack 2026-11-15 (compose project notrelix-fe-real-e2e): save a named version (an empty name refused in the dialog and by the producer with 400), list, view read-only with the saved wording, a stale restore refused with 412 and nothing changed, restore after a confirm (the blocks equal what was saved), history shows the "Before restoring" and "Restored from" entries, an unknown entry and an outsider get 404
- State: DONE. Set by the version history pull request. The list of two or more entries, the filter, and the loading, empty and error states run on the mock backend and the real stack; the comparison of two versions (UC-DCT-J07) is not built, so the board's "So sánh" button is not drawn.

### UC-DCT-J06 View a version

- Capability: J Document events and activity
- Actors and permission: Viewer.
- Preconditions: the entry exists on this page.
- Input: version id.
- Output: the captured title and blocks, read-only; a snapshot is immutable and not a second live document (product rule DCT-017).
- Main flow: choose an entry; the read-only view opens; Restore is offered to Editors (UC-DCT-L01).
- No-op / rejection / concurrency / retry: an entry of another page is `404`.
- UI states: loading, error, read-only.
- Rules: product doc sections 49, 50; `DCREQ130`, `DCREQ131`.
- Acceptance: Given a version, When viewed, Then no control edits it.
- Evidence: BE `GET /api/v1/pages/{pageId}/versions/{versionId}`, `GetPageVersionQueryHandler` · FE `useVersionSnapshot`, `DocVersionBarSurface` ("Đang xem phiên bản N · … Trang này chỉ để xem." with "Quay lại bản hiện tại" and "Khôi phục bản này"), the page shown from the captured title and blocks with no editor · Design Doc-Ver `view`: `design-fidelity-doc-versions.mock.e2e.spec.ts` against Doc-Ver (list, view, empty, error, named, named invalid, restore and restore conflict at 1440, 1024 and 390 px, light and dark, 48 of 48 passed; box tree compared entry by entry with the board render in `e2e/support/artboards/doc-versions.json`, 1 px, type and colours; named differences are in the spec header). The undrawn loading of the list and of a version, and a version that fails to load, are built on the pattern of the drawn states and were opened in contact sheets at 1440, 1024 and 390 px, light and dark: no overflow, clipping or squeezed column · Tests `PageVersionHandlerTests` (an entry of another page is not found), `DocumentSnapshotTests`, `DocumentVersionImmutabilityTests`, `doc-page-surfaces.interaction.component.test.tsx` (versions) · Real e2e `documents-version-history.real.e2e.spec.ts` 1 of 1 passed on the real stack 2026-11-15 (compose project notrelix-fe-real-e2e): save a named version (an empty name refused in the dialog and by the producer with 400), list, view read-only with the saved wording, a stale restore refused with 412 and nothing changed, restore after a confirm (the blocks equal what was saved), history shows the "Before restoring" and "Restored from" entries, an unknown entry and an outsider get 404
- State: DONE. Set by the version history pull request. At 1024 and 390 px the bar is compared for type and colour only: the shipped main area is narrower than the board's (the rail and sidebar stay), so the bar wraps.

### UC-DCT-J07 Compare two versions (enterprise baseline)

- Capability: J Document events and activity
- Actors and permission: Viewer.
- Preconditions: two entries.
- Input: two version ids, or one against the current page.
- Output (lead decision LD21): a read-only side-by-side text comparison with added, removed and changed blocks marked; Restore stays a separate Editor action.
- Main flow: History, select two, Compare.
- No-op / rejection / concurrency / retry: identical entries show "No differences".
- UI states: loading, no differences, error.
- Rules: product doc section 48; Confluence compares any two versions and Google Docs shows named versions.
- Acceptance: Given two versions that differ in one paragraph, When compared, Then that paragraph is marked.
- Evidence: BE none (reads two entries through `Documents.Versions.GetPageVersion`) · FE docs-core `types/version-compare.ts` (`compareVersions`: blocks paired by id, kept in order by a longest increasing run so a 5 000-block page compares in about 20 ms; `diffWords` per changed block), docs-web `doc-version-compare-surface.tsx`, `doc-version-compare-state.ts`, Compare mode in `doc-versions-surface.tsx`, wired in `doc-page-screen.tsx` · Design Doc-Version-Compare, Doc-Version-Compare-Changes, Doc-Version-Compare-Pick, Doc-Version-Compare-Same, Doc-Version-Compare-Error, Doc-Version-Compare-M · Tests docs-core `version-compare.unit.test.ts` (7), docs-web `doc-version-compare.interaction.component.test.tsx` (10) · Real e2e none
- State: DONE — built 2026-11-30 to LD21: the history panel's So sánh picks two entries (the first opens read-only) and shows the older left and the newer right, each changed block marked added, removed or changed with the changed words marked; Chỉ hiện chỗ thay đổi folds unchanged runs; equal entries say so; a failed read names the entry with Thử lại; a phone shows one list. Accepted by the lead under the 2026-11-19 DoD (no owner check, no e2e).

### UC-DCT-J08 Read page activity

- Capability: J Document events and activity
- Actors and permission: Viewer.
- Preconditions: none.
- Input: page id.
- Output (lead decision LD20): a short feed of who renamed, moved, trashed or restored the page, owned by Collaboration activity like the item history, built from the facts of UC-DCT-J02. The shipped `GET /pages/{pageId}/history` always returns an empty list and is retired; content history is the version list (J05).
- Main flow: the Collaboration activity consumer records the J02 facts; `GET /pages/{pageId}/activity` serves them with page view access (commits 239c321ba, 6a6ff2864); the frontend reads them with `usePageActivity`. The feed UI is not built.
- No-op / rejection / concurrency / retry: unreadable pages give `404`.
- UI states: loading, empty, error.
- Rules: product doc sections 97, 98 (product rule DCT-031: history is not audit); `DCREQ132`, `DCREQ134`.
- Acceptance: Given a rename, When the feed loads, Then a line "X renamed the page".
- Evidence: BE `GET /api/v1/pages/{pageId}/activity` (`GetPageActivityEndpoint`), the Collaboration page-activity consumer; the empty `GET /api/v1/pages/{pageId}/history` still exists · FE `usePageActivity` (`use-page-activity.ts`), the Activity tab `doc-activity-panel-surface.tsx` wired in `doc-page-screen.tsx` (read only while the tab is open), `doc-activity-mapping.ts` (each fact worded in vi and en, an unknown type keeps the server phrase); mock `page-activity.handlers.ts` · Design none (follows the panel tabs of Final-Docs) · Tests `PageHistoryAndTemplatesContractOpenApiTests`, `page-activity.unit.test.ts`, `doc-activity-panel.component.test.tsx`, `doc-activity-mapping.unit.test.ts` · Real e2e none
- State: DONE — the side panel Activity tab lists who renamed, moved, trashed or restored the page, newest first, with loading, empty and error states, proven by the Collaboration activity work (`ResourceActivityReadIntegrationTests`, `doc-activity-states.mock.e2e.spec.ts`, #879). The empty `GET /pages/{pageId}/history` route is retired (LD20) with its client; the page header's edited by and edited at now read the newest activity entry (`usePageActivity`, `editedLineOf`), falling back to the page's `updatedAt` (`doc-activity-mapping.unit.test.ts`).

## Capability K: Document realtime

Team capability 11 (team id DCT-011). Requirements `DCREQ030`, `DCREQ031`. Realtime transport belongs to Platform. Frames carry no payload: the client rereads what changed from Documents (product rules DCT-012, DCT-024). Presence and cursors are Collaboration: see [collaboration.md](collaboration.md).

### UC-DCT-K01 See other people's changes on an open page

- Capability: K Document realtime
- Actors and permission: Viewer or Editor with the page open.
- Preconditions: a realtime session; the page's own stream `page:<id>`, granted only with ViewPage on that page.
- Input: a frame about this page's id.
- Output: the client refetches the blocks (and tree on structure change); the editor shows the stored result and never patches from the frame.
- Main flow: a save that writes the page row, one of its blocks or a comment on it enrolls one `page.changed` fact per page (`PageRealtimeInterceptor`) in the outbox of the same transaction; the gateway delivers it notify-only on `page:<id>`; `watchDocumentChanges` subscribes `{ workspaceId, pageId }` and calls refresh, which refetches the blocks, the page and its comments.
- No-op / rejection / concurrency / retry: duplicate and out-of-order frames only cause an extra reread; the person's unsent typing in a block is kept while that block is open.
- UI states: "Updated by X" notice, loading refresh.
- Rules: product doc sections 74, 75 (product rules DCT-012, DCT-024); `DCREQ030`.
- Acceptance: Given two clients on a page, When A saves a block, Then B shows A's text without reload.
- Evidence: BE `PageRealtimeInterceptor`, `PageRealtime`, `AuthorizePageRealtimeSubscriptionQuery`, `RealtimeScopeKind.Page` · FE `useDocLive`, `watchDocumentChanges` in `docs-collaboration`, `pageId` filter in `@notrelix/realtime` · Design none · Tests `PageRealtimeInterceptorTests`, `MediatorRealtimeSubscriptionAuthorizerTests` (page granted and denied), `ChatRealtimeTransportTests` (page frame mapping), `realtime-gateway.unit.test.ts` (page wire stream), `docs-collaboration.unit.test.ts` · Real e2e none
- State: DONE — the page stream `page:<id>` is authorized by ViewPage: `RealtimeSubscriptionAuthorizationTests` (ViewPage contract, viewer granted with the tenant binding resolved from the page, member with a deny rule refused, another account's page and a non-member hidden as not found; 17 of 17 passed), `MediatorRealtimeSubscriptionAuthorizerTests`; a block save announces the page once on its own stream (`PageRealtimeInterceptorTests.A_block_saved_on_a_page_announces_the_page_on_its_own_stream`, also many blocks and a rename once, two pages each); the open page refetches on a frame (`use-doc-live.ts`). Writes made with ExecuteUpdate or ExecuteDelete send no frame. Accepted under the 2026-11-19 DoD (no two-browser e2e).

### UC-DCT-K02 Recover after a dropped connection

- Capability: K Document realtime
- Actors and permission: Viewer or Editor.
- Preconditions: the connection dropped and returned, or frames were missed.
- Input: reconnect.
- Output: on reconnect the client refetches the page's blocks and tree and converges to the stored state; missed frames never corrupt state.
- Main flow: reconnect triggers `refresh` (UC-DCT-K01).
- No-op / rejection / concurrency / retry: unsent edits follow UC-DCT-H04.
- UI states: reconnecting, refreshed.
- Rules: product doc sections 75, 76 (product rule DCT-024).
- Acceptance: Given B offline while A saves three times, When B reconnects, Then B shows A's final state.
- Evidence: BE reads · FE `useDocLive` · Design none · Tests `docs-collaboration.unit.test.ts` · Real e2e none · Verified by reading code 2026-11-09 (not run): GetPageBlocks.cs, use-doc-live.ts, docs-collaboration.ts, docs-collaboration.unit.test.ts
- State: DONE — when the connection comes back the page refetches its stored blocks (`docs-collaboration.ts`, `use-doc-live.ts`, `GetPageBlocks.cs`), proven by `docs-collaboration.unit.test.ts`. Accepted under the 2026-11-19 DoD (no owner hand test).

### UC-DCT-K03 Edit together with live cursors

- Capability: K Document realtime
- Actors and permission: Editors of one page.
- Preconditions: none.
- Input: simultaneous typing in the same block.
- Output: one shared document per page; every editor sees the others' words and named cursors; the block rows follow the document.
- Main flow: an editor who opens a page hands it to live editing (`collab/enable`), takes a single-use ticket and joins the collab server; the editor binds to the Yjs document; rows are projected from it (SYS-ADR-003).
- No-op / rejection / concurrency / retry: offline typing merges on reconnect; a viewer reads and cannot write; losing the right ends the session; a classic save on a live page is refused and the unsent text is handed back; with live editing off or unreachable the page is classic, or read only when it is already live, and says so.
- UI states: connecting, live, offline, read only with the reason, named cursors, typing line.
- Rules: product doc sections 33, 34 (product rule DCT-012); `DCREQ031`.
- Acceptance: Given two editors on one page, when both type at once or one is away for a while, then both keep every word and see the other's named cursor, and the stored page shows the same words.
- Evidence: BE collab tickets and contract, `ProjectCollabDocument`, `LivePageRows` · FE `useCollabSession`, `liveExtensions`, collab-server · Design none · Tests `PageCollabAppRoleTests`, `projection.integration.test.ts`, `live-editing.component.test.tsx` · Real e2e `live-editing.real.e2e.spec.ts` (REAL_E2E_COLLAB=1)
- State: DONE — two people write one page at once with named cursors and the stored page follows (`live-editing.real.e2e.spec.ts`); offline merge, restart and two instances are proven against a stub API (`projection.integration.test.ts`). Not built: a copy on disk for typing done offline and then reloaded, contributors on versions, staging and production wiring of the collab server.

## Capability L: Recovery and conflict hardening

Team capability 12 (team id DCT-012). Requirements `DCREQ133`, `DCREQ136`, `DCREQ137`, `DCREQ030`.

### UC-DCT-L01 Restore a version with the guard

- Capability: L Recovery and conflict hardening
- Actors and permission: Editor (`UpdatePage`).
- Preconditions: the page is active; the entry belongs to this page.
- Input: `currentBlocks`: `[{blockId, version}]` for every live block the editor saw (decision 16).
- Output: the page's blocks are put back to the entry; a "Before restoring version N" Automatic entry is recorded first unless the newest entry already holds the current content; a Restore entry is added; history is never rewritten; the page announces a save.
- Main flow: 1. History, choose an entry, Restore. 2. Confirm. 3. The client sends the seen blocks. 4. The editor shows the restored page.
- No-op / rejection / concurrency / retry: any live block that changed, appeared or vanished since is `412` carrying the current blocks, and nothing is restored; the client rereads and asks again. A trashed page is refused. A retry with the same `Idempotency-Key` returns the first answer and restores nothing again; a new key restores again. Rule DCT-030: a captured block whose type, content or properties are no longer valid under today's schema refuses the whole restore (`Documents_Version_BlockTypeInvalid`, `Documents_Block_ContentInvalid` or `Documents_Block_PropertiesInvalid`), checked before anything is written, so the page and history stay as they were. Product decision: the primary button of the restore-conflict dialog stays enabled (the board draws it disabled; a dead primary with no way out is worse), so this is not a gap.
- UI states: confirmation, pending, conflict, permission denied, error.
- Rules: product doc sections 52, 95 (product rules DCT-016, DCT-030); `DCREQ133`; decisions 13, 16.
- Acceptance: Given a block edited after the client's read, When restore is sent, Then `412` and no block changed. Given a matching set, Then the blocks equal the entry and two entries are added.
- Evidence: BE `POST /api/v1/pages/{pageId}/versions/{versionId}/restore` (requires `Idempotency-Key`; `[IdempotencyOperation("documents.versions.restore-page-version.v1")]`), `RestorePageVersionCommandHandler` · FE `useRestoreVersion`, `DocRestoreVersionDialogSurface` (confirm; a conflict names how many blocks changed and offers "Xem lại bản mới nhất"; a viewer's dialog says who can restore) · Design Doc-Ver `restore` and `restoreConflict`: `design-fidelity-doc-versions.mock.e2e.spec.ts` against Doc-Ver (list, view, empty, error, named, named invalid, restore and restore conflict at 1440, 1024 and 390 px, light and dark, 48 of 48 passed; box tree compared entry by entry with the board render in `e2e/support/artboards/doc-versions.json`, 1 px, type and colours; named differences are in the spec header). The undrawn loading of the list and of a version, and a version that fails to load, are built on the pattern of the drawn states and were opened in contact sheets at 1440, 1024 and 390 px, light and dark: no overflow, clipping or squeezed column (the conflict's primary button is enabled here, the board draws it disabled, because it is the way out) · Tests `PageVersionHandlerTests` (DCT-030: an unknown type, invalid content or invalid properties refused before any write, nothing changed), `PageVersionRestoreIntegrationTests` (one restore and one "Before restoring" entry per key), `page-versions.unit.test.ts` (one `Idempotency-Key` per call), `doc-history-dialogs.interaction.component.test.tsx` · Real e2e `documents-version-history.real.e2e.spec.ts` 1 of 1 passed on the real stack 2026-11-15 (compose project notrelix-fe-real-e2e): save a named version (an empty name refused in the dialog and by the producer with 400), list, view read-only with the saved wording, a stale restore refused with 412 and nothing changed, restore after a confirm (the blocks equal what was saved), history shows the "Before restoring" and "Restored from" entries, an unknown entry and an outsider get 404
- State: DONE — Lines 1 to 4 hold: restore checks every captured block against today's schema before writing (DCT-030), and a retry with the same key restores once. The conflict dialog's primary button is enabled although the board draws it disabled: a product decision, since it is the only way out. The viewer dialog (`restoreDenied`) is component-tested only.

### UC-DCT-L02 Refuse a stale block write

- Capability: L Recovery and conflict hardening
- Actors and permission: Editor.
- Preconditions: the block changed since the editor read it.
- Input: a write with an old `expectedVersion`.
- Output: `412` with the current block; nothing changes; the editor rebases (UC-DCT-H02). The same holds for rename and move to space (page version).
- Main flow: the server compares the version before applying.
- No-op / rejection / concurrency / retry: a missing version is `400`. Block reorder, single delete and page rename have no version today (Part 1).
- UI states: conflict.
- Rules: product doc sections 31, 32 (product rule DCT-011); `DCREQ030`, `DCREQ136`.
- Acceptance: Given two writes with version 5, Then the first wins and the second is `412`.
- Evidence: BE `PageBlockSet.EnsureVersion`, `IExpectedVersionRequest` on `MovePageToSpaceCommand` · FE `BlockVersionConflict` · Design none · Tests `BlockEditingHandlerTests`, `BlockStaleWriteTests`, `ReorderBlocksHandlerTests`, `BatchUpdateBlocksHandlerTests`, `PageVersionHandlerTests`, `ExpectedVersionArchitectureTests`, `ExpectedVersionConcurrencyIntegrationTests`, `EfRequestDataSessionExpectedVersionTests` · Real e2e none
- State: DONE — a stale write is refused with `412` and changes nothing for update, single delete, reorder, batch and version restore (`BlockStaleWriteTests` and the handler tests). Accepted under the 2026-11-19 DoD (no owner hand test).

### UC-DCT-L03 Apply a batch completely or not at all

- Capability: L Recovery and conflict hardening
- Actors and permission: Editor.
- Preconditions: a batch of operations.
- Input: see UC-DCT-D03.
- Output: no partial write: a failing operation throws before the unit of work commits.
- Main flow: the data session owns the transaction.
- No-op / rejection / concurrency / retry: concurrent batches on one block: the second gets `412`.
- UI states: conflict, error.
- Rules: product doc section 21A; `DCREQ028`.
- Acceptance: Given a batch with one invalid block, Then none of the blocks is stored.
- Evidence: BE `BatchUpdateBlocksCommandHandler` · FE `batch-block-writer.ts` · Design none · Tests `BatchUpdateBlocksHandlerTests`, `BlockMoveFailureAtomicityTests`, `BatchRollbackIntegrationTests` (PostgreSQL) · Real e2e none
- State: DONE — a failing later operation throws with no partial answer (unit), and `BatchRollbackIntegrationTests` proves the rollback on PostgreSQL. Accepted under the 2026-11-19 DoD (no owner hand test).

### UC-DCT-L04 Retry a create without a second effect

- Capability: L Recovery and conflict hardening
- Actors and permission: Editor, workspace member.
- Preconditions: a create request was sent and the answer was lost.
- Input: the same request again.
- Output (lead decision LD26): create page accepts an `Idempotency-Key` header and returns the same page id for the same key and body for 24 hours; a block create or batch upsert that repeats an id with the same content returns the stored block instead of `409`; the same id with different content is `409`.
- Main flow: the client sends one key per user action.
- No-op / rejection / concurrency / retry: today a page create makes a second page, and a repeated block id is `409`.
- UI states: pending, retry.
- Rules: product doc section 101; NRX-010; `DCREQ029`.
- Acceptance: Given two identical page creates with one key, Then one page.
- Evidence: BE `CreatePageEndpoint` is `.WithIdempotencyKey()` and `CreatePageCommand` is `IIdempotentRequest` (`documents.pages.create-page.v1`); `CreateBlockCommandHandler` and `BatchUpdateBlocksCommandHandler` answer the stored block when a repeated id matches by type, content and properties (`IsRetryOfCreate`), `409` otherwise · FE `use-add-child-page.ts` and the doc header's new subpage send one key per click, which the api-client keeps across its retries · Design none · Tests `CreatePageIdempotencyIntegrationTests` (PostgreSQL: same key one page, another key another page), `BlockEditingHandlerTests` (replay with the same body, conflict with another) · Real e2e none
- State: DONE — built and proven on PostgreSQL (2026-11-28): `CreatePageIdempotencyIntegrationTests` (same key one page, another key another page), `BlockEditingHandlerTests` (replay with the same body, `409` with another). Accepted under the 2026-11-19 DoD (no e2e).

### UC-DCT-L05 Retain and delete the dependents of a page

- Capability: L Recovery and conflict hardening
- Actors and permission: system.
- Preconditions: a page is deleted or its workspace is closed.
- Input: retention policy.
- Output: blocks, versions, snapshots, template snapshots, search projections, exports, attachments, comments and backups follow a defined retain, tombstone, hide or purge rule (product rule DCT-028).
- Main flow: not defined.
- No-op / rejection / concurrency / retry: not defined.
- UI states: not applicable.
- Rules: product doc sections 89, 90, 96; `DCREQ004`, `DCREQ134`.
- Acceptance: not writable until the retention windows are decided.
- Evidence: BE `backend/src/Notrelix.Infrastructure/BackgroundJobs/DeletedPagePurge.cs`, `DeletedWorkspacePurge.cs`, `CrossContext/Collaboration/Purge/PostgresCollaborationTargetPurge.cs` · FE none · Design none · Tests `DeletedPagePurgeIntegrationTests`, `DeletedWorkspaceIntegrationTests` · Real e2e none
- State: DONE — owner decision 3 (trash 30 days, then purge) is built: `DeletedPagePurger` removes a page's blocks, versions and snapshots (every `docs` row naming it, leaves first) and, through `PostgresCollaborationTargetPurge`, its comments, reactions, mentions, watchers, read states and pending uploads, marking its attachments deleted for the attachment sweep; `DeletedWorkspacePurger` deletes every table holding the workspace's `workspace_id`, read from the database catalog. Lead decisions (2026-12-06): a template is its own snapshot (DCT-018) and outlives the source page until the template or the workspace is deleted; there is no search projection (LD13) and no server-side export copy; backups are not rewritten, purged rows leave them when backup retention expires. Tests `DeletedPagePurgeIntegrationTests`, `DeletedWorkspaceIntegrationTests`, `RawSqlArchitectureTests`.

# 4. Product decisions applied

Owner decisions come from the lead's decision record of 2026-10-26 (item 75 dated 2026-10-29). The numbers below are that record's item numbers.

## 4.1 Owner decisions

- Product decision (owner, 2026-10-26): item 1, the editor engine is TipTap 3, product-local in `docs-web`; it moves to the shared UI package only when a second consumer appears (UC-DCT-H01).
- Product decision (owner, 2026-10-26): item 2, content stays Page plus typed Block rows; block content is rich-text v1 validated per block type by the server; legacy flat flags were upgraded by mapper and data migration (UC-DCT-E01).
- Product decision (owner, 2026-10-26): item 3, concurrency is an expected version per block (`412` plus the current block); no CRDT or OT now; live co-editing needs a later ADR (UC-DCT-D02, K03, L02).
- Product decision (owner, 2026-10-26): item 4, images and files go through Collaboration attachments; never base64 in content (UC-DCT-E05).
- Product decision (owner, 2026-10-26): item 5, the docs right panel is closable and its state is remembered per viewer (UC-DCT-H07).
- Product decision (owner, 2026-10-26): item 10, attachments have a second target kind `documents.page`; upload and delete need edit, list and read need view; 100 MB, blocked extensions; deleting a block does not hard-delete the object; no public URLs (UC-DCT-E05).
- Product decision (owner, 2026-10-26): item 11, a page reference has one generic "unavailable" fallback so existence is not leaked (UC-DCT-E07, E06).
- Product decision (owner, 2026-10-26): item 12, a mention in a block notifies the person once, when newly added in a saved edit, only if they can view the page, never for self-mentions, no retraction (UC-DCT-E08).
- Product decision (owner, 2026-10-26): item 13, an automatic snapshot is taken when a page has unsnapshotted edits and either 10 minutes passed or the last editor leaves; a manual named version; restore creates a new version and needs edit (UC-DCT-J03, J04, L01).
- Product decision (owner, 2026-10-26): item 14, workspace templates are made from a page by editors; a page from a template copies blocks (UC-DCT-A10, A11).
- Product decision (owner, 2026-10-26): item 15, export is Markdown and sanitised HTML, PDF through the print stylesheet; import is Markdown and `.docx` into a new page through rich-text v1 validation (UC-DCT-A13, A14).
- Product decision (owner, 2026-10-26): item 16, the restore request carries `currentBlocks [{blockId, version}]` for every live block; any mismatch is `412` and nothing is restored; a "before restoring" entry is recorded first; all versions are kept for now (UC-DCT-L01, J03).
- Product decision (owner, 2026-10-26): item 17, templates copy text, table and embed blocks only; image, file and video blocks are not copied and `droppedBlockCount` is returned; this supersedes the re-link part of item 14 (UC-DCT-A09, A11).
- Product decision (owner, 2026-10-26): item 18, Word import drops images with a notice; nested Markdown lists flatten; `.txt` imports as Markdown; a leading `# heading` becomes the page title (UC-DCT-A13).
- Product decision (owner, 2026-10-26): item 19, the "last editor leaves" snapshot waits for a presence signal; the 10-minute rule on the next save covers it until then (UC-DCT-J03). Superseded 2026-11-15 by lead decision: the snapshot is taken when no block save arrives for 5 minutes after unsnapshotted edits (UC-DCT-J03).
- Product decision (owner, 2026-10-26): item 20, comment delete is offered only to the author in the docs panel; resolved threads hide behind "Show resolved"; reopen mirrors resolve (Collaboration use cases; see [collaboration.md](collaboration.md)).
- Product decision (owner, 2026-10-26): item 21, page reference chips: plain click navigates in read-only mode; while editing Cmd or Ctrl+click navigates; Alt+Enter opens the chip under the caret (UC-DCT-E07, H08).
- Product decision (owner, 2026-10-26): item 22, block reorder uses a hover grip outside the tab order and Alt+Shift+Arrow Up or Down; moves are announced in a live region; touch drag later (UC-DCT-F02, H08).
- Product decision (owner, 2026-10-26): item 23, the template icon is carried to the page created from it (UC-DCT-A11).
- Product decision (owner, 2026-10-26): item 24, comment reopen mirrors resolve exactly (Collaboration).
- Product decision (owner, 2026-10-26): item 25, mobile Docs is read-only for now: toggles always expanded, images and files through a host `renderAttachment`; the Expo route fetches blocks in the host (UC-DCT-H06).
- Product decision (owner, 2026-10-26): item 26, block wire decoding is owned by docs-core and shared by web and mobile; missing, forbidden and other-workspace pages show one identical "no access" state on mobile (UC-DCT-H06, E09).
- Product decision (owner, 2026-10-26): item 33, command search items, docs and boards the caller may open, caps 6, 5 and 5; docs by title only for now (UC-DCT-G03).
- Product decision (owner, 2026-10-26): item 42, mentions list only people who can view the resource; a mention of someone who cannot view it is kept as text and sends nothing (UC-DCT-E08).
- Product decision (owner, 2026-10-29): item 75, the shipped Docs code is the product of record and Final-Docs is superseded by Final-Docs-2 (removed from the canvas on 2026-11-03); mobile Docs at 320 follows Final-M-Docs (Back button, overflow menu, bottom sheet for Links, Contents, Comments; no extra tab bar; the global bottom bar hidden); control borders keep the system `--line2` token; the approved canvas v98 has Final-Docs-2, -Dem, -320, -320-Sheet, -Notes; at 320 Share, Approve, Contents and History live in the More sheet and the side sheet is at most 85 percent of the viewport height (UC-DCT-H07).

## 4.2 Lead decisions

- Lead decision (2026-10-30): LD1, trashing a page trashes its whole subtree as one unit; restoring the parent restores the subtree; permanent delete removes the subtree; a child is restored alone only when its parent is active, and a page whose parent is gone is restored at the root of its Space (UC-DCT-A04, A05, A08).
- Lead decision (2026-10-30): LD2, pages nest at most 10 levels; a create or move beyond it is refused (UC-DCT-B05).
- Lead decision (2026-10-30): LD3, sibling pages sort by title (case and mark insensitive); manual page ordering is not offered until the owner asks for it (UC-DCT-B01).
- Lead decision (2026-10-30): LD4, moving a page under another parent needs `UpdatePage` on the page and `CreatePage` on the new parent, the same workspace, the page's expected version and a cycle check from supplied ancestry; the subtree follows the new root's Space (UC-DCT-C02).
- Lead decision (2026-10-30): LD5, a page is never moved to another workspace; people export and import or duplicate instead (UC-DCT-C03).
- Lead decision (2026-10-30): LD6, rename is authorized with `UpdatePage` and carries the page `expectedVersion`; a stale version is `412` with the current page (UC-DCT-A02, I02).
- Lead decision (2026-10-30): LD7, a duplicate is titled "Copy of <title>", copies text, table and embed blocks, copies no image, file, video, comment, version, attachment or permission, keeps page references and board embeds pointing at the original targets, and makes the caller Manager (UC-DCT-A09).
- Lead decision (2026-10-30): LD8, a page has an icon (one emoji or icon token, at most 32 characters) that Editors can set; cover images are deferred (UC-DCT-A03).
- Lead decision (2026-10-30): LD9, a template is managed (rename, archive, delete) by its creator or a Workspace Admin; archiving never changes pages already made from it (UC-DCT-A12).
- Lead decision (2026-10-30): LD10, deleting a block deletes the blocks under it in every route; the single and batch routes behave the same (UC-DCT-D04).
- Lead decision (2026-10-30): LD11, reorder keeps the client's sort key only when it lies between the siblings the request names, carries the block expected version, is a no-op when the place is unchanged, and announces one page save (UC-DCT-F02).
- Lead decision (2026-10-30): LD12, every block write on a trashed page is refused by the handler with `Documents_Page_CannotEditArchived` (UC-DCT-D05).
- Lead decision (2026-10-30): LD13, search stays title-only with at least 2 characters and 25 results until a derived index exists; body search then returns snippets filtered by `ViewPage` (UC-DCT-G03, G07).
- Lead decision (2026-10-30): LD14, a page holds at most 5 000 live blocks; imports are at most 10 MB; the block read pages by cursor of 1 000 above that size (UC-DCT-G06, A13).
- Lead decision (2026-10-30): LD15, the page list is paged by cursor with 200 per page; the tree stays whole until a workspace has more than 2 000 pages, then loads children by parent (UC-DCT-G02, B01).
- Lead decision (2026-10-30): LD16, offline editing is not supported: the editor shows an offline banner, keeps unsent edits in the tab, warns on close, and sends on reconnect with expected versions; structural actions are disabled offline (UC-DCT-H04).
- Lead decision (2026-10-30): LD17, Private and Workspace visibility are expressed through Governance sharing; Public stays undecided and the `PublishPage` stub is retired (UC-DCT-A15).
- Lead decision (2026-10-30): LD20, the empty `GET /pages/{pageId}/history` route is retired; content history is the version list; the page activity feed (rename, move, trash, restore) is a Collaboration activity built from Documents facts (UC-DCT-J08, J02).
- Lead decision (2026-10-30): LD21, version compare is a read-only side-by-side comparison of two entries, or one against the current page (UC-DCT-J07).
- Lead decision (2026-10-30): LD22, workspace export is a background job for Workspace Admins that produces a ZIP of Markdown and files and sends a download link; only pages the Admin can read are included (UC-DCT-A14).
- Lead decision (2026-10-30): LD24, a client that does not know a block type shows a read-only placeholder and never rewrites or coerces that block; the server refuses a write of an unknown type (UC-DCT-E09).
- Lead decision (2026-10-30): LD25, when access is revoked while a page is open the next write or read is `404`, the editor locks, and the person can copy their unsaved text (UC-DCT-I07).
- Lead decision (2026-10-30): LD26, create page accepts an `Idempotency-Key` header and returns the same page for 24 hours; a block create that repeats an id with the same content returns the stored block, and with different content is `409` (UC-DCT-L04).
- Lead decision (2026-10-30): LD27, access to a page never grants access to an embedded or referenced resource; embeds re-check the reader's own right (UC-DCT-I05, E06).
- Lead decision (2026-10-30): LD28, a page reference to a trashed, deleted or unreadable page shows "page unavailable" and nothing else (UC-DCT-E07).
- Lead decision (2026-11-29): LD29 (closes the UC-DCT-G05 question), the Documents `ResourceLink` aggregate and its table are removed; item-to-page links stay owned by Work Management and the page reads them through Work Management (DCT-020).
- Lead decision (2026-11-29): LD30 (closes the UC-DCT-B01 question), the sidebar tree loads children by parent on expand once the workspace passes 2 000 visible pages, as LD15 already says for the endpoint; below that it keeps reading the whole tree in one request.
- Lead decision (2026-11-30): LD30 revised. The page list the sidebar builds from is already complete in the client at any size (read to the end, and held by the shell for other views), so lazy children would read nothing new and add a second cache to keep fresh. The sidebar keeps the list; lazy children by parent are built together with paged G02 reads. Artboard Doc-Tree-Lazy (loading row, failed row with Thử lại) is the spec for that state.

## 4.3 Open decisions (BLOCKED)

- Decided 2026-12-06 (owner, no longer blocking): public page links are link-only and not indexed, with a workspace switch that is off by default and instant revocation (UC-DCT-A15).
- Favorites: needs the owning context (UC-DCT-A16).
- Decided 2026-11-01 (no longer blocking): pages are trashed 30 days, then purged (UC-DCT-A17, L05). Search projections, exports and backups are not covered by that decision.
- Live co-editing: a separate Yjs project after the Billing money path, decided 2026-12-11 (UC-DCT-K03); its ADR is not written yet.

# 5. Canonical updates required

Text that `docs/product/documents.md` and the authority documents named must absorb. Wording is ready to copy; each item names the product doc section that takes it.

1. Section 10 (Page lifecycle), after the lifecycle list: "Trashing a page trashes its whole subtree as one unit; restoring the parent restores the subtree; permanent delete removes the subtree. A child page can be restored alone only when its parent is active; a page whose parent is gone is restored at the root of its Space."
2. Section 14 (Page hierarchy): "Pages nest at most 10 levels. Sibling pages sort by title (case and mark insensitive); there is no manual order."
3. Section 16 (Page movement): "A page moves under another parent when the caller may update the page and create under the new parent, the parent is in the same workspace and active, the move carries the page's expected version, and ancestry facts show no cycle. The subtree follows the Space of the new root. A page is never moved to another workspace; content crosses workspaces by export and import or by duplicate."
4. Section 7 (Page): "A page has an icon, one emoji or icon token of at most 32 characters, settable by Editors. Cover images are not part of the page yet. Rename and icon changes carry the page's expected version."
5. Section 59 (Documents and Governance): "Rename, icon, block writes, version save and restore, save as template and move to space require `UpdatePage`; trash and restore require `ArchivePage`; permanent delete requires `DeletePage`; template management (rename, archive, delete) is allowed to the template creator and Workspace Admins and needs a Governance action name."
6. Section 25 and 91 (Block hierarchy and deletion): "Deleting a block deletes the blocks under it in every route. Every block write on a trashed page is refused."
7. Section 28 and 29 (Ordering): "A reorder carries the expected version of each moved block, is a no-op when the place is unchanged, announces one page save, and the server accepts a client sort key only when it lies between the siblings the request names."
8. Section 21A (Block content schema): "A page holds at most 5 000 live blocks. The block read returns blocks in order and pages by cursor above 1 000 blocks."
9. Section 81 (Unknown Block Type): "A client that does not know a block type shows a read-only placeholder and never rewrites, coerces or drops that block. The server refuses a write of an unknown type."
10. Section 54 to 56 (Templates): "A template is managed by its creator or a Workspace Admin. Archiving a template never changes pages made from it. A duplicate of a page copies text, table and embed blocks, never images, files, videos, comments, versions, attachments or permissions, and keeps resource references pointing at the original targets."
11. Section 48 (Document history): "History keeps automatic, named and restore entries; all are kept until a retention window is decided. Two entries, or one entry and the current page, can be compared read-only. The page activity feed is a Collaboration activity built from Documents facts; Documents publishes no activity list."
12. Section 72 (Events): "Documents publishes versioned integration events for page created, renamed, moved, archived, restored, deleted and saved, with consumers named in the events and realtime architecture document."
13. Section 76 and 101 (Revocation, offline editing): "When access is revoked while a page is open, the next write or read is refused as not found, the editor locks and the person can copy unsaved text. Offline editing is not supported: unsent edits stay in the tab, are sent on reconnect with expected versions, and conflicts are shown."
14. Section 78 and 101 (Retry): "Creating a page accepts an idempotency key and returns the same page for 24 hours for the same key. A block create that repeats an id with the same content returns the stored block."
15. Section 67 (Search): "Page search is title-only (at least 2 characters, 25 results) and filtered by page access until a derived body index exists."
16. Section 83 (Export): "Page export is built in the browser (Markdown, sanitised HTML, print to PDF). Workspace export is a background job for Workspace Admins that produces a ZIP and a download link and includes only pages the Admin can read."
17. Section 40 and 41 (Linked-resource authorization): "Access to a page never grants access to an embedded or referenced resource; embeds re-check the reader's own right. A reference to a trashed, deleted or unreadable page shows one generic unavailable state."
18. `docs/product/governance.md`: add the Documents action names above and the template management action once named.
19. `docs/workstreams/executions/documents-collaboration/documents-collaboration.spec.md` section 14 (authorization drift) and section 13 (source debt) list items that this catalog classifies: the three `NotImplementedException` handlers are RETIRE (move and publish are re-done as UC-DCT-C02 and UC-DCT-A15; the deadline stub has no product meaning), and the history endpoint is RETIRE (lead decision LD20).

# 6. Not covered

| Product doc section                                                                           | Reason                                                                                                                                                                                                                                                                                                                                     |
| --------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| 1, 2, 3, 6, 115, 116 (mission, ownership, non-ownership, purpose, related owners, final rule) | Orientation text with no behaviour; the final rule questions are answered across the use cases.                                                                                                                                                                                                                                            |
| 4, 5, 9, 18, 19, 21, 22, 23, 24 (language, structured content, identity, block rules)         | Meaning and invariants; they are exercised by UC-DCT-A01, D01, D02 and E01 to E09.                                                                                                                                                                                                                                                         |
| 35, 36, 37 (presence, comment anchors, anchors never own content)                             | Collaboration use cases; see [collaboration.md](collaboration.md).                                                                                                                                                                                                                                                                         |
| 38 to 45 (resource links)                                                                     | Covered as read and embed behaviour in UC-DCT-E06, E07, G04, G05, I05. Creating and removing a Documents `ResourceLink` has no use case because no code uses the aggregate and links from items to pages are owned by Work Management (Part 1, defect 10); cross-workspace links (section 45) are refused by default and need no use case. |
| 57 (template reapply or upgrade)                                                              | Not supported; a later linked-template feature needs a decision.                                                                                                                                                                                                                                                                           |
| 58, 61 to 66 (other contexts)                                                                 | Owned by Workspaces, Work Management, Automation, Integrations and Analytics; see their files. Page facts for Automation and Analytics: UC-DCT-J02.                                                                                                                                                                                        |
| 68 (index lag)                                                                                | Rule on search; covered by UC-DCT-G03 and G07.                                                                                                                                                                                                                                                                                             |
| 85 (duplicate: links)                                                                         | Covered in UC-DCT-A09.                                                                                                                                                                                                                                                                                                                     |
| 87, 88 (cross-workspace move)                                                                 | Covered as a refusal in UC-DCT-C03.                                                                                                                                                                                                                                                                                                        |
| 92 (child policy)                                                                             | Covered in UC-DCT-D04 (recursive delete).                                                                                                                                                                                                                                                                                                  |
| 100, 102 (mobile, accessibility)                                                              | Covered in UC-DCT-H06 to H08.                                                                                                                                                                                                                                                                                                              |
| 103, 104, 105 to 109 (source alignment, ambiguity watch, change impact)                       | Review guidance for future changes, not user behaviour.                                                                                                                                                                                                                                                                                    |
| 110, 111, 112 (checklists)                                                                    | Page checklist: UC-DCT-A01, B04, I01, D04, J03, A04 to A06. Block-type checklist: UC-DCT-E01 to E09 (import, export, search and history migration for new types is review work). Collaboration boundary checklist: [collaboration.md](collaboration.md).                                                                                   |
| 113, 114 (testing evidence, stop conditions)                                                  | Test plans and stop rules; the pack test file is the home.                                                                                                                                                                                                                                                                                 |
| Team spec capabilities `DCX-01` to `DCX-04` and all Collaboration capabilities                | Owned by the Collaboration catalog.                                                                                                                                                                                                                                                                                                        |
| `SetPageDeadline` (stub)                                                                      | Not in the product doc; no use case. Retire the handler (Part 5, item 19).                                                                                                                                                                                                                                                                 |

## Lane decisions

Decisions taken by the delivery lanes under the owner's delegation, one line each: date, use case, decision, reason.

- 2026-12-13, UC-DCT-K03: not built and stays DEFINED; build order is (1) the ADR that fixes authority (the server holds the one Yjs document per page, edit permission re-read at each connect), merge (Yjs state is the live truth, a saved block version is a snapshot of it), offline (updates queue in the client and merge on reconnect) and history (version restore writes a new update, never rewrites one), (2) the Yjs document server on the realtime gateway with persisted updates under the same RLS as blocks, (3) the editor binding and the migration of existing block content into a Yjs document, (4) live cursors through UC-COL-E04. Reason: the owner approved co-editing as a separate Yjs project scheduled after the Billing money path (register 9), that path has not started, and the live truth moves from block versions to a CRDT, so the ADR must be accepted before any code.
- 2026-12-30, UC-DCT-K03: the collab server is its own service as SYS-ADR-003 decided, not a part of the realtime gateway; the block rows are written from the whole shared document and only the difference is stored; with live editing switched off a live page returns to classic on its next write. Reason: recorded in the implementation notes of SYS-ADR-003.
- 2026-12-31, UC-DCT-K03: no offline copy on the device; offline typing stays in the open tab and merges on reconnect. Reason: a stored copy would keep page text on a shared machine after sign-out.
