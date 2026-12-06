using FluentAssertions;
using Notrelix.Domain.Documents;
using Notrelix.Domain.Documents.Collab;
using Notrelix.Domain.Documents.Pages;

namespace Notrelix.Domain.Tests.Documents;

public class PageLiveEditingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 8, 0, 0, TimeSpan.Zero);

    private static Page NewPage() => Page.Create(Guid.NewGuid(), Guid.NewGuid(), "Plan", Guid.NewGuid(), Now);

    [Fact]
    public void ANewPage_IsClassic()
    {
        NewPage().EditMode.Should().Be(PageEditMode.Classic);
    }

    [Fact]
    public void EnableLiveEditing_SwitchesTheWriterPath_AndAnotherCallChangesNothing()
    {
        var page = NewPage();
        var version = page.Version;

        page.EnableLiveEditing(Guid.NewGuid(), Now).Should().BeTrue();
        page.EditMode.Should().Be(PageEditMode.Live);
        page.Version.Should().Be(version + 1);

        page.EnableLiveEditing(Guid.NewGuid(), Now).Should().BeFalse();
        page.Version.Should().Be(version + 1, "a page that is already live is a no-op");
    }

    [Fact]
    public void ATrashedPage_NeverGoesLive()
    {
        var page = NewPage();
        page.Archive(Guid.NewGuid(), Now);

        var act = () => page.EnableLiveEditing(Guid.NewGuid(), Now);

        act.Should().Throw<BusinessRuleException>();
        page.EditMode.Should().Be(PageEditMode.Classic);
    }
}

public class PageCollabStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 8, 0, 0, TimeSpan.Zero);

    private static PageCollabState NewState() => PageCollabState.Start(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, 7, Now);

    [Fact]
    public void ANewState_StartsAtEpochOne_AndNeedsItsSeed()
    {
        var state = NewState();

        state.Epoch.Should().Be(1);
        state.NeedsSeed.Should().BeTrue();
        state.Health.Should().Be(PageCollabHealth.Ok);
    }

    [Fact]
    public void AppendUpdate_AllocatesConsecutiveSequenceNumbers_AndCountsBytes()
    {
        var state = NewState();

        state.AppendUpdate(10, Now).Should().Be(1);
        state.AppendUpdate(5, Now).Should().Be(2);

        state.LastSeq.Should().Be(2);
        state.StateBytes.Should().Be(15);
        state.NeedsSeed.Should().BeFalse();
    }

    [Fact]
    public void AnUpdateBeyondTheStateCap_IsRefused_AndMarksThePageOversize()
    {
        var state = NewState();

        var act = () => state.AppendUpdate(PageCollabState.MaxStateBytes + 1, Now);

        act.Should().Throw<BusinessRuleException>().Which.RuleCode.Should().Be(DocumentRuleCodes.Documents_Collab_StateTooLarge);
        state.Health.Should().Be(PageCollabHealth.Oversize);
        state.LastSeq.Should().Be(0, "a refused update takes no sequence number");
    }

    [Fact]
    public void StoreSnapshot_ReplacesTheLogPrefix_AndKeepsTheBytesAfterIt()
    {
        var state = NewState();
        state.AppendUpdate(100, Now);
        state.AppendUpdate(40, Now);

        state.StoreSnapshot(new byte[30], upToSeq: 1, remainingUpdateBytes: 40, Now);

        state.SnapshotSeq.Should().Be(1);
        state.StateBytes.Should().Be(70);
        state.Snapshot.Should().HaveCount(30);
    }
}
