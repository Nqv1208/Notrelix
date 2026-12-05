/**
 * Documents context — aggregates all Documents handler modules.
 * Plan: 06-HANDLERS-PROJECTIONS.md §Documents split
 */

import { pagesOperations } from "./pages.handlers";
import { blocksOperations } from "./blocks.handlers";
import { commentsOperations } from "./comments.handlers";
import { pageExtrasOperations } from "./page-extras.handlers";
import { pageAttachmentsOperations } from "./page-attachments.handlers";
import { versionsOperations } from "./versions.handlers";
import { pageFollowingOperations } from "./page-following.handlers";
import { pageActivityOperations } from "./page-activity.handlers";
import { pageReadStateOperations } from "./page-read-state.handlers";

export {
  pagesOperations,
  blocksOperations,
  commentsOperations,
  pageExtrasOperations,
  pageAttachmentsOperations,
  versionsOperations,
  pageFollowingOperations,
  pageActivityOperations,
  pageReadStateOperations,
};

export const documentsOperations = [
  ...pagesOperations,
  ...blocksOperations,
  ...commentsOperations,
  ...pageExtrasOperations,
  ...pageAttachmentsOperations,
  ...versionsOperations,
  ...pageFollowingOperations,
  ...pageActivityOperations,
  ...pageReadStateOperations,
];
