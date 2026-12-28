import { describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuTrigger,
} from "@notrelix/ui-web";
import { en, vi as viCopy } from "../item-actions.copy";
import { DuplicateItemDialog } from "../duplicate-item-dialog";
import { ItemActionsMenuItems } from "../item-actions-menu";
import { MoveBoardDialog, type MovePreviewView } from "../move-board-dialog";
import { RemindDialog } from "../remind-dialog";

const noop = () => undefined;

function renderMenu(
  props: Partial<Parameters<typeof ItemActionsMenuItems>[0]> = {},
  copy = en,
) {
  const on = {
    copyLink: vi.fn(),
    openFull: vi.fn(),
    complete: vi.fn(),
    reopen: vi.fn(),
    remind: vi.fn(),
    duplicate: vi.fn(),
    moveBoard: vi.fn(),
    archive: vi.fn(),
    unarchive: vi.fn(),
    remove: vi.fn(),
  };
  render(
    <DropdownMenu open>
      <DropdownMenuTrigger>open</DropdownMenuTrigger>
      <DropdownMenuContent>
        <ItemActionsMenuItems
          copy={copy}
          item={{
            itemId: "i1",
            itemKey: "ERP-142",
            archived: false,
            completed: false,
          }}
          can={{ edit: true, create: true, move: true, remove: true }}
          on={on}
          {...props}
        />
      </DropdownMenuContent>
    </DropdownMenu>,
  );
  return on;
}

describe("ItemActionsMenuItems", () => {
  it("FUI[wm.item-lifecycle:menu] lists every action in one order and runs the one picked", () => {
    const on = renderMenu();
    const names = screen
      .getAllByRole("menuitem")
      .map((item) => item.textContent);
    expect(names.map((name) => name?.replace(/ERP-142/, ""))).toEqual([
      en.copyLink,
      en.openFull,
      en.complete,
      en.remind,
      en.duplicate,
      en.moveBoard,
      en.archive,
      en.delete,
    ]);
    fireEvent.click(screen.getByRole("menuitem", { name: en.duplicate }));
    expect(on.duplicate).toHaveBeenCalledWith("i1");
  });

  it("FUI[wm.watch:menu] draws Follow after complete, flips to Unfollow with the auto-follow rule, and sends the next state", () => {
    const follow = vi.fn();
    renderMenu(
      {
        item: {
          itemId: "i1",
          itemKey: "ERP-142",
          archived: false,
          completed: false,
          following: false,
        },
        on: { complete: noop, remind: noop, follow },
      },
      viCopy,
    );
    const names = screen
      .getAllByRole("menuitem")
      .map((item) => item.querySelector("span > span")?.textContent);
    expect(names).toEqual([viCopy.complete, viCopy.follow, viCopy.remind]);
    const entry = screen.getByRole("menuitem", {
      name: new RegExp(viCopy.follow),
    });
    expect(entry.textContent).toContain(viCopy.followHint);
    fireEvent.click(entry);
    expect(follow).toHaveBeenCalledWith("i1", true);
  });

  it("FUI[wm.watch:menu-on] an item the person follows offers Unfollow and explains who follows on their own", () => {
    const follow = vi.fn();
    renderMenu({
      item: {
        itemId: "i1",
        archived: false,
        completed: false,
        following: true,
      },
      on: { follow },
    });
    const entry = screen.getByRole("menuitem", {
      name: new RegExp(en.unfollow),
    });
    expect(entry.textContent).toContain(en.unfollowHint);
    fireEvent.click(entry);
    expect(follow).toHaveBeenCalledWith("i1", false);
  });

  it("FUI[wm.watch:menu-unknown] leaves Follow out while the following state is not known", () => {
    renderMenu({ on: { follow: vi.fn(), complete: noop } });
    expect(
      screen.queryByRole("menuitem", { name: new RegExp(en.follow) }),
    ).toBeNull();
  });

  it("FUI[wm.item-lifecycle:menu-viewer] keeps a locked entry visible, disabled, with its reason read through aria-describedby", () => {
    renderMenu({
      can: { edit: false, create: false, move: false, remove: false },
    });
    const duplicate = screen.getByRole("menuitem", {
      name: new RegExp(en.duplicate),
    });
    expect(duplicate.getAttribute("aria-disabled")).toBe("true");
    const reason = document.getElementById(
      duplicate.getAttribute("aria-describedby") ?? "",
    );
    expect(reason?.textContent).toBe(en.reasonCreate);
    // a viewer may still copy the link and remind
    expect(
      screen
        .getByRole("menuitem", { name: new RegExp(en.remind) })
        .getAttribute("aria-disabled"),
    ).toBeNull();
  });

  it("FUI[wm.item-lifecycle:menu-states] offers Reopen for a completed item and Unarchive for an archived one, and says why the rest is locked", () => {
    renderMenu({
      item: { itemId: "i1", archived: true, completed: false },
      can: { edit: false, create: false, move: false, remove: false },
    });
    const unarchive = screen.getByRole("menuitem", {
      name: new RegExp(`^${en.unarchive}`),
    });
    expect(unarchive.getAttribute("aria-disabled")).toBe("true");
    expect(unarchive.textContent).toContain(en.reasonEdit);
    expect(screen.queryByRole("menuitem", { name: en.archive })).toBeNull();
    expect(
      screen.getByRole("menuitem", { name: new RegExp(en.moveBoard) })
        .textContent,
    ).toContain(en.reasonUnarchiveFirst);
  });

  it("FUI[wm.item-lifecycle:menu-archived] locks what the server refuses on an archived item until it is unarchived", () => {
    const on = { reopen: vi.fn(), follow: vi.fn(), duplicate: vi.fn() };
    renderMenu({
      item: { itemId: "i1", archived: true, completed: true, following: false },
      on,
    });
    for (const label of [en.reopen, en.follow, en.duplicate]) {
      const entry = screen.getByRole("menuitem", {
        name: new RegExp(`^${label}`),
      });
      expect(entry.getAttribute("aria-disabled")).toBe("true");
      expect(entry.textContent).toContain(en.reasonUnarchiveFirst);
      fireEvent.click(entry);
    }
    for (const handler of Object.values(on))
      expect(handler).not.toHaveBeenCalled();
  });

  it("FUI[wm.watch:menu-archived] lets a follower of an archived item stop following", () => {
    const follow = vi.fn();
    renderMenu({
      item: { itemId: "i1", archived: true, completed: false, following: true },
      on: { follow },
    });
    fireEvent.click(
      screen.getByRole("menuitem", { name: new RegExp(`^${en.unfollow}`) }),
    );
    expect(follow).toHaveBeenCalledWith("i1", false);
  });

  it("FUI[wm.item-lifecycle:menu-unarchive] unarchives an archived item for someone who can edit", () => {
    const on = renderMenu({
      item: { itemId: "i1", archived: true, completed: false },
    });
    fireEvent.click(screen.getByRole("menuitem", { name: en.unarchive }));
    expect(on.unarchive).toHaveBeenCalledWith("i1");
  });

  it("FUI[wm.item-lifecycle:menu-vi] speaks Vietnamese", () => {
    renderMenu({}, viCopy);
    expect(
      screen.getByRole("menuitem", { name: viCopy.moveBoard }),
    ).toBeTruthy();
    expect(viCopy.moveBoard).toBe("Chuyển board…");
  });
});

const boards = [
  { id: "b1", title: "Kế hoạch Q4" },
  { id: "b2", title: "Hỗ trợ khách hàng" },
];

const losing: MovePreviewView = {
  boardTitle: "Kế hoạch Q4",
  group: { title: "Đang chạy", matched: true },
  status: { name: "Đang làm", matched: true },
  losses: [
    "Budget (the other board has no such property)",
    "label Data",
    "assignee Nam",
  ],
};

function renderMove(
  props: Partial<Parameters<typeof MoveBoardDialog>[0]> = {},
) {
  const onConfirm = vi.fn();
  render(
    <MoveBoardDialog
      copy={en}
      title="Fix login"
      itemKey="ERP-142"
      boards={boards}
      open
      preview={null}
      status="idle"
      onPick={noop}
      onCancel={noop}
      onConfirm={onConfirm}
      {...props}
    />,
  );
  return onConfirm;
}

describe("MoveBoardDialog", () => {
  it("FUI[wm.item-lifecycle:move] asks for a board first and says what carries over before it moves", () => {
    const onPick = vi.fn();
    const onConfirm = renderMove({ onPick, preview: losing });
    expect(
      screen
        .getByRole("button", { name: en.moveConfirm })
        .getAttribute("aria-disabled"),
    ).toBe("true");
    expect(screen.getByText(en.movePick)).toBeTruthy();
    fireEvent.click(screen.getByRole("option", { name: "Kế hoạch Q4" }));
    expect(onPick).toHaveBeenCalledWith("b1");
    expect(screen.getAllByText("Loses 3 items").length).toBeGreaterThan(0);
    expect(screen.getByText(/Gets the other board's next key/)).toBeTruthy();
    expect(onConfirm).not.toHaveBeenCalled();
  });

  it("FUI[wm.item-lifecycle:move-ack] needs the tick that names the losses before the button works", () => {
    const onConfirm = renderMove({ preview: losing });
    fireEvent.click(screen.getByRole("option", { name: "Kế hoạch Q4" }));
    const move = screen.getByRole("button", { name: /Move and drop 3/ });
    expect(move.getAttribute("aria-disabled")).toBe("true");
    expect(screen.getByText(en.moveHintAck)).toBeTruthy();
    fireEvent.click(
      screen.getByRole("checkbox", {
        name: "I understand 3 of these will be lost",
      }),
    );
    expect(move.getAttribute("aria-disabled")).toBeNull();
    fireEvent.click(move);
    expect(onConfirm).toHaveBeenCalledWith("b1");
  });

  it("FUI[wm.item-lifecycle:move-clean] moves without a tick when nothing is lost", () => {
    const onConfirm = renderMove({ preview: { ...losing, losses: [] } });
    fireEvent.click(screen.getByRole("option", { name: "Kế hoạch Q4" }));
    fireEvent.click(
      screen.getByRole("button", { name: "Move to Kế hoạch Q4" }),
    );
    expect(onConfirm).toHaveBeenCalledWith("b1");
  });

  it("FUI[wm.item-lifecycle:move-refused] shows a refusal with its way out and no confirm for an archived item", () => {
    const onUnarchive = vi.fn();
    renderMove({ status: "archived", onUnarchive });
    expect(screen.getByRole("alert").textContent).toContain(
      en.moveRefusedArchived,
    );
    fireEvent.click(screen.getByRole("button", { name: en.unarchive }));
    expect(onUnarchive).toHaveBeenCalled();
    expect(screen.queryByRole("button", { name: en.moveConfirm })).toBeNull();
  });

  it("FUI[wm.item-lifecycle:move-dependencies] names the dependency refusal and offers to open the blocking item", () => {
    const onOpenBlocking = vi.fn();
    renderMove({ status: "deps", blockingKey: "ERP-140", onOpenBlocking });
    expect(screen.getByRole("alert").textContent).toContain(
      "ERP-140 is blocking this item",
    );
    fireEvent.click(screen.getByRole("button", { name: "Open ERP-140" }));
    expect(onOpenBlocking).toHaveBeenCalled();
  });

  it("FUI[wm.item-lifecycle:move-busy] offers no Cancel once the request is sent", () => {
    renderMove({ status: "busy", preview: losing });
    expect(screen.queryByRole("button", { name: en.cancel })).toBeNull();
    expect(
      screen
        .getByRole("button", { name: en.moveBusy })
        .getAttribute("aria-disabled"),
    ).toBe("true");
  });

  it("FUI[wm.item-lifecycle:move-empty] says so when no board accepts items", () => {
    renderMove({ boards: [] });
    expect(screen.getByText(en.moveNoBoards)).toBeTruthy();
  });
});

describe("DuplicateItemDialog", () => {
  const renderDup = (
    props: Partial<Parameters<typeof DuplicateItemDialog>[0]> = {},
  ) => {
    const onConfirm = vi.fn();
    render(
      <DuplicateItemDialog
        copy={en}
        defaultName="Fix login (copy)"
        open
        busy={false}
        failed={false}
        onCancel={noop}
        onConfirm={onConfirm}
        {...props}
      />,
    );
    return onConfirm;
  };

  it("FUI[wm.item-lifecycle:duplicate] ticks every copyable part by default and sends the choices", () => {
    const onConfirm = renderDup();
    fireEvent.click(screen.getByRole("checkbox", { name: en.dupLabels }));
    fireEvent.click(screen.getByRole("button", { name: en.dupConfirm }));
    expect(onConfirm).toHaveBeenCalledWith("Fix login (copy)", {
      includeFields: true,
      includeChecklists: true,
      includeSubItems: true,
      includeLabels: false,
      includeAssignees: true,
    });
  });

  it("FUI[wm.item-lifecycle:duplicate-locked] draws files, comments and history as locked rows with the reason", () => {
    renderDup();
    for (const [label, reason] of [
      [en.dupFiles, en.dupFilesLocked],
      [en.dupComments, en.dupNeverCopied],
      [en.dupHistory, en.dupNeverCopied],
    ]) {
      const row = screen.getByRole("checkbox", { name: `${label}. ${reason}` });
      expect(row.getAttribute("aria-disabled")).toBe("true");
      expect(within(row).getByText(reason as string)).toBeTruthy();
    }
  });

  it("FUI[wm.item-lifecycle:duplicate-long] counts the name and blocks one over 500 characters", () => {
    renderDup({ defaultName: "x".repeat(512) });
    expect(screen.getByText("512/500")).toBeTruthy();
    expect(screen.getByRole("alert").textContent).toBe(
      en.dupNameTooLong.replace("{{over}}", "12"),
    );
    expect(
      (screen.getByRole("button", { name: en.dupConfirm }) as HTMLButtonElement)
        .disabled,
    ).toBe(true);
  });

  it("FUI[wm.item-lifecycle:duplicate-failed] says the original is unchanged and offers Try again", () => {
    renderDup({ failed: true });
    expect(screen.getByRole("alert").textContent).toContain(en.dupFailed);
    expect(screen.getByRole("button", { name: en.retry })).toBeTruthy();
  });
});

describe("RemindDialog", () => {
  const renderRemind = (
    props: Partial<Parameters<typeof RemindDialog>[0]> = {},
  ) => {
    const onConfirm = vi.fn();
    render(
      <RemindDialog
        copy={en}
        itemKey="ERP-142"
        recipients={["Ha", "Minh"]}
        state="confirm"
        nextRemindAt={null}
        open
        onCancel={noop}
        onConfirm={onConfirm}
        {...props}
      />,
    );
    return onConfirm;
  };

  it("FUI[wm.item-lifecycle:remind] names who will get the reminder and sends on confirm", () => {
    const onConfirm = renderRemind();
    expect(screen.getByText("Ha, Minh will get a notice")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: en.remindSend }));
    expect(onConfirm).toHaveBeenCalledTimes(1);
  });

  it("FUI[wm.item-lifecycle:remind-limit] says when the next reminder is possible when the server refuses", () => {
    renderRemind({
      state: "tooSoon",
      nextRemindAt: "14:30 on 13/10",
      remindedAt: "14:30 today",
    });
    const note = screen.getByRole("status").textContent;
    expect(note).toContain("14:30 on 13/10");
    expect(note).toContain("14:30 today");
    expect(screen.queryByRole("button", { name: en.remindSend })).toBeNull();
  });

  it("FUI[wm.item-lifecycle:remind-nobody] offers to assign someone when nobody else is in charge", () => {
    const onAssign = vi.fn();
    renderRemind({ recipients: [], state: "nobody", onAssign });
    fireEvent.click(screen.getByRole("button", { name: en.remindAssign }));
    expect(onAssign).toHaveBeenCalled();
  });

  it("FUI[wm.item-lifecycle:remind-error] keeps the dialog open with Try again after a failure", () => {
    renderRemind({ state: "error" });
    expect(screen.getByRole("alert").textContent).toContain(en.remindFailed);
    expect(screen.getByRole("button", { name: en.retry })).toBeTruthy();
  });
});
