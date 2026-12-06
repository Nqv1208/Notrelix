using Notrelix.Application.Features.Accounts.Members;

namespace Notrelix.Application.Tests.Features.Accounts.Sso;

/// <summary>The producer-side proof of the primary verified domain (consumers, such as the Workspaces sharing page, only read it).</summary>
public sealed class AccountDomainFactsProviderTests
{
    private readonly AccountSsoTestKit _k = new();

    private AccountDomainFactsProvider Sut() => new(_k.Context);

    private async Task VerifyAtAsync(string domain, TimeSpan after)
    {
        var row = _k.AddDomain(_k.AccountId, domain, verified: false);
        row.Verify(AccountSsoTestKit.Now + after, _k.OwnerId);
        await _k.Context.SaveChangesAsync();
    }

    [Fact]
    public async Task EarliestVerifiedDomain_IsThePrimaryOne_EvenWhenALaterOneSortsFirstByName_UCACCH11()
    {
        await VerifyAtAsync("b.com", TimeSpan.FromMinutes(1));
        await VerifyAtAsync("a.com", TimeSpan.FromMinutes(5));

        (await Sut().GetPrimaryVerifiedDomainAsync(_k.AccountId, default)).Should().Be("b.com");
    }

    [Fact]
    public async Task DomainsVerifiedAtTheSameInstant_AreBrokenByName()
    {
        await VerifyAtAsync("b.com", TimeSpan.Zero);
        await VerifyAtAsync("a.com", TimeSpan.Zero);

        (await Sut().GetPrimaryVerifiedDomainAsync(_k.AccountId, default)).Should().Be("a.com");
    }

    [Fact]
    public async Task PendingAndRejectedDomains_NeverQualify()
    {
        _k.AddDomain(_k.AccountId, "pending.com", verified: false);
        var rejected = _k.AddDomain(_k.AccountId, "rejected.com", verified: false);
        rejected.Reject(_k.OwnerId, AccountSsoTestKit.Now);
        await _k.Context.SaveChangesAsync();

        (await Sut().GetPrimaryVerifiedDomainAsync(_k.AccountId, default)).Should().BeNull();
    }

    [Fact]
    public async Task AnotherAccountsVerifiedDomain_IsNeverReturned_AndAnUnknownAccountGivesNull()
    {
        _k.AddDomain(_k.OtherAccountId, "other.com", verified: true);

        (await Sut().GetPrimaryVerifiedDomainAsync(_k.AccountId, default)).Should().BeNull();
        (await Sut().GetPrimaryVerifiedDomainAsync(Guid.CreateVersion7(), default)).Should().BeNull();
    }
}
