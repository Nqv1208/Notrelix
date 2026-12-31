using Notrelix.Domain.Integrations.Repositories;

namespace Notrelix.Domain.Tests.Integrations;

public sealed class RepositoryLinkTests
{
    [Fact]
    public void MovingToAnotherConnection_TurnsIssueSyncOff()
    {
        var at = DateTimeOffset.UnixEpoch;
        var link = RepositoryLink.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "octo/app", "path", 7, Guid.NewGuid(), at);
        link.SyncWith(Guid.NewGuid(), Guid.NewGuid(), at);
        var id = link.Id;

        link.MoveTo(Guid.NewGuid(), "other", 8, Guid.NewGuid(), at);

        Assert.Null(link.BoardId);
        Assert.Null(link.SyncStartedAt);
        Assert.Equal(id, link.Id);
    }
}
