/**
 * Copy of the web offline policy (UC-PLT-L02), vi and en. Registered as the `offline` catalog.
 * Reads stay on cached data; a write attempted without a connection is not queued: it fails with this
 * message and the person's input stays where it was, so they retry.
 */
export const en = {
  banner: {
    title: "You are offline.",
    text: "What is already loaded stays readable. Changes are not saved until the connection is back.",
  },
  writeFailed: {
    title: "Not saved",
    description:
      "Notrelix could not reach the server, so this change was not sent. Your input is still on screen.",
    retry: "Try again",
  },
};

export const vi: typeof en = {
  banner: {
    title: "Bạn đang ngoại tuyến.",
    text: "Nội dung đã tải vẫn xem được. Thay đổi chưa được lưu cho đến khi có kết nối lại.",
  },
  writeFailed: {
    title: "Chưa lưu được",
    description:
      "Notrelix chưa kết nối được máy chủ nên thay đổi này chưa được gửi. Nội dung bạn nhập vẫn còn trên màn hình.",
    retry: "Thử lại",
  },
};
