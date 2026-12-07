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

    public AutomationBoardLifecycle(
        IAutomationDbContext context,
        IDateTimeProvider clock,
        ILogger<AutomationBoardLifecycle> logger)
    {
        _context = context;
        _clock = clock;
        _logger = logger;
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
            rule.DisableAutomatically(AutomationRule.BoardArchivedReason, now);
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
            try
            {
                if (rule.ResumeAfterBoardRestore(now))
                    _logger.LogInformation("Automation rule {RuleId} was resumed: its board {BoardId} was unarchived.", rule.Id, boardId);
            }
            catch (Notrelix.Domain.Common.Exceptions.BusinessRuleException ex)
            {
                // A rule that no longer validates stays paused, visibly, until a person fixes it.
                _logger.LogWarning("Automation rule {RuleId} stays paused after unarchive: {Reason}", rule.Id, ex.Message);
            }
        }
    }
}
