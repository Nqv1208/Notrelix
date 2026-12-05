using Notrelix.Application.EventMappers.Collaboration;
using Notrelix.Application.Events.Collaboration;
using Notrelix.Domain.Collaboration.Comments.Events;
using Notrelix.Domain.Collaboration.Reactions;
using Notrelix.Domain.Collaboration.Reactions.Events;
using Notrelix.Domain.SharedKernel;

namespace Notrelix.Infrastructure.Tests.Messaging;

/// <summary>UC-COL-D10: the facts keep their account, Workspace, target and actor; a targetless legacy fact maps to nothing.</summary>
public class CollaborationFactEventMapperTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
    private readonly CollaborationFactEventMapper _mapper = new();

    [Fact]
    public void A_resolved_comment_maps_to_one_comment_resolved_with_its_target_and_actor()
    {
        var account = Guid.NewGuid();
        var workspace = Guid.NewGuid();
        var page = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var comment = Guid.NewGuid();
        var target = ResourceRef.Create(ResourceKind.Create("documents.page"), page, workspace);

        var mapped = _mapper.Map(new CommentResolvedDomainEvent(account, workspace, comment, actor, Now, target));

        var e = mapped.Should().ContainSingle().Which.IntegrationEvent.Should().BeOfType<CommentResolvedIntegrationEvent>().Subject;
        e.AccountId.Should().Be(account);
        e.WorkspaceId.Should().Be(workspace);
        e.CommentId.Should().Be(comment);
        e.TargetType.Should().Be("documents.page");
        e.TargetId.Should().Be(page);
        e.ActorUserId.Should().Be(actor);
        e.MessageName.Should().Be("comment.resolved");
    }

    [Fact]
    public void A_comment_fact_raised_before_it_carried_its_target_maps_to_nothing()
    {
        _mapper.Map(new CommentDeletedDomainEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now))
            .Should().BeEmpty();
    }

    [Fact]
    public void A_reaction_carries_its_emoji_code()
    {
        var target = ResourceRef.Create(ResourceKind.Create("collaboration.comment"), Guid.NewGuid());
        var mapped = _mapper.Map(new ReactionCreatedDomainEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), target,
            Guid.NewGuid(), Emoji.Create("🎉"), Now));

        mapped.Should().ContainSingle().Which.IntegrationEvent.Should().BeOfType<ReactionAddedIntegrationEvent>()
            .Which.Emoji.Should().Be("🎉");
    }
}
