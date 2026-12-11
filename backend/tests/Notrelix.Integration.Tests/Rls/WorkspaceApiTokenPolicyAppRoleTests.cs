using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Notrelix.API;
using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Identity.ApiTokens.Commands.CreateApiToken;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Application.Features.Identity.ApiTokens.DTOs;
using Notrelix.Application.Features.Identity.Security.DTOs;
using Notrelix.Application.Features.Workspaces.Public.ApiTokens;
using Notrelix.Domain.Identity.Tokens;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Data.Audit;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Infrastructure.Security.ApiTokens;
using Notrelix.Infrastructure.Workspaces.ApiTokens;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The workspace API token lifetime cap on the application role with row-level security enforced. Only the Owner sets or
/// removes it (a stale version is refused, an Admin and a Member are refused, and each real change writes one audit row
/// with before and after). Token issue reads the cap under the tenant's session: a lifetime beyond it or without an expiry
/// is refused, one within it is accepted, no cap keeps the platform maximum, and a token issued earlier keeps its expiry.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class WorkspaceApiTokenPolicyAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private User _ana = null!;
    private User _mia = null!;

    public WorkspaceApiTokenPolicyAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "token-policy-owner@example.com", "Tok", "hash");
        _ana = await AppRoleMembers.AddAsync(_fixture, _a, "Ana", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
        _mia = await AppRoleMembers.AddAsync(_fixture, _a, "Mia", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<HttpClient> ClientFor(User who, WebApplicationFactory<Program> factory)
    {
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    [Fact]
    public async Task OnlyTheOwnerSetsTheCap_AStaleVersionIsRefused_AndEachChangeIsAudited()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);
        using var admin = await ClientFor(_ana, factory);
        using var member = await ClientFor(_mia, factory);
        var url = $"/api/v1/workspaces/{_a.WorkspaceId}/settings/api-token-policy";

        (await admin.PutAsJsonAsync(url, new { maxLifetimeDays = 90, expectedVersion = await WorkspaceVersionAsync() }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden, "an Admin cannot change the token cap");
        (await member.PutAsJsonAsync(url, new { maxLifetimeDays = 90, expectedVersion = await WorkspaceVersionAsync() }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden, "a Member cannot change the token cap");
        (await WorkspaceRowsAsync()).Should().BeEmpty("a refused change writes no policy row");

        (await owner.PutAsJsonAsync(url, new { maxLifetimeDays = 90, expectedVersion = await WorkspaceVersionAsync() + 5 }))
            .StatusCode.Should().Be(HttpStatusCode.PreconditionFailed, "a stale expected version is refused");

        (await owner.PutAsJsonAsync(url, new { maxLifetimeDays = 0, expectedVersion = await WorkspaceVersionAsync() }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "a cap of zero days is refused by validation, as the other settings are");

        var before = await WorkspaceVersionAsync();
        (await owner.PutAsJsonAsync(url, new { maxLifetimeDays = 90, expectedVersion = before }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var read = await owner.GetFromJsonAsync<JsonElement>($"/api/v1/workspaces/{_a.WorkspaceId}/settings");
        read.GetProperty("apiTokenMaxLifetimeDays").GetInt32().Should().Be(90);

        (await owner.PutAsJsonAsync(url, new { maxLifetimeDays = 90, expectedVersion = await WorkspaceVersionAsync() }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent, "an unchanged cap is a no-op, not a refusal");
        (await owner.PutAsJsonAsync(url, new { maxLifetimeDays = (int?)null, expectedVersion = await WorkspaceVersionAsync() }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var rows = await WorkspaceRowsAsync();
        rows.Should().HaveCount(2, "one row per real change; the refused and no-op writes write none");
        rows[0].Severity.Should().Be("Info", "setting a cap tightens the policy");
        rows[0].BeforeJson!.RootElement.GetProperty("apiTokenMaxLifetimeDays").ValueKind.Should().Be(JsonValueKind.Null);
        rows[0].AfterJson!.RootElement.GetProperty("apiTokenMaxLifetimeDays").GetInt32().Should().Be(90);
        rows[1].Severity.Should().Be("Warning", "removing the cap loosens the policy");
        rows[1].BeforeJson!.RootElement.GetProperty("apiTokenMaxLifetimeDays").GetInt32().Should().Be(90);
        rows[1].AfterJson!.RootElement.GetProperty("apiTokenMaxLifetimeDays").ValueKind.Should().Be(JsonValueKind.Null);
        rows.Should().OnlyContain(r => r.ActorUserId == _a.User.Id);
    }

    [Fact]
    public async Task AnAdminMayChangeSharedSettings_ButNotTheTokenCap()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var admin = await ClientFor(_ana, factory);
        var workspace = $"/api/v1/workspaces/{_a.WorkspaceId}";

        (await admin.PutAsJsonAsync($"{workspace}/settings", new
        {
            allowPublicSharing = false,
            allowGuestInvites = false,
            defaultMemberRole = "Member",
            invitationExpiryDays = 7,
            expectedVersion = await WorkspaceVersionAsync(),
        })).StatusCode.Should().Be(HttpStatusCode.NoContent, "the shared settings command allows Owner and Admin");

        (await admin.PutAsJsonAsync($"{workspace}/settings/api-token-policy", new { maxLifetimeDays = 30, expectedVersion = await WorkspaceVersionAsync() }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden, "the token cap is Owner only, whatever the shared settings allow");

        var settings = await admin.GetFromJsonAsync<JsonElement>($"{workspace}/settings");
        settings.GetProperty("apiTokenMaxLifetimeDays").ValueKind.Should().Be(JsonValueKind.Null, "the refused change left the cap unset");
        (await WorkspaceRowsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task IssuedTokensRespectTheCap_AndAnEarlierTokenKeepsItsExpiry()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);
        var url = $"/api/v1/workspaces/{_a.WorkspaceId}/settings/api-token-policy";
        var now = DateTimeOffset.UtcNow;

        var earlier = await IssueAsync(now.AddDays(300), "Before the cap");
        earlier.Succeeded.Should().BeTrue("no cap yet, so a 300-day token is within the platform maximum");

        (await owner.PutAsJsonAsync(url, new { maxLifetimeDays = 30, expectedVersion = await WorkspaceVersionAsync() }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var beyond = await IssueAsync(now.AddDays(31), "Beyond the cap");
        beyond.Succeeded.Should().BeFalse();
        beyond.Errors.Should().Contain(e => e.Contains("30 days in this workspace"));

        var noExpiry = await IssueAsync(null, "No expiry");
        noExpiry.Succeeded.Should().BeFalse("an API token needs an expiry, cap or not");

        var within = await IssueAsync(now.AddDays(29), "Within the cap");
        within.Succeeded.Should().BeTrue();

        var tokens = await TokensAsync();
        tokens.Single(t => t.Id == earlier.Data!.Id).ExpiresAt.Should().BeCloseTo(now.AddDays(300), TimeSpan.FromMinutes(1),
            "lowering the cap does not shorten a token already issued");
        tokens.Single(t => t.Id == earlier.Data!.Id).Status.Should().Be(ApiTokenStatus.Active);
        tokens.Should().NotContain(t => t.Name == "Beyond the cap");
        tokens.Should().NotContain(t => t.Name == "No expiry");
    }

    private async Task<Result<CreatedApiTokenDto>> IssueAsync(DateTimeOffset? expiresAt, string name)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(_a.AccountId, _a.WorkspaceId, _a.User.Id);
        await using var db = _fixture.CreateAppContext(tenant);
        var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), tenant);

        var current = new Mock<ICurrentRequestContext>();
        current.Setup(c => c.UserId).Returns(_a.User.Id);
        current.Setup(c => c.SessionId).Returns(Guid.NewGuid());
        current.Setup(c => c.RequireAccountId()).Returns(_a.AccountId);
        var stepUp = new Mock<ISecurityStepUpService>();
        stepUp.Setup(s => s.ConsumeAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<StepUpPurpose>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(t => t.UtcNow).Returns(() => DateTimeOffset.UtcNow);

        var handler = new CreateApiTokenCommandHandler(
            db, current.Object, stepUp.Object, new ApiTokenSecretService(), clock.Object,
            NullLogger<CreateApiTokenCommandHandler>.Instance, new Mock<IAuditService>().Object,
            Mock.Of<ISecurityNotice>(),
            new WorkspaceApiTokenPolicyFactsReader(db));

        await using var tx = await db.Database.BeginTransactionAsync();
        await rls.ApplyAsync(default);
        var result = await handler.Handle(new CreateApiTokenCommand(
            _a.WorkspaceId, name, expiresAt, ["work:read"], "proof-token"), CancellationToken.None);
        if (result.Succeeded)
            await db.SaveChangesAsync();
        await tx.CommitAsync();
        return result;
    }

    private async Task<List<ApiToken>> TokensAsync()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await ctx.ApiTokens.AsNoTracking().Where(t => t.WorkspaceId == _a.WorkspaceId).ToListAsync();
    }

    private async Task<long> WorkspaceVersionAsync()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await ctx.Workspaces.AsNoTracking().Where(w => w.Id == _a.WorkspaceId).Select(w => w.Version).SingleAsync();
    }

    private async Task<List<AuditLog>> WorkspaceRowsAsync()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await ctx.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == _a.WorkspaceId && a.Action == "WorkspaceApiTokenPolicyChanged")
            .OrderBy(a => a.OccurredAt).ThenBy(a => a.RecordedAt)
            .ToListAsync();
    }
}
