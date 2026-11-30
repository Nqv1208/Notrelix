import React from "react";
import { Banner } from "@notrelix/ui-mobile";
import {
  SettingsGroup,
  SettingsPage,
  SettingsRow,
  ToggleRow,
} from "./settings-ui";

const PUSH_TOPICS = [
  "Bạn được giao việc",
  "Có người nhắc tên bạn",
  "Có yêu cầu duyệt",
  "Việc sắp đến hạn",
  "Có tin nhắn trực tiếp",
  "Có tin mới trong kênh",
] as const;

/**
 * Notifications settings, layout only (Notifications-Settings board). The choices are not saved in this
 * version, so every control is drawn disabled and a banner says so.
 */
export function NotificationsSettingsView({
  onBack,
}: {
  readonly onBack: () => void;
}): React.ReactNode {
  return (
    <SettingsPage
      title="Thông báo"
      large
      back={{ label: "Tài khoản", onPress: onBack }}
    >
      <Banner
        tone="info"
        message="Cài đặt thông báo chưa lưu được trong phiên bản này."
      />
      <SettingsGroup>
        <ToggleRow
          title="Cho phép thông báo đẩy"
          value={false}
          onChange={() => {}}
          disabled
        />
      </SettingsGroup>
      <SettingsGroup title="Thông báo đẩy khi">
        {PUSH_TOPICS.map((topic) => (
          <ToggleRow
            key={topic}
            title={topic}
            value={false}
            onChange={() => {}}
            disabled
          />
        ))}
      </SettingsGroup>
      <SettingsGroup title="Giờ yên tĩnh">
        <ToggleRow
          title="Tắt tiếng ban đêm"
          value={false}
          onChange={() => {}}
          disabled
        />
        <SettingsRow title="Từ — đến" value="22:00 – 07:00" />
      </SettingsGroup>
      <SettingsGroup title="Email">
        <SettingsRow title="Tóm tắt hằng ngày" value="08:00" />
      </SettingsGroup>
    </SettingsPage>
  );
}
