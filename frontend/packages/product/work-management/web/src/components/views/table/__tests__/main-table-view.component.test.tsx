import { useState, type ReactNode } from "react";
import {
  afterAll,
  afterEach,
  beforeAll,
  describe,
  expect,
  it,
  vi,
} from "vitest";
import { I18nProvider } from "@notrelix/i18n";
import {
  act,
  fireEvent,
  renderPureUi,
  screen,
  waitFor,
  within,
} from "@notrelix/testing";
import type {
  BoardAccess,
  CardDetail,
  FullBoardResponse,
  SavedBoardView,
  ViewConfig,
} from "@notrelix/work-management-core";
import {
  WorkManagementTestScope,
  applyItemStatus,
  defaultTableViewConfig,
  type WorkManagementServices,
} from "@notrelix/work-management-state";
import {
  ERP_STATUS_OPTION_IDS,
  erpBoardScenario,
  erpCommenterAccess,
  erpItemId,
  erpOwnerAccess,
  itemCapabilitiesStub,
} from "@notrelix/work-management-testing";
import { kanbanLaneCatalog } from "../../kanban/kanban-lane.catalog";
import { itemSheetCatalog } from "../../../card-detail/item-sheet.catalog";
import { statusOptionFormCatalog } from "../../../status-option/status-option-form.catalog";
import { BoardHeaderDataContext } from "../../../board-layout/board-header-data-context";
import { mainTableCatalog } from "../main-table.catalog";
import { ARCHIVE_UNDO_MS, MainTableView } from "../main-table-view";

const toast = vi.hoisted(() => ({
  success: vi.fn(),
  error: vi.fn(),
  warning: vi.fn(),
}));
vi.mock("sonner", () => ({ toast }));

beforeAll(() => {
  Element.prototype.scrollIntoView = () => undefined;
  Element.prototype.hasPointerCapture = () => false;
  Element.prototype.releasePointerCapture = () => undefined;
});

afterEach(() => {
  toast.success.mockClear();
  toast.error.mockClear();
  vi.useRealTimers();
});

function detailOf(board: FullBoardResponse, id: string): CardDetail {
  const card = board.groups
    .flatMap((group) => group.cards)
    .find((candidate) => candidate.id === id);
  if (!card) throw new Error(`no card ${id}`);
  return {
    ...card,
    boardTitle: board.board.title,
    watchers: [],
    isWatched: false,
    updates: [],
    files: [],
    activity: [],
  };
}

/** The board with the Person, Due date and Priority fields the cell editors write through. */
function withItemFields(board: FullBoardResponse): FullBoardResponse {
  const base = {
    boardId: board.board.id,
    position: 90,
    isHidden: false,
    isSystemField: true,
  };
  return {
    ...board,
    board: {
      ...board.board,
      members: [
        { userId: "u-quan", name: "Trần Minh Quân", initials: "TQ" },
        ...board.board.members,
      ],
      fieldDefinitions: [
        ...board.board.fieldDefinitions,
        {
          ...base,
          id: "field-person",
          name: "Phụ trách",
          fieldType: "person",
          options: [],
        },
        {
          ...base,
          id: "field-due-date",
          name: "Hạn",
          fieldType: "date",
          options: [],
        },
        {
          ...base,
          id: "field-priority",
          name: "Ưu tiên",
          fieldType: "select",
          options: [
            { id: "p-urgent", label: "Khẩn", color: "red", position: "a" },
          ],
        },
      ],
    },
  } as FullBoardResponse;
}

function fakeServices(access: BoardAccess, itemFields = false) {
  let board = itemFields
    ? withItemFields(erpBoardScenario())
    : erpBoardScenario();
  let saved: SavedBoardView = {
    id: "view-1",
    name: "Table",
    viewMode: "table",
    viewConfig: defaultTableViewConfig,
    isDefault: true,
    visibility: "board",
    createdBy: null,
    version: 1,
  };
  const boards = {
    getFullBoard: vi.fn(async () => board),
    listSavedViews: vi.fn(async () => [saved]),
    updateSavedViewConfig: vi.fn(
      async (_boardId: string, _viewId: string, next: ViewConfig) => {
        saved = { ...saved, viewConfig: next };
      },
    ),
  };
  const cards = {
    getCard: vi.fn(async (id: string) => detailOf(board, id)),
    getCardFiles: vi.fn(async () => []),
    getCardActivity: vi.fn(async () => []),
    updateStatus: vi.fn(async (id: string, optionId: string) => {
      board = applyItemStatus(board, id, optionId) ?? board;
    }),
    createCard: vi.fn(async () => ({ id: "item-new", version: 1 })),
    moveCard: vi.fn(async () => undefined),
    updateFieldValue: vi.fn(async () => undefined),
    updateCard: vi.fn(async () => undefined),
    deleteCard: vi.fn(async () => undefined),
    archiveCard: vi.fn(async (id: string) => {
      board = {
        ...board,
        groups: board.groups.map((group) => ({
          ...group,
          cards: group.cards.filter((item) => item.id !== id),
        })),
      };
    }),
    duplicateCard: vi.fn(async () => undefined),
    // One request for several rows (all or nothing).
    bulkUpdate: vi.fn(
      async (
        _boardId: string,
        itemIds: readonly string[],
        change: { type: string },
      ) => {
        if (change.type === "archive") {
          board = {
            ...board,
            groups: board.groups.map((group) => ({
              ...group,
              cards: group.cards.filter((item) => !itemIds.includes(item.id)),
            })),
          };
        }
        return itemIds.length;
      },
    ),
  };
  const fieldOptions = {
    addOption: vi.fn(
      async (input: {
        fieldId: string;
        name: string;
        color: string;
        category?: string;
      }) => {
        board = {
          ...board,
          board: {
            ...board.board,
            fieldDefinitions: board.board.fieldDefinitions.map((field) =>
              field.id === input.fieldId
                ? {
                    ...field,
                    version: (field.version ?? 1) + 1,
                    options: [
                      ...field.options,
                      {
                        id: `option-${field.options.length + 1}`,
                        label: input.name,
                        color: input.color,
                        position: "zz",
                        ...(input.category
                          ? { category: input.category as "done" }
                          : {}),
                      },
                    ],
                  }
                : field,
            ),
          },
        };
      },
    ),
    updateOption: vi.fn(async () => undefined),
    removeOption: vi.fn(async () => undefined),
    moveOption: vi.fn(async () => undefined),
  };
  const services = {
    boards,
    fieldOptions,
    access: { getBoardAccess: vi.fn(async () => access) },
    cards,
    comments: { getCardUpdates: vi.fn(async () => []) },
    itemCapabilities: itemCapabilitiesStub(),
    // The people directory the table's person editor reads (no grant holders beyond the board members).
    itemExtras: {
      getPeopleDirectory: vi.fn(async () => ({
        people: [],
        teams: [],
        canInvite: false,
      })),
    },
  } as unknown as WorkManagementServices;
  return { services, cards, boards, fieldOptions };
}

function Providers({
  services,
  children,
}: {
  services: WorkManagementServices;
  children: ReactNode;
}) {
  return (
    <WorkManagementTestScope services={services}>
      <I18nProvider
        catalogs={[
          mainTableCatalog,
          kanbanLaneCatalog,
          itemSheetCatalog,
          statusOptionFormCatalog,
        ]}
        initialLocale="vi"
      >
        {children}
      </I18nProvider>
    </WorkManagementTestScope>
  );
}

/** Holds `item`, `filter` and `groupBy` like the route does. */
function RoutedView({
  initialItem,
  initialFilter,
  onItem,
}: {
  initialItem?: string;
  initialFilter?: string;
  onItem?: (id: string | undefined) => void;
}) {
  const [item, setItem] = useState(initialItem);
  const [filter, setFilter] = useState(initialFilter);
  const [groupBy, setGroupBy] = useState<string | undefined>();
  const board = erpBoardScenario().board;
  return (
    <MainTableView
      boardId={board.id}
      workspaceId={board.workspaceId}
      selectedItemId={item}
      onSelectedItemChange={(id) => {
        onItem?.(id);
        setItem(id);
      }}
      filter={filter}
      onFilterChange={setFilter}
      groupBy={groupBy}
      onGroupByChange={setGroupBy}
    />
  );
}

function renderTable(
  access: BoardAccess,
  props: Parameters<typeof RoutedView>[0] = {},
  itemFields = false,
) {
  const fake = fakeServices(access, itemFields);
  const view = renderPureUi(
    <Providers services={fake.services}>
      <RoutedView {...props} />
    </Providers>,
  );
  return { ...view, ...fake };
}

const group = (name: string) => screen.getByRole("rowgroup", { name });
const rowsOf = (name: string) =>
  group(name).querySelectorAll("[data-row-id]").length;
const row = (key: string) =>
  document.querySelector<HTMLElement>(`[data-row-id="${erpItemId(key)}"]`);

async function ready() {
  await screen.findByRole("rowgroup", { name: "Cần làm" });
}

describe("MainTableView on the ERP board", () => {
  it("shows the open items in three groups and counts the hidden ones", async () => {
    renderTable(erpOwnerAccess());
    await ready();
    expect(
      ["Cần làm", "Đang làm", "Chờ duyệt"].map((name) => rowsOf(name)),
    ).toEqual([6, 3, 2]);
    expect(screen.queryByRole("rowgroup", { name: "Hoàn thành" })).toBeNull();
    expect(
      screen.getByText("11 công việc đang hiện · 5 ẩn bởi bộ lọc"),
    ).toBeTruthy();
  });

  it("shows the finished group when Hiện việc đã xong is chosen", async () => {
    renderTable(erpOwnerAccess());
    await ready();
    fireEvent.click(screen.getByRole("button", { name: "Hiện việc đã xong" }));
    expect(rowsOf("Hoàn thành")).toBe(5);
    expect(screen.queryByText("Trạng thái: chưa xong")).toBeNull();
    expect(
      screen.getByText("16 công việc đang hiện · 0 ẩn bởi bộ lọc"),
    ).toBeTruthy();
  });

  it("moves the row to its group when the status changes and writes the status", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    await ready();
    fireEvent.click(
      within(row("ERP-149")!).getByRole("button", {
        name: "Đổi trạng thái của ERP-149",
      }),
    );
    fireEvent.click(screen.getByRole("option", { name: /Đang làm/ }));
    await waitFor(() => expect(rowsOf("Đang làm")).toBe(4));
    expect(rowsOf("Cần làm")).toBe(5);
    expect(cards.updateStatus).toHaveBeenCalledWith(
      erpItemId("ERP-149"),
      ERP_STATUS_OPTION_IDS.doing,
      expect.any(Number),
      expect.objectContaining({ idempotencyKey: expect.any(String) }),
    );
  });

  it("puts the row back and says so when the status write fails", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    cards.updateStatus.mockRejectedValueOnce(new Error("forbidden"));
    await ready();
    fireEvent.click(
      within(row("ERP-149")!).getByRole("button", {
        name: "Đổi trạng thái của ERP-149",
      }),
    );
    fireEvent.click(screen.getByRole("option", { name: /Đang làm/ }));
    await waitFor(() => expect(toast.error).toHaveBeenCalled());
    expect(toast.error.mock.calls[0]?.[0]).toBe(
      "Không đổi được trạng thái của “Viết tài liệu quy trình nhập hoá đơn đầu vào”.",
    );
    await waitFor(() => expect(rowsOf("Cần làm")).toBe(6));
  });

  const lostRace = (by: string | null) =>
    Object.assign(new Error("stale"), {
      status: 412,
      kind: "conflict",
      details: by ? { changedByName: by } : {},
    });

  const inCellNote = () =>
    screen.findByRole("alertdialog", { name: "Xung đột giá trị" });
  const noteClosed = () =>
    waitFor(() =>
      expect(
        screen.queryByRole("alertdialog", { name: "Xung đột giá trị" }),
      ).toBeNull(),
    );
  const pickStatus = async () => {
    await ready();
    fireEvent.click(
      within(row("ERP-149")!).getByRole("button", {
        name: "Đổi trạng thái của ERP-149",
      }),
    );
    fireEvent.click(screen.getByRole("option", { name: /Đang làm/ }));
  };

  it("offers the in-cell choice when a status write lost the race, naming who won and what they set (UC-WM-B33)", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    cards.updateStatus.mockRejectedValueOnce(lostRace("Lê Hoàng Phúc"));
    await pickStatus();
    const choice = await inCellNote();
    expect(choice.textContent).toMatch(
      /^Lê Hoàng Phúc vừa đổi Trạng thái thành Cần làm/,
    );
    expect(choice.textContent).toContain("Giá trị của bạn: Đang làm");
    expect(toast.error).not.toHaveBeenCalled();
    // "Dùng giá trị mới" drops the written status and sends nothing more.
    fireEvent.click(
      within(choice).getByRole("button", { name: /Dùng giá trị mới/ }),
    );
    await noteClosed();
    expect(cards.updateStatus).toHaveBeenCalledTimes(1);
    expect(rowsOf("Cần làm")).toBe(6);
  });

  it("writes the status I chose again on Keep mine, after reading the board", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    cards.updateStatus.mockRejectedValueOnce(lostRace("Lê Hoàng Phúc"));
    await pickStatus();
    const choice = await inCellNote();
    fireEvent.click(
      within(choice).getByRole("button", { name: "Giữ giá trị của tôi" }),
    );
    await waitFor(() => expect(cards.updateStatus).toHaveBeenCalledTimes(2));
    expect(cards.updateStatus.mock.calls[1]?.[1]).toBe(
      ERP_STATUS_OPTION_IDS.doing,
    );
    await waitFor(() => expect(rowsOf("Đang làm")).toBe(4));
  });

  it("says someone changed the item first in the in-cell note when the server names no one", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    cards.updateStatus.mockRejectedValueOnce(lostRace(null));
    await pickStatus();
    const choice = await inCellNote();
    expect(choice.textContent).toMatch(/^Một người khác vừa đổi Trạng thái/);
    expect(toast.error).not.toHaveBeenCalled();
  });

  describe("on a phone (UC-WM-B33, UC-WM-D02)", () => {
    const widthBefore = window.innerWidth;
    beforeAll(() => {
      window.innerWidth = 390;
    });
    afterAll(() => {
      window.innerWidth = widthBefore;
    });

    const tickFirst = async () => {
      fireEvent.click((await screen.findAllByLabelText(/^Đánh dấu xong/))[0]!);
    };
    // The hidden desktop grid holds its own in-cell note; ByRole skips it.
    const sheet = () => screen.findByRole("alertdialog", {}, { timeout: 8000 });

    it("opens a bottom sheet with both values and no toast when a status write lost the race", async () => {
      const { cards } = renderTable(erpOwnerAccess());
      cards.updateStatus.mockRejectedValueOnce(lostRace("Lê Hoàng Phúc"));
      await tickFirst();
      const choice = await sheet();
      expect(choice.textContent).toMatch(
        /^Lê Hoàng Phúc vừa đổi Trạng thái thành /,
      );
      expect(choice.textContent).toContain("Giá trị của bạn: Hoàn thành");
      expect(toast.error).not.toHaveBeenCalled();
      fireEvent.click(
        within(choice).getByRole("button", { name: "Dùng bản mới" }),
      );
      await waitFor(() => expect(screen.queryByRole("alertdialog")).toBeNull());
      expect(cards.updateStatus).toHaveBeenCalledTimes(1);
    }, 20000);

    it("writes the value again on Giữ của bạn", async () => {
      const { cards } = renderTable(erpOwnerAccess());
      cards.updateStatus.mockRejectedValueOnce(lostRace(null));
      await tickFirst();
      const choice = await sheet();
      expect(choice.textContent).toMatch(/^Một người khác vừa đổi/);
      fireEvent.click(
        within(choice).getByRole("button", { name: "Giữ của bạn" }),
      );
      await waitFor(() => expect(cards.updateStatus).toHaveBeenCalledTimes(2));
    }, 20000);
  });

  const renameErp149 = async (title: string) => {
    await ready();
    const cell = within(row("ERP-149")!).getByRole("button", {
      name: /Viết tài liệu quy trình/,
    });
    fireEvent.doubleClick(cell);
    const input = screen.getByRole("textbox", { name: "Sửa tên ERP-149" });
    fireEvent.change(input, { target: { value: title } });
    fireEvent.keyDown(input, { key: "Enter" });
  };

  it("offers the in-cell choice when a rename lost the race, naming who won (UC-WM-B33)", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    cards.updateCard.mockRejectedValueOnce(lostRace("Lê Hoàng Phúc"));
    await renameErp149("Tên của tôi");
    const choice = await screen.findByRole("alertdialog", {
      name: "Xung đột giá trị",
    });
    expect(choice.textContent).toMatch(
      /^Lê Hoàng Phúc vừa đổi Tên công việc thành Viết tài liệu quy trình/,
    );
    expect(choice.textContent).toContain("Giá trị của bạn: Tên của tôi");
    expect(toast.error).not.toHaveBeenCalled();
    // "Dùng giá trị mới" drops the typed title and sends nothing more.
    fireEvent.click(
      within(choice).getByRole("button", { name: /Dùng giá trị mới/ }),
    );
    await waitFor(() =>
      expect(
        screen.queryByRole("alertdialog", { name: "Xung đột giá trị" }),
      ).toBeNull(),
    );
    expect(cards.updateCard).toHaveBeenCalledTimes(1);
  });

  it("keeps the typed title on Keep mine: it writes it again after reading the board", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    cards.updateCard.mockRejectedValueOnce(lostRace("Lê Hoàng Phúc"));
    await renameErp149("Tên của tôi");
    const choice = await screen.findByRole("alertdialog", {
      name: "Xung đột giá trị",
    });
    fireEvent.click(
      within(choice).getByRole("button", { name: "Giữ giá trị của tôi" }),
    );
    await waitFor(() => expect(cards.updateCard).toHaveBeenCalledTimes(2));
    expect(JSON.stringify(cards.updateCard.mock.calls[1])).toContain(
      "Tên của tôi",
    );
  });

  it("tells the person when a rename is refused for another reason, and the old title stays", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    cards.updateCard.mockRejectedValueOnce(new Error("forbidden"));
    await renameErp149("Tên của tôi");
    await waitFor(() => expect(toast.error).toHaveBeenCalled());
    expect(toast.error.mock.calls[0]?.[0]).toBe(
      "Không lưu được thay đổi của “Viết tài liệu quy trình nhập hoá đơn đầu vào”.",
    );
    expect(
      within(row("ERP-149")!).getByRole("button", {
        name: /Viết tài liệu quy trình/,
      }),
    ).toBeTruthy();
  });

  it("tells a refused title (400) under the editor, keeps the typed text and shows no toast", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    cards.updateCard.mockRejectedValueOnce(
      Object.assign(new Error("Value exceeds maximum length of 500."), {
        status: 400,
      }),
    );
    await renameErp149("Tên quá dài");
    const note = await screen.findByRole("alert");
    expect(note.textContent).toMatch(/Tên tối đa 500 ký tự/);
    expect(
      (
        screen.getByRole("textbox", {
          name: "Sửa tên ERP-149",
        }) as HTMLInputElement
      ).value,
    ).toBe("Tên quá dài");
    expect(toast.error).not.toHaveBeenCalled();
  });

  it("offers the in-cell choice when a due date lost the race, naming who won", async () => {
    const { cards } = renderTable(erpOwnerAccess(), {}, true);
    cards.updateCard.mockRejectedValueOnce(lostRace("Lê Hoàng Phúc"));
    await ready();
    fireEvent.click(
      within(row("ERP-149")!).getByRole("button", {
        name: "Đổi hạn của ERP-149",
      }),
    );
    fireEvent.click(screen.getByRole("grid").querySelectorAll("button")[15]!);
    const choice = await screen.findByRole("alertdialog", {
      name: "Xung đột giá trị",
    });
    expect(choice.textContent).toMatch(/^Lê Hoàng Phúc vừa đổi Hạn thành/);
    expect(toast.error).not.toHaveBeenCalled();
  });

  it("offers the in-cell choice when an assignee write lost the race, and Dùng giá trị mới sends nothing more (UC-WM-B33)", async () => {
    const { cards } = renderTable(erpOwnerAccess(), {}, true);
    cards.updateFieldValue.mockRejectedValueOnce(lostRace("Lê Hoàng Phúc"));
    await ready();
    fireEvent.click(
      within(row("ERP-149")!).getByRole("button", {
        name: "Đổi người phụ trách của ERP-149",
      }),
    );
    fireEvent.click(
      screen.getAllByRole("button", { name: /Trần Minh Quân/ })[0]!,
    );
    const choice = await inCellNote();
    expect(choice.textContent).toMatch(
      /^Lê Hoàng Phúc vừa đổi Người phụ trách thành/,
    );
    expect(choice.textContent).toContain("Giá trị của bạn: Trần Minh Quân");
    expect(toast.error).not.toHaveBeenCalled();
    fireEvent.click(
      within(choice).getByRole("button", { name: /Dùng giá trị mới/ }),
    );
    await noteClosed();
    expect(cards.updateFieldValue).toHaveBeenCalledTimes(1);
  });

  it("writes the assignee I chose again on Keep mine (UC-WM-B33)", async () => {
    const { cards } = renderTable(erpOwnerAccess(), {}, true);
    cards.updateFieldValue.mockRejectedValueOnce(lostRace("Lê Hoàng Phúc"));
    await ready();
    fireEvent.click(
      within(row("ERP-149")!).getByRole("button", {
        name: "Đổi người phụ trách của ERP-149",
      }),
    );
    fireEvent.click(
      screen.getAllByRole("button", { name: /Trần Minh Quân/ })[0]!,
    );
    const choice = await inCellNote();
    fireEvent.click(
      within(choice).getByRole("button", { name: "Giữ giá trị của tôi" }),
    );
    await waitFor(() =>
      expect(cards.updateFieldValue).toHaveBeenCalledTimes(2),
    );
    expect(JSON.stringify(cards.updateFieldValue.mock.calls[1])).toContain(
      "u-quan",
    );
  });

  it("offers the in-cell choice when a priority write lost the race, and Dùng giá trị mới sends nothing more (UC-WM-B33)", async () => {
    const { cards } = renderTable(erpOwnerAccess(), {}, true);
    cards.updateFieldValue.mockRejectedValueOnce(lostRace("Lê Hoàng Phúc"));
    await ready();
    fireEvent.keyDown(
      within(row("ERP-149")!).getByRole("button", {
        name: "Đổi ưu tiên của ERP-149",
      }),
      { key: "Enter" },
    );
    fireEvent.click(screen.getAllByRole("menuitem")[0]!);
    const choice = await inCellNote();
    expect(choice.textContent).toMatch(/^Lê Hoàng Phúc vừa đổi Ưu tiên thành/);
    expect(choice.textContent).toContain("Giá trị của bạn: Khẩn");
    expect(toast.error).not.toHaveBeenCalled();
    fireEvent.click(
      within(choice).getByRole("button", { name: /Dùng giá trị mới/ }),
    );
    await noteClosed();
    expect(cards.updateFieldValue).toHaveBeenCalledTimes(1);
  });

  it("writes the priority I chose again on Keep mine (UC-WM-B33)", async () => {
    const { cards } = renderTable(erpOwnerAccess(), {}, true);
    cards.updateFieldValue.mockRejectedValueOnce(lostRace("Lê Hoàng Phúc"));
    await ready();
    fireEvent.keyDown(
      within(row("ERP-149")!).getByRole("button", {
        name: "Đổi ưu tiên của ERP-149",
      }),
      { key: "Enter" },
    );
    fireEvent.click(screen.getAllByRole("menuitem")[0]!);
    const choice = await inCellNote();
    fireEvent.click(
      within(choice).getByRole("button", { name: "Giữ giá trị của tôi" }),
    );
    await waitFor(() =>
      expect(cards.updateFieldValue).toHaveBeenCalledTimes(2),
    );
    expect(JSON.stringify(cards.updateFieldValue.mock.calls[1])).toContain(
      "priority-urgent",
    );
  });

  it("tells the person why an assignee was refused and offers Share to who may grant access", async () => {
    const onOpenShare = vi.fn();
    const fake = fakeServices(erpOwnerAccess(), true);
    fake.cards.updateFieldValue.mockRejectedValue({
      status: 403,
      code: "work-management.assignee.board-not-shared",
    });
    renderPureUi(
      <Providers services={fake.services}>
        <BoardHeaderDataContext.Provider value={{ onOpenShare }}>
          <RoutedView />
        </BoardHeaderDataContext.Provider>
      </Providers>,
    );
    await ready();
    fireEvent.click(
      within(row("ERP-149")!).getByRole("button", {
        name: "Đổi người phụ trách của ERP-149",
      }),
    );
    fireEvent.click(
      screen.getAllByRole("button", { name: /Trần Minh Quân/ })[0]!,
    );
    await waitFor(() => expect(toast.error).toHaveBeenCalledTimes(1));
    expect(toast.error.mock.calls[0]?.[0]).toMatch(
      /^Chưa giao “Viết tài liệu.*người này chưa xem được board\. Hãy chia sẻ board với họ trước\.$/,
    );
    const action = toast.error.mock.calls[0]?.[1]?.action;
    expect(action?.label).toBe("Chia sẻ board");
    action?.onClick();
    expect(onOpenShare).toHaveBeenCalledTimes(1);
  });

  it("gives no Share action when the person cannot grant access, and names a viewer refusal", async () => {
    const { cards } = renderTable(erpOwnerAccess(), {}, true);
    cards.updateFieldValue.mockRejectedValue({
      status: 400,
      ruleCode: "WorkManagement_BoardItem_AssigneeIsViewer",
    });
    await ready();
    fireEvent.click(
      within(row("ERP-149")!).getByRole("button", {
        name: "Đổi người phụ trách của ERP-149",
      }),
    );
    fireEvent.click(
      screen.getAllByRole("button", { name: /Trần Minh Quân/ })[0]!,
    );
    await waitFor(() => expect(toast.error).toHaveBeenCalledTimes(1));
    expect(toast.error.mock.calls[0]?.[0]).toMatch(/người này chỉ xem board/);
    expect(toast.error.mock.calls[0]?.[1]?.action).toBeUndefined();
  });

  // Heavy interaction sequence: many role queries in jsdom exceed the 5 s default on a loaded runner.
  it("archives selected rows after the undo window, not before", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const { cards } = renderTable(erpOwnerAccess());
    await ready();
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-142" }));
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-146" }));
    fireEvent.click(screen.getByRole("button", { name: "Lưu trữ" }));

    // Rows leave the table at once; the write waits for the undo window.
    expect(row("ERP-142")).toBeNull();
    expect(row("ERP-146")).toBeNull();
    expect(rowsOf("Đang làm")).toBe(1);
    expect(screen.getByText("Đã lưu trữ 2 việc")).toBeTruthy();
    expect(cards.bulkUpdate).not.toHaveBeenCalled();

    await act(async () => {
      vi.advanceTimersByTime(ARCHIVE_UNDO_MS + 50);
    });
    // Both rows go in one request.
    await waitFor(() => expect(cards.bulkUpdate).toHaveBeenCalledTimes(1));
    expect(cards.archiveCard).not.toHaveBeenCalled();
    expect(cards.bulkUpdate).toHaveBeenCalledWith(
      expect.any(String),
      [erpItemId("ERP-142"), erpItemId("ERP-146")],
      { type: "archive" },
      // Each item names the version the person saw.
      {
        [erpItemId("ERP-142")]: expect.any(Number),
        [erpItemId("ERP-146")]: expect.any(Number),
      },
      { idempotencyKey: expect.any(String) },
    );
    expect(screen.queryByText("Đã lưu trữ 2 việc")).toBeNull();
  }, 20_000);

  it("brings the rows back and sends nothing when the archive is undone", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const { cards } = renderTable(erpOwnerAccess());
    await ready();
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-142" }));
    fireEvent.click(screen.getByRole("button", { name: "Lưu trữ" }));
    expect(row("ERP-142")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Hoàn tác" }));
    expect(row("ERP-142")).not.toBeNull();
    await act(async () => {
      vi.advanceTimersByTime(ARCHIVE_UNDO_MS + 50);
    });
    expect(cards.archiveCard).not.toHaveBeenCalled();
  });

  it("keeps the picked rows while another row's status change reads the board again", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    await ready();
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-142" }));
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-146" }));
    expect(screen.getByRole("toolbar")).toBeTruthy();
    fireEvent.click(
      within(row("ERP-149")!).getByRole("button", {
        name: "Đổi trạng thái của ERP-149",
      }),
    );
    fireEvent.click(screen.getByRole("option", { name: /Đang làm/ }));
    await waitFor(() => expect(cards.updateStatus).toHaveBeenCalledOnce());
    await waitFor(() => expect(rowsOf("Đang làm")).toBe(4));
    expect(
      (
        screen.getByRole("checkbox", {
          name: "Chọn ERP-142",
        }) as HTMLInputElement
      ).getAttribute("aria-checked") ?? "true",
    ).toBe("true");
    expect(row("ERP-142")!.getAttribute("aria-selected")).toBe("true");
    expect(row("ERP-146")!.getAttribute("aria-selected")).toBe("true");
  });

  it("sets the due date of the selected rows", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    await ready();
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-151" }));
    fireEvent.click(screen.getByRole("button", { name: "Hạn" }));
    fireEvent.change(screen.getByLabelText("Hạn"), {
      target: { value: "2026-11-03" },
    });
    fireEvent.click(screen.getByRole("button", { name: "Áp dụng" }));
    await waitFor(() => expect(cards.bulkUpdate).toHaveBeenCalledOnce());
    expect(cards.updateCard).not.toHaveBeenCalled();
    const [, itemIds, change] = cards.bulkUpdate.mock.calls[0] as unknown as [
      string,
      string[],
      { type: string; dueDate: string },
    ];
    expect(itemIds).toEqual([erpItemId("ERP-151")]);
    expect(change.type).toBe("set-due-date");
    // 17:00 in the workspace's zone (Hanoi), whatever zone the browser is in.
    expect(change.dueDate).toBe("2026-11-03T10:00:00.000Z");
    // The selection is spent once the server took the change.
    await waitFor(() => expect(screen.queryByRole("toolbar")).toBeNull());
  });

  // Heavy interaction sequence: many role queries in jsdom exceed the 5 s default on a loaded runner.
  it("changes the status of several selected rows in one request", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    await ready();
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-151" }));
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-149" }));
    const bar = screen.getByRole("toolbar");
    fireEvent.keyDown(within(bar).getByRole("button", { name: /Trạng thái/ }), {
      key: "Enter",
    });
    fireEvent.click(
      await screen.findByRole("menuitem", { name: /Hoàn thành/ }),
    );
    await waitFor(() => expect(cards.bulkUpdate).toHaveBeenCalledOnce());
    const [, itemIds, change] = cards.bulkUpdate.mock.calls[0] as unknown as [
      string,
      string[],
      { type: string; statusOptionId: string },
    ];
    expect(new Set(itemIds)).toEqual(
      new Set([erpItemId("ERP-151"), erpItemId("ERP-149")]),
    );
    expect(change.type).toBe("set-status");
    // No per-row status write was made.
    expect(cards.updateStatus).not.toHaveBeenCalled();
  }, 20_000);

  it("announces a bulk status change and takes it back when every row held the same status", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    await ready();
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-151" }));
    const bar = screen.getByRole("toolbar");
    fireEvent.keyDown(within(bar).getByRole("button", { name: /Trạng thái/ }), {
      key: "Enter",
    });
    fireEvent.click(
      await screen.findByRole("menuitem", { name: /Hoàn thành/ }),
    );
    const done = await screen.findByText("Đã đổi trạng thái cho 1 việc");
    expect(done.closest("[data-table-bulk-done]")).not.toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Hoàn tác" }));
    await waitFor(() => expect(cards.bulkUpdate).toHaveBeenCalledTimes(2));
    const undo = cards.bulkUpdate.mock.calls[1] as unknown as [
      string,
      string[],
      { type: string; statusOptionId: string },
    ];
    expect(undo[1]).toEqual([erpItemId("ERP-151")]);
    expect(undo[2].type).toBe("set-status");
    expect(undo[2].statusOptionId).not.toBe(ERP_STATUS_OPTION_IDS.done);
  }, 20_000);

  it("says nothing was changed when the batch is refused", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    cards.bulkUpdate.mockRejectedValueOnce(new Error("rejected"));
    await ready();
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-151" }));
    fireEvent.click(screen.getByRole("button", { name: "Hạn" }));
    fireEvent.change(screen.getByLabelText("Hạn"), {
      target: { value: "2026-11-03" },
    });
    fireEvent.click(screen.getByRole("button", { name: "Áp dụng" }));
    const banner = await screen.findByRole("alert");
    expect(banner.textContent).toContain("Không áp dụng được cho việc này");
    expect(banner.textContent).toContain("Chưa có gì bị thay đổi");
    expect(toast.error).not.toHaveBeenCalled();
  });

  // The popover closes on Apply, so a second press is the same pick made again.
  async function applyDueDate() {
    if (!screen.queryByLabelText("Hạn"))
      fireEvent.click(screen.getByRole("button", { name: "Hạn" }));
    fireEvent.change(screen.getByLabelText("Hạn"), {
      target: { value: "2026-11-03" },
    });
    fireEvent.click(screen.getByRole("button", { name: "Áp dụng" }));
  }

  it("keeps one idempotency key when Apply is pressed again after a lost answer", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    cards.bulkUpdate.mockRejectedValueOnce(new Error("network down"));
    await ready();
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-151" }));
    await applyDueDate();
    const banner = await screen.findByRole("alert");
    fireEvent.click(within(banner).getByRole("button", { name: "Thử lại" }));
    await waitFor(() => expect(cards.bulkUpdate).toHaveBeenCalledTimes(2));
    const [first, second] = cards.bulkUpdate.mock.calls.map(
      (call) =>
        call as unknown as [
          string,
          string[],
          unknown,
          unknown,
          { idempotencyKey: string },
        ],
    );
    expect(first?.[4].idempotencyKey).toBeTruthy();
    expect(second?.[4].idempotencyKey).toBe(first?.[4].idempotencyKey);
    // The retry is the same operation: the same versions go with it.
    expect(second?.[3]).toEqual(first?.[3]);
  });

  it("starts a new operation when the server answered the first one", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    cards.bulkUpdate.mockRejectedValueOnce(
      Object.assign(new Error("An item was changed by someone else."), {
        status: 412,
      }),
    );
    await ready();
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-151" }));
    await applyDueDate();
    await screen.findByRole("alert");
    await applyDueDate();
    await waitFor(() => expect(cards.bulkUpdate).toHaveBeenCalledTimes(2));
    const keys = cards.bulkUpdate.mock.calls.map(
      (call) => (call as unknown as unknown[])[4] as { idempotencyKey: string },
    );
    expect(keys[1]?.idempotencyKey).not.toBe(keys[0]?.idempotencyKey);
  });

  it("names the first item the server refuses and keeps the selection", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    cards.bulkUpdate.mockRejectedValueOnce(
      Object.assign(new Error("An item was changed by someone else."), {
        details: { itemId: erpItemId("ERP-151") },
      }),
    );
    await ready();
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-151" }));
    fireEvent.click(screen.getByRole("button", { name: "Hạn" }));
    fireEvent.change(screen.getByLabelText("Hạn"), {
      target: { value: "2026-11-03" },
    });
    fireEvent.click(screen.getByRole("button", { name: "Áp dụng" }));
    const message = (await screen.findByRole("alert")).textContent ?? "";
    expect(message).toContain("chưa có gì bị thay đổi");
    expect(message).toContain("Cấu hình quyền truy cập theo phòng ban");
    // The pick stays so the person can retry or change it.
    expect(screen.getByRole("toolbar")).toBeTruthy();
  });

  it("applies the route filter and says when nothing matches", async () => {
    // The ERP seed dates its low-priority items up to 30/10: judge "overdue" on that day, not on the
    // day the suite runs, or the filter that is meant to match nothing starts matching on 31/10.
    vi.useFakeTimers({
      toFake: ["Date"],
      now: new Date("2026-10-30T05:00:00+07:00"),
    });
    renderTable(erpOwnerAccess(), { initialFilter: "p.low~o" });
    await screen.findByText("Không có việc khớp bộ lọc");
    expect(
      screen.getByText("0 công việc đang hiện · 16 ẩn bởi bộ lọc"),
    ).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Bỏ lọc" }));
    await ready();
    expect(rowsOf("Cần làm")).toBe(6);
  });

  it("sorts by the member's own choice and leaves the shared view untouched", async () => {
    const { boards } = renderTable(erpOwnerAccess());
    await ready();
    // The sort is the member's own view state (a shared view keeps its saved order).
    fireEvent.click(screen.getByRole("button", { name: /^Sắp xếp/ }));
    const dialog = await screen.findByRole("dialog", { name: "Sắp xếp" });
    fireEvent.click(
      within(dialog).getByRole("button", { name: "Thêm cách sắp xếp" }),
    );
    fireEvent.click(
      within(dialog).getByRole("button", { name: "Trường sắp xếp 1" }),
    );
    fireEvent.click(await screen.findByRole("option", { name: /^Ưu tiên/ }));
    await waitFor(() =>
      expect(
        screen
          .getByRole("columnheader", { name: /^Ưu tiên/ })
          .getAttribute("aria-sort"),
      ).toBe("ascending"),
    );
    expect(boards.updateSavedViewConfig).not.toHaveBeenCalled();
  });

  it("moves a sort level down with the arrow keys on its grip", async () => {
    renderTable(erpOwnerAccess());
    await ready();
    fireEvent.click(screen.getByRole("button", { name: /^Sắp xếp/ }));
    const dialog = await screen.findByRole("dialog", { name: "Sắp xếp" });
    const add = within(dialog).getByRole("button", {
      name: "Thêm cách sắp xếp",
    });
    fireEvent.click(add);
    fireEvent.click(add);
    const first = () =>
      within(dialog).getByRole("button", { name: "Trường sắp xếp 1" })
        .textContent;
    const before = first();
    fireEvent.keyDown(
      within(dialog).getByRole("button", { name: "Đổi thứ tự cách sắp xếp 1" }),
      { key: "ArrowDown" },
    );
    await waitFor(() => expect(first()).not.toBe(before));
    expect(
      within(dialog).getByRole("button", { name: "Trường sắp xếp 2" })
        .textContent,
    ).toBe(before);
  });

  it("resizes a column as the member's own state and drops it again on reset", async () => {
    const { boards } = renderTable(erpOwnerAccess());
    await ready();
    const handle = () =>
      screen.getByRole("separator", { name: "Đổi độ rộng cột Tên công việc" });
    const initial = handle().getAttribute("aria-valuenow");
    fireEvent.keyDown(handle(), { key: "ArrowRight", shiftKey: true });
    await waitFor(() =>
      expect(handle().getAttribute("aria-valuenow")).toBe("372"),
    );
    fireEvent.keyDown(handle(), { key: "Home" });
    await waitFor(() =>
      expect(handle().getAttribute("aria-valuenow")).toBe(initial),
    );
    // Widths belong to the member's own view state; the shared view is never written by a resize.
    expect(boards.updateSavedViewConfig).not.toHaveBeenCalled();
  });

  it("adds a status as a new group at the end of the table", async () => {
    const { fieldOptions } = renderTable(erpOwnerAccess());
    await ready();
    expect(screen.getAllByRole("rowgroup")).toHaveLength(3);
    fireEvent.click(screen.getByRole("button", { name: "Thêm trạng thái" }));
    const name = screen.getByRole("textbox", { name: "Tên trạng thái" });
    fireEvent.change(name, { target: { value: "Kiểm thử" } });
    fireEvent.click(screen.getByRole("radio", { name: "Hoàn thành" }));
    fireEvent.submit(name.closest("form")!);
    await waitFor(() =>
      expect(fieldOptions.addOption).toHaveBeenCalledWith(
        expect.objectContaining({
          name: "Kiểm thử",
          category: "done",
          expectedVersion: expect.any(Number),
        }),
        expect.anything(),
      ),
    );
    // The new status is an empty group of the table, after the others.
    await waitFor(() =>
      expect(
        screen
          .getAllByRole("rowgroup")
          .map((g) => g.getAttribute("aria-label")),
      ).toContain("Kiểm thử"),
    );
    expect(
      screen.queryByRole("textbox", { name: "Tên trạng thái" }),
    ).toBeNull();
  });

  it("moves a status group down from its menu and writes the move between its new neighbours", async () => {
    const { fieldOptions } = renderTable(erpOwnerAccess());
    await ready();
    fireEvent.keyDown(
      screen.getByRole("button", { name: "Tuỳ chọn nhóm Đang làm" }),
      { key: "Enter" },
    );
    fireEvent.click(
      screen.getByRole("menuitem", { name: "Chuyển nhóm xuống" }),
    );
    await waitFor(() =>
      expect(fieldOptions.moveOption).toHaveBeenCalledTimes(1),
    );
    const [input] = fieldOptions.moveOption.mock.calls[0] as unknown as [
      {
        optionId: string;
        previousSiblingId: string | null;
        nextSiblingId: string | null;
        expectedVersion: number;
      },
    ];
    expect(input.previousSiblingId).not.toBeNull();
    expect(input.nextSiblingId).not.toBeNull();
    expect(input.expectedVersion).toBeGreaterThan(0);
  });

  // Heavy interaction sequence: many role queries in jsdom exceed the 5 s default on a loaded runner.
  it("deletes a status after asking where its items go and writes that replacement", async () => {
    const { fieldOptions } = renderTable(erpOwnerAccess());
    await ready();
    fireEvent.keyDown(
      screen.getByRole("button", { name: "Tuỳ chọn nhóm Chờ duyệt" }),
      { key: "Enter" },
    );
    fireEvent.click(screen.getByRole("menuitem", { name: "Xoá trạng thái…" }));
    const dialog = await screen.findByRole("alertdialog");
    fireEvent.click(within(dialog).getByRole("radio", { name: "Đang làm" }));
    fireEvent.click(
      within(dialog).getByRole("button", { name: "Chuyển việc và xoá" }),
    );
    await waitFor(() =>
      expect(fieldOptions.removeOption).toHaveBeenCalledTimes(1),
    );
    expect(fieldOptions.removeOption).toHaveBeenCalledWith(
      expect.objectContaining({
        replacementOptionId: expect.any(String),
        expectedVersion: expect.any(Number),
      }),
      expect.anything(),
    );
    await waitFor(() => expect(screen.queryByRole("alertdialog")).toBeNull());
  }, 20_000);

  it("gives a commenter no group menu", async () => {
    renderTable(erpCommenterAccess());
    await ready();
    expect(
      screen.queryByRole("button", { name: "Tuỳ chọn nhóm Đang làm" }),
    ).toBeNull();
  });

  it("gives a commenter no add-status control", async () => {
    renderTable(erpCommenterAccess());
    await ready();
    expect(
      screen.queryByRole("button", { name: "Thêm trạng thái" }),
    ).toBeNull();
  });

  it("opens the item sheet through the route item", async () => {
    const onItem = vi.fn();
    renderTable(erpOwnerAccess(), { onItem });
    await ready();
    fireEvent.click(
      within(row("ERP-142")!).getByRole("button", {
        name: /Chuyển dữ liệu khách hàng/,
      }),
    );
    // An editor's click waits out a possible double click (rename).
    await waitFor(() =>
      expect(onItem).toHaveBeenCalledWith(erpItemId("ERP-142")),
    );
    await screen.findByRole("dialog", {
      name: "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP",
    });
  });

  it("gives a commenter no add, no status edit and no archive", async () => {
    renderTable(erpCommenterAccess());
    await ready();
    await waitFor(() =>
      expect(
        (
          within(row("ERP-142")!).getByRole("button", {
            name: "Đổi trạng thái của ERP-142",
          }) as HTMLButtonElement
        ).disabled,
      ).toBe(true),
    );
    expect(screen.queryByRole("button", { name: /^Thêm vào / })).toBeNull();
    expect(screen.queryByRole("button", { name: "Thêm công việc" })).toBeNull();
    fireEvent.click(screen.getByRole("checkbox", { name: "Chọn ERP-142" }));
    expect(
      (screen.getByRole("button", { name: "Lưu trữ" }) as HTMLButtonElement)
        .disabled,
    ).toBe(true);
  });

  it("adds an item into a group through the status write", async () => {
    const { cards } = renderTable(erpOwnerAccess());
    await ready();
    fireEvent.click(
      screen.getByRole("button", { name: "Thêm công việc vào Đang làm" }),
    );
    const input = screen.getByRole("textbox", {
      name: "Tên việc mới trong Đang làm",
    });
    fireEvent.change(input, { target: { value: "Rà soát quyền kế toán" } });
    fireEvent.submit(input.closest("form")!);
    await waitFor(() =>
      expect(cards.updateStatus).toHaveBeenCalledWith(
        "item-new",
        ERP_STATUS_OPTION_IDS.doing,
        1,
        expect.any(Object),
      ),
    );
    expect(cards.createCard).toHaveBeenCalledWith(
      erpBoardScenario().board.id,
      expect.objectContaining({ title: "Rà soát quyền kế toán" }),
      expect.any(Object),
    );
  });
});
