using System.Net;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Infrastructure.Integrations.Connections;
using Notrelix.Infrastructure.Security.Encryption;
using Notrelix.Infrastructure.Security.Secrets;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Integrations;

/// <summary>
/// The access-token renewal worker over real PostgreSQL, under the worker login (row-level security applies, the system scope
/// selects the worker policy), with the production secret store and a fake provider over an HTTP handler (no live call).
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class IntegrationTokenRefreshIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private const string RefreshToken = "1//refresh-never-in-a-row";
    private const string OldAccessToken = "ya29.old-access";
    private const string NewAccessToken = "ya29.new-access";

    private readonly PostgresTestContainer _db;
    private readonly SecretEncryptor _encryptor = new(new EphemeralDataProtectionProvider());
    private readonly List<string> _providerCalls = [];
    private Func<HttpRequestMessage, HttpResponseMessage> _provider = _ => Json(HttpStatusCode.OK, $"{{\"access_token\":\"{NewAccessToken}\",\"expires_in\":3600}}");

    public IntegrationTokenRefreshIntegrationTests(PostgresTestContainer db) => _db = db;

    public async Task InitializeAsync() => await new DatabaseReset(_db.OwnerConnectionString).ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static FakeCurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    private static string TokenSet(string access, string refresh) => System.Text.Json.JsonSerializer.Serialize(new { accessToken = access, refreshToken = refresh });

    private IIntegrationOAuthClient Provider() => new IntegrationOAuthClient(
        new IntegrationProviderSettings(Options.Create(new IntegrationsOptions
        {
            Google = new IntegrationProviderOptions
            {
                ClientId = "google-id",
                ClientSecret = "google-secret",
                AuthorizationEndpoint = "https://accounts.example.test/auth",
                TokenEndpoint = "https://token.example.test/google",
                Scopes = ["calendar"],
            },
        })),
        new HttpClient(new StubHandler(request =>
        {
            _providerCalls.Add(request.RequestUri!.ToString());
            return _provider(request);
        })),
        NullLogger<IntegrationOAuthClient>.Instance);

    private DataProtectionIntegrationSecretStore StoreOn(ApplicationDbContext context) => new(context, _encryptor, new FakeClock(Now));

    /// <summary>A worker sweeper over its own context on the worker login, as the hosted service builds it per pass.</summary>
    private IntegrationTokenRefreshSweeper WorkerSweeper(FakeCurrentTenantContext tenant, out ApplicationDbContext context)
    {
        context = PostgresTestContainer.CreateContextFor(_db.WorkerConnectionString, tenant);
        var rls = new RlsSessionContext(context, Options.Create(new RlsOptions { Enabled = true, SetSessionContext = true }), tenant, NullLogger<RlsSessionContext>.Instance);
        return new IntegrationTokenRefreshSweeper(
            context, tenant, rls, new FakeClock(Now), Provider(), StoreOn(context),
            Options.Create(new IntegrationTokenRefreshOptions()), NullLogger<IntegrationTokenRefreshSweeper>.Instance);
    }

    /// <summary>A Google connection whose access token expires in <paramref name="expiresIn"/>, with its first credential stored through the production store.</summary>
    private async Task<(Guid WorkspaceId, Guid ConnectionId, string Reference)> SeedAsync(
        TimeSpan expiresIn, IntegrationConnectionStatus status = IntegrationConnectionStatus.Active, Guid? workspaceId = null,
        string refreshToken = RefreshToken)
    {
        var accountId = Guid.NewGuid();
        var workspace = workspaceId ?? Guid.NewGuid();
        var actor = Guid.NewGuid();
        await using var owner = _db.CreateOwnerContext(SystemTenant());
        var reference = await StoreOn(owner).StoreAsync(TokenSet(OldAccessToken, refreshToken), default);
        var connection = IntegrationConnection.Create(accountId, workspace, IntegrationProvider.Google, actor, Now, "provider-account-1", expiresAt: Now.Add(expiresIn));
        connection.RotateAccessToken("1", SecretRef.Create(reference), Now.Add(expiresIn), actor, Now);
        if (status == IntegrationConnectionStatus.Revoked) connection.Disconnect(actor, Now);
        owner.IntegrationConnections.Add(connection);
        owner.IntegrationSecretVersions.Add(IntegrationSecretVersion.Create(connection.Id, "1", SecretRef.Create(reference), Now));
        await owner.SaveChangesAsync();
        return (workspace, connection.Id, reference);
    }

    /// <summary>One worker pass on its own context, as the hosted service runs it.</summary>
    private async Task<int> PassAsync()
    {
        var sweeper = WorkerSweeper(SystemTenant(), out var context);
        try
        {
            return await sweeper.RunOnceAsync(default);
        }
        finally
        {
            await context.DisposeAsync();
        }
    }

    private async Task<IntegrationConnection> ReadAsync(Guid id)
    {
        await using var owner = _db.CreateOwnerContext(SystemTenant());
        return await owner.IntegrationConnections.IgnoreQueryFilters().SingleAsync(c => c.Id == id);
    }

    [Fact]
    public async Task ADueToken_IsRenewed_IntoANewVersionWithANewExpiry_AndThePreviousBlobIsRetired()
    {
        var (_, connectionId, oldReference) = await SeedAsync(TimeSpan.FromMinutes(5));
        var renewed = await PassAsync();

        renewed.Should().Be(1);
        var connection = await ReadAsync(connectionId);
        connection.Status.Should().Be(IntegrationConnectionStatus.Active);
        connection.CurrentSecretVersion.Should().Be("2");
        connection.ExpiresAt!.Value.Should().BeCloseTo(Now.AddSeconds(3600), TimeSpan.FromSeconds(30), "the expiry comes from the lifetime the provider stated");
        connection.RefreshLeaseUntil.Should().BeNull("the renewal is over");

        await using var owner = _db.CreateOwnerContext(SystemTenant());
        var versions = await owner.IntegrationSecretVersions.Where(v => v.ConnectionId == connectionId).OrderBy(v => v.Version).ToListAsync();
        versions.Select(v => v.Version).Should().Equal("1", "2");
        var stored = await StoreOn(owner).ReadAsync(versions[1].SecretReference.Value, default);
        stored.Should().Contain(NewAccessToken).And.Contain(RefreshToken, "Google did not rotate it, so the stored refresh token is kept");
        (await StoreOn(owner).ReadAsync(oldReference, default)).Should().BeNull("the previous credential is no longer readable");
    }

    [Fact]
    public async Task AProviderThatRefusesTheRefreshToken_EndsTheGrant_AsExpired_AndAuditsIt()
    {
        var (workspace, connectionId, _) = await SeedAsync(TimeSpan.FromMinutes(5));
        _provider = _ => Json(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}");

        await PassAsync();

        var connection = await ReadAsync(connectionId);
        connection.Status.Should().Be(IntegrationConnectionStatus.Expired, "C04 offers reauthorization for an expired grant");
        connection.CurrentSecretVersion.Should().Be("1", "no new credential is stored");

        await using var owner = _db.CreateOwnerContext(SystemTenant());
        var audit = await owner.EnterpriseAuditLogs.SingleAsync(a => a.Action == IntegrationConnectionAudit.GrantEnded);
        audit.ActorType.Should().Be("System");
        audit.WorkspaceId.Should().Be(workspace, "the row belongs to the connection's own workspace");
        audit.ResourceId.Should().Be(connectionId);
        audit.MetadataJson.RootElement.ToString().Should().NotContain(RefreshToken).And.NotContain(OldAccessToken);
    }

    [Fact]
    public async Task ATransientFailure_ChangesNothingButTheTimeOfTheNextAttempt()
    {
        var (_, connectionId, _) = await SeedAsync(TimeSpan.FromMinutes(5));
        var before = await ReadAsync(connectionId);
        _provider = _ => Json(HttpStatusCode.ServiceUnavailable, "{}");

        await PassAsync();
        await PassAsync();

        var after = await ReadAsync(connectionId);
        after.Status.Should().Be(IntegrationConnectionStatus.Active);
        after.CurrentSecretVersion.Should().Be(before.CurrentSecretVersion);
        after.ExpiresAt.Should().Be(before.ExpiresAt, "the stored expiry is still the old one");
        after.RefreshLeaseUntil.Should().BeCloseTo(Now.AddMinutes(5), TimeSpan.FromSeconds(30), "the next attempt waits");
        _providerCalls.Should().HaveCount(1, "the second pass finds the connection waiting for its retry");
    }

    [Fact]
    public async Task ConcurrentRenewals_OfOneConnection_MakeExactlyOneNewVersion()
    {
        var (_, connectionId, _) = await SeedAsync(TimeSpan.FromMinutes(5));
        _provider = request =>
        {
            Thread.Sleep(200);
            return Json(HttpStatusCode.OK, $"{{\"access_token\":\"{NewAccessToken}\",\"expires_in\":3600}}");
        };

        // Each worker pass has its own tenant context, as the hosted service gives it.
        var first = WorkerSweeper(SystemTenant(), out var firstContext);
        var second = WorkerSweeper(SystemTenant(), out var secondContext);
        await Task.WhenAll(first.RunOnceAsync(default), second.RunOnceAsync(default));
        await firstContext.DisposeAsync();
        await secondContext.DisposeAsync();

        _providerCalls.Should().HaveCount(1, "only the worker that claimed the connection calls the provider");
        await using var owner = _db.CreateOwnerContext(SystemTenant());
        (await owner.IntegrationSecretVersions.CountAsync(v => v.ConnectionId == connectionId)).Should().Be(2);
        (await ReadAsync(connectionId)).CurrentSecretVersion.Should().Be("2");
    }

    [Fact]
    public async Task EachTenantIsRenewedInItsOwnScope_AndTheRowsOutsideTheWindowAreNotTouched()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var (_, renewedId, _) = await SeedAsync(TimeSpan.FromMinutes(5), workspaceId: tenantA, refreshToken: "1//renews");
        var (_, refusedId, _) = await SeedAsync(TimeSpan.FromMinutes(5), workspaceId: tenantB, refreshToken: "1//refused");
        var (_, revokedId, _) = await SeedAsync(TimeSpan.FromMinutes(5), IntegrationConnectionStatus.Revoked);
        var (_, laterId, _) = await SeedAsync(TimeSpan.FromHours(2));
        _provider = request => request.Content!.ReadAsStringAsync().GetAwaiter().GetResult().Contains("refused")
            ? Json(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}")
            : Json(HttpStatusCode.OK, $"{{\"access_token\":\"{NewAccessToken}\",\"expires_in\":3600}}");

        await PassAsync();

        (await ReadAsync(renewedId)).CurrentSecretVersion.Should().Be("2", "tenant A's grant is renewed in A's scope");
        (await ReadAsync(refusedId)).Status.Should().Be(IntegrationConnectionStatus.Expired, "a refusal in tenant B does not touch A");
        (await ReadAsync(revokedId)).CurrentSecretVersion.Should().Be("1", "a disconnected connection is never renewed");
        (await ReadAsync(laterId)).CurrentSecretVersion.Should().Be("1", "a token that lasts beyond the window is left alone");
        _providerCalls.Should().HaveCount(2, "only the two due and live connections reached the provider");
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }

    private sealed class FakeClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }
}
