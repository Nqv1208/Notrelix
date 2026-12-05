using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Governance.Roles.Queries.ListCustomRoleActivity;
using Notrelix.Application.Tests.Features.Collaboration;
using Notrelix.Domain.Governance.Roles;

namespace Notrelix.Application.Tests.Features.Governance;

/// <summary>The Account's custom role changes, newest first, with names and paging.</summary>
public class ListCustomRoleActivityHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);
    private readonly Guid _accountId = Guid.CreateVersion7();
    private readonly Guid _ownerId = Guid.CreateVersion7();
    private readonly Guid _memberId = Guid.CreateVersion7();
    private readonly Guid _workspaceId = Guid.CreateVersion7();
    private readonly List<CustomRole> _roles = [];
    private readonly List<CustomRoleChange> _changes = [];

    private ListCustomRoleActivityQueryHandler CreateSut()
    {
        var context = new Mock<IGovernanceDbContext>();
        context.Setup(c => c.CustomRoles).Returns(TestDbSet.Create(_roles).Object);
        context.Setup(c => c.CustomRoleChanges).Returns(TestDbSet.Create(_changes).Object);
        var request = new Mock<ICurrentRequestContext>();
        request.Setup(r => r.RequireAccountId()).Returns(_accountId);
        var actors = new Mock<IActorLookupService>();
        actors.Setup(a => a.FindManyAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ActorSnapshot(_ownerId, "Trịnh Quốc Hưng", null), new ActorSnapshot(_memberId, "Bùi Quang Huy", null)]);
        return new ListCustomRoleActivityQueryHandler(context.Object, request.Object, actors.Object);
    }

    private CustomRole Role(string name)
    {
        var role = CustomRole.Create(_accountId, name, null, CustomRoleBase.Member, ["audit.read"], [], _ownerId, Now);
        _roles.Add(role);
        return role;
    }

    [Fact]
    public async Task ListsTheAccountsChanges_NewestFirst_WithActorRoleAndSubjectNames()
    {
        var audit = Role("Kiểm toán nội bộ");
        var staffing = Role("Điều phối nhân sự");
        _changes.Add(CustomRoleChange.Record(_accountId, null, audit.Id, "Created", _ownerId, null, "+1 -0 on Member", Now.AddMinutes(-30)));
        _changes.Add(CustomRoleChange.Record(_accountId, _workspaceId, staffing.Id, "Assigned", _ownerId, _memberId, "base Member", Now));
        _changes.Add(CustomRoleChange.Record(Guid.CreateVersion7(), null, audit.Id, "Created", _ownerId, null, "other account", Now.AddMinutes(5)));

        var result = await CreateSut().Handle(new ListCustomRoleActivityQuery(), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        var page = result.Data!;
        page.HasMore.Should().BeFalse();
        page.Items.Select(i => i.Kind).Should().Equal("Assigned", "Created");
        var assigned = page.Items[0];
        assigned.ActorName.Should().Be("Trịnh Quốc Hưng");
        assigned.RoleName.Should().Be("Điều phối nhân sự");
        assigned.WorkspaceId.Should().Be(_workspaceId);
        assigned.SubjectName.Should().Be("Bùi Quang Huy");
        page.Items[1].SubjectUserId.Should().BeNull();
    }

    [Fact]
    public async Task PagesWithBefore_AndSaysWhenAnOlderPageExists()
    {
        var role = Role("Kiểm toán nội bộ");
        for (var i = 0; i < 3; i++)
            _changes.Add(CustomRoleChange.Record(_accountId, null, role.Id, "Updated", _ownerId, null, "", Now.AddMinutes(-i)));

        var first = (await CreateSut().Handle(new ListCustomRoleActivityQuery(null, 2), CancellationToken.None)).Data!;
        first.Items.Should().HaveCount(2);
        first.HasMore.Should().BeTrue();

        var second = (await CreateSut().Handle(new ListCustomRoleActivityQuery(first.Items[^1].OccurredAt, 2), CancellationToken.None)).Data!;
        second.Items.Should().ContainSingle().Which.OccurredAt.Should().Be(Now.AddMinutes(-2));
        second.HasMore.Should().BeFalse();
    }

    [Fact]
    public async Task FromAndTo_KeepOnlyTheChangesInsideTheWindow()
    {
        var role = Role("Kiểm toán nội bộ");
        foreach (var days in new[] { 0, 3, 10 })
            _changes.Add(CustomRoleChange.Record(_accountId, null, role.Id, "Updated", _ownerId, null, "", Now.AddDays(-days)));

        var page = (await CreateSut().Handle(
            new ListCustomRoleActivityQuery(From: Now.AddDays(-7), To: Now.AddDays(-1)), CancellationToken.None)).Data!;

        page.Items.Should().ContainSingle().Which.OccurredAt.Should().Be(Now.AddDays(-3));
    }

    [Fact]
    public void AWindowThatEndsBeforeItStarts_IsRefused() =>
        new ListCustomRoleActivityQueryValidator()
            .Validate(new ListCustomRoleActivityQuery(From: Now, To: Now.AddDays(-1))).IsValid.Should().BeFalse();

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public void ALimitOutsideOneToFifty_IsRefused(int limit) =>
        new ListCustomRoleActivityQueryValidator().Validate(new ListCustomRoleActivityQuery(null, limit)).IsValid.Should().BeFalse();
}
