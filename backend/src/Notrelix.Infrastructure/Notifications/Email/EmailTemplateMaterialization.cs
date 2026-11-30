using System.Text.Json;
using Notrelix.Application.Common.Requests;
using Notrelix.Application.Common.Tokens;
using Notrelix.Application.Features.Notifications.Email;
using Notrelix.Application.Features.Notifications.WorkspaceInvitations.Abstractions;
using Notrelix.Domain.Identity.Tokens;
using Notrelix.Domain.Workspaces.Invitations;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Notifications;
using static Notrelix.Application.Common.Email.EmailBlocks;

namespace Notrelix.Infrastructure.Notifications.Email;

public sealed record RenderedEmail(
    string Subject,
    string BodyHtml,
    string? BodyText);

public interface IEmailTemplateMaterializer
{
    string TemplateKey { get; }
    int TemplateVersion { get; }

    Task<RenderedEmail?> MaterializeAsync(
        EmailOutboxMessage message,
        CancellationToken cancellationToken);
}

public interface IEmailTemplateMaterializerRegistry
{
    IEmailTemplateMaterializer? Find(string templateKey, int templateVersion);
}

public sealed class EmailTemplateMaterializerRegistry : IEmailTemplateMaterializerRegistry
{
    private readonly IReadOnlyDictionary<string, IEmailTemplateMaterializer> _materializers;

    public EmailTemplateMaterializerRegistry(
        IEnumerable<IEmailTemplateMaterializer> materializers)
    {
        _materializers = materializers.ToDictionary(
            x => Key(x.TemplateKey, x.TemplateVersion),
            StringComparer.OrdinalIgnoreCase);
    }

    public IEmailTemplateMaterializer? Find(string templateKey, int templateVersion)
        => _materializers.GetValueOrDefault(Key(templateKey, templateVersion));

    private static string Key(string templateKey, int templateVersion)
        => $"{templateKey}:{templateVersion}";
}

/// <summary>
/// Shared validation for the two invitation email templates: the message renders
/// only while its invitation is still the pending one with the same token
/// generation, expiry and token, so a revoked, accepted, resent or expired
/// invitation never produces a usable link.
/// </summary>
public abstract class InvitationEmailMaterializerBase : IEmailTemplateMaterializer
{
    private readonly ApplicationDbContext _context;
    private readonly ISecretEncryptor _secretEncryptor;
    private readonly IWorkspaceInvitationLinkBuilder _linkBuilder;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IOneTimeTokenService _tokenService;

    protected InvitationEmailMaterializerBase(
        ApplicationDbContext context,
        ISecretEncryptor secretEncryptor,
        IWorkspaceInvitationLinkBuilder linkBuilder,
        IDateTimeProvider dateTimeProvider,
        IOneTimeTokenService tokenService)
    {
        _context = context;
        _secretEncryptor = secretEncryptor;
        _linkBuilder = linkBuilder;
        _dateTimeProvider = dateTimeProvider;
        _tokenService = tokenService;
    }

    public abstract string TemplateKey { get; }
    public int TemplateVersion => 1;

    protected sealed record InvitationEnvelope(
        Guid InvitationId,
        int TokenGeneration,
        ProtectedSecretEnvelope ProtectedToken,
        DateTimeOffset ExpiresAt);

    protected abstract InvitationEnvelope? ReadEnvelope(JsonDocument? templateData);

    protected abstract RenderedEmail Render(
        JsonDocument? templateData,
        WorkspaceInvitation invitation,
        string link,
        string expires);

    public async Task<RenderedEmail?> MaterializeAsync(
        EmailOutboxMessage message,
        CancellationToken cancellationToken)
    {
        var payload = ReadEnvelope(message.TemplateDataJson);
        if (payload is null)
            return null;

        var invitation = await _context.WorkspaceInvitations
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == payload.InvitationId, cancellationToken);
        var now = _dateTimeProvider.UtcNow;

        if (invitation is null
            || invitation.Status != WorkspaceInvitationStatus.Pending
            || now >= invitation.ExpiresAt
            || invitation.TokenGeneration != payload.TokenGeneration
            || !SameDatabaseInstant(invitation.ExpiresAt, payload.ExpiresAt))
        {
            return null;
        }

        string rawToken;
        try
        {
            rawToken = _secretEncryptor.Unprotect(
                payload.ProtectedToken.Value,
                OneTimeTokenProtectionPurposes.WorkspaceInvitation);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }

        ParsedOneTimeToken parsedToken;
        try
        {
            parsedToken = _tokenService.ParseAndHash(
                rawToken,
                TokenPurpose.WorkspaceInvitation);
        }
        catch (InvalidOneTimeTokenException)
        {
            return null;
        }

        if (parsedToken.TokenHash != invitation.Token.Value
            || parsedToken.HashVersion != invitation.HashVersion)
        {
            return null;
        }

        var link = _linkBuilder.Build(rawToken);
        var expires = invitation.ExpiresAt.ToString("MMMM dd, yyyy");
        return Render(message.TemplateDataJson, invitation, link, expires);
    }

    protected static T? Deserialize<T>(JsonDocument? document)
        => document is null
            ? default
            : document.Deserialize<T>();

    private static bool SameDatabaseInstant(
        DateTimeOffset left,
        DateTimeOffset right)
    {
        const long ticksPerMicrosecond = TimeSpan.TicksPerMicrosecond;
        return left.ToUniversalTime().Ticks / ticksPerMicrosecond
            == right.ToUniversalTime().Ticks / ticksPerMicrosecond;
    }
}

public sealed class WorkspaceInvitationEmailMaterializer : InvitationEmailMaterializerBase
{
    public WorkspaceInvitationEmailMaterializer(
        ApplicationDbContext context,
        ISecretEncryptor secretEncryptor,
        IWorkspaceInvitationLinkBuilder linkBuilder,
        IDateTimeProvider dateTimeProvider,
        IOneTimeTokenService tokenService)
        : base(context, secretEncryptor, linkBuilder, dateTimeProvider, tokenService)
    {
    }

    public override string TemplateKey => "workspace-invitation";

    protected override InvitationEnvelope? ReadEnvelope(JsonDocument? templateData)
    {
        var payload = Deserialize<WorkspaceInvitationEmailPayload>(templateData);
        return payload is null
            ? null
            : new InvitationEnvelope(payload.InvitationId, payload.TokenGeneration, payload.ProtectedToken, payload.ExpiresAt);
    }

    protected override RenderedEmail Render(
        JsonDocument? templateData,
        WorkspaceInvitation invitation,
        string link,
        string expires)
    {
        return RenderContent(invitation.Email, link, expires);
    }

    /// <summary>Renders the workspace-invitation email; every inserted value is HTML-encoded.</summary>
    public static RenderedEmail RenderContent(string recipientEmail, string link, string expires)
    {
        return new RenderedEmail(
            "You've been invited to join a workspace",
            Preheader("You've been invited to join a workspace on Notrelix.")
            + Heading("You've been invited to join a workspace")
            + Paragraph($"Hi {recipientEmail},")
            + Paragraph("You've been invited to join a workspace on Notrelix. Accept the invitation to get started.")
            + Button("Accept invitation", link)
            + SmallPrintHtml($"This invitation expires on {Strong(expires)}. If you didn't request it, you can safely ignore this email."),
            $"You've been invited to join a workspace. Accept it here: {link}");
    }
}

/// <summary>
/// Template for a resource invitation (WSP-026): names the Board or Page and the
/// person who invited the guest, instead of "a workspace".
/// </summary>
public sealed class ResourceInvitationEmailMaterializer : InvitationEmailMaterializerBase
{
    public const string Key = "resource-invitation";

    public ResourceInvitationEmailMaterializer(
        ApplicationDbContext context,
        ISecretEncryptor secretEncryptor,
        IWorkspaceInvitationLinkBuilder linkBuilder,
        IDateTimeProvider dateTimeProvider,
        IOneTimeTokenService tokenService)
        : base(context, secretEncryptor, linkBuilder, dateTimeProvider, tokenService)
    {
    }

    public override string TemplateKey => Key;

    protected override InvitationEnvelope? ReadEnvelope(JsonDocument? templateData)
    {
        var payload = Deserialize<ResourceInvitationEmailPayload>(templateData);
        return payload is null
            ? null
            : new InvitationEnvelope(payload.InvitationId, payload.TokenGeneration, payload.ProtectedToken, payload.ExpiresAt);
    }

    protected override RenderedEmail Render(
        JsonDocument? templateData,
        WorkspaceInvitation invitation,
        string link,
        string expires)
    {
        var payload = Deserialize<ResourceInvitationEmailPayload>(templateData)!;
        return RenderContent(payload, invitation.Email, link, expires);
    }

    /// <summary>Renders the resource-invitation email; every inserted value is HTML-encoded.</summary>
    public static RenderedEmail RenderContent(
        ResourceInvitationEmailPayload payload,
        string recipientEmail,
        string link,
        string expires)
    {
        var noun = payload.ResourceKind == WorkspaceInvitationResourceGrant.PageKind ? "page" : "board";
        var inviter = string.IsNullOrWhiteSpace(payload.InviterName) ? "Someone" : payload.InviterName.Trim();
        var resource = payload.ResourceName.Trim();

        return new RenderedEmail(
            $"{inviter} invited you to the {noun} \"{resource}\"",
            Preheader($"{inviter} invited you to the {noun} \"{resource}\" on Notrelix.")
            + Heading($"You've been invited to a {noun}")
            + Paragraph($"Hi {recipientEmail},")
            + ParagraphHtml($"{Strong(inviter)} invited you to the {noun} {Strong(resource)} on Notrelix. You will only see that {noun}.")
            + Button("Accept invitation", link)
            + SmallPrintHtml($"This invitation expires on {Strong(expires)}. If you didn't expect it, you can safely ignore this email."),
            $"{inviter} invited you to the {noun} \"{resource}\". Accept it here: {link}");
    }
}

public sealed class EmailVerificationEmailMaterializer : IEmailTemplateMaterializer
{
    private readonly ApplicationDbContext _context;
    private readonly ISecretEncryptor _secretEncryptor;
    private readonly IEmailVerificationLinkBuilder _linkBuilder;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IOneTimeTokenService _tokenService;

    public EmailVerificationEmailMaterializer(
        ApplicationDbContext context,
        ISecretEncryptor secretEncryptor,
        IEmailVerificationLinkBuilder linkBuilder,
        IDateTimeProvider dateTimeProvider,
        IOneTimeTokenService tokenService)
    {
        _context = context;
        _secretEncryptor = secretEncryptor;
        _linkBuilder = linkBuilder;
        _dateTimeProvider = dateTimeProvider;
        _tokenService = tokenService;
    }

    public string TemplateKey => "email-verification";
    public int TemplateVersion => 1;

    public async Task<RenderedEmail?> MaterializeAsync(
        EmailOutboxMessage message,
        CancellationToken cancellationToken)
    {
        var payload = message.TemplateDataJson?.Deserialize<EmailVerificationEmailPayload>();
        if (payload is null)
            return null;

        var token = await _context.EmailVerificationTokens
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == payload.VerificationTokenId, cancellationToken);
        var now = _dateTimeProvider.UtcNow;

        if (token is null
            || token.UserId != payload.UserId
            || token.Status != UserTokenStatus.Active
            || now >= token.ExpiresAt
            || !SameDatabaseInstant(token.ExpiresAt, payload.ExpiresAt))
        {
            return null;
        }

        string rawToken;
        try
        {
            rawToken = _secretEncryptor.Unprotect(
                payload.ProtectedToken.Value,
                OneTimeTokenProtectionPurposes.EmailVerification);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }

        ParsedOneTimeToken parsedToken;
        try
        {
            parsedToken = _tokenService.ParseAndHash(
                rawToken,
                TokenPurpose.EmailVerification);
        }
        catch (InvalidOneTimeTokenException)
        {
            return null;
        }

        if (parsedToken.TokenHash != token.TokenHash.Value
            || parsedToken.HashVersion != token.HashVersion)
        {
            return null;
        }

        var link = _linkBuilder.Build(rawToken);
        return RenderContent(message.RecipientEmail, link);
    }

    /// <summary>Renders the email-verification email; every inserted value is HTML-encoded.</summary>
    public static RenderedEmail RenderContent(string recipientEmail, string link)
    {
        return new RenderedEmail(
            "Confirm your Notrelix email address",
            Preheader("Confirm your email address to finish setting up your Notrelix account.")
            + Heading("Confirm your email address")
            + Paragraph($"Hi {recipientEmail},")
            + Paragraph("Confirm your email address to finish setting up your Notrelix account.")
            + Button("Confirm email address", link)
            + SmallPrint("This link expires in one hour. If you did not create this account, you can ignore this message."),
            $"Confirm your Notrelix email address here: {link}");
    }

    private static bool SameDatabaseInstant(
        DateTimeOffset left,
        DateTimeOffset right)
    {
        const long ticksPerMicrosecond = TimeSpan.TicksPerMicrosecond;
        return left.ToUniversalTime().Ticks / ticksPerMicrosecond
            == right.ToUniversalTime().Ticks / ticksPerMicrosecond;
    }
}
