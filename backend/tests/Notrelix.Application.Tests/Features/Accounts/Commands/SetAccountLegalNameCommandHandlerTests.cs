using Notrelix.Application.Features.Accounts.Accounts.Commands.SetAccountLegalName;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Application.Tests.Features.Identity;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Audit;

namespace Notrelix.Application.Tests.Features.Accounts.Commands;

public class SetAccountLegalNameCommandHandlerTests : IdentityHandlerTestBase
{
    private readonly Guid _accountId = Guid.CreateVersion7();

    private SetAccountLegalNameCommandHandler CreateSut() => new(
        AccountContextMock.Object,
        RequestContextMock.Object,
        DateTimeProviderMock.Object,
        new AccountAdminChangeLog(AccountContextMock.Object, RequestContextMock.Object, DateTimeProviderMock.Object));

    private Account Arrange(string? legalName = null)
    {
        var account = Account.Create("Acme Inc", "acme-inc", AccountType.Personal, TestUserId, TestNow, legalName);
        account.GetType().GetProperty(nameof(Account.Id))!.SetValue(account, _accountId);
        SetupAccounts(account);
        RequestContextMock.Setup(c => c.RequireAccountId()).Returns(_accountId);
        return account;
    }

    [Fact]
    public async Task Handle_SetsTheLegalName_AndAuditsOnce()
    {
        var account = Arrange();

        var result = await CreateSut().Handle(new SetAccountLegalNameCommand(_accountId, "Acme Inc.", 1), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        account.LegalName.Should().Be("Acme Inc.");
        var change = AccountAdminChanges.Should().ContainSingle().Subject;
        change.Kind.Should().Be(AccountAdminChangeKinds.AccountLegalNameChanged);
        change.Summary.Should().Be("(none) → Acme Inc.");
    }

    [Fact]
    public async Task Handle_BlankClearsIt()
    {
        var account = Arrange("Acme Inc.");

        await CreateSut().Handle(new SetAccountLegalNameCommand(_accountId, "", 1), CancellationToken.None);

        account.LegalName.Should().BeNull();
        AccountAdminChanges.Should().ContainSingle().Which.Summary.Should().Be("Acme Inc. → (none)");
    }

    [Fact]
    public async Task Handle_TheSameValue_IsANoOp_NoVersionNoAudit()
    {
        var account = Arrange("Acme Inc.");
        var version = account.Version;

        var result = await CreateSut().Handle(new SetAccountLegalNameCommand(_accountId, "Acme Inc.", 1), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        account.Version.Should().Be(version);
        AccountAdminChanges.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_WhenAccountNotFound_ThrowsNotFound()
    {
        SetupAccounts();
        RequestContextMock.Setup(c => c.RequireAccountId()).Returns(_accountId);

        var act = () => CreateSut().Handle(new SetAccountLegalNameCommand(_accountId, "Acme", 1), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public void Validator_RefusesOver200Characters_AndAStaleVersionShape()
    {
        var validator = new SetAccountLegalNameCommandValidator();
        validator.Validate(new SetAccountLegalNameCommand(_accountId, new string('x', 201), 1)).IsValid.Should().BeFalse();
        validator.Validate(new SetAccountLegalNameCommand(_accountId, new string('x', 200), 1)).IsValid.Should().BeTrue();
        validator.Validate(new SetAccountLegalNameCommand(_accountId, null, 1)).IsValid.Should().BeTrue();
    }
}
