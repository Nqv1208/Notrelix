import React, {
  useEffect,
  useRef,
  useState,
  type ElementRef,
  type ReactNode,
} from "react";
import { ScrollView, View } from "react-native";
import { useLocalSearchParams } from "expo-router";
import {
  ActionSheet,
  Avatar,
  Badge,
  Banner,
  Button,
  Chip,
  ContextMenu,
  EmptyState,
  ErrorState,
  Fab,
  Icon,
  IconButton,
  LaneTabs,
  ListRow,
  Pill,
  PriorityIcon,
  Screen,
  SectionHeader,
  SegmentedControl,
  Sheet,
  Skeleton,
  StatusDot,
  SwipeableRow,
  THEME_IDS,
  Text,
  TextField,
  themes,
  useTheme,
  useThemeControls,
  useToast,
  type ThemePreference,
} from "@notrelix/ui-mobile";

function Section({
  title,
  children,
}: {
  title: string;
  children: ReactNode;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View style={{ gap: theme.spacing[3], marginBottom: theme.spacing[6] }}>
      <Text variant="section-heading">{title}</Text>
      {children}
    </View>
  );
}

function Row({ children }: { children: ReactNode }): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={{
        flexDirection: "row",
        flexWrap: "wrap",
        alignItems: "center",
        gap: theme.spacing[3],
      }}
    >
      {children}
    </View>
  );
}

function Card({ children }: { children: ReactNode }): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={{
        borderRadius: theme.radius.lg,
        borderWidth: theme.borderWidth.control,
        borderColor: theme.colors.line,
        overflow: "hidden",
        backgroundColor: theme.colors.panel,
      }}
    >
      {children}
    </View>
  );
}

/** Every primitive and its states, for design review. Dev builds only. */
export function Gallery(): React.ReactNode {
  const theme = useTheme();
  const { preference, setPreference } = useThemeControls();
  const toast = useToast();
  const params = useLocalSearchParams<{ theme?: string; y?: string }>();
  const scroll = useRef<ElementRef<typeof ScrollView>>(null);

  // `?theme=dem&y=1200` opens a theme and scroll position (used for screenshots).
  useEffect(() => {
    const wanted = params.theme as ThemePreference | undefined;
    if (wanted && (wanted === "system" || THEME_IDS.includes(wanted))) {
      setPreference(wanted);
    }
  }, [params.theme, setPreference]);
  useEffect(() => {
    const y = Number(params.y);
    if (y > 0)
      setTimeout(() => scroll.current?.scrollTo({ y, animated: false }), 300);
  }, [params.y]);

  const [view, setView] = useState("list");
  const [lane, setLane] = useState("doing");
  const [filter, setFilter] = useState("today");
  const [sheet, setSheet] = useState(false);
  const [actions, setActions] = useState(false);
  const [text, setText] = useState("");
  const done = {
    key: "done",
    label: "Xong",
    icon: "Check" as const,
    tone: "success" as const,
    confirms: true,
    onTrigger: () =>
      toast.show({ message: "Đã đánh dấu xong", tone: "success" }),
  };
  const snooze = {
    key: "snooze",
    label: "Hoãn",
    icon: "Clock" as const,
    tone: "warning" as const,
    onTrigger: () => toast.show({ message: "Đã hoãn" }),
  };
  const due = {
    key: "due",
    label: "Đổi hạn",
    icon: "Calendar" as const,
    tone: "accent" as const,
    onTrigger: () => toast.show({ message: "Đổi hạn" }),
  };

  return (
    <Screen padded={false}>
      <ScrollView
        ref={scroll}
        contentContainerStyle={{
          padding: theme.spacing[4],
          paddingBottom: 140,
        }}
      >
        <Section title="Chủ đề">
          <Text variant="metadata" tone="meta">
            {theme.name} · theo hệ thống:{" "}
            {preference === "system" ? "bật" : "tắt"}
          </Text>
          <Row>
            <Chip
              label="Hệ thống"
              selected={preference === "system"}
              onPress={() => setPreference("system")}
            />
            {THEME_IDS.map((id) => (
              <Chip
                key={id}
                label={themes[id].name}
                selected={preference === id}
                onPress={() => setPreference(id)}
              />
            ))}
          </Row>
        </Section>

        <Section title="Text">
          <Text variant="display">Display</Text>
          <Text variant="page-title">Page title</Text>
          <Text variant="section-heading">Section heading</Text>
          <Text variant="subheading">Subheading</Text>
          <Text variant="body">
            Body: Tiếng Việt có dấu — ắ ằ ẳ ẵ ặ ê ơ ư đ.
          </Text>
          <Text variant="label">Label</Text>
          <Text variant="metadata" tone="meta">
            Metadata 12 · tabular 0123456789
          </Text>
          <Text variant="code">code IBM Plex Mono</Text>
          <Row>
            <Text tone="muted">muted</Text>
            <Text tone="accent">accent</Text>
            <Text tone="danger">danger</Text>
            <Text tone="success">success</Text>
            <Text tone="warning">warning</Text>
          </Row>
        </Section>

        <Section title="Icon · IconButton">
          <Row>
            <Icon name="Check" />
            <Icon name="Bell" tone="accent" />
            <Icon name="Trash2" tone="danger" />
            <Icon name="Calendar" />
            <Icon name="MessageSquare" />
            <Icon name="Settings" />
          </Row>
          <Row>
            <IconButton icon="Search" accessibilityLabel="Tìm kiếm" />
            <IconButton
              icon="Bell"
              accessibilityLabel="Thông báo"
              variant="subtle"
            />
            <IconButton
              icon="Plus"
              accessibilityLabel="Thêm"
              variant="accent"
            />
            <IconButton
              icon="MoreHorizontal"
              accessibilityLabel="Thêm tuỳ chọn"
              disabled
            />
          </Row>
        </Section>

        <Section title="Button">
          <Button title="Đăng nhập" icon="ArrowRight" />
          <Button title="Huỷ" variant="secondary" />
          <Button title="Bỏ qua" variant="ghost" />
          <Button title="Xoá công việc" variant="danger" icon="Trash2" />
          <Button title="Đang gửi" loading />
          <Button title="Không khả dụng" disabled />
        </Section>

        <Section title="TextField">
          <TextField
            label="Email"
            placeholder="ban@congty.vn"
            value={text}
            onChangeText={setText}
            helper="Dùng email công ty"
          />
          <TextField
            label="Mật khẩu"
            value="123"
            secureTextEntry
            error="Mật khẩu cần ít nhất 8 ký tự"
          />
          <TextField label="Tên" value="Không sửa được" disabled />
        </Section>

        <Section title="ListRow · SectionHeader">
          <SectionHeader
            title="Quá hạn"
            count={2}
            action={{ label: "Xem tất cả", onPress: () => {} }}
          />
          <Card>
            <ListRow
              title="Soạn báo cáo quý"
              subtitle="Hạn hôm qua · Sản phẩm"
              leading={<StatusDot status="doing" />}
              trailing={<PriorityIcon priority="urgent" />}
              chevron
              onPress={() => {}}
            />
            <ListRow
              title="Duyệt thiết kế đăng nhập"
              subtitle="Hạn hôm nay"
              leading={<StatusDot status="review" />}
              trailing={<PriorityIcon priority="high" />}
              chevron
              onPress={() => {}}
              selected
            />
            <ListRow
              title="Dòng chỉ đọc"
              leading={<StatusDot status="done" />}
            />
          </Card>
        </Section>

        <Section title="SwipeableRow · ContextMenu">
          <Text variant="metadata" tone="meta">
            Vuốt phải: Xong · Vuốt trái: Hoãn, Đổi hạn · Nhấn giữ: menu
          </Text>
          <Card>
            <ContextMenu
              title="Thao tác khác cho Soạn báo cáo"
              actions={[
                {
                  key: "done",
                  label: "Đánh dấu xong",
                  icon: "Check",
                  onPress: done.onTrigger,
                },
                {
                  key: "snooze",
                  label: "Hoãn",
                  icon: "Clock",
                  onPress: snooze.onTrigger,
                },
                {
                  key: "due",
                  label: "Đổi hạn",
                  icon: "Calendar",
                  onPress: due.onTrigger,
                },
              ]}
            >
              {(open) => (
                <SwipeableRow startActions={[done]} endActions={[snooze, due]}>
                  <ListRow
                    title="Soạn báo cáo quý"
                    subtitle="Vuốt hoặc nhấn giữ"
                    trailing={<PriorityIcon priority="medium" />}
                    onPress={() => {}}
                    onLongPress={open}
                  />
                </SwipeableRow>
              )}
            </ContextMenu>
          </Card>
        </Section>

        <Section title="Avatar · Badge · Pill · StatusDot · PriorityIcon">
          <Row>
            <Avatar name="Nguyễn Văn An" size={24} />
            <Avatar name="Lê Thu" size={32} />
            <Avatar name="Phạm Minh Khôi" size={40} />
            <Avatar name="Trần Linh" size={56} />
          </Row>
          <Row>
            <Badge count={3} label="Hộp thư chưa đọc" />
            <Badge count={120} tone="danger" label="Quá hạn" />
            <Badge count={7} tone="neutral" />
          </Row>
          <Row>
            <Pill label="Trung tính" />
            <Pill label="Đang làm" tone="accent" />
            <Pill label="Xong" tone="success" />
            <Pill label="Sắp hạn" tone="warning" />
            <Pill label="Quá hạn" tone="danger" />
            <Pill label="Thông tin" tone="info" />
          </Row>
          <Row>
            <StatusDot status="todo" />
            <StatusDot status="doing" />
            <StatusDot status="review" />
            <StatusDot status="done" />
            <PriorityIcon priority="urgent" />
            <PriorityIcon priority="high" />
            <PriorityIcon priority="medium" />
            <PriorityIcon priority="low" />
          </Row>
        </Section>

        <Section title="Chip · SegmentedControl · LaneTabs">
          <Row>
            <Chip
              label="Quá hạn"
              selected={filter === "overdue"}
              onPress={() => setFilter("overdue")}
            />
            <Chip
              label="Hôm nay"
              icon="Calendar"
              selected={filter === "today"}
              onPress={() => setFilter("today")}
            />
            <Chip
              label="Cần bạn phản hồi"
              selected={filter === "reply"}
              onPress={() => setFilter("reply")}
            />
            <Chip label="Tắt" disabled />
          </Row>
          <SegmentedControl
            accessibilityLabel="Chế độ xem"
            value={view}
            onChange={setView}
            options={[
              { value: "list", label: "Danh sách" },
              { value: "kanban", label: "Kanban" },
              { value: "calendar", label: "Lịch" },
            ]}
          />
          <LaneTabs
            accessibilityLabel="Cột trạng thái"
            activeKey={lane}
            onChange={setLane}
            lanes={[
              { key: "todo", label: "Cần làm", count: 4, status: "todo" },
              { key: "doing", label: "Đang làm", count: 3, status: "doing" },
              { key: "review", label: "Duyệt", count: 1, status: "review" },
              { key: "done", label: "Xong", count: 12, status: "done" },
            ]}
          />
        </Section>

        <Section title="Sheet · ActionSheet · Toast">
          <Row>
            <Button
              title="Mở Sheet"
              variant="secondary"
              fullWidth={false}
              onPress={() => setSheet(true)}
            />
            <Button
              title="Mở ActionSheet"
              variant="secondary"
              fullWidth={false}
              onPress={() => setActions(true)}
            />
            <Button
              title="Hiện Toast"
              variant="secondary"
              fullWidth={false}
              onPress={() =>
                toast.show({
                  message: "Đã lưu thay đổi",
                  action: { label: "Hoàn tác", onPress: () => {} },
                })
              }
            />
          </Row>
        </Section>

        <Section title="Banner">
          <Banner
            tone="offline"
            message="Mất kết nối"
            action={{ label: "Thử lại", onPress: () => {} }}
          />
          <Banner tone="info" message="Có phiên bản mới" />
          <Banner tone="warning" message="Dữ liệu cập nhật lúc 09:41" />
          <Banner tone="danger" message="Không lưu được thay đổi" />
        </Section>

        <Section title="Skeleton">
          <Card>
            <View style={{ padding: theme.spacing[4], gap: theme.spacing[3] }}>
              <Skeleton width="60%" height={18} />
              <Skeleton height={14} />
              <Skeleton width="80%" height={14} />
              <Row>
                <Skeleton width={32} height={32} radius={16} />
                <Skeleton width={120} height={14} />
              </Row>
            </View>
          </Card>
        </Section>

        <Section title="EmptyState · ErrorState">
          <Card>
            <EmptyState
              title="Chưa có công việc nào"
              description="Thêm công việc đầu tiên để bắt đầu."
              action={{ label: "Thêm công việc", onPress: () => {} }}
            />
          </Card>
          <Card>
            <ErrorState
              title="Không tải được dữ liệu"
              description="Kiểm tra kết nối rồi thử lại."
              onRetry={() => {}}
            />
          </Card>
        </Section>
      </ScrollView>

      <Fab
        label="Thêm công việc"
        onPress={() => toast.show({ message: "Thêm công việc" })}
      />

      <Sheet visible={sheet} onClose={() => setSheet(false)} title="Giao cho">
        <ListRow
          title="Nguyễn Văn An"
          leading={<Avatar name="Nguyễn Văn An" />}
          onPress={() => setSheet(false)}
        />
        <ListRow
          title="Lê Thu"
          leading={<Avatar name="Lê Thu" />}
          onPress={() => setSheet(false)}
        />
      </Sheet>
      <ActionSheet
        visible={actions}
        onClose={() => setActions(false)}
        title="Thao tác khác"
        actions={[
          {
            key: "assign",
            label: "Giao cho…",
            icon: "User",
            onPress: () => {},
          },
          {
            key: "due",
            label: "Đổi hạn…",
            icon: "Calendar",
            onPress: () => {},
          },
          {
            key: "delete",
            label: "Xoá",
            icon: "Trash2",
            destructive: true,
            onPress: () => {},
          },
        ]}
      />
    </Screen>
  );
}
