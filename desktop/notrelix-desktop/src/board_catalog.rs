// GENERATED FILE - do not edit by hand.
// Producer: frontend/packages/product/work-management/web/scripts/generate-rust-copy.ts
// Source: the `vi` Kanban lane and card popup catalogs (frontend/packages/product/work-management/web/src/components).
// Regenerate with: pnpm --filter @notrelix/work-management-web generate:rust-copy
//
// `{{name}}` placeholders are filled at run time (see `fill` in copy.rs).

pub const LANE_ADD_TO: &str = "Thêm vào {{lane}}";
pub const LANE_COUNT_OTHER: &str = "{{count}} việc";
pub const LANE_EMPTY_TITLE: &str = "Chưa có việc nào";
pub const LANE_EMPTY_HINT: &str = "Kéo việc vào đây, hoặc thêm mới.";
pub const LANE_NO_STATUS: &str = "Không có trạng thái";
pub const LANE_MOVE_FAILED: &str = "Không chuyển được “{{title}}”. Việc đã về lại {{lane}}.";
pub const LANE_CONFLICT_MOVED: &str = "{{actor}} đã chuyển “{{title}}” sang {{lane}}. Thay đổi của bạn chưa được lưu.";
pub const LANE_CONFLICT_CHANGED: &str = "{{actor}} vừa sửa “{{title}}” trước bạn. Thay đổi của bạn chưa được lưu.";
pub const LANE_SOMEONE: &str = "Có người";
pub const LANE_SAVE_FAILED: &str = "Không lưu được thay đổi của “{{title}}”.";
pub const SHELL_DIALOG_LABEL: &str = "Thẻ";
pub const SHELL_CLOSE: &str = "Đóng";
pub const SHELL_COMPLETE: &str = "Đánh dấu hoàn thành";
pub const SHELL_REOPEN: &str = "Mở lại thẻ";
pub const SHELL_CREATED: &str = "Ngày tạo";
pub const SHELL_LABELS: &str = "Nhãn";
pub const SHELL_NONE_YET: &str = "Chưa có gì";
pub const SHELL_SAVING: &str = "Đang lưu…";
pub const SHELL_SAVED: &str = "Đã lưu";
pub const SHELL_SAVE_FAILED: &str = "Chưa lưu được";
pub const SHELL_RETRY: &str = "Thử lại";
pub const SHELL_LOADING: &str = "Đang tải thẻ";
pub const SHELL_LOAD_ERROR_TITLE: &str = "Không tải được thẻ";
pub const SHELL_LOAD_ERROR_BODY: &str = "Kiểm tra kết nối rồi thử lại. Thẻ vẫn nguyên trên board.";
pub const SHELL_LOAD_ERROR_RETRY: &str = "Thử lại";
pub const SHELL_GONE_TITLE: &str = "Thẻ không còn, hoặc bạn không còn quyền xem";
pub const SHELL_GONE_BODY: &str = "Thẻ có thể đã bị xoá hay chuyển sang board khác, hoặc bạn đã được gỡ khỏi board. Không có thông tin nào của thẻ được hiển thị.";
pub const SHELL_GONE_CLOSE: &str = "Về board";
pub const SHELL_CONFLICT_TITLE: &str = "{{who}} vừa sửa thẻ này";
pub const SHELL_CONFLICT_SOMEONE: &str = "Một người khác";
pub const SHELL_CONFLICT_BODY: &str = "Các ô đã cập nhật theo bản mới. Thay đổi của bạn chưa được lưu.";
pub const SHELL_CONFLICT_RELOAD: &str = "Tải lại thẻ";
pub const SHELL_MOVE_FAILED_TITLE: &str = "Không chuyển được thẻ";
pub const SHELL_MOVE_FAILED_BODY: &str = "Thẻ vẫn ở chỗ cũ trên board.";
pub const SHELL_MOVE_FAILED_OFFLINE: &str = "Bạn đang ngoại tuyến. Thẻ vẫn ở chỗ cũ; thử lại khi có mạng.";
pub const SHELL_MOVE_FAILED_FORBIDDEN: &str = "Bạn không còn quyền chuyển thẻ này. Không có gì thay đổi.";
pub const SHELL_DUE_TODAY: &str = "Hạn hôm nay";
pub const SHELL_READ_ONLY_PERMISSION: &str = "Bạn chỉ xem được thẻ này, không sửa được.";
pub const SECTIONS_DESCRIPTION_TITLE: &str = "Mô tả";
pub const SECTIONS_DESCRIPTION_EDIT: &str = "Sửa";
pub const SECTIONS_DESCRIPTION_EMPTY_HINT: &str = "Thêm mô tả…";
pub const SECTIONS_DESCRIPTION_PLACEHOLDER: &str = "Thêm mô tả chi tiết…";
pub const SECTIONS_DESCRIPTION_SAVE: &str = "Lưu";
pub const SECTIONS_DESCRIPTION_CANCEL: &str = "Huỷ";
pub const SECTIONS_DESCRIPTION_SAVE_FAILED: &str = "Chưa lưu được mô tả";
pub const SECTIONS_CHIPS_NO_DATES: &str = "Chưa đặt ngày";
pub const PICKERS_DATES_PLACEHOLDER: &str = "dd/mm/yyyy";
pub const PICKERS_DATES_INVALID: &str = "Nhập ngày theo dạng dd/mm/yyyy.";
pub const PICKERS_DATES_CLEAR: &str = "Gỡ ngày";
pub const PICKERS_DATES_SAVE: &str = "Lưu";
pub const PICKERS_DATES_FAILED: &str = "Chưa lưu được ngày. Thử lại nhé.";
pub const PICKERS_PEOPLE_TITLE: &str = "Người làm";
pub const PICKERS_PEOPLE_ASSIGN_ONE: &str = "Giao cho {{name}}";
pub const PICKERS_PEOPLE_REMOVE_ONE: &str = "Bỏ {{name}}";
pub const PICKERS_PEOPLE_EMPTY: &str = "Không có thành viên nào khớp “{{query}}”.";
pub const RELATED_COMMENTS_COMPOSER_PLACEHOLDER: &str = "Viết bình luận…";
pub const RELATED_COMMENTS_COMPOSER_LABEL: &str = "Viết bình luận";
pub const RELATED_COMMENTS_LOADING: &str = "Đang tải bình luận";
pub const RELATED_COMMENTS_EMPTY_TITLE: &str = "Chưa có bình luận nào";
pub const RELATED_COMMENTS_EMPTY_BODY: &str = "Viết bình luận đầu tiên, gõ @ để nhắc ai đó.";
pub const RELATED_COMMENTS_ERROR_TITLE: &str = "Không tải được hoạt động";
pub const RELATED_COMMENTS_ERROR_BODY: &str = "Kiểm tra kết nối rồi thử lại.";
pub const RELATED_COMMENTS_RETRY: &str = "Thử lại";
pub const RELATED_COMMENTS_EDITED: &str = "đã sửa";
