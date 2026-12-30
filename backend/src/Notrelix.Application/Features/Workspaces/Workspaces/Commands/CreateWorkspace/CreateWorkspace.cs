using Notrelix.Application.Features.Billing.Public;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Billing.Public.Seats;
using Notrelix.Application.Features.Workspaces.Audit;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Workspaces.Abstractions;
using Notrelix.Application.Features.Workspaces.Members;
using Notrelix.Application.Features.Workspaces.Members.Services;
using Notrelix.Domain.Workspaces.Rules;

namespace Notrelix.Application.Features.Workspaces.Workspaces.Commands.CreateWorkspace;

/// <summary>
/// Creates a workspace in the Account with the caller as its first Owner. A retry under the same
/// Idempotency-Key returns the workspace the first attempt created; a different body under that key is refused.
/// </summary>
[IdempotencyOperation("workspaces.workspace.create-workspace.v1")]
public record CreateWorkspaceCommand(
    string Name,
    string? Description,
    bool IsPersonal,
    string? Slug = null,
    string? Size = null,
    string? Language = null
) : ICommand<Result<Guid>>, IAuthenticatedRequest, IAccountRequest, IRequirePermission, IRequireVerifiedEmail, IWriteRequest, IIdempotentRequest
{
    public PermissionAction Action => PermissionAction.CreateWorkspace;
    public ResourceRef? Resource => null;
}

public class CreateWorkspaceCommandHandler : IRequestHandler<CreateWorkspaceCommand, Result<Guid>>
{
    public const string SlugTakenErrorCode = "workspaces.workspace.slug-taken";
    public const string PlanLimitErrorCode = "workspaces.workspace.plan-limit";

    private readonly IWorkspaceDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IWorkspaceGrantProjectionService _grantProjection;

    private readonly IAuditService _audit;
    private readonly IBillingCapabilityFacts _billing;
    private readonly IBillingSeatGate _seatGate;

    public CreateWorkspaceCommandHandler(
        IWorkspaceDbContext context, ICurrentRequestContext requestContext, IDateTimeProvider dateTimeProvider,
        IWorkspaceGrantProjectionService grantProjection, IAuditService audit, IBillingCapabilityFacts billing, IBillingSeatGate seatGate)
    {
        _seatGate = seatGate;
        _billing = billing;
        _audit = audit;
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
        _grantProjection = grantProjection;
    }

    public async Task<Result<Guid>> Handle(CreateWorkspaceCommand request, CancellationToken ct)
    {
        var accountId = _requestContext.RequireAccountId();

        // The creator becomes the first member. Someone who works in no workspace of the account yet takes a member seat like
        // anybody who joins. The seat is asked first: it serialises the account, so two workspaces created at once cannot
        // both take the last place either.
        var seat = await _seatGate.AdmitAsync(accountId, workspaceId: null, _requestContext.UserId, asGuest: false, ct);
        if (!seat.IsAllowed)
            throw MemberSeatRefusal.Of(seat, asGuest: false);
        await EnsureWithinPlanLimitAsync(accountId, ct);

        var finalSlug = string.IsNullOrWhiteSpace(request.Slug)
            ? await DeriveSlugAsync(accountId, request.Name, ct)
            : await EnsureChosenSlugFreeAsync(accountId, request.Slug, ct);

        var creationResult = WorkspaceFactory.CreateWithOwner(
            accountId,
            _requestContext.UserId, request.Name, finalSlug,
            _dateTimeProvider.UtcNow, request.IsPersonal,
            request.Description,
            request.Size,
            request.Language);

        _context.Workspaces.Add(creationResult.Workspace);
        _context.WorkspaceMembers.Add(creationResult.OwnerMember);

        await _grantProjection.SyncWorkspaceMemberGrantAsync(
            accountId,
            creationResult.Workspace.Id,
            _requestContext.UserId,
            WorkspaceRole.Owner,
            _dateTimeProvider.UtcNow,
            ct);

        await WorkspaceChangeAudit.RecordAsync(
            _audit, creationResult.Workspace.Id, _requestContext.UserId, WorkspaceChangeAudit.WorkspaceCreated,
            WorkspaceChangeAudit.WorkspaceTarget(creationResult.Workspace.Id), null, null,
            null, new { status = creationResult.Workspace.Status.ToString(), slug = finalSlug }, ct);

        return Result<Guid>.Success(creationResult.Workspace.Id);
    }

    // The account's plan caps how many workspaces it may hold. Billing that cannot answer refuses the
    // request (503) instead of letting it through; a cancelled request stays a cancellation.
    private async Task EnsureWithinPlanLimitAsync(Guid accountId, CancellationToken ct)
    {
        BillingCapabilityFact? fact;
        try
        {
            fact = await _billing.GetCapabilityAsync(accountId, Guid.Empty, BillingCapabilityCode.WorkspaceCount, 1, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new BillingUnavailableException(ex);
        }

        if (fact is null)
            throw new BillingUnavailableException();
        if (fact.WhyRefused() is { } refusal)
        {
            var allowed = fact.Limit ?? 0;
            throw new UnprocessableException(
                $"Your plan allows {allowed} {(allowed == 1 ? "workspace" : "workspaces")}. Upgrade the plan to create another.",
                PlanLimitErrorCode)
            {
                Extensions = BillingRefusalReasons.Details(refusal),
            };
        }
    }

    // The slug is derived from the name when the caller chose none. The derived address must satisfy the
    // same rule as a chosen one (3 to 63 characters, not reserved), so a name that yields a short or
    // reserved word, or an address another workspace of the Account holds, gets a short random suffix.
    // The unique index stays the source of truth for races.
    private async Task<string> DeriveSlugAsync(Guid accountId, string name, CancellationToken ct)
    {
        const int suffixLength = 7;
        var slug = Slug.GenerateFromName(name).Value;
        if (slug.Length > WorkspaceSlugRules.MaxLength)
            slug = slug[..WorkspaceSlugRules.MaxLength].TrimEnd('-');

        var needsSuffix = slug.Length < WorkspaceSlugRules.MinLength
            || WorkspaceSlugRules.Reserved.Contains(slug)
            || await _context.Workspaces.AnyAsync(w => w.AccountId == accountId && w.Slug == slug, ct);
        if (!needsSuffix)
            return slug;

        var stem = slug.Length > WorkspaceSlugRules.MaxLength - suffixLength
            ? slug[..(WorkspaceSlugRules.MaxLength - suffixLength)].TrimEnd('-')
            : slug;
        return stem + "-" + Guid.NewGuid().ToString("N")[..6];
    }

    // A chosen address is never silently changed: it breaks the rule (rejected by the Domain with its
    // stable rule code) or is taken in the Account (conflict).
    private async Task<string> EnsureChosenSlugFreeAsync(Guid accountId, string chosen, CancellationToken ct)
    {
        WorkspaceSlugRules.Validate(chosen);
        var slug = WorkspaceSlugRules.Normalize(chosen);
        var taken = await _context.Workspaces.AnyAsync(w => w.AccountId == accountId && w.Slug == slug, ct);
        if (taken)
            throw new ConflictException("The workspace address is already taken in this account.", SlugTakenErrorCode);
        return slug;
    }
}
