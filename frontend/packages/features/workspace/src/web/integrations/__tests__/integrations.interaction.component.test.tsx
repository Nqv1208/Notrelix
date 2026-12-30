import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, waitFor } from "@notrelix/testing";

import {
  CATALOG_FIXTURE,
  INTEGRATIONS_FIXTURE_COPY as copy,
  INTEGRATIONS_FIXTURE_LINKS as links,
  TEAMS_DETAIL,
  WEBHOOK_DETAIL,
  listFixture,
} from "../../../verification/workspace-integrations-fixtures";
import {
  IntegrationConnectDialog,
  IntegrationDetailSurface,
  IntegrationDisconnectDialog,
  IntegrationAccountChangeDialog,
  IntegrationRegenerateDialog,
  IntegrationSecretDialog,
  IntegrationsListSurface,
} from "../integrations-surface";

const noop = () => undefined;

describe("Integrations", () => {
  it("FUI[workspace.integrations:list] draws the connections with their two statuses and the catalog an admin may add from", () => {
    const onConnect = vi.fn();
    renderPureUi(
      <IntegrationsListSurface
        copy={copy}
        links={links}
        state={{ status: "ready", data: listFixture() }}
        onReload={noop}
        onConnect={onConnect}
      />,
    );
    expect(screen.getByText("Đang dùng 3")).toBeTruthy();
    expect(screen.getByText("Cần uỷ quyền lại")).toBeTruthy();
    fireEvent.click(
      screen.getByRole("button", { name: "Kết nối Google Drive" }),
    );
    expect(onConnect).toHaveBeenCalledWith("google-drive");
  });

  it("FUI[workspace.integrations:member] shows a member the list without the catalog or the open buttons", () => {
    renderPureUi(
      <IntegrationsListSurface
        copy={copy}
        links={links}
        state={{ status: "ready", data: listFixture(false) }}
        onReload={noop}
        onConnect={noop}
      />,
    );
    expect(
      screen.getByText(/Chỉ quản trị workspace thêm hoặc sửa tích hợp/),
    ).toBeTruthy();
    expect(
      screen.queryByRole("list", { name: "Tích hợp có thể thêm" }),
    ).toBeNull();
    expect(screen.queryByRole("link", { name: /^Mở / })).toBeNull();
  });

  it("FUI[workspace.integrations:detail] says what the expired authorization holds back and offers the way out", () => {
    renderPureUi(
      <IntegrationDetailSurface
        copy={copy}
        links={links}
        state={{ status: "ready", data: TEAMS_DETAIL }}
        busy={false}
        onReload={noop}
        onReauthorize={noop}
        onDisconnect={noop}
        onTest={noop}
        onPause={noop}
        onRegenerate={noop}
      />,
    );
    expect(screen.getByText(/Tin nhắn mới tạm giữ, không mất/)).toBeTruthy();
    expect(
      screen.getByRole("button", { name: /Uỷ quyền lại với Microsoft/ }),
    ).toBeTruthy();
  });

  it("FUI[workspace.integrations:connect] makes the person choose a scope before leaving for the provider", () => {
    const onScope = vi.fn();
    renderPureUi(
      <IntegrationConnectDialog
        copy={copy}
        links={links}
        open
        item={CATALOG_FIXTURE[0]!}
        workspaceName="Minh An Group"
        scope="workspace"
        submitting={false}
        onScope={onScope}
        onNext={noop}
        onClose={noop}
      />,
    );
    fireEvent.click(screen.getByRole("radio", { name: /Chỉ một board/ }));
    expect(onScope).toHaveBeenCalledWith("board");
    expect(
      screen.getByRole("button", { name: /Tiếp tục với Google/ }),
    ).toBeTruthy();
  });

  it("FUI[workspace.integrations:not-configured] shows a provider without a client id and secret as not configured, with no way to connect it", () => {
    const onConnect = vi.fn();
    renderPureUi(
      <IntegrationsListSurface
        copy={copy}
        links={links}
        state={{
          status: "ready",
          data: {
            ...listFixture(),
            catalog: CATALOG_FIXTURE.map((entry, index) =>
              index === 0 ? { ...entry, configured: false } : entry,
            ),
          },
        }}
        onReload={noop}
        onConnect={onConnect}
      />,
    );
    expect(screen.getByText("Chưa cấu hình")).toBeTruthy();
    expect(
      screen.queryByRole("button", { name: "Kết nối Google Drive" }),
    ).toBeNull();
  });

  it("shows a planned provider as coming soon, with no way to connect it", () => {
    const onConnect = vi.fn();
    renderPureUi(
      <IntegrationsListSurface
        copy={copy}
        links={links}
        state={{
          status: "ready",
          data: {
            ...listFixture(),
            catalog: [
              {
                ...CATALOG_FIXTURE[0]!,
                key: "power-bi",
                name: "Power BI",
                configured: false,
                comingSoon: true,
              },
            ],
          },
        }}
        onReload={noop}
        onConnect={onConnect}
      />,
    );
    expect(screen.getByText(copy.comingSoon)).toBeTruthy();
    expect(screen.queryByText(copy.notConfigured)).toBeNull();
    expect(screen.queryByRole("button", { name: /Power BI/ })).toBeNull();
    expect(onConnect).not.toHaveBeenCalled();
  });

  it("FUI[workspace.integrations:webhook-connect] asks for the receiving address and connects only once one is typed", () => {
    const onChange = vi.fn();
    const onNext = vi.fn();
    const props = {
      copy,
      links,
      open: true,
      item: CATALOG_FIXTURE[0]!,
      workspaceName: "Minh An Group",
      scope: "workspace" as const,
      hideScope: true,
      submitting: false,
      onScope: noop,
      onNext,
      onClose: noop,
    };
    const { rerender } = renderPureUi(
      <IntegrationConnectDialog
        {...props}
        url={{ value: "", error: null, onChange }}
      />,
    );
    expect(screen.queryByRole("radio")).toBeNull();
    expect(
      (screen.getByRole("button", { name: "Kết nối" }) as HTMLButtonElement)
        .disabled,
    ).toBe(true);
    fireEvent.change(screen.getByLabelText("Địa chỉ nhận"), {
      target: { value: "https://hooks.example.com/in" },
    });
    expect(onChange).toHaveBeenCalledWith("https://hooks.example.com/in");
    rerender(
      <IntegrationConnectDialog
        {...props}
        url={{
          value: "https://hooks.example.com/in",
          error: "The address must use https.",
          onChange,
        }}
      />,
    );
    expect(screen.getByRole("alert").textContent).toBe(
      "The address must use https.",
    );
    fireEvent.click(screen.getByRole("button", { name: "Kết nối" }));
    expect(onNext).toHaveBeenCalled();
  });

  it("FUI[workspace.integrations:secret] shows the signing secret once, with a way to copy it", () => {
    const onClose = vi.fn();
    renderPureUi(
      <IntegrationSecretDialog
        copy={copy}
        links={links}
        open
        secret="whsec_example_0000"
        onClose={onClose}
      />,
    );
    expect(screen.getByText("whsec_example_0000")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Sao chép" })).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Xong" }));
    expect(onClose).toHaveBeenCalled();
  });

  it("FUI[workspace.integrations:disconnect] says what stops and what stays, changes nothing on cancel and disconnects once on confirm", () => {
    const onConfirm = vi.fn();
    const onClose = vi.fn();
    const props = {
      copy,
      links,
      open: true,
      detail: TEAMS_DETAIL,
      onConfirm,
      onClose,
    };
    const { rerender } = renderPureUi(
      <IntegrationDisconnectDialog {...props} submitting={false} />,
    );
    expect(screen.getByRole("alertdialog")).toBeTruthy();
    expect(screen.getByText("Đăng tin vào kênh Teams")).toBeTruthy();
    expect(screen.getByText("Quy tắc và cấu hình")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Huỷ" }));
    expect(onClose).toHaveBeenCalled();
    expect(onConfirm).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Ngắt kết nối" }));
    expect(onConfirm).toHaveBeenCalledTimes(1);
    rerender(<IntegrationDisconnectDialog {...props} submitting />);
    expect(
      (
        screen.getByRole("button", {
          name: "Ngắt kết nối",
        }) as HTMLButtonElement
      ).disabled,
    ).toBe(true);
  });

  it("FUI[workspace.integrations:regenerate] asks before replacing the secret and does nothing until confirmed", () => {
    const onConfirm = vi.fn();
    const onClose = vi.fn();
    const props = { copy, links, open: true, onConfirm, onClose };
    const { rerender } = renderPureUi(
      <IntegrationRegenerateDialog {...props} submitting={false} />,
    );
    expect(screen.getByRole("alertdialog")).toBeTruthy();
    expect(onConfirm).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Huỷ" }));
    expect(onClose).toHaveBeenCalled();
    expect(onConfirm).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Tạo lại" }));
    expect(onConfirm).toHaveBeenCalledTimes(1);
    rerender(<IntegrationRegenerateDialog {...props} submitting />);
    expect(
      (screen.getByRole("button", { name: "Tạo lại" }) as HTMLButtonElement)
        .disabled,
    ).toBe(true);
  });

  it("FUI[workspace.integrations:account-change] names both accounts and starts nothing until confirmed", () => {
    const onConfirm = vi.fn();
    const onClose = vi.fn();
    const props = {
      copy,
      links,
      open: true,
      change: {
        provider: "Slack",
        previous: "Minh An Workspace",
        next: "Minh An Đà Nẵng",
      },
      onConfirm,
      onClose,
    };
    const { rerender } = renderPureUi(
      <IntegrationAccountChangeDialog {...props} submitting={false} />,
    );
    const dialog = screen.getByRole("alertdialog");
    expect(dialog.textContent).toContain("Minh An Workspace");
    expect(dialog.textContent).toContain("Minh An Đà Nẵng");
    fireEvent.click(screen.getByRole("button", { name: "Huỷ" }));
    expect(onClose).toHaveBeenCalled();
    expect(onConfirm).not.toHaveBeenCalled();
    fireEvent.click(
      screen.getByRole("button", { name: "Xác nhận kết nối mới" }),
    );
    expect(onConfirm).toHaveBeenCalledTimes(1);
    rerender(<IntegrationAccountChangeDialog {...props} submitting />);
    expect(
      (
        screen.getByRole("button", {
          name: "Xác nhận kết nối mới",
        }) as HTMLButtonElement
      ).disabled,
    ).toBe(true);
    rerender(
      <IntegrationAccountChangeDialog
        {...props}
        change={null}
        submitting={false}
      />,
    );
    expect(screen.queryByRole("alertdialog")).toBeNull();
  });

  describe("the live delivery log of a webhook", () => {
    const render = (
      live: NonNullable<(typeof WEBHOOK_DETAIL)["deliveries"]>["live"],
      rows: {
        waiting?: NonNullable<(typeof WEBHOOK_DETAIL)["deliveries"]>["waiting"];
        sent?: NonNullable<(typeof WEBHOOK_DETAIL)["deliveries"]>["sent"];
      } = {},
      handlers: { reload?: () => void; more?: () => void } = {},
    ) =>
      renderPureUi(
        <IntegrationDetailSurface
          copy={copy}
          links={links}
          state={{
            status: "ready",
            data: {
              ...WEBHOOK_DETAIL,
              deliveries: {
                retryAt: "",
                waiting: rows.waiting ?? [],
                sent: rows.sent ?? [],
                live,
              },
            },
          }}
          busy={false}
          onReload={noop}
          onReauthorize={noop}
          onDisconnect={noop}
          onTest={noop}
          onPause={noop}
          onRegenerate={noop}
          onReloadDeliveries={handlers.reload ?? noop}
          onMoreDeliveries={handlers.more ?? noop}
        />,
      );

    it("says it is loading, and draws no table yet", () => {
      render({ state: "loading", more: false, moreBusy: false });
      expect(screen.getByText(copy.dl.loading)).toBeTruthy();
      expect(screen.queryByRole("table")).toBeNull();
    });

    it("says it failed and reads again on retry", () => {
      const reload = vi.fn();
      render({ state: "error", more: false, moreBusy: false }, {}, { reload });
      expect(screen.getByRole("alert").textContent).toContain(copy.dl.error);
      fireEvent.click(screen.getByRole("button", { name: copy.retry }));
      expect(reload).toHaveBeenCalledTimes(1);
    });

    it("says there is nothing yet when the log is empty", () => {
      render({ state: "ready", more: false, moreBusy: false });
      expect(screen.getByText(copy.dl.empty)).toBeTruthy();
      expect(screen.queryByRole("table")).toBeNull();
    });

    it("draws a failed and a skipped delivery apart from a received one, with no next-try header when none is known", () => {
      render(
        { state: "ready", more: false, moreBusy: false },
        {
          sent: [
            { t: "10:02", ref: "aaaaaaaa", result: "200 · đã nhận" },
            {
              t: "10:01",
              ref: "bbbbbbbb",
              result: "404 · bỏ cuộc",
              tone: "warn",
              next: "Đã dừng",
              event: "item.created",
            },
            {
              t: "10:00",
              ref: "cccccccc",
              result: "Đang tạm dừng",
              tone: "off",
              next: "Không gửi",
            },
          ],
        },
      );
      expect(screen.getByText("404 · bỏ cuộc")).toBeTruthy();
      expect(screen.getByText("Đang tạm dừng")).toBeTruthy();
      expect(screen.getByText("item.created")).toBeTruthy();
      expect(screen.queryByText(/Lần thử tới 1/)).toBeNull();
      expect(screen.getAllByRole("row")).toHaveLength(4);
    });

    it("offers older deliveries only when there are some, and not while they load", () => {
      const more = vi.fn();
      const { rerender } = render(
        { state: "ready", more: true, moreBusy: false },
        { sent: [{ t: "10:02", ref: "aaaaaaaa", result: "200 · đã nhận" }] },
        { more },
      );
      fireEvent.click(screen.getByRole("button", { name: copy.dl.more }));
      expect(more).toHaveBeenCalledTimes(1);
      rerender(
        <IntegrationDetailSurface
          copy={copy}
          links={links}
          state={{
            status: "ready",
            data: {
              ...WEBHOOK_DETAIL,
              deliveries: {
                retryAt: "",
                waiting: [],
                sent: [
                  { t: "10:02", ref: "aaaaaaaa", result: "200 · đã nhận" },
                ],
                live: { state: "ready", more: true, moreBusy: true },
              },
            },
          }}
          busy={false}
          onReload={noop}
          onReauthorize={noop}
          onDisconnect={noop}
          onTest={noop}
          onPause={noop}
          onRegenerate={noop}
          onMoreDeliveries={more}
        />,
      );
      expect(
        (
          screen.getByRole("button", {
            name: copy.dl.more,
          }) as HTMLButtonElement
        ).disabled,
      ).toBe(true);
    });
  });
});

describe("the live reads of the connection detail", () => {
  it("says what a disconnect stops and keeps once the impact has counted it", () => {
    renderPureUi(
      <IntegrationDisconnectDialog
        copy={copy}
        links={links}
        open
        submitting={false}
        onConfirm={noop}
        onClose={noop}
        detail={{
          ...TEAMS_DETAIL,
          disconnect: {
            ...TEAMS_DETAIL.disconnect!,
            impact: {
              state: "ready",
              stops: [copy.real.live.rulesStop.replace("{{count}}", "2")],
              keeps: [copy.real.live.linksStay.replace("{{count}}", "3")],
            },
          },
        }}
      />,
    );
    expect(
      screen.getByText(copy.real.live.rulesStop.replace("{{count}}", "2")),
    ).toBeTruthy();
    expect(
      screen.getByText(copy.real.live.linksStay.replace("{{count}}", "3")),
    ).toBeTruthy();
    expect(screen.queryByText(copy.real.live.impactLoading)).toBeNull();
  });

  it("says the impact is still counting, and that disconnecting still works when it failed", () => {
    const detail = (state: "loading" | "error") => ({
      ...TEAMS_DETAIL,
      disconnect: {
        ...TEAMS_DETAIL.disconnect!,
        impact: { state, stops: [], keeps: [] },
      },
    });
    const { unmount } = renderPureUi(
      <IntegrationDisconnectDialog
        copy={copy}
        links={links}
        open
        submitting={false}
        onConfirm={noop}
        onClose={noop}
        detail={detail("loading")}
      />,
    );
    expect(screen.getByText(copy.real.live.impactLoading)).toBeTruthy();
    unmount();
    renderPureUi(
      <IntegrationDisconnectDialog
        copy={copy}
        links={links}
        open
        submitting={false}
        onConfirm={noop}
        onClose={noop}
        detail={detail("error")}
      />,
    );
    expect(screen.getByText(copy.real.live.impactError)).toBeTruthy();
    expect(
      screen.getByRole("button", { name: copy.disconnectDialog.confirm }),
    ).toBeTruthy();
  });

  it("says each live panel is loading, refused or empty instead of drawing nothing", () => {
    renderPureUi(
      <IntegrationDetailSurface
        copy={copy}
        links={links}
        state={{
          status: "ready",
          data: {
            ...WEBHOOK_DETAIL,
            activity: [],
            usedIn: [],
            live: { activity: "loading", usedBy: "denied", runsAs: [] },
          },
        }}
        busy={false}
        onReload={noop}
        onReauthorize={noop}
        onDisconnect={noop}
        onTest={noop}
        onPause={noop}
        onRegenerate={noop}
      />,
    );
    fireEvent.click(screen.getByRole("tab", { name: copy.tabs.activity }));
    expect(screen.getByText(copy.real.live.loading)).toBeTruthy();
    fireEvent.click(screen.getByRole("tab", { name: copy.tabs.usedBy }));
    // The used-in list and the runs-as box both say the rules are not visible to this person.
    expect(screen.getAllByText(copy.real.live.denied)).toHaveLength(2);
    expect(screen.getByText(copy.real.live.runsAsTitle)).toBeTruthy();
  });

  it("opens on Status and moves between Status, Activity, Permissions granted and Used by one panel at a time", () => {
    renderPureUi(
      <IntegrationDetailSurface
        copy={copy}
        links={links}
        state={{ status: "ready", data: { ...TEAMS_DETAIL } }}
        busy={false}
        onReload={noop}
        onReauthorize={noop}
        onDisconnect={noop}
        onTest={noop}
        onPause={noop}
        onRegenerate={noop}
      />,
    );
    const names = [
      copy.tabs.status,
      copy.tabs.activity,
      copy.tabs.permissions,
      copy.tabs.usedBy,
    ];
    expect(screen.getAllByRole("tab").map((tab) => tab.textContent)).toEqual(
      names,
    );
    expect(
      screen
        .getByRole("tab", { name: copy.tabs.status })
        .getAttribute("aria-selected"),
    ).toBe("true");
    expect(screen.getAllByRole("tabpanel")).toHaveLength(1);
    expect(screen.getByText(/Thao tác đang chờ/)).toBeTruthy();
    expect(screen.queryByText(copy.activity)).toBeNull();

    fireEvent.click(screen.getByRole("tab", { name: copy.tabs.activity }));
    expect(screen.getByText(copy.activity)).toBeTruthy();
    expect(screen.queryByText(/Thao tác đang chờ/)).toBeNull();

    fireEvent.click(screen.getByRole("tab", { name: copy.tabs.permissions }));
    expect(screen.getByText(/Quyền đã cấp ở Microsoft/)).toBeTruthy();
    expect(screen.getByText("Đăng tin vào kênh được chọn")).toBeTruthy();

    fireEvent.click(screen.getByRole("tab", { name: copy.tabs.usedBy }));
    expect(screen.getByText(copy.usedIn)).toBeTruthy();
    expect(screen.getAllByRole("tabpanel")).toHaveLength(1);
  });

  it("says on the Permissions granted tab that a connection holding no provider permissions has none", () => {
    renderPureUi(
      <IntegrationDetailSurface
        copy={copy}
        links={links}
        state={{ status: "ready", data: WEBHOOK_DETAIL }}
        busy={false}
        onReload={noop}
        onReauthorize={noop}
        onDisconnect={noop}
        onTest={noop}
        onPause={noop}
        onRegenerate={noop}
      />,
    );
    fireEvent.click(screen.getByRole("tab", { name: copy.tabs.permissions }));
    expect(screen.getByText(copy.tabs.permsEmpty)).toBeTruthy();
  });
  it("changes the address of a webhook in place: a refusal stays under the input, a saved address closes the editor", async () => {
    const onChangeAddress = vi
      .fn<(url: string) => Promise<string | null>>()
      .mockResolvedValueOnce("The address must use https.")
      .mockResolvedValueOnce(null);
    renderPureUi(
      <IntegrationDetailSurface
        copy={copy}
        links={links}
        state={{ status: "ready", data: WEBHOOK_DETAIL }}
        busy={false}
        onReload={noop}
        onReauthorize={noop}
        onDisconnect={noop}
        onTest={noop}
        onPause={noop}
        onRegenerate={noop}
        onChangeAddress={onChangeAddress}
      />,
    );
    fireEvent.click(
      screen.getByRole("button", { name: copy.changeAddress.open }),
    );
    const input = screen.getByRole("textbox", { name: copy.url });
    const save = screen.getByRole("button", {
      name: copy.changeAddress.save,
    }) as HTMLButtonElement;
    expect(save.disabled).toBe(true);

    fireEvent.change(input, {
      target: { value: "http://hooks.example.test/x" },
    });
    fireEvent.click(save);
    expect(await screen.findByRole("alert")).toBeTruthy();
    expect(onChangeAddress).toHaveBeenLastCalledWith(
      "http://hooks.example.test/x",
    );

    fireEvent.change(input, {
      target: { value: "https://hooks.example.test/y" },
    });
    fireEvent.click(save);
    await waitFor(() =>
      expect(screen.queryByRole("textbox", { name: copy.url })).toBeNull(),
    );
    expect(
      screen.getByRole("button", { name: copy.changeAddress.open }),
    ).toBeTruthy();
  });

  it("offers no address change where the actor or the connection state cannot change it", () => {
    renderPureUi(
      <IntegrationDetailSurface
        copy={copy}
        links={links}
        state={{ status: "ready", data: WEBHOOK_DETAIL }}
        busy={false}
        onReload={noop}
        onReauthorize={noop}
        onDisconnect={noop}
        onTest={noop}
        onPause={noop}
        onRegenerate={noop}
      />,
    );
    expect(
      screen.queryByRole("button", { name: copy.changeAddress.open }),
    ).toBeNull();
  });
});

describe("a workspace whose plan has no room for a connection", () => {
  const full = (plansLink: boolean) => {
    const data = listFixture();
    const [first, ...rest] = data.catalog;
    return {
      ...data,
      full: { plansLink },
      catalog: [{ ...first!, blocked: true }, ...rest],
    };
  };
  const draw = (plansLink: boolean) =>
    renderPureUi(
      <IntegrationsListSurface
        copy={copy}
        links={links}
        state={{ status: "ready", data: full(plansLink) }}
        onReload={noop}
        onConnect={noop}
      />,
    );

  it("says so on the card before any click and gives a billing reader the way to the plans", () => {
    const { container } = draw(true);
    expect(screen.getByText(copy.full.tag)).toBeTruthy();
    expect(screen.getByRole("link", { name: copy.full.plans })).toBeTruthy();
    expect(container.querySelectorAll('[data-f="plan-full"]')).toHaveLength(1);
  });

  it("tells anyone else whom to ask, with no way to the plans", () => {
    draw(false);
    expect(screen.getByText(new RegExp(copy.full.ask))).toBeTruthy();
    expect(screen.queryByRole("link", { name: copy.full.plans })).toBeNull();
  });
});
