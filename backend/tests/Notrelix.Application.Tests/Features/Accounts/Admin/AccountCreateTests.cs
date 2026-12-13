using Notrelix.Application.Features.Accounts.Accounts.Commands.CreateAccount;
using Notrelix.Application.Features.Accounts.Admin;

namespace Notrelix.Application.Tests.Features.Accounts.Admin;

/// <summary>Creating an additional Account: the address, the refusals of the database function and the checks before it.</summary>
public sealed class AccountCreateTests : AccountAdminHandlerTestBase
{
    private CreateAccountCommandHandler Handler => new(Store, Request.Object, Clock.Object);

    [Fact]
    public async Task ACreate_ReturnsTheNewAccount_WithTheCallerAsItsOwner()
    {
        var result = await Handler.Handle(new CreateAccountCommand("  Tập đoàn An Phát ", "an-phat"), default);

        result.Succeeded.Should().BeTrue();
        result.Data!.Name.Should().Be("Tập đoàn An Phát");
        result.Data.Slug.Should().Be("an-phat");
        result.Data.Type.Should().Be("Team");
        result.Data.Status.Should().Be("Active");
        result.Data.MyRole.Should().Be("Owner");
        Store.Created.Should().ContainSingle().Which.Slug.Should().Be("an-phat");
    }

    [Fact]
    public async Task ASlugLeftOut_IsMadeFromTheName_AndANamelessStemGetsAGeneratedOne()
    {
        (await Handler.Handle(new CreateAccountCommand("Công ty An Phát"), default)).Data!.Slug.Should().Be("cong-ty-an-phat");
        (await Handler.Handle(new CreateAccountCommand("日本"), default)).Data!.Slug.Should().MatchRegex("^account-[0-9a-f]{6}$");
        (await Handler.Handle(new CreateAccountCommand("Go"), default)).Data!.Slug.Should().MatchRegex("^go-[0-9a-f]{6}$");
    }

    [Fact]
    public async Task AGeneratedSlugThatIsTaken_IsRetriedWithATail_ButAChosenOneIsRefusedOnTheSlug()
    {
        Store.Create = slug => slug == "acme" ? new CreatedAccountOutcome("slug-taken", null) : new CreatedAccountOutcome("created", Guid.CreateVersion7());
        var generated = await Handler.Handle(new CreateAccountCommand("Acme"), default);
        generated.Data!.Slug.Should().MatchRegex("^acme-[0-9a-f]{6}$");
        Store.Created.Select(c => c.Slug).Should().HaveCount(2).And.ContainInOrder("acme", generated.Data.Slug);

        Store.Created.Clear();
        var act = () => Handler.Handle(new CreateAccountCommand("Acme", "acme"), default);
        var conflict = (await act.Should().ThrowAsync<ConflictException>()).Which;
        conflict.ErrorCode.Should().Be("accounts.account.slug-taken");
        Store.Created.Should().ContainSingle("a chosen address is never changed");
    }

    [Fact]
    public async Task TheLimitAndADeniedCreate_AreRefusedWithTheirOwnAnswer()
    {
        Store.Create = _ => new CreatedAccountOutcome("limit", null);
        var limit = () => Handler.Handle(new CreateAccountCommand("Acme", "acme"), default);
        (await limit.Should().ThrowAsync<ConflictException>()).Which.ErrorCode.Should().Be("accounts.account.limit-reached");

        Store.Create = _ => new CreatedAccountOutcome("denied", null);
        var denied = () => Handler.Handle(new CreateAccountCommand("Acme", "acme"), default);
        await denied.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task ANobodySignedIn_IsRefusedBeforeTheDatabase()
    {
        Request.SetupGet(r => r.IsAuthenticated).Returns(false);
        var act = () => Handler.Handle(new CreateAccountCommand("Acme", "acme"), default);
        await act.Should().ThrowAsync<ForbiddenException>();
        Store.Created.Should().BeEmpty();
    }

    [Theory]
    [InlineData("", null, null, false)]
    [InlineData("A", null, null, true)]
    [InlineData("Acme", "ab", null, false)]
    [InlineData("Acme", "Acme Co", null, false)]
    [InlineData("Acme", "acme-co", null, true)]
    [InlineData("Acme", null, "x", true)]
    public void TheValidator_ChecksTheNameTheAddressAndTheLegalName(string name, string? slug, string? legal, bool valid) =>
        new CreateAccountCommandValidator().Validate(new CreateAccountCommand(name, slug, legal)).IsValid.Should().Be(valid);

    [Fact]
    public void TheValidator_BoundsTheLengths()
    {
        var v = new CreateAccountCommandValidator();
        v.Validate(new CreateAccountCommand(new string('n', 161))).IsValid.Should().BeFalse();
        v.Validate(new CreateAccountCommand("Acme", new string('a', 64))).IsValid.Should().BeFalse();
        v.Validate(new CreateAccountCommand("Acme", new string('a', 63))).IsValid.Should().BeTrue();
        v.Validate(new CreateAccountCommand("Acme", null, new string('l', 201))).IsValid.Should().BeFalse();
    }
}
