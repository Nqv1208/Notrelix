/**
 * @notrelix/docs-core — Docs product core types and pure query keys.
 *
 * Framework-neutral: no React, no DOM.
 * Consumed by docs/web and docs/mobile.
 */

export {
  convertBlockProperties,
  emptyTable,
  TABLE_MAX_COL_WIDTH,
  TABLE_MIN_COL_WIDTH,
  TEXT_BLOCK_TYPES,
} from "./types/block";

// Types
export type {
  ID,
  DocsUser,
  DocsRole,
  PresenceStatus,
  Mention,
  LinkedTask,
  LinkedBoard,
  BlockType,
  BlockProperties,
  UnsupportedWire,
  TableCell,
  TableData,
  Block,
  CreateBlockPayload,
  UpdateBlockPayload,
  ReorderBlocksInput,
  PageStatus,
  CollaborativeMetadata,
  Page,
  BreadcrumbItem,
  PageDetail,
  PageActivity,
  CreatePagePayload,
  MovePagePayload,
  MovePageToSpacePayload,
  UpdatePagePayload,
  CommentAnchor,
  PageComment,
  PageCommentReaction,
  CreateCommentPayload,
  PageTreeNode,
  SearchResult,
  PageVersionKind,
  PageVersion,
  PageTemplate,
  CreatePageTemplatePayload,
  UpdatePageTemplatePayload,
  PageTemplateVersionPayload,
  CreatePageFromTemplatePayload,
  DuplicatedPage,
  PageFromTemplate,
} from "./types";

export {
  COMMENT_ANCHOR_MAX_QUOTE,
  COMMENT_REACTION_PALETTE,
  resolveCommentAnchor,
} from "./types/comment";

export {
  BLOCKED_PAGE_FILE_EXTENSIONS,
  IMAGE_MAX_ALT_LENGTH,
  IMAGE_MAX_WIDTH,
  IMAGE_MIN_WIDTH,
  CAPTION_MARK_TYPES,
  MAX_PAGE_FILE_BYTES,
  clampImageWidth,
  fileExtension,
  formatFileSize,
  isWebUrl,
  isPageImage,
  isPageVideo,
  refusePageFile,
  sanitizeCaptionRuns,
} from "./types/attachment-rules";
export type { PageAttachment, PageFileRefusal } from "./types/attachment-rules";
export { canRetryUpload } from "./types/attachment-uploads";
export type {
  AddUploadResult,
  AttachmentUploadsView,
  PendingUpload,
  UploadFailure,
} from "./types/attachment-uploads";

export {
  COLOR_TOKENS,
  HIGHLIGHT_TOKENS,
  MAX_TEXT_LENGTH,
  isRichTextV1,
  isSafeHref,
  normalizeMarks,
  normalizeRuns,
  parseRichText,
  plainTextOf,
  plainTextOfRuns,
  richText,
  richTextEquals,
  runsFromPlainText,
} from "./types/rich-text";
export type {
  ColorToken,
  HighlightToken,
  Mark,
  MarkType,
  RichTextV1,
  Run,
  SimpleMarkType,
} from "./types/rich-text";
export {
  blockPlainText,
  diffBlockDrafts,
  draftEquals,
  draftOfBlock,
  isEmptyDiff,
  plainDraftContent,
  upgradeLegacyProperties,
} from "./types/block-content";
export type {
  BlockDiff,
  BlockDraft,
  BlockDraftPatch,
} from "./types/block-content";
export {
  comparableText,
  compareVersions,
  diffWords,
} from "./types/version-compare";
export type {
  CompareRow,
  ComparedSide,
  ComparedVersion,
  VersionComparison,
  WordChange,
  WordPart,
} from "./types/version-compare";

export {
  MAX_IMPORT_BLOCKS,
  escapeHtml,
  exportHtml,
  exportMarkdown,
  orderedBlocks,
  parseMarkdown,
  sanitizeImport,
} from "./transfer";
export type {
  HtmlExportOptions,
  ImportedBlock,
  ImportedPage,
  MarkdownExportOptions,
  OrderedBlock,
} from "./transfer";
export {
  blockFromWire,
  blocksFromWire,
  decodeBlockBody,
  encodeContent,
  encodeProperties,
  propertiesFromWire,
  propertiesToWire,
  tableColumnCount,
  tableFromWire,
  tableToWire,
  FROM_PRODUCER_BLOCK_TYPE,
} from "./types/block-wire";
export type { BlockWireDto, DecodedBlockBody } from "./types/block-wire";
