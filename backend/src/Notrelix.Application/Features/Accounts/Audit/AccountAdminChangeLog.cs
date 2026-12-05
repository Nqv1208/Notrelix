using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Domain.Accounts.Audit;

namespace Notrelix.Application.Features.Accounts.Audit;

/// <summary>Joins the request's unit of work, so a rolled-back change leaves no audit line.</summary>
public sealed class AccountAdminChangeLog
{
    private readonly IAccountDbContext _context;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public AccountAdminChangeLog(IAccountDbContext context, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _context = context;
        _request = request;
        _clock = clock;
    }

    public void Record(Guid accountId, string kind, string summary)
    {
        var actor = _request.UserId == Guid.Empty ? (Guid?)null : _request.UserId;
        _context.AccountAdminChanges.Add(AccountAdminChange.Record(accountId, kind, actor, summary, _clock.UtcNow));
    }

    public static string OnOff(bool on) => on ? "On" : "Off";
}
