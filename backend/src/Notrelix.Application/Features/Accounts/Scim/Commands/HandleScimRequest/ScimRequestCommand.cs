using System.Text.Json;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Scoping;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Billing.Public.Seats;
using Notrelix.Application.Features.Identity.Public.Access;
using Notrelix.Domain.Accounts.Scim;

using Notrelix.Application.Features.Accounts.Scim.Services;

namespace Notrelix.Application.Features.Accounts.Scim.Commands;

public enum ScimOperation { Authenticate, List, Get, Create, Replace, Patch, Delete }

/// <summary>
/// One SCIM call of a directory. It carries no person: the bearer token names the directory, and the database binds the
/// transaction to that directory's Account. Every refusal is an answer, not an exception, so the failed sync it records
/// is kept; every check that can refuse runs before the first write.
/// </summary>
public sealed record ScimRequestCommand(
    ScimOperation Operation,
    string? Token,
    string BaseUrl,
    Guid? Id = null,
    JsonElement? Body = null,
    string? Filter = null,
    int? StartIndex = null,
    int? Count = null)
    : ICommand<Result<ScimResponse>>, IWriteRequest, IAnonymousRequest, IGlobalRequest
{
    // The token never reaches a log line through the request's own ToString.
    public override string ToString() => $"ScimRequestCommand {{ Operation = {Operation}, Id = {Id} }}";
}

public sealed class ScimRequestCommandHandler : IRequestHandler<ScimRequestCommand, Result<ScimResponse>>
{
    private const int DefaultCount = 100;
    private const int MaxCount = 200;

    private readonly IScimStore _store;
    private readonly ScimScope _scope;
    private readonly IAccountDbContext _context;
    private readonly IBillingCapabilityFacts _billing;
    private readonly IBillingSeatGate _seats;
    private readonly IIdentityUserAccess _identity;
    private readonly IAccessChangeSignal _access;
    private readonly IDateTimeProvider _clock;

    public ScimRequestCommandHandler(
        IScimStore store, ScimScope scope, IAccountDbContext context, IBillingCapabilityFacts billing,
        IBillingSeatGate seats, IIdentityUserAccess identity, IAccessChangeSignal access, IDateTimeProvider clock)
    {
        _store = store;
        _scope = scope;
        _context = context;
        _billing = billing;
        _seats = seats;
        _identity = identity;
        _access = access;
        _clock = clock;
    }

    public async Task<Result<ScimResponse>> Handle(ScimRequestCommand request, CancellationToken ct)
    {
        var principal = await _scope.OpenAsync(request.Token, ct);
        if (principal is null)
            return Answer(new ScimError(401, "The token is missing, wrong or revoked.").ToResponse());

        try
        {
            return Answer(request.Operation switch
            {
                ScimOperation.Authenticate => new ScimResponse(200),
                ScimOperation.List => await ListAsync(principal, request, ct),
                ScimOperation.Get => new ScimResponse(200, Resource(await RequireAsync(principal, request.Id, ct), request.BaseUrl)),
                ScimOperation.Create => await CreateAsync(principal, request, ct),
                ScimOperation.Replace => await ChangeAsync(principal, request, ScimUserInput.FromResource(Body(request)), ct),
                ScimOperation.Patch => await ChangeAsync(principal, request, ScimUserInput.FromPatch(Body(request)), ct),
                _ => await DeleteAsync(principal, request, ct),
            });
        }
        catch (ScimError error)
        {
            if (request.Operation is ScimOperation.Create or ScimOperation.Replace or ScimOperation.Patch or ScimOperation.Delete)
                await _store.RecordRunAsync(principal.DirectoryId, 0, 0, 0, error.Message, _clock.UtcNow, ct);
            return Answer(error.ToResponse());
        }
    }

    private static Result<ScimResponse> Answer(ScimResponse response) => Result<ScimResponse>.Success(response);

    private static JsonElement Body(ScimRequestCommand request) =>
        request.Body ?? throw new ScimError(400, "The request has no body.", "invalidSyntax");

    private IQueryable<ScimUser> Users(ScimPrincipal principal) =>
        _context.ScimUsers.Where(u => u.AccountId == principal.AccountId);

    private async Task<ScimUser> RequireAsync(ScimPrincipal principal, Guid? id, CancellationToken ct) =>
        await Users(principal).FirstOrDefaultAsync(u => u.Id == id, ct)
        ?? throw new ScimError(404, "No such user.");

    private async Task<ScimResponse> ListAsync(ScimPrincipal principal, ScimRequestCommand request, CancellationToken ct)
    {
        var users = Users(principal).AsNoTracking();
        if (ScimFilter.Parse(request.Filter) is { } filter)
        {
            var value = filter.ByUserName ? filter.Value.Trim().ToLowerInvariant() : filter.Value;
            users = filter.ByUserName ? users.Where(u => u.UserName == value) : users.Where(u => u.ExternalId == value);
        }

        var start = Math.Max(1, request.StartIndex ?? 1);
        var count = Math.Clamp(request.Count ?? DefaultCount, 0, MaxCount);
        var total = await users.CountAsync(ct);
        var page = await users.OrderBy(u => u.ProvisionedAt).ThenBy(u => u.Id).Skip(start - 1).Take(count).ToListAsync(ct);
        return new ScimResponse(200, new Dictionary<string, object>
        {
            ["schemas"] = new[] { "urn:ietf:params:scim:api:messages:2.0:ListResponse" },
            ["totalResults"] = total,
            ["startIndex"] = start,
            ["itemsPerPage"] = page.Count,
            ["Resources"] = page.Select(u => Resource(u, request.BaseUrl)).ToList(),
        });
    }

    private async Task<ScimResponse> CreateAsync(ScimPrincipal principal, ScimRequestCommand request, CancellationToken ct)
    {
        var input = ScimUserInput.FromResource(Body(request));
        var userName = input.UserName?.ToLowerInvariant();
        if (userName is null || userName.Count(c => c == '@') != 1 || userName.StartsWith('@') || userName.EndsWith('@'))
            throw new ScimError(400, "userName must be the person's email address.", "invalidValue");
        var externalId = string.IsNullOrEmpty(input.ExternalId) ? null : input.ExternalId;

        // Idempotent on userName and externalId: a repeated create applies to the person already there.
        var matches = await Users(principal)
            .Where(u => u.UserName == userName || (externalId != null && u.ExternalId == externalId))
            .ToListAsync(ct);
        if (matches.Count > 0)
        {
            if (matches.Count > 1 || matches[0].UserName != userName)
                throw new ScimError(409, "Another user already has this userName or externalId.", "uniqueness");
            return await ApplyAsync(principal, request, matches[0], input with { Active = input.Active ?? true }, 201, ct);
        }

        await EnsureMayProvisionAsync(principal, ct);
        var person = await _store.FindPersonAsync(userName, ct);
        if (!person.DomainVerified)
            throw new ScimError(400, "The address is not on a domain this account has verified.", "invalidValue");
        if (person.TakenElsewhere)
            throw new ScimError(409, "This person belongs to another organization.", "uniqueness");
        if (person is { UserId: not null, UserActive: false })
            throw new ScimError(403, "This person's sign-in is disabled, or their email address is not confirmed yet.");

        var active = input.Active ?? true;
        var userId = person.UserId ?? Guid.CreateVersion7();
        if (active)
            await EnsureSeatAsync(principal, userId, ct);

        var now = _clock.UtcNow;
        var name = DisplayNameOf(input, userName);
        if (person.UserId is null)
            await _store.CreatePersonAsync(userId, userName, name, _identity.UnusablePasswordHash(), now, ct);
        if (active)
            await JoinAsync(principal, userId, now, ct);
        else if (person.UserId is not null)
            await EndAsync(userId, now, ct);

        var user = ScimUser.Create(principal.AccountId, userId, userName, externalId, name,
            input.GivenName, input.FamilyName, createdByDirectory: person.UserId is null, now);
        if (!active) user.SetActive(false, now);
        _context.ScimUsers.Add(user);
        await _scope.StoreNowAsync(ct);
        await _store.RecordRunAsync(principal.DirectoryId, 1, 0, 0, null, now, ct);
        return new ScimResponse(201, Resource(user, request.BaseUrl));
    }

    private async Task<ScimResponse> ChangeAsync(ScimPrincipal principal, ScimRequestCommand request, ScimUserInput input, CancellationToken ct)
    {
        var user = await RequireAsync(principal, request.Id, ct);
        if (input.UserName is { } userName && !string.Equals(userName, user.UserName, StringComparison.OrdinalIgnoreCase))
            throw new ScimError(400, "userName cannot be changed.", "mutability");
        if (input.ExternalId is { Length: > 0 } externalId && externalId != user.ExternalId
            && await Users(principal).AnyAsync(u => u.ExternalId == externalId, ct))
            throw new ScimError(409, "Another user already has this externalId.", "uniqueness");
        return await ApplyAsync(principal, request, user, input, 200, ct);
    }

    private async Task<ScimResponse> ApplyAsync(
        ScimPrincipal principal, ScimRequestCommand request, ScimUser user, ScimUserInput input, int status, CancellationToken ct)
    {
        var now = _clock.UtcNow;
        var active = input.Active ?? user.Active;
        var disabled = 0;
        if (input.Active == false)
        {
            // Asked of the membership, not of the link: an administrator may have reactivated the person in the meantime.
            var ended = await EndAsync(user.UserId, now, ct);
            disabled = ended || user.Active ? 1 : 0;
        }
        else if (active)
        {
            // An Account administrator may have suspended the person here since: active again asks like a new one.
            if (!user.Active)
            {
                await EnsureMayProvisionAsync(principal, ct);
                await EnsureSeatAsync(principal, user.UserId, ct);
                await JoinAsync(principal, user.UserId, now, ct);
            }
        }

        var given = input.GivenName ?? user.GivenName;
        var family = input.FamilyName ?? user.FamilyName;
        var renamed = input.DisplayName is not null || input.GivenName is not null || input.FamilyName is not null;
        var name = renamed ? DisplayNameOf(input with { GivenName = given, FamilyName = family }, user.DisplayName) : user.DisplayName;
        var external = input.ExternalId is null ? user.ExternalId : input.ExternalId.Length == 0 ? null : input.ExternalId;

        var changed = disabled == 1 || active != user.Active || name != user.DisplayName || given != user.GivenName
            || family != user.FamilyName || external != user.ExternalId;
        if (changed)
        {
            user.Update(external, name, given, family, now);
            user.SetActive(active, now);
            await _scope.StoreNowAsync(ct);
            await _store.RenamePersonAsync(user.UserId, name, now, ct);
            await _store.RecordRunAsync(principal.DirectoryId, 0, 1 - disabled, disabled, null, now, ct);
        }
        return new ScimResponse(status, Resource(user, request.BaseUrl));
    }

    private async Task<ScimResponse> DeleteAsync(ScimPrincipal principal, ScimRequestCommand request, CancellationToken ct)
    {
        var user = await RequireAsync(principal, request.Id, ct);
        var now = _clock.UtcNow;
        // Run it even for an inactive link: an administrator may have reactivated the person in the meantime.
        await EndAsync(user.UserId, now, ct);
        _context.ScimUsers.Remove(user);
        await _scope.StoreNowAsync(ct);
        await _store.RecordRunAsync(principal.DirectoryId, 0, 0, 1, null, now, ct);
        return new ScimResponse(204);
    }

    /// <summary>Removing people is never refused by a plan or by the Account's status; adding them is.</summary>
    private async Task EnsureMayProvisionAsync(ScimPrincipal principal, CancellationToken ct)
    {
        if (!principal.Operating)
            throw new ScimError(403, "The account is suspended or closed: no one can be added.");
        if (!await AccountScimPlan.IsIncludedAsync(_billing, principal.AccountId, ct))
            throw new ScimError(403, "Directory provisioning is part of the Enterprise plan. People can still be deactivated.");
    }

    // Only a workspace membership takes a seat, so an Account without default workspaces never asks.
    private async Task EnsureSeatAsync(ScimPrincipal principal, Guid userId, CancellationToken ct)
    {
        if (principal.DefaultWorkspaceIds.Length == 0) return;
        var decision = await _seats.AdmitAsync(principal.AccountId, principal.DefaultWorkspaceIds[0], userId, asGuest: false, ct);
        if (decision.Refusal is not null)
            throw new ScimError(403, "No member seat is available on this account's plan. Free a seat or upgrade the plan, then retry.");
    }

    private async Task JoinAsync(ScimPrincipal principal, Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        if (await _store.JoinMemberAsync(userId, now, ct) == "denied")
            throw new ScimError(403, "This person cannot be provisioned by this directory.");
        foreach (var workspaceId in principal.DefaultWorkspaceIds)
            if (await _store.JoinWorkspaceAsync(workspaceId, userId, principal.DefaultWorkspaceRole, now, ct)
                && _scope.IsDatabaseScoped)
                _access.WorkspacePerson(workspaceId, userId);
    }

    /// <summary>False when the person had no access left to end.</summary>
    private async Task<bool> EndAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var ended = await _store.EndMemberAsync(userId, now, ct);
        if (ended.Outcome == "last-owner")
            throw new ScimError(403, "The last account owner cannot be deactivated. Make another person an owner first.");
        if (ended.Outcome != "ended") return false;
        await _identity.CutIssuedTokensAsync(userId, ct);
        foreach (var workspaceId in ended.WorkspaceIds)
            _access.WorkspacePerson(workspaceId, userId);
        return true;
    }

    private static string DisplayNameOf(ScimUserInput input, string fallback)
    {
        var name = input.DisplayName is { Length: > 0 } display
            ? display
            : $"{input.GivenName} {input.FamilyName}".Trim();
        if (name.Length == 0) name = fallback.Split('@')[0];
        return name.Length > 256 ? name[..256] : name;
    }

    private static Dictionary<string, object?> Resource(ScimUser user, string baseUrl) => new()
    {
        ["schemas"] = new[] { ScimUserInput.UserSchema },
        ["id"] = user.Id,
        ["externalId"] = user.ExternalId,
        ["userName"] = user.UserName,
        ["displayName"] = user.DisplayName,
        ["name"] = new Dictionary<string, object?> { ["givenName"] = user.GivenName, ["familyName"] = user.FamilyName },
        ["emails"] = new[] { new Dictionary<string, object> { ["value"] = user.UserName, ["type"] = "work", ["primary"] = true } },
        ["active"] = user.Active,
        ["meta"] = new Dictionary<string, object>
        {
            ["resourceType"] = "User",
            ["created"] = user.ProvisionedAt,
            ["lastModified"] = user.ChangedAt,
            ["location"] = $"{baseUrl}/Users/{user.Id}",
        },
    };
}
