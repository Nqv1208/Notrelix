import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";
import { REPORTS_FIXTURE_COPY as copy } from "../../../verification/workspace-reports-fixtures";
import { ReportAddDashboardWidgetDialog } from "../report-dialogs";
import type {
  ReportCatalogMetric,
  ReportWidgetOptionsDto,
} from "../reports-models";

const metric = (id: string, meaning: string): ReportCatalogMetric => ({
  id,
  version: 1,
  name: id,
  meaning,
  unit: "count",
  freshness: "Live",
});

const options = (catalog: readonly ReportCatalogMetric[]) =>
  ({
    status: "ready",
    data: {
      boards: [],
      spaces: [],
      metrics: [],
      filters: [],
      catalog,
    } satisfies ReportWidgetOptionsDto,
  }) as const;

function dialog(
  state: Parameters<typeof ReportAddDashboardWidgetDialog>[0]["options"],
  onAdd = vi.fn(),
) {
  renderPureUi(
    <ReportAddDashboardWidgetDialog
      copy={copy}
      open
      reportName="Sprint"
      options={state}
      adding={false}
      failed={false}
      onAdd={onAdd}
      onClose={vi.fn()}
      onRetryOptions={vi.fn()}
    />,
  );
  return onAdd;
}

describe("widget picker reads the Metric catalog", () => {
  it("offers only the kinds whose Metric is released and shows the server meaning", () => {
    dialog(
      options([
        metric("overdue-items", "Open Items past their due time."),
        metric("items-by-status", "Items per status category."),
      ]),
    );

    const kinds = screen.getAllByRole("radio");
    expect(kinds).toHaveLength(2);
    expect(screen.getByText("Open Items past their due time.")).toBeTruthy();
    expect(screen.getAllByText(copy.dash.add.freshnessLive)).toHaveLength(2);
  });

  it("says no figures are available and adds nothing when the catalog is empty", () => {
    const onAdd = dialog(options([]));

    expect(screen.queryAllByRole("radio")).toHaveLength(0);
    expect(screen.getByText(copy.dash.add.catalogEmpty)).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: copy.dash.add.submit }));
    expect(onAdd).not.toHaveBeenCalled();
  });

  it("keeps the four kinds while the options load", () => {
    dialog({ status: "loading" });

    expect(screen.getAllByRole("radio")).toHaveLength(4);
  });
});
