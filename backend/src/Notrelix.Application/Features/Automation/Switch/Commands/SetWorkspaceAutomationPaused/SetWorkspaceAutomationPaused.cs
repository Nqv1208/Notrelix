using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Automation.Abstractions;

namespace Notrelix.Application.Features.Automation.Switch.Commands.SetWorkspaceAutomationPaused;

/// <summary>
/// UC-AUT-N06: pauses or resumes all automation of a workspace. While paused no rule starts an execution (the evaluator reads
/// the switch); running executions finish and rules keep their own state. The caller quotes the switch version it read (0 when
/// the workspace was never paused): a stale one is refused with a 412. Pausing a paused workspace, or resuming a running one,
/// with the current version changes nothing and writes no audit row.
/// </summary>
public sealed record SetWorkspaceAutomationPausedCommand(Guid WorkspaceId, bool Paused, long ExpectedVersion)
    : ICommand<Result<WorkspaceAutomationSwitchDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAutomation;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class SetWorkspaceAutomationPausedCommandValidator : AbstractValidator<SetWorkspaceAutomationPausedCommand>
{
    public SetWorkspaceAutomationPausedCommandValidator()
    {
        RuleFor(x => x.ExpectedVersion).GreaterThanOrEqualTo(0);
    }
}

public sealed class SetWorkspaceAutomationPausedCommandHandler
    : IRequestHandler<SetWorkspaceAutomationPausedCommand, Result<WorkspaceAutomationSwitchDto>>
{
    private readonly IAutomationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditService _audit;

    public SetWorkspaceAutomationPausedCommandHandler(
        IAutomationDbContext context, ICurrentRequestContext requestContext, IDateTimeProvider clock, IAuditService audit)
    {
        _context = context;
        _requestContext = requestContext;
        _clock = clock;
        _audit = audit;
    }

    public async Task<Result<WorkspaceAutomationSwitchDto>> Handle(
        SetWorkspaceAutomationPausedCommand request, CancellationToken cancellationToken)
    {
        var row = await _context.WorkspaceAutomationSwitches
            .FirstOrDefaultAsync(s => s.WorkspaceId == request.WorkspaceId, cancellationToken);

        var current = row?.Version ?? 0;
        if (request.ExpectedVersion != current)
        {
            throw new PreconditionFailedException(
                "Automation was paused or resumed by someone else. Reload it and try again.",
                "automation.switch.version-conflict",
                request.ExpectedVersion,
                current);
        }

        var actorId = _requestContext.UserId;
        var now = _clock.UtcNow;
        var changed = false;
        if (request.Paused)
        {
            if (row is null)
            {
                row = WorkspaceAutomationSwitch.Pause(_requestContext.RequireAccountId(), request.WorkspaceId, actorId, now);
                _context.WorkspaceAutomationSwitches.Add(row);
                changed = true;
            }
            else
            {
                changed = row.Pause(actorId, now);
            }
        }
        else if (row is not null)
        {
            changed = row.Resume(actorId, now);
        }

        if (changed)
        {
            await WorkspaceAutomationSwitchAudit.RecordAsync(
                _audit,
                request.WorkspaceId,
                actorId,
                request.Paused ? WorkspaceAutomationSwitchAudit.Paused : WorkspaceAutomationSwitchAudit.Resumed,
                request.Paused,
                row!.Version,
                cancellationToken);
        }

        return Result<WorkspaceAutomationSwitchDto>.Success(WorkspaceAutomationSwitchDto.From(row));
    }
}
