using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.Billing;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// <c>GET /api/v1/accounts/{accountId}/billing/plan-label</c> over the real HTTP graph under the application role: the plan name of an
/// Account is read by its Owner and Admin only, through the plan Billing already resolves (a subscription of the Account, else the
/// default plan), and follows a plan change without touching the Account row. A plain Member, a person of another tenant and an unknown
/// Account are refused, so the client shows no label.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AccountPlanLabelAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _owner = null!;
    private AppRoleTenant _admin = null!;
    private AppRoleTenant _member = null!;
    private AppRoleTenant _stranger = null!;
    private Guid _account;

    public AccountPlanLabelAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _owner = await AppRoleTenants.SeedAsync(_fixture, "owner-planlabel@example.com", "Own", "hash");
        _admin = await AppRoleTenants.SeedAsync(_fixture, "admin-planlabel@example.com", "Adm", "hash");
        _member = await AppRoleTenants.SeedAsync(_fixture, "member-planlabel@example.com", "Mem", "hash");
        _stranger = await AppRoleTenants.SeedAsync(_fixture, "stranger-planlabel@example.com", "Str", "hash");

        var now = DateTimeOffset.UtcNow;
        var account = Account.Create("Plan Label Co", $"plan-label-{Guid.NewGuid():N}"[..24], AccountType.Team, _owner.User.Id, now);
        _account = account.Id;
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(tenant);
        ctx.Accounts.Add(account);
        foreach (var (user, role) in new[] { (_owner.User.Id, AccountRole.Owner), (_admin.User.Id, AccountRole.Admin), (_member.User.Id, AccountRole.Member) })
        {
            ctx.AccountMembers.Add(AccountMember.Create(account.Id, user, role, _owner.User.Id, now));
            ctx.AccessGrants.Add(new AccessGrant(
                accountId: account.Id, workspaceId: null, userId: user, sourceContext: "Account",
                membershipStatus: "Active", roleCodes: [role.ToString()], permissionCodes: [],
                isAccountAdmin: role is AccountRole.Owner or AccountRole.Admin, isWorkspaceAdmin: false, grantedAt: now));
        }

        await ctx.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<HttpResponseMessage> GetAsync(AppRoleTenant who, string url, Guid? actingIn = null)
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var client = factory.CreateClient();
        using (var scope = factory.Services.CreateScope())
        {
            var token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who.User);
            client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        }

        if (actingIn is { } account) client.DefaultRequestHeaders.Add("X-Account-Id", account.ToString());
        var response = await client.GetAsync(url);
        await response.Content.LoadIntoBufferAsync();
        return response;
    }

    private string LabelUrl(Guid account) => $"/api/v1/accounts/{account}/billing/plan-label";

    private async Task<JsonElement> LabelAsync(AppRoleTenant who)
    {
        var response = await GetAsync(who, LabelUrl(_account));
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task<string> AccountRowAsync()
    {
        var response = await GetAsync(_owner, "/api/v1/accounts/current", _account);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        using var json = JsonDocument.Parse(body);
        return $"{json.RootElement.GetProperty("name").GetString()}|{json.RootElement.GetProperty("version").GetInt64()}";
    }

    [Fact]
    public async Task AnOwnerAndAnAdmin_ReadTheDefaultPlanName_OfAnAccountWithoutASubscription()
    {
        foreach (var who in new[] { _owner, _admin })
        {
            var label = await LabelAsync(who);
            label.GetProperty("code").GetString().Should().Be("free");
            label.GetProperty("name").GetString().Should().Be("Free");
            label.GetProperty("tier").GetString().Should().Be("Free");
        }
    }

    [Fact]
    public async Task TheLabelFollowsABillingPlanChange_AndTheAccountRowIsUnchanged()
    {
        var before = await AccountRowAsync();
        (await LabelAsync(_owner)).GetProperty("name").GetString().Should().Be("Free");

        var now = DateTimeOffset.UtcNow;
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using (var ctx = _fixture.CreateOwnerContext(tenant))
        {
            ctx.Subscriptions.Add(Subscription.Create(_account, PlanCatalogSeed.ProId, SubscriptionTier.Pro, now.AddDays(-1), now.AddYears(1), null, now));
            await ctx.SaveChangesAsync();
        }

        var label = await LabelAsync(_admin);
        label.GetProperty("code").GetString().Should().Be("pro");
        label.GetProperty("name").GetString().Should().Be("Pro");
        (await AccountRowAsync()).Should().Be(before, "the plan is a Billing fact; the Account is not written");
    }

    [Fact]
    public async Task AMemberAPersonOfAnotherTenantAndAnUnknownAccount_AreRefused_WithNothingToShow()
    {
        var member = await GetAsync(_member, LabelUrl(_account));
        var stranger = await GetAsync(_stranger, LabelUrl(_account));
        var unknown = await GetAsync(_owner, LabelUrl(Guid.NewGuid()));

        foreach (var refused in new[] { member, stranger, unknown })
        {
            refused.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
            (await refused.Content.ReadAsStringAsync()).Should().NotContain("Free").And.NotContain("plan-label-");
        }

        stranger.StatusCode.Should().Be(unknown.StatusCode, "an Account that exists reads like one that does not");
    }

    [Fact]
    public async Task TheLabelCarriesNoPriceLimitOrSubscriptionState()
    {
        var label = await LabelAsync(_owner);

        label.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("code", "name", "tier");
    }
}
