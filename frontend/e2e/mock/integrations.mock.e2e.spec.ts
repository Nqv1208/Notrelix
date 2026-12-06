import { expect, test } from "@playwright/test";

const scenario = process.env.VITE_MOCK_STATE ?? "default";
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const base = "/workspaces/mock-workspace-primary/integrations";

test.beforeEach(async ({ page }) => {
  test.skip(
    scenario !== "default" || persona !== "owner",
    "Assertions need the default world and the owner persona",
  );
  await page.addInitScript(() => {
    try {
      window.localStorage.setItem("notrelix-locale", "vi");
    } catch {
      // Private mode: the default locale applies.
    }
  });
});

test("the page starts with no connection and lists what can be added; a provider without configuration cannot be connected", async ({
  page,
}) => {
  await page.goto(base);
  await expect(page.getByText("Đang dùng 0")).toBeVisible();
  await expect(page.getByText("Chưa cấu hình")).toHaveCount(1);
  await expect(
    page.getByRole("button", { name: "Kết nối Google Calendar" }),
  ).toHaveCount(0);
  await expect(
    page.getByRole("button", { name: "Kết nối Webhook gửi đi" }),
  ).toBeVisible();
});

test("an outgoing webhook is connected, shows its secret once, and can be paused and resumed", async ({
  page,
}) => {
  await page.goto(base);
  await page.getByRole("button", { name: "Kết nối Webhook gửi đi" }).click();
  const dialog = page.getByRole("dialog", { name: "Kết nối Webhook gửi đi" });
  await dialog
    .getByLabel("Địa chỉ nhận")
    .fill("https://hooks.example.com/notrelix");
  await dialog.getByRole("button", { name: "Kết nối", exact: true }).click();
  const secret = page.getByRole("dialog", { name: "Secret ký" });
  await expect(secret).toBeVisible();
  await secret.getByRole("button", { name: "Xong" }).click();

  await page.getByRole("link", { name: "Mở Webhook gửi đi" }).first().click();
  await page.getByRole("button", { name: "Tạm dừng" }).click();
  await expect(page.getByRole("button", { name: "Tiếp tục" })).toBeVisible();
  await page.getByRole("button", { name: "Tiếp tục" }).click();
  await expect(page.getByRole("button", { name: "Tạm dừng" })).toBeVisible();
});

test("a test delivery says how it ended, and the delivery log keeps the row", async ({
  page,
}) => {
  await page.goto(base);
  await page.getByRole("button", { name: "Kết nối Webhook gửi đi" }).click();
  const dialog = page.getByRole("dialog", { name: "Kết nối Webhook gửi đi" });
  await dialog
    .getByLabel("Địa chỉ nhận")
    .fill("https://hooks.example.com/notrelix");
  await dialog.getByRole("button", { name: "Kết nối", exact: true }).click();
  await page
    .getByRole("dialog", { name: "Secret ký" })
    .getByRole("button", { name: "Xong" })
    .click();
  await page.getByRole("link", { name: "Mở Webhook gửi đi" }).first().click();

  await expect(page.getByText("Chưa có lần gửi nào")).toBeVisible();
  await page.getByRole("button", { name: "Gửi thử" }).click();
  await expect(
    page.getByText("Đã gửi thử. Hệ thống nhận trả về 200."),
  ).toBeVisible();
  await expect(page.getByText("200 · đã nhận")).toBeVisible();
});

test("a connected Slack shows the permissions it was granted", async ({
  page,
}) => {
  await page.goto(base);
  await page.getByRole("button", { name: "Kết nối Slack" }).click();
  await page
    .getByRole("dialog", { name: "Kết nối Slack" })
    .getByRole("button", { name: "Tiếp tục với Slack" })
    .click();
  await page.getByRole("link", { name: "Mở Slack" }).first().click();
  await expect(page.getByText("Quyền đã cấp")).toBeVisible();
  await expect(page.getByText("chat:write, channels:read")).toBeVisible();
});
