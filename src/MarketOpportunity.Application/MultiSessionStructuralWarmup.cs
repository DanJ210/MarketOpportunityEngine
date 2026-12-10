using System.Collections.Concurrent;
using MarketOpportunity.Analytics;
using MarketOpportunity.Domain;

namespace MarketOpportunity.Application;

public sealed record ImmediatePriorStructuralEvidence(
    string Symbol,
    string CurrentSessionId,
    MarketSessionDefinition Session,
    decimal High,
    decimal Low,
    string HighSourceEventIdentity,
    string LowSourceEventIdentity,
    DateTimeOffset HighEventTimeUtc,
    DateTimeOffset LowEventTimeUtc,
    bool DeclaresCompleteCoverage,
    bool HasKnownGaps,
    string HistoricalProvider,
    string HistoricalFeed,
    string HistoricalSourceKind,
    int PagesRetrieved,
    int NormalizedRecordsProcessed,
    int DuplicateRecordsIgnored,
    PriorSessionContext Context)
{
    public StructuralSessionSummary ToSummary(
        string symbol,
        string? previousSessionId)
    {
        if (!Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase)
            || Context.Completeness != PriorSessionContextStatus.Available)
        {
            throw new InvalidOperationException(
                "Immediate-prior structural evidence must be complete for the requested symbol.");
        }

        var compactPivots = MultiSessionStructuralEvidenceFactory.CreateCompactPivots(Context);
        return new StructuralSessionSummary(
            Symbol,
            Session.SessionId,
            previousSessionId,
            Session.OpenAtUtc,
            Session.CloseAtUtc,
            StructuralSessionCompleteness.Available,
            DeclaresCompleteCoverage,
            HasKnownGaps,
            High,
            Low,
            HighSourceEventIdentity,
            LowSourceEventIdentity,
            HighEventTimeUtc,
            LowEventTimeUtc,
            Session.CloseAtUtc,
            HistoricalProvider,
            HistoricalFeed,
            HistoricalSourceKind,
            [],
            compactPivots);
    }
}

public static class MultiSessionStructuralEvidenceFactory
{
    public static ImmediatePriorStructuralEvidence? TryCreate(
        string symbol,
        string currentSessionId,
        MarketSessionDefinition session,
        HistoricalMarketSessionData historicalData,
        PriorSessionContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentSessionId);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(historicalData);
        ArgumentNullException.ThrowIfNull(context);
        if (context.Completeness != PriorSessionContextStatus.Available
            || context.PriorSessionHigh is not { } high
            || context.PriorSessionLow is not { } low
            || historicalData.Capabilities is null)
        {
            return null;
        }

        var highTrade = FindExtremeTrade(historicalData.Events, symbol, session, high);
        var lowTrade = FindExtremeTrade(historicalData.Events, symbol, session, low);
        if (highTrade is null || lowTrade is null)
        {
            return null;
        }

        return new ImmediatePriorStructuralEvidence(
            symbol.Trim().ToUpperInvariant(),
            currentSessionId,
            session,
            high,
            low,
            MarketEventIdentity.Create(highTrade),
            MarketEventIdentity.Create(lowTrade),
            highTrade.EventTimeUtc,
            lowTrade.EventTimeUtc,
            historicalData.DeclaresCompleteCoverage,
            historicalData.HasKnownGaps,
            historicalData.Capabilities.Provider,
            historicalData.Capabilities.Feed,
            historicalData.Source,
            historicalData.Provenance?.PagesRetrieved ?? 0,
            historicalData.Events.Count,
            historicalData.Provenance?.DuplicateRecordsIgnored ?? 0,
            context);
    }

    public static CompactStructuralPivotSet CreateCompactPivots(PriorSessionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var ordered = context.SupportCandidates
            .Select(candidate => (Candidate: candidate, Role: StructuralRole.Support))
            .Concat(context.ResistanceCandidates.Select(candidate =>
                (Candidate: candidate, Role: StructuralRole.Resistance)))
            .OrderBy(item => item.Candidate.EventTimeUtc)
            .ThenBy(item => item.Candidate.SourceSwingId)
            .ToArray();
        var featureVersions = new List<string>();
        var algorithmVersions = new List<string>();
        var pivots = new CompactStructuralPivotCandidate[ordered.Length];
        for (var index = 0; index < ordered.Length; index++)
        {
            var item = ordered[index];
            var featureIndex = featureVersions.FindIndex(version =>
                version.Equals(item.Candidate.FeatureSetVersion, StringComparison.Ordinal));
            if (featureIndex < 0)
            {
                featureIndex = featureVersions.Count;
                featureVersions.Add(item.Candidate.FeatureSetVersion);
            }

            var algorithmIndex = algorithmVersions.FindIndex(version =>
                version.Equals(item.Candidate.AlgorithmVersion, StringComparison.Ordinal));
            if (algorithmIndex < 0)
            {
                algorithmIndex = algorithmVersions.Count;
                algorithmVersions.Add(item.Candidate.AlgorithmVersion);
            }

            pivots[index] = new CompactStructuralPivotCandidate(
                item.Candidate.SourceSwingId,
                item.Role,
                item.Candidate.Price,
                item.Candidate.EventTimeUtc,
                item.Candidate.ConfirmedAtEventTimeUtc,
                item.Candidate.OriginEventIdentity,
                item.Candidate.ConfirmationEventIdentity,
                featureIndex,
                algorithmIndex);
        }

        return new CompactStructuralPivotSet(
            pivots,
            featureVersions.ToArray(),
            algorithmVersions.ToArray());
    }

    private static TradeEvent? FindExtremeTrade(
        IReadOnlyList<MarketEvent> events,
        string symbol,
        MarketSessionDefinition session,
        decimal price)
    {
        TradeEvent? selected = null;
        foreach (var marketEvent in events)
        {
            if (marketEvent is not TradeEvent trade
                || !trade.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase)
                || !trade.SessionId.Equals(session.SessionId, StringComparison.Ordinal)
                || trade.EventTimeUtc < session.OpenAtUtc
                || trade.EventTimeUtc > session.CloseAtUtc
                || trade.Price != price)
            {
                continue;
            }

            if (selected is null || CompareTrades(trade, selected) < 0)
            {
                selected = trade;
            }
        }

        return selected;
    }

    private static int CompareTrades(TradeEvent left, TradeEvent right)
    {
        var comparison = left.EventTimeUtc.CompareTo(right.EventTimeUtc);
        if (comparison != 0)
        {
            return comparison;
        }

        comparison = string.CompareOrdinal(left.Provider, right.Provider);
        if (comparison != 0)
        {
            return comparison;
        }

        comparison = string.CompareOrdinal(left.SequenceId, right.SequenceId);
        return comparison != 0
            ? comparison
            : string.CompareOrdinal(
                MarketEventIdentity.Create(left),
                MarketEventIdentity.Create(right));
    }
}

public sealed record MultiSessionStructuralWarmupScope(
    string Symbol,
    string CurrentSessionId,
    string LiveProvider,
    string LiveFeed,
    string HistoricalProvider,
    string HistoricalFeed,
    string HistoricalSourceKind,
    string DefinitionVersion,
    string ScannerConfigurationVersion);

public sealed record MultiSessionStructuralWarmupOutcome(
    MultiSessionStructuralWarmupScope Scope,
    MultiSessionHistoricalReconstructionStatus Status,
    string Reason,
    string? CalendarId,
    IReadOnlyList<string> HistoricalSessionIds,
    MultiSessionHistoricalReconstructionAccounting? Accounting,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc,
    IReadOnlyList<MultiSessionHistoricalSessionProjection>? HistoricalSessions = null,
    MultiSessionHistoricalReconstructionProgress? Progress = null);

public sealed record MultiSessionStructuralWarmupResult(
    MultiSessionStructuralAssessment? Assessment,
    MultiSessionStructuralWarmupOutcome Outcome);

public interface IMultiSessionStructuralContextProvider
{
    Task<MultiSessionStructuralWarmupResult> WarmupAsync(
        string symbol,
        string currentSessionId,
        DateTimeOffset currentEventTimeUtc,
        MarketDataCapabilities currentMarketData,
        CancellationToken cancellationToken);
}

public interface IMultiSessionStructureStore
{
    Task PersistAsync(
        MultiSessionStructuralWarmupResult result,
        CancellationToken cancellationToken);
}

public sealed class HistoricalWarmupConcurrencyLimiter
{
    private readonly SemaphoreSlim _semaphore;

    public HistoricalWarmupConcurrencyLimiter(PriorSessionWarmupOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _semaphore = new SemaphoreSlim(
            options.MaximumConcurrentWarmups,
            options.MaximumConcurrentWarmups);
    }

    public async Task<IDisposable> EnterAsync(CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);
        return new Lease(_semaphore);
    }

    private sealed class Lease(SemaphoreSlim semaphore) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                semaphore.Release();
            }
        }
    }
}

public sealed class MultiSessionStructuralContextProvider(
    IPriorSessionContextProvider priorSessionProvider,
    MultiSessionHistoricalReconstructor? reconstructor,
    ScannerConfiguration configuration,
    HistoricalWarmupConcurrencyLimiter concurrency,
    TimeProvider? timeProvider = null) : IMultiSessionStructuralContextProvider
{
    private readonly ConcurrentDictionary<WarmupKey, Lazy<Task<MultiSessionStructuralWarmupResult>>>
        _warmups = new();
    private readonly ConcurrentDictionary<WarmupKey, CancellationTokenSource> _scopeCancellations =
        new();
    private readonly ConcurrentDictionary<string, string> _activeSessions =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public Task<MultiSessionStructuralWarmupResult> WarmupAsync(
        string symbol,
        string currentSessionId,
        DateTimeOffset currentEventTimeUtc,
        MarketDataCapabilities currentMarketData,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentSessionId);
        ArgumentNullException.ThrowIfNull(currentMarketData);
        configuration.Validate();
        symbol = symbol.Trim().ToUpperInvariant();
        var key = new WarmupKey(
            symbol,
            currentSessionId,
            currentMarketData.Provider,
            currentMarketData.Feed,
            configuration.Version);
        _activeSessions[key.Symbol] = key.CurrentSessionId;
        CancelObsolete(key);
        PruneCompletedObsolete(key.Symbol);
        var candidateCancellation = new CancellationTokenSource();
        var scopeCancellation = _scopeCancellations.GetOrAdd(key, candidateCancellation);
        if (!ReferenceEquals(scopeCancellation, candidateCancellation))
        {
            candidateCancellation.Dispose();
        }

        var entry = _warmups.GetOrAdd(
            key,
            request => new Lazy<Task<MultiSessionStructuralWarmupResult>>(
                () =>
                {
                    var task = ExecuteAsync(
                        request,
                        currentEventTimeUtc,
                        currentMarketData,
                        scopeCancellation.Token);
                    _ = task.ContinueWith(
                        _ => PruneCompletedObsolete(request.Symbol),
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);
                    return task;
                },
                LazyThreadSafetyMode.ExecutionAndPublication));
        return AwaitAsync(entry.Value, key, currentMarketData, cancellationToken);
    }

    private async Task<MultiSessionStructuralWarmupResult> AwaitAsync(
        Task<MultiSessionStructuralWarmupResult> warmup,
        WarmupKey key,
        MarketDataCapabilities currentMarketData,
        CancellationToken cancellationToken)
    {
        try
        {
            return await warmup.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            var now = _timeProvider.GetUtcNow();
            return Terminal(
                CreateScope(key, currentMarketData),
                MultiSessionHistoricalReconstructionStatus.Cancelled,
                "A.2.6 structural warm-up was cancelled for this waiter.",
                calendarId: null,
                historicalSessionIds: [],
                accounting: null,
                startedAtUtc: now,
                completedAtUtc: now);
        }
    }

    private async Task<MultiSessionStructuralWarmupResult> ExecuteAsync(
        WarmupKey request,
        DateTimeOffset currentEventTimeUtc,
        MarketDataCapabilities currentMarketData,
        CancellationToken cancellationToken)
    {
        var startedAt = _timeProvider.GetUtcNow();
        var scope = CreateScope(request, currentMarketData);
        PriorSessionWarmupResult prior;
        try
        {
            prior = await priorSessionProvider.WarmupAsync(
                request.Symbol,
                request.CurrentSessionId,
                currentEventTimeUtc,
                currentMarketData,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Terminal(
                scope,
                MultiSessionHistoricalReconstructionStatus.Cancelled,
                "A.2.6 structural warm-up was cancelled while A.2.5 D-1 evidence was resolving.",
                null,
                [],
                null,
                startedAt,
                _timeProvider.GetUtcNow());
        }

        if (prior.Outcome.Status != PriorSessionWarmupStatus.CompleteUsable
            || prior.Context.Completeness != PriorSessionContextStatus.Available)
        {
            return Terminal(
                scope,
                MapPriorStatus(prior.Outcome.Status),
                "A.2.6 requires complete D-1 evidence; the independent A.2.5 result did not provide it.",
                prior.Outcome.CalendarId,
                prior.Outcome.Scope.PriorSessionId is { } priorSessionId
                    ? [priorSessionId]
                    : [],
                null,
                startedAt,
                _timeProvider.GetUtcNow());
        }

        if (reconstructor is null || prior.ImmediatePriorStructuralEvidence is null)
        {
            return Terminal(
                scope,
                MultiSessionHistoricalReconstructionStatus.ReconstructionFailure,
                "A.2.5 produced usable D-1 context without the exact shared structural evidence required for A.2.6.",
                prior.Outcome.CalendarId,
                [prior.Outcome.Scope.PriorSessionId!],
                null,
                startedAt,
                _timeProvider.GetUtcNow());
        }

        MultiSessionHistoricalReconstructionResult reconstruction;
        try
        {
            using var lease = await concurrency.EnterAsync(cancellationToken);
            reconstruction = await reconstructor.ReconstructRemainingAsync(
                request.Symbol,
                request.CurrentSessionId,
                currentEventTimeUtc,
                prior.ImmediatePriorStructuralEvidence,
                cancellationToken,
                prior.Outcome.CalendarId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return TerminalWithImmediatePrior(
                scope,
                MultiSessionHistoricalReconstructionStatus.Cancelled,
                "A.2.6 structural warm-up was cancelled after D-1 evidence became available.",
                prior.Outcome.CalendarId,
                prior.ImmediatePriorStructuralEvidence,
                startedAt,
                _timeProvider.GetUtcNow());
        }
        catch (Exception exception) when (
            exception is ArgumentException or InvalidOperationException or InvalidDataException)
        {
            return TerminalWithImmediatePrior(
                scope,
                MultiSessionHistoricalReconstructionStatus.ReconstructionFailure,
                $"A.2.6 structural reconstruction failed ({exception.GetType().Name}).",
                prior.Outcome.CalendarId,
                prior.ImmediatePriorStructuralEvidence,
                startedAt,
                _timeProvider.GetUtcNow());
        }

        var completedAt = _timeProvider.GetUtcNow();
        var finalScope = scope with
        {
            HistoricalProvider = prior.ImmediatePriorStructuralEvidence.HistoricalProvider,
            HistoricalFeed = prior.ImmediatePriorStructuralEvidence.HistoricalFeed,
            HistoricalSourceKind = prior.ImmediatePriorStructuralEvidence.HistoricalSourceKind
        };
        return new MultiSessionStructuralWarmupResult(
            reconstruction.Assessment,
            new MultiSessionStructuralWarmupOutcome(
                finalScope,
                reconstruction.Status,
                reconstruction.Reason,
                reconstruction.CalendarId ?? prior.Outcome.CalendarId,
                reconstruction.Sessions.Select(item => item.SessionId).ToArray(),
                reconstruction.Accounting,
                startedAt,
                completedAt,
                reconstruction.Sessions
                    .Select(session =>
                    {
                        var progress = reconstruction.SessionProgress
                            .FirstOrDefault(item =>
                                item.SessionId.Equals(
                                    session.SessionId,
                                    StringComparison.Ordinal));
                        return StructuralContextReadModelFactory.ProjectSession(
                            session,
                            progress);
                    })
                    .ToArray(),
                reconstruction.Progress));
    }

    private static MultiSessionHistoricalReconstructionStatus MapPriorStatus(
        PriorSessionWarmupStatus status) =>
        status switch
        {
            PriorSessionWarmupStatus.Cancelled => MultiSessionHistoricalReconstructionStatus.Cancelled,
            PriorSessionWarmupStatus.AuthenticationFailure =>
                MultiSessionHistoricalReconstructionStatus.AuthenticationFailure,
            PriorSessionWarmupStatus.EntitlementFailure =>
                MultiSessionHistoricalReconstructionStatus.EntitlementFailure,
            PriorSessionWarmupStatus.LimitExceeded =>
                MultiSessionHistoricalReconstructionStatus.LimitExceeded,
            PriorSessionWarmupStatus.TimedOut => MultiSessionHistoricalReconstructionStatus.TimedOut,
            PriorSessionWarmupStatus.ProviderFailure =>
                MultiSessionHistoricalReconstructionStatus.ProviderFailure,
            PriorSessionWarmupStatus.ReconstructionFailure =>
                MultiSessionHistoricalReconstructionStatus.ReconstructionFailure,
            PriorSessionWarmupStatus.Invalid => MultiSessionHistoricalReconstructionStatus.Invalid,
            _ => MultiSessionHistoricalReconstructionStatus.Insufficient
        };

    private static IReadOnlyList<string> ReconstructionSessionIds(PriorSessionWarmupResult prior) =>
        prior.Outcome.Scope.PriorSessionId is { } sessionId ? [sessionId] : [];

    private static MultiSessionStructuralWarmupScope CreateScope(
        WarmupKey key,
        MarketDataCapabilities currentMarketData) =>
        new(
            key.Symbol,
            key.CurrentSessionId,
            currentMarketData.Provider,
            currentMarketData.Feed,
            currentMarketData.Provider.Equals("Alpaca", StringComparison.OrdinalIgnoreCase)
                ? "Alpaca"
                : "Unavailable",
            currentMarketData.Provider.Equals("Alpaca", StringComparison.OrdinalIgnoreCase)
                ? "sip"
                : "Unavailable",
            currentMarketData.Provider.Equals("Alpaca", StringComparison.OrdinalIgnoreCase)
                ? "historical-rest"
                : "Unavailable",
            MultiSessionStructuralEvaluator.DefinitionVersion,
            key.ScannerConfigurationVersion);

    private static MultiSessionStructuralWarmupResult Terminal(
        MultiSessionStructuralWarmupScope scope,
        MultiSessionHistoricalReconstructionStatus status,
        string reason,
        string? calendarId,
        IReadOnlyList<string> historicalSessionIds,
        MultiSessionHistoricalReconstructionAccounting? accounting,
        DateTimeOffset startedAtUtc,
        DateTimeOffset completedAtUtc,
        IReadOnlyList<MultiSessionHistoricalSessionProjection>? historicalSessions = null,
        MultiSessionHistoricalReconstructionProgress? progress = null) =>
        new(
            null,
            new MultiSessionStructuralWarmupOutcome(
                scope,
                status,
                reason,
                calendarId,
                historicalSessionIds,
                accounting,
                startedAtUtc,
                completedAtUtc,
                historicalSessions,
                progress));

    private static MultiSessionStructuralWarmupResult TerminalWithImmediatePrior(
        MultiSessionStructuralWarmupScope scope,
        MultiSessionHistoricalReconstructionStatus status,
        string reason,
        string? calendarId,
        ImmediatePriorStructuralEvidence? immediatePrior,
        DateTimeOffset startedAtUtc,
        DateTimeOffset completedAtUtc)
    {
        if (immediatePrior is null)
        {
            return Terminal(
                scope,
                status,
                reason,
                calendarId,
                [],
                null,
                startedAtUtc,
                completedAtUtc);
        }

        var summary = immediatePrior.ToSummary(scope.Symbol, previousSessionId: null);
        var progress = new MultiSessionHistoricalSessionProgress(
            "D-1",
            summary.SessionId,
            MultiSessionHistoricalReconstructionStage.Completed,
            MultiSessionHistoricalReconstructionStage.SessionCompactReduction,
            MultiSessionHistoricalReconstructionStatus.Available,
            null,
            immediatePrior.PagesRetrieved,
            immediatePrior.NormalizedRecordsProcessed,
            immediatePrior.DuplicateRecordsIgnored,
            summary.CompactPivots?.Pivots.Count ?? summary.ConfirmablePivots.Count,
            summary.CompactPivots?.EstimatedBytes ?? 0,
            null,
            true);
        var compactPivots = summary.CompactPivots?.Pivots.Count
            ?? summary.ConfirmablePivots.Count;
        var compactBytes = summary.CompactPivots?.EstimatedBytes ?? 0;
        var accounting = new MultiSessionHistoricalReconstructionAccounting(
            0,
            0,
            immediatePrior.PagesRetrieved,
            immediatePrior.NormalizedRecordsProcessed,
            immediatePrior.DuplicateRecordsIgnored,
            0,
            compactPivots,
            compactPivots,
            compactPivots,
            compactBytes,
            compactPivots + 6,
            1,
            [immediatePrior.NormalizedRecordsProcessed],
            [compactPivots],
            [compactBytes]);
        return Terminal(
            scope with
            {
                HistoricalProvider = immediatePrior.HistoricalProvider,
                HistoricalFeed = immediatePrior.HistoricalFeed,
                HistoricalSourceKind = immediatePrior.HistoricalSourceKind
            },
            status,
            reason,
            calendarId,
            [summary.SessionId],
            accounting,
            startedAtUtc,
            completedAtUtc,
            [
                StructuralContextReadModelFactory.ProjectSession(
                    summary,
                    progress)
            ],
            new MultiSessionHistoricalReconstructionProgress(
                MultiSessionHistoricalReconstructionStage.AwaitingSession,
                MultiSessionHistoricalReconstructionStage.SessionCompactReduction,
                "D-2",
                null,
                1,
                false,
                false,
                false,
                false));
    }

    private void CancelObsolete(WarmupKey active)
    {
        foreach (var entry in _scopeCancellations.Where(item =>
                     item.Key.Symbol.Equals(active.Symbol, StringComparison.OrdinalIgnoreCase)
                     && !item.Key.CurrentSessionId.Equals(
                         active.CurrentSessionId,
                         StringComparison.Ordinal)))
        {
            try
            {
                entry.Value.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private void PruneCompletedObsolete(string symbol)
    {
        if (!_activeSessions.TryGetValue(symbol, out var activeSession))
        {
            return;
        }

        foreach (var entry in _warmups
                     .Where(item => item.Key.Symbol.Equals(
                         symbol,
                         StringComparison.OrdinalIgnoreCase)
                         && !item.Key.CurrentSessionId.Equals(
                             activeSession,
                             StringComparison.Ordinal)
                         && item.Value.IsValueCreated
                         && item.Value.Value.IsCompleted))
        {
            _warmups.TryRemove(entry.Key, out _);
            if (_scopeCancellations.TryRemove(entry.Key, out var cancellation))
            {
                cancellation.Dispose();
            }
        }
    }

    public static MultiSessionStructuralWarmupOutcome Pending(
        string symbol,
        string currentSessionId,
        MarketDataCapabilities currentMarketData,
        ScannerConfiguration configuration,
        DateTimeOffset startedAtUtc) =>
        new(
            CreateScope(
                new WarmupKey(
                    symbol,
                    currentSessionId,
                    currentMarketData.Provider,
                    currentMarketData.Feed,
                    configuration.Version),
                currentMarketData),
            MultiSessionHistoricalReconstructionStatus.Pending,
            "A.2.6 structural warm-up is in progress independently of first eligible analysis.",
            null,
            [],
            null,
            startedAtUtc,
            startedAtUtc,
            [],
            new MultiSessionHistoricalReconstructionProgress(
                MultiSessionHistoricalReconstructionStage.Pending,
                null,
                null,
                null,
                0,
                false,
                false,
                false,
                false));

    private sealed record WarmupKey(
        string Symbol,
        string CurrentSessionId,
        string LiveProvider,
        string LiveFeed,
        string ScannerConfigurationVersion);
}
