import React, { useMemo, type ReactNode } from "react";
import { View, Text, StyleSheet } from "react-native";
import {
  plainTextOfRuns,
  type Block,
  type Run,
  type TableData,
} from "@notrelix/docs-core";
import { buildDocTree, type DocNode } from "../render/doc-tree";
import {
  blockLayoutOf,
  layoutTable,
  type BlockLayout,
} from "../render/doc-layout";
import { DEFAULT_DOC_LABELS, type MobileDocLabels } from "../render/doc-labels";
import { fontFamilyFor } from "@notrelix/ui-mobile";
import { useDocColors, type DocColors } from "../render/doc-theme";
import { MobileRichText } from "./mobile-rich-text";

export interface MobileDocRendererProps {
  readonly blocks: readonly Block[];
  readonly labels?: Partial<MobileDocLabels>;
  readonly onOpenLink?: (href: string) => void;
  readonly onOpenPage?: (pageId: string) => void;
  readonly onOpenMember?: (userId: string) => void;
  /**
   * Draws an image or file block. The package has no attachment loader; the
   * host supplies one (it knows the session). Without it the block shows a
   * placeholder with its alt text and caption.
   */
  readonly renderAttachment?: (block: Block) => ReactNode;
  /** A heading was laid out at `y` inside the page (the table of contents scrolls to it). */
  readonly onHeadingLayout?: (blockId: string, y: number) => void;
}

interface Env {
  readonly labels: MobileDocLabels;
  readonly links: Pick<
    MobileDocRendererProps,
    "onOpenLink" | "onOpenPage" | "onOpenMember"
  >;
  readonly renderAttachment: MobileDocRendererProps["renderAttachment"];
  readonly onHeadingLayout: MobileDocRendererProps["onHeadingLayout"];
  /** Alignment and line spacing of the block being drawn. */
  readonly layout?: BlockLayout | null;
  readonly colors: DocColors;
  readonly styles: Styles;
}

/** A page's blocks drawn read-only with native views only. */
export function MobileDocRenderer({
  blocks,
  labels,
  onOpenLink,
  onOpenPage,
  onOpenMember,
  renderAttachment,
  onHeadingLayout,
}: MobileDocRendererProps): React.ReactNode {
  const colors = useDocColors();
  const styles = useMemo(() => makeStyles(colors), [colors]);
  const env: Env = {
    labels: { ...DEFAULT_DOC_LABELS, ...labels },
    links: { onOpenLink, onOpenPage, onOpenMember },
    renderAttachment,
    onHeadingLayout,
    colors,
    styles,
  };
  return (
    <View style={styles.page}>{renderNodes(buildDocTree(blocks), env)}</View>
  );
}

function renderNodes(nodes: readonly DocNode[], env: Env): ReactNode[] {
  return nodes.map((node) => (
    <BlockView key={node.block.id} node={node} env={env} />
  ));
}

function Runs({
  runs,
  env,
  style,
}: {
  runs: readonly Run[];
  env: Env;
  style?: object;
}): React.ReactNode {
  return (
    <MobileRichText
      runs={runs}
      style={style}
      layout={env.layout}
      {...env.links}
    />
  );
}

function Nested({ node, env }: { node: DocNode; env: Env }): React.ReactNode {
  const { styles } = env;
  return node.children.length ? (
    <View style={styles.nested}>
      {renderNodes(node.children, { ...env, layout: null })}
    </View>
  ) : null;
}

/** One block, inset by its indent; its alignment and line spacing reach its text. */
function BlockView({
  node,
  env,
}: {
  node: DocNode;
  env: Env;
}): React.ReactNode {
  const layout = blockLayoutOf(node.block);
  const body = <BlockBody node={node} env={{ ...env, layout }} />;
  return layout?.inset ? (
    <View style={{ marginLeft: layout.inset }}>{body}</View>
  ) : (
    body
  );
}

function BlockBody({
  node,
  env,
}: {
  node: DocNode;
  env: Env;
}): React.ReactNode {
  const { block, runs } = node;
  const { styles } = env;
  switch (block.type) {
    case "heading_1":
    case "heading_2":
    case "heading_3": {
      const level =
        block.type === "heading_1" ? 1 : block.type === "heading_2" ? 2 : 3;
      return (
        <View
          style={[styles.block, styles.heading]}
          accessibilityRole="header"
          onLayout={(event) =>
            env.onHeadingLayout?.(block.id, event.nativeEvent.layout.y)
          }
        >
          <Runs runs={runs} env={env} style={HEADINGS[level]} />
          <Nested node={node} env={env} />
        </View>
      );
    }
    case "bulleted_list":
    case "numbered_list":
      return (
        <View style={styles.block}>
          <View style={styles.row}>
            <Text style={styles.marker}>
              {block.type === "numbered_list" ? `${node.ordinal ?? 1}.` : "•"}
            </Text>
            <View style={styles.fill}>
              <Runs runs={runs} env={env} />
            </View>
          </View>
          <Nested node={node} env={env} />
        </View>
      );
    case "todo": {
      const checked = block.properties.checked === true;
      return (
        <View style={styles.block}>
          <View
            style={styles.row}
            accessible
            accessibilityRole="checkbox"
            accessibilityState={{ checked }}
            accessibilityLabel={checked ? env.labels.done : env.labels.notDone}
          >
            <Text style={styles.marker}>{checked ? "☑" : "☐"}</Text>
            <View style={styles.fill}>
              <Runs
                runs={runs}
                env={env}
                style={checked ? styles.done : undefined}
              />
            </View>
          </View>
          <Nested node={node} env={env} />
        </View>
      );
    }
    case "quote":
      return (
        <View style={[styles.block, styles.quote]}>
          <Runs runs={runs} env={env} style={styles.quoteText} />
          <Nested node={node} env={env} />
        </View>
      );
    case "callout": {
      const tone = block.properties.tone ?? "neutral";
      return (
        <View
          style={[
            styles.block,
            styles.callout,
            { backgroundColor: env.colors.callouts[tone] },
          ]}
        >
          {block.properties.icon ? (
            <Text style={styles.marker}>{block.properties.icon}</Text>
          ) : null}
          <View style={styles.fill}>
            <Runs runs={runs} env={env} style={styles.calloutText} />
            <Nested node={node} env={env} />
          </View>
        </View>
      );
    }
    case "code":
      return (
        <View style={[styles.block, styles.codeBlock]}>
          <Text style={styles.codeText}>{plainTextOfRuns(runs)}</Text>
        </View>
      );
    case "divider":
      return <View style={styles.divider} />;
    case "toggle":
      // Read-only: the content is always shown, never hidden behind a tap.
      return (
        <View style={styles.block}>
          <View style={styles.row}>
            <Text style={styles.marker}>▾</Text>
            <View style={styles.fill}>
              <Runs runs={runs} env={env} />
            </View>
          </View>
          <Nested node={node} env={env} />
        </View>
      );
    case "table":
      return block.properties.table ? (
        <TableView table={block.properties.table} env={env} />
      ) : null;
    case "image":
    case "video":
    case "file":
      return <AttachmentView node={node} env={env} />;
    case "unsupported":
      // A type this client does not know: a read-only note, never drawn as text.
      return (
        <View style={[styles.block, styles.reference]}>
          <Text style={styles.referenceText}>{env.labels.unsupported}</Text>
        </View>
      );
    case "page_reference":
      return (
        <View style={[styles.block, styles.reference]}>
          <Text
            style={styles.referenceText}
            accessibilityRole="button"
            onPress={() =>
              block.properties.linkedPageId
                ? env.links.onOpenPage?.(block.properties.linkedPageId)
                : undefined
            }
          >
            {env.labels.page}
          </Text>
        </View>
      );
    case "board_reference":
      return (
        <View style={[styles.block, styles.reference]}>
          <Text style={styles.referenceText}>
            {block.properties.title || env.labels.board}
          </Text>
        </View>
      );
    case "paragraph":
    default:
      return runs.length || node.children.length ? (
        <View style={styles.block}>
          <Runs runs={runs} env={env} />
          <Nested node={node} env={env} />
        </View>
      ) : (
        <View style={styles.spacer} />
      );
  }
}

function TableView({
  table,
  env,
}: {
  table: TableData;
  env: Env;
}): React.ReactNode {
  const { styles, colors } = env;
  return (
    <View style={[styles.block, styles.table]}>
      {layoutTable(table).map((row, rowIndex) => (
        <View key={rowIndex} style={styles.tableRow}>
          {row.map((slot, slotIndex) =>
            slot.kind === "covered" ? (
              // The rest of a cell merged from a row above: keeps the columns aligned.
              <View key={slotIndex} style={styles.tableCovered} />
            ) : (
              <View
                key={slotIndex}
                style={[
                  styles.tableCell,
                  { flex: slot.colSpan },
                  slot.cell.bg && slot.cell.bg !== "none"
                    ? { backgroundColor: colors.highlights[slot.cell.bg] }
                    : null,
                ]}
              >
                <Runs
                  runs={slot.cell.runs}
                  env={{ ...env, layout: null }}
                  style={
                    table.headerRow && rowIndex === 0
                      ? styles.tableHead
                      : styles.tableText
                  }
                />
              </View>
            ),
          )}
        </View>
      ))}
    </View>
  );
}

function AttachmentView({
  node,
  env,
}: {
  node: DocNode;
  env: Env;
}): React.ReactNode {
  const { block } = node;
  const { styles } = env;
  const custom = env.renderAttachment?.(block);
  if (custom) return <View style={styles.block}>{custom}</View>;
  const kindLabel =
    block.type === "image"
      ? env.labels.image
      : block.type === "video"
        ? env.labels.video
        : env.labels.file;
  const caption = block.properties.captionRuns ?? [];
  const description = block.properties.alt || block.properties.caption || "";
  return (
    <View
      style={[styles.block, styles.attachment]}
      accessible
      accessibilityLabel={description || kindLabel}
    >
      <Text style={styles.referenceText}>{kindLabel}</Text>
      {caption.length ? (
        <Runs runs={caption} env={env} style={styles.caption} />
      ) : description ? (
        <Text style={styles.caption}>{description}</Text>
      ) : null}
    </View>
  );
}

const HEADINGS: Record<number, object> = {
  1: {
    fontSize: 24,
    lineHeight: 32,
    fontWeight: "700",
    fontFamily: fontFamilyFor("sans", "700"),
  },
  2: {
    fontSize: 22,
    lineHeight: 30,
    fontWeight: "700",
    fontFamily: fontFamilyFor("sans", "700"),
  },
  3: {
    fontSize: 19,
    lineHeight: 26,
    fontWeight: "600",
    fontFamily: fontFamilyFor("sans", "600"),
  },
};

const makeStyles = (colors: DocColors) =>
  StyleSheet.create({
    page: { paddingVertical: 8 },
    block: { marginVertical: 4 },
    heading: { marginTop: 24, marginBottom: 6 },
    spacer: { height: 12 },
    row: { flexDirection: "row", alignItems: "flex-start" },
    fill: { flex: 1 },
    nested: { marginLeft: 20 },
    marker: { width: 24, fontSize: 17, lineHeight: 27, color: colors.muted },
    done: { color: colors.muted, textDecorationLine: "line-through" },
    quote: {
      borderLeftWidth: 3,
      borderLeftColor: colors.line,
      paddingLeft: 12,
    },
    quoteText: { color: colors.muted, fontStyle: "italic" },
    callout: {
      flexDirection: "row",
      padding: 14,
      borderRadius: 12,
      marginTop: 14,
    },
    calloutText: { fontSize: 15, lineHeight: 22 },
    codeBlock: {
      padding: 12,
      borderRadius: 8,
      backgroundColor: colors.codeBackground,
    },
    codeText: {
      fontFamily: fontFamilyFor("mono", "400"),
      fontSize: 14,
      lineHeight: 20,
      color: colors.text,
    },
    divider: {
      height: 1,
      marginVertical: 12,
      backgroundColor: colors.line,
    },
    table: { borderWidth: 1, borderColor: colors.line },
    tableRow: { flexDirection: "row" },
    tableCell: {
      flex: 1,
      padding: 8,
      borderWidth: 0.5,
      borderColor: colors.line,
    },
    tableCovered: {
      flex: 1,
      borderWidth: 0.5,
      borderColor: colors.line,
    },
    tableHead: { fontSize: 14, lineHeight: 20, fontWeight: "700" },
    tableText: { fontSize: 14, lineHeight: 20 },
    reference: {
      padding: 12,
      borderRadius: 8,
      borderWidth: 1,
      borderColor: colors.line,
    },
    referenceText: { fontSize: 14, color: colors.link },
    attachment: {
      padding: 12,
      borderRadius: 8,
      borderWidth: 1,
      borderColor: colors.line,
      backgroundColor: colors.codeBackground,
    },
    caption: {
      marginTop: 4,
      fontSize: 13,
      lineHeight: 18,
      color: colors.muted,
    },
  });

type Styles = ReturnType<typeof makeStyles>;
