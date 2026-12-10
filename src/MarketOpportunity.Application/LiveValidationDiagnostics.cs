using System.Text;
using System.Text.Json;
using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;
using MarketOpportunity.Domain;

namespace MarketOpportunity.Application;

public sealed record ProviderEventMetadata(
    string? BidExchange,
    string? AskExchange,
    IReadOnlyList<string> Conditions,
    string? Tape,
    bool Incomplete = false,
    bool ConditionsSupplied = false);

public sealed record EventDiagnosticTiming(
    Guid ConnectionId,
    DateTimeOffset MessageReceivedTimeUtc,
    DateTimeOffset ParsedTimeUtc,
    long CreatedTimestamp,
    ProviderEventMetadata Metadata,
    long? MessageReceivedTimestamp = null);

public sealed record DiagnosticTransition(
    Guid ConnectionId, string State, DateTimeOffset Utc, string? Reason);

public sealed record DiagnosticSample(
    Guid ConnectionId,
    string Symbol,
    string EventType,
    DateTimeOffset EventTimeUtc,
    DateTimeOffset ReceivedTimeUtc,
    DateTimeOffset MessageReceivedTimeUtc,
    DateTimeOffset ParsedTimeUtc,
    string EventIdentity,
    ProviderEventMetadata Metadata);

public sealed record MetadataSummary(
    Guid ConnectionId,
    string Symbol,
    string EventType,
    ProviderEventMetadata Metadata,
    long Events,
    long ZeroAskQuotes,
    DiagnosticSample? FirstZeroAsk,
    DiagnosticSample? LastZeroAsk);

public sealed record TimingSummary(
    long Count,
    double? MinimumMs,
    double? MaximumMs,
    double? MedianLowerBoundMs,
    double? MedianUpperBoundMs,
    double? P95LowerBoundMs,
    double? P95UpperBoundMs,
    long CountAbove1000Ms = 0,
    long CountAbove5000Ms = 0,
    long CountAbove10000Ms = 0,
    long CountAbove15000Ms = 0);

public sealed record MarketSituationPersistenceDiagnosticSummary(
    long WriteCount,
    long SuccessfulWriteCount,
    long FailedWriteCount,
    double TotalElapsedMs,
    double MaximumElapsedMs,
    int MaximumCandidateCount,
    int MaximumCompactAssessmentBytes,
    int MaximumMemberBatchCount,
    long CandidateSetsCreated,
    long CandidateSetsReused,
    long CandidateSourcesCreated,
    long CandidateMembersInserted,
    long CompactAssessmentsPersisted);

public sealed record PriorSessionWarmupDiagnosticSummary(
    long CompletedCount,
    long CompleteUsableCount,
    long FallbackCount,
    long AuthenticationFailureCount,
    long EntitlementFailureCount,
    long TimedOutCount,
    long ProviderFailureCount,
    int MaximumPagesRetrieved,
    int MaximumDuplicateRecordsIgnored);

public sealed record MultiSessionStructuralSessionDiagnostic(
    string SessionId,
    string? PreviousSessionId,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    string Completeness,
    bool DeclaresCompleteCoverage,
    bool HasKnownGaps,
    decimal? High,
    decimal? Low,
    DateTimeOffset? EvidenceKnownAtUtc,
    string? HistoricalProvider,
    string? HistoricalFeed,
    string? HistoricalSourceKind,
    int? PivotCount,
    long? CompactPivotEstimatedBytes,
    string? Relationship,
    string Stage,
    string? LastCompletedStage,
    string TerminalStatus,
    string? TerminalReason,
    int? PagesProcessed,
    long? RecordsProcessed,
    int? DuplicateRecordsIgnored,
    double? ElapsedMilliseconds,
    bool CompletedSummaryExists);

public sealed record MultiSessionStructuralTerminalDiagnostic(
    string Symbol,
    string CurrentSessionId,
    string Status,
    string Reason,
    string? CalendarId,
    IReadOnlyList<string> HistoricalSessionIds,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc,
    Guid? AssessmentId,
    DateTimeOffset? AssessmentAsOfUtc,
    DateTimeOffset? EvidenceKnownAtUtc,
    string? Completeness,
    string? CompletenessReason,
    string? TrendState,
    int SupportZoneCount,
    int ResistanceZoneCount,
    string DefinitionVersion,
    string ScannerConfigurationVersion,
    IReadOnlyList<MultiSessionStructuralSessionDiagnostic> HistoricalSessions,
    string CurrentStage,
    string? LastCompletedStage,
    string? CurrentSessionRelationship,
    string? CurrentHistoricalSessionId,
    int CompletedSessionCount,
    bool CrossSessionEvaluationStarted,
    bool AssessmentProduced,
    bool PersistenceStarted,
    bool PersistenceCompleted,
    string? PersistenceFailureCode,
    long? TotalHistoricalRecordsProcessed,
    int ReconstructedSessionCount,
    long? TotalPivotsProduced,
    long? TotalCompactPivotBytes);

public sealed record MultiSessionStructuralDiagnosticSummary(
    long StartedCount,
    long CompletedCount,
    long AvailableCount,
    long FailedCount,
    long CancelledCount,
    double MaximumElapsedMs,
    int MaximumChannelDepthDuringWarmup,
    DateTimeOffset? LatestPriorSessionReadyAtUtc,
    DateTimeOffset? LatestStructuralAvailableAtUtc,
    int MaximumSessionsRequested,
    int MaximumSessionsReconstructed,
    long TotalHistoricalRecordsProcessed,
    int MaximumPivotsPerSession,
    long MaximumCompactSessionSummaryBytes,
    int PeakRawSessionsRetained,
    int MaximumFinalAssessmentBytes,
    int MaximumFinalZones,
    IReadOnlyList<MultiSessionStructuralTerminalDiagnostic> TerminalOutcomes);

public enum ShutdownTrigger
{
    Unknown,
    DurationElapsed,
    OperatorCancellation,
    ApplicationFailure,
    GracefulDrainTimeout
}

public sealed record ShutdownTriggerEvent(string Trigger, DateTimeOffset Utc);

public sealed record LiveValidationSnapshot(
    DateTimeOffset StartedTimeUtc,
    DateTimeOffset CapturedTimeUtc,
    double RuntimeSeconds,
    string? SessionId,
    string? Feed,
    IReadOnlyList<string> RequestedSymbols,
    IReadOnlyList<string> ConfirmedTradeSymbols,
    IReadOnlyList<string> ConfirmedQuoteSymbols,
    long ConnectionAttempts,
    long ConnectionsOpened,
    long ReconnectAttempts,
    long MessagesReceived,
    long MarketDataMessages,
    long CanonicalEventsProduced,
    long TradesProduced,
    long QuotesProduced,
    long ParserFailures,
    long AcceptedEvents,
    long DequeuedEvents,
    long DuplicateEvents,
    long EventsAnalyzed,
    long ProcessingFailures,
    long PersistenceAcknowledgedEvents,
    long PersistenceBatches,
    long PersistenceFailures,
    long PersistenceFailedEvents,
    long ChannelBackpressureWaits,
    long CancelledWrites,
    int ChannelDepth,
    int MaximumSampledChannelDepth,
    double LongestChannelWaitMs,
    long ZeroAskQuotes,
    long UnattributedMetadataEvents,
    long DroppedTransitions,
    string ShutdownDrainStatus,
    string? ShutdownDrainFailure,
    long RemainingEvents,
    IReadOnlyDictionary<string, TimingSummary> Timings,
    IReadOnlyList<DiagnosticTransition> Transitions,
    IReadOnlyList<MetadataSummary> ProviderMetadata,
    int? ConfiguredDurationSeconds,
    string ShutdownTrigger,
    DateTimeOffset? ShutdownRequestedUtc,
    IReadOnlyList<ShutdownTriggerEvent> ShutdownTriggerEvents,
    string? ApplicationLogPath,
    ApplicationTerminalOutcome? TerminalOutcome,
    bool DurationRequirementMet,
    bool ValidationSuccessful,
    int ChannelCapacity,
    bool ChannelCapacityReached,
    double TotalChannelWaitMs,
    double MaximumOldestQueuedEventAgeMs,
    double CurrentOldestQueuedEventAgeMs,
    string ProviderConnectionState,
    MarketSituationPersistenceDiagnosticSummary MarketSituationPersistence,
    PriorSessionWarmupDiagnosticSummary PriorSessionWarmup,
    MultiSessionStructuralDiagnosticSummary MultiSessionStructure);

// Sidecar state deliberately never participates in MarketEvent equality, serialization, or identity.
public sealed class LiveValidationDiagnostics : IDisposable
{
    public const string MeterName = "MarketOpportunity.LiveValidation";
    private const int MaximumGroups = 256;
    private const int MaximumTransitions = 256;
    private readonly object _sync = new();
    private readonly TimeProvider _clock;
    private readonly Action<string>? _log;
    private readonly ApplicationTerminalOutcomeTracker? _terminalOutcome;
    private readonly ConditionalWeakTable<MarketEvent, EventDiagnosticTiming> _events = new();
    private readonly Meter _meter = new(MeterName);
    private readonly Dictionary<string, Counter<long>> _counters = [];
    private readonly Dictionary<string, (Distribution Distribution, Histogram<double> Instrument)> _timings = [];
    private readonly Dictionary<string, MetadataSummary> _metadata = new(StringComparer.Ordinal);
    private readonly List<DiagnosticTransition> _transitions = [];
    private readonly Dictionary<string, long> _counts = [];
    private readonly Dictionary<string, long> _lastAnomaly = [];
    private readonly DateTimeOffset _startedUtc;
    private readonly long _started;
    private string? _session;
    private string? _feed;
    private string[] _requestedSymbols = [];
    private string[] _tradeSymbols = [];
    private string[] _quoteSymbols = [];
    private int _depth;
    private int _maxDepth;
    private double _longestWait;
    private int _channelCapacity;
    private bool _channelCapacityReached;
    private double _totalChannelWaitMs;
    private double _maximumOldestQueuedEventAgeMs;
    private readonly Dictionary<MarketEvent, DateTimeOffset> _queueItems =
        new(ReferenceEqualityComparer.Instance);
    private long _marketSituationWrites;
    private long _marketSituationSuccessfulWrites;
    private long _marketSituationFailedWrites;
    private double _marketSituationElapsedMs;
    private double _marketSituationMaximumElapsedMs;
    private int _maximumCandidateCount;
    private int _maximumCompactAssessmentBytes;
    private int _maximumMemberBatchCount;
    private long _candidateSetsCreated;
    private long _candidateSetsReused;
    private long _candidateSourcesCreated;
    private long _candidateMembersInserted;
    private long _compactAssessmentsPersisted;
    private long _warmupsCompleted;
    private long _warmupsCompleteUsable;
    private long _warmupsFallback;
    private long _warmupsAuthenticationFailure;
    private long _warmupsEntitlementFailure;
    private long _warmupsTimedOut;
    private long _warmupsProviderFailure;
    private int _maximumWarmupPages;
    private int _maximumWarmupDuplicates;
    private long _multiSessionStructuralStarted;
    private long _multiSessionStructuralCompleted;
    private long _multiSessionStructuralAvailable;
    private long _multiSessionStructuralFailed;
    private long _multiSessionStructuralCancelled;
    private double _maximumMultiSessionStructuralElapsedMs;
    private int _activeMultiSessionStructuralWarmups;
    private int _maximumChannelDepthDuringMultiSessionWarmup;
    private DateTimeOffset? _latestPriorSessionReadyAtUtc;
    private DateTimeOffset? _latestStructuralAvailableAtUtc;
    private int _maximumMultiSessionSessionsRequested;
    private int _maximumMultiSessionSessionsReconstructed;
    private long _totalMultiSessionHistoricalRecordsProcessed;
    private int _maximumPivotsPerSession;
    private long _maximumCompactSessionSummaryBytes;
    private int _peakMultiSessionRawSessionsRetained;
    private int _maximumFinalMultiSessionAssessmentBytes;
    private int _maximumFinalMultiSessionZones;
    private const int MaximumMultiSessionStructuralTerminalOutcomes = 32;
    private readonly Dictionary<(string Symbol, string SessionId),
        MultiSessionStructuralTerminalDiagnostic> _multiSessionStructuralTerminalOutcomes = [];
    private string _shutdownDrainStatus = "NotStarted";
    private const int MaximumShutdownEvents = 16;
    private readonly List<ShutdownTriggerEvent> _shutdownEvents = [];
    private ShutdownTrigger? _shutdownTrigger;
    private DateTimeOffset? _shutdownRequestedUtc;
    private int? _configuredDurationSeconds;
    private string? _applicationLogPath;
    private string? _shutdownDrainFailure;
    private readonly ObservableGauge<int> _depthGauge;

    public LiveValidationDiagnostics(
        TimeProvider clock,
        Action<string>? log = null,
        ApplicationTerminalOutcomeTracker? terminalOutcome = null)
    {
        _clock = clock;
        _log = log;
        _terminalOutcome = terminalOutcome;
        _startedUtc = clock.GetUtcNow();
        _started = clock.GetTimestamp();
        foreach (var name in new[]
        {
            "connection_attempts", "connections_opened", "reconnect_attempts", "messages_received", "market_data_messages",
            "canonical_events_produced", "trades_produced", "quotes_produced", "parser_failures",
            "accepted_events", "dequeued_events", "duplicate_events", "events_analyzed",
            "processing_failures",
            "persistence_acknowledged_events", "persistence_batches", "persistence_failures",
            "persistence_failed_events",
            "channel_backpressure_waits", "cancelled_writes", "zero_ask_quotes",
            "unattributed_metadata_events", "dropped_transitions"
        })
        {
            _counters.Add(name, _meter.CreateCounter<long>("moe.live." + name));
        }

        foreach (var name in new[]
        {
            "provider_to_message", "message_to_creation", "creation_to_analysis",
            "analysis_to_persistence", "persistence_batch", "channel_write_wait"
        })
        {
            _timings.Add(name, (new Distribution(), _meter.CreateHistogram<double>(
                "moe.live." + name, "ms")));
        }

        _depthGauge = _meter.CreateObservableGauge("moe.live.channel_depth", () =>
        {
            lock (_sync) { return _depth; }
        });
    }

    public void Configure(string session, string feed, IReadOnlyList<string> symbols)
    {
        lock (_sync)
        {
            _session = session;
            _feed = feed;
            _requestedSymbols = symbols.Take(MaximumGroups).Select(SafeText).ToArray();
        }
    }

    public Guid Connecting()
    {
        var id = Guid.NewGuid();
        lock (_sync) { Count("connection_attempts"); }
        Transition(id, "Connecting");
        return id;
    }

    public void Connected(Guid id)
    {
        lock (_sync) { Count("connections_opened"); }
        Transition(id, "Connected");
    }

    public void Transition(Guid id, string state, string? reason = null)
    {
        lock (_sync)
        {
            var transition = new DiagnosticTransition(id, state, _clock.GetUtcNow(), reason);
            if (_transitions.Count < MaximumTransitions) { _transitions.Add(transition); }
            else { Count("dropped_transitions"); }
            _log?.Invoke(System.Text.Json.JsonSerializer.Serialize(transition));
        }
    }

    public void Subscription(IReadOnlyList<string> trades, IReadOnlyList<string> quotes)
    {
        lock (_sync)
        {
            _tradeSymbols = trades.Take(MaximumGroups).Select(SafeText).ToArray();
            _quoteSymbols = quotes.Take(MaximumGroups).Select(SafeText).ToArray();
        }
    }

    public void MessageReceived()
    {
        lock (_sync) { Count("messages_received"); }
    }

    public void MarketDataMessage()
    {
        lock (_sync) { Count("market_data_messages"); }
    }

    public void ParserFailed(Guid connection, Exception error)
    {
        lock (_sync) { Count("parser_failures"); }
        Transition(connection, "ParserFailure", error.GetType().Name);
    }

    public void Produced(
        MarketEvent marketEvent,
        Guid connection,
        DateTimeOffset messageReceivedUtc,
        ProviderEventMetadata metadata,
        long? messageReceivedTimestamp = null)
    {
        var parsedUtc = _clock.GetUtcNow();
        var timing = new EventDiagnosticTiming(
            connection, messageReceivedUtc, parsedUtc, _clock.GetTimestamp(), metadata, messageReceivedTimestamp);
        _events.Add(marketEvent, timing);
        lock (_sync)
        {
            Count("canonical_events_produced");
            Count(marketEvent is QuoteEvent ? "quotes_produced" : "trades_produced");
            var providerLag = (messageReceivedUtc - marketEvent.EventTimeUtc).TotalMilliseconds;
            var parsingLag = messageReceivedTimestamp.HasValue
                ? _clock.GetElapsedTime(messageReceivedTimestamp.Value, timing.CreatedTimestamp).TotalMilliseconds
                : (parsedUtc - messageReceivedUtc).TotalMilliseconds;
            Observe("provider_to_message", providerLag);
            Observe("message_to_creation", parsingLag);
            var zeroAsk = marketEvent is QuoteEvent { AskPrice: 0 };
            if (zeroAsk) { Count("zero_ask_quotes"); }
            var key = System.Text.Json.JsonSerializer.Serialize(new
            {
                connection,
                marketEvent.Symbol,
                Type = marketEvent is QuoteEvent ? "Quote" : "Trade",
                metadata
            });
            if (_metadata.TryGetValue(key, out var group))
            {
                var sample = zeroAsk ? Sample(marketEvent, timing) : null;
                _metadata[key] = group with
                {
                    Events = group.Events + 1,
                    ZeroAskQuotes = group.ZeroAskQuotes + (zeroAsk ? 1 : 0),
                    FirstZeroAsk = group.FirstZeroAsk ?? sample,
                    LastZeroAsk = sample ?? group.LastZeroAsk
                };
            }
            else if (_metadata.Count < MaximumGroups)
            {
                var sample = zeroAsk ? Sample(marketEvent, timing) : null;
                _metadata.Add(key, new MetadataSummary(
                    connection, SafeText(marketEvent.Symbol), marketEvent is QuoteEvent ? "Quote" : "Trade",
                    metadata, 1, zeroAsk ? 1 : 0, sample, sample));
            }
            else { Count("unattributed_metadata_events"); }

            if (providerLag > 5000 || parsingLag > 1000)
            {
                Anomaly("Timing", () => new
                {
                    Sample = Sample(marketEvent, timing),
                    ProviderToMessageMs = providerLag,
                    MessageToCreationMs = parsingLag
                });
            }
        }
    }

    public bool TryGetTiming(MarketEvent marketEvent, out EventDiagnosticTiming? timing) =>
        _events.TryGetValue(marketEvent, out timing);

    public void ConfigureChannelCapacity(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        lock (_sync)
        {
            _channelCapacity = capacity;
            Depth(_depth);
        }
    }

    public void EnqueueStarted(MarketEvent marketEvent)
    {
        ArgumentNullException.ThrowIfNull(marketEvent);
        lock (_sync)
        {
            _queueItems[marketEvent] = _clock.GetUtcNow();
        }
    }

    public void Accepted(int depth) =>
        Accepted(null, depth);

    public void Accepted(MarketEvent? marketEvent, int depth)
    {
        lock (_sync)
        {
            Count("accepted_events");
            Depth(depth);
            if (marketEvent is not null
                && _queueItems.TryGetValue(marketEvent, out var enqueuedAt))
            {
                ObserveOldestQueuedAge(enqueuedAt);
            }
        }
    }

    public void Dequeued(int depth, bool duplicate) =>
        Dequeued(null, depth, duplicate);

    public void Dequeued(MarketEvent? marketEvent, int depth, bool duplicate)
    {
        lock (_sync)
        {
            Count("dequeued_events");
            if (duplicate) { Count("duplicate_events"); }
            Depth(depth);
            if (marketEvent is not null
                && _queueItems.Remove(marketEvent, out var enqueuedAt))
            {
                ObserveOldestQueuedAge(enqueuedAt);
            }
        }
    }

    public void WriteCompleted(
        long start,
        bool waited,
        bool cancelled,
        MarketEvent? marketEvent = null)
    {
        var elapsed = _clock.GetElapsedTime(start).TotalMilliseconds;
        lock (_sync)
        {
            if (waited)
            {
                Count("channel_backpressure_waits");
                Observe("channel_write_wait", elapsed);
                _totalChannelWaitMs += elapsed;
                _longestWait = Math.Max(_longestWait, elapsed);
                if (elapsed > 1000) { Anomaly("Backpressure", () => new { WaitMs = elapsed, Depth = _depth }); }
            }
            if (cancelled)
            {
                Count("cancelled_writes");
                if (marketEvent is not null)
                {
                    _queueItems.Remove(marketEvent);
                }
            }
        }
    }

    public long AnalysisStarted(IReadOnlyCollection<MarketEvent> events)
    {
        var start = _clock.GetTimestamp();
        lock (_sync)
        {
            Count("events_analyzed", events.Count);
            foreach (var marketEvent in events)
            {
                if (_events.TryGetValue(marketEvent, out var timing))
                {
                    Observe("creation_to_analysis",
                        _clock.GetElapsedTime(timing.CreatedTimestamp, start).TotalMilliseconds);
                }
            }
        }
        return start;
    }

    public void PersistenceCompleted(long analysisStart, long persistenceStart, int events)
    {
        lock (_sync)
        {
            Count("persistence_acknowledged_events", events);
            Count("persistence_batches");
            Observe("analysis_to_persistence", _clock.GetElapsedTime(analysisStart).TotalMilliseconds);
            var duration = _clock.GetElapsedTime(persistenceStart).TotalMilliseconds;
            Observe("persistence_batch", duration);
            if (duration > 1000) { Anomaly("Persistence", () => new { DurationMs = duration, Events = events }); }
        }
    }

    public void PersistenceFailed(int events)
    {
        lock (_sync)
        {
            Count("persistence_failures");
            Count("persistence_failed_events", events);
        }
    }

    public void MarketSituationPersistenceCompleted(
        MarketSituationPersistenceMetrics metrics,
        double elapsedMs)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        lock (_sync)
        {
            _marketSituationWrites++;
            _marketSituationSuccessfulWrites++;
            _marketSituationElapsedMs += elapsedMs;
            _marketSituationMaximumElapsedMs =
                Math.Max(_marketSituationMaximumElapsedMs, elapsedMs);
            _maximumCandidateCount =
                Math.Max(_maximumCandidateCount, metrics.CandidateCount);
            _maximumCompactAssessmentBytes =
                Math.Max(_maximumCompactAssessmentBytes, metrics.CompactAssessmentBytes);
            _maximumMemberBatchCount =
                Math.Max(_maximumMemberBatchCount, metrics.MemberBatchCount);
            _candidateSetsCreated += metrics.CandidateSetCreated ? 1 : 0;
            _candidateSetsReused += metrics.CandidateSetCreated ? 0 : 1;
            _candidateSourcesCreated += metrics.CandidateSourcesCreated ? 1 : 0;
            _candidateMembersInserted += metrics.MembersInserted;
            _compactAssessmentsPersisted += metrics.AssessmentCreated ? 1 : 0;
        }

        if (metrics.CandidateCount >= 100_000)
        {
            Anomaly("LargeMarketSituationCandidateSet", () => new
            {
                metrics.CandidateCount,
                metrics.MemberBatchCount,
                metrics.CompactAssessmentBytes
            });
        }
    }

    public void MarketSituationPersistenceFailed(
        string candidateSetId,
        int candidateCount,
        int compactAssessmentBytes,
        double elapsedMs,
        string failureCategory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(candidateSetId);
        lock (_sync)
        {
            _marketSituationWrites++;
            _marketSituationFailedWrites++;
            _marketSituationElapsedMs += elapsedMs;
            _marketSituationMaximumElapsedMs =
                Math.Max(_marketSituationMaximumElapsedMs, elapsedMs);
            _maximumCandidateCount = Math.Max(_maximumCandidateCount, candidateCount);
            _maximumCompactAssessmentBytes =
                Math.Max(_maximumCompactAssessmentBytes, compactAssessmentBytes);
        }

        var boundedCategory = SafeText(failureCategory);
        var candidateSetShort = SafeText(
            candidateSetId[..Math.Min(12, candidateSetId.Length)]);
        Anomaly("MarketSituationPersistenceFailure", () => new
        {
            Category = boundedCategory,
            CandidateSetId = candidateSetShort,
            CandidateCount = candidateCount,
            CompactAssessmentBytes = compactAssessmentBytes,
            ElapsedMs = elapsedMs
        });
    }

    public void PriorSessionWarmupCompleted(PriorSessionWarmupOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        lock (_sync)
        {
            _warmupsCompleted++;
            if (outcome.Status == PriorSessionWarmupStatus.CompleteUsable)
            {
                _warmupsCompleteUsable++;
            }
            else
            {
                _warmupsFallback++;
            }

            if (outcome.Status == PriorSessionWarmupStatus.AuthenticationFailure)
            {
                _warmupsAuthenticationFailure++;
            }
            if (outcome.Status == PriorSessionWarmupStatus.EntitlementFailure)
            {
                _warmupsEntitlementFailure++;
            }
            if (outcome.Status == PriorSessionWarmupStatus.TimedOut)
            {
                _warmupsTimedOut++;
            }
            if (outcome.Status == PriorSessionWarmupStatus.ProviderFailure)
            {
                _warmupsProviderFailure++;
            }
            _maximumWarmupPages =
                Math.Max(_maximumWarmupPages, outcome.PagesRetrieved ?? 0);
            _maximumWarmupDuplicates =
                Math.Max(_maximumWarmupDuplicates, outcome.DuplicateRecordsIgnored ?? 0);
            _latestPriorSessionReadyAtUtc = _clock.GetUtcNow();
        }
    }

    public void MultiSessionStructuralWarmupStarted(
        MultiSessionStructuralWarmupOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        lock (_sync)
        {
            _multiSessionStructuralStarted++;
            _activeMultiSessionStructuralWarmups++;
            _maximumChannelDepthDuringMultiSessionWarmup =
                Math.Max(_maximumChannelDepthDuringMultiSessionWarmup, _depth);
        }
    }

    public void MultiSessionStructuralWarmupCompleted(
        MultiSessionStructuralWarmupResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var outcome = result.Outcome;
        var accounting = outcome.Accounting;
        var assessmentBytes = result.Assessment is null
            ? 0
            : Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(
                result.Assessment,
                JsonSerializerOptions.Web));
        lock (_sync)
        {
            _multiSessionStructuralCompleted++;
            _activeMultiSessionStructuralWarmups =
                Math.Max(0, _activeMultiSessionStructuralWarmups - 1);
            if (outcome.Status == MultiSessionHistoricalReconstructionStatus.Available)
            {
                _multiSessionStructuralAvailable++;
                _latestStructuralAvailableAtUtc = _clock.GetUtcNow();
            }
            else
            {
                _multiSessionStructuralFailed++;
            }

            if (outcome.Status == MultiSessionHistoricalReconstructionStatus.Cancelled)
            {
                _multiSessionStructuralCancelled++;
            }

            _maximumMultiSessionStructuralElapsedMs = Math.Max(
                _maximumMultiSessionStructuralElapsedMs,
                (outcome.CompletedAtUtc - outcome.StartedAtUtc).TotalMilliseconds);
            _maximumMultiSessionSessionsRequested =
                Math.Max(_maximumMultiSessionSessionsRequested, outcome.HistoricalSessionIds.Count);
            if (accounting is not null)
            {
                _maximumMultiSessionSessionsReconstructed = Math.Max(
                    _maximumMultiSessionSessionsReconstructed,
                        outcome.Progress?.CompletedSessionCount
                        ?? outcome.HistoricalSessions?.Count(item =>
                            item.CompletedSummaryExists)
                        ?? accounting.PivotsProducedPerSession.Count);
                _totalMultiSessionHistoricalRecordsProcessed +=
                    accounting.NormalizedRecordsRetrieved;
                _maximumPivotsPerSession =
                    Math.Max(
                        _maximumPivotsPerSession,
                        accounting.PivotsProducedPerSession.DefaultIfEmpty().Max());
                _maximumCompactSessionSummaryBytes = Math.Max(
                    _maximumCompactSessionSummaryBytes,
                    accounting.CompactPivotBytesPerSession.DefaultIfEmpty().Max());
                _peakMultiSessionRawSessionsRetained = Math.Max(
                    _peakMultiSessionRawSessionsRetained,
                    accounting.PeakRawSessionsRetained);
            }

            _maximumFinalMultiSessionAssessmentBytes =
                Math.Max(_maximumFinalMultiSessionAssessmentBytes, assessmentBytes);
            if (result.Assessment is not null)
            {
                _maximumFinalMultiSessionZones = Math.Max(
                    _maximumFinalMultiSessionZones,
                    result.Assessment.SupportZones.Count
                    + result.Assessment.ResistanceZones.Count);
            }

            var terminal = CreateMultiSessionStructuralTerminalDiagnostic(result);
            var key = (terminal.Symbol, terminal.CurrentSessionId);
            _multiSessionStructuralTerminalOutcomes[key] = terminal;
            while (_multiSessionStructuralTerminalOutcomes.Count
                > MaximumMultiSessionStructuralTerminalOutcomes)
            {
                var oldest = _multiSessionStructuralTerminalOutcomes
                    .OrderBy(item => item.Value.CompletedAtUtc)
                    .ThenBy(item => item.Key.Symbol, StringComparer.Ordinal)
                    .ThenBy(item => item.Key.SessionId, StringComparer.Ordinal)
                    .First();
                _multiSessionStructuralTerminalOutcomes.Remove(oldest.Key);
            }
        }
    }

    private static MultiSessionStructuralTerminalDiagnostic
        CreateMultiSessionStructuralTerminalDiagnostic(
            MultiSessionStructuralWarmupResult result)
    {
        var outcome = result.Outcome;
        var assessment = result.Assessment;
        var sessions = outcome.HistoricalSessions ?? [];
        return new MultiSessionStructuralTerminalDiagnostic(
            outcome.Scope.Symbol,
            outcome.Scope.CurrentSessionId,
            outcome.Status.ToString(),
            outcome.Reason,
            outcome.CalendarId,
            outcome.HistoricalSessionIds.ToArray(),
            outcome.StartedAtUtc,
            outcome.CompletedAtUtc,
            assessment?.Id,
            assessment?.AssessmentAsOfUtc,
            assessment?.EvidenceKnownAtUtc,
            assessment?.Completeness.Status.ToString(),
            assessment?.Completeness.Reason,
            assessment?.Trend.State.ToString(),
            assessment?.SupportZones.Count ?? 0,
            assessment?.ResistanceZones.Count ?? 0,
            outcome.Scope.DefinitionVersion,
            outcome.Scope.ScannerConfigurationVersion,
            sessions
                .OrderBy(item => item.StartUtc)
                .ThenBy(item => item.EndUtc)
                .ThenBy(item => item.SessionId, StringComparer.Ordinal)
                .Select(item => new MultiSessionStructuralSessionDiagnostic(
                    item.SessionId,
                    item.PreviousSessionId,
                    item.StartUtc,
                    item.EndUtc,
                    item.Completeness.ToString(),
                    item.DeclaresCompleteCoverage,
                    item.HasKnownGaps,
                    item.High,
                    item.Low,
                    item.EvidenceKnownAtUtc,
                    item.HistoricalProvider,
                    item.HistoricalFeed,
                    item.HistoricalSourceKind,
                    item.PivotCount,
                    item.CompactPivotEstimatedBytes,
                    item.Relationship,
                    (item.Stage ?? outcome.Progress?.CurrentStage
                        ?? MultiSessionHistoricalReconstructionStage.AwaitingSession).ToString(),
                    (item.LastCompletedStage ?? outcome.Progress?.LastCompletedStage)?.ToString(),
                    (item.TerminalStatus ?? outcome.Status).ToString(),
                    item.TerminalReason,
                    item.PagesProcessed,
                    item.RecordsProcessed,
                    item.DuplicateRecordsIgnored,
                    item.ElapsedMilliseconds,
                    item.CompletedSummaryExists))
                .ToArray(),
            (outcome.Progress?.CurrentStage
                ?? (outcome.Status == MultiSessionHistoricalReconstructionStatus.Pending
                    ? MultiSessionHistoricalReconstructionStage.Pending
                    : MultiSessionHistoricalReconstructionStage.Completed)).ToString(),
            outcome.Progress?.LastCompletedStage?.ToString(),
            outcome.Progress?.CurrentSessionRelationship,
            outcome.Progress?.CurrentSessionId,
            outcome.Progress?.CompletedSessionCount
                ?? sessions.Count(item => item.CompletedSummaryExists),
            outcome.Progress?.CrossSessionEvaluationStarted ?? assessment is not null,
            outcome.Progress?.AssessmentProduced ?? assessment is not null,
            outcome.Progress?.PersistenceStarted ?? false,
            outcome.Progress?.PersistenceCompleted ?? false,
            outcome.Progress?.PersistenceFailureCode,
            outcome.Accounting?.NormalizedRecordsRetrieved,
            outcome.Progress?.CompletedSessionCount
                ?? sessions.Count(item => item.CompletedSummaryExists),
            outcome.Accounting?.PivotsProduced,
            outcome.Accounting?.CompactPivotEstimatedBytes);
    }

    public void ProcessingFailed()
    {
        lock (_sync) { Count("processing_failures"); }
    }

    public void ShutdownDrainStarted()
    {
        lock (_sync)
        {
            _shutdownDrainStatus = "InProgress";
            _shutdownDrainFailure = null;
        }
    }

    public bool ShutdownDrainCompleted()
    {
        lock (_sync)
        {
            if (Value("accepted_events") != Value("dequeued_events")
                || Value("events_analyzed")
                    != Value("accepted_events") - Value("duplicate_events")
                || Value("accepted_events") != Value("duplicate_events")
                + Value("persistence_acknowledged_events")
                || Value("persistence_failures") != 0
                || Value("processing_failures") != 0)
            {
                _shutdownDrainStatus = "Failed";
                _shutdownDrainFailure =
                    "Accepted work did not reconcile with dequeue, duplicate, analysis, and persistence accounting.";
                return false;
            }

            _shutdownDrainStatus = "Completed";
            _shutdownDrainFailure = null;
            return true;
        }
    }

    public void ShutdownDrainFailed(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        lock (_sync)
        {
            _shutdownDrainStatus = "Failed";
            _shutdownDrainFailure = reason;
            RecordShutdownTriggerLocked(ShutdownTrigger.ApplicationFailure);
        }
    }

    public void ShutdownDrainTimedOut()
    {
        lock (_sync)
        {
            _shutdownDrainStatus = "TimedOut";
            _shutdownDrainFailure =
                "The graceful shutdown timeout expired before accepted work completed.";
            RecordShutdownTriggerLocked(ShutdownTrigger.GracefulDrainTimeout);
        }
    }

    public void ConfigureRun(int configuredDurationSeconds, string? applicationLogPath)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(configuredDurationSeconds);
        lock (_sync)
        {
            _configuredDurationSeconds = configuredDurationSeconds;
            _applicationLogPath = applicationLogPath;
        }
    }

    // Records the cause at the moment it is observed; the trigger is never inferred from runtime.
    // A requested stop (duration or operator) is kept unless a later abnormal outcome
    // (drain timeout or failure) supersedes it; every recorded cause stays in the event history.
    public void RecordShutdownTrigger(ShutdownTrigger trigger)
    {
        lock (_sync) { RecordShutdownTriggerLocked(trigger); }
    }

    public void ShutdownRequested()
    {
        lock (_sync) { _shutdownRequestedUtc ??= _clock.GetUtcNow(); }
    }

    private void RecordShutdownTriggerLocked(ShutdownTrigger trigger)
    {
        if (trigger == ShutdownTrigger.Unknown) { return; }
        var now = _clock.GetUtcNow();
        _shutdownRequestedUtc ??= now;
        if (_shutdownEvents.Count < MaximumShutdownEvents)
        {
            _shutdownEvents.Add(new(trigger.ToString(), now));
        }
        static bool Abnormal(ShutdownTrigger? value) =>
            value is ShutdownTrigger.ApplicationFailure or ShutdownTrigger.GracefulDrainTimeout;
        if (_shutdownTrigger is null || (Abnormal(trigger) && !Abnormal(_shutdownTrigger)))
        {
            _shutdownTrigger = trigger;
        }
    }

    public void ReconnectAttempt()
    {
        lock (_sync) { Count("reconnect_attempts"); }
    }

    public LiveValidationSnapshot Snapshot()
    {
        lock (_sync)
        {
            var runtimeSeconds = _clock.GetElapsedTime(_started).TotalSeconds;
            var terminalOutcome = _terminalOutcome?.Read();
            var durationRequirementMet = _configuredDurationSeconds is null
                or <= 0
                || runtimeSeconds >= _configuredDurationSeconds.Value;
            var drainReconciled = _channelCapacity == 0
                || _shutdownDrainStatus == "Completed"
                    && Value("accepted_events") == Value("duplicate_events")
                        + Value("persistence_acknowledged_events");
            var currentOldestQueuedEventAgeMs = _queueItems.Count == 0
                ? 0
                : Math.Max(
                    0,
                    _queueItems.Values.Max(enqueuedAt =>
                        (_clock.GetUtcNow() - enqueuedAt).TotalMilliseconds));
            _maximumOldestQueuedEventAgeMs =
                Math.Max(_maximumOldestQueuedEventAgeMs, currentOldestQueuedEventAgeMs);
            return new LiveValidationSnapshot(
                _startedUtc, _clock.GetUtcNow(), runtimeSeconds,
                _session, _feed, _requestedSymbols.ToArray(), _tradeSymbols.ToArray(), _quoteSymbols.ToArray(),
                Value("connection_attempts"), Value("connections_opened"), Value("reconnect_attempts"), Value("messages_received"),
                Value("market_data_messages"), Value("canonical_events_produced"),
                Value("trades_produced"), Value("quotes_produced"), Value("parser_failures"),
                Value("accepted_events"), Value("dequeued_events"), Value("duplicate_events"),
                Value("events_analyzed"), Value("processing_failures"),
                Value("persistence_acknowledged_events"),
                Value("persistence_batches"), Value("persistence_failures"),
                Value("persistence_failed_events"),
                Value("channel_backpressure_waits"), Value("cancelled_writes"), _depth, _maxDepth,
                _longestWait, Value("zero_ask_quotes"), Value("unattributed_metadata_events"),
                Value("dropped_transitions"), _shutdownDrainStatus, _shutdownDrainFailure,
                Math.Max(0, Value("accepted_events") - Value("duplicate_events")
                    - Value("persistence_acknowledged_events")),
                _timings.ToDictionary(pair => pair.Key, pair => pair.Value.Distribution.Summary()),
                _transitions.ToArray(), _metadata.Values.ToArray(),
                _configuredDurationSeconds, (_shutdownTrigger ?? ShutdownTrigger.Unknown).ToString(),
                _shutdownRequestedUtc, _shutdownEvents.ToArray(), _applicationLogPath,
                terminalOutcome,
                durationRequirementMet,
                terminalOutcome is { ValidationSuccessful: true, Expected: true }
                    && durationRequirementMet
                    && drainReconciled,
                _channelCapacity,
                _channelCapacityReached,
                _totalChannelWaitMs,
                _maximumOldestQueuedEventAgeMs,
                currentOldestQueuedEventAgeMs,
                _transitions.Count == 0 ? "Unknown" : _transitions[^1].State,
                new MarketSituationPersistenceDiagnosticSummary(
                    _marketSituationWrites,
                    _marketSituationSuccessfulWrites,
                    _marketSituationFailedWrites,
                    _marketSituationElapsedMs,
                    _marketSituationMaximumElapsedMs,
                    _maximumCandidateCount,
                    _maximumCompactAssessmentBytes,
                    _maximumMemberBatchCount,
                    _candidateSetsCreated,
                    _candidateSetsReused,
                    _candidateSourcesCreated,
                    _candidateMembersInserted,
                    _compactAssessmentsPersisted),
                new PriorSessionWarmupDiagnosticSummary(
                    _warmupsCompleted,
                    _warmupsCompleteUsable,
                    _warmupsFallback,
                    _warmupsAuthenticationFailure,
                    _warmupsEntitlementFailure,
                    _warmupsTimedOut,
                    _warmupsProviderFailure,
                    _maximumWarmupPages,
                    _maximumWarmupDuplicates),
                new MultiSessionStructuralDiagnosticSummary(
                    _multiSessionStructuralStarted,
                    _multiSessionStructuralCompleted,
                    _multiSessionStructuralAvailable,
                    _multiSessionStructuralFailed,
                    _multiSessionStructuralCancelled,
                    _maximumMultiSessionStructuralElapsedMs,
                    _maximumChannelDepthDuringMultiSessionWarmup,
                    _latestPriorSessionReadyAtUtc,
                    _latestStructuralAvailableAtUtc,
                    _maximumMultiSessionSessionsRequested,
                    _maximumMultiSessionSessionsReconstructed,
                    _totalMultiSessionHistoricalRecordsProcessed,
                    _maximumPivotsPerSession,
                    _maximumCompactSessionSummaryBytes,
                    _peakMultiSessionRawSessionsRetained,
                    _maximumFinalMultiSessionAssessmentBytes,
                    _maximumFinalMultiSessionZones,
                    _multiSessionStructuralTerminalOutcomes.Values
                        .OrderBy(item => item.CompletedAtUtc)
                        .ThenBy(item => item.Symbol, StringComparer.Ordinal)
                        .ThenBy(item => item.CurrentSessionId, StringComparer.Ordinal)
                        .ToArray()));
        }
    }

    private void Depth(int depth)
    {
        _depth = depth;
        _maxDepth = Math.Max(_maxDepth, depth);
        if (_activeMultiSessionStructuralWarmups > 0)
        {
            _maximumChannelDepthDuringMultiSessionWarmup = Math.Max(
                _maximumChannelDepthDuringMultiSessionWarmup,
                depth);
        }
        if (_channelCapacity > 0 && depth >= _channelCapacity)
        {
            var newlyReached = !_channelCapacityReached;
            _channelCapacityReached = true;
            if (newlyReached)
            {
                Anomaly("ChannelCapacityReached", () => new
                {
                    Capacity = _channelCapacity,
                    Depth = depth
                });
            }
        }
    }

    private void ObserveOldestQueuedAge(DateTimeOffset enqueuedAt)
    {
        var age = Math.Max(0, (_clock.GetUtcNow() - enqueuedAt).TotalMilliseconds);
        _maximumOldestQueuedEventAgeMs =
            Math.Max(_maximumOldestQueuedEventAgeMs, age);
    }

    private long Value(string name) => _counts.GetValueOrDefault(name);

    private void Count(string name, long count = 1)
    {
        _counts[name] = Value(name) + count;
        _counters[name].Add(count, new KeyValuePair<string, object?>("provider", "Alpaca"));
    }

    private void Observe(string name, double value)
    {
        var timing = _timings[name];
        timing.Distribution.Add(value);
        timing.Instrument.Record(value, new KeyValuePair<string, object?>("provider", "Alpaca"));
    }

    private void Anomaly(string category, Func<object> detail)
    {
        var now = _clock.GetUtcNow();
        var timestamp = _clock.GetTimestamp();
        if (_lastAnomaly.TryGetValue(category, out var last)
            && _clock.GetElapsedTime(last, timestamp) < TimeSpan.FromMinutes(1))
        {
            return;
        }
        _lastAnomaly[category] = timestamp;
        if (_log is not null)
        {
            _log(System.Text.Json.JsonSerializer.Serialize(new { Category = category, Utc = now, Detail = detail() }));
        }
    }

    private static DiagnosticSample Sample(MarketEvent marketEvent, EventDiagnosticTiming timing) => new(
        timing.ConnectionId, SafeText(marketEvent.Symbol), marketEvent is QuoteEvent ? "Quote" : "Trade",
        marketEvent.EventTimeUtc, marketEvent.ReceivedTimeUtc, timing.MessageReceivedTimeUtc,
        timing.ParsedTimeUtc, MarketEventIdentity.Create(marketEvent), timing.Metadata);

    public static string SafeText(string value) =>
        new(value.Take(64).Where(character => !char.IsControl(character)).ToArray());

    public void Dispose() => _meter.Dispose();

    private sealed class Distribution
    {
        private static readonly double[] PositiveBounds =
        [
            0, .01, .05, .1, .25, .5, 1, 2, 5, 10, 20, 50, 100, 200, 500,
            1000, 2000, 5000, 10000, 30000, 60000, 120000, 300000, 600000,
            1800000, 3600000
        ];
        private static readonly double[] Bounds = PositiveBounds.Where(value => value > 0)
            .Reverse().Select(value => -value).Concat(PositiveBounds).ToArray();
        private readonly long[] _buckets = new long[Bounds.Length + 1];
        private long _count;
        private long _above1000;
        private long _above5000;
        private long _above10000;
        private long _above15000;
        private double _min = double.PositiveInfinity;
        private double _max = double.NegativeInfinity;

        public void Add(double value)
        {
            var index = Array.BinarySearch(Bounds, value);
            _buckets[index < 0 ? ~index : index]++;
            _count++;
            if (value > 1000) { _above1000++; }
            if (value > 5000) { _above5000++; }
            if (value > 10000) { _above10000++; }
            if (value > 15000) { _above15000++; }
            _min = Math.Min(_min, value);
            _max = Math.Max(_max, value);
        }

        public TimingSummary Summary()
        {
            if (_count == 0) { return new(0, null, null, null, null, null, null); }
            var median = Quantile(.5);
            var p95 = Quantile(.95);
            return new(_count, _min, _max, median.Lower, median.Upper, p95.Lower, p95.Upper,
                _above1000, _above5000, _above10000, _above15000);
        }

        private (double Lower, double Upper) Quantile(double percentile)
        {
            var target = (long)Math.Ceiling(_count * percentile);
            long total = 0;
            for (var index = 0; index < _buckets.Length; index++)
            {
                total += _buckets[index];
                if (total >= target)
                {
                    return (index == 0 ? _min : Math.Max(_min, Bounds[index - 1]),
                        index == Bounds.Length ? _max : Math.Min(_max, Bounds[index]));
                }
            }
            throw new InvalidOperationException("Diagnostic histogram count is inconsistent.");
        }
    }
}
