using FluentAssertions;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.WorkManagement.Items.Events;

namespace Notrelix.Domain.Tests.WorkManagement.Items;

/// <summary>UC-COL-D02: taking a person off an Item is a fact the Item's history reads.</summary>
public class BoardItemMemberUnassignmentTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private static BoardItemMember Member(Guid user)
    {
        // A system assignment raises nothing, so the member starts with no facts.
        var member = BoardItemMember.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), user, null, At);
        member.DomainEvents.Should().BeEmpty();
        return member;
    }

    [Fact]
    public void RecordUnassignment_RaisesTheFact_WithWhoTookThePersonOff()
    {
        var user = Guid.NewGuid();
        var by = Guid.NewGuid();
        var member = Member(user);

        member.RecordUnassignment(by, At.AddMinutes(1));

        var fact = member.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<BoardItemMemberUnassignedDomainEvent>().Subject;
        fact.ItemId.Should().Be(member.ItemId);
        fact.UserId.Should().Be(user);
        fact.UnassignedBy.Should().Be(by);
        fact.OccurredAt.Should().Be(At.AddMinutes(1));
    }

    [Fact]
    public void RecordUnassignment_BySystem_RaisesNothing()
    {
        var member = Member(Guid.NewGuid());

        member.RecordUnassignment(null, At);
        member.RecordUnassignment(Guid.Empty, At);

        member.DomainEvents.Should().BeEmpty();
    }
}
