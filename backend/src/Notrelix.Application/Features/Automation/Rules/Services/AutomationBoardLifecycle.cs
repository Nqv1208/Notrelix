using Notrelix.Application.Features.Automation.Abstractions;

namespace Notrelix.Application.Features.Automation.Rules.Services;

/// <summary>
/// UC-AUT-E06: an archived board pauses its Active rules and an unarchived board resumes exactly those. A pause is
/// recorded on the rule with <see cref="AutomationRule.BoardArchivedReason"/>, so a rule a person or the platform
/// stopped for another reason stays stopped. Both directions are idempotent: a redelivered fact finds nothing left
/// to change. The consumer pipeline owns the commit.
/// </summary>
public sealed class AutomationBoardLifecycle
{
    private readonly IAutomationDbContext _context;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<AutomationBoardLifecycle> _logger;
    private readonly AutomationRuleStanding _standing;
    private readonly IAuditService _audit;

    public AutomationBoardLifecycle(
        IAutomationDbContext context,
        IDateTimeProvider clock,
        ILogger<AutomationBoardLifecycle> logger,
        AutomationRuleStanding standing,
        IAuditService audit)
    {
        _audit = audit;
        _context = context;
        _clock = clock;
        _logger = logger;
        _standing = standing;
    }

    public async Task OnBoardArchivedAsync(Guid accountId, Guid workspaceId, Guid boardId, CancellationToken cancellationToken)
    {
        var rules = await _context.AutomationRules
            .Where(rule =>
                rule.AccountId == accountId &&
                rule.WorkspaceId == workspaceId &&
                rule.BoardId == boardId &&
                rule.Status == AutomationRuleStatus.Active)
            .ToListAsync(cancellationToken);

        var now = _clock.UtcNow;
        foreach (var rule in rules)
        {
            await AutomationRuleAudit.DisableByPlatformAsync(_audit, rule, AutomationRule.BoardArchivedReason, now, cancellationToken);
            _logger.LogInformation("Automation rule {RuleId} was paused: its board {BoardId} was archived.", rule.Id, boardId);
        }
    }

    public async Task OnBoardUnarchivedAsync(Guid accountId, Guid workspaceId, Guid boardId, CancellationToken cancellationToken)
    {
        var rules = await _context.AutomationRules
            .Where(rule =>
                rule.AccountId == accountId &&
                rule.WorkspaceId == workspaceId &&
                rule.BoardId == boardId &&
                rule.Status == AutomationRuleStatus.Disabled &&
                rule.DisabledReason == AutomationRule.BoardArchivedReason)
            .ToListAsync(cancellationToken);

        var now = _clock.UtcNow;
        foreach (var rule in rules)
        {
            // The same checks a manual enable runs: a rule whose runner or targets fail them stays off, with the reason
            // the enable path gives, and no longer matches a later unarchive.
            var stop = await _standing.FindStopReasonAsync(rule, cancellationToken);
            if (stop is not null)
            {
                rule.ReplaceBoardPauseReason(stop, now);
                _logger.LogWarning("Automation rule {RuleId} stays off after unarchive: {Reason}", rule.Id, stop);
                continue;
            }

            try
            {
                var before = AutomationRuleAudit.Capture(rule);
                if (rule.ResumeAfterBoardRestore(now))
                {
                    _logger.LogInformation("Automation rule {RuleId} was resumed: its board {BoardId} was unarchived.", rule.Id, boardId);
                    await AutomationRuleAudit.RecordAsync(
                        _audit, rule, AutomationRuleAudit.SystemActor, AutomationRuleAudit.Enabled, before, cancellationToken,
                        "The rule's board was unarchived.");
                }
            }
            catch (Notrelix.Domain.Common.Exceptions.BusinessRuleException ex)
            {
                rule.ReplaceBoardPauseReason(ex.Message, now);
                _logger.LogWarning("Automation rule {RuleId} stays off after unarchive: {Reason}", rule.Id, ex.Message);
            }
        }
    }
}
