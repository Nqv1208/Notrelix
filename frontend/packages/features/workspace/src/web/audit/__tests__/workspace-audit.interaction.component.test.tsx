import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";

import {
  auditAdminScenario,
  auditDefaultScenario,
  auditEmptyScenario,
  auditErrorScenario,
  auditExportTooLargeScenario,
  auditForbiddenScenario,
  auditLoadingScenario,
  auditMoreErrorScenario,
  auditNoMatchScenario,
  type AuditScenario,
} from "../../../verification/workspace-audit-fixtures";
import { WorkspaceAuditSurface } from "../workspace-audit-surface";
import { humanizeAuditAction } from "../workspace-audit-models";

function render(scenario: AuditScenario) {
  const props = {
    ...scenario,
    onFilter: vi.fn(),
    onMore: vi.fn(),
    onRetry: vi.fn(),
    onExport: vi.fn(),
  };
  renderPureUi(<WorkspaceAuditSurface {...props} />);
  return props;
}

describe("WorkspaceAuditSurface", () => {
  it("FUI[workspace.audit:render] lists the rows newest first with who, what, about and the result, and no edit control", () => {
    render(auditDefaultScenario());
    const rows = screen.getAllByRole("row");
    // The header row and five audit rows.
    expect(rows).toHaveLength(6);
    expect(within(rows[1]!).getByText("Lê Thu Hà")).toBeTruthy();
    expect(within(rows[1]!).getByText("Member role changed")).toBeTruthy();
    expect(within(rows[2]!).getByText("Bị từ chối")).toBeTruthy();
    expect(within(rows[3]!).getByText("Notrelix (tự động)")).toBeTruthy();
    expect(
      screen.queryByRole("button", { name: /xoá|sửa|delete|edit/i }),
    ).toBeNull();
  });

  it("FUI[workspace.audit:rule-rows] names a rule change in the viewer's language with the rule, a rename and the platform's reason", () => {
    const scenario = auditDefaultScenario();
    const base = scenario.state.status === "ready" ? scenario.state.data : null;
    if (!base) throw new Error("the default scenario is ready");
    render({
      ...scenario,
      state: {
        status: "ready",
        data: {
          ...base,
          rows: [
            {
              id: "r1",
              time: "12/12 · 10:00",
              actor: "Lê Thu Hà",
              action: "AutomationRuleEnabled",
              target: scenario.copy.rule.target,
              detail: "Weekly digest",
              outcome: "succeeded",
              outcomeText: "",
            },
            {
              id: "r2",
              time: "12/12 · 09:00",
              actor: "Notrelix (tự động)",
              action: "AutomationRuleDisabled",
              target: scenario.copy.rule.target,
              detail: "Digest → Weekly digest · The rule's board was archived.",
              outcome: "succeeded",
              outcomeText: "",
            },
          ],
        },
      },
    });
    const rows = screen.getAllByRole("row");
    expect(within(rows[1]!).getByText("Đã bật quy tắc")).toBeTruthy();
    expect(within(rows[1]!).getByText("Weekly digest")).toBeTruthy();
    expect(within(rows[1]!).getByText("Quy tắc tự động")).toBeTruthy();
    expect(within(rows[2]!).getByText("Đã tắt quy tắc")).toBeTruthy();
    expect(
      within(rows[2]!).getByText(
        "Digest → Weekly digest · The rule's board was archived.",
      ),
    ).toBeTruthy();
  });

  it("FUI[workspace.audit:filters] reports a chosen result, and clears every filter at once", () => {
    const props = render({
      ...auditDefaultScenario(),
      filter: { actor: "u-ha", outcome: "all", period: "30d" },
    });
    fireEvent.click(
      screen.getByRole("button", { name: props.copy.filters.clear }),
    );
    expect(props.onFilter).toHaveBeenCalledWith({
      actor: "",
      outcome: "all",
      period: "all",
    });
  });

  it("FUI[workspace.audit:paging] asks for the next page and shows the loaded count", () => {
    const props = render(auditDefaultScenario());
    expect(screen.getByText("5 dòng")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: props.copy.more }));
    expect(props.onMore).toHaveBeenCalledTimes(1);
  });

  it("FUI[workspace.audit:paging] says when more rows could not load and keeps the rows", () => {
    const props = render(auditMoreErrorScenario());
    expect(screen.getByRole("alert").textContent).toContain(
      props.copy.moreFailed,
    );
    expect(screen.getAllByRole("row")).toHaveLength(6);
  });

  it("FUI[workspace.audit:export] lets the Owner export and says when too many rows match", () => {
    const props = render(auditExportTooLargeScenario());
    expect(screen.getByRole("alert").textContent).toContain(
      props.copy.export.tooLarge,
    );
    fireEvent.click(
      screen.getByRole("button", { name: props.copy.export.action }),
    );
    expect(props.onExport).toHaveBeenCalledTimes(1);
  });

  it("FUI[workspace.audit:read-only] shows an Admin the export button inert, with the Owner-only reason", () => {
    const props = render(auditAdminScenario());
    const button = screen.getByRole("button", {
      name: props.copy.export.action,
    }) as HTMLButtonElement;
    expect(button.disabled).toBe(true);
    expect(screen.getByText(props.copy.export.ownerOnly)).toBeTruthy();
    fireEvent.click(button);
    expect(props.onExport).not.toHaveBeenCalled();
  });

  it("FUI[workspace.audit:forbidden] says who may read the log and draws no table, filter or export", () => {
    const props = render(auditForbiddenScenario());
    expect(screen.getByRole("alert").textContent).toContain(
      props.copy.forbidden.title,
    );
    expect(screen.queryByRole("table")).toBeNull();
    expect(
      screen.queryByRole("group", { name: props.copy.filters.label }),
    ).toBeNull();
    expect(
      screen.queryByRole("button", { name: props.copy.export.action }),
    ).toBeNull();
  });

  it("FUI[workspace.audit:empty] tells an empty log from a filter that matches nothing", () => {
    const empty = render(auditEmptyScenario());
    expect(screen.getByText(empty.copy.empty.title)).toBeTruthy();
    expect(
      screen.queryByRole("button", { name: empty.copy.filters.clear }),
    ).toBeNull();
  });

  it("FUI[workspace.audit:empty] names a filter that matches nothing and offers to clear it", () => {
    const props = render(auditNoMatchScenario());
    expect(screen.getByText(props.copy.noMatch.title)).toBeTruthy();
    expect(
      screen.getByRole("button", { name: props.copy.filters.clear }),
    ).toBeTruthy();
  });

  it("FUI[workspace.audit:error] says the log could not load and offers to read again", () => {
    const props = render(auditErrorScenario());
    expect(screen.getByRole("alert").textContent).toContain(props.copy.error);
    fireEvent.click(screen.getByRole("button", { name: props.copy.retry }));
    expect(props.onRetry).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole("table")).toBeNull();
  });

  it("FUI[workspace.audit:render] shows a status that names this page while the rows read", () => {
    const props = render(auditLoadingScenario());
    expect(
      screen.getByRole("status", { name: props.copy.loading }),
    ).toBeTruthy();
    expect(screen.queryByRole("table")).toBeNull();
  });
});

describe("humanizeAuditAction", () => {
  it("spells a PascalCase audit action as a sentence", () => {
    expect(humanizeAuditAction("MemberRoleChanged")).toBe(
      "Member role changed",
    );
    expect(humanizeAuditAction("AuditLogRead")).toBe("Audit log read");
    expect(humanizeAuditAction("APITokenIssued")).toBe("Api token issued");
  });
});
