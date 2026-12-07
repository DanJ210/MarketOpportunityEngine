using System.Net.Http;
using MarketOpportunity.Analytics;
using MarketOpportunity.Domain;

namespace MarketOpportunity.Application;

public enum MultiSessionHistoricalReconstructionStatus
{
    Pending,
    Available,
    Insufficient,
    Partial,
    Unavailable,
    Invalid,
    Cancelled,
    AuthenticationFailure,
    EntitlementFailure,
    LimitExceeded,
    TimedOut,
    ProviderFailure,
    ReconstructionFailure
}

public enum MultiSessionHistoricalReconstructionStage
{
    CalendarResolution,
    AwaitingSession,
    HistoricalRetrieval,
    SessionReconstruction,
    SessionCompactReduction,
    CrossSessionEvaluation,
    Completed
}

public sealed record MultiSessionHistoricalReconstructionProgress(
    MultiSessionHistoricalReconstructionStage CurrentStage,
    MultiSessionHistoricalReconstructionStage? LastCompletedStage,
    string? CurrentSessionId,
    int CompletedSessionCount,
    bool CrossSessionEvaluationStarted,
    bool AssessmentProduced,
    IReadOnlyList<MultiSessionHistoricalSessionReconstructionState> Sessions);

public sealed record MultiSessionHistoricalSessionReconstructionState(
    string SessionId,
    string Relationship,
    MultiSessionHistoricalReconstructionStage Stage,
    MultiSessionHistoricalReconstructionStatus? TerminalStatus,
    string? TerminalReason,
    int? PagesRetrieved,
    long? NormalizedRecordsProcessed,
    int? DuplicateRecordsIgnored,
    bool HasCompletedSummary,
    TimeSpan? Elapsed);

public sealed record MultiSessionHistoricalReconstructionOptions(
    int TimeoutSeconds = 120,
    int MaximumPagesPerSession = 100,
    int MaximumRecordsPerSession = 1_000_000,
    long MaximumPagesAcrossHorizon = 300,
    long MaximumRecordsAcrossHorizon = 3_000_000,
    int MaximumPivotsPerSession = 1_000_000)
{
    public TimeSpan Timeout => TimeSpan.FromSeconds(TimeoutSeconds);

    public void Validate()
    {
        if (TimeoutSeconds is < 1 or > 300
            || MaximumPagesPerSession < 1
            || MaximumRecordsPerSession < 1
            || MaximumPagesAcrossHorizon < 1
            || MaximumRecordsAcrossHorizon < 1
            || MaximumPivotsPerSession < 1)
        {
            throw new InvalidOperationException(
                "Multi-session historical reconstruction limits must be positive.");
        }
    }
}

public sealed record MultiSessionHistoricalReconstructionAccounting(
    int CalendarRequests,
    int HistoricalRequests,
    long PagesRetrieved,
    long NormalizedRecordsRetrieved,
    long DuplicateRecordsIgnored,
    int PeakRawSessionsRetained,
    long PivotsProduced,
    long CompactPivotRepresentationsRetained,
    long PeakPivotRepresentationsRetained,
    long CompactPivotEstimatedBytes,
    long PeakGlobalClusteringWorkingSet,
    int RawSessionsReleased,
    IReadOnlyList<long> NormalizedRecordsPerSession,
    IReadOnlyList<int> PivotsProducedPerSession,
    IReadOnlyList<long> CompactPivotBytesPerSession);

public sealed record MultiSessionHistoricalReconstructionResult(
    MultiSessionHistoricalReconstructionStatus Status,
    string Reason,
    string? CalendarId,
    IReadOnlyList<StructuralSessionSummary> Sessions,
    MultiSessionStructuralAssessment? Assessment,
    MultiSessionHistoricalReconstructionAccounting Accounting,
    MultiSessionHistoricalReconstructionProgress Progress);

public sealed class MultiSessionHistoricalReconstructor
{
    private readonly IMarketSessionCalendar _calendar;
    private readonly IHistoricalMarketDataSource _historicalSource;
    private readonly PriorSessionHistoricalReconstructor _sessionReconstructor;
    private readonly HistoricalReconstructionRequirements _requirements;
    private readonly ScannerConfiguration _configuration;
    private readonly MultiSessionHistoricalReconstructionOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly Func<
        StructuralAssessmentInput,
        ScannerConfiguration,
        CancellationToken,
        MultiSessionStructuralAssessment> _evaluate;

    public MultiSessionHistoricalReconstructor(
        IMarketSessionCalendar calendar,
        IHistoricalMarketDataSource historicalSource,
        PriorSessionHistoricalReconstructor sessionReconstructor,
        MultiSessionStructuralEvaluator structuralEvaluator,
        HistoricalReconstructionRequirements requirements,
        ScannerConfiguration configuration,
        MultiSessionHistoricalReconstructionOptions? options = null,
        TimeProvider? timeProvider = null,
        Func<
            StructuralAssessmentInput,
            ScannerConfiguration,
            CancellationToken,
            MultiSessionStructuralAssessment>? evaluate = null)
    {
        _calendar = calendar ?? throw new ArgumentNullException(nameof(calendar));
        _historicalSource = historicalSource ?? throw new ArgumentNullException(nameof(historicalSource));
        _sessionReconstructor = sessionReconstructor
            ?? throw new ArgumentNullException(nameof(sessionReconstructor));
        ArgumentNullException.ThrowIfNull(structuralEvaluator);
        _requirements = requirements ?? throw new ArgumentNullException(nameof(requirements));
        ArgumentException.ThrowIfNullOrWhiteSpace(_requirements.Provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(_requirements.Feed);
        ArgumentException.ThrowIfNullOrWhiteSpace(_requirements.SourceKind);
        if (_requirements.Provider.Equals("Alpaca", StringComparison.OrdinalIgnoreCase)
            && (!_requirements.Feed.Equals("sip", StringComparison.OrdinalIgnoreCase)
                || !_requirements.SourceKind.Equals("historical-rest", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException(
                "Alpaca multi-session history requires the approved SIP historical REST source.",
                nameof(requirements));
        }

        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _configuration.Validate();
        _options = options ?? new MultiSessionHistoricalReconstructionOptions();
        _options.Validate();
        _timeProvider = timeProvider ?? TimeProvider.System;
        _evaluate = evaluate ?? structuralEvaluator.Evaluate;
    }

    public async Task<MultiSessionHistoricalReconstructionResult> ReconstructAsync(
        string symbol,
        string currentSessionId,
        DateTimeOffset assessmentAsOfUtc,
        CancellationToken cancellationToken) =>
        await ReconstructCoreAsync(
            symbol,
            currentSessionId,
            assessmentAsOfUtc,
            immediatePrior: null,
            expectedCalendarId: null,
            cancellationToken);

    public async Task<MultiSessionHistoricalReconstructionResult> ReconstructRemainingAsync(
        string symbol,
        string currentSessionId,
        DateTimeOffset assessmentAsOfUtc,
        ImmediatePriorStructuralEvidence immediatePrior,
        CancellationToken cancellationToken,
        string? expectedCalendarId = null)
    {
        ArgumentNullException.ThrowIfNull(immediatePrior);
        return await ReconstructCoreAsync(
            symbol,
            currentSessionId,
            assessmentAsOfUtc,
            immediatePrior,
            expectedCalendarId,
            cancellationToken);
    }

    private async Task<MultiSessionHistoricalReconstructionResult> ReconstructCoreAsync(
        string symbol,
        string currentSessionId,
        DateTimeOffset assessmentAsOfUtc,
        ImmediatePriorStructuralEvidence? immediatePrior,
        string? expectedCalendarId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentSessionId);
        symbol = symbol.Trim().ToUpperInvariant();
        var accounting = new AccountingBuilder();
        var knownSessions = new List<MarketSessionDefinition>();
        var progress = new ReconstructionProgressBuilder(_timeProvider);
        StructuralSessionSummary[] summaries = [];
        string? calendarId = null;
        using var timeout = new CancellationTokenSource(_options.Timeout, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeout.Token);
        var firstCancellationCause = 0;
        using var timeoutRegistration = timeout.Token.Register(() =>
            Interlocked.CompareExchange(ref firstCancellationCause, 2, 0));
        using var callerRegistration = cancellationToken.Register(() =>
            Interlocked.CompareExchange(ref firstCancellationCause, 1, 0));

        try
        {
            progress.SetStage(MultiSessionHistoricalReconstructionStage.CalendarResolution);
            var seedSummary = immediatePrior is null
                ? null
                : CreateImmediatePriorSummary(symbol, currentSessionId, immediatePrior);
            if (immediatePrior is not null && seedSummary is not null)
            {
                accounting.AddSharedSession(immediatePrior, seedSummary);
            }
            var horizon = await ResolveHorizonAsync(
                symbol,
                currentSessionId,
                assessmentAsOfUtc,
                immediatePrior,
                expectedCalendarId,
                linked.Token,
                accounting,
                knownSessions);
            calendarId = horizon.CalendarId;
            if (horizon.Failure is { } calendarFailure)
            {
                var chronological = knownSessions.AsEnumerable().Reverse().ToArray();
                progress.InitializeSessions(chronological, immediatePrior?.Session.SessionId);
                summaries = CreateKnownSummaries(
                    symbol,
                    currentSessionId,
                    chronological,
                    immediatePrior);
                if (immediatePrior is not null)
                {
                    progress.CompletedSession(
                        CreateImmediatePriorSummary(symbol, currentSessionId, immediatePrior),
                        immediatePrior);
                    progress.SetStage(
                        MultiSessionHistoricalReconstructionStage.CalendarResolution);
                }
                return CreateResult(
                    symbol,
                    currentSessionId,
                    assessmentAsOfUtc,
                    summaries,
                    accounting,
                    calendarId,
                    calendarFailure.Status,
                    calendarFailure.Reason,
                    progress: progress);
            }

            var historicalSessions = horizon.SessionsNewestFirst
                .Reverse()
                .ToArray();
            progress.InitializeSessions(historicalSessions, immediatePrior?.Session.SessionId);
            var retrievedSessions = immediatePrior is null
                ? horizon.SessionsNewestFirst
                : horizon.SessionsNewestFirst
                    .Where(item => !item.SessionId.Equals(
                        immediatePrior.Session.SessionId,
                        StringComparison.Ordinal))
                    .ToArray();
            summaries = CreatePendingSummaries(historicalSessions);
            if (seedSummary is not null)
            {
                var seedIndex = Array.FindIndex(
                    historicalSessions,
                    item => item.SessionId.Equals(
                        seedSummary.SessionId,
                        StringComparison.Ordinal));
                if (seedIndex < 0)
                {
                    throw new InvalidOperationException(
                        "The supplied immediate-prior summary was not present in the resolved horizon.");
                }

                summaries[seedIndex] = seedSummary;
                progress.CompletedSession(seedSummary, immediatePrior);
            }

            foreach (var session in retrievedSessions)
            {
                linked.Token.ThrowIfCancellationRequested();
                progress.SetSessionStage(
                    session.SessionId,
                    MultiSessionHistoricalReconstructionStage.HistoricalRetrieval);
                var sessionResult = await ReadAndReduceSessionAsync(
                    symbol,
                    currentSessionId,
                    session,
                    accounting,
                    progress,
                    linked.Token);
                var summaryIndex = Array.FindIndex(
                    historicalSessions,
                    item => item.SessionId.Equals(session.SessionId, StringComparison.Ordinal));
                summaries[summaryIndex] = sessionResult.Summary with
                {
                    PreviousSessionId = summaryIndex == 0
                        ? null
                        : historicalSessions[summaryIndex - 1].SessionId
                };
                if (sessionResult.Failure is { } historyFailure)
                {
                    progress.FailedSession(
                        session.SessionId,
                        historyFailure.Status,
                        historyFailure.Reason);
                    return CreateResult(
                        symbol,
                        currentSessionId,
                        assessmentAsOfUtc,
                        summaries,
                        accounting,
                        calendarId,
                        historyFailure.Status,
                        historyFailure.Reason,
                        progress: progress);
                }
            }

            for (var index = 0; index < summaries.Length; index++)
            {
                summaries[index] = summaries[index] with
                {
                    PreviousSessionId = index == 0
                        ? null
                        : summaries[index - 1].SessionId
                };
            }

            linked.Token.ThrowIfCancellationRequested();
            progress.SetStage(
                MultiSessionHistoricalReconstructionStage.CrossSessionEvaluation);
            return CreateResult(
                symbol,
                currentSessionId,
                assessmentAsOfUtc,
                summaries,
                accounting,
                calendarId,
                cancellationToken: linked.Token,
                progress: progress);
        }
        catch (OperationCanceledException)
        {
            var timedOut = firstCancellationCause == 2
                || firstCancellationCause == 0
                    && !cancellationToken.IsCancellationRequested
                    && timeout.IsCancellationRequested;
            var status = timedOut
                ? MultiSessionHistoricalReconstructionStatus.TimedOut
                : MultiSessionHistoricalReconstructionStatus.Cancelled;
            var reason = timedOut
                ? $"Multi-session historical reconstruction timed out after {_options.TimeoutSeconds} seconds."
                : "Multi-session historical reconstruction was cancelled.";
            if (summaries.Length == 0 && knownSessions.Count > 0)
            {
                summaries = CreateKnownSummaries(
                    symbol,
                    currentSessionId,
                    knownSessions.AsEnumerable().Reverse().ToArray(),
                    immediatePrior);
                progress.InitializeSessions(
                    knownSessions.AsEnumerable().Reverse().ToArray(),
                    immediatePrior?.Session.SessionId);
                if (immediatePrior is not null)
                {
                    progress.CompletedSession(
                        CreateImmediatePriorSummary(symbol, currentSessionId, immediatePrior),
                        immediatePrior);
                    progress.SetStage(
                        MultiSessionHistoricalReconstructionStage.CalendarResolution);
                }
            }

            return CreateResult(
                symbol,
                currentSessionId,
                assessmentAsOfUtc,
                summaries,
                accounting,
                calendarId,
                status,
                reason,
                progress: progress);
        }
        catch (Exception exception) when (
            exception is ArgumentException or InvalidOperationException or InvalidDataException)
        {
            if (firstCancellationCause != 0
                || cancellationToken.IsCancellationRequested
                || timeout.IsCancellationRequested)
            {
                var timedOut = firstCancellationCause == 2
                    || firstCancellationCause == 0
                        && !cancellationToken.IsCancellationRequested
                        && timeout.IsCancellationRequested;
                return CreateResult(
                    symbol,
                    currentSessionId,
                    assessmentAsOfUtc,
                    summaries,
                    accounting,
                    calendarId,
                    timedOut
                        ? MultiSessionHistoricalReconstructionStatus.TimedOut
                        : MultiSessionHistoricalReconstructionStatus.Cancelled,
                    timedOut
                        ? $"Multi-session historical reconstruction timed out after {_options.TimeoutSeconds} seconds."
                        : "Multi-session historical reconstruction was cancelled.",
                    progress: progress);
            }

            return CreateResult(
                symbol,
                currentSessionId,
                assessmentAsOfUtc,
                summaries,
                accounting,
                calendarId,
                MultiSessionHistoricalReconstructionStatus.ReconstructionFailure,
                $"Multi-session structural reconstruction failed ({exception.GetType().Name}).",
                progress: progress);
        }
    }

    private async Task<CalendarHorizonResult> ResolveHorizonAsync(
        string symbol,
        string currentSessionId,
        DateTimeOffset assessmentAsOfUtc,
        ImmediatePriorStructuralEvidence? immediatePrior,
        string? expectedCalendarId,
        CancellationToken cancellationToken,
        AccountingBuilder accounting,
        ICollection<MarketSessionDefinition> observedSessions)
    {
        var sessionsNewestFirst = new List<MarketSessionDefinition>();
        var requestedCurrentSessionId = immediatePrior?.Session.SessionId ?? currentSessionId;
        var currentEventTimeUtc = immediatePrior?.Session.CloseAtUtc ?? assessmentAsOfUtc;
        MarketSessionDefinition? expectedCurrent = immediatePrior?.Session;
        string? resolvedCalendarId = null;
        if (immediatePrior is not null)
        {
            if (!immediatePrior.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase)
                || !immediatePrior.CurrentSessionId.Equals(
                    currentSessionId,
                    StringComparison.Ordinal)
                || immediatePrior.Session.OpenAtUtc >= immediatePrior.Session.CloseAtUtc
                || immediatePrior.Session.CloseAtUtc > assessmentAsOfUtc)
            {
                return new CalendarHorizonResult(
                    sessionsNewestFirst,
                    null,
                    new ReconstructionFailure(
                        MultiSessionHistoricalReconstructionStatus.Invalid,
                        "The shared immediate-prior evidence has invalid scope or event-time boundaries."));
            }

            sessionsNewestFirst.Add(immediatePrior.Session);
            observedSessions.Add(immediatePrior.Session);
        }

        var remainingSessionCount = _configuration.MultiSessionStructure.HistoricalSessionCount
            - sessionsNewestFirst.Count;
        for (var index = 0; index < remainingSessionCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            accounting.CalendarRequests++;
            MarketSessionCalendarResolution resolution;
            try
            {
                resolution = await _calendar.ResolvePreviousSessionAsync(
                    symbol,
                    requestedCurrentSessionId,
                    currentEventTimeUtc,
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return new CalendarHorizonResult(
                    sessionsNewestFirst,
                    resolvedCalendarId,
                    new ReconstructionFailure(
                        MultiSessionHistoricalReconstructionStatus.ProviderFailure,
                        $"Session-calendar resolution failed ({exception.GetType().Name})."));
            }
            catch (TimeoutException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return new CalendarHorizonResult(
                    sessionsNewestFirst,
                    resolvedCalendarId,
                    new ReconstructionFailure(
                        MultiSessionHistoricalReconstructionStatus.TimedOut,
                        "Session-calendar resolution timed out."));
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (resolution.Status != MarketSessionCalendarStatus.Success)
            {
                return new CalendarHorizonResult(
                    sessionsNewestFirst,
                    resolvedCalendarId ?? resolution.CalendarId,
                    new ReconstructionFailure(
                        MapCalendarStatus(resolution.Status),
                        resolution.Message ?? "The required preceding regular session could not be resolved."));
            }

            if (!string.IsNullOrWhiteSpace(expectedCalendarId)
                && !expectedCalendarId.Equals(
                    resolution.CalendarId,
                    StringComparison.Ordinal))
            {
                return new CalendarHorizonResult(
                    sessionsNewestFirst,
                    resolution.CalendarId,
                    new ReconstructionFailure(
                        MultiSessionHistoricalReconstructionStatus.Invalid,
                        "The remaining historical horizon uses a calendar incompatible with shared D-1 evidence."));
            }

            if (string.IsNullOrWhiteSpace(resolution.CalendarId)
                || (resolvedCalendarId is not null
                    && !resolvedCalendarId.Equals(resolution.CalendarId, StringComparison.Ordinal))
                || resolution.CurrentSession is not { } current
                || resolution.PreviousSession is not { } previous
                || !IsUsableCurrentSession(current, requestedCurrentSessionId, currentEventTimeUtc)
                || (expectedCurrent is not null && !SameSession(current, expectedCurrent))
                || !IsUsablePreviousSession(current, previous)
                || !HasCompatibleCalendarProvenance(current, previous))
            {
                return new CalendarHorizonResult(
                    sessionsNewestFirst,
                    resolvedCalendarId ?? resolution.CalendarId,
                    new ReconstructionFailure(
                        MultiSessionHistoricalReconstructionStatus.Invalid,
                        "The calendar returned an invalid, noncontiguous, or incompatible regular-session chain."));
            }

            resolvedCalendarId ??= resolution.CalendarId;
            sessionsNewestFirst.Add(previous);
            observedSessions.Add(previous);
            expectedCurrent = previous;
            requestedCurrentSessionId = previous.SessionId;
            currentEventTimeUtc = previous.CloseAtUtc;
        }

        return new CalendarHorizonResult(sessionsNewestFirst, resolvedCalendarId, null);
    }

    private static StructuralSessionSummary CreateImmediatePriorSummary(
        string symbol,
        string currentSessionId,
        ImmediatePriorStructuralEvidence evidence)
    {
        if (!evidence.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase)
            || !evidence.CurrentSessionId.Equals(currentSessionId, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "Immediate-prior structural evidence must match the requested current scope.",
                nameof(evidence));
        }

        return evidence.ToSummary(symbol, previousSessionId: null);
    }

    private StructuralSessionSummary[] CreateKnownSummaries(
        string symbol,
        string currentSessionId,
        IReadOnlyList<MarketSessionDefinition> sessionsChronological,
        ImmediatePriorStructuralEvidence? immediatePrior)
    {
        var summaries = CreatePendingSummaries(sessionsChronological);
        if (immediatePrior is not null)
        {
            var index = Array.FindIndex(
                summaries,
                item => item.SessionId.Equals(
                    immediatePrior.Session.SessionId,
                    StringComparison.Ordinal));
            if (index >= 0)
            {
                summaries[index] = CreateImmediatePriorSummary(
                    symbol,
                    currentSessionId,
                    immediatePrior);
                for (var current = 0; current < summaries.Length; current++)
                {
                    summaries[current] = summaries[current] with
                    {
                        PreviousSessionId = current == 0
                            ? null
                            : summaries[current - 1].SessionId
                    };
                }
            }
        }

        return summaries;
    }

    private async Task<SessionReductionResult> ReadAndReduceSessionAsync(
        string symbol,
        string currentSessionId,
        MarketSessionDefinition session,
        AccountingBuilder accounting,
        ReconstructionProgressBuilder progress,
        CancellationToken cancellationToken)
    {
        accounting.HistoricalRequests++;
        HistoricalMarketSessionData? historicalData;
        try
        {
            historicalData = await _historicalSource.ReadSessionAsync(
                symbol,
                session.ToMarketSession(),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return FailedSession(
                symbol,
                session,
                StructuralSessionCompleteness.Insufficient,
                MultiSessionHistoricalReconstructionStatus.ProviderFailure,
                $"Historical session retrieval failed ({exception.GetType().Name}).");
        }
        catch (TimeoutException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return FailedSession(
                symbol,
                session,
                StructuralSessionCompleteness.Insufficient,
                MultiSessionHistoricalReconstructionStatus.TimedOut,
                "Historical session retrieval timed out.");
        }

        if (historicalData is null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return FailedSession(
                symbol,
                session,
                StructuralSessionCompleteness.Insufficient,
                MultiSessionHistoricalReconstructionStatus.Unavailable,
                $"No historical data was returned for required session '{session.SessionId}'.");
        }

        progress.SetSessionStage(
            session.SessionId,
            MultiSessionHistoricalReconstructionStage.SessionReconstruction);
        accounting.RawSessionStarted();
        try
        {
            accounting.AddHistoricalData(historicalData);
            progress.RecordHistoricalData(session.SessionId, historicalData);
            cancellationToken.ThrowIfCancellationRequested();
            if (historicalData.Events is null
                || historicalData.Capabilities is null
                || historicalData.Provenance is null
                || string.IsNullOrWhiteSpace(historicalData.Source)
                || string.IsNullOrWhiteSpace(historicalData.Capabilities.Provider)
                || string.IsNullOrWhiteSpace(historicalData.Capabilities.Feed)
                || string.IsNullOrWhiteSpace(historicalData.Provenance.Provider)
                || string.IsNullOrWhiteSpace(historicalData.Provenance.Feed)
                || string.IsNullOrWhiteSpace(historicalData.Provenance.SourceKind)
                || historicalData.Provenance.PagesRetrieved < 0
                || historicalData.Provenance.DuplicateRecordsIgnored < 0)
            {
                return FailedSession(
                    symbol,
                    session,
                    StructuralSessionCompleteness.Invalid,
                    MultiSessionHistoricalReconstructionStatus.Invalid,
                    "Historical retrieval omitted required events or capability provenance.");
            }

            if (historicalData.Events.Count > _options.MaximumRecordsPerSession
                || (historicalData.Provenance?.PagesRetrieved ?? 0) > _options.MaximumPagesPerSession
                || accounting.NormalizedRecordsRetrieved > _options.MaximumRecordsAcrossHorizon
                || accounting.PagesRetrieved > _options.MaximumPagesAcrossHorizon)
            {
                return FailedSession(
                    symbol,
                    session,
                    historicalData.Events.Count == 0
                        ? StructuralSessionCompleteness.Insufficient
                        : StructuralSessionCompleteness.Partial,
                    MultiSessionHistoricalReconstructionStatus.LimitExceeded,
                    "The historical response exceeded an explicit per-session or whole-horizon resource limit.");
            }

            PriorSessionContext context;
            try
            {
                context = _sessionReconstructor.Reconstruct(
                    symbol,
                    currentSessionId,
                    session,
                    historicalData,
                    _requirements,
                    _configuration);
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception) when (
                exception is ArgumentException or InvalidOperationException or InvalidDataException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return FailedSession(
                    symbol,
                    session,
                    StructuralSessionCompleteness.Invalid,
                    MultiSessionHistoricalReconstructionStatus.ReconstructionFailure,
                    $"Historical session reconstruction failed ({exception.GetType().Name}).");
            }

            var status = MapContextStatus(context.Completeness);
            if (status != MultiSessionHistoricalReconstructionStatus.Available)
            {
                return FailedSession(
                    symbol,
                    session,
                    MapSessionCompleteness(context.Completeness),
                    MapRetrievalStatus(historicalData.RetrievalStatus, status),
                    context.CompletenessReason);
            }

            if (context.PriorSessionHigh is not { } high
                || context.PriorSessionLow is not { } low
                || FindExtremeTrade(historicalData.Events, symbol, session, high) is not { } highTrade
                || FindExtremeTrade(historicalData.Events, symbol, session, low) is not { } lowTrade)
            {
                return FailedSession(
                    symbol,
                    session,
                    StructuralSessionCompleteness.Invalid,
                    MultiSessionHistoricalReconstructionStatus.ReconstructionFailure,
                    "The complete reconstructed session is missing deterministic extrema provenance.");
            }

            if (context.SupportCandidates.Count + context.ResistanceCandidates.Count
                > _options.MaximumPivotsPerSession)
            {
                return FailedSession(
                    symbol,
                    session,
                    StructuralSessionCompleteness.Insufficient,
                    MultiSessionHistoricalReconstructionStatus.LimitExceeded,
                    "The reconstructed pivot summary exceeded its explicit per-session bound.");
            }

            progress.SetSessionStage(
                session.SessionId,
                MultiSessionHistoricalReconstructionStage.SessionCompactReduction);
            var compactPivots = ToCompactPivots(context);
            cancellationToken.ThrowIfCancellationRequested();
            accounting.AddCompactPivots(compactPivots);
            var summary = new StructuralSessionSummary(
                symbol,
                session.SessionId,
                null,
                session.OpenAtUtc,
                session.CloseAtUtc,
                StructuralSessionCompleteness.Available,
                historicalData.DeclaresCompleteCoverage,
                historicalData.HasKnownGaps,
                high,
                low,
                MarketEventIdentity.Create(highTrade),
                MarketEventIdentity.Create(lowTrade),
                highTrade.EventTimeUtc,
                lowTrade.EventTimeUtc,
                session.CloseAtUtc,
                historicalData.Capabilities.Provider,
                historicalData.Capabilities.Feed,
                historicalData.Source,
                [],
                compactPivots);
            progress.CompletedSession(summary, historicalData);
            return new SessionReductionResult(summary, null);
        }
        finally
        {
            accounting.RawSessionFinished();
        }
    }

    private SessionReductionResult FailedSession(
        string symbol,
        MarketSessionDefinition session,
        StructuralSessionCompleteness completeness,
        MultiSessionHistoricalReconstructionStatus status,
        string reason) =>
        new(
            new StructuralSessionSummary(
                symbol,
                session.SessionId,
                null,
                session.OpenAtUtc,
                session.CloseAtUtc,
                completeness,
                false,
                false,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                _requirements.Provider,
                _requirements.Feed,
                _requirements.SourceKind,
                []),
            new ReconstructionFailure(status, reason));

    private MultiSessionHistoricalReconstructionResult CreateResult(
        string symbol,
        string currentSessionId,
        DateTimeOffset assessmentAsOfUtc,
        IReadOnlyList<StructuralSessionSummary> summaries,
        AccountingBuilder accounting,
        string? calendarId,
        MultiSessionHistoricalReconstructionStatus? terminalStatus = null,
        string? terminalReason = null,
        CancellationToken cancellationToken = default,
        ReconstructionProgressBuilder? progress = null)
    {
        if (terminalStatus is { } terminal && terminalReason is not null)
        {
            progress?.Terminate(terminal, terminalReason);
        }
        var normalizedSummaries = summaries
            .Select(item => item.Symbol.Length == 0 ? item with { Symbol = symbol } : item)
            .ToArray();
        MultiSessionStructuralAssessment? assessment = null;
        if (normalizedSummaries.Length > 0
            && (terminalStatus is null
                || normalizedSummaries.Any(item =>
                    item.Completeness != StructuralSessionCompleteness.Available)))
        {
            if (terminalStatus is null)
            {
                progress?.SetStage(
                    MultiSessionHistoricalReconstructionStage.CrossSessionEvaluation);
            }
            else
            {
                progress?.CrossSessionEvaluationStarted();
            }
            assessment = _evaluate(
                new StructuralAssessmentInput(
                    symbol,
                    currentSessionId,
                    normalizedSummaries[^1].SessionId,
                    assessmentAsOfUtc,
                    normalizedSummaries),
                _configuration,
                cancellationToken);
            if (terminalStatus is null)
            {
                    cancellationToken.ThrowIfCancellationRequested();
            }
            if (terminalStatus is null)
            {
                progress?.AssessmentCompleted(assessment);
            }
            else
            {
                progress?.AssessmentProduced();
            }
        }
        var status = terminalStatus
            ?? (assessment is null
                ? MultiSessionHistoricalReconstructionStatus.Insufficient
                : MapAssessmentStatus(assessment.Completeness.Status));
        return new MultiSessionHistoricalReconstructionResult(
            status,
            terminalReason ?? assessment?.Completeness.Reason ?? "The required prior sessions could not be resolved.",
            calendarId,
            normalizedSummaries,
            assessment,
            accounting.Build(),
            progress?.Build()
                ?? new MultiSessionHistoricalReconstructionProgress(
                    terminalStatus is null
                        ? MultiSessionHistoricalReconstructionStage.Completed
                        : MultiSessionHistoricalReconstructionStage.AwaitingSession,
                    null,
                    null,
                    normalizedSummaries.Count(item =>
                        item.Completeness == StructuralSessionCompleteness.Available),
                    assessment is not null,
                    assessment is not null,
                    []));
    }

    private StructuralSessionSummary[] CreatePendingSummaries(
        IReadOnlyList<MarketSessionDefinition> sessionsChronological)
    {
        var summaries = new StructuralSessionSummary[sessionsChronological.Count];
        for (var index = 0; index < sessionsChronological.Count; index++)
        {
            var session = sessionsChronological[index];
            summaries[index] = new StructuralSessionSummary(
                string.Empty,
                session.SessionId,
                index == 0 ? null : sessionsChronological[index - 1].SessionId,
                session.OpenAtUtc,
                session.CloseAtUtc,
                StructuralSessionCompleteness.Insufficient,
                false,
                false,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                _requirements.Provider,
                _requirements.Feed,
                _requirements.SourceKind,
                []);
        }

        return summaries;
    }

    private bool IsUsableCurrentSession(
        MarketSessionDefinition session,
        string requestedSessionId,
        DateTimeOffset eventTimeUtc) =>
        session.SessionId.Equals(requestedSessionId, StringComparison.Ordinal)
        && session.Validity == MarketSessionValidity.Valid
        && session.SessionType == MarketSessionType.Regular
        && session.OpenAtUtc < session.CloseAtUtc
        && eventTimeUtc >= session.OpenAtUtc
        && eventTimeUtc <= session.CloseAtUtc;

    private bool IsUsablePreviousSession(
        MarketSessionDefinition current,
        MarketSessionDefinition previous) =>
        previous.Validity == MarketSessionValidity.Valid
        && previous.SessionType == MarketSessionType.Regular
        && previous.OpenAtUtc < previous.CloseAtUtc
        && previous.TradingDate < current.TradingDate
        && previous.CloseAtUtc <= current.OpenAtUtc;

    private bool HasCompatibleCalendarProvenance(
        MarketSessionDefinition current,
        MarketSessionDefinition previous) =>
        current.Provider.Equals(_requirements.Provider, StringComparison.OrdinalIgnoreCase)
        && previous.Provider.Equals(_requirements.Provider, StringComparison.OrdinalIgnoreCase)
        && current.SourceKind.Equals(previous.SourceKind, StringComparison.Ordinal)
        && current.CalendarVersion.Equals(previous.CalendarVersion, StringComparison.Ordinal);

    private static bool SameSession(
        MarketSessionDefinition actual,
        MarketSessionDefinition expected) =>
        actual.SessionId.Equals(expected.SessionId, StringComparison.Ordinal)
        && actual.TradingDate == expected.TradingDate
        && actual.OpenAtUtc.ToUniversalTime() == expected.OpenAtUtc.ToUniversalTime()
        && actual.CloseAtUtc.ToUniversalTime() == expected.CloseAtUtc.ToUniversalTime()
        && actual.Provider.Equals(expected.Provider, StringComparison.Ordinal)
        && actual.SourceKind.Equals(expected.SourceKind, StringComparison.Ordinal)
        && actual.CalendarVersion.Equals(expected.CalendarVersion, StringComparison.Ordinal)
        && actual.SessionType == expected.SessionType
        && actual.Validity == expected.Validity;

    private static TradeEvent? FindExtremeTrade(
        IReadOnlyList<MarketEvent> events,
        string symbol,
        MarketSessionDefinition session,
        decimal price)
    {
        TradeEvent? best = null;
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

            if (best is null || CompareCanonicalTrades(trade, best) < 0)
            {
                best = trade;
            }
        }

        return best;
    }

    private static int CompareCanonicalTrades(TradeEvent left, TradeEvent right)
    {
        var comparison = left.EventTimeUtc.CompareTo(right.EventTimeUtc);
        if (comparison != 0)
        {
            return comparison;
        }

        comparison = string.Compare(left.Provider, right.Provider, StringComparison.Ordinal);
        if (comparison != 0)
        {
            return comparison;
        }

        comparison = string.Compare(left.SequenceId, right.SequenceId, StringComparison.Ordinal);
        return comparison != 0
            ? comparison
            : string.Compare(
                MarketEventIdentity.Create(left),
                MarketEventIdentity.Create(right),
                StringComparison.Ordinal);
    }

    private static CompactStructuralPivotSet ToCompactPivots(PriorSessionContext context)
    {
        var ordered = context.SupportCandidates
            .Select(item => (Candidate: item, Role: StructuralRole.Support))
            .Concat(context.ResistanceCandidates.Select(item =>
                (Candidate: item, Role: StructuralRole.Resistance)))
            .OrderBy(item => item.Candidate.EventTimeUtc)
            .ThenBy(item => item.Candidate.SourceSwingId)
            .ToArray();
        var pivots = new CompactStructuralPivotCandidate[ordered.Length];
        var featureVersions = new List<string>();
        var algorithmVersions = new List<string>();
        for (var index = 0; index < ordered.Length; index++)
        {
            var item = ordered[index];
            var featureVersionIndex = featureVersions.FindIndex(version =>
                version.Equals(item.Candidate.FeatureSetVersion, StringComparison.Ordinal));
            if (featureVersionIndex < 0)
            {
                featureVersionIndex = featureVersions.Count;
                featureVersions.Add(item.Candidate.FeatureSetVersion);
            }

            var algorithmVersionIndex = algorithmVersions.FindIndex(version =>
                version.Equals(
                    FeatureCalculator.SwingAlgorithmVersion,
                    StringComparison.Ordinal));
            if (algorithmVersionIndex < 0)
            {
                algorithmVersionIndex = algorithmVersions.Count;
                algorithmVersions.Add(FeatureCalculator.SwingAlgorithmVersion);
            }

            pivots[index] = new CompactStructuralPivotCandidate(
                item.Candidate.SourceSwingId,
                item.Role,
                item.Candidate.Price,
                item.Candidate.EventTimeUtc,
                item.Candidate.ConfirmedAtEventTimeUtc,
                item.Candidate.OriginEventIdentity,
                item.Candidate.ConfirmationEventIdentity,
                featureVersionIndex,
                algorithmVersionIndex);
        }

        return new CompactStructuralPivotSet(
            pivots,
            featureVersions.ToArray(),
            algorithmVersions.ToArray());
    }

    private static StructuralSessionCompleteness MapSessionCompleteness(
        PriorSessionContextStatus completeness) =>
        completeness switch
        {
            PriorSessionContextStatus.Available => StructuralSessionCompleteness.Available,
            PriorSessionContextStatus.Partial => StructuralSessionCompleteness.Partial,
            PriorSessionContextStatus.Invalid => StructuralSessionCompleteness.Invalid,
            _ => StructuralSessionCompleteness.Insufficient
        };

    private static MultiSessionHistoricalReconstructionStatus MapContextStatus(
        PriorSessionContextStatus completeness) =>
        completeness switch
        {
            PriorSessionContextStatus.Available => MultiSessionHistoricalReconstructionStatus.Available,
            PriorSessionContextStatus.Partial => MultiSessionHistoricalReconstructionStatus.Partial,
            PriorSessionContextStatus.Invalid => MultiSessionHistoricalReconstructionStatus.Invalid,
            _ => MultiSessionHistoricalReconstructionStatus.Unavailable
        };

    private static MultiSessionHistoricalReconstructionStatus MapRetrievalStatus(
        HistoricalRetrievalStatus retrievalStatus,
        MultiSessionHistoricalReconstructionStatus contextStatus) =>
        retrievalStatus switch
        {
            HistoricalRetrievalStatus.Cancelled => MultiSessionHistoricalReconstructionStatus.Cancelled,
            HistoricalRetrievalStatus.AuthenticationFailure => MultiSessionHistoricalReconstructionStatus.AuthenticationFailure,
            HistoricalRetrievalStatus.EntitlementFailure => MultiSessionHistoricalReconstructionStatus.EntitlementFailure,
            HistoricalRetrievalStatus.LimitExceeded => MultiSessionHistoricalReconstructionStatus.LimitExceeded,
            HistoricalRetrievalStatus.ProviderFailure => MultiSessionHistoricalReconstructionStatus.ProviderFailure,
            HistoricalRetrievalStatus.MalformedResponse => MultiSessionHistoricalReconstructionStatus.Invalid,
            _ => contextStatus
        };

    private static MultiSessionHistoricalReconstructionStatus MapCalendarStatus(
        MarketSessionCalendarStatus status) =>
        status switch
        {
            MarketSessionCalendarStatus.NoPreviousSession => MultiSessionHistoricalReconstructionStatus.Insufficient,
            MarketSessionCalendarStatus.InvalidReference or MarketSessionCalendarStatus.MalformedResponse =>
                MultiSessionHistoricalReconstructionStatus.Invalid,
            MarketSessionCalendarStatus.Cancelled => MultiSessionHistoricalReconstructionStatus.Cancelled,
            MarketSessionCalendarStatus.AuthenticationFailure =>
                MultiSessionHistoricalReconstructionStatus.AuthenticationFailure,
            MarketSessionCalendarStatus.EntitlementFailure =>
                MultiSessionHistoricalReconstructionStatus.EntitlementFailure,
            MarketSessionCalendarStatus.LimitExceeded => MultiSessionHistoricalReconstructionStatus.LimitExceeded,
            _ => MultiSessionHistoricalReconstructionStatus.ProviderFailure
        };

    private static MultiSessionHistoricalReconstructionStatus MapAssessmentStatus(
        StructuralAssessmentCompleteness completeness) =>
        completeness switch
        {
            StructuralAssessmentCompleteness.Available => MultiSessionHistoricalReconstructionStatus.Available,
            StructuralAssessmentCompleteness.Partial => MultiSessionHistoricalReconstructionStatus.Partial,
            StructuralAssessmentCompleteness.Invalid => MultiSessionHistoricalReconstructionStatus.Invalid,
            _ => MultiSessionHistoricalReconstructionStatus.Insufficient
        };

    private sealed record CalendarHorizonResult(
        IReadOnlyList<MarketSessionDefinition> SessionsNewestFirst,
        string? CalendarId,
        ReconstructionFailure? Failure);

    private sealed record SessionReductionResult(
        StructuralSessionSummary Summary,
        ReconstructionFailure? Failure);

    private sealed record ReconstructionFailure(
        MultiSessionHistoricalReconstructionStatus Status,
        string Reason);

    private sealed class ReconstructionProgressBuilder(TimeProvider timeProvider)
    {
        private readonly List<SessionProgress> _sessions = [];
        private MultiSessionHistoricalReconstructionStage _currentStage =
            MultiSessionHistoricalReconstructionStage.CalendarResolution;
        private MultiSessionHistoricalReconstructionStage? _lastCompletedStage;
        private string? _currentSessionId;
        private bool _crossSessionEvaluationStarted;
        private bool _assessmentProduced;

        public void InitializeSessions(
            IReadOnlyList<MarketSessionDefinition> sessionsChronological,
            string? immediatePriorSessionId)
        {
            if (_sessions.Count != 0)
            {
                return;
            }

            for (var index = 0; index < sessionsChronological.Count; index++)
            {
                _sessions.Add(new SessionProgress(
                    sessionsChronological[index].SessionId,
                    $"D-{sessionsChronological.Count - index}"));
            }

            _lastCompletedStage =
                MultiSessionHistoricalReconstructionStage.CalendarResolution;
            if (immediatePriorSessionId is not null)
            {
                _currentSessionId = immediatePriorSessionId;
            }
        }

        public void SetStage(MultiSessionHistoricalReconstructionStage stage)
        {
            _currentStage = stage;
            if (stage == MultiSessionHistoricalReconstructionStage.CrossSessionEvaluation)
            {
                _crossSessionEvaluationStarted = true;
                _currentSessionId = null;
            }
        }

        public void SetSessionStage(
            string sessionId,
            MultiSessionHistoricalReconstructionStage stage)
        {
            _currentStage = stage;
            _currentSessionId = sessionId;
            Find(sessionId).SetStage(stage, timeProvider.GetUtcNow());
        }

        public void RecordHistoricalData(
            string sessionId,
            HistoricalMarketSessionData historicalData)
        {
            Find(sessionId).RecordHistoricalData(historicalData);
        }

        public void CompletedSession(
            StructuralSessionSummary summary,
            HistoricalMarketSessionData? historicalData = null)
        {
            Find(summary.SessionId).Complete(
                timeProvider.GetUtcNow(),
                historicalData);
            _lastCompletedStage =
                MultiSessionHistoricalReconstructionStage.SessionCompactReduction;
            _currentStage = MultiSessionHistoricalReconstructionStage.AwaitingSession;
            _currentSessionId = null;
        }

        public void CompletedSession(
            StructuralSessionSummary summary,
            ImmediatePriorStructuralEvidence? evidence)
        {
            var state = Find(summary.SessionId);
            state.Complete(timeProvider.GetUtcNow());
            if (evidence is not null)
            {
                state.PagesRetrieved = evidence.PagesRetrieved;
                state.NormalizedRecordsProcessed = evidence.NormalizedRecordsProcessed;
                state.DuplicateRecordsIgnored = evidence.DuplicateRecordsIgnored;
            }

            _lastCompletedStage =
                MultiSessionHistoricalReconstructionStage.SessionCompactReduction;
            _currentStage = MultiSessionHistoricalReconstructionStage.AwaitingSession;
            _currentSessionId = null;
        }

        public void FailedSession(
            string sessionId,
            MultiSessionHistoricalReconstructionStatus status,
            string reason) =>
            Find(sessionId).Fail(status, reason, timeProvider.GetUtcNow());

        public void AssessmentCompleted(MultiSessionStructuralAssessment assessment)
        {
            ArgumentNullException.ThrowIfNull(assessment);
            _assessmentProduced = true;
            _lastCompletedStage =
                MultiSessionHistoricalReconstructionStage.CrossSessionEvaluation;
            _currentStage = MultiSessionHistoricalReconstructionStage.Completed;
            _currentSessionId = null;
        }

        public void AssessmentProduced() =>
            _assessmentProduced = true;

        public void CrossSessionEvaluationStarted() =>
            _crossSessionEvaluationStarted = true;

        public void Terminate(
            MultiSessionHistoricalReconstructionStatus status,
            string reason)
        {
            if (_currentSessionId is not null)
            {
                Find(_currentSessionId).Fail(status, reason, timeProvider.GetUtcNow());
            }
        }

        public MultiSessionHistoricalReconstructionProgress Build() =>
            new(
                _currentStage,
                _lastCompletedStage,
                _currentSessionId,
                _sessions.Count(item => item.HasCompletedSummary),
                _crossSessionEvaluationStarted,
                _assessmentProduced,
                _sessions.Select(item => item.Build()).ToArray());

        private SessionProgress Find(string sessionId) =>
            _sessions.Single(item =>
                item.SessionId.Equals(sessionId, StringComparison.Ordinal));

        private sealed class SessionProgress(string sessionId, string relationship)
        {
            private DateTimeOffset? _startedAtUtc;
            private TimeSpan? _elapsed;

            public string SessionId { get; } = sessionId;
            public MultiSessionHistoricalReconstructionStage Stage { get; private set; } =
                MultiSessionHistoricalReconstructionStage.AwaitingSession;
            public MultiSessionHistoricalReconstructionStatus? TerminalStatus { get; private set; }
            public string? TerminalReason { get; private set; }
            public int? PagesRetrieved { get; set; }
            public long? NormalizedRecordsProcessed { get; set; }
            public int? DuplicateRecordsIgnored { get; set; }
            public bool HasCompletedSummary { get; private set; }

            public void SetStage(
                MultiSessionHistoricalReconstructionStage stage,
                DateTimeOffset nowUtc)
            {
                Stage = stage;
                _startedAtUtc ??= nowUtc;
            }

            public void RecordHistoricalData(HistoricalMarketSessionData historicalData)
            {
                var pagesRetrieved = historicalData.Provenance?.PagesRetrieved;
                var duplicateRecordsIgnored =
                    historicalData.Provenance?.DuplicateRecordsIgnored;
                PagesRetrieved = pagesRetrieved >= 0 ? pagesRetrieved : null;
                NormalizedRecordsProcessed = historicalData.Events?.Count;
                DuplicateRecordsIgnored = duplicateRecordsIgnored >= 0
                    ? duplicateRecordsIgnored
                    : null;
            }

            public void Complete(
                DateTimeOffset nowUtc,
                HistoricalMarketSessionData? historicalData = null)
            {
                if (historicalData is not null)
                {
                    RecordHistoricalData(historicalData);
                }

                Stage = MultiSessionHistoricalReconstructionStage.Completed;
                HasCompletedSummary = true;
                TerminalStatus = null;
                TerminalReason = null;
                if (_startedAtUtc is { } startedAtUtc)
                {
                    _elapsed = nowUtc - startedAtUtc;
                }
            }

            public void Fail(
                MultiSessionHistoricalReconstructionStatus status,
                string reason,
                DateTimeOffset nowUtc)
            {
                if (!HasCompletedSummary)
                {
                    TerminalStatus = status;
                    TerminalReason = reason;
                }

                if (_startedAtUtc is { } startedAtUtc && _elapsed is null)
                {
                    _elapsed = nowUtc - startedAtUtc;
                }
            }

            public MultiSessionHistoricalSessionReconstructionState Build() =>
                new(
                    SessionId,
                    relationship,
                    Stage,
                    TerminalStatus,
                    TerminalReason,
                    PagesRetrieved,
                    NormalizedRecordsProcessed,
                    DuplicateRecordsIgnored,
                    HasCompletedSummary,
                    _elapsed);
        }
    }

    private sealed class AccountingBuilder
    {
        private int _activeRawSessions;
        private readonly List<long> _normalizedRecordsPerSession = [];
        private readonly List<int> _pivotsProducedPerSession = [];
        private readonly List<long> _compactPivotBytesPerSession = [];

        public int CalendarRequests { get; set; }
        public int HistoricalRequests { get; set; }
        public long PagesRetrieved { get; private set; }
        public long NormalizedRecordsRetrieved { get; private set; }
        public long DuplicateRecordsIgnored { get; private set; }
        public int PeakRawSessionsRetained { get; private set; }
        public long PivotsProduced { get; private set; }
        public long CompactPivotRepresentationsRetained { get; private set; }
        public long PeakPivotRepresentationsRetained { get; private set; }
        public long CompactPivotEstimatedBytes { get; private set; }
        public long PeakGlobalClusteringWorkingSet { get; private set; }
        public int RawSessionsReleased { get; private set; }

        public void RawSessionStarted()
        {
            _activeRawSessions++;
            PeakRawSessionsRetained = Math.Max(PeakRawSessionsRetained, _activeRawSessions);
        }

        public void RawSessionFinished()
        {
            _activeRawSessions--;
            RawSessionsReleased++;
        }

        public void AddHistoricalData(HistoricalMarketSessionData historicalData)
        {
            PagesRetrieved += Math.Max(0, historicalData.Provenance?.PagesRetrieved ?? 0);
            NormalizedRecordsRetrieved += historicalData.Events?.Count ?? 0;
            DuplicateRecordsIgnored += Math.Max(
                0,
                historicalData.Provenance?.DuplicateRecordsIgnored ?? 0);
            _normalizedRecordsPerSession.Add(historicalData.Events?.Count ?? 0);
        }

        public void AddSharedSession(
            ImmediatePriorStructuralEvidence evidence,
            StructuralSessionSummary summary)
        {
            PagesRetrieved += Math.Max(0, evidence.PagesRetrieved);
            NormalizedRecordsRetrieved += Math.Max(0, evidence.NormalizedRecordsProcessed);
            DuplicateRecordsIgnored += Math.Max(0, evidence.DuplicateRecordsIgnored);
            _normalizedRecordsPerSession.Add(
                Math.Max(0, evidence.NormalizedRecordsProcessed));
            RawSessionsReleased++;
            if (summary.CompactPivots is not null)
            {
                AddCompactPivots(summary.CompactPivots);
            }
        }

        public void AddCompactPivots(CompactStructuralPivotSet pivots)
        {
            PivotsProduced += pivots.Pivots.Count;
            _pivotsProducedPerSession.Add(pivots.Pivots.Count);
            CompactPivotRepresentationsRetained += pivots.Pivots.Count;
            PeakPivotRepresentationsRetained = Math.Max(
                PeakPivotRepresentationsRetained,
                CompactPivotRepresentationsRetained);
            CompactPivotEstimatedBytes += pivots.EstimatedBytes;
            _compactPivotBytesPerSession.Add(pivots.EstimatedBytes);
            PeakGlobalClusteringWorkingSet = Math.Max(
                PeakGlobalClusteringWorkingSet,
                CompactPivotRepresentationsRetained + 6);
        }

        public MultiSessionHistoricalReconstructionAccounting Build() =>
            new(
                CalendarRequests,
                HistoricalRequests,
                PagesRetrieved,
                NormalizedRecordsRetrieved,
                DuplicateRecordsIgnored,
                PeakRawSessionsRetained,
                PivotsProduced,
                CompactPivotRepresentationsRetained,
                PeakPivotRepresentationsRetained,
                CompactPivotEstimatedBytes,
                PeakGlobalClusteringWorkingSet,
                RawSessionsReleased,
                _normalizedRecordsPerSession.ToArray(),
                _pivotsProducedPerSession.ToArray(),
                _compactPivotBytesPerSession.ToArray());
    }
}
