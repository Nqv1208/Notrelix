import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";

import { integrationsCopy } from "../integrations.copy";
import { RepositorySection } from "../repository-section";

function render(boardId: string | null) {
  const onSync = vi.fn().mockResolvedValue(true);
  renderPureUi(
    <RepositorySection
      copy={integrationsCopy("en")}
      state={{
        status: "ready",
        rows: [
          {
            id: "r1",
            repository: "octo/app",
            listening: true,
            boardId,
            syncStopped: false,
            importing: false,
            importedCount: 0,
            importError: null,
            importFinishedAt: null,
          },
        ],
      }}
      busy={false}
      boards={[{ id: "b1", name: "Roadmap" }]}
      onSync={onSync}
      onImport={vi.fn()}
      onLink={vi.fn()}
      onUnlink={vi.fn()}
      onReload={vi.fn()}
    />,
  );
  const select = screen.getByRole<HTMLSelectElement>("combobox", {
    name: "Board that mirrors the issues of octo/app",
  });
  return { select, onSync };
}

describe("the board that mirrors a repository", () => {
  it("is chosen and turned off from the list", () => {
    const { select, onSync } = render(null);
    expect(select.selectedOptions[0]!.textContent).toBe("Off");

    fireEvent.change(select, { target: { value: "b1" } });

    expect(onSync).toHaveBeenCalledWith("r1", "b1");
  });

  it("is never shown as off when the reader cannot see it", () => {
    const { select, onSync } = render("private-board");

    expect(select.selectedOptions[0]!.textContent).toBe(
      "A board you cannot see",
    );
    fireEvent.change(select, { target: { value: "" } });
    expect(onSync).toHaveBeenCalledWith("r1", null);
  });
});
