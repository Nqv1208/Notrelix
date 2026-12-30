using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Tokens;
using Notrelix.Application.Features.Accounts.Admin;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Application.Features.Identity.Security.DTOs;
using Notrelix.Application.Features.Workspaces.Public.Lifecycle;
using Notrelix.Application.Tests.Features.Accounts.Members;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Members;

namespace Notrelix.Application.Tests.Features.Accounts.Admin;

/// <summary>An Account on EF InMemory with the actor signed in as <see cref="Actor"/>; the database functions are a recording fake.</summary>
public abstract class AccountAdminHandlerTestBase
{
    protected static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
    protected readonly TestAccountDbContext Context;
    protected readonly Mock<ICurrentRequestContext> Request = new();
    protected readonly Mock<IDateTimeProvider> Clock = new();
    protected readonly FakeStore Store = new();
    protected readonly Mock<ISecurityStepUpService> StepUp = new();
    protected readonly Guid ActorId = Guid.CreateVersion7();
    protected Account Account = null!;

    protected AccountAdminHandlerTestBase()
    {
        Context = new TestAccountDbContext(new DbContextOptionsBuilder<TestAccountDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        Clock.SetupGet(c => c.UtcNow).Returns(() => Now);
        StepUp.Setup(s => s.ConsumeAsync("good", It.IsAny<Guid>(), It.IsAny<Guid>(), StepUpPurpose.ManageAccountLifecycle, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        StepUp.Setup(s => s.ConsumeAsync("bad", It.IsAny<Guid>(), It.IsAny<Guid>(), StepUpPurpose.ManageAccountLifecycle, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure("refused"));
        Account = Account.Create("Acme", "acme", AccountType.Team, ActorId, Now.AddDays(-90));
        Context.Accounts.Add(Account);
        Context.SaveChanges();
        Request.Setup(r => r.RequireAccountId()).Returns(Account.Id);
        Request.SetupGet(r => r.UserId).Returns(() => ActorId);
        Request.SetupGet(r => r.SessionId).Returns(Guid.CreateVersion7());
        Request.SetupGet(r => r.IsAuthenticated).Returns(true);
    }

    protected AccountAdminChangeLog Log => new(Context, Request.Object, Clock.Object);

    protected AccountMember AddMember(AccountRole role, Guid? userId = null, string email = "")
    {
        var id = userId ?? Guid.CreateVersion7();
        var member = AccountMember.Create(Account.Id, id, role, ActorId, Now.AddDays(-30));
        Context.AccountMembers.Add(member);
        Store.People[id] = ("Person " + role, email);
        Context.SaveChanges();
        return member;
    }

    protected void SignInAs(AccountRole role) => AddMember(role, ActorId);

    protected string[] AuditKinds => Context.AccountAdminChanges.Local.Select(c => c.Kind).ToArray();

    public sealed class FakeStore : IAccountAdminStore
    {
        public Dictionary<Guid, (string Name, string Email)> People { get; } = [];
        public List<(Guid UserId, AccountRole Role, string State)> Grants { get; } = [];
        public int Locks { get; private set; }
        public Func<string, AcceptedAccountInvitation?> Accept { get; set; } = _ => null;
        public Exception? JoinFails { get; set; }

        public Task<IReadOnlyDictionary<Guid, (string Name, string Email)>> MemberDirectoryAsync(Guid accountId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, (string Name, string Email)>>(People);

        public Task LockOwnersAsync(Guid accountId, CancellationToken ct)
        {
            Locks++;
            return Task.CompletedTask;
        }

        public Task SetMemberGrantAsync(Guid accountId, Guid userId, AccountRole role, string state, DateTimeOffset now, CancellationToken ct)
        {
            Grants.Add((userId, role, state));
            return Task.CompletedTask;
        }

        public Task StepDownOwnerGrantAsync(Guid accountId, Guid userId, AccountRole role, DateTimeOffset now, CancellationToken ct)
        {
            Grants.Add((userId, role, "StepDown"));
            return Task.CompletedTask;
        }

        public Task<AcceptedAccountInvitation?> AcceptInvitationAsync(string tokenHash, Guid userId, DateTimeOffset now, CancellationToken ct) =>
            Task.FromResult(Accept(tokenHash));

        public Task<int> JoinByVerifiedDomainAsync(Guid userId, DateTimeOffset now, CancellationToken ct) =>
            JoinFails is null ? Task.FromResult(1) : throw JoinFails;

        public List<(string Name, string Slug, string? LegalName)> Created { get; } = [];
        public Func<string, CreatedAccountOutcome> Create { get; set; } = _ => new CreatedAccountOutcome("created", Guid.CreateVersion7());

        public Task<CreatedAccountOutcome> CreateAccountAsync(string name, string slug, string? legalName, DateTimeOffset now, CancellationToken ct)
        {
            Created.Add((name, slug, legalName));
            return Task.FromResult(Create(slug));
        }

        public Task<int> ExpireInvitationsAsync(Guid accountId, DateTimeOffset now, CancellationToken ct) => Task.FromResult(0);
    }

    protected sealed class FakeWorkspaces(params Guid[] ids) : IAccountWorkspaceFacts
    {
        public Task<IReadOnlyList<AccountWorkspaceFact>> ListAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AccountWorkspaceFact>>(ids.Select(i => new AccountWorkspaceFact(i, "WS", "ws", "Active", default)).ToList());
    }

    protected sealed class FakeTokens : IOneTimeTokenService
    {
        public IssuedOneTimeToken Generate(TokenPurpose purpose) => new("raw-token", new string('a', 64), 1);

        public ParsedOneTimeToken ParseAndHash(string presentedToken, TokenPurpose expectedPurpose) =>
            presentedToken == "raw-token" ? new ParsedOneTimeToken(new string('a', 64), 1) : throw new InvalidOneTimeTokenException();
    }
}
