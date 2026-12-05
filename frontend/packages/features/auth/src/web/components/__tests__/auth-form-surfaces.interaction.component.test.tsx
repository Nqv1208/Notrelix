import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";

import {
  AUTH_PERSONAL_EMAIL,
  authForgotScenario,
  authInviteScenario,
  authRegisterDefaultScenario,
  authRegisterErrorScenario,
  authRegisterPendingScenario,
  authRegisterSentScenario,
  authResetScenario,
  authSignInScenario,
  authSsoStep,
  authVerifyEmailScenario,
} from "../../../verification/auth-ui-fixtures";
import { PASSWORD_MIN_LENGTH } from "../../../core/schemas/password-policy";
import { authCopy } from "../../copy/auth.copy";
import { fillAuthCopy } from "../../copy/fill-auth-copy";
import { AuthForgotSurface } from "../auth-forgot-surface";
import { AuthInviteSurface } from "../auth-invite-surface";
import { AuthRegisterFormSurface } from "../auth-form-surfaces";
import { AuthResetSurface } from "../auth-reset-surface";
import { AuthShell } from "../auth-shell";
import { AuthSignInSurface } from "../auth-sign-in-surface";
import { AuthVerifyEmailSurface } from "../auth-verify-email-surface";

const copy = authCopy("vi");
const NEW_PASSWORD = `Pw-${"a".repeat(12)}`;

describe("auth sign-in surface", () => {
  it("FUI[auth.sign-in:email] asks for the email, rejects a malformed one and continues with a good one", () => {
    const onContinue = vi.fn();
    renderPureUi(<AuthSignInSurface {...authSignInScenario({ onContinue })} />);
    const field = screen.getByLabelText(copy.email.label);
    fireEvent.change(field, { target: { value: "khong-phai-email" } });
    fireEvent.click(screen.getByRole("button", { name: copy.email.continue }));
    expect(onContinue).not.toHaveBeenCalled();
    expect(screen.getByRole("alert").textContent).toContain(copy.email.invalid);
    fireEvent.change(field, { target: { value: "  ten@congty.vn " } });
    fireEvent.click(screen.getByRole("button", { name: copy.email.continue }));
    expect(onContinue).toHaveBeenCalledWith("ten@congty.vn");
  });

  it("FUI[auth.sign-in:providers] offers GitHub, Google and Microsoft, in that order, and a way to create a workspace", () => {
    const onProvider = vi.fn();
    const onCreateWorkspace = vi.fn();
    renderPureUi(
      <AuthSignInSurface
        {...authSignInScenario({ onProvider, onCreateWorkspace })}
      />,
    );
    const offered = screen
      .getAllByRole("button")
      .map((button) => button.textContent)
      .filter((text) =>
        [copy.email.github, copy.email.google, copy.email.microsoft].includes(
          text ?? "",
        ),
      );
    expect(offered).toEqual([
      copy.email.github,
      copy.email.google,
      copy.email.microsoft,
    ]);
    fireEvent.click(screen.getByRole("button", { name: copy.email.github }));
    fireEvent.click(screen.getByRole("button", { name: copy.email.google }));
    fireEvent.click(screen.getByRole("button", { name: copy.email.microsoft }));
    expect(onProvider.mock.calls).toEqual([
      ["github"],
      ["google"],
      ["microsoft"],
    ]);
    fireEvent.click(
      screen.getByRole("button", { name: copy.email.createWorkspace }),
    );
    expect(onCreateWorkspace).toHaveBeenCalledTimes(1);
  });

  it("FUI[auth.sign-in:pending] keeps the form from being sent twice while it waits", () => {
    renderPureUi(
      <AuthSignInSurface {...authSignInScenario({ pending: true })} />,
    );
    expect(
      screen
        .getByRole("button", { name: copy.email.checking })
        .hasAttribute("disabled"),
    ).toBe(true);
    expect(
      screen
        .getByRole("button", { name: copy.email.google })
        .hasAttribute("disabled"),
    ).toBe(true);
  });

  it("FUI[auth.sign-in:password] sends the password, shows it on request and goes back to change the email or sign in another way", () => {
    const onSubmitPassword = vi.fn();
    const onChangeEmail = vi.fn();
    const onForgot = vi.fn();
    const onBack = vi.fn();
    renderPureUi(
      <AuthSignInSurface
        {...authSignInScenario({
          step: { kind: "password", email: AUTH_PERSONAL_EMAIL },
          onSubmitPassword,
          onChangeEmail,
          onForgot,
          onBack,
        })}
      />,
    );
    // The email stays in its own (now read-only) field above the password.
    const emailField = screen.getByDisplayValue(AUTH_PERSONAL_EMAIL);
    expect(emailField.hasAttribute("readonly")).toBe(true);
    const field = screen.getByLabelText(
      copy.password.label,
    ) as HTMLInputElement;
    expect(field.type).toBe("password");
    fireEvent.click(screen.getByRole("button", { name: copy.password.show }));
    expect(field.type).toBe("text");
    fireEvent.change(field, { target: { value: "mat-khau-cua-toi" } });
    fireEvent.click(screen.getByRole("button", { name: copy.password.signIn }));
    expect(onSubmitPassword).toHaveBeenCalledWith("mat-khau-cua-toi");
    fireEvent.click(
      screen.getByRole("button", { name: copy.password.changeLabel }),
    );
    fireEvent.click(screen.getByRole("button", { name: copy.password.forgot }));
    fireEvent.click(screen.getByRole("button", { name: copy.password.other }));
    expect(onChangeEmail).toHaveBeenCalledTimes(1);
    expect(onForgot).toHaveBeenCalledTimes(1);
    expect(onBack).toHaveBeenCalledTimes(1);
  });

  it("FUI[auth.sign-in:email] keeps the closed password field disabled, so nothing is typed into it before its step", () => {
    renderPureUi(<AuthSignInSurface {...authSignInScenario()} />);
    const field = screen.getByLabelText(
      copy.password.label,
    ) as HTMLInputElement;
    expect(field.disabled).toBe(true);
  });

  it("FUI[auth.sign-in:locked] answers a locked attempt with the generic refusal and the lock notice", () => {
    renderPureUi(
      <AuthSignInSurface
        {...authSignInScenario({
          step: {
            kind: "password",
            email: AUTH_PERSONAL_EMAIL,
            error: null,
            lockedSeconds: 48,
          },
        })}
      />,
    );
    expect(screen.getByRole("alert").textContent).toContain(
      copy.password.wrong,
    );
    expect(
      (
        screen.getByLabelText(copy.password.label) as HTMLInputElement
      ).getAttribute("aria-invalid"),
    ).toBe("true");
    expect(screen.getByRole("status").textContent).toContain(
      fillAuthCopy(copy.password.lockTitle, { seconds: 48 }),
    );
  });

  it("FUI[auth.sign-in:wrong] says the password is wrong and never counts tries", () => {
    renderPureUi(
      <AuthSignInSurface
        {...authSignInScenario({
          step: {
            kind: "password",
            email: AUTH_PERSONAL_EMAIL,
            error: "wrong",
          },
        })}
      />,
    );
    expect(screen.getByRole("alert").textContent).toContain(
      copy.password.wrong,
    );
    expect(screen.queryByText(/lần thử/)).toBeNull();
    expect(
      screen.getByLabelText(copy.password.label).getAttribute("aria-invalid"),
    ).toBe("true");
  });

  it("FUI[auth.sign-in:locked] shows the lock card and a button that waits, with the time left", () => {
    const onSubmitPassword = vi.fn();
    renderPureUi(
      <AuthSignInSurface
        {...authSignInScenario({
          step: {
            kind: "password",
            email: AUTH_PERSONAL_EMAIL,
            error: null,
            lockedSeconds: 48,
          },
          onSubmitPassword,
        })}
      />,
    );
    expect(screen.getByText("Thử lại sau 48 giây")).toBeTruthy();
    const button = screen.getByRole("button", {
      name: /Đăng nhập, mở lại sau 48 giây/,
    });
    expect(button.hasAttribute("disabled")).toBe(true);
    expect(button.textContent).toContain("0:48");
    fireEvent.submit(button.closest("form") as HTMLFormElement);
    expect(onSubmitPassword).not.toHaveBeenCalled();
  });

  it("FUI[auth.sign-in:sso] names the company and its provider and goes on to the provider", () => {
    const onSso = vi.fn();
    const onChangeEmail = vi.fn();
    renderPureUi(
      <AuthSignInSurface
        {...authSignInScenario({ step: authSsoStep, onSso, onChangeEmail })}
      />,
    );
    expect(screen.getByRole("heading", { level: 1 }).textContent).toContain(
      "Minh An Group dùng đăng nhập một lần qua Microsoft Entra",
    );
    fireEvent.click(
      screen.getByRole("button", { name: "Tiếp tục với Minh An Group" }),
    );
    fireEvent.click(screen.getByRole("button", { name: copy.sso.other }));
    expect(onSso).toHaveBeenCalledTimes(1);
    expect(onChangeEmail).toHaveBeenCalledTimes(1);
  });

  it("FUI[auth.sign-in:otp] takes six digits one by one or pasted, backs up with Backspace and verifies", () => {
    const onVerify = vi.fn();
    renderPureUi(
      <AuthSignInSurface
        {...authSignInScenario({
          step: { kind: "otp", email: AUTH_PERSONAL_EMAIL },
          onVerify,
        })}
      />,
    );
    const verify = screen.getByRole("button", { name: copy.otp.verify });
    expect(verify.hasAttribute("disabled")).toBe(true);
    const box = (index: number) =>
      screen.getByLabelText(`Số ${index} trên 6`) as HTMLInputElement;
    fireEvent.change(box(1), { target: { value: "4" } });
    expect(document.activeElement).toBe(box(2));
    fireEvent.keyDown(box(2), { key: "Backspace" });
    expect(box(1).value).toBe("");
    // Pasting six digits into the first box fills them all.
    fireEvent.paste(box(1), {
      clipboardData: { getData: () => "482 931" },
    });
    expect([1, 2, 3, 4, 5, 6].map((index) => box(index).value).join("")).toBe(
      "482931",
    );
    fireEvent.click(verify);
    expect(onVerify).toHaveBeenCalledWith({ code: "482931" });
  });

  it("FUI[auth.sign-in:otp-backup] asks for a backup code instead and says when a code is wrong", () => {
    const onVerify = vi.fn();
    const onToggleBackup = vi.fn();
    renderPureUi(
      <AuthSignInSurface
        {...authSignInScenario({
          step: {
            kind: "otp",
            email: AUTH_PERSONAL_EMAIL,
            backup: true,
            error: "wrong",
          },
          onVerify,
          onToggleBackup,
        })}
      />,
    );
    fireEvent.change(screen.getByLabelText(copy.otp.backupLegend), {
      target: { value: "BK7Q-M2XN-91TD" },
    });
    fireEvent.click(screen.getByRole("button", { name: copy.otp.verify }));
    expect(onVerify).toHaveBeenCalledWith({ code: "BK7Q-M2XN-91TD" });
    expect(screen.getByRole("alert").textContent).toContain(copy.otp.wrong);
    fireEvent.click(screen.getByRole("button", { name: copy.otp.useApp }));
    expect(onToggleBackup).toHaveBeenCalledTimes(1);
  });
});

describe("auth forgot-password surface", () => {
  it("FUI[auth.forgot:ask] asks for the email, rejects a malformed one and sends a good one", () => {
    const onSend = vi.fn();
    const onBack = vi.fn();
    renderPureUi(
      <AuthForgotSurface {...authForgotScenario({ onSend, onBack })} />,
    );
    const field = screen.getByLabelText(copy.forgot.label);
    fireEvent.change(field, { target: { value: "sai" } });
    fireEvent.click(screen.getByRole("button", { name: copy.forgot.send }));
    expect(onSend).not.toHaveBeenCalled();
    expect(screen.getByRole("alert").textContent).toContain(
      copy.forgot.invalid,
    );
    fireEvent.change(field, { target: { value: AUTH_PERSONAL_EMAIL } });
    fireEvent.click(screen.getByRole("button", { name: copy.forgot.send }));
    expect(onSend).toHaveBeenCalledWith(AUTH_PERSONAL_EMAIL);
    fireEvent.click(screen.getByRole("button", { name: copy.forgot.back }));
    expect(onBack).toHaveBeenCalledTimes(1);
  });

  it("FUI[auth.forgot:sent] sends the person on to the code with the email", () => {
    const onEnterCode = vi.fn();
    renderPureUi(
      <AuthForgotSurface
        {...authForgotScenario({
          step: { kind: "sent", email: AUTH_PERSONAL_EMAIL, resendSeconds: 42 },
          onEnterCode,
        })}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: copy.sent.enterCode }));
    expect(onEnterCode).toHaveBeenCalledWith(AUTH_PERSONAL_EMAIL);
  });

  it("FUI[auth.forgot:sent] never says whether the email has an account, waits before sending again and then lets it", () => {
    const onResend = vi.fn();
    const { rerender } = renderPureUi(
      <AuthForgotSurface
        {...authForgotScenario({
          step: { kind: "sent", email: AUTH_PERSONAL_EMAIL, resendSeconds: 42 },
          onResend,
        })}
      />,
    );
    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(
      copy.sent.title,
    );
    expect(screen.getByText(/Nếu email có tài khoản/)).toBeTruthy();
    const wait = screen.getByRole("button", {
      name: /Gửi lại, dùng được sau 42 giây/,
    });
    expect(wait.hasAttribute("disabled")).toBe(true);
    expect(wait.textContent).toContain("0:42");
    rerender(
      <AuthForgotSurface
        {...authForgotScenario({
          step: { kind: "sent", email: AUTH_PERSONAL_EMAIL, resendSeconds: 0 },
          onResend,
        })}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: copy.sent.resend }));
    expect(onResend).toHaveBeenCalledTimes(1);
  });
});

describe("auth forgot-password surface, request limit", () => {
  it("FUI[auth.forgot:limited] says the limit was reached on the ask step and on the sent step, and keeps the person where they are", () => {
    const { rerender } = renderPureUi(
      <AuthForgotSurface
        {...authForgotScenario({ step: { kind: "ask", error: "limited" } })}
      />,
    );
    expect(screen.getByRole("alert").textContent).toContain(
      copy.forgot.limited,
    );
    expect(screen.getByLabelText(copy.forgot.label)).toBeTruthy();
    rerender(
      <AuthForgotSurface
        {...authForgotScenario({
          step: {
            kind: "sent",
            email: AUTH_PERSONAL_EMAIL,
            resendSeconds: 0,
            error: "limited",
          },
        })}
      />,
    );
    expect(screen.getByRole("alert").textContent).toContain(copy.sent.limited);
    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(
      copy.sent.title,
    );
  });
});

describe("auth verify-email surface", () => {
  it("FUI[auth.verify-email:confirm] says it is confirming, then that the email is confirmed and continues", () => {
    const onContinue = vi.fn();
    const { rerender } = renderPureUi(
      <AuthVerifyEmailSurface
        {...authVerifyEmailScenario({ step: { kind: "confirming" } })}
      />,
    );
    expect(screen.getByRole("status").textContent).toContain(
      copy.verifyEmail.confirmingTitle,
    );
    rerender(
      <AuthVerifyEmailSurface
        {...authVerifyEmailScenario({ step: { kind: "done" }, onContinue })}
      />,
    );
    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(
      copy.verifyEmail.doneTitle,
    );
    fireEvent.click(
      screen.getByRole("button", { name: copy.verifyEmail.continue }),
    );
    expect(onContinue).toHaveBeenCalledTimes(1);
  });

  it("FUI[auth.verify-email:resend] offers a new link for a dead link, rejects a malformed email, sends a good one and goes back", () => {
    const onResend = vi.fn();
    const onBack = vi.fn();
    renderPureUi(
      <AuthVerifyEmailSurface
        {...authVerifyEmailScenario({
          step: { kind: "failed" },
          onResend,
          onBack,
        })}
      />,
    );
    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(
      copy.verifyEmail.failedTitle,
    );
    const field = screen.getByLabelText(copy.verifyEmail.label);
    fireEvent.change(field, { target: { value: "sai" } });
    fireEvent.click(
      screen.getByRole("button", { name: copy.verifyEmail.send }),
    );
    expect(onResend).not.toHaveBeenCalled();
    expect(screen.getByRole("alert").textContent).toContain(
      copy.verifyEmail.invalid,
    );
    fireEvent.change(field, { target: { value: AUTH_PERSONAL_EMAIL } });
    fireEvent.click(
      screen.getByRole("button", { name: copy.verifyEmail.send }),
    );
    expect(onResend).toHaveBeenCalledWith(AUTH_PERSONAL_EMAIL);
    fireEvent.click(
      screen.getByRole("button", { name: copy.verifyEmail.back }),
    );
    expect(onBack).toHaveBeenCalledTimes(1);
  });
});

describe("auth verify email: sending again", () => {
  it("FUI[auth.verify-email:resend] waits with the time left after a new link went out, and says when asking is refused", () => {
    const { rerender } = renderPureUi(
      <AuthVerifyEmailSurface
        {...authVerifyEmailScenario({
          step: { kind: "failed" },
          sent: true,
          resendSeconds: 42,
        })}
      />,
    );
    const wait = screen.getByRole("button", { name: /dùng được sau 42 giây/ });
    expect(wait.hasAttribute("disabled")).toBe(true);
    expect(wait.textContent).toContain("0:42");
    rerender(
      <AuthVerifyEmailSurface
        {...authVerifyEmailScenario({
          step: { kind: "failed" },
          error: "limited",
        })}
      />,
    );
    expect(screen.getByRole("alert").textContent).toContain(
      copy.verifyEmail.limited,
    );
  });
});

describe("auth invite surface", () => {
  it("FUI[auth.invite:accept] shows who invited, the guest level and its end, keeps the email fixed and checks the name and password", () => {
    const onAccept = vi.fn();
    renderPureUi(<AuthInviteSurface {...authInviteScenario({ onAccept })} />);
    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(
      "Nguyễn Thu Hà mời bạn vào board Triển khai ERP Q4 của Minh An Group",
    );
    expect(
      screen.getByText(/Khách · Có thể sửa · đến 31\/01\/2027/),
    ).toBeTruthy();
    const email = screen.getByLabelText(
      copy.invite.emailLabel,
    ) as HTMLInputElement;
    expect(email.readOnly).toBe(true);
    const accept = screen.getByRole("button", { name: copy.invite.accept });
    fireEvent.change(screen.getByLabelText(copy.invite.passwordLabel), {
      target: { value: "ngan" },
    });
    fireEvent.click(accept);
    expect(onAccept).not.toHaveBeenCalled();
    expect(
      screen.getByText(
        fillAuthCopy(copy.invite.passwordShort, { count: PASSWORD_MIN_LENGTH }),
      ),
    ).toBeTruthy();
    // The minimum is the backend policy (8): seven characters are refused, eight pass.
    fireEvent.change(screen.getByLabelText(copy.invite.passwordLabel), {
      target: { value: "x".repeat(PASSWORD_MIN_LENGTH - 1) },
    });
    fireEvent.click(accept);
    expect(onAccept).not.toHaveBeenCalled();
    fireEvent.change(screen.getByLabelText(copy.invite.passwordLabel), {
      target: { value: "mot-mat-khau-du-dai" },
    });
    fireEvent.click(accept);
    expect(onAccept).toHaveBeenCalledWith({
      name: "Đặng Minh Tuấn",
      password: "mot-mat-khau-du-dai",
    });
  });

  it("FUI[auth.invite:phone] opens as a card without a form; Chấp nhận shows the name and the password, and the same press then creates the account", () => {
    const width = window.innerWidth;
    window.innerWidth = 390;
    try {
      const onAccept = vi.fn();
      renderPureUi(<AuthInviteSurface {...authInviteScenario({ onAccept })} />);
      expect(screen.queryByLabelText(copy.invite.passwordLabel)).toBeNull();
      expect(screen.getByText("tuan@doitac-erp.vn")).toBeTruthy();
      fireEvent.click(
        screen.getByRole("button", { name: copy.invite.mobile.accept }),
      );
      expect(onAccept).not.toHaveBeenCalled();
      fireEvent.change(screen.getByLabelText(copy.invite.passwordLabel), {
        target: { value: "mot-mat-khau-du-dai" },
      });
      fireEvent.click(
        screen.getByRole("button", { name: copy.invite.mobile.accept }),
      );
      expect(onAccept).toHaveBeenCalledWith({
        name: "Đặng Minh Tuấn",
        password: "mot-mat-khau-du-dai",
      });
    } finally {
      window.innerWidth = width;
    }
  });

  it("FUI[auth.invite:decline] declines, or signs in to accept with an existing account", () => {
    const onDecline = vi.fn();
    const onSignIn = vi.fn();
    renderPureUi(
      <AuthInviteSurface {...authInviteScenario({ onDecline, onSignIn })} />,
    );
    fireEvent.click(screen.getByRole("button", { name: copy.invite.decline }));
    fireEvent.click(
      screen.getByRole("button", { name: copy.invite.signInToAccept }),
    );
    expect(onDecline).toHaveBeenCalledTimes(1);
    expect(onSignIn).toHaveBeenCalledTimes(1);
  });

  it("FUI[auth.invite:gone] says an expired, used or missing invitation cannot be used and goes to sign-in", () => {
    const onToSignIn = vi.fn();
    const { rerender } = renderPureUi(
      <AuthInviteSurface
        {...authInviteScenario({
          view: { kind: "gone", reason: "expired", orgName: "Minh An Group" },
          onToSignIn,
        })}
      />,
    );
    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(
      copy.gone.expiredTitle,
    );
    expect(screen.getByText(/Lời mời đến Minh An Group/)).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: copy.gone.toSignIn }));
    expect(onToSignIn).toHaveBeenCalledTimes(1);
    for (const [reason, title] of [
      ["used", copy.gone.usedTitle],
      ["missing", copy.gone.missingTitle],
    ] as const) {
      rerender(
        <AuthInviteSurface
          {...authInviteScenario({
            view: { kind: "gone", reason, orgName: null },
          })}
        />,
      );
      expect(screen.getByRole("heading", { level: 1 }).textContent).toBe(title);
    }
  });
});

describe("auth shell", () => {
  it("FUI[auth.sign-in:language] switches the language from the footer", () => {
    const onLocaleChange = vi.fn();
    renderPureUi(
      <AuthShell copy={copy} locale="vi" onLocaleChange={onLocaleChange}>
        <p>form</p>
      </AuthShell>,
    );
    const group = screen.getByRole("group", { name: copy.shell.language });
    expect(
      within(group)
        .getByRole("button", { name: copy.shell.vi })
        .getAttribute("aria-pressed"),
    ).toBe("true");
    fireEvent.click(within(group).getByRole("button", { name: copy.shell.en }));
    expect(onLocaleChange).toHaveBeenCalledWith("en");
  });
});

describe("auth register surface", () => {
  const fill = (label: string, value: string) =>
    fireEvent.change(screen.getByLabelText(label), { target: { value } });
  const fillAll = (password = NEW_PASSWORD) => {
    fill(copy.register.firstName, "Ada");
    fill(copy.register.lastName, "Lovelace");
    fill(copy.register.email, " ada@notrelix.dev ");
    fill(copy.register.password, password);
    fireEvent.click(screen.getByLabelText(/Tôi đồng ý/));
  };
  const submit = () =>
    fireEvent.click(screen.getByRole("button", { name: copy.register.submit }));

  it("FUI[auth.register:submit] submits the trimmed values through the injected callback", () => {
    const onSubmit = vi.fn();
    renderPureUi(
      <AuthRegisterFormSurface
        {...authRegisterDefaultScenario({ onSubmit })}
      />,
    );
    fillAll();
    submit();
    expect(onSubmit).toHaveBeenCalledWith({
      firstName: "Ada",
      lastName: "Lovelace",
      email: "ada@notrelix.dev",
      password: NEW_PASSWORD,
    });
  });

  it("FUI[auth.register:submit] refuses an empty form and names each missing field", () => {
    const onSubmit = vi.fn();
    renderPureUi(
      <AuthRegisterFormSurface
        {...authRegisterDefaultScenario({ onSubmit })}
      />,
    );
    submit();
    expect(onSubmit).not.toHaveBeenCalled();
    for (const message of [
      copy.register.firstRequired,
      copy.register.lastRequired,
      copy.register.emailInvalid,
      copy.register.termsRequired,
    ])
      expect(screen.getByText(message)).toBeTruthy();
    expect(
      screen.getByText(
        copy.register.passwordShort.replace(
          "{{count}}",
          String(PASSWORD_MIN_LENGTH),
        ),
      ),
    ).toBeTruthy();
  });

  it("FUI[auth.register:submit] refuses a password one character short and takes the minimum", () => {
    const onSubmit = vi.fn();
    renderPureUi(
      <AuthRegisterFormSurface
        {...authRegisterDefaultScenario({ onSubmit })}
      />,
    );
    fillAll("x".repeat(PASSWORD_MIN_LENGTH - 1));
    submit();
    expect(onSubmit).not.toHaveBeenCalled();
    fill(copy.register.password, "x".repeat(PASSWORD_MIN_LENGTH));
    submit();
    expect(onSubmit).toHaveBeenCalledTimes(1);
  });

  it("FUI[auth.register:submit] refuses a form whose terms are not agreed", () => {
    const onSubmit = vi.fn();
    renderPureUi(
      <AuthRegisterFormSurface
        {...authRegisterDefaultScenario({ onSubmit })}
      />,
    );
    fillAll();
    fireEvent.click(screen.getByLabelText(/Tôi đồng ý/));
    submit();
    expect(onSubmit).not.toHaveBeenCalled();
    expect(screen.getByText(copy.register.termsRequired)).toBeTruthy();
  });

  it("FUI[auth.register:submit] shows the server's word under the field, a limit and an unreachable server", () => {
    const { rerender } = renderPureUi(
      <AuthRegisterFormSurface
        {...authRegisterDefaultScenario({
          step: { kind: "form", fieldErrors: { password: "Too weak." } },
        })}
      />,
    );
    expect(screen.getByText("Too weak.")).toBeTruthy();
    rerender(
      <AuthRegisterFormSurface
        {...authRegisterDefaultScenario({
          step: { kind: "form", error: "limited" },
        })}
      />,
    );
    expect(screen.getByText(copy.register.limited)).toBeTruthy();
    rerender(<AuthRegisterFormSurface {...authRegisterErrorScenario()} />);
    expect(screen.getByText(copy.register.unreachable)).toBeTruthy();
  });

  it("FUI[auth.register:submit] disables the button while the request is pending", () => {
    renderPureUi(
      <AuthRegisterFormSurface {...authRegisterPendingScenario()} />,
    );
    const button = screen.getByRole("button", {
      name: copy.register.submitting,
    }) as HTMLButtonElement;
    expect(button.disabled).toBe(true);
  });

  it("FUI[auth.register:sent] says the same neutral thing and offers sign-in and another email", () => {
    const onSignIn = vi.fn();
    const onOtherEmail = vi.fn();
    renderPureUi(
      <AuthRegisterFormSurface
        {...authRegisterSentScenario()}
        onSignIn={onSignIn}
        onOtherEmail={onOtherEmail}
      />,
    );
    expect(
      screen.getByRole("heading", { name: copy.register.sentTitle }),
    ).toBeTruthy();
    expect(screen.getByRole("status").textContent).toContain(
      AUTH_PERSONAL_EMAIL,
    );
    fireEvent.click(
      screen.getByRole("button", { name: copy.register.sentSignIn }),
    );
    fireEvent.click(
      screen.getByRole("button", { name: copy.register.sentOther }),
    );
    expect(onSignIn).toHaveBeenCalledTimes(1);
    expect(onOtherEmail).toHaveBeenCalledTimes(1);
  });
});

describe("auth reset surface", () => {
  it("FUI[auth.reset:form] checks the three fields before it sends and sends them trimmed", () => {
    const onSubmit = vi.fn();
    renderPureUi(<AuthResetSurface {...authResetScenario({ onSubmit })} />);
    fireEvent.click(screen.getByRole("button", { name: copy.reset.submit }));
    expect(onSubmit).not.toHaveBeenCalled();
    expect(screen.getByText(copy.reset.invalidCode)).toBeTruthy();
    expect(screen.getByText(copy.reset.shortPassword)).toBeTruthy();
    fireEvent.change(screen.getByLabelText(copy.reset.codeLabel), {
      target: { value: "12ab34 5678" },
    });
    fireEvent.change(screen.getByLabelText(copy.reset.passwordLabel), {
      target: { value: NEW_PASSWORD },
    });
    fireEvent.click(screen.getByRole("button", { name: copy.reset.submit }));
    // Only digits are kept, at most six.
    expect(onSubmit).toHaveBeenCalledWith({
      email: AUTH_PERSONAL_EMAIL,
      code: "123456",
      newPassword: NEW_PASSWORD,
    });
  });

  it("FUI[auth.reset:refused] says the same thing for a wrong, used or expired code and offers a new one", () => {
    const onSendAgain = vi.fn();
    renderPureUi(
      <AuthResetSurface
        {...authResetScenario({ error: "rejected", onSendAgain })}
      />,
    );
    expect(screen.getByRole("alert").textContent).toContain(
      copy.reset.rejected,
    );
    fireEvent.click(screen.getByRole("button", { name: copy.reset.sendAgain }));
    expect(onSendAgain).toHaveBeenCalledWith(AUTH_PERSONAL_EMAIL);
  });

  it("FUI[auth.reset:pending] locks the button while the change is on its way", () => {
    renderPureUi(
      <AuthResetSurface {...authResetScenario({ pending: true })} />,
    );
    const button = screen.getByRole("button", { name: copy.reset.submitting });
    expect(button.hasAttribute("disabled")).toBe(true);
  });
});
