using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MarketOpportunity.Domain;

public static class HistoricalBarDefinitions
{
    public const string NormalizationVersion = "historical-bar-normalization-v1";
    public const string AdjustmentPolicy = "raw";
    public const string SwingVersion = "historical-bar-swing-v1";
    public const string MultiSessionStructureVersion = "multi-session-structure-v2";
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
}

public enum HistoricalBarSessionCompleteness
{
    Available,
    Partial,
    Unavailable,
    Invalid
}

public sealed record HistoricalBarSourceProvenance(
    string Provider,
    string Feed,
    string SourceKind,
    string AdjustmentPolicy,
    string NormalizationVersion);

public sealed class CanonicalHistoricalBar
{
    public CanonicalHistoricalBar(
        string symbol,
        string sessionId,
        DateOnly tradingDate,
        DateTimeOffset barStartUtc,
        DateTimeOffset barEndUtc,
        decimal open,
        decimal high,
        decimal low,
        decimal close,
        long? volume,
        int? tradeCount,
        decimal? vwap,
        HistoricalBarSourceProvenance provenance)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentNullException.ThrowIfNull(provenance);
        ValidateProvenance(provenance);
        if (barStartUtc.Offset != TimeSpan.Zero
            || barEndUtc.Offset != TimeSpan.Zero
            || barStartUtc.Second != 0
            || barStartUtc.Millisecond != 0
            || barStartUtc.Ticks % TimeSpan.TicksPerMinute != 0
            || barEndUtc - barStartUtc != HistoricalBarDefinitions.Interval)
        {
            throw new ArgumentException(
                "Historical bars must use canonical UTC, one-minute [start, end) intervals aligned to a minute boundary.",
                nameof(barStartUtc));
        }

        if (open <= 0
            || high <= 0
            || low <= 0
            || close <= 0
            || high < open
            || high < close
            || low > open
            || low > close
            || high < low)
        {
            throw new ArgumentException(
                "Historical bar prices must be positive and satisfy canonical OHLC bounds.",
                nameof(open));
        }

        if (volume < 0 || tradeCount < 0 || vwap <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(volume),
                "Historical bar volume, trade count, and VWAP values cannot be negative or non-positive.");
        }

        Symbol = symbol.Trim().ToUpperInvariant();
        SessionId = sessionId;
        TradingDate = tradingDate;
        BarStartUtc = barStartUtc;
        BarEndUtc = barEndUtc;
        Open = open;
        High = high;
        Low = low;
        Close = close;
        Volume = volume;
        TradeCount = tradeCount;
        Vwap = vwap;
        Provider = provenance.Provider;
        Feed = provenance.Feed;
        SourceKind = provenance.SourceKind;
        AdjustmentPolicy = provenance.AdjustmentPolicy;
        NormalizationVersion = provenance.NormalizationVersion;
        BarId = HistoricalBarIdentity.Create(this);
    }

    public string Symbol { get; }
    public string SessionId { get; }
    public DateOnly TradingDate { get; }
    public DateTimeOffset BarStartUtc { get; }
    public DateTimeOffset BarEndUtc { get; }
    public decimal Open { get; }
    public decimal High { get; }
    public decimal Low { get; }
    public decimal Close { get; }
    public long? Volume { get; }
    public int? TradeCount { get; }
    public decimal? Vwap { get; }
    public string Provider { get; }
    public string Feed { get; }
    public string SourceKind { get; }
    public string AdjustmentPolicy { get; }
    public string NormalizationVersion { get; }
    public string BarId { get; }
    public DateTimeOffset EvidenceKnownAtUtc => BarEndUtc;

    public bool IsAvailableAt(DateTimeOffset asOfUtc) =>
        asOfUtc.ToUniversalTime() >= EvidenceKnownAtUtc;

    internal static void ValidateProvenance(HistoricalBarSourceProvenance provenance)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provenance.Provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(provenance.Feed);
        ArgumentException.ThrowIfNullOrWhiteSpace(provenance.SourceKind);
        if (!provenance.AdjustmentPolicy.Equals(
                HistoricalBarDefinitions.AdjustmentPolicy,
                StringComparison.Ordinal)
            || !provenance.NormalizationVersion.Equals(
                HistoricalBarDefinitions.NormalizationVersion,
                StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "Historical bars require raw adjustment and historical-bar-normalization-v1.",
                nameof(provenance));
        }
    }
}

public static class HistoricalBarIdentity
{
    public static string Create(CanonicalHistoricalBar bar)
    {
        ArgumentNullException.ThrowIfNull(bar);
        var canonical = string.Join(
            "\u001f",
            bar.NormalizationVersion,
            bar.Symbol,
            bar.SessionId,
            bar.TradingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            bar.BarStartUtc.UtcDateTime.Ticks.ToString(CultureInfo.InvariantCulture),
            bar.BarEndUtc.UtcDateTime.Ticks.ToString(CultureInfo.InvariantCulture),
            bar.Open.ToString("G29", CultureInfo.InvariantCulture),
            bar.High.ToString("G29", CultureInfo.InvariantCulture),
            bar.Low.ToString("G29", CultureInfo.InvariantCulture),
            bar.Close.ToString("G29", CultureInfo.InvariantCulture),
            bar.Volume?.ToString(CultureInfo.InvariantCulture) ?? "",
            bar.TradeCount?.ToString(CultureInfo.InvariantCulture) ?? "",
            bar.Vwap?.ToString("G29", CultureInfo.InvariantCulture) ?? "",
            bar.Provider,
            bar.Feed,
            bar.SourceKind,
            bar.AdjustmentPolicy);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}

public sealed class HistoricalBarSession
{
    private HistoricalBarSession(
        string symbol,
        string sessionId,
        DateOnly tradingDate,
        DateTimeOffset openAtUtc,
        DateTimeOffset closeAtUtc,
        IReadOnlyList<CanonicalHistoricalBar> bars,
        HistoricalBarSourceProvenance provenance,
        int expectedIntervalCount,
        int observedIntervalCount,
        int unresolvedIntervalCount,
        int futureIntervalCount,
        int duplicateIntervalCount,
        int conflictingIntervalCount,
        HistoricalBarSessionCompleteness completeness,
        string completenessReason,
        DateTimeOffset? evidenceKnownAtUtc,
        string definitionVersion)
    {
        Symbol = symbol;
        SessionId = sessionId;
        TradingDate = tradingDate;
        OpenAtUtc = openAtUtc;
        CloseAtUtc = closeAtUtc;
        Bars = bars;
        Provenance = provenance;
        ExpectedIntervalCount = expectedIntervalCount;
        ObservedIntervalCount = observedIntervalCount;
        UnresolvedIntervalCount = unresolvedIntervalCount;
        FutureIntervalCount = futureIntervalCount;
        DuplicateIntervalCount = duplicateIntervalCount;
        ConflictingIntervalCount = conflictingIntervalCount;
        Completeness = completeness;
        CompletenessReason = completenessReason;
        EvidenceKnownAtUtc = evidenceKnownAtUtc;
        DefinitionVersion = definitionVersion;
    }

    public string Symbol { get; }
    public string SessionId { get; }
    public DateOnly TradingDate { get; }
    public DateTimeOffset OpenAtUtc { get; }
    public DateTimeOffset CloseAtUtc { get; }
    public IReadOnlyList<CanonicalHistoricalBar> Bars { get; }
    public HistoricalBarSourceProvenance Provenance { get; }
    public int ExpectedIntervalCount { get; }
    public int ObservedIntervalCount { get; }
    public int UnresolvedIntervalCount { get; }
    public int FutureIntervalCount { get; }
    public int DuplicateIntervalCount { get; }
    public int ConflictingIntervalCount { get; }
    public HistoricalBarSessionCompleteness Completeness { get; }
    public string CompletenessReason { get; }
    public DateTimeOffset? EvidenceKnownAtUtc { get; }
    public string DefinitionVersion { get; }

    public bool IsAvailableAt(DateTimeOffset asOfUtc) =>
        Completeness == HistoricalBarSessionCompleteness.Available
        && EvidenceKnownAtUtc <= asOfUtc.ToUniversalTime();

    public static HistoricalBarSession Create(
        string symbol,
        MarketSessionDefinition session,
        HistoricalBarSourceProvenance provenance,
        IEnumerable<CanonicalHistoricalBar> bars,
        DateTimeOffset asOfUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(provenance);
        ArgumentNullException.ThrowIfNull(bars);
        CanonicalHistoricalBar.ValidateProvenance(provenance);
        symbol = symbol.Trim().ToUpperInvariant();
        asOfUtc = asOfUtc.ToUniversalTime();

        var expectedIntervalCount = CalculateExpectedIntervalCount(session);
        var sourceArray = bars.ToArray();
        var seenByStart = new Dictionary<DateTimeOffset, CanonicalHistoricalBar>();
        var usableByStart = new Dictionary<DateTimeOffset, CanonicalHistoricalBar>();
        var futureIntervals = 0;
        var duplicates = 0;
        var conflicts = 0;
        var invalidReason = expectedIntervalCount <= 0
            ? "The authoritative calendar session must be a valid, minute-aligned regular session."
            : null;

        foreach (var bar in sourceArray)
        {
            ArgumentNullException.ThrowIfNull(bar);
            if (!bar.IsAvailableAt(asOfUtc))
            {
                futureIntervals++;
                continue;
            }

            if (seenByStart.TryGetValue(bar.BarStartUtc, out var existing))
            {
                if (existing.BarId.Equals(bar.BarId, StringComparison.Ordinal))
                {
                    duplicates++;
                }
                else
                {
                    conflicts++;
                    invalidReason ??= "Conflicting material bars exist for the same regular-session interval.";
                }

                continue;
            }

            seenByStart.Add(bar.BarStartUtc, bar);
            if (!bar.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase)
                || !bar.SessionId.Equals(session.SessionId, StringComparison.Ordinal)
                || bar.TradingDate != session.TradingDate
                || !bar.Provider.Equals(provenance.Provider, StringComparison.Ordinal)
                || !bar.Feed.Equals(provenance.Feed, StringComparison.Ordinal)
                || !bar.SourceKind.Equals(provenance.SourceKind, StringComparison.Ordinal)
                || !bar.AdjustmentPolicy.Equals(
                    provenance.AdjustmentPolicy,
                    StringComparison.Ordinal)
                || !bar.NormalizationVersion.Equals(
                    provenance.NormalizationVersion,
                    StringComparison.Ordinal))
            {
                invalidReason ??= "Canonical bars contain symbol, session, date, or provenance evidence incompatible with the requested session.";
                continue;
            }

            if (bar.BarStartUtc < session.OpenAtUtc || bar.BarEndUtc > session.CloseAtUtc)
            {
                invalidReason ??= "A canonical bar is outside the authoritative regular-session bounds.";
                continue;
            }

            usableByStart.Add(bar.BarStartUtc, bar);
        }

        var orderedBars = usableByStart.Values
            .OrderBy(item => item.BarStartUtc)
            .ThenBy(item => item.BarId, StringComparer.Ordinal)
            .ToArray();
        var observedIntervalCount = orderedBars.Length;
        var unresolvedIntervalCount = Math.Max(0, expectedIntervalCount - observedIntervalCount);
        if (expectedIntervalCount == 0)
        {
            unresolvedIntervalCount = 0;
        }

        var completeness = invalidReason is not null
            ? HistoricalBarSessionCompleteness.Invalid
            : observedIntervalCount == 0
                ? HistoricalBarSessionCompleteness.Unavailable
                : unresolvedIntervalCount > 0
                    ? HistoricalBarSessionCompleteness.Partial
                    : HistoricalBarSessionCompleteness.Available;
        var reason = invalidReason
            ?? completeness switch
            {
                HistoricalBarSessionCompleteness.Available =>
                    "All expected one-minute regular-session intervals are present and complete.",
                HistoricalBarSessionCompleteness.Partial =>
                    $"{unresolvedIntervalCount} expected regular-session interval(s) have no usable returned bar; missing intervals are unresolved, not no-trade bars.",
                HistoricalBarSessionCompleteness.Unavailable =>
                    "No completed canonical historical bars are available at the requested evidence time.",
                HistoricalBarSessionCompleteness.Invalid =>
                    "Historical bar evidence is invalid.",
                _ => throw new InvalidOperationException(
                    $"Unsupported historical bar completeness value '{completeness}'.")
            };

        return new HistoricalBarSession(
            symbol,
            session.SessionId,
            session.TradingDate,
            session.OpenAtUtc,
            session.CloseAtUtc,
            completeness == HistoricalBarSessionCompleteness.Invalid ? [] : orderedBars,
            provenance,
            expectedIntervalCount,
            observedIntervalCount,
            unresolvedIntervalCount,
            futureIntervals,
            duplicates,
            conflicts,
            completeness,
            reason,
            orderedBars.Length == 0
                ? null
                : orderedBars.Max(item => item.EvidenceKnownAtUtc),
            HistoricalBarDefinitions.NormalizationVersion);
    }

    private static int CalculateExpectedIntervalCount(MarketSessionDefinition session)
    {
        if (session.Validity != MarketSessionValidity.Valid
            || session.SessionType != MarketSessionType.Regular
            || session.OpenAtUtc.Offset != TimeSpan.Zero
            || session.CloseAtUtc.Offset != TimeSpan.Zero
            || session.OpenAtUtc >= session.CloseAtUtc
            || session.OpenAtUtc.Ticks % TimeSpan.TicksPerMinute != 0
            || session.CloseAtUtc.Ticks % TimeSpan.TicksPerMinute != 0)
        {
            return 0;
        }

        var duration = session.CloseAtUtc - session.OpenAtUtc;
        if (duration <= TimeSpan.Zero
            || duration.Ticks % HistoricalBarDefinitions.Interval.Ticks != 0
            || duration.Ticks / HistoricalBarDefinitions.Interval.Ticks > int.MaxValue)
        {
            return 0;
        }

        return (int)(duration.Ticks / HistoricalBarDefinitions.Interval.Ticks);
    }
}
