using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Collaboration.Comments.Commands.CreateComment;
using Notrelix.Application.Features.Documents.Public.PageBlocks;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.WorkManagement.Public.ItemNotifications;
using Notrelix.Application.Features.Workspaces.Public.Teams;
using Notrelix.Domain.Collaboration.Comments;
using Notrelix.Domain.Collaboration.Mentions;
using AppValidationException = Notrelix.Application.Common.Exceptions.ValidationException;

namespace Notrelix.Application.Tests.Features.Collaboration;

/// <summary>
/// UC-COL-B04: mentioning a Team mentions each of its current members who can open the source, once each and
/// never the author; a Team that is not an active Team of this Workspace refuses the comment (COL-030, L18).
/// </summary>
public class TeamMentionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

    private readonly Guid _author = Guid.CreateVersion7();
    private readonly Guid _anna = Guid.CreateVersion7();
    private readonly Guid _ben = Guid.CreateVersion7();
    private readonly Guid _blocked = Guid.CreateVersion7();
    private readonly Guid _account = Guid.CreateVersion7();
    private readonly Guid _workspace = Guid.CreateVersion7();
    private readonly Guid _item = Guid.CreateVersion7();
    private readonly Guid _page = Guid.CreateVersion7();
    private readonly Guid _board = Guid.CreateVersion7();
    private readonly Guid _team = Guid.CreateVersion7();
    private readonly List<Comment> _comments = [];
    private readonly List<Mention> _mentions = [];
    private readonly Mock<ICollaborationDbContext> _context = new();
    private readonly Mock<ICurrentRequestContext> _request = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly Mock<IWorkItemNotificationFacts> _items = new();
    private readonly Mock<IResourceVisibility> _visibility = new();
    private readonly Mock<ITeamMembershipFacts> _teams = new();

    public TeamMentionTests()
    {
        _request.Setup(r => r.UserId).Returns(_author);
        _request.Setup(r => r.RequireAccountId()).Returns(_account);
        _request.Setup(r => r.RequireWorkspaceId()).Returns(_workspace);
        _clock.Setup(c => c.UtcNow).Returns(Now);
        _context.Setup(c => c.Comments).Returns(TestDbSet.Create(_comments).Object);
        _context.Setup(c => c.PageMentions).Returns(TestDbSet.Create(_mentions).Object);
        _items.Setup(i => i.FindAsync(_workspace, _item, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkItemNotificationFacts(_board, "Task", false, null));
        _visibility.Setup(v => v.VisibleBoardIdsAsync(_workspace, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid user, CancellationToken _) => user == _blocked ? [] : new[] { _board });
        _visibility.Setup(v => v.VisiblePageIdsAsync(_workspace, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid user, CancellationToken _) => user == _blocked ? [] : new[] { _page });
        _teams.Setup(t => t.ActiveTeamIdsAsync(_workspace, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, IReadOnlyCollection<Guid> ids, CancellationToken _) => ids.Where(id => id == _team).ToList());
        _teams.Setup(t => t.CurrentMemberIdsAsync(_workspace, _team, It.IsAny<CancellationToken>()))
            .ReturnsAsync([_anna, _ben, _blocked, _author]);
    }

    private CreateCommentCommandHandler Handler() =>
        new(_context.Object, _request.Object, _clock.Object, new Mock<IPageBlockFacts>().Object, _items.Object,
            _visibility.Object, teams: _teams.Object);

    private IEnumerable<Guid> Mentioned() => _mentions.Select(m => m.MentionedId);

    [Fact]
    public async Task A_team_of_three_where_one_cannot_view_the_item_mentions_the_two_who_can()
    {
        var result = await Handler().Handle(
            CreateCommentCommand.ForBoardItem(_item, "@Design please look", null, mentionedTeamIds: [_team]), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        Mentioned().Should().BeEquivalentTo([_anna, _ben], "the blocked member cannot open it and the author is never mentioned");
        _mentions.Should().OnlyContain(m => m.Type == MentionType.User);
    }

    [Fact]
    public async Task A_person_named_and_in_the_team_is_mentioned_once()
    {
        await Handler().Handle(
            CreateCommentCommand.ForPage(_page, "hi", null, mentionedUserIds: [_anna], mentionedTeamIds: [_team]), CancellationToken.None);

        Mentioned().Should().BeEquivalentTo([_anna, _ben]);
    }

    [Fact]
    public async Task A_team_of_another_workspace_refuses_the_comment_and_stores_nothing()
    {
        var foreign = Guid.CreateVersion7();

        var act = () => Handler().Handle(
            CreateCommentCommand.ForBoardItem(_item, "hi", null, mentionedTeamIds: [foreign]), CancellationToken.None);

        await act.Should().ThrowAsync<AppValidationException>();
        _comments.Should().BeEmpty();
        _mentions.Should().BeEmpty();
    }

    [Fact]
    public void The_validator_caps_the_teams_of_one_comment()
    {
        var validator = new CreateCommentCommandValidator();
        var many = Enumerable.Range(0, CreateCommentCommandValidator.MaxMentionedTeams + 1).Select(_ => Guid.NewGuid()).ToList();

        validator.Validate(CreateCommentCommand.ForBoardItem(_item, "hi", null, mentionedTeamIds: many)).IsValid.Should().BeFalse();
        validator.Validate(CreateCommentCommand.ForBoardItem(_item, "hi", null, mentionedTeamIds: [Guid.Empty])).IsValid.Should().BeFalse();
        validator.Validate(CreateCommentCommand.ForBoardItem(_item, "hi", null, mentionedTeamIds: [_team])).IsValid.Should().BeTrue();
    }
}
