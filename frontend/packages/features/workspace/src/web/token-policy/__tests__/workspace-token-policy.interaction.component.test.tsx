import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";

import {
  tokenPolicyAdminScenario,
  tokenPolicyConflictScenario,
  tokenPolicyDefaultScenario,
  tokenPolicyErrorScenario,
  tokenPolicyLoadingScenario,
  tokenPolicySavingScenario,
  type TokenPolicyScenario,
} from "../../../verification/workspace-token-policy-fixtures";
import { WorkspaceTokenPolicySurface } from "../workspace-token-policy-surface";

function render(scenario: TokenPolicyScenario) {
  const props = { ...scenario, onChange: vi.fn(), onRetry: vi.fn() };
  renderPureUi(<WorkspaceTokenPolicySurface {...props} />);
  return props;
}

describe("WorkspaceTokenPolicySurface", () => {
  it("FUI[workspace.token-policy:render] shows the Owner the current cap, a way to change it and the link to the tokens", () => {
    const props = render(tokenPolicyDefaultScenario());
    const select = screen.getByRole("combobox", { name: props.copy.cap.label });
    expect(select.textContent).toContain(props.copy.cap.options.d90);
    expect((select as HTMLButtonElement).disabled).toBe(false);
    expect(
      screen.getByRole("link", { name: props.copy.manage.open }),
    ).toBeTruthy();
  });

  it("FUI[workspace.token-policy:read-only] shows an Admin the cap inert with the Owner-only reason and no link to issue", () => {
    const props = render(tokenPolicyAdminScenario());
    const select = screen.getByRole("combobox", {
      name: props.copy.cap.label,
    }) as HTMLButtonElement;
    expect(select.disabled).toBe(true);
    expect(
      screen.getAllByText(props.copy.cap.ownerOnly).length,
    ).toBeGreaterThan(0);
    expect(screen.getByText(props.copy.manage.ownerOnly)).toBeTruthy();
    expect(
      screen.queryByRole("link", { name: props.copy.manage.open }),
    ).toBeNull();
  });

  it("FUI[workspace.token-policy:conflict] says the workspace changed and keeps the page", () => {
    const props = render(tokenPolicyConflictScenario());
    expect(screen.getByRole("alert").textContent).toContain(
      props.copy.failures.conflict,
    );
  });

  it("FUI[workspace.token-policy:saving] locks the control while the write runs", () => {
    const props = render(tokenPolicySavingScenario());
    expect(
      (
        screen.getByRole("combobox", {
          name: props.copy.cap.label,
        }) as HTMLButtonElement
      ).disabled,
    ).toBe(true);
    expect(screen.getByText(props.copy.cap.saving)).toBeTruthy();
  });

  it("FUI[workspace.token-policy:loading] shows a status that names the page", () => {
    const props = render(tokenPolicyLoadingScenario());
    expect(
      screen.getByRole("status", { name: props.copy.loading }),
    ).toBeTruthy();
  });

  it("FUI[workspace.token-policy:error] says the policy could not load and offers to read again", () => {
    const props = render(tokenPolicyErrorScenario());
    expect(screen.getByRole("alert").textContent).toContain(props.copy.error);
    fireEvent.click(screen.getByRole("button", { name: props.copy.retry }));
    expect(props.onRetry).toHaveBeenCalledTimes(1);
  });
});
