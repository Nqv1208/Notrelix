using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Scoping;
using Notrelix.Application.Features.Accounts.Accounts.Queries.ListMyAccounts;
using Notrelix.Application.Features.Accounts.Admin;

namespace Notrelix.Application.Features.Accounts.Accounts.Commands.CreateAccount;

/// <summary>
/// A person with a confirmed email creates an additional Team Account and becomes its only Owner. The request names no
/// Account (the new one does not exist yet), so it is a global request; the work is one bounded database function (049) that
/// enforces the limit of 10 owned Accounts, the confirmed email and the unique slug. A retry under the same Idempotency-Key
/// returns the first Account; a different body under that key is refused. A slug asked for is never changed (a taken one is
/// refused on the slug field); a slug left out is made from the name, with a short random tail when that is taken or too short.
/// </summary>
[IdempotencyOperation("accounts.account.create-account.v1")]
public sealed record CreateAccountCommand(string Name, string? Slug = null, string? LegalName = null)
    : ICommand<Result<MyAccountDto>>, IWriteRequest, IAuthenticatedRequest, IGlobalRequest, IRequireVerifiedEmail, IIdempotentRequest;

public sealed class CreateAccountCommandValidator : AbstractValidator<CreateAccountCommand>
{
    public const int SlugMinLength = 3;
    public const int SlugMaxLength = 63;

    public CreateAccountCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().Must(n => n.Trim().Length is >= 1 and <= 160).WithMessage("The name is 1 to 160 characters.");
        RuleFor(x => x.Slug)
            .Must(s => string.IsNullOrWhiteSpace(s)
                || (Slug.IsWellFormed(s) && s.Trim().Length is >= SlugMinLength and <= SlugMaxLength))
            .WithMessage("The address is 3 to 63 lowercase letters, digits and single hyphens.");
        RuleFor(x => x.LegalName).MaximumLength(200);
    }
}

public sealed class CreateAccountCommandHandler : IRequestHandler<CreateAccountCommand, Result<MyAccountDto>>
{
    private const int GeneratedAttempts = 3;

    private readonly IAccountAdminStore _store;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public CreateAccountCommandHandler(IAccountAdminStore store, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _store = store;
        _request = request;
        _clock = clock;
    }

    public async Task<Result<MyAccountDto>> Handle(CreateAccountCommand command, CancellationToken ct)
    {
        if (!_request.IsAuthenticated || _request.UserId == Guid.Empty)
            throw new ForbiddenException("Sign in to create an account.");

        var name = command.Name.Trim();
        var chosen = string.IsNullOrWhiteSpace(command.Slug) ? null : command.Slug.Trim().ToLowerInvariant();
        var legalName = string.IsNullOrWhiteSpace(command.LegalName) ? null : command.LegalName.Trim();
        var now = _clock.UtcNow;

        CreatedAccountOutcome outcome = default!;
        for (var attempt = 0; attempt < (chosen is null ? GeneratedAttempts : 1); attempt++)
        {
            var slug = chosen ?? GeneratedSlug(name, attempt);
            outcome = await _store.CreateAccountAsync(name, slug, legalName, now, ct);
            if (outcome.Outcome != "slug-taken")
            {
                return outcome.Outcome == "created" && outcome.AccountId is { } id
                    ? Result<MyAccountDto>.Success(new MyAccountDto(
                        id, name, slug, "Team", "Active", "Owner"))
                    : Refuse(outcome);
            }
        }

        return Refuse(outcome);
    }

    private static Result<MyAccountDto> Refuse(CreatedAccountOutcome outcome) => outcome.Outcome switch
    {
        "slug-taken" => throw new ConflictException("The address is already taken.", AccountAdminErrors.SlugTaken),
        "limit" => throw new ConflictException("You own the most accounts a person may own.", AccountAdminErrors.AccountLimitReached),
        _ => throw new ForbiddenException("The account cannot be created."),
    };

    /// <summary>The name's address for the first attempt, then the same stem with a short random tail; a stem under 3 characters always gets one.</summary>
    private static string GeneratedSlug(string name, int attempt)
    {
        var stem = SafeStem(name);
        if (stem.Length > SlugMaxStem) stem = stem[..SlugMaxStem].TrimEnd('-');
        if (attempt == 0 && stem.Length >= CreateAccountCommandValidator.SlugMinLength) return stem;
        var tail = Guid.NewGuid().ToString("N")[..6];
        return stem.Length == 0 ? $"account-{tail}" : $"{stem}-{tail}";
    }

    private static string SafeStem(string name)
    {
        try { return Slug.GenerateFromName(name).Value; }
        catch (Exception ex) when (ex is Notrelix.Domain.Common.Exceptions.BusinessRuleException or ArgumentException) { return string.Empty; }
    }

    private const int SlugMaxStem = CreateAccountCommandValidator.SlugMaxLength - 7;
}
