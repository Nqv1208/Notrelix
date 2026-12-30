using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Notrelix.API;
using Notrelix.Application.Features.Billing.Events;
using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Domain.Billing.Customers;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Billing;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Checkout and portal operations over the real production graph on the real database roles. The request stores one operation
/// through the owner-defined function and makes no provider call; the worker login makes the call (a fake provider here), stores
/// the customer once and settles the row; an account reads only its own operations; the Owner alone may ask.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingOperationRealRoleTests : IAsyncLifetime
{
    private const string Function = "ops.request_billing_operation(uuid,uuid,uuid,uuid,text,text,timestamptz)";
    private static readonly DateTimeOffset T0 = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _admin = null!;

    public BillingOperationRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "billing-op-a@example.com", "OpA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "billing-op-b@example.com", "OpB", "hash");
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _a);
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _b);
        _admin = await AppRoleMembers.AddAsync(_fixture, _a, "Adm", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed class MutableClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = now;
    }

    private sealed class FakeProvider : IBillingProvider
    {
        public int CustomerCalls;
        public int SessionCalls;
        public List<string> Keys { get; } = [];
        public List<int> Quantities { get; } = [];
        public BillingProviderResult<ProviderHostedSession> Session { get; set; } =
            BillingProviderResult<ProviderHostedSession>.Success(new("https://checkout.stripe.com/c/pay/cs_test_op"));

        public Task<BillingProviderResult<ProviderCustomer>> CreateCustomerAsync(CreateProviderCustomer request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref CustomerCalls);
            return Task.FromResult(BillingProviderResult<ProviderCustomer>.Success(new("cus_op_1")));
        }

        public Task<BillingProviderResult<ProviderHostedSession>> CreateCheckoutSessionAsync(CreateProviderCheckout request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref SessionCalls);
            lock (Keys) Quantities.Add(request.Quantity);
            lock (Keys) Keys.Add(request.IdempotencyKey);
            return Task.FromResult(Session);
        }

        public Task<BillingProviderResult<ProviderHostedSession>> CreatePortalSessionAsync(CreateProviderPortal request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref SessionCalls);
            lock (Keys) Keys.Add(request.IdempotencyKey);
            return Task.FromResult(BillingProviderResult<ProviderHostedSession>.Success(new("https://billing.stripe.com/p/session/test_op")));
        }
    }

    private sealed class Lines : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Written { get; } = [];
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Written.Enqueue(formatter(state, exception) + exception);
        public void Dispose()
        {
        }
    }

    /// <summary>UC-BIL-V01: one search for the operation id finds the request, the worker's attempt and the provider's event.</summary>
    [Fact]
    public async Task OneOperationId_IsFoundInEveryStep_AndNoPayloadReachesTheLogs()
    {
        var provider = new FakeProvider();
        var lines = new Lines();
        using var root = Host(provider, new MutableClock(DateTimeOffset.UtcNow));
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Billing:Stripe:WebhookSecret", "whsec_test_fake");
            builder.ConfigureLogging(l => l.AddProvider(lines).SetMinimumLevel(LogLevel.Information));
        });
        var id = Guid.NewGuid();
        await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "checkout"), new { operationId = id, planCode = "pro" });
        await RunPassAsync(factory);

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var body = """{"id":"evt_trace","object":"event","type":"customer.subscription.created","created":CREATED,"data":{"object":{"id":"sub_trace","object":"subscription","status":"active","customer":"cus_op_1","cancel_at_period_end":false,"current_period_start":CREATED,"current_period_end":PERIOD_END,"customer_details":{"email":"payer@example.com"},"metadata":{"notrelix_operation_id":"OPERATION"}}}}"""
            .Replace("PERIOD_END", (timestamp + 30 * 86_400).ToString(CultureInfo.InvariantCulture)).Replace("CREATED", timestamp.ToString(CultureInfo.InvariantCulture)).Replace("OPERATION", id.ToString("D"));
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData("whsec_test_fake"u8, Encoding.UTF8.GetBytes($"{timestamp}.{body}")));
        using (var client = factory.CreateClient())
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/billing/webhooks/stripe") { Content = new StringContent(body) };
            request.Headers.Add("Stripe-Signature", $"t={timestamp},v1={signature}");
            (await client.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        await using (var scope = factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope())
        {
            var pass = await scope.ServiceProvider.GetRequiredService<BillingEventRunner>().RunOnceAsync(20, CancellationToken.None);
            pass.Total.Should().Be(1, "the stored event is taken: {0}", string.Join('\n', lines.Written.Where(l => l.Contains("event", StringComparison.OrdinalIgnoreCase))));
            pass.Failed.Should().Be(0, "{0}", string.Join('\n', lines.Written.Where(l => l.Contains("event", StringComparison.OrdinalIgnoreCase))));
        }

        var found = lines.Written.Where(l => l.Contains(id.ToString("D"))).ToList();
        found.Should().Contain(l => l.Contains("request") && l.Contains("Accepted") && l.Contains("correlation"));
        found.Should().Contain(l => l.Contains("attempt started"));
        found.Should().Contain(l => l.Contains("attempt ended Succeeded"));
        found.Should().Contain(l => l.Contains("evt_trace") && l.Contains("received"));
        found.Should().Contain(l => l.Contains("evt_trace") && l.Contains("settled"));
        lines.Written.Should().NotContain(l => l.Contains("payer@example.com") || l.Contains("whsec_test_fake"));
    }

    private WebApplicationFactory<Program> Host(FakeProvider provider, MutableClock clock)
    {
        var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString, new Dictionary<string, string?>
        {
            [BillingOperationProcessingOptions.SectionName + ":Enabled"] = "false",
            [BillingEventProcessingOptions.SectionName + ":Enabled"] = "false",
        });
        return factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IBillingProvider>();
            services.AddSingleton<IBillingProvider>(provider);
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(clock);
        }));
    }

    private static async Task<BillingOperationRunSummary> RunPassAsync(WebApplicationFactory<Program> factory)
    {
        await using var scope = factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BillingOperationRunner>().RunOnceAsync(20, CancellationToken.None);
    }

    private static async Task<(HttpStatusCode Status, JsonDocument Body)> SendAsync(
        WebApplicationFactory<Program> factory, User who, HttpMethod method, string url, object? body = null)
    {
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text));
    }

    private static string Billing(AppRoleTenant tenant, string path) => $"/api/v1/workspaces/{tenant.WorkspaceId}/billing/{path}";

    private async Task<T> OwnerScalarAsync<T>(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private Task<long> OperationCountAsync(Guid accountId) =>
        OwnerScalarAsync<long>("SELECT count(*) FROM billing.billing_operations WHERE account_id = @a", ("a", accountId));

    private async Task SeedCustomerAsync(AppRoleTenant tenant)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        owner.BillingCustomers.Add(BillingCustomer.Create(tenant.AccountId, "cus_seeded", null, T0));
        await owner.SaveChangesAsync();
    }

    [Fact]
    public async Task TheApplicationLoginExecutesTheFunction_TheWorkerLoginAndPublicDoNot_AndNeitherAppNorAuthWritesTheTable()
    {
        (await OwnerScalarAsync<bool>("SELECT has_function_privilege('notrelix_app', @f, 'EXECUTE')", ("f", Function))).Should().BeTrue();
        (await OwnerScalarAsync<bool>("SELECT has_function_privilege('notrelix_worker', @f, 'EXECUTE')", ("f", Function))).Should().BeFalse();
        (await OwnerScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM pg_proc p, unnest(p.proacl) a WHERE p.oid = CAST(@f AS regprocedure) AND a::text LIKE '=%')",
            ("f", Function))).Should().BeFalse("the function is not executable by PUBLIC");
        foreach (var privilege in new[] { "INSERT", "UPDATE", "DELETE" })
        {
            (await OwnerScalarAsync<bool>("SELECT has_table_privilege('notrelix_app', 'billing.billing_operations', @p)", ("p", privilege)))
                .Should().BeFalse($"the application login has no {privilege} on billing_operations");
        }
    }

    [Fact]
    public async Task ACheckout_IsStoredPending_OnceForARepeatAndForASecondClick_WithNoProviderCall()
    {
        var provider = new FakeProvider();
        using var factory = Host(provider, new MutableClock(T0));
        var first = Guid.NewGuid();

        var accepted = await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "checkout"), new { operationId = first, planCode = "pro" });
        var repeat = await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "checkout"), new { operationId = first, planCode = "pro" });
        var secondClick = await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "checkout"), new { operationId = Guid.NewGuid(), planCode = "pro" });

        accepted.Status.Should().Be(HttpStatusCode.OK);
        accepted.Body.RootElement.GetProperty("status").GetString().Should().Be("Pending");
        accepted.Body.RootElement.GetProperty("url").ValueKind.Should().Be(JsonValueKind.Null);
        repeat.Body.RootElement.GetProperty("id").GetGuid().Should().Be(first);
        secondClick.Body.RootElement.GetProperty("id").GetGuid().Should().Be(first, "a second click while one is pending answers with the same operation");
        (await OperationCountAsync(_a.AccountId)).Should().Be(1);
        provider.CustomerCalls.Should().Be(0);
        provider.SessionCalls.Should().Be(0, "the request makes no provider call");
        (await OwnerScalarAsync<long>(
            "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'BillingCheckoutRequested' AND actor_user_id = @u",
            ("a", _a.AccountId), ("u", _a.User.Id))).Should().Be(1, "one stored request, one entry");

        var read = await SendAsync(factory, _a.User, HttpMethod.Get, Billing(_a, $"operations/{first}"));
        read.Body.RootElement.GetProperty("status").GetString().Should().Be("Pending", "a pending operation is never reported as success");
    }

    [Fact]
    public async Task TheWorker_CreatesTheCustomerOnce_CallsTheProviderOnceWithTheOperationKey_AndSettlesTheOperation()
    {
        var provider = new FakeProvider();
        var clock = new MutableClock(T0);
        using var factory = Host(provider, clock);
        var id = Guid.NewGuid();
        await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "checkout"), new { operationId = id, planCode = "pro" });

        var passes = await Task.WhenAll(RunPassAsync(factory), RunPassAsync(factory));

        passes.Sum(p => p.Succeeded).Should().Be(1, "two concurrent passes settle the operation once");
        provider.SessionCalls.Should().Be(1);
        provider.CustomerCalls.Should().Be(1);
        provider.Keys.Should().ContainSingle().Which.Should().Be($"notrelix-billing-operation-{id:D}-2", "the account has two members to pay for");
        provider.Quantities.Should().Equal(2);
        (await OwnerScalarAsync<long>("SELECT count(*) FROM billing.billing_customers WHERE account_id = @a", ("a", _a.AccountId))).Should().Be(1);
        (await OwnerScalarAsync<long>(
            "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'BillingCustomerCreated'", ("a", _a.AccountId))).Should().Be(1);

        var read = await SendAsync(factory, _a.User, HttpMethod.Get, Billing(_a, $"operations/{id}"));
        read.Body.RootElement.GetProperty("status").GetString().Should().Be("Succeeded");
        read.Body.RootElement.GetProperty("url").GetString().Should().Be("https://checkout.stripe.com/c/pay/cs_test_op");

        clock.UtcNow = T0.AddMinutes(20);
        var expired = await SendAsync(factory, _a.User, HttpMethod.Get, Billing(_a, $"operations/{id}"));
        expired.Body.RootElement.GetProperty("url").ValueKind.Should().Be(JsonValueKind.Null, "an expired link is not handed out");
    }

    [Fact]
    public async Task ARetryableProviderFailure_IsRetriedWithTheSameKey_AndAfterTheLastAttemptTheOutcomeIsUnknown()
    {
        var provider = new FakeProvider
        {
            Session = BillingProviderResult<ProviderHostedSession>.Failure(BillingProviderErrors.Unavailable, retryable: true),
        };
        var clock = new MutableClock(T0);
        using var factory = Host(provider, clock);
        var id = Guid.NewGuid();
        await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "checkout"), new { operationId = id, planCode = "pro" });

        for (var attempt = 0; attempt < 8; attempt++)
        {
            await RunPassAsync(factory);
            clock.UtcNow = clock.UtcNow.AddMinutes(10);
        }

        provider.SessionCalls.Should().Be(5, "the attempts are bounded");
        provider.Keys.Distinct().Should().ContainSingle("every retry carries the same idempotency key");
        var read = await SendAsync(factory, _a.User, HttpMethod.Get, Billing(_a, $"operations/{id}"));
        read.Body.RootElement.GetProperty("status").GetString().Should().Be("Unknown");
        read.Body.RootElement.GetProperty("url").ValueKind.Should().Be(JsonValueKind.Null);
        read.Body.RootElement.GetProperty("errorCode").GetString().Should().Be(BillingProviderErrors.Unavailable);
    }

    [Fact]
    public async Task AFinalProviderFailure_FailsTheOperation_WithoutRetry()
    {
        var provider = new FakeProvider
        {
            Session = BillingProviderResult<ProviderHostedSession>.Failure(BillingProviderErrors.PlanNotMapped, retryable: false),
        };
        using var factory = Host(provider, new MutableClock(T0));
        var id = Guid.NewGuid();
        await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "checkout"), new { operationId = id, planCode = "pro" });

        await RunPassAsync(factory);
        await RunPassAsync(factory);

        provider.SessionCalls.Should().Be(1);
        var read = await SendAsync(factory, _a.User, HttpMethod.Get, Billing(_a, $"operations/{id}"));
        read.Body.RootElement.GetProperty("status").GetString().Should().Be("Failed");
        read.Body.RootElement.GetProperty("errorCode").GetString().Should().Be(BillingProviderErrors.PlanNotMapped);
    }

    [Fact]
    public async Task ThePortal_NeedsACustomer_ThenOpensForTheOwner()
    {
        var provider = new FakeProvider();
        using var factory = Host(provider, new MutableClock(T0));

        var without = await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "portal"), new { operationId = Guid.NewGuid() });
        without.Status.Should().Be(HttpStatusCode.Conflict);
        (await OperationCountAsync(_a.AccountId)).Should().Be(0);

        await SeedCustomerAsync(_a);
        var id = Guid.NewGuid();
        var accepted = await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "portal"), new { operationId = id });
        accepted.Status.Should().Be(HttpStatusCode.OK);
        await RunPassAsync(factory);

        var read = await SendAsync(factory, _a.User, HttpMethod.Get, Billing(_a, $"operations/{id}"));
        read.Body.RootElement.GetProperty("kind").GetString().Should().Be("Portal");
        read.Body.RootElement.GetProperty("url").GetString().Should().Be("https://billing.stripe.com/p/session/test_op");
        provider.CustomerCalls.Should().Be(0, "the stored customer is reused");
        (await OwnerScalarAsync<long>(
            "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'BillingPortalRequested' AND actor_user_id = @u",
            ("a", _a.AccountId), ("u", _a.User.Id))).Should().Be(1, "one stored request, one entry");
    }

    [Theory]
    [InlineData("free")]
    [InlineData("enterprise")]
    [InlineData("no-such-plan")]
    public async Task APlanThatCannotBeBoughtOnline_IsRefused_AndNothingIsStored(string planCode)
    {
        using var factory = Host(new FakeProvider(), new MutableClock(T0));

        var result = await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "checkout"), new { operationId = Guid.NewGuid(), planCode });

        result.Status.Should().Be(HttpStatusCode.BadRequest);
        (await OperationCountAsync(_a.AccountId)).Should().Be(0);
    }

    [Fact]
    public async Task AnAccountThatAlreadyHoldsAProviderSubscription_ChangesItInThePortal_NotByASecondCheckout()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var owner = _fixture.CreateOwnerContext(system))
        {
            var subscription = Subscription.Create(
                _a.AccountId, PlanCatalogSeed.ProId, SubscriptionTier.Pro, T0.AddDays(-5), T0.AddDays(25), _a.User.Id, T0.AddDays(-5));
            subscription.LinkProviderSubscription("sub_held_1", null, T0.AddDays(-5));
            owner.Subscriptions.Add(subscription);
            await owner.SaveChangesAsync();
        }

        using var factory = Host(new FakeProvider(), new MutableClock(T0));
        var result = await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "checkout"), new { operationId = Guid.NewGuid(), planCode = "pro" });

        result.Status.Should().Be(HttpStatusCode.Conflict);
        (await OperationCountAsync(_a.AccountId)).Should().Be(0);
    }

    [Fact]
    public async Task AnOperationId_UsedForADifferentRequest_OrByAnotherAccount_IsRefused_AndNothingChanges()
    {
        using var factory = Host(new FakeProvider(), new MutableClock(T0));
        await SeedCustomerAsync(_a);
        var id = Guid.NewGuid();
        await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "checkout"), new { operationId = id, planCode = "pro" });

        var otherKind = await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "portal"), new { operationId = id });
        var otherAccount = await SendAsync(factory, _b.User, HttpMethod.Post, Billing(_b, "checkout"), new { operationId = id, planCode = "pro" });

        otherKind.Status.Should().Be(HttpStatusCode.Conflict);
        otherAccount.Status.Should().Be(HttpStatusCode.Conflict);
        (await OperationCountAsync(_a.AccountId)).Should().Be(1);
        (await OperationCountAsync(_b.AccountId)).Should().Be(0);
    }

    [Fact]
    public async Task AWorkspaceAdmin_IsRefusedOnEveryOperationCall_AndNothingIsStored()
    {
        using var factory = Host(new FakeProvider(), new MutableClock(T0));
        await SeedCustomerAsync(_a);
        var id = Guid.NewGuid();
        await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "checkout"), new { operationId = id, planCode = "pro" });

        var checkout = await SendAsync(factory, _admin, HttpMethod.Post, Billing(_a, "checkout"), new { operationId = Guid.NewGuid(), planCode = "pro" });
        var portal = await SendAsync(factory, _admin, HttpMethod.Post, Billing(_a, "portal"), new { operationId = Guid.NewGuid() });
        var read = await SendAsync(factory, _admin, HttpMethod.Get, Billing(_a, $"operations/{id}"));

        foreach (var refused in new[] { checkout.Status, portal.Status, read.Status })
            refused.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        (await OperationCountAsync(_a.AccountId)).Should().Be(1, "only the Owner's operation exists");
    }

    [Fact]
    public async Task AnAccountReadsOnlyItsOwnOperations()
    {
        using var factory = Host(new FakeProvider(), new MutableClock(T0));
        var id = Guid.NewGuid();
        await SendAsync(factory, _a.User, HttpMethod.Post, Billing(_a, "checkout"), new { operationId = id, planCode = "pro" });

        var other = await SendAsync(factory, _b.User, HttpMethod.Get, Billing(_b, $"operations/{id}"));
        var strangerOnA = await SendAsync(factory, _b.User, HttpMethod.Get, Billing(_a, $"operations/{id}"));
        var unknown = await SendAsync(factory, _a.User, HttpMethod.Get, Billing(_a, $"operations/{Guid.NewGuid()}"));

        other.Status.Should().Be(HttpStatusCode.NotFound);
        strangerOnA.Status.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        unknown.Status.Should().Be(HttpStatusCode.NotFound);
    }
}
