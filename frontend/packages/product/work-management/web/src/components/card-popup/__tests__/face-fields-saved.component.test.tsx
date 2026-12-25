import { describe, expect, it } from "vitest";
import {
  act,
  fireEvent,
  renderPureUi,
  screen,
  waitFor,
} from "@notrelix/testing";
import { I18nProvider } from "@notrelix/i18n";
import { BoardViewSelectionProvider } from "@notrelix/work-management-state";
import type { FieldDefinition } from "@notrelix/work-management-core";
import { savedViewServer } from "../../../verification/saved-view-server";
import { FaceFieldsButton } from "../capabilities/face-fields-button";

const field = (id: string, name: string) =>
  ({
    id,
    boardId: "board-erp",
    name,
    fieldType: "text",
    options: [],
    isHidden: false,
    isSystemField: false,
  }) as unknown as FieldDefinition;
const FIELDS = [
  field("cost", "Chi phí"),
  field("size", "Kích thước"),
  field("team", "Đội"),
];

/** Opens "Trường hiển thị trên thẻ" on a Kanban view that shows `cardFieldIds`. */
async function openFace(cardFieldIds: string[]) {
  const server = savedViewServer({ mode: "kanban", config: { cardFieldIds } });
  renderPureUi(
    <I18nProvider catalogs={[]} initialLocale="vi">
      <server.Scope>
        <BoardViewSelectionProvider viewId="view-1" mode="kanban">
          <FaceFieldsButton
            boardId={server.boardId}
            workspaceId={server.workspaceId}
            fields={FIELDS}
            canEdit
          />
        </BoardViewSelectionProvider>
      </server.Scope>
    </I18nProvider>,
  );
  fireEvent.click(screen.getByRole("button"));
  await waitFor(() =>
    expect(screen.getAllByRole("switch", { checked: true })).toHaveLength(
      cardFieldIds.length,
    ),
  );
  return server;
}
const shownNames = () =>
  screen
    .getAllByRole("switch", { checked: true })
    .map((entry) => entry.getAttribute("aria-label"));

describe("the fields shown on the card", () => {
  it("keeps both fields switched on before the list was drawn again", async () => {
    const server = await openFace(["cost"]);
    const size = screen.getByRole("switch", { name: /Kích thước/ });
    const team = screen.getByRole("switch", { name: /Đội/ });
    await act(async () => {
      size.click();
      team.click();
    });
    await waitFor(() =>
      expect(server.config().cardFieldIds).toEqual(["cost", "size", "team"]),
    );
    expect(shownNames()).toHaveLength(3);
  });

  it("keeps a move and a switch made on the same drawing", async () => {
    const server = await openFace(["cost", "size", "team"]);
    const [handle] = screen.getAllByRole("button", { name: /Đổi thứ tự/ });
    const team = screen.getByRole("switch", { name: /Đội/ });
    await act(async () => {
      handle!.dispatchEvent(
        new KeyboardEvent("keydown", { key: "ArrowDown", bubbles: true }),
      );
      team.click();
    });
    await waitFor(() =>
      expect(server.config().cardFieldIds).toEqual(["size", "cost"]),
    );
  });

  it("keeps the second field when saving the first failed", async () => {
    const server = await openFace(["cost"]);
    server.refuseNext();
    const size = screen.getByRole("switch", { name: /Kích thước/ });
    const team = screen.getByRole("switch", { name: /Đội/ });
    await act(async () => {
      size.click();
      team.click();
    });
    await waitFor(() =>
      expect(server.config().cardFieldIds).toEqual(["cost", "team"]),
    );
    await waitFor(() => expect(shownNames()).toHaveLength(2));
  });
});
