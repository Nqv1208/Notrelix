using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Integrations.Calendar.Commands.TriggerCalendarSync;
using Notrelix.Domain.Integrations;
using Notrelix.Domain.Integrations.Calendar;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Testing.Application.Fakes;
using BusinessRule = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>
/// Sync now (UC-INT-H04): one press starts one run and queues it, a press during a run or a provider wait starts nothing and answers
/// the same run, and a binding that cannot read the provider is refused with a rule code. The handler makes no provider call.
/// </summary>
public class TriggerCalendarSyncHandlerTests : IDisposable
{
    private static readonly Guid WorkspaceId = Guid.NewGuid();
    private static readonly Guid AccountId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);

    private readonly TestIntegrationDbContext _context = new(new DbContextOptionsBuilder<TestIntegrationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly IntegrationEventCollector _events = new();
    private readonly FakeCurrentRequestContext _request = new FakeCurrentRequestContext().AsUser(UserId);

    public void Dispose() => _context.Dispose();

    private CalendarIntegration Seed(
        CalendarSyncDirection direction = CalendarSyncDirection.Both, string? calendar = "primary",
        string scope = "https://www.googleapis.com/auth/calendar.events")
    {
        var connection = IntegrationConnection.Create(AccountId, WorkspaceId, IntegrationProvider.Google, UserId, Now);
        connection.AddScope(scope, UserId, Now);
        _context.IntegrationConnections.Add(connection);
        var binding = CalendarIntegration.Create(
            AccountId, WorkspaceId, connection.Id, "path", CalendarProvider.Google, direction, UserId, Now, calendar);
        _context.CalendarIntegrations.Add(binding);
        _context.SaveChanges();
        return binding;
    }

    private Task<Notrelix.Application.Common.Models.Result<Notrelix.Application.Features.Integrations.Calendar.DTOs.CalendarSyncRunDto>> Press(
        Guid id, DateTimeOffset? at = null) =>
        new TriggerCalendarSyncCommandHandler(_context, _events, _request, FakeDateTimeProvider.WithFixedTime(at ?? Now))
            .Handle(new TriggerCalendarSyncCommand(id), default);

    [Fact]
    public async Task Press_StartsOneRun_AndQueuesIt()
    {
        var binding = Seed();

        var result = await Press(binding.Id);

        result.Succeeded.Should().BeTrue();
        result.Data!.SyncStatus.Should().Be("syncing");
        result.Data.RunId.Should().Be(binding.SyncRunId);
        var queued = _events.CapturePending().Events.Should().ContainSingle().Which.Should().BeOfType<CalendarSyncRequestedV1>().Subject;
        queued.RunId.Should().Be(binding.SyncRunId!.Value);
        queued.IntegrationId.Should().Be(binding.Id);
        queued.WorkspaceIdValue.Should().Be(WorkspaceId);
    }

    [Fact]
    public async Task SecondPressWhileSyncing_StartsNothing_AndAnswersTheSameRun()
    {
        var binding = Seed();
        var first = await Press(binding.Id);

        var second = await Press(binding.Id, Now.AddMinutes(1));

        second.Data!.RunId.Should().Be(first.Data!.RunId);
        _events.CapturePending().Events.Should().HaveCount(1, "the second press queued nothing");
    }

    [Fact]
    public async Task PressDuringAProviderWait_StartsNothing_AndReportsRateLimited()
    {
        var binding = Seed();
        var first = await Press(binding.Id);
        binding.FailSync(first.Data!.RunId!.Value, "rate_limited", Now.AddMinutes(2), Now);
        _context.SaveChanges();

        var again = await Press(binding.Id, Now.AddMinutes(1));

        again.Data!.SyncStatus.Should().Be("rate-limited");
        again.Data.RunId.Should().Be(first.Data.RunId);
        _events.CapturePending().Events.Should().HaveCount(1);
    }

    [Fact]
    public async Task AGrantThatNoLongerCoversTheEvents_IsRefused_BeforeARunStarts()
    {
        var binding = Seed(scope: "openid");

        var act = () => Press(binding.Id);

        (await act.Should().ThrowAsync<BusinessRule>()).Which.RuleCode.Should().Be(IntegrationRuleCodes.Integrations_Connection_PermissionMissing);
        binding.SyncRunId.Should().BeNull();
        _events.CapturePending().Events.Should().BeEmpty();
    }

    [Fact]
    public async Task APushOnlyBinding_IsRefused_WithItsRuleCode()
    {
        var binding = Seed(CalendarSyncDirection.Push);

        var act = () => Press(binding.Id);

        (await act.Should().ThrowAsync<BusinessRule>()).Which.RuleCode.Should().Be(IntegrationRuleCodes.Integrations_Calendar_SyncNeedsPull);
        _events.CapturePending().Events.Should().BeEmpty();
    }

    [Fact]
    public async Task ABindingWithoutACalendar_IsRefused()
    {
        var binding = Seed(calendar: null);

        var act = () => Press(binding.Id);

        (await act.Should().ThrowAsync<BusinessRule>()).Which.RuleCode.Should().Be(IntegrationRuleCodes.Integrations_Calendar_SyncNeedsCalendar);
    }

    [Fact]
    public async Task AnUnknownBinding_IsNotFound()
    {
        var act = () => Press(Guid.NewGuid());

        await act.Should().ThrowAsync<Notrelix.Application.Common.Exceptions.NotFoundException>();
    }
}
