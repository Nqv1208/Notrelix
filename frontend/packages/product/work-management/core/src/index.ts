/**
 * @notrelix/wm-core — Work Management core types, schemas, and utilities
 *
 * Framework-neutral domain logic for work management.
 * No React, no UI dependencies.
 */

// Types
export * from "./types/board-types";
export * from "./types/checklist-types";
export * from "./types/field-types";
export * from "./types/group-types";
export * from "./types/item-types";
export * from "./types/label-types";
export * from "./types/saved-filter-types";
export * from "./types/form-types";
export * from "./types/shared-types";
export * from "./types/board-access-types";
export * from "./types/attachment-types";
export * from "./types/board-settings-types";
export * from "./types/board-automation-types";
export * from "./types/workspace-automation-types";

// Schemas
export * from "./schemas";

// Utils
export * from "./utils/status-lanes";
export * from "./utils/automation-schedule";
export * from "./utils/board-limit";
export * from "./utils/bulk";
export * from "./utils/calendar-days";
export * from "./utils/fractional-index";
export * from "./utils/board-cache-updaters";
export * from "./utils/table-projection";
export * from "./utils/table-fields";
export * from "./utils/table-column-preference";
export * from "./utils/person-initials";
export * from "./utils/item-file-rules";
export * from "./utils/item-title";
export * from "./utils/move-preview";
export * from "./utils/checklist-ops";
export * from "./utils/board-share-models";
export * from "./field-types";

// Kanban types
export * from "./types/kanban-types";
export * from "./filters";
