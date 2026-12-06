using Notrelix.Application.Features.Documents.Collab.Services;

namespace Notrelix.Infrastructure.Documents.Collab;

/// <summary>
/// Settings of live co-editing. Off by default: with <see cref="Enabled"/> false no ticket is issued, no page can
/// go live and every internal collab call answers 404. The two secrets come from configuration or the secret
/// store, never from code, and are never logged.
/// </summary>
public sealed class CollabOptions : ICollabSettings
{
    public const string SectionName = "Collab";
    public const int MinimumSecretLength = 32;

    public bool Enabled { get; set; }

    /// <summary>Signs and verifies tickets. Only this API holds it; the collab server forwards tickets and never reads them.</summary>
    public string TicketKey { get; set; } = string.Empty;

    /// <summary>The bearer secret the collab server presents on every internal call.</summary>
    public string ServiceToken { get; set; } = string.Empty;

    public int SchemaVersion { get; set; } = 1;

    public string WebSocketUrl { get; set; } = "/collab";

    public int TicketLifetimeSeconds { get; set; } = 60;

    TimeSpan ICollabSettings.TicketLifetime => TimeSpan.FromSeconds(TicketLifetimeSeconds);

    public override string ToString() => $"CollabOptions {{ Enabled = {Enabled}, SchemaVersion = {SchemaVersion} }}";
}

public sealed class CollabOptionsValidator : IValidateOptions<CollabOptions>
{
    public ValidateOptionsResult Validate(string? name, CollabOptions options)
    {
        if (!options.Enabled) return ValidateOptionsResult.Success;

        var failures = new List<string>();
        if (options.TicketKey.Length < CollabOptions.MinimumSecretLength)
            failures.Add($"Collab:TicketKey must be at least {CollabOptions.MinimumSecretLength} characters when live editing is enabled.");
        if (options.ServiceToken.Length < CollabOptions.MinimumSecretLength)
            failures.Add($"Collab:ServiceToken must be at least {CollabOptions.MinimumSecretLength} characters when live editing is enabled.");
        if (!options.ServiceToken.StartsWith(CollabServiceAuthentication.TokenPrefix, StringComparison.Ordinal))
            failures.Add($"Collab:ServiceToken must start with {CollabServiceAuthentication.TokenPrefix}.");
        if (options.SchemaVersion < 1) failures.Add("Collab:SchemaVersion must be positive.");
        if (options.TicketLifetimeSeconds is < 5 or > 300) failures.Add("Collab:TicketLifetimeSeconds must be between 5 and 300.");
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
