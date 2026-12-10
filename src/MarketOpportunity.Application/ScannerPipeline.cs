using System.Threading.Channels;
using System.Text;
using System.Text.Json;
using MarketOpportunity.Analytics;
using MarketOpportunity.Domain;

namespace MarketOpportunity.Application;

public interface IMarketDataSource
{
    MarketDataCapabilities Capabilities => MarketDataCapabilities.Unknown;

    IAsyncEnumerable<MarketEvent> ReadEventsAsync(CancellationToken cancellationToken);
}

public interface ILiveMarketDataSource : IMarketDataSource
{
}

public interface IReconnectableMarketDataSource : ILiveMarketDataSource
{
}

public sealed record LiveMarketDataRecoveryOptions(int ReconnectDelayMilliseconds = 5_000)
{
    public void Validate()
    {
        if (ReconnectDelayMilliseconds is < 10 or > 300_000)
        {
            throw new InvalidOperationException(
                "MarketData:Recovery:ReconnectDelayMilliseconds must be between 10 and 300000.");
        }
    }

    public TimeSpan ReconnectDelay => TimeSpan.FromMilliseconds(ReconnectDelayMilliseconds);
}

public interface IScannerStore
{
    Task PersistRunAsync(
        ScannerConfiguration configuration,
        IReadOnlyCollection<MarketEvent> marketEvents,
        FeatureSnapshot featureSnapshot,
        Opportunity opportunity,
        TradePlan tradePlan,
        CancellationToken cancellationToken);
}

public interface IMarketSituationStore
{
    Task PersistAsync(
        MarketSituationAssessment assessment,
        CancellationToken cancellationToken);

    Task PersistAsync(
        MarketSituationEvaluation evaluation,
        CancellationToken cancellationToken) =>
        PersistAsync(evaluation.ProjectLegacy(), cancellationToken);

    async Task<MarketSituationPersistenceMetrics?> PersistWithMetricsAsync(
        MarketSituationEvaluation evaluation,
        CancellationToken cancellationToken)
    {
        await PersistAsync(evaluation, cancellationToken);
        return null;
    }
}

public interface IMarketSituationPersistenceDispatcher
{
    Task EnqueueAsync(MarketSituationEvaluation evaluation, CancellationToken cancellationToken);
    Task CompleteAsync(CancellationToken cancellationToken);
}

public sealed record MarketSituationPersistenceMetrics(
    bool CandidateSetCreated,
    bool CandidateSourcesCreated,
    bool AssessmentCreated,
    int CandidateCount,
    int MemberBatchCount,
    int CompactAssessmentBytes,
    int MembersInserted);

public sealed class ScannerPersistenceException(
    string message,
    Exception innerException)
    : Exception(message, innerException);

public sealed record ScannerStatus(
    MarketDataHealthStatus FeedStatus,
    string Source,
    int EventsProcessed,
    DateTimeOffset? LatestEventTimeUtc,
    string? Message,
    DateTimeOffset? LatestReceivedTimeUtc = null,
    TimeSpan? ReceiveAge = null,
    MarketDataCapabilities? Capabilities = null,
    bool HasUnresolvedDataGap = false);

public sealed record ScannerAnalysisResult(
    FeatureSnapshot Features,
    Opportunity Opportunity,
    PublicationDecision Publication,
    TradePlan TradePlan,
    PriorSessionContextView? PriorSessionContext = null,
    PreTradeReadinessProjection? Readiness = null,
    MarketSituationReadModel? MarketSituation = null,
    IReadOnlyList<MarketReactionReadModel>? MarketReactions = null,
    PriorSessionWarmupOutcome? PriorSessionWarmup = null);

public sealed record OpportunityPublicationReadModel(
    Opportunity Opportunity,
    PublicationDecision Publication,
    TradePlan TradePlan,
    PreTradeReadinessReadModel? Readiness = null,
    MarketSituationReadModel? MarketSituation = null,
    IReadOnlyList<MarketReactionReadModel>? MarketReactions = null,
    PriorSessionWarmupOutcome? PriorSessionWarmup = null,
    StructuralContextSummaryReadModel? StructuralContext = null);

public sealed record PriorSessionContextReadModel(
    PriorSessionContext? Context,
    decimal? CurrentReferencePrice,
    PriceDistance? DistanceToPriorHigh,
    PriceDistance? DistanceToPriorLow,
    PriceDistance? DistanceToObservedHigh,
    PriceDistance? DistanceToObservedLow,
    PriceDistance? DistanceToLatestSwingHigh,
    PriceDistance? DistanceToLatestSwingLow,
    StructuralLevelCandidate? NearestSupport,
    PriceDistance? DistanceToNearestSupport,
    StructuralLevelCandidate? NearestResistance,
    PriceDistance? DistanceToNearestResistance,
    PriorSessionWarmupOutcome Warmup)
{
    public static PriorSessionContextReadModel From(
        PriorSessionContextView? view,
        PriorSessionWarmupOutcome warmup) =>
        new(
            view?.Context,
            view?.CurrentReferencePrice,
            view?.DistanceToPriorHigh,
            view?.DistanceToPriorLow,
            view?.DistanceToObservedHigh,
            view?.DistanceToObservedLow,
            view?.DistanceToLatestSwingHigh,
            view?.DistanceToLatestSwingLow,
            view?.NearestSupport,
            view?.DistanceToNearestSupport,
            view?.NearestResistance,
            view?.DistanceToNearestResistance,
            warmup);
}

public sealed record ScannerReadModel(
    ScannerStatus Status,
    IReadOnlyList<ScannerAnalysisResult> Results,
    IReadOnlyList<PriorSessionWarmupOutcome>? PriorSessionWarmups = null,
    IReadOnlyList<MultiSessionStructuralWarmupResult>? MultiSessionStructures = null)
{
    public IReadOnlyList<PriorSessionWarmupOutcome> Warmups =>
        PriorSessionWarmups ?? [];
    public IReadOnlyList<MultiSessionStructuralWarmupResult> StructuralContexts =>
        MultiSessionStructures ?? [];
}

public interface IOpportunityPublicationGate
{
    PublicationDecision Evaluate(
        Opportunity opportunity,
        MarketDataHealthStatus health,
        DateTimeOffset nowUtc,
        bool hasUnresolvedDataGap = false);
}

public sealed class OpportunityPublicationGate : IOpportunityPublicationGate
{
    public PublicationDecision Evaluate(
        Opportunity opportunity,
        MarketDataHealthStatus health,
        DateTimeOffset nowUtc,
        bool hasUnresolvedDataGap = false)
    {
        ArgumentNullException.ThrowIfNull(opportunity);
        var evaluatedAtUtc = nowUtc.ToUniversalTime();
        if (evaluatedAtUtc >= opportunity.ValidUntilUtc)
        {
            return new PublicationDecision(
                OpportunityLifecycleState.Expired,
                "OpportunityExpired",
                "The opportunity validity period has elapsed.",
                evaluatedAtUtc);
        }

        if (hasUnresolvedDataGap)
        {
            return new PublicationDecision(
                OpportunityLifecycleState.Suspended,
                "MarketDataGapUnresolved",
                "A market-data gap remains unresolved; publication is suspended.",
                evaluatedAtUtc);
        }

        var healthVeto = health switch
        {
            MarketDataHealthStatus.Stale => ("MarketDataStale", "Market data is stale; publication is suspended."),
            MarketDataHealthStatus.Offline => ("MarketDataOffline", "The market-data source is offline; publication is suspended."),
            MarketDataHealthStatus.Error => ("MarketDataError", "The market-data source reported an error; publication is suspended."),
            MarketDataHealthStatus.Connecting => ("MarketDataConnecting", "The market-data source is connecting; publication is suspended."),
            _ => ((string Code, string Reason)?)null
        };
        if (healthVeto is { } veto)
        {
            return new PublicationDecision(
                OpportunityLifecycleState.Suspended,
                veto.Code,
                veto.Reason,
                evaluatedAtUtc);
        }

        if (opportunity.Classification == OpportunityClassification.AvoidNoTrade)
        {
            return new PublicationDecision(
                OpportunityLifecycleState.NotQualified,
                "SetupNotQualified",
                "The setup detector classified this candidate as Avoid / No Trade.",
                evaluatedAtUtc);
        }

        return new PublicationDecision(
            OpportunityLifecycleState.Active,
            "PublicationAllowed",
            "Market data is healthy and the candidate remains within its validity period.",
            evaluatedAtUtc);
    }
}

public sealed class ScannerState(
    IOpportunityPublicationGate? publicationGate = null,
    TimeProvider? timeProvider = null,
    ScannerConfiguration? configuration = null)
{
    private readonly object _sync = new();
    private readonly IOpportunityPublicationGate _publicationGate =
        publicationGate ?? new OpportunityPublicationGate();
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly ScannerConfiguration? _configuration = configuration;
    private readonly PreTradeReadinessEvaluator _readinessEvaluator = new();
    private IReadOnlyList<ScannerAnalysisResult> _results = [];
    private readonly Dictionary<string, PriorSessionWarmupOutcome> _warmups = new(
        StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MultiSessionStructuralWarmupResult> _multiSessionStructures =
        new(StringComparer.OrdinalIgnoreCase);
    private ScannerStatus _status = new(
        MarketDataHealthStatus.Connecting,
        "Unknown",
        0,
        null,
        null,
        Capabilities: MarketDataCapabilities.Unknown);

    public event Action? Changed;

    public ScannerReadModel Read()
    {
        lock (_sync)
        {
            return new ScannerReadModel(
                _status,
                _results,
                _warmups.Values
                    .OrderBy(item => item.Scope.Symbol, StringComparer.Ordinal)
                    .ToArray(),
                _multiSessionStructures.Values
                    .OrderBy(item => item.Outcome.Scope.Symbol, StringComparer.Ordinal)
                    .ToArray());
        }
    }

    public void SetResults(
        ScannerStatus status,
        IReadOnlyList<ScannerAnalysisResult> results,
        DateTimeOffset? evaluationTimeUtc = null)
    {
        var evaluatedAt = evaluationTimeUtc
            ?? (status.FeedStatus == MarketDataHealthStatus.Recorded
                ? results.Select(result => result.Opportunity.AsOfUtc).DefaultIfEmpty(DateTimeOffset.UnixEpoch).Max()
                : _timeProvider.GetUtcNow());
        lock (_sync)
        {
            _status = status;
            _results = ApplyPublication(status, results, evaluatedAt);
        }

        Changed?.Invoke();
    }

    public void SetStatus(ScannerStatus status, DateTimeOffset? evaluationTimeUtc = null)
    {
        lock (_sync)
        {
            _status = status;
            _results = ApplyPublication(
                status,
                _results,
                evaluationTimeUtc ?? _timeProvider.GetUtcNow());
        }

        Changed?.Invoke();
    }

    public void BeginPriorSessionWarmup(PriorSessionWarmupOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (outcome.Status != PriorSessionWarmupStatus.Pending)
        {
            throw new ArgumentException(
                "Only a pending warm-up can activate a symbol/session scope.",
                nameof(outcome));
        }

        lock (_sync)
        {
            _warmups[outcome.Scope.Symbol] = outcome;
        }

        Changed?.Invoke();
    }

    public void CompletePriorSessionWarmup(PriorSessionWarmupOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        lock (_sync)
        {
            if (_warmups.TryGetValue(outcome.Scope.Symbol, out var active)
                && !active.Scope.CurrentSessionId.Equals(
                    outcome.Scope.CurrentSessionId, StringComparison.Ordinal))
            {
                return;
            }

            _warmups[outcome.Scope.Symbol] = outcome;
        }

        Changed?.Invoke();
    }

    public void BeginMultiSessionStructuralWarmup(MultiSessionStructuralWarmupOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (outcome.Status != MultiSessionHistoricalReconstructionStatus.Pending)
        {
            throw new ArgumentException(
                "Only a pending A.2.6 warm-up can activate a symbol/session scope.",
                nameof(outcome));
        }

        lock (_sync)
        {
            _multiSessionStructures[outcome.Scope.Symbol] =
                new MultiSessionStructuralWarmupResult(null, outcome);
        }

        Changed?.Invoke();
    }

    public void CompleteMultiSessionStructuralWarmup(MultiSessionStructuralWarmupResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        lock (_sync)
        {
            if (_multiSessionStructures.TryGetValue(
                    result.Outcome.Scope.Symbol,
                    out var active)
                && !active.Outcome.Scope.CurrentSessionId.Equals(
                    result.Outcome.Scope.CurrentSessionId,
                    StringComparison.Ordinal))
            {
                return;
            }

            _multiSessionStructures[result.Outcome.Scope.Symbol] = result;
        }

        Changed?.Invoke();
    }

    private IReadOnlyList<ScannerAnalysisResult> ApplyPublication(
        ScannerStatus status,
        IReadOnlyList<ScannerAnalysisResult> results,
        DateTimeOffset evaluatedAtUtc) =>
        results.Select(result =>
        {
            var publication = _publicationGate.Evaluate(
                result.Opportunity,
                status.FeedStatus,
                evaluatedAtUtc,
                status.HasUnresolvedDataGap);
            var readiness = result.Readiness;
            if (readiness is not null
                && readiness.Tracked.Status == TrackedOpportunityStatus.Active
                && _configuration is not null)
            {
                // Readiness is a current-state evaluation of the same pinned plan, not a restored
                // prior state: health/publication changes re-derive it from the latest known
                // market state. This projection is not persisted lifecycle history.
                var assessment = _readinessEvaluator.Evaluate(
                    readiness.Tracked,
                    readiness.Plan,
                    result.Features,
                    result.Opportunity,
                    publication,
                    result.PriorSessionContext,
                    _configuration,
                    evaluatedAtUtc);
                readiness = readiness with { Assessment = assessment };
            }

            return result with { Publication = publication, Readiness = readiness };
        }).ToArray();
}

public sealed class ScannerPipeline(
    IMarketDataSource source,
    IScannerStore store,
    ScannerState state,
    ScannerConfiguration configuration,
    FeatureCalculator featureCalculator,
    MomentumContinuationDetector detector,
    TimeProvider timeProvider,
    LiveMarketDataRecoveryOptions? recoveryOptions = null,
    Action<string, string>? logReconnectFailure = null,
    LiveValidationDiagnostics? diagnostics = null,
    LivePipelineOptions? livePipelineOptions = null,
    IPriorSessionContextProvider? priorSessionContextProvider = null,
    IOpportunityPublicationGate? publicationGate = null,
    PreTradeReadinessTracker? readinessTracker = null,
    IPreTradeReadinessStore? readinessStore = null,
    IMarketSituationStore? marketSituationStore = null,
    MarketReactionTracker? marketReactionTracker = null,
    IMarketSituationPersistenceDispatcher? marketSituationPersistenceDispatcher = null,
    IMultiSessionStructuralContextProvider? multiSessionContextProvider = null,
    IMultiSessionStructureStore? multiSessionStructureStore = null)
{
    private static readonly TimeSpan LiveAnalysisInterval = TimeSpan.FromSeconds(5);
    private const int LiveChannelCapacity = 5_000;
    private readonly TradePlanBuilder _tradePlanBuilder = new();
    private readonly MarketSituationEvaluator _marketSituationEvaluator = new();
    private readonly PreTradeReadinessEvaluator _readinessEvaluator = new();
    private readonly IOpportunityPublicationGate _publicationGate =
        publicationGate ?? new OpportunityPublicationGate();
    private readonly LiveMarketDataRecoveryOptions _recoveryOptions =
        recoveryOptions ?? new LiveMarketDataRecoveryOptions();
    private readonly LivePipelineOptions _livePipelineOptions =
        livePipelineOptions ?? new LivePipelineOptions();

    public Task RunAsync(CancellationToken cancellationToken) =>
        source is ILiveMarketDataSource
            ? RunLiveAsync(cancellationToken)
            : RunFixtureAsync(cancellationToken);

    public async Task RunFixtureAsync(CancellationToken cancellationToken)
    {
        var states = new Dictionary<(string Symbol, string SessionId), SymbolEventState>();
        var eventsByState = new Dictionary<(string Symbol, string SessionId), List<MarketEvent>>();

        await foreach (var marketEvent in source.ReadEventsAsync(cancellationToken))
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(marketEvent.Symbol);
            ArgumentException.ThrowIfNullOrWhiteSpace(marketEvent.SessionId);
            ArgumentException.ThrowIfNullOrWhiteSpace(marketEvent.Provider);
            var key = (marketEvent.Symbol, marketEvent.SessionId);
            if (!states.TryGetValue(key, out var symbolState))
            {
                symbolState = new SymbolEventState(
                    marketEvent.Symbol,
                    marketEvent.SessionId,
                    configuration.MaximumStateEvents);
                states.Add(key, symbolState);
                eventsByState.Add(key, []);
            }

            if (symbolState.Add(marketEvent))
            {
                eventsByState[key].Add(marketEvent);
            }
        }

        if (states.Count == 0)
        {
            throw new InvalidOperationException("The recorded market-data fixture contains no events.");
        }

        var results = new Dictionary<(string Symbol, string SessionId), ScannerAnalysisResult>();
        var eventCount = 0;
        foreach (var (key, symbolState) in states
                     .OrderBy(item => item.Key.SessionId, StringComparer.Ordinal)
                     .ThenBy(item => item.Key.Symbol, StringComparer.Ordinal))
        {
            var stateEvents = eventsByState[key];
            eventCount += stateEvents.Count;
            var asOfUtc = stateEvents.Max(marketEvent => marketEvent.EventTimeUtc).ToUniversalTime();
            readinessTracker?.ObserveSession(key.Symbol, key.SessionId, asOfUtc);
            await ReconcileReadinessAsync(asOfUtc, results, cancellationToken);
            var snapshot = featureCalculator.Calculate(
                symbolState,
                asOfUtc,
                configuration,
                source.Capabilities);
            var opportunity = detector.Evaluate(snapshot, configuration);
            var tradePlan = _tradePlanBuilder.Build(snapshot, opportunity);
            PriorSessionContextView? priorContext = null;
            PriorSessionWarmupOutcome? warmupOutcome = null;
            if (priorSessionContextProvider is not null)
            {
                var pending = PriorSessionWarmupScopeFactory.Pending(
                    snapshot.Symbol,
                    snapshot.SessionId,
                    source.Capabilities,
                    configuration);
                state.BeginPriorSessionWarmup(pending);
                var warmup = await priorSessionContextProvider.WarmupAsync(
                    snapshot.Symbol,
                    snapshot.SessionId,
                    snapshot.AsOfUtc,
                    source.Capabilities,
                    cancellationToken);
                priorContext = PriorSessionContextBuilder.CreateView(
                    warmup.Context,
                    snapshot.ReferencePrice);
                warmupOutcome = warmup.Outcome;
                state.CompletePriorSessionWarmup(warmupOutcome);
                diagnostics?.PriorSessionWarmupCompleted(warmupOutcome);
            }
            var marketSituationEvaluation = _marketSituationEvaluator.EvaluateWithEvidence(
                snapshot,
                stateEvents,
                priorContext,
                configuration,
                asOfUtc);
            var marketSituation = MarketSituationReadModelFactory.From(
                marketSituationEvaluation.Assessment);
            // Recorded analysis evaluates publication and readiness at the analysis event time so
            // that selection and the persisted assessment replay deterministically.
            var publication = _publicationGate.Evaluate(
                opportunity,
                MarketDataHealthStatus.Recorded,
                asOfUtc);
            var readinessEvaluation = readinessTracker?.Evaluate(
                snapshot,
                opportunity,
                tradePlan,
                publication,
                priorContext,
                configuration,
                asOfUtc);
            try
            {
                await store.PersistRunAsync(
                    configuration,
                    stateEvents,
                    snapshot,
                    opportunity,
                    tradePlan,
                    cancellationToken);
                if (readinessStore is not null && readinessEvaluation?.PersistTracked is not null)
                {
                    await readinessStore.PersistAsync(
                        readinessEvaluation.PersistTracked,
                        readinessEvaluation.PersistAssessment,
                        cancellationToken);
                }
                if (marketSituationStore is not null)
                {
                    await marketSituationStore.PersistAsync(marketSituationEvaluation, cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                diagnostics?.PersistenceFailed(stateEvents.Count);
                throw new ScannerPersistenceException(
                    "Scanner persistence failed for a completed analytical batch.",
                    exception);
            }

            var marketReactions = marketReactionTracker is null
                ? null
                : await marketReactionTracker.ObserveAsync(
                    marketSituationEvaluation.Assessment,
                    stateEvents,
                    configuration,
                    assessment => CaptureReactionResearchContext(
                        assessment,
                        symbolState,
                        priorContext),
                    cancellationToken);
            results.Add(key, new ScannerAnalysisResult(
                snapshot,
                opportunity,
                publication,
                tradePlan,
                priorContext,
                readinessEvaluation?.Projection,
                marketSituation,
                marketReactions,
                warmupOutcome));
        }

        state.SetResults(
            new ScannerStatus(
                MarketDataHealthStatus.Recorded,
                source.Capabilities.Provider,
                eventCount,
                results.Values.Max(result => result.Features.AsOfUtc).ToUniversalTime(),
                null,
                Capabilities: source.Capabilities),
            results.Values.ToArray());
    }

    private async Task ReconcileReadinessAsync(
        DateTimeOffset evaluatedAtUtc,
        IDictionary<(string Symbol, string SessionId), ScannerAnalysisResult> results,
        CancellationToken cancellationToken)
    {
        if (readinessTracker is null)
        {
            return;
        }

        foreach (var terminal in readinessTracker.Reconcile(evaluatedAtUtc))
        {
            if (readinessStore is not null)
            {
                await readinessStore.PersistAsync(terminal, null, cancellationToken);
            }

            var key = (terminal.Symbol, terminal.SessionId);
            if (results.TryGetValue(key, out var result)
                && result.Readiness is { } readiness
                && readiness.Tracked.Id == terminal.Id)
            {
                // Lifecycle-only reconciliation has no new market observation to persist.
                var assessment = _readinessEvaluator.Evaluate(
                    terminal, readiness.Plan, result.Features, result.Opportunity, result.Publication,
                    result.PriorSessionContext, configuration, evaluatedAtUtc);
                results[key] = result with
                {
                    Readiness = readiness with { Tracked = terminal, Assessment = assessment }
                };
            }
        }
    }

    private async Task RunLiveAsync(CancellationToken cancellationToken)
    {
        if (source is IReconnectableMarketDataSource)
        {
            _recoveryOptions.Validate();
        }
        _livePipelineOptions.Validate();
        var channel = Channel.CreateBounded<MarketEvent>(new BoundedChannelOptions(
            LiveChannelCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = true
        });
        diagnostics?.ConfigureChannelCapacity(LiveChannelCapacity);
        var statusSync = new object();
        var connectionState = (int)MarketDataHealthStatus.Connecting;
        var unresolvedDataGap = 0;
        var states = new Dictionary<(string Symbol, string SessionId), SymbolEventState>();
        var pendingEvents = new Dictionary<(string Symbol, string SessionId), List<MarketEvent>>();
        var lastAnalysisAt = new Dictionary<(string Symbol, string SessionId), DateTimeOffset>();
        var lastMarketSituationAt =
            new Dictionary<(string Symbol, string SessionId), DateTimeOffset>();
        var latestMarketSituationAssessments =
            new Dictionary<(string Symbol, string SessionId), CompactMarketSituationAssessment>();
        var activeMarketSituationScopes =
            new Dictionary<string, (string Symbol, string SessionId)>(
                StringComparer.OrdinalIgnoreCase);
        var results = new Dictionary<(string Symbol, string SessionId), ScannerAnalysisResult>();
        var warmups = new Dictionary<(string Symbol, string SessionId), Task<PriorSessionWarmupResult>>();
        var warmupCancellations =
            new Dictionary<(string Symbol, string SessionId), CancellationTokenSource>();
        var multiSessionWarmups =
            new Dictionary<(string Symbol, string SessionId), Task<MultiSessionStructuralWarmupResult>>();
        var multiSessionWarmupCancellations =
            new Dictionary<(string Symbol, string SessionId), CancellationTokenSource>();
        var completedMultiSessionWarmups =
            new HashSet<(string Symbol, string SessionId)>();
        await ReconcileReadinessAsync(timeProvider.GetUtcNow(), results, cancellationToken);
        var eventCount = 0;
        long producedEvents = 0;
        long acceptedEvents = 0;
        long dequeuedEvents = 0;
        long duplicateEvents = 0;
        long analyzedEvents = 0;
        long processingFailures = 0;
        long persistenceAcknowledgedEvents = 0;
        long persistenceFailures = 0;
        long cancelledWrites = 0;
        var latestEventTime = (DateTimeOffset?)null;
        var latestReceivedTime = (DateTimeOffset?)null;
        var connectedAt = timeProvider.GetUtcNow();
        state.SetResults(
            new ScannerStatus(
                MarketDataHealthStatus.Connecting,
                source.Capabilities.Provider,
                0,
                null,
                null,
                Capabilities: source.Capabilities),
            []);
        using var consumerCancellation = new CancellationTokenSource();
        using var persistenceCancellation = new CancellationTokenSource();
        using var producerCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var producer = PumpLiveEventsAsync(
            channel.Writer,
            () => channel.Reader.Count,
            status =>
            {
                lock (statusSync)
                {
                    Volatile.Write(ref connectionState, (int)status);
                    var current = state.Read().Status;
                    state.SetStatus(current with
                    {
                        FeedStatus = status,
                        Message = status switch
                        {
                            MarketDataHealthStatus.Offline =>
                                Volatile.Read(ref unresolvedDataGap) != 0
                                    ? "The market-data stream disconnected; reconnecting. The data gap is unresolved."
                                    : "The market-data connection failed; retrying.",
                            MarketDataHealthStatus.Connecting when Volatile.Read(ref unresolvedDataGap) != 0 =>
                                "Reconnecting; waiting for valid market data. The data gap remains unresolved.",
                            _ when Volatile.Read(ref unresolvedDataGap) != 0 =>
                                "Market data resumed, but the disconnect gap remains unresolved; no backfill was performed.",
                            _ => null
                        },
                        HasUnresolvedDataGap = Volatile.Read(ref unresolvedDataGap) != 0
                    });
                }
            },
            () => Interlocked.Exchange(ref unresolvedDataGap, 1),
            producerCancellation.Token,
            () => Interlocked.Increment(ref producedEvents),
            depth => Interlocked.Increment(ref acceptedEvents),
            () => Interlocked.Increment(ref cancelledWrites));
        var shutdownRequested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using var shutdownRegistration = cancellationToken.Register(
            () => shutdownRequested.TrySetResult());
        var consumer = ConsumeChannelAsync();
        try
        {
            var completed = await Task.WhenAny(consumer, shutdownRequested.Task);
            var draining = completed == shutdownRequested.Task || cancellationToken.IsCancellationRequested;
            if (draining)
            {
                diagnostics?.ShutdownDrainStarted();
                var drainStarted = timeProvider.GetTimestamp();
                producerCancellation.Cancel();
                var producerAndConsumer = Task.WhenAll(producer, consumer);
                try
                {
                    await producerAndConsumer.WaitAsync(
                        RemainingDrainTime(drainStarted),
                        timeProvider);
                    if (marketSituationPersistenceDispatcher is not null)
                    {
                        await AwaitMarketSituationDrainAsync(
                            RemainingDrainTime(drainStarted));
                    }
                }
                catch (TimeoutException)
                {
                    producerCancellation.Cancel();
                    consumerCancellation.Cancel();
                    persistenceCancellation.Cancel();
                    Exception? dispatcherTerminationFailure = null;
                    if (marketSituationPersistenceDispatcher is not null)
                    {
                        try
                        {
                            await marketSituationPersistenceDispatcher.CompleteAsync(
                                persistenceCancellation.Token);
                        }
                        catch (Exception exception)
                        {
                            dispatcherTerminationFailure = exception;
                        }
                    }

                    diagnostics?.ShutdownDrainTimedOut();
                    _ = producerAndConsumer.ContinueWith(
                        task => _ = task.Exception,
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);
                    var message = CreateDrainAccountingMessage(
                        "Graceful scanner shutdown timed out");
                    state.SetStatus(CreateLiveStatus(
                        MarketDataHealthStatus.Error,
                        timeProvider.GetUtcNow(),
                        latestReceivedTime,
                        message));
                    throw new TimeoutException(message, dispatcherTerminationFailure);
                }

                var diagnosticsDrainCompleted = diagnostics?.ShutdownDrainCompleted() ?? true;
                if (acceptedEvents != dequeuedEvents
                    || analyzedEvents != acceptedEvents - duplicateEvents
                    || acceptedEvents != duplicateEvents + persistenceAcknowledgedEvents
                    || persistenceFailures != 0
                    || processingFailures != 0
                    || channel.Reader.Count != 0
                    || !diagnosticsDrainCompleted)
                {
                    var message = CreateDrainAccountingMessage(
                        "Graceful scanner shutdown could not reconcile accepted work");
                    diagnostics?.ShutdownDrainFailed(message);
                    state.SetStatus(CreateLiveStatus(
                        MarketDataHealthStatus.Error,
                        timeProvider.GetUtcNow(),
                        latestReceivedTime,
                        message));
                    throw new InvalidOperationException(message);
                }
            }

            if (!draining && marketSituationPersistenceDispatcher is not null)
            {
                await AwaitMarketSituationDrainAsync(
                    _livePipelineOptions.GracefulShutdownTimeout);
            }

            await consumer;
            await producer;
            if (!draining)
            {
                state.SetStatus(CreateLiveStatus(
                    MarketDataHealthStatus.Offline,
                    timeProvider.GetUtcNow(),
                    latestReceivedTime,
                    "The market-data stream disconnected."));
            }
        }
        catch (Exception exception)
        {
            producerCancellation.Cancel();
            consumerCancellation.Cancel();
            persistenceCancellation.Cancel();
            if (shutdownRequested.Task.IsCompleted
                && exception is not TimeoutException)
            {
                var message = CreateDrainAccountingMessage(
                    $"Graceful scanner shutdown failed ({exception.GetType().Name})");
                diagnostics?.ShutdownDrainFailed(message);
                state.SetStatus(CreateLiveStatus(
                    MarketDataHealthStatus.Error,
                    timeProvider.GetUtcNow(),
                    latestReceivedTime,
                    message));
                throw new InvalidOperationException(message, exception);
            }

            if (exception is not TimeoutException)
            {
                state.SetStatus(CreateLiveStatus(
                    MarketDataHealthStatus.Error,
                    timeProvider.GetUtcNow(),
                    latestReceivedTime,
                    "The market-data stream failed; publication is suspended."));
            }

            channel.Writer.TryComplete(exception);
            throw;
        }
        finally
        {
            consumerCancellation.Cancel();
            channel.Writer.TryComplete();
            foreach (var warmupCancellation in warmupCancellations.Values)
            {
                warmupCancellation.Cancel();
                warmupCancellation.Dispose();
            }
            foreach (var warmupCancellation in multiSessionWarmupCancellations.Values)
            {
                warmupCancellation.Cancel();
                warmupCancellation.Dispose();
            }
        }

        async Task ConsumeChannelAsync()
        {
            using var healthTimer = new PeriodicTimer(TimeSpan.FromSeconds(1), timeProvider);
            var waitToReadTask = channel.Reader.WaitToReadAsync(consumerCancellation.Token).AsTask();
            var healthTickTask = healthTimer.WaitForNextTickAsync(consumerCancellation.Token).AsTask();
            while (true)
            {
                var completedTask = await Task.WhenAny(waitToReadTask, healthTickTask);
                if (completedTask == healthTickTask)
                {
                    if (!await healthTickTask)
                    {
                        break;
                    }

                    await ReconcileReadinessAsync(
                        timeProvider.GetUtcNow(), results, persistenceCancellation.Token);
                    await AnalyzePendingAsync(force: false);
                    SetLiveStatus(latestReceivedTime);
                    healthTickTask = healthTimer.WaitForNextTickAsync(consumerCancellation.Token).AsTask();
                    continue;
                }

                bool hasData;
                try
                {
                    hasData = await waitToReadTask;
                }
                catch (ChannelClosedException)
                {
                    break;
                }

                if (!hasData)
                {
                    break;
                }

                while (channel.Reader.TryRead(out var marketEvent))
                {
                    ValidateEvent(marketEvent);
                    Interlocked.Increment(ref dequeuedEvents);
                    latestReceivedTime = latestReceivedTime is null
                        || marketEvent.ReceivedTimeUtc > latestReceivedTime
                            ? marketEvent.ReceivedTimeUtc.ToUniversalTime()
                            : latestReceivedTime;
                    var key = (marketEvent.Symbol, marketEvent.SessionId);
                    if (!states.TryGetValue(key, out var symbolState))
                    {
                        if (marketReactionTracker is not null)
                        {
                            await marketReactionTracker.RestoreAfterRestartAsync(
                                marketEvent.SessionId,
                                marketEvent.Symbol,
                                persistenceCancellation.Token);
                        }

                        EvictObsoleteMarketSituationScopes(
                            key,
                            activeMarketSituationScopes,
                            latestMarketSituationAssessments,
                            lastMarketSituationAt);
                        symbolState = new SymbolEventState(
                            marketEvent.Symbol,
                            marketEvent.SessionId,
                            configuration.MaximumStateEvents);
                        states.Add(key, symbolState);
                        pendingEvents.Add(key, []);
                        if (priorSessionContextProvider is not null)
                        {
                            foreach (var obsolete in warmupCancellations
                                         .Where(item => item.Key.Symbol.Equals(
                                             key.Symbol, StringComparison.OrdinalIgnoreCase)
                                             && !item.Key.SessionId.Equals(
                                                 key.SessionId, StringComparison.Ordinal))
                                         .ToArray())
                            {
                                obsolete.Value.Cancel();
                                obsolete.Value.Dispose();
                                warmupCancellations.Remove(obsolete.Key);
                            }

                            var scopeCancellation =
                                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                            warmupCancellations.Add(key, scopeCancellation);
                            var pending = PriorSessionWarmupScopeFactory.Pending(
                                key.Symbol,
                                key.SessionId,
                                source.Capabilities,
                                configuration);
                            state.BeginPriorSessionWarmup(pending);
                            warmups.Add(
                                key,
                                priorSessionContextProvider.WarmupAsync(
                                    key.Symbol,
                                    key.SessionId,
                                    marketEvent.EventTimeUtc,
                                    source.Capabilities,
                                    scopeCancellation.Token));
                        }
                        if (multiSessionContextProvider is not null)
                        {
                            foreach (var obsolete in multiSessionWarmupCancellations
                                         .Where(item => item.Key.Symbol.Equals(
                                             key.Symbol, StringComparison.OrdinalIgnoreCase)
                                             && !item.Key.SessionId.Equals(
                                                 key.SessionId, StringComparison.Ordinal))
                                         .ToArray())
                            {
                                obsolete.Value.Cancel();
                                obsolete.Value.Dispose();
                                multiSessionWarmupCancellations.Remove(obsolete.Key);
                            }

                            var scopeCancellation =
                                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                            multiSessionWarmupCancellations.Add(key, scopeCancellation);
                            var pending = MultiSessionStructuralContextProvider.Pending(
                                key.Symbol,
                                key.SessionId,
                                source.Capabilities,
                                configuration,
                                timeProvider.GetUtcNow());
                            state.BeginMultiSessionStructuralWarmup(pending);
                            diagnostics?.MultiSessionStructuralWarmupStarted(pending);
                            multiSessionWarmups.Add(
                                key,
                                multiSessionContextProvider.WarmupAsync(
                                    key.Symbol,
                                    key.SessionId,
                                    marketEvent.EventTimeUtc,
                                    source.Capabilities,
                                    scopeCancellation.Token));
                        }
                    }

                    if (!symbolState.Add(marketEvent))
                    {
                        Interlocked.Increment(ref duplicateEvents);
                        diagnostics?.Dequeued(
                            marketEvent,
                            channel.Reader.Count,
                            duplicate: true);
                        continue;
                    }

                    diagnostics?.Dequeued(
                        marketEvent,
                        channel.Reader.Count,
                        duplicate: false);
                    pendingEvents[key].Add(marketEvent);
                    readinessTracker?.ObserveSession(
                        marketEvent.Symbol, marketEvent.SessionId, marketEvent.EventTimeUtc);
                    eventCount++;
                    latestEventTime = latestEventTime is null || marketEvent.EventTimeUtc > latestEventTime
                        ? marketEvent.EventTimeUtc
                        : latestEventTime;
                }

                await AnalyzePendingAsync(force: false);
                waitToReadTask = channel.Reader.WaitToReadAsync(consumerCancellation.Token).AsTask();
            }

            await AnalyzePendingAsync(force: true);
            state.SetStatus(CreateLiveStatus(
                MarketDataHealthStatus.Offline,
                timeProvider.GetUtcNow(),
                latestReceivedTime,
                cancellationToken.IsCancellationRequested
                    ? "The market-data stream stopped."
                    : "The market-data stream disconnected."));
        }

        async Task AnalyzePendingAsync(bool force)
        {
            var now = timeProvider.GetUtcNow();
            await ReconcileReadinessAsync(now, results, persistenceCancellation.Token);
            await ProcessCompletedMultiSessionWarmupsAsync();
            foreach (var (key, symbolState) in states)
            {
                var pending = pendingEvents[key];
                if (pending.Count == 0
                    || !force
                        && lastAnalysisAt.TryGetValue(key, out var last)
                        && now - last < LiveAnalysisInterval)
                {
                    continue;
                }

                var batch = pending.ToArray();
                PriorSessionContextView? priorContext = null;
                PriorSessionWarmupOutcome? warmupOutcome = null;
                if (priorSessionContextProvider is not null
                    && warmups.TryGetValue(key, out var warmupTask))
                {
                    if (!warmupTask.IsCompleted && !force)
                    {
                        continue;
                    }

                    var warmup = await warmupTask;
                    warmupOutcome = warmup.Outcome;
                    priorContext = PriorSessionContextBuilder.CreateView(warmup.Context, null);
                    state.CompletePriorSessionWarmup(warmupOutcome);
                    diagnostics?.PriorSessionWarmupCompleted(warmupOutcome);
                }

                Interlocked.Add(ref analyzedEvents, batch.Length);
                var asOfUtc = symbolState.GetEventsAsOf(DateTimeOffset.MaxValue)
                    .Max(item => item.EventTimeUtc)
                    .ToUniversalTime();
                var analysisStart = diagnostics?.AnalysisStarted(batch) ?? 0;
                FeatureSnapshot snapshot;
                Opportunity opportunity;
                TradePlan tradePlan;
                PublicationDecision publication;
                PreTradeReadinessEvaluation? readinessEvaluation;
                MarketSituationEvaluation? refreshedMarketSituationEvaluation = null;
                CompactMarketSituationAssessment marketSituationAssessment;
                MarketSituationReadModel marketSituation;
                var previousMarketSituationAt =
                    lastMarketSituationAt.TryGetValue(key, out var refreshedAt)
                        ? refreshedAt
                        : (DateTimeOffset?)null;
                var refreshMarketSituation = _livePipelineOptions.ShouldRefreshMarketSituation(
                    previousMarketSituationAt,
                    now);
                try
                {
                    snapshot = featureCalculator.Calculate(
                        symbolState,
                        asOfUtc,
                        configuration,
                        source.Capabilities);
                    opportunity = detector.Evaluate(snapshot, configuration);
                    tradePlan = _tradePlanBuilder.Build(snapshot, opportunity);
                    if (priorContext is not null)
                    {
                        priorContext = PriorSessionContextBuilder.CreateView(
                            priorContext.Context,
                            snapshot.ReferencePrice);
                    }
                    latestMarketSituationAssessments.TryGetValue(
                        key,
                        out var previousMarketSituation);
                    if (refreshMarketSituation || previousMarketSituation is null)
                    {
                        refreshedMarketSituationEvaluation =
                            _marketSituationEvaluator.EvaluateWithEvidence(
                                snapshot,
                                symbolState.GetEventsAsOf(snapshot.AsOfUtc),
                                priorContext,
                                configuration,
                                now);
                        marketSituationAssessment =
                            refreshedMarketSituationEvaluation.Assessment;
                    }
                    else
                    {
                        marketSituationAssessment = previousMarketSituation;
                    }

                    marketSituation = MarketSituationReadModelFactory.From(
                        marketSituationAssessment);
                    var currentStatus = CreateLiveStatus(null, now, latestReceivedTime, null);
                    publication = _publicationGate.Evaluate(
                        opportunity,
                        currentStatus.FeedStatus,
                        now,
                        currentStatus.HasUnresolvedDataGap);
                    readinessEvaluation = readinessTracker?.Evaluate(
                        snapshot,
                        opportunity,
                        tradePlan,
                        publication,
                        priorContext,
                        configuration,
                        now);
                }
                catch
                {
                    Interlocked.Increment(ref processingFailures);
                    diagnostics?.ProcessingFailed();
                    throw;
                }

                var persistenceStart = timeProvider.GetTimestamp();
                IReadOnlyList<MarketReactionReadModel>? marketReactions = null;
                try
                {
                    await store.PersistRunAsync(
                        configuration,
                        batch,
                        snapshot,
                        opportunity,
                        tradePlan,
                        persistenceCancellation.Token);
                    if (readinessStore is not null && readinessEvaluation?.PersistTracked is not null)
                    {
                        await readinessStore.PersistAsync(
                            readinessEvaluation.PersistTracked,
                            readinessEvaluation.PersistAssessment,
                            persistenceCancellation.Token);
                    }
                    if (marketSituationStore is not null
                        && refreshMarketSituation
                        && marketSituationPersistenceDispatcher is null)
                    {
                        var evaluation = refreshedMarketSituationEvaluation
                            ?? throw new InvalidOperationException(
                                "A refreshed MarketSituation evaluation is required for persistence.");
                        var marketSituationPersistenceStart = timeProvider.GetTimestamp();
                        try
                        {
                            var metrics = await marketSituationStore.PersistWithMetricsAsync(
                                evaluation,
                                persistenceCancellation.Token);
                            if (metrics is not null)
                            {
                                diagnostics?.MarketSituationPersistenceCompleted(
                                    metrics,
                                    timeProvider.GetElapsedTime(
                                            marketSituationPersistenceStart)
                                        .TotalMilliseconds);
                            }
                        }
                        catch (OperationCanceledException) when (
                            persistenceCancellation.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception exception)
                        {
                            diagnostics?.MarketSituationPersistenceFailed(
                                evaluation.CandidateSet.CandidateSetId,
                                evaluation.CandidateSet.TotalCandidateCount,
                                Encoding.UTF8.GetByteCount(
                                    JsonSerializer.Serialize(
                                        evaluation.Assessment,
                                        JsonSerializerOptions.Web)),
                                timeProvider.GetElapsedTime(
                                        marketSituationPersistenceStart)
                                    .TotalMilliseconds,
                                exception.GetType().Name);
                            throw;
                        }
                    }
                    else if (marketSituationPersistenceDispatcher is not null
                             && refreshMarketSituation)
                    {
                        var evaluation = refreshedMarketSituationEvaluation
                            ?? throw new InvalidOperationException(
                                "A refreshed MarketSituation evaluation is required for persistence.");
                        await marketSituationPersistenceDispatcher.EnqueueAsync(
                            evaluation,
                            persistenceCancellation.Token);
                    }
                    if (marketReactionTracker is not null)
                    {
                        marketReactions = await marketReactionTracker.ObserveAsync(
                            marketSituationAssessment,
                            snapshot.AsOfUtc,
                            batch,
                            configuration,
                            assessment => CaptureReactionResearchContext(
                                assessment,
                                symbolState,
                                priorContext),
                            persistenceCancellation.Token);
                    }
                }
                catch (OperationCanceledException) when (persistenceCancellation.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    Interlocked.Increment(ref persistenceFailures);
                    diagnostics?.PersistenceFailed(batch.Length);
                    throw new ScannerPersistenceException(
                        "Scanner persistence failed for a live analytical batch.",
                        exception);
                }

                if (persistenceCancellation.IsCancellationRequested)
                {
                    throw new OperationCanceledException(persistenceCancellation.Token);
                }

                Interlocked.Add(ref persistenceAcknowledgedEvents, batch.Length);
                diagnostics?.PersistenceCompleted(analysisStart, persistenceStart, batch.Length);
                pending.Clear();
                lastAnalysisAt[key] = now;
                if (refreshMarketSituation)
                {
                    if (activeMarketSituationScopes.TryGetValue(
                            key.Symbol,
                            out var activeScope)
                        && activeScope == key)
                    {
                        latestMarketSituationAssessments[key] =
                            marketSituationAssessment;
                        lastMarketSituationAt[key] = now;
                    }
                }
                results[key] = new ScannerAnalysisResult(
                    snapshot,
                    opportunity,
                    publication,
                    tradePlan,
                    priorContext,
                    readinessEvaluation?.Projection,
                    marketSituation,
                    marketReactions,
                    warmupOutcome);
            }

            await ProcessCompletedMultiSessionWarmupsAsync();
            lock (statusSync)
            {
                state.SetResults(
                    CreateLiveStatus(null, now, latestReceivedTime, null),
                    results.Values
                        .OrderBy(item => item.Features.SessionId, StringComparer.Ordinal)
                        .ThenBy(item => item.Features.Symbol, StringComparer.Ordinal)
                        .ToArray());
            }
        }

        async Task ProcessCompletedMultiSessionWarmupsAsync()
        {
            foreach (var entry in multiSessionWarmups.ToArray())
            {
                if (!entry.Value.IsCompleted
                    || !completedMultiSessionWarmups.Add(entry.Key))
                {
                    continue;
                }

                var result = await entry.Value;
                if (result.Assessment is null || multiSessionStructureStore is null)
                {
                    state.CompleteMultiSessionStructuralWarmup(result);
                    diagnostics?.MultiSessionStructuralWarmupCompleted(result);
                    continue;
                }

                try
                {
                    await multiSessionStructureStore.PersistAsync(
                        result,
                        persistenceCancellation.Token);
                    var persisted = WithPersistenceProgress(
                        result,
                        completed: true,
                        failureCode: null);
                    state.CompleteMultiSessionStructuralWarmup(persisted);
                    diagnostics?.MultiSessionStructuralWarmupCompleted(persisted);
                }
                catch (OperationCanceledException) when (
                    persistenceCancellation.IsCancellationRequested)
                {
                    state.CompleteMultiSessionStructuralWarmup(
                        WithPersistenceProgress(
                            result,
                            completed: false,
                            failureCode: nameof(OperationCanceledException)));
                    diagnostics?.MultiSessionStructuralWarmupCompleted(
                        WithPersistenceProgress(
                            result,
                            completed: false,
                            failureCode: nameof(OperationCanceledException)));
                    throw;
                }
                catch (Exception exception)
                {
                    Interlocked.Increment(ref persistenceFailures);
                    diagnostics?.PersistenceFailed(0);
                    var failed = WithPersistenceProgress(
                        result,
                        completed: false,
                        failureCode: exception.GetType().Name);
                    state.CompleteMultiSessionStructuralWarmup(failed);
                    diagnostics?.MultiSessionStructuralWarmupCompleted(failed);
                    throw new ScannerPersistenceException(
                        "Multi-session structural persistence failed for a completed assessment.",
                        exception);
                }
            }

            static MultiSessionStructuralWarmupResult WithPersistenceProgress(
                MultiSessionStructuralWarmupResult result,
                bool completed,
                string? failureCode)
            {
                var existing = result.Outcome.Progress
                    ?? new MultiSessionHistoricalReconstructionProgress(
                        MultiSessionHistoricalReconstructionStage.Completed,
                        MultiSessionHistoricalReconstructionStage.CrossSessionEvaluation,
                        null,
                        null,
                        result.Outcome.HistoricalSessions?.Count(item =>
                                item.CompletedSummaryExists)
                            ?? result.Assessment?.HistoricalSessionIds.Count
                            ?? 0,
                        result.Assessment is not null,
                        result.Assessment is not null,
                        false,
                        false);
                return result with
                {
                    Outcome = result.Outcome with
                    {
                        Progress = existing with
                        {
                            CurrentStage = completed
                                ? MultiSessionHistoricalReconstructionStage.Completed
                                : MultiSessionHistoricalReconstructionStage.Persistence,
                            LastCompletedStage = completed
                                ? MultiSessionHistoricalReconstructionStage.Persistence
                                : existing.LastCompletedStage,
                            PersistenceStarted = true,
                            PersistenceCompleted = completed,
                            PersistenceFailureCode = failureCode
                        }
                    }
                };
            }
        }

        TimeSpan RemainingDrainTime(long drainStarted)
        {
            var remaining = _livePipelineOptions.GracefulShutdownTimeout
                - timeProvider.GetElapsedTime(drainStarted);
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }

        async Task AwaitMarketSituationDrainAsync(TimeSpan timeout)
        {
            var completion = marketSituationPersistenceDispatcher!
                .CompleteAsync(persistenceCancellation.Token);
            try
            {
                await completion.WaitAsync(timeout, timeProvider);
            }
            catch (TimeoutException exception)
            {
                persistenceCancellation.Cancel();
                Exception? terminationFailure = null;
                try
                {
                    await completion;
                }
                catch (Exception terminationException)
                {
                    terminationFailure = terminationException;
                }

                throw new TimeoutException(
                    "Graceful scanner shutdown timed out while draining MarketSituation persistence.",
                    terminationFailure ?? exception);
            }
        }

        string CreateDrainAccountingMessage(string prefix)
        {
            var remaining = Math.Max(0, acceptedEvents - duplicateEvents - persistenceAcknowledgedEvents);
            return $"{prefix}. Produced={producedEvents}; Accepted={acceptedEvents}; " +
                $"Dequeued={dequeuedEvents}; Duplicate={duplicateEvents}; " +
                $"Analyzed={analyzedEvents}; ProcessingFailures={processingFailures}; " +
                $"PersistenceAcknowledged={persistenceAcknowledgedEvents}; " +
                $"PersistenceFailures={persistenceFailures}; CancelledWrites={cancelledWrites}; " +
                $"ChannelDepth={channel.Reader.Count}; Remaining={remaining}.";
        }

        void SetLiveStatus(DateTimeOffset? latestReceivedAt)
        {
            var now = timeProvider.GetUtcNow();
            lock (statusSync)
            {
                state.SetResults(
                    CreateLiveStatus(null, now, latestReceivedAt, null),
                    results.Values
                        .OrderBy(item => item.Features.SessionId, StringComparer.Ordinal)
                        .ThenBy(item => item.Features.Symbol, StringComparer.Ordinal)
                        .ToArray());
            }
        }

        ScannerStatus CreateLiveStatus(
            MarketDataHealthStatus? forcedStatus,
            DateTimeOffset now,
            DateTimeOffset? latestReceivedAt,
            string? message)
        {
            TimeSpan? receiveAge = latestReceivedAt is null
                ? now - connectedAt
                : TimeSpan.FromTicks(Math.Max(0, (now - latestReceivedAt.Value).Ticks));
            var currentConnectionStatus = (MarketDataHealthStatus)Volatile.Read(ref connectionState);
            var feedStatus = forcedStatus ?? (currentConnectionStatus == MarketDataHealthStatus.Live
                && receiveAge >= TimeSpan.FromSeconds(configuration.MaximumLiveFeedStalenessSeconds)
                    ? MarketDataHealthStatus.Stale
                    : currentConnectionStatus);
            var statusMessage = message ?? (Volatile.Read(ref unresolvedDataGap) == 0
                ? null
                : "The disconnect gap remains unresolved; no backfill was performed.");

            return new ScannerStatus(
                feedStatus,
                source.Capabilities.Provider,
                eventCount,
                latestEventTime,
                statusMessage,
                latestReceivedAt,
                receiveAge,
                source.Capabilities,
                Volatile.Read(ref unresolvedDataGap) != 0);
        }
    }

    private async Task PumpLiveEventsAsync(
        ChannelWriter<MarketEvent> writer,
        Func<int> channelDepth,
        Action<MarketDataHealthStatus> setConnectionStatus,
        Action markDataGapUnresolved,
        CancellationToken cancellationToken,
        Action recordProduced,
        Action<int> recordAccepted,
        Action recordCancelledWrite)
    {
        Exception? failure = null;
        var hasReceivedMarketData = false;
        try
        {
            do
            {
                try
                {
                    await foreach (var marketEvent in source.ReadEventsAsync(cancellationToken)
                                       .WithCancellation(cancellationToken))
                    {
                        recordProduced();
                        cancellationToken.ThrowIfCancellationRequested();
                        ValidateEvent(marketEvent);
                        hasReceivedMarketData = true;
                        setConnectionStatus(MarketDataHealthStatus.Live);
                        var writeStarted = timeProvider.GetTimestamp();
                        diagnostics?.EnqueueStarted(marketEvent);
                        var write = writer.WriteAsync(marketEvent, cancellationToken);
                        var waited = !write.IsCompletedSuccessfully;
                        try
                        {
                            await write;
                        }
                        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                        {
                            diagnostics?.WriteCompleted(
                                writeStarted,
                                waited,
                                cancelled: true,
                                marketEvent);
                            recordCancelledWrite();
                            throw;
                        }
                        var depth = channelDepth();
                        recordAccepted(depth);
                        diagnostics?.Accepted(marketEvent, depth);
                        diagnostics?.WriteCompleted(
                            writeStarted,
                            waited,
                            cancelled: false,
                            marketEvent);
                    }

                    if (source is not IReconnectableMarketDataSource)
                    {
                        break;
                    }

                    throw new IOException("The live market-data stream ended unexpectedly.");
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception) when (source is IReconnectableMarketDataSource)
                {
                    failure = exception;
                    if (hasReceivedMarketData)
                    {
                        markDataGapUnresolved();
                    }
                    setConnectionStatus(MarketDataHealthStatus.Offline);
                    logReconnectFailure?.Invoke(
                        source.Capabilities.Provider,
                        exception.GetType().Name);
                    await Task.Delay(_recoveryOptions.ReconnectDelay, cancellationToken);
                    setConnectionStatus(MarketDataHealthStatus.Connecting);
                    failure = null;
                }
            }
            while (source is IReconnectableMarketDataSource);
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException
                && cancellationToken.IsCancellationRequested)
            {
                failure = null;
            }
            else
            {
                failure = exception;
                throw;
            }
        }
        finally
        {
            writer.TryComplete(failure);
        }
    }

    private static void EvictObsoleteMarketSituationScopes(
        (string Symbol, string SessionId) currentScope,
        Dictionary<string, (string Symbol, string SessionId)> activeScopes,
        Dictionary<(string Symbol, string SessionId), CompactMarketSituationAssessment> assessments,
        Dictionary<(string Symbol, string SessionId), DateTimeOffset> refreshedAt)
    {
        foreach (var obsolete in assessments.Keys
                     .Where(scope =>
                         scope.Symbol.Equals(
                             currentScope.Symbol,
                             StringComparison.OrdinalIgnoreCase)
                         && !scope.SessionId.Equals(
                             currentScope.SessionId,
                             StringComparison.Ordinal))
                     .ToArray())
        {
            assessments.Remove(obsolete);
            refreshedAt.Remove(obsolete);
        }

        foreach (var obsolete in refreshedAt.Keys
                     .Where(scope =>
                         scope.Symbol.Equals(
                             currentScope.Symbol,
                             StringComparison.OrdinalIgnoreCase)
                         && !scope.SessionId.Equals(
                             currentScope.SessionId,
                             StringComparison.Ordinal))
                     .ToArray())
        {
            refreshedAt.Remove(obsolete);
        }

        activeScopes[currentScope.Symbol] = currentScope;
    }

    private static void ValidateEvent(MarketEvent marketEvent)
    {
        ArgumentNullException.ThrowIfNull(marketEvent);
        ArgumentException.ThrowIfNullOrWhiteSpace(marketEvent.Symbol);
        ArgumentException.ThrowIfNullOrWhiteSpace(marketEvent.SessionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(marketEvent.Provider);
    }

    private MarketReactionResearchContext CaptureReactionResearchContext(
        MarketReactionAssessment assessment,
        SymbolEventState symbolState,
        PriorSessionContextView? priorContext)
    {
        var features = featureCalculator.Calculate(
            symbolState,
            assessment.AsOfUtc,
            configuration,
            source.Capabilities);
        var opportunity = detector.Evaluate(features, configuration);
        var marketSituation = _marketSituationEvaluator.EvaluateWithEvidence(
            features,
            symbolState.GetEventsAsOf(assessment.AsOfUtc),
            priorContext,
            configuration,
            assessment.AsOfUtc).Assessment;
        return new MarketReactionResearchContext(
            assessment.AsOfUtc,
            features.Id,
            features.FeatureSetVersion,
            features.ReferencePrice,
            features.SessionVwap,
            features.ShortHorizonReturnPercent,
            features.SecondaryHorizonReturnPercent,
            features.ShortHorizonVolume,
            features.ShortHorizonDollarVolumeUsd,
            features.ShortHorizonDollarVolumeStatus,
            features.SpreadBasisPoints,
            features.SessionTrendDirection,
            features.SessionPriceStructure,
            features.DataQuality,
            features.HasRequiredData,
            features.HasCompleteSessionData,
            opportunity.Classification,
            opportunity.QualityScore,
            marketSituation.Status,
            marketSituation.ContextMode,
            features.MarketData.Provider,
            features.MarketData.Feed);
    }
}
