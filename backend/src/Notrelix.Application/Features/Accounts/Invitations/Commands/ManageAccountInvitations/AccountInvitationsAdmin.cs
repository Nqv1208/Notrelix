using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Scoping;
using Notrelix.Application.Common.Tokens;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Invitations;
using Notrelix.Domain.Accounts.Members;

namespace Notrelix.Application.Features.Accounts.Admin;

public sealed record AccountInvitationDto(Guid Id, string Email, string Role, string Status, DateTimeOffset ExpiresAt, DateTimeOffset CreatedAt, long Version);

/// <summary><see cref="Token"/> is the single-use link token, present only when this call created the invitation.</summary>
public sealed record InvitedAccountPersonDto(AccountInvitationDto Invitation, string? Token, bool Existing);

/// <summary>Pending invitations of the Account (Owner and Admin).</summary>
public sealed record ListAccountInvitationsQuery
    : IQuery<Result<IReadOnlyList<AccountInvitationDto>>>, IAuthenticatedRequest, IAccountRequest, IReadRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class ListAccountInvitationsQueryHandler : IRequestHandler<ListAccountInvitationsQuery, Result<IReadOnlyList<AccountInvitationDto>>>
{
    private readonly IAccountDbContext _context;
    private readonly ICurrentRequestContext _request;

    public ListAccountInvitationsQueryHandler(IAccountDbContext context, ICurrentRequestContext request)
    {
        _context = context;
        _request = request;
    }

    public async Task<Result<IReadOnlyList<AccountInvitationDto>>> Handle(ListAccountInvitationsQuery query, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        var rows = await _context.AccountInvitations.AsNoTracking()
            .Where(i => i.AccountId == accountId && i.Status == AccountInvitationStatus.Pending)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(ct);
        return Result<IReadOnlyList<AccountInvitationDto>>.Success(rows.Select(InviteToAccountCommandHandler.ToDto).ToList());
    }
}

/// <summary>Owner and Admin invite by email with a role (Owner only by an Owner) and an expiry of 1 to 30 days (default 7).</summary>
public sealed record InviteToAccountCommand(string Email, string Role, int? ExpiryDays)
    : ICommand<Result<InvitedAccountPersonDto>>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class InviteToAccountCommandHandler : IRequestHandler<InviteToAccountCommand, Result<InvitedAccountPersonDto>>
{
    private readonly IAccountDbContext _context;
    private readonly IAccountAdminStore _store;
    private readonly IOneTimeTokenService _tokens;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public InviteToAccountCommandHandler(
        IAccountDbContext context, IAccountAdminStore store, IOneTimeTokenService tokens,
        AccountAdminChangeLog changes, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _context = context;
        _store = store;
        _tokens = tokens;
        _changes = changes;
        _request = request;
        _clock = clock;
    }

    internal static AccountInvitationDto ToDto(AccountInvitation i) =>
        new(i.Id, i.Email, i.Role.ToString(), i.Status.ToString(), i.ExpiresAt, i.CreatedAt, i.Version);

    public async Task<Result<InvitedAccountPersonDto>> Handle(InviteToAccountCommand request, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        var role = AccountAdminSupport.ParseRole(request.Role);
        var days = request.ExpiryDays ?? 7;
        if (days is < 1 or > 30)
            throw new Notrelix.Application.Common.Exceptions.ValidationException("An invitation lasts from 1 to 30 days.");

        var actor = await _context.AccountMembers.AsNoTracking()
            .FirstOrDefaultAsync(m => m.AccountId == accountId && m.UserId == _request.UserId
                                      && m.Status == AccountMemberStatus.Active && m.DeletedAt == null, ct)
            ?? throw new NotFoundException("Member", _request.UserId);
        AccountAdminSupport.RequireOwnerForOwnerChange(actor.Role, role);

        var email = Notrelix.Domain.SharedKernel.Email.Create(request.Email).Value;
        var now = _clock.UtcNow;

        var people = await _store.MemberDirectoryAsync(accountId, ct);
        if (people.Values.Any(p => string.Equals(p.Email, email, StringComparison.OrdinalIgnoreCase)))
            throw new ConflictException("This person is already a member of this account.", AccountAdminErrors.AlreadyMember);

        var existing = await _context.AccountInvitations
            .FirstOrDefaultAsync(i => i.AccountId == accountId && i.Email == email
                                      && i.Status == AccountInvitationStatus.Pending && i.ExpiresAt > now, ct);
        if (existing is not null)
            return Result<InvitedAccountPersonDto>.Success(new InvitedAccountPersonDto(ToDto(existing), null, true));

        var token = _tokens.Generate(TokenPurpose.AccountInvitation);
        var invitation = AccountInvitation.Create(
            accountId, email, role, _request.UserId, now, TimeSpan.FromDays(days), token.TokenHash);
        _context.AccountInvitations.Add(invitation);
        _changes.Record(accountId, AccountAdminChangeKinds.InvitationCreated, $"Invited a person as {role} for {days} days");
        return Result<InvitedAccountPersonDto>.Success(new InvitedAccountPersonDto(ToDto(invitation), token.RawToken, false));
    }
}

/// <summary>Revokes a Pending invitation at once; its link stops working. Repeating it is a no-op.</summary>
public sealed record RevokeAccountInvitationCommand(Guid InvitationId, long ExpectedVersion)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class RevokeAccountInvitationCommandHandler : IRequestHandler<RevokeAccountInvitationCommand, Result>
{
    private readonly IAccountDbContext _context;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public RevokeAccountInvitationCommandHandler(
        IAccountDbContext context, AccountAdminChangeLog changes, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _context = context;
        _changes = changes;
        _request = request;
        _clock = clock;
    }

    public async Task<Result> Handle(RevokeAccountInvitationCommand request, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        var invitation = await _context.AccountInvitations
            .FirstOrDefaultAsync(i => i.Id == request.InvitationId && i.AccountId == accountId, ct)
            ?? throw new NotFoundException(nameof(AccountInvitation), request.InvitationId);
        AccountAdminSupport.RequireVersion(invitation.Version, request.ExpectedVersion);

        var actor = await _context.AccountMembers.AsNoTracking()
            .FirstOrDefaultAsync(m => m.AccountId == accountId && m.UserId == _request.UserId && m.DeletedAt == null, ct);
        if (actor is null) throw new NotFoundException("Member", _request.UserId);
        AccountAdminSupport.RequireOwnerForOwnerChange(actor.Role, invitation.Role);

        var before = invitation.Version;
        invitation.Revoke(_request.UserId, _clock.UtcNow);
        if (invitation.Version != before)
            _changes.Record(accountId, AccountAdminChangeKinds.InvitationRevoked, $"Revoked the {invitation.Role} invitation");
        return Result.Success();
    }
}

public sealed record AcceptedAccountInvitationDto(Guid AccountId, bool AlreadyMember);

/// <summary>
/// The invited person accepts with the link token while signed in. Global scope: the person has no Account in the
/// request yet. Every refusal is one generic answer; the work is one bounded database function (039).
/// </summary>
public sealed record AcceptAccountInvitationCommand(string Token)
    : ICommand<Result<AcceptedAccountInvitationDto>>, IWriteRequest, IAuthenticatedRequest, IGlobalRequest;

public sealed class AcceptAccountInvitationCommandHandler : IRequestHandler<AcceptAccountInvitationCommand, Result<AcceptedAccountInvitationDto>>
{
    private readonly IAccountAdminStore _store;
    private readonly IOneTimeTokenService _tokens;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public AcceptAccountInvitationCommandHandler(
        IAccountAdminStore store, IOneTimeTokenService tokens, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _store = store;
        _tokens = tokens;
        _request = request;
        _clock = clock;
    }

    public async Task<Result<AcceptedAccountInvitationDto>> Handle(AcceptAccountInvitationCommand request, CancellationToken ct)
    {
        if (!_request.IsAuthenticated || _request.UserId == Guid.Empty) return Invalid();

        ParsedOneTimeToken parsed;
        try
        {
            parsed = _tokens.ParseAndHash(request.Token, TokenPurpose.AccountInvitation);
        }
        catch (InvalidOneTimeTokenException)
        {
            return Invalid();
        }

        var accepted = await _store.AcceptInvitationAsync(parsed.TokenHash, _request.UserId, _clock.UtcNow, ct);
        return accepted is null
            ? Invalid()
            : Result<AcceptedAccountInvitationDto>.Success(new AcceptedAccountInvitationDto(accepted.AccountId, accepted.AlreadyMember));
    }

    private static Result<AcceptedAccountInvitationDto> Invalid() =>
        Result<AcceptedAccountInvitationDto>.Failure(new ApplicationError(
            AccountAdminErrors.InvitationInvalid, "This invitation is no longer valid.", ApplicationErrorType.NotFound));
}
