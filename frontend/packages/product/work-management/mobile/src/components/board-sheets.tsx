import React from "react";
import { Pressable, View } from "react-native";
import {
  Avatar,
  Banner,
  ErrorState,
  Icon,
  Sheet,
  Skeleton,
  Text,
  useTheme,
} from "@notrelix/ui-mobile";
import type { BoardSharingData } from "@notrelix/work-management-state";
import { copy } from "../copy";
import type { ShareState } from "../data/use-board-sharing";
import type { BoardSortId } from "../model/board-model";

const GROUP_RADIUS = 14;

function Group({ children }: { readonly children: React.ReactNode }) {
  const theme = useTheme();
  return (
    <View
      style={{
        marginHorizontal: theme.spacing[4],
        marginBottom: theme.spacing[3],
        borderRadius: GROUP_RADIUS,
        backgroundColor: theme.colors.subtle,
        overflow: "hidden",
      }}
    >
      {children}
    </View>
  );
}

function SheetRow({
  label,
  hint,
  value,
  onPress,
  trailing,
  chevron = false,
  last = false,
}: {
  readonly label: string;
  readonly hint?: string;
  readonly value?: string;
  readonly onPress?: () => void;
  readonly trailing?: React.ReactNode;
  readonly chevron?: boolean;
  readonly last?: boolean;
}) {
  const theme = useTheme();
  const body = (
    <>
      <View style={{ flex: 1 }}>
        <Text variant="subheading">{label}</Text>
        {hint ? (
          <Text variant="metadata" tone="meta">
            {hint}
          </Text>
        ) : null}
      </View>
      {value ? (
        <Text variant="body" tone="muted">
          {value}
        </Text>
      ) : null}
      {trailing}
      {chevron ? <Icon name="ChevronRight" size={18} tone="meta" /> : null}
    </>
  );
  const style = {
    minHeight: 56,
    flexDirection: "row" as const,
    alignItems: "center" as const,
    gap: theme.spacing[3],
    paddingHorizontal: theme.spacing[4],
    borderBottomWidth: last ? 0 : theme.borderWidth.hairline,
    borderBottomColor: theme.colors.line,
  };
  return onPress ? (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={[label, value, hint].filter(Boolean).join(", ")}
      onPress={onPress}
      style={({ pressed }) => ({
        ...style,
        backgroundColor: pressed ? theme.colors.hover : "transparent",
      })}
    >
      {body}
    </Pressable>
  ) : (
    <View style={style}>{body}</View>
  );
}

/** The switch of Board-Options-Sheet: 51 × 31, the thumb on the right when on. */
function Toggle({
  label,
  value,
  onChange,
}: {
  readonly label: string;
  readonly value: boolean;
  readonly onChange: (value: boolean) => void;
}) {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="switch"
      accessibilityLabel={label}
      accessibilityState={{ checked: value }}
      hitSlop={8}
      onPress={() => onChange(!value)}
      style={{
        width: 51,
        height: 31,
        borderRadius: 16,
        padding: 2,
        justifyContent: "center",
        alignItems: value ? "flex-end" : "flex-start",
        backgroundColor: value ? theme.colors.accent : theme.colors.lineStrong,
      }}
    >
      <View
        style={{
          width: 27,
          height: 27,
          borderRadius: 14,
          backgroundColor: theme.colors.panel,
        }}
      />
    </Pressable>
  );
}

export interface BoardOptionsSheetProps {
  readonly visible: boolean;
  readonly onClose: () => void;
  readonly title: string;
  readonly subtitle: string;
  readonly showDone: boolean;
  readonly onToggleDone: (show: boolean) => void;
  readonly sort: BoardSortId;
  readonly onNextSort: () => void;
  readonly memberCount: number;
  readonly onCopyLink?: () => void;
  readonly onShare: () => void;
  readonly onMembers: () => void;
  /** Present when the host can open the web app. */
  readonly onOpenSettings?: () => void;
  readonly onOpenAutomation?: () => void;
}

/** Board-Options-Sheet: view switches, copy link, share, members, and the setup that stays on the web. */
export function BoardOptionsSheet(p: BoardOptionsSheetProps): React.ReactNode {
  const theme = useTheme();
  return (
    <Sheet
      visible={p.visible}
      onClose={p.onClose}
      closeLabel={copy.board.optionsSheet.close}
    >
      <View
        style={{
          paddingHorizontal: theme.spacing[4],
          paddingBottom: theme.spacing[3],
        }}
      >
        <Text variant="sheet-title" accessibilityRole="header">
          {p.title}
        </Text>
        <Text variant="metadata" tone="muted">
          {p.subtitle}
        </Text>
      </View>
      <Group>
        <SheetRow
          label={copy.board.optionsSheet.showDone}
          trailing={
            <Toggle
              label={copy.board.optionsSheet.showDone}
              value={p.showDone}
              onChange={p.onToggleDone}
            />
          }
        />
        <SheetRow
          label={copy.board.optionsSheet.sort}
          value={copy.board.optionsSheet.sorts[p.sort]}
          onPress={p.onNextSort}
          chevron
          last
        />
      </Group>
      <Group>
        {p.onCopyLink ? (
          <SheetRow
            label={copy.board.optionsSheet.copyLink}
            onPress={() => {
              p.onClose();
              p.onCopyLink?.();
            }}
          />
        ) : null}
        <SheetRow
          label={copy.board.optionsSheet.share}
          onPress={() => {
            p.onClose();
            p.onShare();
          }}
        />
        <SheetRow
          label={copy.board.optionsSheet.members}
          value={String(p.memberCount)}
          onPress={() => {
            p.onClose();
            p.onMembers();
          }}
          chevron
          last
        />
      </Group>
      {p.onOpenSettings || p.onOpenAutomation ? (
        <Group>
          {p.onOpenSettings ? (
            <SheetRow
              label={copy.board.optionsSheet.settings}
              hint={copy.board.optionsSheet.onWeb}
              onPress={() => {
                p.onClose();
                p.onOpenSettings?.();
              }}
              chevron
              last={!p.onOpenAutomation}
            />
          ) : null}
          {p.onOpenAutomation ? (
            <SheetRow
              label={copy.board.optionsSheet.automation}
              hint={copy.board.optionsSheet.onWeb}
              onPress={() => {
                p.onClose();
                p.onOpenAutomation?.();
              }}
              chevron
              last
            />
          ) : null}
        </Group>
      ) : null}
    </Sheet>
  );
}

function PersonRow({
  name,
  note,
  value,
}: {
  readonly name: string;
  readonly note?: string;
  readonly value: string;
}) {
  const theme = useTheme();
  return (
    <View
      accessible
      accessibilityLabel={[name, note, value].filter(Boolean).join(", ")}
      style={{
        minHeight: 56,
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[3],
        paddingHorizontal: theme.spacing[4],
      }}
    >
      <Avatar name={name} size={40} />
      <View style={{ flex: 1 }}>
        <Text variant="subheading" numberOfLines={1}>
          {name}
        </Text>
        {note ? (
          <Text variant="metadata" tone="meta">
            {note}
          </Text>
        ) : null}
      </View>
      <Text variant="body" tone="muted">
        {value}
      </Text>
    </View>
  );
}

export interface BoardMembersSheetProps {
  readonly visible: boolean;
  readonly onClose: () => void;
  readonly members: readonly { userId: string; name: string; role: string }[];
}

const ROLE_LABEL: Record<string, string> = copy.board.members.roles;

/** The people who are members of the board (a read; adding or removing is on the web). */
export function BoardMembersSheet({
  visible,
  onClose,
  members,
}: BoardMembersSheetProps): React.ReactNode {
  const theme = useTheme();
  return (
    <Sheet
      visible={visible}
      onClose={onClose}
      title={`${copy.board.members.title} · ${members.length}`}
    >
      {members.length === 0 ? (
        <Text variant="body" tone="muted" style={{ padding: theme.spacing[4] }}>
          {copy.board.members.empty}
        </Text>
      ) : (
        members.map((m) => (
          <PersonRow
            key={m.userId}
            name={m.name}
            value={ROLE_LABEL[m.role] ?? m.role}
          />
        ))
      )}
    </Sheet>
  );
}

export interface BoardShareSheetProps {
  readonly visible: boolean;
  readonly onClose: () => void;
  readonly state: ShareState;
  readonly data: BoardSharingData | undefined;
  readonly onRetry: () => void;
  /** Present when the host can open the web app. */
  readonly onManage?: () => void;
}

function visibilityLine(data: BoardSharingData): string {
  if (data.visibility.toLowerCase() === "private")
    return copy.board.share.privateLine;
  return data.spaceName
    ? copy.board.share.spaceLine(data.spaceName)
    : copy.board.share.workspaceLine;
}

/** Final-Share, read only: who can open the board and at what level. Changing it is on the web. */
export function BoardShareSheet({
  visible,
  onClose,
  state,
  data,
  onRetry,
  onManage,
}: BoardShareSheetProps): React.ReactNode {
  const theme = useTheme();
  let body: React.ReactNode;
  if (state === "loading")
    body = (
      <View
        accessibilityRole="progressbar"
        accessibilityLabel="Đang tải"
        style={{ padding: theme.spacing[4], gap: theme.spacing[4] }}
      >
        {[0, 1, 2].map((i) => (
          <View key={i} style={{ flexDirection: "row", gap: theme.spacing[3] }}>
            <Skeleton width={40} height={40} radius={20} />
            <View style={{ flex: 1, gap: theme.spacing[2] }}>
              <Skeleton width="55%" height={16} />
              <Skeleton width="30%" height={12} />
            </View>
          </View>
        ))}
      </View>
    );
  else if (state === "error")
    body = (
      <ErrorState
        title={copy.board.share.errorTitle}
        description={copy.common.errorHint}
        onRetry={onRetry}
        retryLabel={copy.common.retry}
      />
    );
  else if (state === "no-access")
    body = (
      <View style={{ padding: theme.spacing[4], gap: theme.spacing[2] }}>
        <Text variant="subheading">{copy.board.share.forbiddenTitle}</Text>
        <Text variant="body" tone="muted">
          {copy.board.share.forbiddenHint}
        </Text>
      </View>
    );
  else if (data)
    body = (
      <>
        <Banner tone="info" message={visibilityLine(data)} />
        <Text
          variant="label"
          tone="muted"
          style={{ padding: theme.spacing[4], paddingBottom: theme.spacing[1] }}
        >
          {[
            copy.board.share.people(data.peopleCount),
            data.guestCount > 0
              ? copy.board.share.guests(data.guestCount)
              : null,
          ]
            .filter(Boolean)
            .join(" · ")}
        </Text>
        {data.entries.length === 0 ? (
          <Text
            variant="body"
            tone="muted"
            style={{ padding: theme.spacing[4] }}
          >
            {copy.board.share.noEntries}
          </Text>
        ) : (
          data.entries.map((entry) => (
            <PersonRow
              key={`${entry.kind}-${entry.id}`}
              name={entry.name}
              note={
                entry.you
                  ? copy.board.share.you
                  : entry.kind === "guest"
                    ? copy.board.share.guest
                    : entry.kind === "team"
                      ? copy.board.share.team
                      : undefined
              }
              value={copy.board.share.levels[entry.level]}
            />
          ))
        )}
        {onManage ? (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={copy.board.share.manageOnWeb}
            onPress={() => {
              onClose();
              onManage();
            }}
            style={{
              minHeight: 56,
              justifyContent: "center",
              paddingHorizontal: theme.spacing[4],
            }}
          >
            <Text variant="label" tone="accent">
              {copy.board.share.manageOnWeb}
            </Text>
          </Pressable>
        ) : null}
      </>
    );
  return (
    <Sheet visible={visible} onClose={onClose} title={copy.board.share.title}>
      {body}
    </Sheet>
  );
}
