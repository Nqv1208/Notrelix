// GENERATED FILE - do not edit by hand.
// Producer: frontend/packages/features/workspace/scripts/generate-rust-copy.ts
// Source: the `vi` workspace Home and shell catalogs (frontend/packages/features/workspace/src/web/home and /shell).
// Regenerate with: pnpm --filter @notrelix/features-workspace generate:rust-copy
//
// `{{name}}` placeholders are filled at run time (see `fill` in copy.rs).

pub const HOME_GREETING_MORNING: &str = "Chào buổi sáng, {{name}}";
pub const HOME_GREETING_NOON: &str = "Chào buổi trưa, {{name}}";
pub const HOME_GREETING_AFTERNOON: &str = "Chào buổi chiều, {{name}}";
pub const HOME_GREETING_EVENING: &str = "Chào buổi tối, {{name}}";
pub const HOME_GREETING_PLAIN: &str = "Chào mừng bạn trở lại";
pub const HOME_SECTIONS_OVERDUE: &str = "Quá hạn";
pub const HOME_SECTIONS_TODAY: &str = "Hôm nay";
pub const HOME_TODAY_EMPTY: &str = "Xong hết việc đến hạn hôm nay";
pub const HOME_REPLIES_TITLE: &str = "Cần bạn phản hồi";
pub const HOME_REPLIES_APPROVE_ACTION: &str = "Duyệt";
pub const HOME_REPLIES_CHANGES_ACTION: &str = "Yêu cầu sửa";
pub const HOME_REPLIES_REPLY_ACTION: &str = "Trả lời";
pub const HOME_REPLIES_APPROVE_LABEL: &str = "Duyệt {{key}}";
pub const HOME_REPLIES_CHANGES_LABEL: &str = "Yêu cầu sửa {{key}}";
pub const HOME_REPLIES_MENTIONED_IN: &str = "đã nhắc tên bạn trong “{{title}}”";
pub const HOME_TOASTS_APPROVED: &str = "Đã duyệt {{name}}.";
pub const HOME_TOASTS_CHANGES_REQUESTED: &str = "Đã yêu cầu sửa {{name}}.";
pub const HOME_TOASTS_FAILED: &str = "Chưa thực hiện được.";
pub const HOME_TOASTS_FAILED_HINT: &str = "Chưa có gì thay đổi. Hãy thử lại sau giây lát.";
pub const HOME_RETRY: &str = "Thử lại";
pub const HOME_SECTION_ERROR: &str = "Không tải được mục này. Dữ liệu của bạn không thay đổi.";
pub const HOME_LOADING_SECTION: &str = "Đang tải";
pub const WORK_STATUS_TODO: &str = "Cần làm";
pub const WORK_STATUS_DOING: &str = "Đang làm";
pub const WORK_STATUS_REVIEW: &str = "Chờ duyệt";
pub const WORK_STATUS_DONE: &str = "Hoàn thành";
pub const WORK_DUE_TODAY: &str = "Hôm nay";
pub const WORK_DUE_OVERDUE_OTHER: &str = "Quá hạn {{count}} ngày";
pub const WORK_WEEKDAYS_SUN: &str = "Chủ nhật";
pub const WORK_WEEKDAYS_MON: &str = "Thứ Hai";
pub const WORK_WEEKDAYS_TUE: &str = "Thứ Ba";
pub const WORK_WEEKDAYS_WED: &str = "Thứ Tư";
pub const WORK_WEEKDAYS_THU: &str = "Thứ Năm";
pub const WORK_WEEKDAYS_FRI: &str = "Thứ Sáu";
pub const WORK_WEEKDAYS_SAT: &str = "Thứ Bảy";
pub const MY_WORK_COMPLETE: &str = "Đánh dấu hoàn thành {{name}}";
pub const LIST_EMPTY_TITLE: &str = "Chưa có việc nào giao cho bạn";
pub const LIST_EMPTY_TEXT: &str = "Việc được giao cho bạn, việc chờ bạn duyệt và việc bạn theo dõi sẽ hiện ở đây, xếp theo hạn.";
pub const LIST_ERROR_TITLE: &str = "Không tải được việc của bạn";
pub const LIST_ERROR_BODY: &str = "Dữ liệu của bạn không thay đổi. Kiểm tra kết nối rồi thử lại.";
pub const LIST_LOADING: &str = "Đang tải việc của bạn";
pub const NAV_HOME: &str = "Trang chủ";
pub const NAV_MY_WORK: &str = "Việc của tôi";
pub const NAV_INBOX: &str = "Hộp thư";
pub const SIDEBAR_COLLAPSE: &str = "Thu gọn thanh bên";
pub const SIDEBAR_EXPAND: &str = "Mở rộng thanh bên";
pub const USER_MENU: &str = "Menu tài khoản của {{name}}";
pub const USER_SIGN_OUT: &str = "Đăng xuất";
pub const USER_SIGNING_OUT: &str = "Đang đăng xuất…";
pub const USER_SIGN_OUT_FAILED: &str = "Chưa đăng xuất được";
pub const USER_SIGN_OUT_FAILED_HINT: &str = "Bạn vẫn đang đăng nhập trên thiết bị này. Hãy kiểm tra kết nối rồi thử lại.";
pub const SCOPE_ERROR_TITLE: &str = "Không tải được không gian làm việc";
pub const SCOPE_ERROR_DESCRIPTION: &str = "Quyền truy cập của bạn không đổi. Kiểm tra kết nối rồi thử lại.";
pub const SCOPE_RETRY: &str = "Thử lại";
pub const LANDING_EMPTY_TITLE: &str = "Tạo không gian làm việc đầu tiên";
pub const LANDING_EMPTY_DESCRIPTION: &str = "Không gian làm việc chứa các Bảng, Tài liệu và những người bạn cộng tác. Hãy tạo một không gian, hoặc nhờ đồng nghiệp mời bạn.";
pub const LIST_ADD_CANCEL: &str = "Huỷ";
pub const LIST_ADD_SUBMIT: &str = "Tạo việc";
pub const FILTERS_ALL: &str = "Tất cả";
pub const FILTERS_WORK: &str = "Việc";
pub const FILTERS_BOARD: &str = "Board";
pub const FILTERS_DOC: &str = "Tài liệu";
pub const FILTERS_PERSON: &str = "Người";
pub const LOADING: &str = "Đang tải…";
pub const FILTERS_LABEL: &str = "Lọc theo loại";
pub const NOTES_CHILD: &str = "khớp trong việc con: “{{text}}”";
pub const SEARCH_ERROR_TITLE: &str = "Chưa tìm được lúc này";
pub const SEARCH_ERROR_TEXT: &str = "Kết quả chưa tải được. Việc này chưa có nghĩa là không có kết quả. Hãy thử lại.";
pub const SEARCH_ERROR_RETRY: &str = "Thử lại";
pub const EMPTY_TITLE: &str = "Không tìm thấy “{{query}}” trong {{workspace}}";
pub const EMPTY_TEXT: &str = "Thử từ khoá ngắn hơn, hoặc tìm ở mọi workspace. Kết quả chỉ gồm những gì bạn có quyền xem.";
