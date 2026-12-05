/**
 * Copy of the screen the root error boundary shows when rendering throws (UC-PLT-L04), vi and en. The boundary
 * wraps the language provider, so it cannot use the catalog: it picks by the document language.
 */
export const en = {
  title: "Something went wrong",
  description:
    "An unexpected error occurred. We have logged it. Try again, or refresh the page if it keeps happening.",
  redacted:
    "Error details are redacted in production. Check the browser console.",
  retry: "Try again",
};

export const vi: typeof en = {
  title: "Đã xảy ra lỗi",
  description:
    "Có lỗi không mong muốn. Chúng tôi đã ghi lại lỗi này. Bạn thử lại, hoặc tải lại trang nếu lỗi vẫn còn.",
  redacted:
    "Chi tiết lỗi được ẩn trên môi trường thật. Xem console của trình duyệt.",
  retry: "Thử lại",
};
