/**
 * Copy of the Collaboration rate-limit toast (UC-COL-H05), vi and en. A comment, a reaction or an upload refused
 * with 429 says what was limited and how long to wait; the form that made the write keeps its input.
 */
export const en = {
  comment: "You are commenting too fast",
  react: "You are reacting too fast",
  upload: "You are uploading too fast",
  wait: {
    seconds: "Try again in {count} s.",
    minutes: "Try again in {count} min.",
  },
};

export const vi: typeof en = {
  comment: "Bạn đang bình luận quá nhanh",
  react: "Bạn đang thả cảm xúc quá nhanh",
  upload: "Bạn đang tải tệp lên quá nhanh",
  wait: {
    seconds: "Thử lại sau {count} giây.",
    minutes: "Thử lại sau {count} phút.",
  },
};
