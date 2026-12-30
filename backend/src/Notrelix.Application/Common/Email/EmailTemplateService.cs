using static Notrelix.Application.Common.Email.EmailBlocks;

namespace Notrelix.Application.Common.Email;

/// <summary>
/// The identity emails as content fragments built from <see cref="EmailBlocks"/>. They carry no shell: the branded email sender
/// wraps every body once with <see cref="EmailLayout"/>.
/// </summary>
public static class EmailTemplateService
{
    public static string ForgotPasswordOtp(string userName, string otpCode) =>
        Preheader("Use this code to reset your password. It expires in 10 minutes.")
        + Heading("Reset your password")
        + Paragraph($"Hi {userName},")
        + ParagraphHtml($"We received a request to reset your password. Enter this code to continue. It expires in {Strong("10 minutes")}.")
        + Code(otpCode)
        + SmallPrint("If you didn't request a password reset, you can safely ignore this email.");

    public static string RegistrationAttemptOnExistingAccount() =>
        Preheader("Someone tried to create a Notrelix account with your email address. Nothing was changed.")
        + Heading("Someone tried to register with your email")
        + Paragraph("Someone tried to create a Notrelix account with this email address, but an account already exists. Nothing was changed.")
        + Paragraph("If it was you, sign in with your existing account, or choose \"Forgot password\" on the sign-in page to set a new password.")
        + SmallPrint("If it was not you, you can ignore this email.");

    public static string PasswordChanged(string userName) =>
        Preheader("Your Notrelix password was changed.")
        + Heading("Your password was changed")
        + Paragraph($"Hi {userName},")
        + Paragraph("Your password has been successfully changed. All active sessions have been revoked for security. Sign in again with your new password.")
        + Callout("If you did not make this change, contact our support team immediately.", EmailTone.Warning);

    public static string EmailChange(string userName, string newEmail, bool confirmed) =>
        Preheader(confirmed ? "The sign-in email of your Notrelix account was changed." : "A change of your sign-in email was requested.")
        + Heading(confirmed ? "Your sign-in email was changed" : "Sign-in email change requested")
        + Paragraph($"Hi {userName},")
        + Paragraph(confirmed
            ? "The sign-in email of your account is now:"
            : "A change of the sign-in email of your account was requested. Your current address keeps working until the new one is confirmed.")
        + Facts([("New email", newEmail)])
        + Paragraph(confirmed
            ? "All devices were signed out. Sign in again with the new address."
            : "No other action is needed if this was you.")
        + Callout("If you did not do this, change your password and contact our support team immediately.", EmailTone.Warning);

    /// <summary>The plain mail after a security change: what, when, from which device, and a link; no secret.</summary>
    public static string SecurityNotice(string userName, string headline, string detail, string whenUtc, string device, string link) =>
        Preheader(detail)
        + Heading(headline)
        + Paragraph($"Hi {userName},")
        + Paragraph(detail)
        + Facts([("When", whenUtc), ("Device", device)])
        + Callout("If this was not you, open Notrelix, go to Account → Security, change your password and sign out the other devices, then contact our support team.", EmailTone.Warning)
        + SmallPrint("If this was you, no action is needed.")
        + Button("Open Notrelix", link);

    /// <summary>The warning about the card on file; it names who can fix it and links to the billing page.</summary>
    public static string PaymentMethodNotice(string userName, string headline, string detail, string cardLabel, string link) =>
        Preheader(detail)
        + Heading(headline)
        + Paragraph($"Hi {userName},")
        + Paragraph(detail)
        + Facts([("Card", cardLabel)])
        + Paragraph("People who manage billing can update it from Plans and billing.")
        + Button("Open billing", link);

    public static string BillingReminder(string userName, string headline, string detail, string link) =>
        Preheader(detail)
        + Heading(headline)
        + Paragraph($"Hi {userName},")
        + Paragraph(detail)
        + Button("Open billing", link);

    /// <summary>The welcome mail; the "Open Notrelix" button is there only when the app address is known.</summary>
    public static string Welcome(string displayName, string? appUrl) =>
        Preheader("Welcome to Notrelix. Your account is ready.")
        + Heading("Welcome to Notrelix")
        + Paragraph($"Hi {displayName},")
        + Paragraph("We're excited to have you on board. Get started by exploring our features and creating your first project.")
        + (IsSafeUrl(appUrl) ? Button("Open Notrelix", appUrl!) : string.Empty);
}
