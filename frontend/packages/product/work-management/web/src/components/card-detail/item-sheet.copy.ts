import { ACTIVITY_WORDS_EN, ACTIVITY_WORDS_VI } from "./activity-words";
import { threadEn, threadVi } from "../comment-thread/comment-thread.copy";
import {
  en as actionsEn,
  vi as actionsVi,
} from "../item-actions/item-actions.copy";

/**
 * Item side sheet copy, vi and en, registered as the `item-sheet` catalog
 * (`item-sheet.catalog.ts`). The pure sheet surface takes a `copy` prop;
 * `useItemSheetCopy` resolves it for the active locale in the container.
 * Placeholders use the catalog `{{name}}` form and are filled by
 * `fillSheetCopy`; counted messages carry `_one` / `_other` forms.
 */
export const en = {
  /** The item actions menu, shared by the sheet, the page and the board views. */
  actions: actionsEn,
  /** Replies and reactions of a comment. */
  thread: threadEn,
  /** BCP 47 tag the sheet formats times with. */
  locale: "en",
  /** How the history lines read ({{placeholders}} filled by `describeActivityEvent`). */
  activityEvents: ACTIVITY_WORDS_EN,
  dialogLabel: "Item details",
  loading: "Loading item details",
  unavailable: {
    title: "Item unavailable",
    body: "This item could not be loaded or no longer exists.",
    close: "Close",
  },
  head: {
    crumb: "Location",
    following: "Following",
    follow: "Follow",
    previous: "Previous item (K)",
    next: "Next item (J)",
    copyLink: "Copy link",
    more: "More",
    duplicate: "Duplicate",
    archive: "Archive",
    delete: "Delete…",
    moveToBoard: "Move to another board…",
    moveToGroup: "Move to group",
    close: "Close (Esc)",
  },
  title: {
    edit: "Edit title",
  },
  properties: {
    group: "Properties",
    status: "Status",
    noStatus: "No status",
    assignee: "Assignee",
    unassigned: "Unassigned",
    due: "Due",
    dueToday: "{{date}} · today",
    dueOverdue_one: "{{date}} · {{count}} day overdue",
    dueOverdue_other: "{{date}} · {{count}} days overdue",
    clearDue: "Clear due date",
    start: "Start",
    noValue: "Not set",
    noLabels: "No labels",
    addLabel: "Add label",
    labelSearch: "Find or create a label",
    labelSearchPlaceholder: "Find or create a label",
    createLabel: "Create label “{{name}}”",
    createLabelFailed: "The label could not be created. Try again.",
    createLabelRetry: "Retry",
    priority: "Priority",
    noPriority: "No priority",
    priorities: {
      urgent: "Urgent",
      high: "High",
      medium: "Medium",
      low: "Low",
    },
    labels: "Label",
    addProperty: "Add property",
    newProperty: "New property",
    propertyName: "Property name",
    propertyType: "Type",
    propertyTypes: {
      text: "Text",
      long_text: "Long text",
      number: "Number",
      checkbox: "Checkbox",
      select: "Select one",
      multi_select: "Select many",
      date: "Date",
      person: "Person",
      link: "Link",
      vote: "Vote",
    },
    propertyOptions: "Choices",
    propertyOption: "Choice {{index}}",
    addOption: "Add a choice",
    createProperty: "Create property",
    createPropertyFailed: "The property could not be created. Try again.",
    createPropertyNameTaken:
      "A property with this name already exists on the board. Choose another name.",
    setValueFor: "Set a value",
    saveLongText: "Save",
    cancelLongText: "Cancel",
    invalidLink: "Use an http:// or https:// address",
    invalidNumber: "Enter a number, for example 13 or 13.5",
    computed: {
      label: "Calculated, read only",
      empty: "No value",
      stale: "Updating",
      error: "Error",
      errors: {
        "divide-by-zero": "Divided by zero",
        "unknown-field": "A field this formula uses was not found",
        cycle: "This field depends on itself",
        type: "A value has the wrong type",
        "unsupported-type":
          "A field this formula uses cannot be calculated with",
        "invalid-definition": "The formula or rollup is not valid",
      } as Record<string, string>,
      unknownError: "This value could not be calculated",
    },
    manageFields: "Manage fields",
    newLabel: "Create label",
    labelName: "Label name",
    labelColor: "Colour",
    labelColors: {
      blue: "Blue",
      red: "Red",
      green: "Green",
      amber: "Amber",
      gray: "Gray",
      violet: "Violet",
    },
    createLabelAction: "Create and add",
    cancel: "Cancel",
    manageLabels: "Manage labels",
  },
  sections: {
    description: "Description",
    childItems: "Sub-items",
    childProgress: "{{done}}/{{total}}",
    activity: "Activity",
    comments: "Comments {{count}}",
    history: "History",
  },
  comment: {
    actions: "Comment actions",
    edit: "Edit",
    delete: "Delete",
    cancel: "Cancel",
    save: "Save",
    editLabel: "Edit comment",
  },
  composer: {
    placeholder: "Write a comment, type @ to mention someone…",
    label: "Write a comment",
    submit: "Send",
    mention: "Mention someone",
    people: "People",
  },
  time: {
    justNow: "Just now",
    minutesAgo_one: "{{count}} minute ago",
    minutesAgo_other: "{{count}} minutes ago",
    hoursAgo_one: "{{count}} hour ago",
    hoursAgo_other: "{{count}} hours ago",
    yesterday: "Yesterday, {{time}}",
    daysAgo_one: "{{count}} day ago",
    daysAgo_other: "{{count}} days ago",
  },
  files: {
    add: "Add file",
    search: "Search files",
    searchLabel: "Search files",
    grid: "Grid view",
    list: "List view",
    drop: "Drag files here or click to upload",
    emptyTitle: "No files attached",
    emptyBody:
      "Attach specs, screenshots or handoff files so they stay with the item.",
  },
};

export type ItemSheetCopy = typeof en;

export const vi: ItemSheetCopy = {
  actions: actionsVi,
  thread: threadVi,
  locale: "vi",
  activityEvents: ACTIVITY_WORDS_VI,
  dialogLabel: "Chi tiết công việc",
  loading: "Đang tải chi tiết công việc",
  unavailable: {
    title: "Không mở được công việc",
    body: "Công việc này không tải được hoặc không còn tồn tại.",
    close: "Đóng",
  },
  head: {
    crumb: "Vị trí",
    following: "Đang theo dõi",
    follow: "Theo dõi",
    previous: "Công việc trước (K)",
    next: "Công việc sau (J)",
    copyLink: "Sao chép liên kết",
    more: "Thêm",
    duplicate: "Nhân bản",
    archive: "Lưu trữ",
    delete: "Xoá…",
    moveToBoard: "Chuyển sang board khác…",
    moveToGroup: "Chuyển nhóm",
    close: "Đóng (Esc)",
  },
  title: {
    edit: "Sửa tên công việc",
  },
  properties: {
    group: "Thuộc tính",
    status: "Trạng thái",
    noStatus: "Không có trạng thái",
    assignee: "Người phụ trách",
    unassigned: "Chưa giao",
    due: "Hạn",
    dueToday: "{{date}} · hôm nay",
    // Vietnamese has no singular/plural distinction; both forms stay complete.
    dueOverdue_one: "{{date}} · quá hạn {{count}} ngày",
    dueOverdue_other: "{{date}} · quá hạn {{count}} ngày",
    clearDue: "Xoá hạn",
    start: "Bắt đầu",
    noValue: "Chưa đặt",
    noLabels: "Chưa có nhãn",
    addLabel: "Thêm nhãn",
    labelSearch: "Tìm hoặc tạo nhãn",
    labelSearchPlaceholder: "Tìm hoặc tạo nhãn",
    createLabel: "Tạo nhãn “{{name}}”",
    createLabelFailed: "Chưa tạo được nhãn. Hãy thử lại.",
    createLabelRetry: "Thử lại",
    priority: "Ưu tiên",
    noPriority: "Chưa có ưu tiên",
    priorities: {
      urgent: "Khẩn",
      high: "Cao",
      medium: "Trung bình",
      low: "Thấp",
    },
    labels: "Nhãn",
    addProperty: "Thêm thuộc tính",
    newProperty: "Thuộc tính mới",
    propertyName: "Tên thuộc tính",
    propertyType: "Loại",
    propertyTypes: {
      text: "Văn bản",
      long_text: "Văn bản dài",
      number: "Số",
      checkbox: "Hộp kiểm",
      select: "Chọn một",
      multi_select: "Chọn nhiều",
      date: "Ngày",
      person: "Người",
      link: "Liên kết",
      vote: "Bình chọn",
    },
    propertyOptions: "Các lựa chọn",
    propertyOption: "Lựa chọn {{index}}",
    addOption: "Thêm lựa chọn",
    createProperty: "Tạo thuộc tính",
    createPropertyFailed: "Chưa tạo được thuộc tính. Hãy thử lại.",
    createPropertyNameTaken:
      "Board đã có thuộc tính tên này. Hãy chọn tên khác.",
    setValueFor: "Đặt giá trị",
    saveLongText: "Lưu",
    cancelLongText: "Huỷ",
    invalidLink: "Dùng địa chỉ http:// hoặc https://",
    invalidNumber: "Nhập một số, ví dụ 13 hoặc 13,5",
    computed: {
      label: "Tự tính, chỉ xem",
      empty: "Chưa có giá trị",
      stale: "Đang cập nhật",
      error: "Lỗi",
      errors: {
        "divide-by-zero": "Chia cho 0",
        "unknown-field": "Chưa tìm thấy trường mà công thức dùng",
        cycle: "Trường này phụ thuộc vào chính nó",
        type: "Một giá trị sai kiểu dữ liệu",
        "unsupported-type": "Không tính được với một trường mà công thức dùng",
        "invalid-definition": "Công thức hoặc tổng hợp không hợp lệ",
      },
      unknownError: "Không tính được giá trị này",
    },
    manageFields: "Quản lý trường",
    newLabel: "Tạo nhãn",
    labelName: "Tên nhãn",
    labelColor: "Màu",
    labelColors: {
      blue: "Lam",
      red: "Đỏ",
      green: "Lục",
      amber: "Vàng",
      gray: "Xám",
      violet: "Tím",
    },
    createLabelAction: "Tạo và gắn",
    cancel: "Huỷ",
    manageLabels: "Quản lý nhãn",
  },
  sections: {
    description: "Mô tả",
    childItems: "Việc con",
    childProgress: "{{done}}/{{total}}",
    activity: "Hoạt động",
    comments: "Bình luận {{count}}",
    history: "Lịch sử",
  },
  comment: {
    actions: "Thao tác với bình luận",
    edit: "Sửa",
    delete: "Xoá",
    cancel: "Huỷ",
    save: "Lưu",
    editLabel: "Sửa bình luận",
  },
  composer: {
    placeholder: "Viết bình luận, gõ @ để nhắc ai đó…",
    label: "Viết bình luận",
    submit: "Gửi",
    mention: "Nhắc ai đó",
    people: "Mọi người",
  },
  time: {
    justNow: "Vừa xong",
    minutesAgo_one: "{{count}} phút trước",
    minutesAgo_other: "{{count}} phút trước",
    hoursAgo_one: "{{count}} giờ trước",
    hoursAgo_other: "{{count}} giờ trước",
    yesterday: "Hôm qua, {{time}}",
    daysAgo_one: "{{count}} ngày trước",
    daysAgo_other: "{{count}} ngày trước",
  },
  files: {
    add: "Thêm tệp",
    search: "Tìm tệp",
    searchLabel: "Tìm trong tệp",
    grid: "Dạng lưới",
    list: "Dạng danh sách",
    drop: "Kéo tệp vào đây hoặc bấm để tải lên",
    emptyTitle: "Chưa có tệp đính kèm",
    emptyBody:
      "Đính kèm tài liệu, ảnh chụp màn hình hoặc tệp bàn giao để chúng đi cùng công việc.",
  },
};

export function itemSheetCopy(locale: "vi" | "en"): ItemSheetCopy {
  return locale === "vi" ? vi : en;
}

/** Fills `{{name}}` placeholders; an unknown placeholder is left visible. */
export function fillSheetCopy(
  message: string,
  values: Readonly<Record<string, string | number>>,
): string {
  return message.replace(/\{\{(\w+)\}\}/g, (match, key: string) =>
    key in values ? String(values[key]) : match,
  );
}

/** Picks the `_one` form for exactly 1 and `_other` otherwise, then fills it. */
export function pluralSheetCopy(
  one: string,
  other: string,
  count: number,
  values: Readonly<Record<string, string | number>> = {},
): string {
  return fillSheetCopy(count === 1 ? one : other, { ...values, count });
}
