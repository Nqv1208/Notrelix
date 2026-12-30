using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Governance.Roles;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The plan read and the contact-sales request over the real production graph on the application role. Only the Owner holds
/// ViewBilling, so a workspace Admin is refused on both; the Owner reads the catalog with prices; one account holds one open
/// request, and a person of another account cannot make one for this account.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingPlanCatalogAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _admin = null!;
    private WebApplicationFactory<Program>? _factory;

    public BillingPlanCatalogAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-billing-a05@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-billing-a05@example.com", "Bbb", "hash");
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _a);
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _b);
        _admin = await AppRoleMembers.AddAsync(_fixture, _a, "Adm", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(User who, HttpMethod method, string url, object? body = null)
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(method, url);
        if (method != HttpMethod.Get) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private string PlanUrl(AppRoleTenant tenant) => $"/api/v1/workspaces/{tenant.WorkspaceId}/billing/plan";

    private string ContactUrl(AppRoleTenant tenant) => $"/api/v1/workspaces/{tenant.WorkspaceId}/billing/contact-sales";

    private async Task<long> SalesAuditCountAsync(Guid accountId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'BillingSalesRequested'", connection);
        command.Parameters.AddWithValue("a", accountId);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> RequestCountAsync(Guid accountId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM billing.sales_requests WHERE account_id = @a", connection);
        command.Parameters.AddWithValue("a", accountId);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task TheOwnerReadsTheCatalogWithTierRevisionAndPrice()
    {
        var (status, body) = await SendAsync(_a.User, HttpMethod.Get, PlanUrl(_a));

        status.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(body);
        var plans = json.RootElement.GetProperty("availablePlans").EnumerateArray().ToList();
        plans.Select(p => p.GetProperty("code").GetString()).Should().Equal("free", "pro", "enterprise");
        var pro = plans.Single(p => p.GetProperty("code").GetString() == "pro");
        pro.GetProperty("tier").GetString().Should().Be("Pro");
        pro.GetProperty("revision").GetInt32().Should().Be(1);
        pro.GetProperty("price").GetProperty("amount").GetDecimal().Should().BeGreaterThanOrEqualTo(0);
        plans.Single(p => p.GetProperty("code").GetString() == "enterprise").GetProperty("contractPriced").GetBoolean().Should().BeTrue();
        json.RootElement.GetProperty("currentPlan").GetProperty("code").GetString().Should().Be("free");
        json.RootElement.GetProperty("salesRequest").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task AWorkspaceAdmin_IsRefused_OnThePlanReadAndOnContactSales_AndNothingIsStored()
    {
        var read = await SendAsync(_admin, HttpMethod.Get, PlanUrl(_a));
        var ask = await SendAsync(_admin, HttpMethod.Post, ContactUrl(_a));

        read.Status.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        ask.Status.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        (await RequestCountAsync(_a.AccountId)).Should().Be(0);
    }

    /// <summary>A Member who holds ViewBilling through a custom role the Owner made so that its holders can see invoices.</summary>
    private async Task<User> InvoiceViewerAsync()
    {
        var viewer = await AppRoleMembers.AddAsync(_fixture, _a, "Viewer", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        var role = CustomRole.Create(_a.AccountId, "Invoice viewer", null, CustomRoleBase.Member, ["ViewBilling"], [], _a.User.Id, DateTimeOffset.UtcNow);
        owner.CustomRoles.Add(role);
        owner.MemberRoleAssignments.Add(MemberRoleAssignment.Create(_a.AccountId, _a.WorkspaceId, viewer.Id, role.Id, DateTimeOffset.UtcNow));
        await owner.SaveChangesAsync();
        return viewer;
    }

    [Fact]
    public async Task AMemberWhoOnlyHoldsViewBilling_IsRefused_OnSalesContactTrialCheckoutAndPortal_AndNothingIsStored()
    {
        var viewer = await InvoiceViewerAsync();
        var billing = $"/api/v1/workspaces/{_a.WorkspaceId}/billing";

        var results = new[]
        {
            await SendAsync(viewer, HttpMethod.Post, ContactUrl(_a)),
            await SendAsync(viewer, HttpMethod.Post, billing + "/trial", new { planCode = "pro" }),
            await SendAsync(viewer, HttpMethod.Post, billing + "/checkout", new { operationId = Guid.NewGuid(), planCode = "pro" }),
            await SendAsync(viewer, HttpMethod.Post, billing + "/portal", new { operationId = Guid.NewGuid() }),
        };

        results.Should().OnlyContain(r => r.Status == HttpStatusCode.Forbidden || r.Status == HttpStatusCode.NotFound);
        (await RequestCountAsync(_a.AccountId)).Should().Be(0);
    }

    [Fact]
    public async Task TheOwnerStillStartsATrial()
    {
        var trial = await SendAsync(_a.User, HttpMethod.Post, $"/api/v1/workspaces/{_a.WorkspaceId}/billing/trial", new { planCode = "pro" });

        trial.Status.Should().Be(HttpStatusCode.OK, trial.Body);
    }

    [Fact]
    public async Task APersonOfAnotherAccount_CannotAskSalesForThisAccount()
    {
        var ask = await SendAsync(_b.User, HttpMethod.Post, ContactUrl(_a));

        ask.Status.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        (await RequestCountAsync(_a.AccountId)).Should().Be(0);
        (await RequestCountAsync(_b.AccountId)).Should().Be(0);
    }

    [Fact]
    public async Task TheOwnerAsksSalesTwice_OneRequestIsStored_AndThePlanReadShowsIt()
    {
        var first = await SendAsync(_a.User, HttpMethod.Post, ContactUrl(_a));
        var second = await SendAsync(_a.User, HttpMethod.Post, ContactUrl(_a));

        first.Status.Should().Be(HttpStatusCode.OK);
        using (var one = JsonDocument.Parse(first.Body)) one.RootElement.GetProperty("alreadyRequested").GetBoolean().Should().BeFalse();
        using (var two = JsonDocument.Parse(second.Body))
        {
            two.RootElement.GetProperty("alreadyRequested").GetBoolean().Should().BeTrue();
        }
        (await RequestCountAsync(_a.AccountId)).Should().Be(1);
        (await SalesAuditCountAsync(_a.AccountId)).Should().Be(1, "the repeated request leaves no second entry");

        var read = await SendAsync(_a.User, HttpMethod.Get, PlanUrl(_a));
        using var json = JsonDocument.Parse(read.Body);
        json.RootElement.GetProperty("salesRequest").GetProperty("requestedAt").GetString().Should().NotBeNullOrEmpty();

        var other = await SendAsync(_b.User, HttpMethod.Get, PlanUrl(_b));
        using var otherJson = JsonDocument.Parse(other.Body);
        otherJson.RootElement.GetProperty("salesRequest").ValueKind.Should().Be(JsonValueKind.Null, "another account never sees this request");
    }
}
