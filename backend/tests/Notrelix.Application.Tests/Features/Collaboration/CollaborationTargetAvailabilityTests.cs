using Notrelix.Application.Features.Collaboration.Comments.Services;
using Notrelix.Application.Features.WorkManagement.Public.ItemNotifications;
using Notrelix.Domain.Collaboration;

namespace Notrelix.Application.Tests.Features.Collaboration;

/// <summary>UC-COL-F01: a trashed item takes no read or write of its comments; an archived one stays readable and takes no write.</summary>
public class CollaborationTargetAvailabilityTests
{
    private readonly Guid _workspace = Guid.CreateVersion7();
    private readonly Guid _item = Guid.CreateVersion7();
    private readonly Mock<IWorkItemNotificationFacts> _items = new();
    private readonly Mock<IExecutionContextReader> _context = new();

    public CollaborationTargetAvailabilityTests() => _context.Setup(c => c.WorkspaceId).Returns(_workspace);

    private CollaborationTargetAvailability Service() => new(_items.Object, _context.Object);

    private ResourceRef Item() => ResourceRef.Create(ResourceKind.Create("work-management.board-item"), _item, _workspace);

    private void ItemIs(WorkItemNotificationFacts? facts) =>
        _items.Setup(i => i.FindAsync(_workspace, _item, null, It.IsAny<CancellationToken>())).ReturnsAsync(facts);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATrashedItem_IsNotFound_ForAReadAndForAWrite(bool forWrite)
    {
        ItemIs(null);

        var act = () => Service().RequireAsync(Item(), forWrite, default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task AnArchivedItem_CanBeRead_ButRefusesAWrite_WithItsRuleCode()
    {
        ItemIs(new WorkItemNotificationFacts(Guid.CreateVersion7(), "Item", false, null, IsArchived: true));

        await Service().RequireAsync(Item(), forWrite: false, default);
        var write = () => Service().RequireAsync(Item(), forWrite: true, default);

        (await write.Should().ThrowAsync<Notrelix.Domain.Common.Exceptions.BusinessRuleException>())
            .Which.RuleCode.Should().Be(CollaborationRuleCodes.Collaboration_Target_Archived);
    }

    [Fact]
    public async Task AnActiveItem_IsAvailableForBoth()
    {
        ItemIs(new WorkItemNotificationFacts(Guid.CreateVersion7(), "Item", false, null));

        await Service().RequireAsync(Item(), forWrite: false, default);
        await Service().RequireAsync(Item(), forWrite: true, default);
    }

    [Fact]
    public async Task APage_IsNotAskedAbout_BecauseThePageCheckIsOwnedByItsViewPermission()
    {
        var page = ResourceRef.Create(ResourceKind.Create("documents.page"), Guid.CreateVersion7(), _workspace);

        await Service().RequireAsync(page, forWrite: true, default);

        _items.VerifyNoOtherCalls();
    }
}
