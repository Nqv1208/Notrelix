using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Infrastructure.Billing;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// What the end of a paid plan lists by name (UC-BIL-I05), over HTTP on the application role: the Owner of the account is
/// shown the workspaces, people and rules they may see, only counts for the rest, and nothing of another account.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingOverLimitNamesRealRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;

    public BillingOverLimitNamesRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "over-a@example.com", "OverA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "over-b@example.com", "OverB", "hash");
        _host = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    private async Task SeedAsync(Action<Notrelix.Infrastructure.Data.ApplicationDbContext, DateTimeOffset> seed)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        seed(owner, DateTimeOffset.UtcNow);
        await owner.SaveChangesAsync();
    }

    private async Task<(HttpStatusCode Status, string Text)> PreviewAsync(User who, Guid workspaceId)
    {
        using var client = _host.CreateClient();
        using (var scope = _host.Services.CreateScope())
            client.DefaultRequestHeaders.Authorization =
                new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who));
        using var response = await client.GetAsync($"/api/v1/workspaces/{workspaceId}/billing/subscription/end-preview");
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static AutomationRule Rule(Guid accountId, Guid workspaceId, string name, Guid by, DateTimeOffset at)
    {
        var rule = AutomationRule.Create(
            accountId, workspaceId, name, AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ItemMovedToGroup", $$"""{"groupId":"{{Guid.NewGuid()}}"}"""),
                AutomationActionDefinition.Create("Webhook", """{"webhookPath":"over-limit"}""")),
            by, at);
        rule.Enable(by, at);
        return rule;
    }

    [Fact]
    public async Task ThingsOverALimit_AreNamedOnlyWhereTheCallerMaySeeThem_AndNeverAcrossAccounts()
    {
        var other = await AppRoleUsers.AddAsync(_fixture, "over-colleague@example.com", "Colleague", "hash");
        var mine = Guid.Empty;
        await SeedAsync((db, now) =>
        {
            db.AccountMembers.Add(AccountMember.Create(_a.AccountId, _a.User.Id, AccountRole.Owner, _a.User.Id, now));
            db.Subscriptions.Add(Subscription.Create(
                _a.AccountId, PlanCatalogSeed.ProId, SubscriptionTier.Pro, now.AddDays(-1), now.AddDays(29), null, now));

            // A second workspace the caller belongs to, then one they do not.
            var held = Workspace.Create(_a.AccountId, _a.User.Id, "Held Second", $"held-{Guid.NewGuid():N}", now.AddMinutes(1));
            var hidden = Workspace.Create(_a.AccountId, other.Id, "Hidden Third", $"hidden-{Guid.NewGuid():N}", now.AddMinutes(2));
            mine = held.Id;
            db.Workspaces.AddRange(held, hidden);
            db.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, held.Id, _a.User.Id, WorkspaceRole.Owner, _a.User.Id, now));
            db.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, hidden.Id, other.Id, WorkspaceRole.Owner, other.Id, now));

            // What a request may read follows the access grant projected from the membership.
            db.AccessGrants.Add(new AccessGrant(
                accountId: _a.AccountId, workspaceId: held.Id, userId: _a.User.Id, sourceContext: "Workspace",
                membershipStatus: "Active", roleCodes: ["Owner"], permissionCodes: [], isAccountAdmin: false, isWorkspaceAdmin: true, grantedAt: now));

            // Ten seats: the caller, the colleague and eight more; then one person the caller can see and one they cannot.
            for (var i = 0; i < 10; i++)
            {
                var name = i switch { 8 => "Visible Eleventh", 9 => "Secret Twelfth", _ => $"Early {i}" };
                var user = User.Create($"seat-{Guid.NewGuid():N}@example.com", name, "hash", now, true);
                db.Users.Add(user);
                db.WorkspaceMembers.Add(WorkspaceMember.Create(
                    _a.AccountId, i == 9 ? hidden.Id : _a.WorkspaceId, user.Id, WorkspaceRole.Member, _a.User.Id, now.AddMinutes(10 + i)));
            }

            // Seven rules on a plan that falls back to five: the two newest are over, one of them in the hidden workspace.
            for (var i = 1; i <= 5; i++)
                db.AutomationRules.Add(Rule(_a.AccountId, _a.WorkspaceId, $"Early rule {i}", _a.User.Id, now.AddMinutes(i)));
            db.AutomationRules.Add(Rule(_a.AccountId, _a.WorkspaceId, "Visible sixth rule", _a.User.Id, now.AddMinutes(6)));
            db.AutomationRules.Add(Rule(_a.AccountId, hidden.Id, "Secret seventh rule", other.Id, now.AddMinutes(7)));

            db.AutomationRules.Add(Rule(_b.AccountId, _b.WorkspaceId, "Other account rule", _b.User.Id, now.AddMinutes(8)));
        });

        var (status, text) = await PreviewAsync(_a.User, _a.WorkspaceId);

        status.Should().Be(HttpStatusCode.OK, text);
        var effects = JsonDocument.Parse(text).RootElement.GetProperty("effects").EnumerateArray()
            .ToDictionary(e => e.GetProperty("code").GetString()!);
        Items("WORKSPACE_COUNT").Should().Be(("Held Second", 1), "two workspaces are over one, and one of them is not the caller's");
        Items("MEMBER_SEAT").Should().Be(("Visible Eleventh", 1));
        Items("AUTOMATION_RULE").Should().Be(("Visible sixth rule", 1));
        effects["AUTOMATION_RULE"].GetProperty("used").GetDecimal().Should().Be(7, "rules of every workspace count");
        text.Should().NotContain("Hidden Third").And.NotContain("Secret").And.NotContain("Other account").And.NotContain("OverB");

        // Another account's Owner gets nothing of this one.
        var (refused, body) = await PreviewAsync(_b.User, _a.WorkspaceId);
        refused.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        body.Should().NotContain("Visible");

        // The database itself answers nothing without the request's context, and nothing for a workspace not held.
        (await DirectCountAsync("SELECT count(*) FROM ops.billing_seat_order(@a, @w, false)", null)).Should().Be(0);
        (await DirectCountAsync("SELECT count(*) FROM ops.billing_rule_slot_order(@a, @w)", _b.User.Id)).Should().Be(0);
        mine.Should().NotBeEmpty();

        (string Names, int Hidden) Items(string code)
        {
            var items = effects[code].GetProperty("items");
            items.GetProperty("more").GetInt32().Should().Be(0);
            return (string.Join('|', items.GetProperty("names").EnumerateArray().Select(n => n.GetString())),
                items.GetProperty("hidden").GetInt32());
        }
    }

    private async Task<long> DirectCountAsync(string sql, Guid? userId)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        if (userId is { } user)
        {
            await using var set = new NpgsqlCommand(
                "SELECT set_config('app.current_user_id', @u, true), set_config('app.current_account_id', @a, true)", connection, transaction);
            set.Parameters.AddWithValue("u", user.ToString());
            set.Parameters.AddWithValue("a", _b.AccountId.ToString());
            await set.ExecuteNonQueryAsync();
        }

        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("a", _a.AccountId);
        command.Parameters.AddWithValue("w", _a.WorkspaceId);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
