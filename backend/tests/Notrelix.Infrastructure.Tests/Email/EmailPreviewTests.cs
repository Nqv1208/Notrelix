using Notrelix.Application.Common.Email;
using Notrelix.Application.Features.Collaboration.Notifications.ChatDigest;
using Notrelix.Application.Features.Collaboration.Public.Notifications;
using Notrelix.Infrastructure.Email;
using Notrelix.Infrastructure.Notifications.Email;

namespace Notrelix.Infrastructure.Tests.Email;

/// <summary>
/// Writes the final HTML of every email kind to the directory in EMAIL_PREVIEW_DIR so a designer can open the files in a browser.
/// Does nothing when the variable is not set.
/// </summary>
public sealed class EmailPreviewTests
{
    private const string LogoFile = "notrelix-mark.png";

    [Fact]
    public void WritesEveryEmailKindWhenAPreviewDirectoryIsSet()
    {
        var dir = Environment.GetEnvironmentVariable("EMAIL_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(dir))
            return;

        Directory.CreateDirectory(dir);
        var logo = FindLogo();
        if (logo is not null)
            File.Copy(logo, Path.Combine(dir, LogoFile), overwrite: true);

        // The preview opens from disk, so the logo is the copied file instead of the gateway address.
        var brand = new EmailBrand("https://app.notrelix.example", LogoFile);
        const string link = "https://app.notrelix.example/invite#token=sample";
        const string expires = "December 05, 2026";

        var kinds = new Dictionary<string, string>
        {
            ["forgot-password-otp"] = EmailTemplateService.ForgotPasswordOtp("Mai Linh", "482916"),
            ["registration-attempt"] = EmailTemplateService.RegistrationAttemptOnExistingAccount(),
            ["password-changed"] = EmailTemplateService.PasswordChanged("Mai Linh"),
            ["email-change-requested"] = EmailTemplateService.EmailChange("Mai Linh", "mai.linh@new-domain.example", confirmed: false),
            ["email-change-confirmed"] = EmailTemplateService.EmailChange("Mai Linh", "mai.linh@new-domain.example", confirmed: true),
            ["security-notice"] = EmailTemplateService.SecurityNotice(
                "Mai Linh", "Two-step verification turned on", "Two-step verification was turned on for your account.",
                "2026-11-30 09:14 UTC", "Chrome on macOS", "https://app.notrelix.example/"),
            ["welcome"] = EmailTemplateService.Welcome("Mai Linh", "https://app.notrelix.example/"),
            ["workspace-invitation"] = WorkspaceInvitationEmailMaterializer.RenderContent("guest@example.com", link, expires).BodyHtml,
            ["resource-invitation-board"] = ResourceInvitationEmailMaterializer.RenderContent(
                Resource("work-management.board", "Triển khai ERP Q4"), "guest@example.com", link, expires).BodyHtml,
            ["resource-invitation-page"] = ResourceInvitationEmailMaterializer.RenderContent(
                Resource("documents.page", "Runbook vận hành"), "guest@example.com", link, expires).BodyHtml,
            ["email-verification"] = EmailVerificationEmailMaterializer.RenderContent("mai.linh@example.com", "https://app.notrelix.example/verify-email#token=sample").BodyHtml,
            ["chat-digest"] = ChatDigestMessage.Render(
                "en",
                [
                    new ChatDigestLine("general", ChatNotificationReasons.Mention, "Can you review the Q4 rollout plan before standup?", "https://app.notrelix.example/workspaces/w/chat/s1"),
                    new ChatDigestLine(null, ChatNotificationReasons.DirectMessage, "Lunch at 12?", "https://app.notrelix.example/workspaces/w/chat/s2"),
                ],
                3,
                "https://app.notrelix.example/account/notifications").BodyHtml,
        };

        foreach (var (name, fragment) in kinds)
            File.WriteAllText(Path.Combine(dir, name + ".html"), BrandedEmailService.Brand(fragment, brand));

        Directory.GetFiles(dir, "*.html").Should().HaveCount(kinds.Count);
    }

    private static ResourceInvitationEmailPayload Resource(string kind, string name) =>
        new(Guid.NewGuid(), 1, new ProtectedSecretEnvelope("p"), DateTimeOffset.UtcNow, kind, name, "Mai Linh");

    private static string? FindLogo()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            var candidate = Path.Combine(dir, "frontend", "apps", "marketing", "public", "email", LogoFile);
            if (File.Exists(candidate))
                return candidate;
            dir = Path.GetDirectoryName(dir);
        }

        return null;
    }
}
