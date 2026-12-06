using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Features.Identity.Auth.Commands.Login;
using Notrelix.Application.Features.Identity.Auth.Throttling;
using Notrelix.Application.Features.Identity.Mfa.Abstractions;
using Notrelix.Domain.Identity.Users;
using Notrelix.Integration.Tests.Containers;

namespace Notrelix.Integration.Tests.Auth;

[Collection("Database")]
public class LoginCommandHandlerTests : IAsyncLifetime
{
    private readonly PostgresTestContainer _db;
    private DatabaseReset _reset = null!;

    public LoginCommandHandlerTests(PostgresTestContainer db)
    {
        _db = db;
    }

    public async Task InitializeAsync()
    {
        _reset = new DatabaseReset(_db.OwnerConnectionString);
        await _reset.ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Handle_WhenUserNotFound_ShouldReturnFailure()
    {
        await using var context = _db.CreateOwnerContext();

        var passwordHasher = new Mock<IPasswordHasher>();
        var sessionIssuer = new Mock<IAuthSessionIssuer>();
        var dateTimeProvider = new Mock<IDateTimeProvider>();
        dateTimeProvider.Setup(x => x.UtcNow).Returns(() => DateTimeOffset.UtcNow);

        var handler = new LoginCommandHandler(context, passwordHasher.Object, sessionIssuer.Object, Mock.Of<IMfaChallengeStore>(), new Notrelix.Application.Features.Accounts.Security.AccountSecurityPolicyFactsProvider(context), Mock.Of<ILoginThrottle>(), Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityActivityRecorder>(), dateTimeProvider.Object, NullLogger<LoginCommandHandler>.Instance, new Notrelix.Testing.Application.Fakes.FakeAccountSsoFacts());

        var result = await handler.Handle(new LoginCommand
        {
            Email = "missing@example.com",
            Password = "Password1!"
        }, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Errors.Should().Contain("Invalid email or password");
    }

    [Fact]
    public async Task Handle_WhenValid_ShouldGenerateTokensAndUpdateLastLogin()
    {
        await using var context = _db.CreateOwnerContext();

        var user = User.Create("login@example.com", "User", "hashed", DateTimeOffset.UtcNow, hasPasswordCredential: true);
        // Status default is Active
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var passwordHasher = new Mock<IPasswordHasher>();
        passwordHasher.Setup(x => x.VerifyPassword(It.IsAny<string>(), It.IsAny<string>())).Returns(true);

        var jwtService = new Mock<IJwtService>();
        jwtService.Setup(x => x.GenerateAccessToken(It.IsAny<User>(), It.IsAny<Guid?>())).Returns("access-token");
        jwtService.Setup(x => x.GenerateRefreshToken()).Returns("refresh-token");

        var dateTimeProvider = new Mock<IDateTimeProvider>();
        dateTimeProvider.Setup(x => x.UtcNow).Returns(() => DateTimeOffset.UtcNow);

        var sessionIssuer = new AuthSessionIssuer(jwtService.Object, context, dateTimeProvider.Object, new Mock<IClientMetadata>().Object, Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityActivityRecorder>(), Mock.Of<Notrelix.Application.Features.Accounts.Public.Domains.IAccountDomainAutoJoin>(), NullLogger<AuthSessionIssuer>.Instance);
        var handler = new LoginCommandHandler(context, passwordHasher.Object, sessionIssuer, Mock.Of<IMfaChallengeStore>(), new Notrelix.Application.Features.Accounts.Security.AccountSecurityPolicyFactsProvider(context), Mock.Of<ILoginThrottle>(), Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityActivityRecorder>(), dateTimeProvider.Object, NullLogger<LoginCommandHandler>.Instance, new Notrelix.Testing.Application.Fakes.FakeAccountSsoFacts());

        var before = DateTimeOffset.UtcNow;
        var result = await handler.Handle(new LoginCommand
        {
            Email = "login@example.com",
            Password = "Password1!"
        }, CancellationToken.None);
        await context.SaveChangesAsync();

        result.Succeeded.Should().BeTrue();
        result.Data!.AccessToken.Should().Be("access-token");
        result.Data!.RefreshToken.Should().Be("refresh-token");

        var updated = await context.Users.FirstAsync(u => u.Id == user.Id);
        updated.LastLoginAt.Should().NotBeNull();
        updated.LastLoginAt!.Value.Should().BeAfter(before);

        (await context.Sessions.ToListAsync()).Should().HaveCount(1);
    }

    [Fact]
    public async Task Handle_WhenTheAutoJoinHookThrows_TheSignInStillSucceeds()
    {
        await using var context = _db.CreateOwnerContext();
        var user = User.Create("hook-throws@example.com", "User", "hashed", DateTimeOffset.UtcNow, hasPasswordCredential: true);
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var passwordHasher = new Mock<IPasswordHasher>();
        passwordHasher.Setup(x => x.VerifyPassword(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
        var jwtService = new Mock<IJwtService>();
        jwtService.Setup(x => x.GenerateAccessToken(It.IsAny<User>(), It.IsAny<Guid?>())).Returns("access-token");
        jwtService.Setup(x => x.GenerateRefreshToken()).Returns("refresh-token");
        var dateTimeProvider = new Mock<IDateTimeProvider>();
        dateTimeProvider.Setup(x => x.UtcNow).Returns(() => DateTimeOffset.UtcNow);
        var logger = new Mock<Microsoft.Extensions.Logging.ILogger<AuthSessionIssuer>>();
        var hook = new Mock<Notrelix.Application.Features.Accounts.Public.Domains.IAccountDomainAutoJoin>();
        hook.Setup(h => h.TryJoinAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("the hook exploded"));

        var sessionIssuer = new AuthSessionIssuer(jwtService.Object, context, dateTimeProvider.Object, new Mock<IClientMetadata>().Object, Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityActivityRecorder>(), hook.Object, logger.Object);
        var handler = new LoginCommandHandler(context, passwordHasher.Object, sessionIssuer, Mock.Of<IMfaChallengeStore>(), new Notrelix.Application.Features.Accounts.Security.AccountSecurityPolicyFactsProvider(context), Mock.Of<ILoginThrottle>(), Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityActivityRecorder>(), dateTimeProvider.Object, NullLogger<LoginCommandHandler>.Instance, new Notrelix.Testing.Application.Fakes.FakeAccountSsoFacts());

        var result = await handler.Handle(new LoginCommand { Email = "hook-throws@example.com", Password = "Password1!" }, CancellationToken.None);
        await context.SaveChangesAsync();

        result.Succeeded.Should().BeTrue();
        result.Data!.AccessToken.Should().Be("access-token");
        hook.Verify(h => h.TryJoinAsync(user.Id, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Once);
        (await context.Sessions.ToListAsync()).Should().HaveCount(1);
        logger.Verify(l => l.Log(
            Microsoft.Extensions.Logging.LogLevel.Warning, It.IsAny<Microsoft.Extensions.Logging.EventId>(),
            It.Is<It.IsAnyType>((v, _) => v.ToString()!.Contains(user.Id.ToString()) && v.ToString()!.Contains(nameof(InvalidOperationException))
                && !v.ToString()!.Contains("hook-throws@example.com") && !v.ToString()!.Contains("exploded")),
            null, It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }
}
