using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Accounts.Admin;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>Expires Account invitations past their expiry. Bound from <c>Accounts:Invitations:ExpirySweep</c>.</summary>
public sealed class AccountInvitationExpirySweepOptions
{
    public const string SectionName = "Accounts:Invitations:ExpirySweep";

    public bool Enabled { get; init; } = true;

    /// <summary>Time between sweeps. Default 15 minutes.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromMinutes(15);
}

public sealed class AccountInvitationExpirySweepOptionsValidator : IValidateOptions<AccountInvitationExpirySweepOptions>
{
    public ValidateOptionsResult Validate(string? name, AccountInvitationExpirySweepOptions options) =>
        options.Interval < TimeSpan.FromSeconds(10) || options.Interval > TimeSpan.FromDays(1)
            ? ValidateOptionsResult.Fail($"{AccountInvitationExpirySweepOptions.SectionName}:Interval must be between 00:00:10 and 1.00:00:00.")
            : ValidateOptionsResult.Success;
}

/// <summary>
/// One sweep. The worker first lists the Accounts that hold an expired Pending invitation, then expires each Account's
/// invitations in its own transaction: every statement of a pass is bound to ONE Account id, and an empty Account id
/// is refused by the store, so the job can never act on "all Accounts" or on a guessed one.
/// </summary>
internal sealed class AccountInvitationExpirySweeper
{
    private static readonly SystemOperationReason SweepReason =
        new("Accounts", "Expire Account invitations past their expiry, one Account at a time");

    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenantContext _tenant;
    private readonly IRlsSessionContext _rls;
    private readonly IAccountAdminStore _store;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<AccountInvitationExpirySweeper> _logger;

    public AccountInvitationExpirySweeper(
        ApplicationDbContext context, ICurrentTenantContext tenant, IRlsSessionContext rls, IAccountAdminStore store,
        IDateTimeProvider clock, ILogger<AccountInvitationExpirySweeper> logger)
    {
        _context = context;
        _tenant = tenant;
        _rls = rls;
        _store = store;
        _clock = clock;
        _logger = logger;
    }

    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var now = _clock.UtcNow;
        var at = now.ToUniversalTime();
        List<Guid> accounts;
        using (new SystemContextScope(_tenant, _logger, "account-invitation.expiry.list", SweepReason))
        {
            await using var read = await _context.Database.BeginTransactionAsync(ct);
            await _rls.ApplyAsync(ct);
            accounts = await _context.Database
                .SqlQuery<Guid>($"SELECT DISTINCT account_id AS \"Value\" FROM account.account_invitations WHERE status = 'Pending' AND expires_at <= {at}")
                .ToListAsync(ct);
            await read.CommitAsync(ct);
        }

        var total = 0;
        foreach (var accountId in accounts)
        {
            using var system = new SystemContextScope(_tenant, _logger, "account-invitation.expiry", SweepReason);
            await using var transaction = await _context.Database.BeginTransactionAsync(ct);
            await _rls.ApplyAsync(ct);
            total += await _store.ExpireInvitationsAsync(accountId, now, ct);
            await transaction.CommitAsync(ct);
        }

        if (total > 0) _logger.LogInformation("Account invitation expiry marked {Count} invitations Expired", total);
        return total;
    }
}

internal sealed class AccountInvitationExpirySweepService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly AccountInvitationExpirySweepOptions _options;
    private readonly ILogger<AccountInvitationExpirySweepService> _logger;

    public AccountInvitationExpirySweepService(
        IServiceScopeFactory scopeFactory, IOptions<AccountInvitationExpirySweepOptions> options, ILogger<AccountInvitationExpirySweepService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("AccountInvitationExpirySweep is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateWorkerAsyncScope();
                await scope.ServiceProvider.GetRequiredService<AccountInvitationExpirySweeper>().RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AccountInvitationExpirySweep pass failed");
            }

            try
            {
                await Task.Delay(_options.Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
