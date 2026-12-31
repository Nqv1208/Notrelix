using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.API;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Domain.Billing.Payments;
using Notrelix.Domain.Operators;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.Billing;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Operators;

/// <summary>
/// Void and credit from the console on the production-shaped database: the console runs as <c>notrelix_operator</c>, and the
/// tenant sees the result on its invoice. The provider is a fake that keeps what it was told, so a repeat after a lost answer
/// can be checked. No call reaches Stripe.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class OperatorInvoiceIntegrationTests : IAsyncLifetime
{
    private const string OperatorEmail = "ops-invoices@notrelix.test";
    private const string OperatorPassword = "Operator-Pass-12345";

    private readonly AppRoleTestContainer _fixture;
    private readonly FakeProvider _provider = new();
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _tenant = null!;
    private Guid _open;
    private Guid _paid;

    public OperatorInvoiceIntegrationTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _host = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString)
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IBillingInvoiceProvider>();
                services.RemoveAll<IBillingInvoiceCorrectionProvider>();
                services.AddSingleton<IBillingInvoiceProvider>(_provider);
                services.AddSingleton<IBillingInvoiceCorrectionProvider>(_provider);
            }));

        string hash;
        using (var scope = _host.Services.CreateScope())
            hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword(OperatorPassword);

        _tenant = await AppRoleTenants.SeedAsync(_fixture, "operator-invoices@example.com", "OpInvoices", "hash");
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _tenant);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        await PlanCatalogSeed.EnsureAsync(owner);
        owner.OperatorAccounts.Add(OperatorAccount.Create(OperatorEmail, "Ops", hash, DateTimeOffset.UtcNow));
        var open = Issued("in_open", "N-1");
        var paid = Issued("in_paid", "N-2");
        paid.MarkPaid(DateTimeOffset.UtcNow);
        owner.Invoices.AddRange(open, paid);
        await owner.SaveChangesAsync();
        (_open, _paid) = (open.Id, paid.Id);
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    private Invoice Issued(string providerId, string number) => Invoice.RecordIssued(
        _tenant.AccountId, null,
        new IssuedInvoiceFacts(
            providerId, number, Money.Create(100000m, "VND"), 100000m, 100000m, null, null, DateTimeOffset.UtcNow, null,
            null, null, [], false),
        DateTimeOffset.UtcNow);

    private sealed class FakeProvider : IBillingInvoiceProvider, IBillingInvoiceCorrectionProvider
    {
        public Dictionary<string, string> Status { get; } = new() { ["in_open"] = "open", ["in_paid"] = "paid" };
        public List<ProviderCreditNote> Notes { get; } = [];
        public int Voids { get; private set; }

        /// <summary>The next change is made, but its answer is lost.</summary>
        public bool LoseAnswer { get; set; }

        private BillingProviderResult<T> Answer<T>(T value) where T : class
        {
            if (!LoseAnswer) return BillingProviderResult<T>.Success(value);
            LoseAnswer = false;
            return BillingProviderResult<T>.Failure(BillingProviderErrors.Unavailable, retryable: true);
        }

        public Task<BillingProviderResult<ProviderInvoiceState>> GetInvoiceStateAsync(string providerInvoiceId, CancellationToken cancellationToken) =>
            Task.FromResult(BillingProviderResult<ProviderInvoiceState>.Success(new ProviderInvoiceState(Status[providerInvoiceId])));

        public Task<BillingProviderResult<ProviderInvoiceState>> VoidInvoiceAsync(
            string idempotencyKey, string providerInvoiceId, CancellationToken cancellationToken)
        {
            Voids++;
            Status[providerInvoiceId] = "void";
            return Task.FromResult(Answer(new ProviderInvoiceState("void")));
        }

        public Task<BillingProviderResult<ProviderCreditNotes>> ListCreditNotesAsync(string providerInvoiceId, CancellationToken cancellationToken) =>
            Task.FromResult(BillingProviderResult<ProviderCreditNotes>.Success(new ProviderCreditNotes(Notes.ToList())));

        public Task<BillingProviderResult<ProviderCreditNote>> CreateCreditNoteAsync(CreateProviderCreditNote request, CancellationToken cancellationToken)
        {
            var note = new ProviderCreditNote(request.AmountMinor, false, request.OperationId);
            Notes.Add(note);
            return Task.FromResult(Answer(note));
        }

        public Task<BillingProviderResult<ProviderInvoicePayment>> PayInvoiceAsync(PayProviderInvoice request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<BillingProviderResult<ProviderHostedSession>> GetInvoiceDocumentAsync(string providerInvoiceId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private async Task<HttpClient> OperatorAsync()
    {
        var client = _host.CreateClient();
        var response = await client.PostAsJsonAsync("/operator/v1/auth/sign-in", new { email = OperatorEmail, password = OperatorPassword });
        var token = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    private string Url(Guid invoice, string action) =>
        $"/operator/v1/accounts/{_tenant.AccountId}/billing/invoices/{invoice}/{action}";

    private async Task<JsonElement> ListedAsync(HttpClient op, Guid invoice)
    {
        var list = await op.GetFromJsonAsync<JsonElement>($"/operator/v1/accounts/{_tenant.AccountId}/billing/invoices");
        return list.EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == invoice);
    }

    private async Task<JsonElement> TenantInvoiceAsync(Guid invoice)
    {
        using var scope = _host.Services.CreateScope();
        using var client = _host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new(
            "Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(_tenant.User));
        return await client.GetFromJsonAsync<JsonElement>($"/api/v1/workspaces/{_tenant.WorkspaceId}/billing/invoices/{invoice}");
    }

    [Fact]
    public async Task ALostAnswerIsResolvedByAsking_TheCreditIsMadeOnce_AndTheTenantSeesIt()
    {
        using var op = await OperatorAsync();
        var version = (await ListedAsync(op, _paid)).GetProperty("version").GetInt64();
        var body = new { amount = 30000m, reason = "goodwill", expectedVersion = version, operationId = Guid.NewGuid() };

        _provider.LoseAnswer = true;
        var lost = await op.PostAsJsonAsync(Url(_paid, "credit"), body);
        var again = await op.PostAsJsonAsync(Url(_paid, "credit"), body);
        var third = await op.PostAsJsonAsync(Url(_paid, "credit"), body);

        lost.StatusCode.Should().Be(HttpStatusCode.Conflict);
        again.StatusCode.Should().Be(HttpStatusCode.OK, await again.Content.ReadAsStringAsync());
        third.StatusCode.Should().Be(HttpStatusCode.OK);
        _provider.Notes.Should().ContainSingle().Which.AmountMinor.Should().Be(30000);
        var tenant = await TenantInvoiceAsync(_paid);
        tenant.GetProperty("creditedAmount").GetDecimal().Should().Be(30000m);
        tenant.GetProperty("total").GetDecimal().Should().Be(100000m, "the original stays");

        var tooMuch = await op.PostAsJsonAsync(Url(_paid, "credit"), new
        {
            amount = 80000m,
            reason = "x",
            expectedVersion = (await ListedAsync(op, _paid)).GetProperty("version").GetInt64(),
            operationId = Guid.NewGuid(),
        });
        tooMuch.StatusCode.Should().Be(HttpStatusCode.Conflict);
        _provider.Notes.Should().ContainSingle();
    }

    /// <summary>The page was reloaded after a lost answer, so the second try has a new id and an old credited amount.</summary>
    [Fact]
    public async Task ACreditTheConsoleDoesNotKnow_IsShown_BeforeAnotherOneCanBeMade()
    {
        using var op = await OperatorAsync();
        var version = (await ListedAsync(op, _paid)).GetProperty("version").GetInt64();
        _provider.LoseAnswer = true;
        await op.PostAsJsonAsync(Url(_paid, "credit"), new { amount = 30000m, reason = "goodwill", expectedVersion = version, operationId = Guid.NewGuid() });

        var second = new { amount = 30000m, reason = "goodwill", expectedVersion = version, operationId = Guid.NewGuid() };
        (await op.PostAsJsonAsync(Url(_paid, "credit"), second)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await op.PostAsJsonAsync(Url(_paid, "credit"), second)).StatusCode.Should().Be(HttpStatusCode.Conflict, "the same click again sends nothing either");

        _provider.Notes.Should().ContainSingle();
        var listed = await ListedAsync(op, _paid);
        listed.GetProperty("credited").GetDecimal().Should().Be(30000m);

        var deliberate = await op.PostAsJsonAsync(Url(_paid, "credit"), new
        {
            amount = 20000m,
            reason = "more",
            expectedVersion = listed.GetProperty("version").GetInt64(),
            operationId = Guid.NewGuid(),
        });
        deliberate.StatusCode.Should().Be(HttpStatusCode.OK, await deliberate.Content.ReadAsStringAsync());
        (await ListedAsync(op, _paid)).GetProperty("credited").GetDecimal().Should().Be(50000m);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData(null)]
    public async Task WithoutAReason_NothingIsSentToTheProvider(string? reason)
    {
        using var op = await OperatorAsync();
        async Task<HttpStatusCode> AskAsync(Guid invoice, string action) => (await op.PostAsJsonAsync(Url(invoice, action), new
        {
            amount = 1000m,
            reason,
            expectedVersion = (await ListedAsync(op, invoice)).GetProperty("version").GetInt64(),
            operationId = Guid.NewGuid(),
        })).StatusCode;

        ((int)await AskAsync(_open, "void")).Should().BeInRange(400, 499);
        ((int)await AskAsync(_paid, "credit")).Should().BeInRange(400, 499);
        _provider.Voids.Should().Be(0);
        _provider.Notes.Should().BeEmpty();
    }

    [Fact]
    public async Task AnOpenInvoiceIsVoided_APaidOneIsNot_AndTheHistoryNamesTheOperator()
    {
        using var op = await OperatorAsync();
        var refused = await op.PostAsJsonAsync(Url(_paid, "void"), new
        {
            reason = "x",
            expectedVersion = (await ListedAsync(op, _paid)).GetProperty("version").GetInt64(),
            operationId = Guid.NewGuid(),
        });
        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        _provider.Voids.Should().Be(0);

        var voided = await op.PostAsJsonAsync(Url(_open, "void"), new
        {
            reason = "issued in error",
            expectedVersion = (await ListedAsync(op, _open)).GetProperty("version").GetInt64(),
            operationId = Guid.NewGuid(),
        });
        voided.StatusCode.Should().Be(HttpStatusCode.OK, await voided.Content.ReadAsStringAsync());
        (await TenantInvoiceAsync(_open)).GetProperty("status").GetString().Should().Be("Void");

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        owner.AccountAdminChanges.Where(c => c.AccountId == _tenant.AccountId && c.Kind == "BillingInvoiceChanged")
            .ToList().Should().ContainSingle().Which.ActorUserId.Should().BeNull();
    }
}
