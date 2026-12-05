using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Scoping;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Collaboration.Preferences.DTOs;
using Notrelix.Domain.Collaboration.Preferences;

namespace Notrelix.Application.Features.Collaboration.Preferences.Commands.UpdateNotificationPreferences;

/// <summary>
/// Changes the caller's own notification preference matrix (accepted 2026-10-23, owned by Collaboration;
/// one matrix per account applied in every Workspace, owner decision 2026-11-15). Partial: only the named
/// channels of the named types change, all or nothing; a request whose every value already holds is a
/// no-op that keeps the version. Any signed-in person may do it; the subject is always the principal.
/// <see cref="ExpectedVersion"/> is the <c>version</c> of the last read (0 when none was saved). The matrix
/// has no row before its first change, which the pipeline's tracked-aggregate version binding cannot
/// express, so the handler compares the version itself and the aggregate's concurrency token closes the
/// race at the database (the same shape as account preferences). <see cref="QuietHours"/>, when given, replaces the daily quiet hours
/// in the same change. <see cref="Pause"/>, when given, sets or clears the pause (email held until a time).
/// </summary>
public record UpdateNotificationPreferencesCommand(
    long ExpectedVersion,
    IReadOnlyList<NotificationPreferenceRowChange> Rows,
    NotificationQuietHoursChange? QuietHours = null,
    NotificationPauseChange? Pause = null)
    : ICommand<Result<NotificationPreferencesDto>>, IWriteRequest, IAuthenticatedRequest, IGlobalRequest;

/// <summary>The daily quiet hours a save sets: times in the caller's profile time zone, days <c>weekdays</c> or <c>every-day</c>.</summary>
public sealed record NotificationQuietHoursChange(bool Enabled, TimeOnly From, TimeOnly To, string Days)
{
    internal NotificationQuietHours ToDomain() => new(Enabled, From, To, Days);
}

/// <summary>The pause a save sets: email is held until <paramref name="Until"/>, a future time within 90 days; null clears it.</summary>
public sealed record NotificationPauseChange(DateTimeOffset? Until)
{
    internal NotificationPause ToDomain() => new(Until);
}

public sealed class UpdateNotificationPreferencesCommandValidator : AbstractValidator<UpdateNotificationPreferencesCommand>
{
    public const int MaxRows = 64;

    public UpdateNotificationPreferencesCommandValidator()
    {
        RuleFor(x => x.ExpectedVersion)
            .GreaterThanOrEqualTo(0)
            .WithMessage("ExpectedVersion must be the version from the last read (0 when nothing was saved).");
        RuleFor(x => x.Rows)
            .NotNull()
            .Must((command, rows) => rows is { Count: <= MaxRows } && (rows.Count > 0 || command.QuietHours is not null || command.Pause is not null))
            .WithMessage($"Provide between 1 and {MaxRows} rows, quiet hours or a pause.");
        RuleForEach(x => x.Rows).ChildRules(row =>
            row.RuleFor(r => r.Type).NotEmpty().MaximumLength(64));
    }
}

public class UpdateNotificationPreferencesCommandHandler : IRequestHandler<UpdateNotificationPreferencesCommand, Result<NotificationPreferencesDto>>
{
    private readonly ICollaborationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;

    public UpdateNotificationPreferencesCommandHandler(
        ICollaborationDbContext context, ICurrentRequestContext requestContext, IDateTimeProvider clock)
    {
        _context = context;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task<Result<NotificationPreferencesDto>> Handle(UpdateNotificationPreferencesCommand request, CancellationToken ct)
    {
        var userId = _requestContext.UserId;
        var now = _clock.UtcNow;

        var set = await _context.NotificationPreferenceSets
            .Include(s => s.Entries)
            .FirstOrDefaultAsync(s => s.UserId == userId, ct);

        var currentVersion = set?.Version ?? 0;
        if (currentVersion != request.ExpectedVersion)
            throw StaleVersion(request.ExpectedVersion, currentVersion);

        var changes = request.Rows
            .SelectMany(row => Cells(row))
            .ToList();

        if (set is null)
        {
            set = NotificationPreferenceSet.Create(userId, changes, now, request.QuietHours?.ToDomain(), request.Pause?.ToDomain());
            if (set is not null)
                _context.NotificationPreferenceSets.Add(set);
        }
        else
        {
            set.Apply(changes, now, request.QuietHours?.ToDomain(), request.Pause?.ToDomain());
        }

        return Result<NotificationPreferencesDto>.Success(NotificationPreferencesDto.From(set, now));
    }

    private static IEnumerable<NotificationPreferenceChange> Cells(NotificationPreferenceRowChange row)
    {
        if (row.InApp is { } inApp)
            yield return new NotificationPreferenceChange(row.Type, NotificationChannels.InApp, inApp);
        if (row.Email is { } email)
            yield return new NotificationPreferenceChange(row.Type, NotificationChannels.Email, email);
    }

    private static PreconditionFailedException StaleVersion(long expected, long current) => new(
        "Notification preferences were changed elsewhere. Reload and retry.",
        "collaboration.notification-preferences.version-conflict",
        expected,
        current);
}
