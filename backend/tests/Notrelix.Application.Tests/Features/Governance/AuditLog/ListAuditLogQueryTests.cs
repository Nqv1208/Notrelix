using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Governance.AuditLog.Queries.ListAuditLog;
using Notrelix.Domain.Common.Auditing;

namespace Notrelix.Application.Tests.Features.Governance.AuditLog;

public sealed class ListAuditLogQueryTests
{
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid ActorId = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private readonly ListAuditLogQueryValidator _validator = new();

    [Fact]
    public void DefaultQuery_IsValid()
    {
        _validator.Validate(new ListAuditLogQuery(WorkspaceId)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(201)]
    public void Limit_OutsideOneToTwoHundred_IsRefused(int limit)
    {
        _validator.Validate(new ListAuditLogQuery(WorkspaceId, Limit: limit)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Limit_AtTheMaximum_IsAccepted()
    {
        _validator.Validate(new ListAuditLogQuery(WorkspaceId, Limit: ListAuditLogQuery.MaxLimit)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("Loud")]
    [InlineData("info")]
    public void Severity_OutsideTheAuditScale_IsRefused(string severity)
    {
        _validator.Validate(new ListAuditLogQuery(WorkspaceId, Severity: severity)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void ResourceType_MustBeCanonical()
    {
        _validator.Validate(new ListAuditLogQuery(WorkspaceId, ResourceType: "Board")).IsValid.Should().BeFalse();
        _validator.Validate(new ListAuditLogQuery(WorkspaceId, ResourceType: "workspaces.member")).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Range_StartingAtOrAfterItsEnd_IsRefused()
    {
        var query = new ListAuditLogQuery(WorkspaceId, OccurredFrom: Now, OccurredTo: Now);

        _validator.Validate(query).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Cursor_MustBeOneIssuedByTheReader()
    {
        _validator.Validate(new ListAuditLogQuery(WorkspaceId, Cursor: "not-a-cursor")).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Handler_ReturnsAPageAndACursor_WhenMoreRowsExist()
    {
        var rows = Enumerable.Range(0, 3).Select(i => Entry(Now.AddMinutes(-i))).ToList();
        var reader = new Mock<IAuditLogReader>();
        reader.Setup(r => r.ListAsync(WorkspaceId, It.IsAny<AuditLogFilter>(), null, 3, It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);
        reader.Setup(r => r.HasRowSinceAsync(WorkspaceId, ActorId, ListAuditLogQuery.ReadAction, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var handler = Handler(reader, new Mock<IAuditService>());
        var result = await handler.Handle(new ListAuditLogQuery(WorkspaceId, Limit: 2), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        result.Data!.Items.Should().HaveCount(2).And.ContainInOrder(rows[0], rows[1]);
        result.Data.NextCursor.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Handler_WritesOneReadRow_WhenTheActorHasNoneInTheWindow()
    {
        var reader = new Mock<IAuditLogReader>();
        reader.Setup(r => r.ListAsync(It.IsAny<Guid>(), It.IsAny<AuditLogFilter>(), It.IsAny<AuditLogPosition?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        reader.Setup(r => r.HasRowSinceAsync(WorkspaceId, ActorId, ListAuditLogQuery.ReadAction, Now.AddMinutes(-5), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var audit = new Mock<IAuditService>();

        var handler = Handler(reader, audit);
        var result = await handler.Handle(new ListAuditLogQuery(WorkspaceId, Action: "AccessDenied"), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        audit.Verify(a => a.RecordAsync(
            WorkspaceId,
            ActorId,
            ListAuditLogQuery.ReadAction,
            It.IsAny<ResourceRef>(),
            It.IsAny<AuditMetadata>(),
            AuditSeverity.Info,
            It.IsAny<string>(),
            It.IsAny<string>(),
            It.IsAny<CancellationToken>(),
            It.Is<AuditChange?>(c => c != null && c.Before == null && c.After != null)), Times.Once);
    }

    [Fact]
    public async Task Handler_WritesNoReadRow_WhenTheActorReadInTheWindow()
    {
        var reader = new Mock<IAuditLogReader>();
        reader.Setup(r => r.ListAsync(It.IsAny<Guid>(), It.IsAny<AuditLogFilter>(), It.IsAny<AuditLogPosition?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        reader.Setup(r => r.HasRowSinceAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var audit = new Mock<IAuditService>();

        var handler = Handler(reader, audit);
        await handler.Handle(new ListAuditLogQuery(WorkspaceId), CancellationToken.None);

        audit.Verify(a => a.RecordAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<ResourceRef>(), It.IsAny<AuditMetadata>(),
            It.IsAny<AuditSeverity>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<AuditChange?>()),
            Times.Never);
    }

    private static ListAuditLogQueryHandler Handler(Mock<IAuditLogReader> reader, Mock<IAuditService> audit)
    {
        var request = new Mock<ICurrentRequestContext>();
        request.SetupGet(r => r.UserId).Returns(ActorId);
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(c => c.UtcNow).Returns(Now);
        return new ListAuditLogQueryHandler(reader.Object, audit.Object, request.Object, clock.Object);
    }

    private static AuditLogEntryDto Entry(DateTimeOffset occurredAt) =>
        new(Guid.CreateVersion7(), occurredAt, ActorId, "User", "MemberRoleChanged", "workspaces.member", null, null, null,
            "Info", "Succeeded", System.Text.Json.JsonDocument.Parse("{}").RootElement.Clone(), null, null);
}
