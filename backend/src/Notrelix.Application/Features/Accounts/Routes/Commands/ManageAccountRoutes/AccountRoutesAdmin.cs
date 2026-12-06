using System.Text.RegularExpressions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Application.Features.Workspaces.Public.Lifecycle;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.WorkspaceRoutes;

namespace Notrelix.Application.Features.Accounts.Admin;

public sealed record AccountRouteDto(Guid Id, string Slug, Guid? WorkspaceId, bool IsDefault, long Version);

public sealed record AccountRoutesDto(IReadOnlyList<AccountRouteDto> Routes, IReadOnlyList<AccountWorkspaceFact> Workspaces);

internal static class AccountRouteSupport
{
    private static readonly Regex Slug = new("^[a-z0-9](?:[a-z0-9-]{1,61})[a-z0-9]$", RegexOptions.Compiled);

    public static AccountRouteDto ToDto(WorkspaceRoute r) => new(r.Id, r.RouteSlug, r.WorkspaceId, r.IsDefault, r.Version);

    public static string CleanSlug(string slug)
    {
        var clean = (slug ?? string.Empty).Trim().ToLowerInvariant();
        return Slug.IsMatch(clean) ? clean : throw new Notrelix.Application.Common.Exceptions.ValidationException("A route slug is 3 to 63 lowercase letters, digits or hyphens.");
    }

    public static async Task RequireOwnWorkspaceAsync(IAccountWorkspaceFacts facts, Guid accountId, Guid workspaceId, CancellationToken ct)
    {
        var own = await facts.ListAsync(accountId, ct);
        if (workspaceId == Guid.Empty || own.All(w => w.Id != workspaceId))
            throw new ConflictException("Choose a workspace of this account.", AccountAdminErrors.RouteWorkspaceForeign);
    }
}

public sealed record ListAccountRoutesQuery
    : IQuery<Result<AccountRoutesDto>>, IAuthenticatedRequest, IAccountRequest, IReadRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class ListAccountRoutesQueryHandler : IRequestHandler<ListAccountRoutesQuery, Result<AccountRoutesDto>>
{
    private readonly IAccountDbContext _context;
    private readonly IAccountWorkspaceFacts _workspaces;
    private readonly ICurrentRequestContext _request;

    public ListAccountRoutesQueryHandler(IAccountDbContext context, IAccountWorkspaceFacts workspaces, ICurrentRequestContext request)
    {
        _context = context;
        _workspaces = workspaces;
        _request = request;
    }

    public async Task<Result<AccountRoutesDto>> Handle(ListAccountRoutesQuery query, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        var routes = await _context.WorkspaceRoutes.AsNoTracking()
            .Where(r => r.AccountId == accountId && r.DeletedAt == null).OrderBy(r => r.RouteSlug).ToListAsync(ct);
        return Result<AccountRoutesDto>.Success(new AccountRoutesDto(
            routes.Select(AccountRouteSupport.ToDto).ToList(), await _workspaces.ListAsync(accountId, ct)));
    }
}

public sealed record CreateAccountRouteCommand(string Slug, Guid? WorkspaceId, bool IsDefault)
    : ICommand<Result<AccountRouteDto>>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class CreateAccountRouteCommandHandler : IRequestHandler<CreateAccountRouteCommand, Result<AccountRouteDto>>
{
    private readonly IAccountDbContext _context;
    private readonly IAccountWorkspaceFacts _workspaces;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public CreateAccountRouteCommandHandler(
        IAccountDbContext context, IAccountWorkspaceFacts workspaces, AccountAdminChangeLog changes, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _context = context;
        _workspaces = workspaces;
        _changes = changes;
        _request = request;
        _clock = clock;
    }

    public async Task<Result<AccountRouteDto>> Handle(CreateAccountRouteCommand request, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        var slug = AccountRouteSupport.CleanSlug(request.Slug);
        if (request.WorkspaceId is { } workspaceId)
            await AccountRouteSupport.RequireOwnWorkspaceAsync(_workspaces, accountId, workspaceId, ct);
        if (await _context.WorkspaceRoutes.AnyAsync(r => r.AccountId == accountId && r.RouteSlug == slug, ct))
            throw new ConflictException("This route slug is already used in this account.", AccountAdminErrors.RouteSlugTaken);

        var now = _clock.UtcNow;
        if (request.IsDefault) await UnsetDefaultsAsync(accountId, null, now, ct);
        var route = WorkspaceRoute.Create(accountId, slug, _request.UserId, now, request.WorkspaceId, request.IsDefault);
        _context.WorkspaceRoutes.Add(route);
        _changes.Record(accountId, AccountAdminChangeKinds.RouteChanged, $"Route {slug} created" + (request.IsDefault ? " as default" : string.Empty));
        return Result<AccountRouteDto>.Success(AccountRouteSupport.ToDto(route));
    }

    private async Task UnsetDefaultsAsync(Guid accountId, Guid? except, DateTimeOffset now, CancellationToken ct)
    {
        var defaults = await _context.WorkspaceRoutes
            .Where(r => r.AccountId == accountId && r.IsDefault && r.DeletedAt == null && r.Id != except).ToListAsync(ct);
        foreach (var d in defaults) d.UnsetDefault(_request.UserId, now);
    }
}

public enum AccountRouteChange { Link, Unlink, MakeDefault, Delete }

/// <summary>Link a route to one of this Account's Workspaces, unlink it, make it the one default, or delete it.</summary>
public sealed record ChangeAccountRouteCommand(Guid RouteId, AccountRouteChange Change, Guid? WorkspaceId, long ExpectedVersion)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class ChangeAccountRouteCommandHandler : IRequestHandler<ChangeAccountRouteCommand, Result>
{
    private readonly IAccountDbContext _context;
    private readonly IAccountWorkspaceFacts _workspaces;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public ChangeAccountRouteCommandHandler(
        IAccountDbContext context, IAccountWorkspaceFacts workspaces, AccountAdminChangeLog changes, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _context = context;
        _workspaces = workspaces;
        _changes = changes;
        _request = request;
        _clock = clock;
    }

    public async Task<Result> Handle(ChangeAccountRouteCommand request, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        var route = await _context.WorkspaceRoutes.FirstOrDefaultAsync(r => r.Id == request.RouteId && r.AccountId == accountId && r.DeletedAt == null, ct)
            ?? throw new NotFoundException(nameof(WorkspaceRoute), request.RouteId);
        AccountAdminSupport.RequireVersion(route.Version, request.ExpectedVersion);

        var now = _clock.UtcNow;
        var before = route.Version;
        switch (request.Change)
        {
            case AccountRouteChange.Link:
                await AccountRouteSupport.RequireOwnWorkspaceAsync(_workspaces, accountId, request.WorkspaceId ?? Guid.Empty, ct);
                route.LinkWorkspace(request.WorkspaceId!.Value, _request.UserId, now);
                break;
            case AccountRouteChange.Unlink:
                route.UnlinkWorkspace(_request.UserId, now);
                break;
            case AccountRouteChange.MakeDefault:
                var others = await _context.WorkspaceRoutes
                    .Where(r => r.AccountId == accountId && r.IsDefault && r.DeletedAt == null && r.Id != route.Id).ToListAsync(ct);
                foreach (var other in others) other.UnsetDefault(_request.UserId, now);
                route.SetAsDefault(_request.UserId, now);
                break;
            default:
                route.Delete(_request.UserId, now);
                break;
        }
        if (route.Version != before)
            _changes.Record(accountId, AccountAdminChangeKinds.RouteChanged, $"Route {route.RouteSlug}: {request.Change}");
        return Result.Success();
    }
}
