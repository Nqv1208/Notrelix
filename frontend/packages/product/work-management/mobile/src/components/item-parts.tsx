import React from "react";
import { Pressable, ScrollView, View } from "react-native";
import { Avatar, Icon, Pill, Text, useTheme } from "@notrelix/ui-mobile";
import type { CardActivity, CardUpdate } from "@notrelix/work-management-core";
import type { ItemLinkDto } from "@notrelix/work-management-state";
import { copy } from "../copy";
import type { ItemView } from "../model/item-model";
import { splitMentions } from "../model/mentions";
import {
  activitySentence,
  fileCaption,
  threadTime,
  visibleComments,
} from "../model/thread";
import { PriorityBars, StatusGlyph } from "./glyphs";

function Chip({
  children,
  label,
  onPress,
  tone = "neutral",
}: {
  readonly children: React.ReactNode;
  readonly label: string;
  readonly onPress?: () => void;
  readonly tone?: "neutral" | "danger";
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={label}
      disabled={!onPress}
      onPress={onPress}
      hitSlop={{ top: 6, bottom: 6 }}
      style={({ pressed }) => ({
        minHeight: 36,
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[2],
        paddingHorizontal: theme.spacing[3],
        borderRadius: theme.radius.full,
        borderWidth: theme.borderWidth.control,
        borderColor:
          tone === "danger" ? theme.colors.dangerSoft : theme.colors.lineStrong,
        backgroundColor:
          tone === "danger"
            ? theme.colors.dangerSoft
            : pressed
              ? theme.colors.hover
              : "transparent",
      })}
    >
      {children}
    </Pressable>
  );
}

export interface ItemHeadProps {
  readonly view: ItemView;
  readonly spaceName: string | null;
  readonly onStatus: () => void;
  readonly onAssignee: () => void;
  readonly onDue: () => void;
  readonly locked: boolean;
}

/** Key, title and the status / assignee / due / priority chips. */
export function ItemHead({
  view,
  spaceName,
  onStatus,
  onAssignee,
  onDue,
  locked,
}: ItemHeadProps): React.ReactNode {
  const theme = useTheme();
  const assignee = view.assignees[0];
  const crumb = [view.key, spaceName, view.boardTitle]
    .filter(Boolean)
    .join(" · ");
  return (
    <View style={{ padding: theme.spacing[4], gap: theme.spacing[3] }}>
      <Text variant="metadata" tone="meta" numberOfLines={1}>
        {crumb}
      </Text>
      <Text variant="item-title" accessibilityRole="header">
        {view.title}
      </Text>
      <View
        style={{
          flexDirection: "row",
          flexWrap: "wrap",
          gap: theme.spacing[2],
        }}
      >
        <Chip
          label={`${copy.pickers.statusTitle}: ${view.status?.label ?? ""}`}
          onPress={locked ? undefined : onStatus}
        >
          {view.status ? (
            <StatusGlyph bucket={view.status.bucket} size={16} />
          ) : null}
          <Text variant="label">{view.status?.label ?? "—"}</Text>
          <Icon name="ChevronDown" size={14} tone="meta" />
        </Chip>
        <Chip
          label={`${copy.pickers.assigneeTitle}: ${assignee?.name ?? copy.item.unassigned}`}
          onPress={locked ? undefined : onAssignee}
        >
          {assignee ? <Avatar name={assignee.name} size={24} /> : null}
          <Text variant="label" tone={assignee ? "default" : "muted"}>
            {assignee
              ? view.assignees.length > 1
                ? `${assignee.name} +${view.assignees.length - 1}`
                : assignee.name
              : copy.item.unassigned}
          </Text>
        </Chip>
        <Chip
          label={`${copy.pickers.dueTitle}: ${view.dueText}`}
          tone={view.dueOverdue ? "danger" : "neutral"}
          onPress={locked ? undefined : onDue}
        >
          <Icon
            name="Calendar"
            size={16}
            tone={view.dueOverdue ? "danger" : "muted"}
          />
          <Text variant="label" tone={view.dueOverdue ? "danger" : "default"}>
            {view.dueText}
          </Text>
        </Chip>
        {view.priority ? (
          <Chip label={`Ưu tiên ${copy.priority[view.priority]}`}>
            <PriorityBars priority={view.priority} />
            <Text variant="label">{copy.priority[view.priority]}</Text>
          </Chip>
        ) : null}
      </View>
    </View>
  );
}

export function PropertyRows({
  view,
  expanded,
  onToggle,
}: {
  readonly view: ItemView;
  readonly expanded: boolean;
  readonly onToggle: () => void;
}): React.ReactNode {
  const theme = useTheme();
  const shown = expanded ? view.properties : view.visibleProperties;
  const row = (
    id: string,
    name: string,
    values: readonly string[],
    chips: boolean,
  ) => (
    <View
      key={id}
      accessible
      accessibilityLabel={`${name}: ${values.join(", ") || "—"}`}
      style={{
        minHeight: 48,
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[3],
        paddingHorizontal: theme.spacing[4],
        paddingVertical: theme.spacing[2],
        borderTopWidth: theme.borderWidth.hairline,
        borderTopColor: theme.colors.line,
      }}
    >
      <Text variant="body" tone="muted" style={{ width: 96 }}>
        {name}
      </Text>
      <View
        style={{
          flex: 1,
          flexDirection: "row",
          flexWrap: "wrap",
          gap: theme.spacing[1],
        }}
      >
        {values.length === 0 ? (
          <Text variant="body" tone="meta">
            —
          </Text>
        ) : chips ? (
          values.map((value) => <Pill key={value} label={value} />)
        ) : (
          <Text variant="body">{values.join(", ")}</Text>
        )}
      </View>
    </View>
  );
  return (
    <View>
      {view.labels.length > 0
        ? row("labels", copy.item.labels, view.labels, true)
        : null}
      {shown.map((p) => row(p.id, p.name, p.values, p.values.length > 1))}
      {view.hiddenPropertyCount > 0 ? (
        <Pressable
          accessibilityRole="button"
          accessibilityState={{ expanded }}
          accessibilityLabel={
            expanded
              ? copy.item.showLess
              : copy.item.showMore(view.hiddenPropertyCount)
          }
          onPress={onToggle}
          style={{
            minHeight: theme.sizes.touchTarget,
            justifyContent: "center",
            paddingHorizontal: theme.spacing[4],
            borderTopWidth: theme.borderWidth.hairline,
            borderTopColor: theme.colors.line,
          }}
        >
          <Text variant="label" tone="accent">
            {expanded
              ? copy.item.showLess
              : copy.item.showMore(view.hiddenPropertyCount)}
          </Text>
        </Pressable>
      ) : null}
    </View>
  );
}

export function SectionTitle({
  title,
  count,
}: {
  readonly title: string;
  readonly count?: number;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={{
        flexDirection: "row",
        alignItems: "baseline",
        gap: theme.spacing[2],
        paddingHorizontal: theme.spacing[4],
        paddingTop: theme.spacing[5],
        paddingBottom: theme.spacing[2],
      }}
    >
      <Text variant="section-heading" accessibilityRole="header">
        {title}
      </Text>
      {count ? (
        <Text variant="label" tone="muted">
          {count}
        </Text>
      ) : null}
    </View>
  );
}

export function Attachments({
  files,
}: {
  readonly files: readonly {
    id: string;
    name: string;
    size: number;
    contentType: string;
  }[];
}): React.ReactNode {
  const theme = useTheme();
  if (files.length === 0) return null;
  return (
    <View>
      <SectionTitle title={copy.item.attachments} count={files.length} />
      <ScrollView
        horizontal
        showsHorizontalScrollIndicator={false}
        contentContainerStyle={{
          gap: theme.spacing[2],
          paddingHorizontal: theme.spacing[4],
        }}
      >
        {files.map((file) => (
          <View
            key={file.id}
            accessible
            accessibilityLabel={`${file.name}, ${fileCaption(file)}`}
            style={{
              width: 200,
              padding: theme.spacing[3],
              gap: 2,
              borderRadius: theme.radius.xl,
              borderWidth: theme.borderWidth.hairline,
              borderColor: theme.colors.line,
              backgroundColor: theme.colors.raised,
            }}
          >
            <Text variant="label" numberOfLines={1}>
              {file.name}
            </Text>
            <Text variant="metadata" tone="meta">
              {fileCaption(file)}
            </Text>
          </View>
        ))}
      </ScrollView>
    </View>
  );
}

const RELATION_LABEL: Record<ItemLinkDto["relation"], string> = {
  "blocked-by": "Bị chặn bởi",
  blocks: "Đang chặn",
  related: "Liên quan",
};

export function Links({
  links,
  onOpen,
}: {
  readonly links: readonly ItemLinkDto[];
  readonly onOpen: (itemId: string) => void;
}): React.ReactNode {
  const theme = useTheme();
  if (links.length === 0) return null;
  return (
    <View>
      <SectionTitle title={copy.item.links} count={links.length} />
      {links.map((link) => (
        <Pressable
          key={link.id}
          accessibilityRole="button"
          accessibilityLabel={`${RELATION_LABEL[link.relation]} ${link.item.key ?? ""} ${link.item.title}`}
          onPress={() => onOpen(link.item.id)}
          style={({ pressed }) => ({
            minHeight: 56,
            justifyContent: "center",
            paddingHorizontal: theme.spacing[4],
            backgroundColor: pressed ? theme.colors.hover : "transparent",
          })}
        >
          <Text variant="metadata" tone="meta">
            {[RELATION_LABEL[link.relation], link.item.key]
              .filter(Boolean)
              .join(" · ")}
          </Text>
          <Text variant="body" numberOfLines={1}>
            {link.item.title}
          </Text>
        </Pressable>
      ))}
    </View>
  );
}

export function CommentThread({
  comments,
  memberNames,
  now,
}: {
  readonly comments: readonly CardUpdate[];
  readonly memberNames: readonly string[];
  readonly now: number;
}): React.ReactNode {
  const theme = useTheme();
  const list = visibleComments(comments);
  if (list.length === 0)
    return (
      <Text variant="body" tone="muted" style={{ padding: theme.spacing[4] }}>
        {copy.item.noComments}
      </Text>
    );
  return (
    <View>
      {list.map((comment) => (
        <View
          key={comment.id}
          style={{
            flexDirection: "row",
            gap: theme.spacing[3],
            paddingHorizontal: theme.spacing[4],
            paddingVertical: theme.spacing[2],
            paddingLeft:
              theme.spacing[4] + (comment.parentId ? theme.spacing[6] : 0),
          }}
        >
          <Avatar name={comment.author.name} size={32} />
          <View style={{ flex: 1, gap: 2 }}>
            <View
              style={{
                flexDirection: "row",
                gap: theme.spacing[2],
                alignItems: "baseline",
              }}
            >
              <Text variant="label">{comment.author.name}</Text>
              <Text variant="metadata" tone="meta">
                {threadTime(comment.createdAt, now)}
              </Text>
            </View>
            <Text variant="body" selectable>
              {splitMentions(comment.body, memberNames).map((part, i) => (
                <Text
                  key={i}
                  variant="body"
                  tone={part.mention ? "accent" : "default"}
                >
                  {part.text}
                </Text>
              ))}
            </Text>
          </View>
        </View>
      ))}
    </View>
  );
}

export function HistoryList({
  events,
  now,
}: {
  readonly events: readonly CardActivity[];
  readonly now: number;
}): React.ReactNode {
  const theme = useTheme();
  if (events.length === 0)
    return (
      <Text variant="body" tone="muted" style={{ padding: theme.spacing[4] }}>
        {copy.item.noHistory}
      </Text>
    );
  return (
    <View>
      {events.map((event) => (
        <View
          key={event.id}
          style={{
            paddingHorizontal: theme.spacing[4],
            paddingVertical: theme.spacing[2],
          }}
        >
          <Text variant="dense-body">
            <Text variant="label">{event.actor} </Text>
            {activitySentence(event)}
          </Text>
          <Text variant="metadata" tone="meta">
            {threadTime(event.createdAt, now)}
          </Text>
        </View>
      ))}
    </View>
  );
}
