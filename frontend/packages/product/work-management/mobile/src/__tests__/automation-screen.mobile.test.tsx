import React from "react";
import { act } from "react-test-renderer";
import { afterEach, describe, expect, it, vi } from "vitest";
import type {
  WorkspaceAutomationRuleDto,
  WorkspaceAutomationRunDto,
} from "@notrelix/work-management-core";
import { AutomationScreen } from "../automation/automation-screen";
import { runTime } from "../automation/model";
import { createFakeWork, FakeApiError } from "../fixtures";
import {
  allText,
  byLabel,
  byRole,
  flush,
  mountWork,
  press,
  pressLabel,
} from "./harness";

const rule = (
  over: Partial<WorkspaceAutomationRuleDto> & { id: string; name: string },
): WorkspaceAutomationRuleDto => ({
  trigger: "ItemCreated",
  actions: [{ type: "AssignPerson", userId: "u-1" }],
  conditions: [],
  boardId: "b-erp",
  triggerGroupId: null,
  enabled: true,
  disabledReason: null,
  version: 3,
  createdAt: "2026-10-01T08:00:00Z",
  changedAt: null,
  ...over,
});

const run = (
  over: Partial<WorkspaceAutomationRunDto> & { id: string },
): WorkspaceAutomationRunDto => ({
  status: "succeeded",
  attempts: 1,
  error: null,
  failureClass: null,
  ruleVersion: 3,
  steps: [],
  createdAt: "2026-10-10T10:00:00Z",
  ...over,
});

// The phone shows times in its own zone, so the expectations are built the same way.
const T_BAD = runTime("2026-10-10T18:05:00Z");
const T_SKIP = runTime("2026-10-10T12:00:00Z");
const T_OLD = runTime("2026-10-09T08:00:00Z");

const RULES = [
  rule({ id: "r-1", name: "Nhắc việc quá hạn" }),
  rule({ id: "r-2", name: "Khẩn báo trưởng phòng", trigger: "ItemAssigned" }),
  rule({
    id: "r-3",
    name: "Gắn nhóm Dữ liệu",
    enabled: false,
    disabledReason: "The rule's executor was removed from the workspace.",
  }),
];

const RUNS: Record<string, WorkspaceAutomationRunDto[]> = {
  "r-2": [
    run({ id: "run-old", createdAt: "2026-10-09T08:00:00Z" }),
    run({
      id: "run-bad",
      status: "failed",
      failureClass: "target_rejected",
      error: "secret-token-abc rejected by provider",
      createdAt: "2026-10-10T18:05:00Z",
      steps: [
        { index: 0, type: "NotifyMember", status: "succeeded", error: null },
        { index: 1, type: "Webhook", status: "failed", error: "boom-secret" },
      ],
    }),
    run({
      id: "run-skip",
      status: "skipped",
      skipReason: null,
      createdAt: "2026-10-10T12:00:00Z",
    }),
  ],
};

interface Setup {
  readonly list: ReturnType<typeof vi.fn>;
  readonly setEnabled: ReturnType<typeof vi.fn>;
}

const mounted: (() => void)[] = [];
afterEach(async () => {
  while (mounted.length) mounted.pop()!();
  await flush(2);
});

async function mount(
  list: () => Promise<WorkspaceAutomationRuleDto[]> = async () => RULES,
) {
  const base = createFakeWork();
  const api: Setup = {
    list: vi.fn(list),
    setEnabled: vi.fn(async () => ({})),
  };
  const fake = {
    ...base,
    services: {
      ...base.services,
      workspaceAutomations: {
        list: api.list,
        runs: vi.fn(
          async (_board: string, ruleId: string) => RUNS[ruleId] ?? [],
        ),
        setEnabled: api.setEnabled,
      },
    },
  } as unknown as typeof base;
  const back = vi.fn();
  const web = vi.fn();
  const view = await mountWork(
    <AutomationScreen boardId="b-erp" onBack={back} onOpenOnWeb={web} />,
    fake,
  );
  mounted.push(view.unmount);
  return { ...view, api, back, web };
}

describe("AutomationScreen (UC-AUT-K06)", () => {
  it("reads the rules in two sections and says why a stopped rule is paused", async () => {
    const { root } = await mount();
    const text = allText(root);
    expect(text).toContain("Đang chạy");
    expect(text).toContain("Tạm dừng");
    expect(text).toContain("Nhắc việc quá hạn");
    expect(text).toContain("Người chạy quy tắc đã rời workspace.");
    const blocked = byLabel(
      root,
      "Quy tắc Gắn nhóm Dữ liệu đang tạm dừng, xử lý nguyên nhân rồi mới bật được",
    ).find((n) => n.props.accessibilityRole === "switch");
    expect(blocked?.props.accessibilityState).toMatchObject({
      checked: false,
      disabled: true,
    });
  });

  it("asks before it turns a rule off, and sends the version it read", async () => {
    const { root, api } = await mount();
    await pressLabel(root, "Quy tắc Nhắc việc quá hạn đang bật");
    expect(api.setEnabled).not.toHaveBeenCalled();
    expect(allText(root)).toContain(
      "Các lần chạy đã có vẫn được giữ trong nhật ký.",
    );
    await pressLabel(root, "Huỷ");
    expect(api.setEnabled).not.toHaveBeenCalled();

    await pressLabel(root, "Quy tắc Nhắc việc quá hạn đang bật");
    await pressLabel(root, "Tắt quy tắc");
    expect(api.setEnabled).toHaveBeenCalledWith(
      "ws-1",
      "b-erp",
      "r-1",
      false,
      3,
    );
  });

  it("says so when the rule was edited elsewhere, and does not claim it changed", async () => {
    const { root, api } = await mount();
    api.setEnabled.mockRejectedValueOnce(new FakeApiError("conflict", 412));
    await pressLabel(root, "Quy tắc Khẩn báo trưởng phòng đang bật");
    await pressLabel(root, "Tắt quy tắc");
    expect(allText(root)).toContain("Quy tắc vừa được sửa ở nơi khác");
  });

  it("opens a rule: its sentence, its runs newest first, the failed filter and a run's steps in words", async () => {
    const { root } = await mount();
    await pressLabel(root, "Khẩn báo trưởng phòng");
    let text = allText(root);
    expect(text).toContain("một người được giao việc");
    expect(text.indexOf(T_BAD)).toBeLessThan(text.indexOf(T_SKIP));
    expect(text.indexOf(T_SKIP)).toBeLessThan(text.indexOf(T_OLD));

    const filters = byRole(root, "tablist")[0]!;
    const failed = filters.findAll(
      (n) =>
        typeof n.type === "string" &&
        n.props.onPress &&
        allText(n).startsWith("Lỗi"),
    )[0]!;
    await press(failed);
    text = allText(root);
    expect(text).toContain(T_BAD);
    expect(text).not.toContain(T_OLD);

    await pressLabel(root, `${T_BAD}, Lỗi một phần`);
    text = allText(root);
    expect(text).toContain(
      "Thất bại: đích hoặc nhà cung cấp từ chối hành động.",
    );
    expect(text).toContain("Bước 1 · Gửi thông báo cho một người");
    expect(text).toContain("Bước 2 · Gọi webhook n8n");
    // What the provider said is never shown on the phone.
    expect(text).not.toContain("secret");
    expect(text).not.toContain("boom");
  });

  it("a skipped run says its conditions were not met", async () => {
    const { root } = await mount();
    await pressLabel(root, "Khẩn báo trưởng phòng");
    await pressLabel(root, `${T_SKIP}, Bỏ qua`);
    expect(allText(root)).toContain("Điều kiện không đạt.");
  });

  it("offline keeps the rules readable and turns the switches off", async () => {
    let calls = 0;
    const { root, queryClient, api } = await mount(async () => {
      calls += 1;
      if (calls > 1) throw new FakeApiError("network", 0);
      return RULES;
    });
    await act(async () => {
      await queryClient.invalidateQueries();
    });
    await flush();
    expect(allText(root)).toContain("Đang xem bản đã lưu.");
    expect(allText(root)).toContain("Nhắc việc quá hạn");
    const sw = byLabel(root, "Quy tắc Nhắc việc quá hạn đang bật").find(
      (n) => n.props.accessibilityRole === "switch",
    );
    expect(sw?.props.accessibilityState).toMatchObject({ disabled: true });
    expect(api.setEnabled).not.toHaveBeenCalled();
  });

  it("a person who does not manage the board is told so and sees no rule", async () => {
    const { root } = await mount(async () => {
      throw new FakeApiError("forbidden", 403);
    });
    expect(allText(root)).toContain(
      "Chỉ người quản lý board mới xem được quy tắc.",
    );
    expect(allText(root)).not.toContain("Nhắc việc quá hạn");
  });

  it("editing stays on the web", async () => {
    const { root, web } = await mount();
    await pressLabel(root, "Nhắc việc quá hạn");
    await pressLabel(root, "Sửa trên web");
    expect(web).toHaveBeenCalledTimes(1);
  });
});
