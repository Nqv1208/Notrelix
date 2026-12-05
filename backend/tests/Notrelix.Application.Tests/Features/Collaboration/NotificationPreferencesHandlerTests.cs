using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Collaboration.Preferences.Commands.UpdateNotificationPreferences;
using Notrelix.Application.Features.Collaboration.Preferences.DTOs;
using Notrelix.Application.Features.Collaboration.Preferences.Queries.GetNotificationPreferences;
using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Application.Tests.Features.Collaboration;

/// <summary>
/// Notification preference matrix use cases (accepted 2026-10-23): the caller reads and changes only their own
/// matrix, defaults fill every unchanged cell, a stale expected version is refused, and a request whose values
/// already hold saves nothing.
/// </summary>
public sealed class NotificationPreferencesHandlerTests
{
    private static readonly Guid AccountId = Guid.NewGuid();
    private static readonly Guid WorkspaceId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 10, 24, 9, 0, 0, TimeSpan.Zero);

    private readonly List<NotificationPreferenceSet> _rows = [];
    private readonly FakeCurrentRequestContext _request;
    private readonly Mock<ICollaborationDbContext> _db = new();

    public NotificationPreferencesHandlerTests()
    {
        _db.Setup(c => c.NotificationPreferenceSets).Returns(TestDbSet.Create(_rows).Object);
        _request = new FakeCurrentRequestContext { UserId = UserId };
        _request.Tenant.SetWorkspace(AccountId, WorkspaceId, UserId);
    }

    private GetNotificationPreferencesQueryHandler Reader() => new(_db.Object, _request, FakeDateTimeProvider.WithFixedTime(Now));

    private UpdateNotificationPreferencesCommandHandler Writer() =>
        new(_db.Object, _request, FakeDateTimeProvider.WithFixedTime(Now));

    private static NotificationPreferenceChange C(string type, string channel, bool enabled) => new(type, channel, enabled);

    private static NotificationPreferenceRowChange R(string type, bool? inApp, bool? email) => new(type, inApp, email);

    private static NotificationPreferenceSet SetOf(Guid user, params NotificationPreferenceChange[] changes) =>
        NotificationPreferenceSet.Create(user, changes, Now)!;

    private static UpdateNotificationPreferencesCommand Update(long version, params NotificationPreferenceRowChange[] rows) =>
        new(version, rows);

    [Fact]
    public async Task Get_WithoutASavedChange_ReturnsTheSevenDefaultRowsAtVersionZero()
    {
        var result = await Reader().Handle(new GetNotificationPreferencesQuery(), CancellationToken.None);

        var dto = result.Data!;
        dto.Version.Should().Be(0);
        dto.Rows.Select(r => r.Type).Should().Equal(NotificationTypes.All);
        dto.Rows.Should().OnlyContain(r => r.InApp);
        dto.Rows.Where(r => r.Email).Select(r => r.Type).Should().Equal("assigned", "mention", "approval", "invitation");
    }

    [Fact]
    public async Task Get_ReturnsTheCallersOwnChoices_NeverAnotherUsers()
    {
        _rows.Add(SetOf(UserId, C("mention", "in_app", false)));
        _rows.Add(SetOf(Guid.NewGuid(), C("assigned", "in_app", false)));
        _rows.Add(NotificationPreferenceSet.Create(UserId, [C("approval", "in_app", false)], Now)!);

        var dto = (await Reader().Handle(new GetNotificationPreferencesQuery(), CancellationToken.None)).Data!;

        dto.Version.Should().Be(1);
        dto.Rows.Single(r => r.Type == "mention").InApp.Should().BeFalse();
        dto.Rows.Single(r => r.Type == "assigned").InApp.Should().BeTrue("another person's choice is not the caller's");
    }

    [Fact]
    public async Task Update_FirstChange_CreatesTheCallersSetAtVersionOne()
    {
        var result = await Writer().Handle(Update(0, R("mention", false, null), R("digest", null, true)), CancellationToken.None);

        _rows.Should().ContainSingle();
        _rows[0].UserId.Should().Be(UserId);
        var dto = result.Data!;
        dto.Version.Should().Be(1);
        dto.Rows.Single(r => r.Type == "mention").InApp.Should().BeFalse();
        dto.Rows.Single(r => r.Type == "digest").Email.Should().BeTrue();
    }

    [Fact]
    public async Task Update_ValuesThatAlreadyHold_SaveNothingAndKeepVersionZero()
    {
        var result = await Writer().Handle(Update(0, R("mention", true, true)), CancellationToken.None);

        _rows.Should().BeEmpty();
        result.Data!.Version.Should().Be(0);
    }

    [Fact]
    public async Task Update_ExistingSet_AppliesPartialChangeAndBumpsTheVersion()
    {
        _rows.Add(SetOf(UserId, C("mention", "in_app", false)));

        var dto = (await Writer().Handle(Update(1, R("overdue", null, true)), CancellationToken.None)).Data!;

        dto.Version.Should().Be(2);
        dto.Rows.Single(r => r.Type == "overdue").Email.Should().BeTrue();
        dto.Rows.Single(r => r.Type == "mention").InApp.Should().BeFalse("an earlier choice survives a partial update");
    }

    [Theory]
    [InlineData(0L, 1L)]
    [InlineData(5L, 1L)]
    public async Task Update_AStaleExpectedVersion_IsRefusedAndChangesNothing(long expected, long current)
    {
        _rows.Add(SetOf(UserId, C("mention", "in_app", false)));

        var act = () => Writer().Handle(Update(expected, R("overdue", null, true)), CancellationToken.None);

        var thrown = await act.Should().ThrowAsync<PreconditionFailedException>();
        thrown.Which.ExpectedVersion.Should().Be(expected);
        thrown.Which.CurrentVersion.Should().Be(current);
        _rows[0].Version.Should().Be(current);
    }

    [Fact]
    public async Task Update_AStaleVersionOnAMissingSet_IsRefused()
    {
        var act = () => Writer().Handle(Update(3, R("overdue", null, true)), CancellationToken.None);

        await act.Should().ThrowAsync<PreconditionFailedException>();
        _rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_AnotherUsersSetIsNeverTouched()
    {
        var other = SetOf(Guid.NewGuid(), C("mention", "in_app", false));
        _rows.Add(other);

        await Writer().Handle(Update(0, R("overdue", null, true)), CancellationToken.None);

        _rows.Should().HaveCount(2);
        other.Version.Should().Be(1);
        other.IsEnabled("overdue", "email").Should().BeFalse();
    }

    [Fact]
    public void Validator_RequiresRowsAndANonNegativeVersion()
    {
        var validator = new UpdateNotificationPreferencesCommandValidator();

        validator.Validate(new UpdateNotificationPreferencesCommand(0, Array.Empty<NotificationPreferenceRowChange>())).IsValid.Should().BeFalse();
        validator.Validate(new UpdateNotificationPreferencesCommand(-1, [R("mention", true, null)])).IsValid.Should().BeFalse();
        validator.Validate(new UpdateNotificationPreferencesCommand(0, [R("mention", true, null)])).IsValid.Should().BeTrue();
    }
    [Fact]
    public async Task Update_APause_IsSetReadBackAndCleared_UCCOLG13()
    {
        var until = Now.AddHours(8);
        var set = (await Writer().Handle(new UpdateNotificationPreferencesCommand(0, [], null, new NotificationPauseChange(until)), CancellationToken.None)).Data!;
        set.Version.Should().Be(1);
        set.PausedUntil.Should().Be(until);
        (await Reader().Handle(new GetNotificationPreferencesQuery(), CancellationToken.None)).Data!.PausedUntil.Should().Be(until);

        var same = (await Writer().Handle(new UpdateNotificationPreferencesCommand(1, [], null, new NotificationPauseChange(until)), CancellationToken.None)).Data!;
        same.Version.Should().Be(1, "the same pause is a no-op");

        var cleared = (await Writer().Handle(new UpdateNotificationPreferencesCommand(1, [], null, new NotificationPauseChange(null)), CancellationToken.None)).Data!;
        cleared.PausedUntil.Should().BeNull();
        cleared.Version.Should().Be(2);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(91 * 24)]
    public async Task Update_APauseThatIsPastOrBeyondNinetyDays_IsRefused_UCCOLG13(int hours)
    {
        var act = () => Writer().Handle(
            new UpdateNotificationPreferencesCommand(0, [], null, new NotificationPauseChange(Now.AddHours(hours))), CancellationToken.None);

        (await act.Should().ThrowAsync<Notrelix.Domain.Common.Exceptions.BusinessRuleException>())
            .Which.RuleCode.Should().Be(Notrelix.Domain.Collaboration.CollaborationRuleCodes.Collaboration_NotificationPreference_InvalidPause);
        _rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Get_AnExpiredPause_ReadsAsNoPause_UCCOLG13()
    {
        _rows.Add(NotificationPreferenceSet.Create(UserId, [], Now.AddDays(-3), pause: new NotificationPause(Now.AddDays(-2).AddHours(1)))!);
        var dto = (await Reader().Handle(new GetNotificationPreferencesQuery(), CancellationToken.None)).Data!;
        dto.PausedUntil.Should().BeNull();
    }
}
