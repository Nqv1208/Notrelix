import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";
import {
  compareVersions,
  richText,
  type Block,
  type BlockType,
} from "@notrelix/docs-core";

import { docsCopy } from "../../verification/docs-ui-fixtures";
import type { DocVersionView } from "../doc-page-models";
import { DocVersionCompareSurface } from "../doc-version-compare-surface";
import {
  NO_COMPARE,
  pickVersion,
  toggleCompare,
  type VersionsPanelState,
} from "../doc-version-compare-state";
import { DocVersionPanelSurface } from "../doc-versions-surface";

const c = docsCopy.versions.compare;
const person = {
  id: "u1",
  name: "Đỗ Khánh Linh",
  initials: "KL",
  tone: "#9A6A12",
};

function version(
  id: string,
  number: number,
  extra: Partial<DocVersionView> = {},
): DocVersionView {
  return {
    id,
    number,
    kind: "automatic",
    author: person,
    time: "16:40",
    day: "Hôm nay",
    stamp: "16:40 hôm nay",
    tag: "Tự động",
    ...extra,
  } as DocVersionView;
}

const V12 = version("v12", 12, { name: "Gửi kế toán trưởng", kind: "named" });
const V14 = version("v14", 14);
const V15 = version("v15", 15, { current: true });

function block(
  id: string,
  text: string,
  position: number,
  type: BlockType = "paragraph",
): Block {
  return {
    id,
    pageId: "p",
    type,
    content: richText([{ text, marks: [] }]),
    properties: {},
    position,
    parentId: null,
    createdById: "u",
    updatedById: "u",
    createdAt: "",
    updatedAt: "",
  } as Block;
}

const OLDER = {
  title: "Quy trình",
  blocks: [
    block("a", "Phạm vi", 1, "heading_2"),
    block("b", "Đối chiếu bản giấy trong 3 ngày", 2),
    block("c", "Lưu bản giấy 10 năm", 3),
    block("e", "Không đổi một", 4),
    block("f", "Không đổi hai", 5),
  ],
};
const NEWER = {
  title: "Quy trình",
  blocks: [
    block("a", "Phạm vi", 1, "heading_2"),
    block("b", "Đối chiếu bản điện tử trong 2 ngày", 2),
    block("e", "Không đổi một", 4),
    block("f", "Không đổi hai", 5),
    block("d", "Trả hoá đơn sai mã số thuế", 6),
  ],
};

function surface(
  extra: Partial<Parameters<typeof DocVersionCompareSurface>[0]> = {},
) {
  const props = {
    copy: docsCopy,
    older: V12,
    newer: V15,
    status: "ready" as const,
    comparison: compareVersions(OLDER, NEWER),
    changesOnly: false,
    onChangesOnlyChange: vi.fn(),
    onClose: vi.fn(),
    onRetry: vi.fn(),
    ...extra,
  };
  renderPureUi(<DocVersionCompareSurface {...props} />);
  return props;
}

describe("comparing two versions (UC-DCT-J07, artboard Doc-Version-Compare)", () => {
  it("lays the older version left and marks each change with a word, not only a colour", () => {
    surface();
    const table = screen.getByRole("table", {
      name: "So sánh phiên bản 12 với phiên bản 15",
    });
    const heads = within(table).getAllByRole("columnheader");
    expect(heads[0]!.textContent).toContain("Phiên bản 12");
    expect(heads[1]!.textContent).toContain("Hiện tại");
    expect(within(table).getAllByText(c.tagChanged)).toHaveLength(2);
    expect(within(table).getByText(c.tagRemoved)).toBeTruthy();
    expect(within(table).getByText(c.tagAdded)).toBeTruthy();
    expect(within(table).getAllByText(c.missing)).toHaveLength(2);
    // The words that changed inside the block are struck and marked.
    expect(table.querySelector("del")?.textContent).toBe("giấy");
    expect(table.querySelector("ins")?.textContent).toBe("điện tử");
  });

  it("FUI[docs.page.screen:version-compare] sums the changes in the bar and closes from there", () => {
    const props = surface();
    const bar = screen.getAllByRole("status")[0]!;
    expect(bar.textContent).toContain("1 thêm");
    expect(bar.textContent).toContain("1 xoá");
    expect(bar.textContent).toContain("1 sửa");
    expect(bar.textContent).toContain("“Gửi kế toán trưởng”");
    fireEvent.click(screen.getAllByRole("button", { name: c.close })[0]!);
    expect(props.onClose).toHaveBeenCalledTimes(1);
  });

  it("folds unchanged runs with changes only, and a fold opens in place", () => {
    const props = surface({ changesOnly: true });
    const table = screen.getByRole("table");
    // Two runs of two: the title and heading, then the two untouched paragraphs.
    const folds = within(table).getAllByRole("button", {
      name: "Hiện 2 khối không đổi",
    });
    expect(folds).toHaveLength(2);
    const fold = folds[1]!;
    expect(within(table).queryByText("Không đổi một")).toBeNull();
    fireEvent.click(fold);
    // Both columns show the opened run.
    expect(within(table).getAllByText("Không đổi một")).toHaveLength(2);
    fireEvent.click(screen.getAllByRole("switch", { name: c.changesOnly })[0]!);
    expect(props.onChangesOnlyChange).toHaveBeenCalledWith(false);
  });

  it("says when the two versions are the same, without a switch", () => {
    surface({ older: V14, comparison: compareVersions(NEWER, NEWER) });
    expect(screen.getByText(c.sameTitle)).toBeTruthy();
    expect(screen.queryByRole("table")).toBeNull();
    expect(screen.queryByRole("switch")).toBeNull();
  });

  it("names the version that failed and retries it", () => {
    const props = surface({
      status: "error",
      failedNumber: 12,
      comparison: null,
    });
    const alert = screen.getByRole("alert");
    expect(alert.textContent).toContain(c.errorTitle);
    expect(alert.textContent).toContain("phiên bản 12");
    fireEvent.click(within(alert).getByRole("button", { name: c.retry }));
    expect(props.onRetry).toHaveBeenCalledTimes(1);
  });

  it("shows the phone list with the changed words in place", () => {
    surface();
    const list = screen.getByRole("list", {
      name: "Thay đổi từ phiên bản 12 đến phiên bản 15",
    });
    const changed = within(list)
      .getAllByRole("listitem")
      .find(
        (item) =>
          item.getAttribute("data-compare-mark") === "changed" &&
          item.textContent?.includes("giấy"),
      );
    expect(changed?.querySelector("del")?.textContent).toBe("giấy");
    expect(changed?.querySelector("ins")?.textContent).toBe("điện tử");
  });
});

/** The footer's So sánh; the toggle above the list has the same words and a pressed state. */
const startButton = () =>
  screen
    .getAllByRole("button", { name: c.start })
    .find(
      (button) => !button.hasAttribute("aria-pressed"),
    ) as HTMLButtonElement;

describe("picking two versions in the history panel (artboard Doc-Version-Compare-Pick)", () => {
  const panel = (picked: string[]) => {
    const compare = {
      on: true,
      picked,
      onToggle: vi.fn(),
      onPick: vi.fn(),
      onStart: vi.fn(),
      onCancel: vi.fn(),
    };
    renderPureUi(
      <DocVersionPanelSurface
        copy={docsCopy}
        versions={[V15, V14, V12]}
        selectedId={null}
        compare={compare}
      />,
    );
    return compare;
  };

  it("asks for one more after the first pick and keeps Compare off", () => {
    panel(["v12"]);
    expect(
      screen.getByText("Chọn thêm một phiên bản để so sánh với phiên bản 12."),
    ).toBeTruthy();
    expect(screen.getByText("Đã chọn 1/2")).toBeTruthy();
    expect(startButton().disabled).toBe(true);
    expect(
      screen
        .getAllByRole("checkbox")
        .filter((box) => box.getAttribute("aria-checked") === "true"),
    ).toHaveLength(1);
  });

  it("locks the other entries once two are picked and starts the comparison", () => {
    const compare = panel(["v15", "v12"]);
    const locked = screen
      .getAllByRole("checkbox")
      .find((box) => box.getAttribute("aria-disabled") === "true");
    expect(locked?.textContent).toContain("phiên bản 14");
    fireEvent.click(locked!);
    expect(compare.onPick).not.toHaveBeenCalled();
    fireEvent.click(startButton());
    expect(compare.onStart).toHaveBeenCalledTimes(1);
    fireEvent.click(screen.getByRole("button", { name: c.cancel }));
    expect(compare.onCancel).toHaveBeenCalledTimes(1);
  });
});

describe("the compare choice", () => {
  const start: VersionsPanelState = {
    selectedId: "v12",
    namedOnly: false,
    compare: NO_COMPARE,
  };

  it("takes the version on screen as the first pick and shows each lone pick", () => {
    const on = toggleCompare(start);
    expect(on.compare.picked).toEqual(["v12"]);
    const two = pickVersion(on, "v15");
    expect(two.compare.picked).toEqual(["v12", "v15"]);
    expect(two.selectedId).toBeNull();
    expect(pickVersion(two, "v14").compare.picked).toEqual(["v12", "v15"]);
    expect(pickVersion(two, "v12").selectedId).toBe("v15");
  });

  it("leaves the comparison when the picks change, and clears all when turned off", () => {
    const showing: VersionsPanelState = {
      ...start,
      compare: {
        ...NO_COMPARE,
        on: true,
        picked: ["v12", "v15"],
        showing: true,
      },
    };
    expect(pickVersion(showing, "v15").compare.showing).toBe(false);
    expect(toggleCompare(showing)).toMatchObject({
      selectedId: null,
      compare: NO_COMPARE,
    });
  });
});
