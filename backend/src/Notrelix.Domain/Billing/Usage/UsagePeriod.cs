using static Notrelix.Domain.Billing.BillingRuleCodes;

namespace Notrelix.Domain.Billing.Usage;

public sealed class UsagePeriod : ValueObject
{
    public DateTimeOffset Start { get; }
    public DateTimeOffset End { get; }

    private UsagePeriod() { }
    private UsagePeriod(DateTimeOffset start, DateTimeOffset end)
    {
        Start = start;
        End = end;
    }

    public static UsagePeriod Create(DateTimeOffset start, DateTimeOffset end)
    {
        if (start >= end) throw new BusinessRuleException(Billing_Usage_StartMustBeBeforeEnd, "Usage period start must be before end.");
        return new UsagePeriod(start, end);
    }

    public static UsagePeriod MonthOf(DateTimeOffset instant)
    {
        var utc = instant.UtcDateTime;
        var start = new DateTimeOffset(utc.Year, utc.Month, 1, 0, 0, 0, TimeSpan.Zero);
        return new UsagePeriod(start, start.AddMonths(1));
    }

    /// <summary>
    /// The calendar month (UTC) a fact counts in. A month closes when it ends: a fact that arrives later counts in the
    /// month open on arrival and keeps its own time.
    /// </summary>
    public static UsagePeriod Counting(DateTimeOffset occurredAt, DateTimeOffset now)
    {
        var own = MonthOf(occurredAt);
        return own.End <= now ? MonthOf(now) : own;
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Start;
        yield return End;
    }
}
