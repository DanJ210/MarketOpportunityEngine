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
    Pending,
    CalendarResolution,
    AwaitingSession,
    HistoricalRetrieval,
    SessionReconstruction,
    SessionCompactReduction,
    CrossSessionEvaluation,
    Persistence,
    Completed
}

public sealed record MultiSessionHistoricalReconstructionProgress(
    MultiSessionHistoricalReconstructionStage CurrentStage,
    MultiSessionHistoricalReconstructionStage? LastCompletedStage,
    string? CurrentSessionRelationship,
    string? CurrentSessionId,
    int CompletedSessionCount,
    bool CrossSessionEvaluationStarted,
    bool AssessmentProduced,
    bool PersistenceStarted,
    bool PersistenceCompleted,
    string? PersistenceFailureCode = null);

public sealed record MultiSessionHistoricalSessionProgress(
    string Relationship,
    string SessionId,
    MultiSessionHistoricalReconstructionStage Stage,
    MultiSessionHistoricalReconstructionStage? LastCompletedStage,
    MultiSessionHistoricalReconstructionStatus TerminalStatus,
    string? TerminalReason,
    int? PagesProcessed,
    long? RecordsProcessed,
    int? DuplicateRecordsIgnored,
    int? PivotsProduced,
    long? CompactPivotEstimatedBytes,
    double? ElapsedMilliseconds,
    bool CompletedSummaryExists);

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
    MultiSessionHistoricalReconstructionProgress Progress,
    IReadOnlyList<MultiSessionHistoricalSessionProgress> SessionProgress);

public sealed class MultiSessionHistoricalReconstructor
{
    private readonly IMarketSessionCalendar _calendar;
    private readonly IHistoricalMarketDataSource _historicalSource;
    private readonly PriorSessionHistoricalReconstructor _sessionReconstructor;
    private readonly MultiSessionStructuralEvaluator _structuralEvaluator;
    private readonly HistoricalReconstructionRequirements _requirements;
    private readonly ScannerConfiguration _configuration;
    private readonly MultiSessionHistoricalReconstructionOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly Func<
        StructuralAssessmentInput,
        ScannerConfiguration,
        CancellationToken,
        MultiSessionStructuralAssessment>? _evaluate;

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
        _structuralEvaluator = structuralEvaluator
            ?? throw new ArgumentNullException(nameof(structuralEvaluator));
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
        _evaluate = evaluate;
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
        var accounting = new AccountingBuilder(_timeProvider);
        var knownSessions = new List<MarketSessionDefinition>();
        var scope = new ReconstructionScopeState();
        string? calendarId = null;
        using var timeout = new CancellationTokenSource(_options.Timeout, _timeProvider);
        var terminalCause = 0;
        using var callerCancellationRegistration = cancellationToken.Register(
            () => Interlocked.CompareExchange(ref terminalCause, 1, 0));
        using var timeoutRegistration = timeout.Token.Register(
            () => Interlocked.CompareExchange(ref terminalCause, 2, 0));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeout.Token);

        try
        {
            var seedSummary = immediatePrior is null
                ? null
                : CreateImmediatePriorSummary(symbol, currentSessionId, immediatePrior);
            if (immediatePrior is not null && seedSummary is not null)
            {
                accounting.AddSharedSession(immediatePrior, seedSummary);
            }
            scope.SetStage(MultiSessionHistoricalReconstructionStage.CalendarResolution);
            var horizon = await ResolveHorizonAsync(
                symbol,
                currentSessionId,
                assessmentAsOfUtc,
                immediatePrior,
                expectedCalendarId,
                linked.Token,
                accounting);
            calendarId = horizon.CalendarId;
            knownSessions.AddRange(horizon.SessionsNewestFirst);
            if (horizon.Failure is { } calendarFailure)
            {
                return CreateResult(
                    symbol,
                    currentSessionId,
                    assessmentAsOfUtc,
                    CreateKnownSummaries(
                        symbol,
                        currentSessionId,
                        knownSessions.AsEnumerable().Reverse().ToArray(),
                        immediatePrior),
                    accounting,
                    calendarId,
                    calendarFailure.Status,
                    calendarFailure.Reason,
                    scope);
            }
            scope.CompleteStage(MultiSessionHistoricalReconstructionStage.CalendarResolution);

            var historicalSessions = horizon.SessionsNewestFirst
                .Reverse()
                .ToArray();
            var retrievedSessions = immediatePrior is null
                ? horizon.SessionsNewestFirst
                : horizon.SessionsNewestFirst
                    .Where(item => !item.SessionId.Equals(
                        immediatePrior.Session.SessionId,
                        StringComparison.Ordinal))
                    .ToArray();
            var summaries = CreatePendingSummaries(historicalSessions);
            scope.SetSummaries(summaries);
            for (var index = 0; index < historicalSessions.Length; index++)
            {
                accounting.AddResolvedSession(
                    historicalSessions[index],
                    SessionRelationship(index, historicalSessions.Length));
            }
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
                scope.SessionCompleted(seedSummary);
                accounting.CompleteSession(seedSummary);
            }

            foreach (var session in retrievedSessions)
            {
                linked.Token.ThrowIfCancellationRequested();
                scope.SetStage(
                    MultiSessionHistoricalReconstructionStage.AwaitingSession,
                    session);
                scope.SetSummaries(summaries);
                var sessionResult = await ReadAndReduceSessionAsync(
                    symbol,
                    currentSessionId,
                    session,
                    accounting,
                    scope,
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
                scope.SetSummaries(summaries);
                scope.SessionCompleted(summaries[summaryIndex]);
                accounting.CompleteSession(summaries[summaryIndex]);
                if (sessionResult.Failure is { } historyFailure)
                {
                    scope.SessionFailed(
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
                        scope);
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

            scope.SetStage(MultiSessionHistoricalReconstructionStage.CrossSessionEvaluation);
            scope.CrossSessionEvaluationStarted = true;
            linked.Token.ThrowIfCancellationRequested();
            var result = CreateResult(
                symbol,
                currentSessionId,
                assessmentAsOfUtc,
                summaries,
                accounting,
                calendarId,
                scope: scope,
                cancellationToken: linked.Token,
                resultStage: MultiSessionHistoricalReconstructionStage.Completed);
            scope.SetStage(MultiSessionHistoricalReconstructionStage.Completed);
            return result with
            {
                Progress = result.Progress with
                {
                    CurrentStage = MultiSessionHistoricalReconstructionStage.Completed,
                    LastCompletedStage =
                        MultiSessionHistoricalReconstructionStage.CrossSessionEvaluation
                }
            };
        }
        catch (OperationCanceledException)
        {
            var timedOut = Volatile.Read(ref terminalCause) == 2
                || (Volatile.Read(ref terminalCause) == 0
                    && timeout.IsCancellationRequested
                    && !cancellationToken.IsCancellationRequested);
            var status = timedOut
                ? MultiSessionHistoricalReconstructionStatus.TimedOut
                : MultiSessionHistoricalReconstructionStatus.Cancelled;
            var reason = timedOut
                ? $"Multi-session historical reconstruction timed out after {_options.TimeoutSeconds} seconds."
                : "Multi-session historical reconstruction was cancelled.";
            var summaries = scope.Summaries
                ?? (knownSessions.Count > 0
                    ? CreateKnownSummaries(
                        symbol,
                        currentSessionId,
                        knownSessions.AsEnumerable().Reverse().ToArray(),
                        immediatePrior)
                    : []);
            scope.SetSummaries(summaries);
            if (scope.CurrentSessionId is { } activeSessionId)
            {
                scope.SessionFailed(activeSessionId, status, reason);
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
                scope,
                evaluateAssessment: false);
        }
        catch (Exception exception) when (
            exception is ArgumentException or InvalidOperationException or InvalidDataException)
        {
            var reason =
                $"Multi-session historical reconstruction failed during {scope.CurrentStage}.";
            var summaries = scope.Summaries ?? [];
            scope.SetSummaries(summaries);
            if (scope.CurrentSessionId is { } activeSessionId)
            {
                scope.SessionFailed(
                    activeSessionId,
                    MultiSessionHistoricalReconstructionStatus.ReconstructionFailure,
                    $"{reason} ({exception.GetType().Name})");
            }

            return CreateResult(
                symbol,
                currentSessionId,
                assessmentAsOfUtc,
                summaries,
                accounting,
                calendarId,
                MultiSessionHistoricalReconstructionStatus.ReconstructionFailure,
                $"{reason} ({exception.GetType().Name})",
                scope,
                evaluateAssessment: false);
        }
    }

    private async Task<CalendarHorizonResult> ResolveHorizonAsync(
        string symbol,
        string currentSessionId,
        DateTimeOffset assessmentAsOfUtc,
        ImmediatePriorStructuralEvidence? immediatePrior,
        string? expectedCalendarId,
        CancellationToken cancellationToken,
        AccountingBuilder accounting)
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
                return new CalendarHorizonResult(
                    sessionsNewestFirst,
                    resolvedCalendarId,
                    new ReconstructionFailure(
                        MultiSessionHistoricalReconstructionStatus.ProviderFailure,
                        $"Session-calendar resolution failed ({exception.GetType().Name})."));
            }
            catch (TimeoutException)
            {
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
        ReconstructionScopeState scope,
        CancellationToken cancellationToken)
    {
        scope.SetStage(
            MultiSessionHistoricalReconstructionStage.HistoricalRetrieval,
            session);
        accounting.SessionStarted(session);
        accounting.HistoricalRequests++;
        HistoricalMarketSessionData? historicalData;
        try
        {
            historicalData = await _historicalSource.ReadSessionAsync(
                symbol,
                session.ToMarketSession(),
                cancellationToken);
                scope.CompleteStage(
                    MultiSessionHistoricalReconstructionStage.HistoricalRetrieval,
                    session.SessionId);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            return FailedSession(
                symbol,
                session,
                StructuralSessionCompleteness.Insufficient,
                MultiSessionHistoricalReconstructionStatus.ProviderFailure,
                $"Historical session retrieval failed ({exception.GetType().Name}).");
        }
        catch (TimeoutException)
        {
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

        accounting.RawSessionStarted();
        try
        {
            accounting.AddHistoricalData(session, historicalData);
            cancellationToken.ThrowIfCancellationRequested();
            scope.SetStage(
                MultiSessionHistoricalReconstructionStage.SessionReconstruction,
                session);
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
            scope.CompleteStage(
                    MultiSessionHistoricalReconstructionStage.SessionReconstruction,
                    session.SessionId);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception) when (
                exception is ArgumentException or InvalidOperationException or InvalidDataException)
            {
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

            scope.SetStage(
                MultiSessionHistoricalReconstructionStage.SessionCompactReduction,
                session);
            var compactPivots = ToCompactPivots(context);
            accounting.AddCompactPivots(session, compactPivots);
            scope.CompleteStage(
                MultiSessionHistoricalReconstructionStage.SessionCompactReduction,
                session.SessionId);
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
        ReconstructionScopeState? scope = null,
        CancellationToken cancellationToken = default,
        bool evaluateAssessment = true,
        MultiSessionHistoricalReconstructionStage? resultStage = null)
    {
        var normalizedSummaries = summaries
            .Select(item => item.Symbol.Length == 0 ? item with { Symbol = symbol } : item)
            .ToArray();
        var assessment = !evaluateAssessment || normalizedSummaries.Length == 0
            ? null
            : (_evaluate?.Invoke(
                new StructuralAssessmentInput(
                    symbol,
                    currentSessionId,
                    normalizedSummaries[^1].SessionId,
                    assessmentAsOfUtc,
                    normalizedSummaries),
                _configuration,
                cancellationToken)
            ?? _structuralEvaluator.Evaluate(
                new StructuralAssessmentInput(
                    symbol,
                    currentSessionId,
                    normalizedSummaries[^1].SessionId,
                    assessmentAsOfUtc,
                    normalizedSummaries),
                _configuration,
                cancellationToken));
        var status = terminalStatus
            ?? (assessment is null
                ? MultiSessionHistoricalReconstructionStatus.Insufficient
                : MapAssessmentStatus(assessment.Completeness.Status));
        if (assessment is not null)
        {
            scope?.AssessmentProduced();
        }
        var completedCount = normalizedSummaries.Count(IsCompletedSummary);
        var progress = scope?.ToProgress(
                completedCount,
                resultStage)
            ?? new MultiSessionHistoricalReconstructionProgress(
                resultStage ?? MultiSessionHistoricalReconstructionStage.Completed,
                assessment is null
                    ? null
                    : MultiSessionHistoricalReconstructionStage.CrossSessionEvaluation,
                null,
                null,
                completedCount,
                assessment is not null,
                assessment is not null,
                false,
                false);
        return new MultiSessionHistoricalReconstructionResult(
            status,
            terminalReason ?? assessment?.Completeness.Reason ?? "The required prior sessions could not be resolved.",
            calendarId,
            normalizedSummaries,
            assessment,
            accounting.Build(),
            progress,
            accounting.BuildSessionProgress(
                normalizedSummaries,
                status,
                terminalReason ?? assessment?.Completeness.Reason,
                scope));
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

    private sealed class ReconstructionScopeState
    {
        private readonly Dictionary<string, (
            MultiSessionHistoricalReconstructionStatus Status,
            string Reason)> _sessionFailures = new(StringComparer.Ordinal);
        private readonly Dictionary<string, MultiSessionHistoricalReconstructionStage?>
            _lastCompletedBySession = new(StringComparer.Ordinal);

        public IReadOnlyList<StructuralSessionSummary>? Summaries { get; private set; }
        public MultiSessionHistoricalReconstructionStage CurrentStage { get; private set; }
            = MultiSessionHistoricalReconstructionStage.Pending;
        public MultiSessionHistoricalReconstructionStage? LastCompletedStage { get; private set; }
        public string? CurrentSessionId { get; private set; }
        public int CompletedSessionCountOverride { get; private set; }
        public bool CrossSessionEvaluationStarted { get; set; }
        public bool AssessmentWasProduced { get; private set; }

        public void SetSummaries(IReadOnlyList<StructuralSessionSummary> summaries) =>
            Summaries = summaries.ToArray();

        public void SetStage(
            MultiSessionHistoricalReconstructionStage stage,
            MarketSessionDefinition? session = null)
        {
            CurrentStage = stage;
            CurrentSessionId = session?.SessionId;
        }

        public void CompleteStage(
            MultiSessionHistoricalReconstructionStage stage,
            string? sessionId = null)
        {
            LastCompletedStage = stage;
            if (sessionId is not null)
            {
                _lastCompletedBySession[sessionId] = stage;
            }
        }

        public void SessionCompleted(StructuralSessionSummary summary)
        {
            if (IsCompletedSummary(summary))
            {
                _lastCompletedBySession[summary.SessionId] =
                    MultiSessionHistoricalReconstructionStage.SessionCompactReduction;
            }
        }

        public void SessionFailed(
            string sessionId,
            MultiSessionHistoricalReconstructionStatus status,
            string reason)
        {
            _sessionFailures[sessionId] = (status, reason);
            _lastCompletedBySession[sessionId] = LastCompletedStage;
        }

        public void AssessmentProduced()
        {
            CrossSessionEvaluationStarted = true;
            AssessmentWasProduced = true;
            CompleteStage(MultiSessionHistoricalReconstructionStage.CrossSessionEvaluation);
        }

        public bool TryGetFailure(
            string sessionId,
            out (MultiSessionHistoricalReconstructionStatus Status, string Reason) failure) =>
            _sessionFailures.TryGetValue(sessionId, out failure);

        public MultiSessionHistoricalReconstructionStage? LastCompletedFor(string sessionId) =>
            _lastCompletedBySession.TryGetValue(sessionId, out var stage)
                ? stage
                : null;

        public MultiSessionHistoricalReconstructionProgress ToProgress(
            int completedSessionCount,
            MultiSessionHistoricalReconstructionStage? resultStage = null)
        {
            CompletedSessionCountOverride = completedSessionCount;
            return new MultiSessionHistoricalReconstructionProgress(
                resultStage ?? CurrentStage,
                LastCompletedStage,
                RelationshipFor(
                    CurrentSessionId,
                    Summaries),
                CurrentSessionId,
                completedSessionCount,
                CrossSessionEvaluationStarted,
                AssessmentWasProduced,
                false,
                false);
        }
    }

    private sealed class AccountingBuilder(TimeProvider timeProvider)
    {
        private int _activeRawSessions;
        private readonly List<long> _normalizedRecordsPerSession = [];
        private readonly List<int> _pivotsProducedPerSession = [];
        private readonly List<long> _compactPivotBytesPerSession = [];
        private readonly Dictionary<string, SessionAccounting> _sessionAccounting =
            new(StringComparer.Ordinal);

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

        public void SessionStarted(MarketSessionDefinition session)
        {
            GetOrCreateSession(session.SessionId).StartedAt =
                timeProvider.GetTimestamp();
        }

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

        public void AddResolvedSession(
            MarketSessionDefinition session,
            string relationship)
        {
            if (!_sessionAccounting.ContainsKey(session.SessionId))
            {
                _sessionAccounting.Add(
                    session.SessionId,
                    new SessionAccounting(relationship, session.SessionId));
            }
        }

        public void AddHistoricalData(
            MarketSessionDefinition session,
            HistoricalMarketSessionData historicalData)
        {
            PagesRetrieved += Math.Max(0, historicalData.Provenance?.PagesRetrieved ?? 0);
            NormalizedRecordsRetrieved += historicalData.Events?.Count ?? 0;
            DuplicateRecordsIgnored += Math.Max(
                0,
                historicalData.Provenance?.DuplicateRecordsIgnored ?? 0);
            _normalizedRecordsPerSession.Add(historicalData.Events?.Count ?? 0);
            var sessionAccounting = GetOrCreateSession(session.SessionId);
            sessionAccounting.PagesProcessed =
                Math.Max(0, historicalData.Provenance?.PagesRetrieved ?? 0);
            sessionAccounting.RecordsProcessed =
                historicalData.Events?.Count ?? 0;
            sessionAccounting.DuplicateRecordsIgnored =
                Math.Max(0, historicalData.Provenance?.DuplicateRecordsIgnored ?? 0);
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
                AddCompactPivots(evidence.Session, summary.CompactPivots);
            }
            var sessionAccounting = GetOrCreateSession(evidence.Session.SessionId);
            sessionAccounting.Relationship = "D-1";
            sessionAccounting.PagesProcessed = evidence.PagesRetrieved;
            sessionAccounting.RecordsProcessed =
                evidence.NormalizedRecordsProcessed;
            sessionAccounting.DuplicateRecordsIgnored =
                evidence.DuplicateRecordsIgnored;
        }

        public void AddCompactPivots(
            MarketSessionDefinition session,
            CompactStructuralPivotSet pivots)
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
            var sessionAccounting = GetOrCreateSession(session.SessionId);
            sessionAccounting.PivotsProduced = pivots.Pivots.Count;
            sessionAccounting.CompactPivotEstimatedBytes = pivots.EstimatedBytes;
        }

        public void CompleteSession(StructuralSessionSummary summary)
        {
            var sessionAccounting = GetOrCreateSession(summary.SessionId);
            if (summary.Completeness == StructuralSessionCompleteness.Available)
            {
                sessionAccounting.Completed = true;
            }

            if (sessionAccounting.StartedAt is { } started)
            {
                sessionAccounting.ElapsedMilliseconds =
                    timeProvider.GetElapsedTime(started).TotalMilliseconds;
            }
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

        public IReadOnlyList<MultiSessionHistoricalSessionProgress> BuildSessionProgress(
            IReadOnlyList<StructuralSessionSummary> summaries,
            MultiSessionHistoricalReconstructionStatus overallStatus,
            string? overallReason,
            ReconstructionScopeState? scope)
        {
            var total = summaries.Count;
            return summaries
                .Select((summary, index) =>
                {
                    var completed = IsCompletedSummary(summary);
                    var current = summary.SessionId.Equals(
                        scope?.CurrentSessionId,
                        StringComparison.Ordinal);
                    var sessionAccounting = GetOrCreateSession(summary.SessionId);
                    sessionAccounting.Relationship =
                        string.IsNullOrWhiteSpace(sessionAccounting.Relationship)
                            ? SessionRelationship(index, total)
                            : sessionAccounting.Relationship;
                    var failure = default((
                        MultiSessionHistoricalReconstructionStatus Status,
                        string Reason));
                    var hasFailure = scope?.TryGetFailure(summary.SessionId, out failure) == true;
                    var status = completed
                        ? MultiSessionHistoricalReconstructionStatus.Available
                        : hasFailure
                            ? failure.Status
                            : current
                                ? overallStatus
                                : MultiSessionHistoricalReconstructionStatus.Pending;
                    var reason = completed
                        ? null
                        : hasFailure
                            ? failure.Reason
                            : current
                                ? overallReason
                                : null;
                    var stage = completed
                        ? MultiSessionHistoricalReconstructionStage.Completed
                        : current
                            ? scope?.CurrentStage
                                ?? MultiSessionHistoricalReconstructionStage.AwaitingSession
                            : MultiSessionHistoricalReconstructionStage.AwaitingSession;
                    return new MultiSessionHistoricalSessionProgress(
                        sessionAccounting.Relationship,
                        summary.SessionId,
                        stage,
                        scope?.LastCompletedFor(summary.SessionId),
                        status,
                        reason,
                        sessionAccounting.PagesProcessed,
                        sessionAccounting.RecordsProcessed,
                        sessionAccounting.DuplicateRecordsIgnored,
                        sessionAccounting.PivotsProduced,
                        sessionAccounting.CompactPivotEstimatedBytes,
                        sessionAccounting.ElapsedMilliseconds,
                        completed);
                })
                .ToArray();
        }

        private SessionAccounting GetOrCreateSession(string sessionId)
        {
            if (!_sessionAccounting.TryGetValue(sessionId, out var accounting))
            {
                accounting = new SessionAccounting(string.Empty, sessionId);
                _sessionAccounting.Add(sessionId, accounting);
            }

            return accounting;
        }

        private sealed class SessionAccounting(string relationship, string sessionId)
        {
            public string Relationship { get; set; } = relationship;
            public string SessionId { get; } = sessionId;
            public int? PagesProcessed { get; set; }
            public long? RecordsProcessed { get; set; }
            public int? DuplicateRecordsIgnored { get; set; }
            public int? PivotsProduced { get; set; }
            public long? CompactPivotEstimatedBytes { get; set; }
            public long? StartedAt { get; set; }
            public double? ElapsedMilliseconds { get; set; }
            public bool Completed { get; set; }
        }
    }

    private static bool IsCompletedSummary(StructuralSessionSummary summary) =>
        summary.Completeness == StructuralSessionCompleteness.Available
        && summary.DeclaresCompleteCoverage
        && !summary.HasKnownGaps
        && summary.High is not null
        && summary.Low is not null
        && summary.EvidenceKnownAtUtc is not null;

    private static string? RelationshipFor(
        string? sessionId,
        IReadOnlyList<StructuralSessionSummary>? summaries)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || summaries is null)
        {
            return null;
        }

        var index = summaries
            .Select((summary, position) => (summary.SessionId, position))
            .FirstOrDefault(item => item.SessionId.Equals(sessionId, StringComparison.Ordinal));
        return index.SessionId is null
            ? null
            : SessionRelationship(index.position, summaries.Count);
    }

    private static string SessionRelationship(int chronologicalIndex, int total) =>
        $"D-{Math.Max(1, total - chronologicalIndex)}";
}
