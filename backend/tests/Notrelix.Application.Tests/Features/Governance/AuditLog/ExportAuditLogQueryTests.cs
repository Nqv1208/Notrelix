using System.Text;
using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Governance.AuditLog.Queries.ExportAuditLog;
using Notrelix.Domain.Common.Auditing;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Governance.AuditLog;

public sealed class ExportAuditLogQueryTests
{
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid ActorId = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Export_IsOwnerOnly_ThroughTheOwnerOnlyAction()
    {
        new ExportAuditLogQuery(WorkspaceId).Permission.Should().Be(PermissionAction.ManageWorkspace);
    }

    [Fact]
    public async Task Handler_WritesTheCsvAndOneExportRowWithTheFiltersAndTheCount()
    {
        var rows = new[] { Entry("MemberRoleChanged"), Entry("ShareLinkCreated") };
        var reader = ReaderReturning(rows);
        var audit = new Mock<IAuditService>();

        var result = await Handler(reader, audit).Handle(
            new ExportAuditLogQuery(WorkspaceId, Action: "MemberRoleChanged"), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        result.Data!.RowCount.Should().Be(2);
        result.Data.FileName.Should().Be("audit-log-20261210-090000.csv");
        var csv = Encoding.UTF8.GetString(result.Data.Content).TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        csv.Should().HaveCount(3);
        csv[0].Should().StartWith("occurred_at,actor_user_id,actor_type,action");
        csv[1].Should().Contain("MemberRoleChanged");
        audit.Verify(a => a.RecordAsync(
            WorkspaceId, ActorId, ExportAuditLogQuery.ExportAction, It.IsAny<ResourceRef>(), It.IsAny<AuditMetadata>(),
            AuditSeverity.Warning, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>(),
            It.Is<AuditChange?>(c => c != null && c.After != null)), Times.Once);
    }

    [Fact]
    public async Task Handler_AsksNoFurtherBackThanTheLastYear()
    {
        AuditLogFilter? seen = null;
        var reader = new Mock<IAuditLogReader>();
        reader.Setup(r => r.ListAsync(WorkspaceId, It.IsAny<AuditLogFilter>(), null, ExportAuditLogQuery.MaxRows + 1, It.IsAny<CancellationToken>()))
            .Callback<Guid, AuditLogFilter, AuditLogPosition?, int, CancellationToken>((_, f, _, _, _) => seen = f)
            .ReturnsAsync([]);

        await Handler(reader, new Mock<IAuditService>()).Handle(
            new ExportAuditLogQuery(WorkspaceId, OccurredFrom: Now.AddDays(-900)), CancellationToken.None);

        seen!.OccurredFrom.Should().Be(Now.AddDays(-ExportAuditLogQuery.WindowDays));
    }

    [Fact]
    public async Task Handler_RefusesMoreThanTenThousandRows_AndWritesNoRow()
    {
        var rows = Enumerable.Range(0, ExportAuditLogQuery.MaxRows + 1).Select(_ => Entry("MemberRoleChanged")).ToList();
        var audit = new Mock<IAuditService>();

        var result = await Handler(ReaderReturning(rows), audit).Handle(new ExportAuditLogQuery(WorkspaceId), CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Should().ContainSingle().Which.Code.Should().Be(ExportAuditLogQuery.TooLargeCode);
        audit.Verify(a => a.RecordAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<ResourceRef>(), It.IsAny<AuditMetadata>(),
            It.IsAny<AuditSeverity>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<AuditChange?>()),
            Times.Never);
    }

    [Fact]
    public async Task Handler_ServesNothing_WhenTheExportRowCannotBeWritten()
    {
        var audit = new Mock<IAuditService>();
        audit.Setup(a => a.RecordAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<ResourceRef>(), It.IsAny<AuditMetadata>(),
                It.IsAny<AuditSeverity>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<AuditChange?>()))
            .ThrowsAsync(new InvalidOperationException("audit store down"));

        var act = () => Handler(ReaderReturning([Entry("MemberRoleChanged")]), audit)
            .Handle(new ExportAuditLogQuery(WorkspaceId), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("-1", "'-1")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("plain", "plain")]
    [InlineData(null, "")]
    public void Cell_GuardsFormulasAndQuotesSeparators(string? value, string expected)
    {
        ExportAuditLogQueryHandler.Cell(value).Should().Be(expected);
    }

    [Fact]
    public void Validator_RefusesAnUnknownSeverityAndAReversedRange()
    {
        var validator = new ExportAuditLogQueryValidator();

        validator.Validate(new ExportAuditLogQuery(WorkspaceId, Severity: "Loud")).IsValid.Should().BeFalse();
        validator.Validate(new ExportAuditLogQuery(WorkspaceId, OccurredFrom: Now, OccurredTo: Now)).IsValid.Should().BeFalse();
        validator.Validate(new ExportAuditLogQuery(WorkspaceId)).IsValid.Should().BeTrue();
    }

    private static Mock<IAuditLogReader> ReaderReturning(IReadOnlyList<AuditLogEntryDto> rows)
    {
        var reader = new Mock<IAuditLogReader>();
        reader.Setup(r => r.ListAsync(WorkspaceId, It.IsAny<AuditLogFilter>(), null, ExportAuditLogQuery.MaxRows + 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);
        return reader;
    }

    private static ExportAuditLogQueryHandler Handler(Mock<IAuditLogReader> reader, Mock<IAuditService> audit)
    {
        var request = new Mock<ICurrentRequestContext>();
        request.SetupGet(r => r.UserId).Returns(ActorId);
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(c => c.UtcNow).Returns(Now);
        return new ExportAuditLogQueryHandler(reader.Object, audit.Object, request.Object, clock.Object);
    }

    private static AuditLogEntryDto Entry(string action) =>
        new(Guid.CreateVersion7(), Now.AddMinutes(-1), ActorId, "User", action, "workspaces.member", null, null, null,
            "Info", "Succeeded", System.Text.Json.JsonDocument.Parse("{}").RootElement.Clone(), null, null);
}
