using Microsoft.EntityFrameworkCore;
using Notrelix.Application.EventMappers.Integrations;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Connections.Events;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>The facts and the outward event of "a connection needs authorizing again" (UC-INT-I04).</summary>
public class IntegrationConnectionNoticeFactsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);
    private readonly Guid _workspaceId = Guid.NewGuid();
    private readonly Guid _connector = Guid.NewGuid();
    private readonly TestIntegrationDbContext _db =
        new(new DbContextOptionsBuilder<TestIntegrationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private IntegrationConnection Add(IntegrationProvider provider = IntegrationProvider.Slack, string? name = "Minh An")
    {
        var c = IntegrationConnection.Create(Guid.NewGuid(), _workspaceId, provider, _connector, Now, providerAccountId: "T1", providerAccountName: name);
        _db.IntegrationConnections.Add(c);
        _db.SaveChanges();
        return c;
    }

    [Fact]
    public async Task AnExpiredConnection_IsNamedAndNamesWhoConnectedIt()
    {
        var c = Add();
        c.MarkExpired(null, Now);
        await _db.SaveChangesAsync();

        var fact = await new IntegrationConnectionNoticeFacts(_db).FindExpiredAsync(_workspaceId, c.Id, default);

        fact.Should().NotBeNull();
        fact!.Label.Should().Be("Slack (Minh An)");
        fact.ConnectedBy.Should().Be(_connector);
    }

    [Fact]
    public async Task AConnectionThatIsActiveAgain_OrInAnotherWorkspace_IsNotAnOutage()
    {
        var c = Add();
        c.MarkExpired(null, Now);
        c.Reconnect("T1", null, _connector, Now.AddMinutes(5));
        await _db.SaveChangesAsync();
        var facts = new IntegrationConnectionNoticeFacts(_db);

        (await facts.FindExpiredAsync(_workspaceId, c.Id, default)).Should().BeNull();

        c.MarkExpired(null, Now.AddMinutes(10));
        await _db.SaveChangesAsync();
        (await facts.FindExpiredAsync(Guid.NewGuid(), c.Id, default)).Should().BeNull();
    }

    [Fact]
    public void TheDomainFact_MapsToOneEventWithoutAnyProviderText()
    {
        var domainEvent = new IntegrationConnectionExpiredDomainEvent(Guid.NewGuid(), _workspaceId, Guid.NewGuid(), null, Now);

        var mapped = new IntegrationConnectionExpiredEventMapper().Map(domainEvent);

        mapped.ConnectionId.Should().Be(domainEvent.ConnectionId);
        mapped.WorkspaceId.Should().Be(_workspaceId);
        mapped.OccurredAt.Should().Be(Now);
    }
}
