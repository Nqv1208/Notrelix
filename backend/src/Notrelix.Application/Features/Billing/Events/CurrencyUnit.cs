namespace Notrelix.Application.Features.Billing.Events;

/// <summary>
/// How the provider writes an amount of a currency: in cents for most, whole for the ones without a minor unit (the dong is
/// one), in thousandths for a few.
/// </summary>
internal readonly struct CurrencyUnit(string currency)
{
    private readonly decimal _divisor = currency.ToUpperInvariant() switch
    {
        "BIF" or "CLP" or "DJF" or "GNF" or "JPY" or "KMF" or "KRW" or "MGA" or "PYG" or "RWF" or "VND" or "VUV" or "XAF"
            or "XOF" or "XPF" => 1m,
        "BHD" or "JOD" or "KWD" or "OMR" or "TND" => 1000m,
        _ => 100m,
    };

    public decimal ToMajor(decimal minor) => minor / _divisor;

    /// <summary>Null when the amount has a finer fraction than the currency has.</summary>
    public long? ToMinor(decimal major) => major * _divisor is var minor && minor == decimal.Truncate(minor) ? (long)minor : null;
}
