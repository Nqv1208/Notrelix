import React, { useCallback, useMemo, useRef, useState } from "react";
import {
  Pressable,
  RefreshControl,
  ScrollView,
  View,
  type ScrollViewInstance,
} from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import {
  ActionSheet,
  Icon,
  IconButton,
  Text,
  useTheme,
  type MenuAction,
} from "@notrelix/ui-mobile";
import type { Block, Page, PageComment } from "@notrelix/docs-core";
import { useDocReader } from "../data/use-doc-reader";
import { useDocsHost } from "../host/docs-host";
import {
  breadcrumbLabels,
  buildCommentThreads,
  buildPageTree,
  buildToc,
  isOpenableUrl,
  timeAgoVi,
} from "../model/reader-model";
import { DEFAULT_DOC_LABELS } from "../render/doc-labels";
import { READER_COPY as copy } from "../render/doc-reader-copy";
import { useDocColors } from "../render/doc-theme";
import { CommentsSheet, TocSheet, TreeSheet } from "./doc-reader-sheets";
import {
  MobileDocumentStatusView,
  type MobileDocumentStatus,
} from "./doc-status-view";
import { DocTitle } from "./mobile-document-screen";
import { MobileDocRenderer } from "./mobile-doc-renderer";

/** Three left-aligned lines of different length: the contents glyph of the board. */
function TocGlyph(): React.ReactNode {
  const theme = useTheme();
  const bar = (width: number) => (
    <View
      style={{
        width,
        height: 2,
        borderRadius: 1,
        backgroundColor: theme.colors.text,
      }}
    />
  );
  return (
    <View style={{ gap: 4, alignItems: "flex-start" }}>
      {bar(20)}
      {bar(14)}
      {bar(8)}
    </View>
  );
}

export interface DocReaderViewProps {
  readonly title: string;
  readonly blocks: readonly Block[] | undefined;
  readonly status: MobileDocumentStatus | undefined;
  readonly backLabel: string;
  /** The line above the title (space, then ancestors). */
  readonly crumbs: readonly { id: string | null; label: string }[];
  /** "sửa hôm qua 16:20"; empty when unknown. */
  readonly editedLabel: string;
  readonly comments: {
    readonly state: "loading" | "error" | "ready";
    readonly data: readonly PageComment[];
    readonly people: readonly { id: string; name: string }[];
    readonly retry: () => void;
  };
  readonly tree: {
    readonly pages: readonly Page[];
    readonly loading: boolean;
    readonly failed: boolean;
    readonly retry: () => void;
  };
  readonly pageId: string;
  readonly now: number;
  readonly refreshing: boolean;
  readonly onRefresh: () => void;
  readonly onBack: () => void;
  readonly onOpenPage: (pageId: string) => void;
  readonly onOpenLink: (url: string) => void;
  readonly onOpenOnWeb?: () => void;
  /** The tree sheet opened or closed (the host reads the page list only while it is wanted). */
  readonly onTreeVisible?: (visible: boolean) => void;
}

type Sheetname = "toc" | "comments" | "tree" | "more" | null;

/** The reader of the Doc-Reader board: nav bar, page, floating Bình luận / Mục lục, and the sheets. */
export function DocReaderView(props: DocReaderViewProps): React.ReactNode {
  const theme = useTheme();
  const colors = useDocColors();
  const insets = useSafeAreaInsets();
  const [sheet, setSheet] = useState<Sheetname>(null);
  const scroll = useRef<ScrollViewInstance>(null);
  const headingY = useRef(new Map<string, number>());
  const bodyY = useRef(0);

  const open = (next: Sheetname) => {
    setSheet(next);
    props.onTreeVisible?.(next === "tree");
  };
  const toc = useMemo(
    () => (props.blocks ? buildToc(props.blocks) : []),
    [props.blocks],
  );
  const threads = useMemo(
    () =>
      buildCommentThreads(
        props.comments.data,
        props.comments.people,
        copy.unknownAuthor,
      ),
    [props.comments.data, props.comments.people],
  );
  const rows = useMemo(
    () =>
      buildPageTree(
        props.tree.pages,
        props.pageId,
        DEFAULT_DOC_LABELS.untitled,
      ),
    [props.tree.pages, props.pageId],
  );
  const onHeadingLayout = useCallback((id: string, y: number) => {
    headingY.current.set(id, y);
  }, []);
  const scrollToHeading = (id: string) => {
    const y = headingY.current.get(id);
    if (y !== undefined)
      scroll.current?.scrollTo({ y: bodyY.current + y - 8, animated: true });
  };

  const moreActions: MenuAction[] = [
    {
      key: "tree",
      label: copy.tree,
      icon: "Layers",
      onPress: () => open("tree"),
    },
    ...(props.onOpenOnWeb
      ? [
          {
            key: "web",
            label: copy.openOnWeb,
            icon: "Link" as const,
            onPress: props.onOpenOnWeb,
          },
        ]
      : []),
  ];
  const commentCount = props.comments.data.length;
  const ready = !props.status && props.blocks;

  return (
    <View style={{ flex: 1, backgroundColor: colors.surface }}>
      <View
        style={{
          paddingTop: insets.top,
          backgroundColor: theme.colors.panel,
          borderBottomWidth: theme.borderWidth.hairline,
          borderBottomColor: theme.colors.line,
        }}
      >
        <View
          style={{
            minHeight: theme.sizes.touchTarget,
            flexDirection: "row",
            alignItems: "center",
            justifyContent: "space-between",
            paddingHorizontal: theme.spacing[1],
          }}
        >
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={`${copy.back} ${props.backLabel}`}
            onPress={props.onBack}
            style={{
              minHeight: theme.sizes.touchTarget,
              flexDirection: "row",
              alignItems: "center",
              flexShrink: 1,
              paddingRight: theme.spacing[2],
            }}
          >
            <Icon name="ChevronLeft" size={26} tone="accent" />
            <Text variant="nav" tone="accent" numberOfLines={1}>
              {props.backLabel}
            </Text>
          </Pressable>
          <View style={{ flexDirection: "row" }}>
            <Pressable
              accessibilityRole="button"
              accessibilityLabel={copy.toc}
              onPress={() => open("toc")}
              style={{
                width: theme.sizes.touchTarget,
                height: theme.sizes.touchTarget,
                alignItems: "center",
                justifyContent: "center",
              }}
            >
              <TocGlyph />
            </Pressable>
            <IconButton
              icon="MoreHorizontal"
              accessibilityLabel={copy.more}
              onPress={() => open("more")}
            />
          </View>
        </View>
      </View>

      {props.status || !props.blocks ? (
        <MobileDocumentStatusView
          status={props.status ?? { kind: "loading" }}
          labels={DEFAULT_DOC_LABELS}
        />
      ) : (
        <ScrollView
          ref={scroll}
          style={{ flex: 1 }}
          contentContainerStyle={{
            paddingHorizontal: theme.spacing[5],
            paddingTop: theme.spacing[4],
            paddingBottom: insets.bottom + 96,
          }}
          refreshControl={
            <RefreshControl
              refreshing={props.refreshing}
              onRefresh={props.onRefresh}
              tintColor={theme.colors.accent}
            />
          }
        >
          {props.crumbs.length ? (
            <View
              accessibilityLabel={copy.breadcrumb}
              style={{
                flexDirection: "row",
                flexWrap: "wrap",
                alignItems: "center",
                gap: theme.spacing[1],
              }}
            >
              {props.crumbs.map((crumb, index) => (
                <React.Fragment key={`${crumb.id ?? "x"}-${index}`}>
                  <Text
                    variant="crumb"
                    tone="muted"
                    onPress={
                      crumb.id
                        ? () => props.onOpenPage(crumb.id as string)
                        : undefined
                    }
                    accessibilityRole={crumb.id ? "link" : undefined}
                  >
                    {crumb.label}
                  </Text>
                  <Icon name="ChevronRight" size={12} tone="muted" />
                </React.Fragment>
              ))}
            </View>
          ) : null}
          <DocTitle>{props.title || DEFAULT_DOC_LABELS.untitled}</DocTitle>
          {props.editedLabel ? (
            <Text variant="crumb" tone="muted">
              {props.editedLabel}
            </Text>
          ) : null}
          <View
            style={{ marginTop: theme.spacing[4] }}
            onLayout={(event) => {
              bodyY.current = event.nativeEvent.layout.y;
            }}
          >
            <MobileDocRenderer
              blocks={props.blocks}
              onOpenLink={props.onOpenLink}
              onOpenPage={props.onOpenPage}
              onHeadingLayout={onHeadingLayout}
            />
          </View>
        </ScrollView>
      )}

      {ready ? (
        <View
          pointerEvents="box-none"
          style={{
            position: "absolute",
            left: 0,
            right: 0,
            bottom: insets.bottom + theme.spacing[3],
            alignItems: "center",
          }}
        >
          <View
            style={{
              flexDirection: "row",
              alignItems: "center",
              padding: theme.spacing[1],
              borderRadius: theme.radius.full,
              backgroundColor: theme.colors.raised,
              borderWidth: theme.borderWidth.hairline,
              borderColor: theme.colors.line,
              shadowColor: theme.colors.text,
              shadowOpacity: 0.2,
              shadowRadius: 14,
              shadowOffset: { width: 0, height: 6 },
              elevation: 6,
            }}
          >
            <Pressable
              accessibilityRole="button"
              accessibilityLabel={`${copy.comments} ${commentCount}`}
              onPress={() => open("comments")}
              style={{
                height: 48,
                paddingHorizontal: theme.spacing[4],
                flexDirection: "row",
                alignItems: "center",
                gap: theme.spacing[2],
              }}
            >
              <Icon name="MessageSquare" size={20} tone="default" />
              <Text variant="label">{`${copy.comments} ${commentCount}`}</Text>
            </Pressable>
            <View
              style={{
                width: 1,
                height: 28,
                backgroundColor: theme.colors.line,
              }}
            />
            <Pressable
              accessibilityRole="button"
              accessibilityLabel={copy.toc}
              onPress={() => open("toc")}
              style={{
                height: 48,
                paddingHorizontal: theme.spacing[4],
                flexDirection: "row",
                alignItems: "center",
                gap: theme.spacing[2],
              }}
            >
              <TocGlyph />
              <Text variant="label">{copy.toc}</Text>
            </Pressable>
          </View>
        </View>
      ) : null}

      <TocSheet
        visible={sheet === "toc"}
        entries={toc}
        onClose={() => open(null)}
        onPick={scrollToHeading}
      />
      <CommentsSheet
        visible={sheet === "comments"}
        state={props.comments.state}
        threads={threads}
        now={props.now}
        onRetry={props.comments.retry}
        onClose={() => open(null)}
      />
      <TreeSheet
        visible={sheet === "tree"}
        rows={rows}
        loading={props.tree.loading}
        failed={props.tree.failed}
        onRetry={props.tree.retry}
        onClose={() => open(null)}
        onPick={props.onOpenPage}
      />
      <ActionSheet
        visible={sheet === "more"}
        onClose={() => open(null)}
        actions={moreActions}
      />
    </View>
  );
}

export interface DocReaderScreenProps {
  readonly pageId: string;
  readonly onBack: () => void;
  readonly onOpenPage: (pageId: string) => void;
  readonly onOpenLink: (url: string) => void;
  readonly onOpenOnWeb?: (pageId: string) => void;
  /** The name of the page's space, when the host knows it (the board's back label). */
  readonly resolveSpaceName?: (spaceId: string | null) => string | undefined;
}

/** The reader connected to the API: reads the page, its blocks and comments, and the page tree on demand. */
export function DocReaderScreen({
  pageId,
  onBack,
  onOpenPage,
  onOpenLink,
  onOpenOnWeb,
  resolveSpaceName,
}: DocReaderScreenProps): React.ReactNode {
  const { now } = useDocsHost();
  const [wantTree, setWantTree] = useState(false);
  const reader = useDocReader(pageId, wantTree);
  const page = reader.page;
  const spaceName = page ? resolveSpaceName?.(page.spaceId ?? null) : undefined;
  const crumbs = breadcrumbLabels(spaceName, page?.breadcrumb ?? []);
  const nowMs = now();
  return (
    <DocReaderView
      pageId={pageId}
      title={page?.title ?? ""}
      blocks={reader.blocks}
      status={reader.status}
      backLabel={spaceName ?? copy.back}
      crumbs={crumbs}
      editedLabel={
        page ? `${copy.edited} ${timeAgoVi(page.updatedAt, nowMs)}` : ""
      }
      comments={{
        state: reader.comments.isError
          ? "error"
          : reader.comments.isPending
            ? "loading"
            : "ready",
        data: reader.comments.data ?? [],
        people: page?.people ?? [],
        retry: () => void reader.comments.refetch(),
      }}
      tree={{
        pages: reader.tree.data ?? [],
        loading: reader.tree.isPending && wantTree,
        failed: reader.tree.isError,
        retry: () => void reader.tree.refetch(),
      }}
      now={nowMs}
      refreshing={reader.refreshing}
      onRefresh={reader.refresh}
      onBack={onBack}
      onOpenPage={onOpenPage}
      onOpenLink={(url) => {
        if (isOpenableUrl(url)) onOpenLink(url);
      }}
      onOpenOnWeb={onOpenOnWeb ? () => onOpenOnWeb(pageId) : undefined}
      onTreeVisible={setWantTree}
    />
  );
}
