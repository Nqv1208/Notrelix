using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Events.Identity;
using Notrelix.Application.Features.Accounts.Provisioning;
using Notrelix.Application.Features.Accounts.Public.PersonalAccountProvisioning;
using Notrelix.Application.Features.Identity.Mfa.Abstractions;
using Notrelix.Application.Features.Identity.OAuth;
using Notrelix.Application.Features.Identity.OAuth.Abstractions;
using Notrelix.Application.Features.Identity.OAuth.Commands.CompleteOAuthLogin;
using Notrelix.Application.Features.Identity.OAuth.DTOs;
using Notrelix.Domain.Identity.OAuth;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;

namespace Notrelix.Integration.Tests.Auth;

[Collection("Database")]
public class CompleteOAuthLoginCommandHandlerTests : IAsyncLifetime
{
    private readonly PostgresTestContainer _db;
    private DatabaseReset _reset = null!;

    public CompleteOAuthLoginCommandHandlerTests(PostgresTestContainer db)
    {
        _db = db;
    }

    public async Task InitializeAsync()
    {
        _reset = new DatabaseReset(_db.OwnerConnectionString);
        await _reset.ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static readonly JsonValue EmptyProfile = JsonValue.EmptyObject();
    private static OAuthProfileSnapshot EmptySnapshot(OAuthProvider provider) =>
        OAuthProfileSnapshot.Create(provider, 1, JsonValue.EmptyObject());
    private static readonly OAuthLoginState ValidState = new(
        "test-state", "test-nonce", "test-code-verifier",
        OAuthProvider.Google, null,
        DateTimeOffset.UtcNow.AddMinutes(10),
        BindingHash: StateBinding.Hash("binding"));

    private (Mock<IOAuthStateStore> StateStore, Mock<IOAuthProviderClient> ProviderClient,
            Mock<IOAuthOptionsProvider> OptionsProvider, Mock<IAuthSessionIssuer> SessionIssuer,
            Mock<IPasswordHasher> PasswordHasher, Mock<IDateTimeProvider> DateTimeProvider,
            Mock<IIntegrationEventCollector> EventCollector) CreateMocks()
    {
        var stateStore = new Mock<IOAuthStateStore>();
        var providerClient = new Mock<IOAuthProviderClient>();
        var optionsProvider = new Mock<IOAuthOptionsProvider>();
        var sessionIssuer = new Mock<IAuthSessionIssuer>();
        var passwordHasher = new Mock<IPasswordHasher>();
        var dateTimeProvider = new Mock<IDateTimeProvider>();
        var eventCollector = new Mock<IIntegrationEventCollector>();

        optionsProvider.Setup(x => x.GetRedirectUri(OAuthProvider.Google))
            .Returns("https://localhost/oauth/google/callback");

        return (stateStore, providerClient, optionsProvider, sessionIssuer, passwordHasher, dateTimeProvider, eventCollector);
    }

    private CompleteOAuthLoginCommandHandler CreateHandler(
        Mock<IOAuthStateStore> stateStore,
        Mock<IOAuthProviderClient> providerClient,
        Mock<IOAuthOptionsProvider> optionsProvider,
        Mock<IAuthSessionIssuer> sessionIssuer,
        Mock<IPasswordHasher> passwordHasher,
        Mock<IDateTimeProvider> dateTimeProvider,
        Mock<IIntegrationEventCollector> eventCollector,
        ApplicationDbContext context,
        IAccountProvisioningActions? provisioningService = null)
    {
        return new CompleteOAuthLoginCommandHandler(
            stateStore.Object,
            providerClient.Object,
            optionsProvider.Object,
            context,
            provisioningService ?? new AccountProvisioningService(context, new AccountGrantProjectionServiceAdapter(new AccessGrantProjectionService(context))),
            sessionIssuer.Object,
            Mock.Of<IMfaChallengeStore>(),
            new Notrelix.Application.Features.Accounts.Security.AccountSecurityPolicyFactsProvider(context),
            passwordHasher.Object,
            dateTimeProvider.Object,
            eventCollector.Object,
            NullLogger<CompleteOAuthLoginCommandHandler>.Instance,
            new Notrelix.Testing.Application.Fakes.FakeAccountSsoFacts());
    }

    [Fact]
    public async Task Handle_WhenErrorReturned_ShouldReturnFailure()
    {
        await using var context = _db.CreateOwnerContext();
        var mocks = CreateMocks();
        var handler = CreateHandler(mocks.StateStore, mocks.ProviderClient, mocks.OptionsProvider,
            mocks.SessionIssuer, mocks.PasswordHasher, mocks.DateTimeProvider, mocks.EventCollector, context);

        mocks.DateTimeProvider.Setup(x => x.UtcNow).Returns(() => DateTimeOffset.UtcNow);
        // The state is used up first, whatever the provider answered; the provider's error comes after.
        mocks.StateStore.Setup(x => x.ConsumeAsync("test-state", It.IsAny<CancellationToken>()))
            .ReturnsAsync(ValidState);

        var result = await handler.Handle(new CompleteOAuthLoginCommand
        {
            Provider = OAuthProvider.Google,
            BrowserBinding = "binding",
            Code = string.Empty,
            State = "test-state",
            Error = "access_denied",
            ErrorDescription = "User denied access"
        }, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Contains("error"));
        result.TypedErrors.Should().Contain(e => e.Code == OAuthLoginErrorCodes.Denied);
    }

    [Fact]
    public async Task Handle_WhenStateInvalid_ShouldReturnFailure()
    {
        await using var context = _db.CreateOwnerContext();
        var mocks = CreateMocks();
        mocks.StateStore.Setup(x => x.ConsumeAsync("bad-state", It.IsAny<CancellationToken>()))
            .ReturnsAsync((OAuthLoginState?)null);
        mocks.DateTimeProvider.Setup(x => x.UtcNow).Returns(() => DateTimeOffset.UtcNow);

        var handler = CreateHandler(mocks.StateStore, mocks.ProviderClient, mocks.OptionsProvider,
            mocks.SessionIssuer, mocks.PasswordHasher, mocks.DateTimeProvider, mocks.EventCollector, context);

        var result = await handler.Handle(new CompleteOAuthLoginCommand
        {
            Provider = OAuthProvider.Google,
            BrowserBinding = "binding",
            Code = "auth-code",
            State = "bad-state"
        }, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Contains("Invalid") || e.Contains("expired"));
    }

    [Fact]
    public async Task Handle_WhenProviderMismatch_ShouldReturnFailure()
    {
        await using var context = _db.CreateOwnerContext();
        var mocks = CreateMocks();
        var mismatchedState = ValidState with { Provider = OAuthProvider.Microsoft };
        mocks.StateStore.Setup(x => x.ConsumeAsync("test-state", It.IsAny<CancellationToken>()))
            .ReturnsAsync(mismatchedState);
        mocks.DateTimeProvider.Setup(x => x.UtcNow).Returns(() => DateTimeOffset.UtcNow);

        var handler = CreateHandler(mocks.StateStore, mocks.ProviderClient, mocks.OptionsProvider,
            mocks.SessionIssuer, mocks.PasswordHasher, mocks.DateTimeProvider, mocks.EventCollector, context);

        var result = await handler.Handle(new CompleteOAuthLoginCommand
        {
            Provider = OAuthProvider.Google,
            BrowserBinding = "binding",
            Code = "auth-code",
            State = "test-state"
        }, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Contains("mismatch"));
    }

    [Fact]
    public async Task Handle_WhenCodeRedemptionFails_ShouldReturnFailure()
    {
        await using var context = _db.CreateOwnerContext();
        var mocks = CreateMocks();
        mocks.StateStore.Setup(x => x.ConsumeAsync("test-state", It.IsAny<CancellationToken>()))
            .ReturnsAsync(ValidState);
        mocks.ProviderClient.Setup(x => x.RedeemCodeAsync(
                OAuthProvider.Google, It.IsAny<OAuthCodeRedemptionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Invalid token"));
        mocks.DateTimeProvider.Setup(x => x.UtcNow).Returns(() => DateTimeOffset.UtcNow);

        var handler = CreateHandler(mocks.StateStore, mocks.ProviderClient, mocks.OptionsProvider,
            mocks.SessionIssuer, mocks.PasswordHasher, mocks.DateTimeProvider, mocks.EventCollector, context);

        var result = await handler.Handle(new CompleteOAuthLoginCommand
        {
            Provider = OAuthProvider.Google,
            BrowserBinding = "binding",
            Code = "auth-code",
            State = "test-state"
        }, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_WhenOAuthAccountExists_ShouldLoginExistingLinkedAccount()
    {
        await using var context = _db.CreateOwnerContext();
        var now = DateTimeOffset.UtcNow;

        var user = User.Create("oauth-linked@example.com", "OAuth User", "hashed", now, hasPasswordCredential: true);
        user.LinkOAuthAccount(OAuthProvider.Google, "google-sub-123",
            OAuthProfileSnapshot.Create(OAuthProvider.Google, 1, EmptyProfile), null, user.Id, now);
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var mocks = CreateMocks();
        mocks.StateStore.Setup(x => x.ConsumeAsync("test-state", It.IsAny<CancellationToken>()))
            .ReturnsAsync(ValidState);
        mocks.ProviderClient.Setup(x => x.RedeemCodeAsync(
                OAuthProvider.Google, It.IsAny<OAuthCodeRedemptionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalOAuthProfile(OAuthProvider.Google, "google-sub-123",
                "oauth-linked@example.com", true, "OAuth User", null, EmptyProfile));
        mocks.SessionIssuer.Setup(x => x.IssueAsync(user, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthResult
            {
                AccessToken = "access",
                RefreshToken = "refresh",
                ExpiresAt = DateTime.UtcNow.AddHours(1),
                User = new UserDto { Id = user.Id, Email = "oauth-linked@example.com", Name = "OAuth User" }
            });
        mocks.DateTimeProvider.Setup(x => x.UtcNow).Returns(() => now);

        var handler = CreateHandler(mocks.StateStore, mocks.ProviderClient, mocks.OptionsProvider,
            mocks.SessionIssuer, mocks.PasswordHasher, mocks.DateTimeProvider, mocks.EventCollector, context);

        var result = await handler.Handle(new CompleteOAuthLoginCommand
        {
            Provider = OAuthProvider.Google,
            BrowserBinding = "binding",
            Code = "auth-code",
            State = "test-state"
        }, CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        result.Data!.User.Id.Should().Be(user.Id);
    }

    [Fact]
    public async Task Handle_WhenSuspendedUserHasOAuthAccount_ShouldReturnFailure()
    {
        await using var context = _db.CreateOwnerContext();
        var now = DateTimeOffset.UtcNow;

        var user = User.Create("suspended@example.com", "Suspended User", "hashed", now, hasPasswordCredential: true);
        user.LinkOAuthAccount(OAuthProvider.Google, "google-sub-suspended",
            OAuthProfileSnapshot.Create(OAuthProvider.Google, 1, EmptyProfile), null, user.Id, now);
        user.Suspend(Guid.NewGuid(), now, "Testing");
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var mocks = CreateMocks();
        mocks.StateStore.Setup(x => x.ConsumeAsync("test-state", It.IsAny<CancellationToken>()))
            .ReturnsAsync(ValidState);
        mocks.ProviderClient.Setup(x => x.RedeemCodeAsync(
                OAuthProvider.Google, It.IsAny<OAuthCodeRedemptionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalOAuthProfile(OAuthProvider.Google, "google-sub-suspended",
                "suspended@example.com", true, "Suspended User", null, EmptyProfile));
        mocks.DateTimeProvider.Setup(x => x.UtcNow).Returns(() => now);

        var handler = CreateHandler(mocks.StateStore, mocks.ProviderClient, mocks.OptionsProvider,
            mocks.SessionIssuer, mocks.PasswordHasher, mocks.DateTimeProvider, mocks.EventCollector, context);

        var result = await handler.Handle(new CompleteOAuthLoginCommand
        {
            Provider = OAuthProvider.Google,
            BrowserBinding = "binding",
            Code = "auth-code",
            State = "test-state"
        }, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Contains("not active"));
    }

    [Fact]
    public async Task Handle_WhenUserExistsWithVerifiedEmail_ShouldRejectInsteadOfAutoLinking()
    {
        await using var context = _db.CreateOwnerContext();
        var now = DateTimeOffset.UtcNow;

        var user = User.Create("existing@example.com", "Existing User", "hashed", now, hasPasswordCredential: true);
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var mocks = CreateMocks();
        mocks.StateStore.Setup(x => x.ConsumeAsync("test-state", It.IsAny<CancellationToken>()))
            .ReturnsAsync(ValidState);
        mocks.ProviderClient.Setup(x => x.RedeemCodeAsync(
                OAuthProvider.Google, It.IsAny<OAuthCodeRedemptionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalOAuthProfile(OAuthProvider.Google, "google-sub-new",
                "existing@example.com", true, "Existing User", null, EmptyProfile));
        mocks.DateTimeProvider.Setup(x => x.UtcNow).Returns(() => now);

        var handler = CreateHandler(mocks.StateStore, mocks.ProviderClient, mocks.OptionsProvider,
            mocks.SessionIssuer, mocks.PasswordHasher, mocks.DateTimeProvider, mocks.EventCollector, context);

        var result = await handler.Handle(new CompleteOAuthLoginCommand
        {
            Provider = OAuthProvider.Google,
            BrowserBinding = "binding",
            Code = "auth-code",
            State = "test-state"
        }, CancellationToken.None);
        await context.SaveChangesAsync();

        result.Succeeded.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Contains("account with this email", StringComparison.OrdinalIgnoreCase));
        mocks.SessionIssuer.Verify(x => x.IssueAsync(It.IsAny<User>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()),
            Times.Never);

        var linked = await context.OAuthAccounts
            .FirstOrDefaultAsync(a => a.Provider == OAuthProvider.Google && a.ProviderId == "google-sub-new");
        linked.Should().BeNull();
    }

    [Fact]
    public async Task Handle_WhenEmailNotVerified_ShouldReturnFailure()
    {
        await using var context = _db.CreateOwnerContext();
        var mocks = CreateMocks();
        mocks.StateStore.Setup(x => x.ConsumeAsync("test-state", It.IsAny<CancellationToken>()))
            .ReturnsAsync(ValidState);
        mocks.ProviderClient.Setup(x => x.RedeemCodeAsync(
                OAuthProvider.Google, It.IsAny<OAuthCodeRedemptionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalOAuthProfile(OAuthProvider.Google, "google-sub-unverified",
                "unverified@example.com", false, "Unverified", null, EmptyProfile));
        mocks.DateTimeProvider.Setup(x => x.UtcNow).Returns(() => DateTimeOffset.UtcNow);

        var handler = CreateHandler(mocks.StateStore, mocks.ProviderClient, mocks.OptionsProvider,
            mocks.SessionIssuer, mocks.PasswordHasher, mocks.DateTimeProvider, mocks.EventCollector, context);

        var result = await handler.Handle(new CompleteOAuthLoginCommand
        {
            Provider = OAuthProvider.Google,
            BrowserBinding = "binding",
            Code = "auth-code",
            State = "test-state"
        }, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Contains("email not verified"));
    }

    [Fact]
    public async Task Handle_WhenNoExistingUser_ShouldCreateNewUserAndAccount()
    {
        await using var context = _db.CreateOwnerContext();
        var now = DateTimeOffset.UtcNow;

        var mocks = CreateMocks();
        mocks.StateStore.Setup(x => x.ConsumeAsync("test-state", It.IsAny<CancellationToken>()))
            .ReturnsAsync(ValidState);
        mocks.ProviderClient.Setup(x => x.RedeemCodeAsync(
                OAuthProvider.Google, It.IsAny<OAuthCodeRedemptionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalOAuthProfile(OAuthProvider.Google, "google-sub-newuser",
                "newuser@example.com", true, "New OAuth User", null, EmptyProfile));
        mocks.PasswordHasher.Setup(x => x.HashPassword(It.IsAny<string>())).Returns("sentinel-hash");
        mocks.SessionIssuer.Setup(x => x.IssueAsync(It.IsAny<User>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthResult
            {
                AccessToken = "access",
                RefreshToken = "refresh",
                ExpiresAt = DateTime.UtcNow.AddHours(1),
                User = new UserDto { Id = Guid.NewGuid(), Email = "newuser@example.com", Name = "New OAuth User" }
            });
        mocks.DateTimeProvider.Setup(x => x.UtcNow).Returns(() => now);
        IIntegrationEvent? captured = null;
        mocks.EventCollector.Setup(x => x.Add(It.IsAny<IIntegrationEvent>()))
            .Callback<IIntegrationEvent>(e => captured = e);

        var handler = CreateHandler(mocks.StateStore, mocks.ProviderClient, mocks.OptionsProvider,
            mocks.SessionIssuer, mocks.PasswordHasher, mocks.DateTimeProvider, mocks.EventCollector, context);

        var result = await handler.Handle(new CompleteOAuthLoginCommand
        {
            Provider = OAuthProvider.Google,
            BrowserBinding = "binding",
            Code = "auth-code",
            State = "test-state"
        }, CancellationToken.None);
        await context.SaveChangesAsync();

        result.Succeeded.Should().BeTrue();

        var user = await context.Users.FirstOrDefaultAsync(u => u.Email.Value == "newuser@example.com");
        user.Should().NotBeNull();
        user!.Name.Should().Be("New OAuth User");

        var account = await context.Accounts.FirstOrDefaultAsync(a => a.CreatedBy == user.Id);
        account.Should().NotBeNull();
        account!.Name.Should().Be("New OAuth User's Account");

        captured.Should().BeOfType<IdentityRegistrationCompletedIntegrationEventV1>()
            .Which.AccountId.Should().Be(account.Id);

        var member = await context.AccountMembers.FirstOrDefaultAsync(m => m.UserId == user.Id);
        member.Should().NotBeNull();

        var linked = await context.OAuthAccounts
            .FirstOrDefaultAsync(a => a.UserId == user.Id && a.Provider == OAuthProvider.Google);
        linked.Should().NotBeNull();
    }

    [Fact]
    public async Task Handle_WhenProvisioningFails_DoesNotEmitRegistrationCompleted()
    {
        await using var context = _db.CreateOwnerContext();
        var now = DateTimeOffset.UtcNow;

        var mocks = CreateMocks();
        mocks.StateStore.Setup(x => x.ConsumeAsync("test-state", It.IsAny<CancellationToken>()))
            .ReturnsAsync(ValidState);
        mocks.ProviderClient.Setup(x => x.RedeemCodeAsync(
                OAuthProvider.Google, It.IsAny<OAuthCodeRedemptionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalOAuthProfile(OAuthProvider.Google, "google-sub-fail",
                "fail@example.com", true, "Fail User", null, EmptyProfile));
        mocks.PasswordHasher.Setup(x => x.HashPassword(It.IsAny<string>())).Returns("sentinel-hash");
        mocks.DateTimeProvider.Setup(x => x.UtcNow).Returns(() => now);

        var provisioning = new Mock<IAccountProvisioningActions>();
        provisioning.Setup(s => s.ProvisionPersonalAccountAsync(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("provisioning failed"));

        var handler = CreateHandler(mocks.StateStore, mocks.ProviderClient, mocks.OptionsProvider,
            mocks.SessionIssuer, mocks.PasswordHasher, mocks.DateTimeProvider, mocks.EventCollector, context, provisioning.Object);

        var act = () => handler.Handle(new CompleteOAuthLoginCommand
        {
            Provider = OAuthProvider.Google,
            BrowserBinding = "binding",
            Code = "auth-code",
            State = "test-state"
        }, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        mocks.EventCollector.Verify(c => c.Add(It.IsAny<IIntegrationEvent>()), Times.Never);
    }

    [Fact]
    public async Task Handle_GitHubProvider_WithNullCodeVerifier_ShouldCreateNewUser()
    {
        await using var context = _db.CreateOwnerContext();
        var now = DateTimeOffset.UtcNow;

        var gitHubState = new OAuthLoginState(
            "github-state", "github-nonce", "github-code-verifier",
            OAuthProvider.GitHub, null,
            DateTimeOffset.UtcNow.AddMinutes(10),
            BindingHash: StateBinding.Hash("binding"));

        var mocks = CreateMocks();
        mocks.OptionsProvider.Setup(x => x.GetRedirectUri(OAuthProvider.GitHub))
            .Returns("http://localhost:8000/api/v1/auth/oauth/github/callback");
        mocks.StateStore.Setup(x => x.ConsumeAsync("github-state", It.IsAny<CancellationToken>()))
            .ReturnsAsync(gitHubState);
        mocks.ProviderClient.Setup(x => x.RedeemCodeAsync(
                OAuthProvider.GitHub, It.IsAny<OAuthCodeRedemptionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExternalOAuthProfile(OAuthProvider.GitHub, "github-user-123",
                "github@example.com", true, "GitHub User", "https://avatars.githubusercontent.com/u/123", EmptyProfile));
        mocks.PasswordHasher.Setup(x => x.HashPassword(It.IsAny<string>())).Returns("sentinel-hash");
        mocks.SessionIssuer.Setup(x => x.IssueAsync(It.IsAny<User>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthResult
            {
                AccessToken = "access",
                RefreshToken = "refresh",
                ExpiresAt = DateTime.UtcNow.AddHours(1),
                User = new UserDto { Id = Guid.NewGuid(), Email = "github@example.com", Name = "GitHub User" }
            });
        mocks.DateTimeProvider.Setup(x => x.UtcNow).Returns(() => now);

        var handler = CreateHandler(mocks.StateStore, mocks.ProviderClient, mocks.OptionsProvider,
            mocks.SessionIssuer, mocks.PasswordHasher, mocks.DateTimeProvider, mocks.EventCollector, context);

        var result = await handler.Handle(new CompleteOAuthLoginCommand
        {
            Provider = OAuthProvider.GitHub,
            BrowserBinding = "binding",
            Code = "github-code",
            State = "github-state"
        }, CancellationToken.None);
        await context.SaveChangesAsync();

        result.Succeeded.Should().BeTrue();

        var user = await context.Users.FirstOrDefaultAsync(u => u.Email.Value == "github@example.com");
        user.Should().NotBeNull();
        user!.Name.Should().Be("GitHub User");

        var linked = await context.OAuthAccounts
            .FirstOrDefaultAsync(a => a.UserId == user.Id && a.Provider == OAuthProvider.GitHub);
        linked.Should().NotBeNull();
        linked!.ProviderId.Should().Be("github-user-123");
    }
}
