using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MarketOpportunity.Domain;

namespace MarketOpportunity.Application;

public sealed record MultiSessionHistoricalSessionProjection(
    string SessionId,
    string? PreviousSessionId,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    StructuralSessionCompleteness Completeness,
    bool DeclaresCompleteCoverage,
    bool HasKnownGaps,
    decimal? High,
    decimal? Low,
    DateTimeOffset? EvidenceKnownAtUtc,
    string HistoricalProvider,
    string HistoricalFeed,
    string HistoricalSourceKind,
    int? PivotCount,
    long? CompactPivotEstimatedBytes,
    string? Relationship = null,
    MultiSessionHistoricalReconstructionStage? Stage = null,
    MultiSessionHistoricalReconstructionStage? LastCompletedStage = null,
    MultiSessionHistoricalReconstructionStatus? TerminalStatus = null,
    string? TerminalReason = null,
    int? PagesProcessed = null,
    long? RecordsProcessed = null,
    int? DuplicateRecordsIgnored = null,
    double? ElapsedMilliseconds = null,
    bool CompletedSummaryExists = false);

public sealed record StructuralContextProvenanceReadModel(
    string LiveProvider,
    string LiveFeed,
    string HistoricalProvider,
    string HistoricalFeed,
    string HistoricalSourceKind,
    string? CalendarId);

public sealed record StructuralReconstructionProgressReadModel(
    MultiSessionHistoricalReconstructionStage CurrentStage,
    MultiSessionHistoricalReconstructionStage? LastCompletedStage,
    string? CurrentSessionRelationship,
    string? CurrentSessionId,
    int CompletedSessionCount,
    bool CrossSessionEvaluationStarted,
    bool AssessmentProduced,
    bool PersistenceStarted,
    bool PersistenceCompleted,
    string? PersistenceFailureCode);

public sealed record StructuralHistoricalSessionReadModel(
    string SessionId,
    string? PreviousSessionId,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    StructuralSessionCompleteness Completeness,
    bool DeclaresCompleteCoverage,
    bool HasKnownGaps,
    decimal? High,
    decimal? Low,
    DateTimeOffset? EvidenceKnownAtUtc,
    string HistoricalProvider,
    string HistoricalFeed,
    string HistoricalSourceKind,
    int? PivotCount,
    long? CompactPivotEstimatedBytes,
    string? Relationship,
    MultiSessionHistoricalReconstructionStage? Stage,
    MultiSessionHistoricalReconstructionStage? LastCompletedStage,
    MultiSessionHistoricalReconstructionStatus? TerminalStatus,
    string? TerminalReason,
    int? PagesProcessed,
    long? RecordsProcessed,
    int? DuplicateRecordsIgnored,
    double? ElapsedMilliseconds,
    bool CompletedSummaryExists);

public sealed record StructuralCompletenessReadModel(
    StructuralAssessmentCompleteness? Status,
    bool IsContiguous,
    bool HasUniformProvenance,
    int AvailableSessionCount,
    int RequiredSessionCount,
    IReadOnlyList<string> RequiredSessionIds,
    string Explanation);

public sealed record StructuralTrendIntervalReadModel(
    string EarlierSessionId,
    string LaterSessionId,
    StructuralIntervalTrend State,
    decimal EarlierHigh,
    decimal LaterHigh,
    decimal EarlierLow,
    decimal LaterLow);

public sealed record StructuralTrendReadModel(
    MultiSessionStructuralTrendState State,
    string Explanation,
    DateTimeOffset? EvidenceKnownAtUtc,
    IReadOnlyList<StructuralTrendIntervalReadModel> Intervals);

public sealed record StructuralEligibilityReasonReadModel(
    StructuralEligibilityReason Reason,
    string Explanation);

public sealed record StructuralObservationReadModel(
    Guid ObservationId,
    string SourceSessionId,
    StructuralRole Role,
    StructuralObservationKind Kind,
    StructuralEligibilityReason EligibilityReason,
    decimal Price,
    Guid? SourceSwingId,
    string? OriginEventIdentity,
    string? ConfirmationEventIdentity,
    DateTimeOffset? CandidateEventTimeUtc,
    DateTimeOffset? ConfirmedAtEventTimeUtc,
    DateTimeOffset EvidenceKnownAtUtc,
    string HistoricalProvider,
    string HistoricalFeed,
    string HistoricalSourceKind);

public sealed record StructuralZoneReadModel(
    Guid ZoneId,
    StructuralRole Role,
    decimal LowerBound,
    decimal UpperBound,
    IReadOnlyList<string> SourceSessionIds,
    int DistinctSourceSessionCount,
    int TotalObservationCount,
    int OmittedObservationCount,
    IReadOnlyList<StructuralEligibilityReasonReadModel> EligibilityReasons,
    IReadOnlyList<StructuralObservationReadModel> RepresentativeObservations,
    DateTimeOffset EvidenceKnownAtUtc,
    string DefinitionVersion);

public sealed record StructuralContextReadModel(
    string Symbol,
    string CurrentSessionId,
    MultiSessionHistoricalReconstructionStatus Status,
    string Reason,
    Guid? AssessmentId,
    string DefinitionVersion,
    string ScannerConfigurationVersion,
    DateTimeOffset? AssessmentAsOfUtc,
    DateTimeOffset? EvidenceKnownAtUtc,
    DateTimeOffset WarmupStartedAtUtc,
    DateTimeOffset? WarmupCompletedAtUtc,
    DateTimeOffset? AvailableAtUtc,
    StructuralCompletenessReadModel Completeness,
    IReadOnlyList<StructuralHistoricalSessionReadModel> HistoricalSessions,
    StructuralTrendReadModel Trend,
    IReadOnlyList<StructuralZoneReadModel> SupportZones,
    IReadOnlyList<StructuralZoneReadModel> ResistanceZones,
    int OmittedSupportZoneCount,
    int OmittedResistanceZoneCount,
    StructuralContextProvenanceReadModel Provenance,
    StructuralReconstructionProgressReadModel Progress);

public sealed record StructuralContextSummaryReadModel(
    string Symbol,
    string CurrentSessionId,
    MultiSessionHistoricalReconstructionStatus Status,
    string Reason,
    Guid? AssessmentId,
    MultiSessionStructuralTrendState TrendState,
    string TrendExplanation,
    DateTimeOffset? EvidenceKnownAtUtc,
    DateTimeOffset? AvailableAtUtc,
    int HistoricalSessionCount,
    int SupportZoneCount,
    int ResistanceZoneCount,
    int OmittedSupportZoneCount,
    int OmittedResistanceZoneCount,
    string DefinitionVersion,
    string ScannerConfigurationVersion);

public static class StructuralContextReadModelFactory
{
    public const int MaximumSerializedBytes = 32 * 1024;
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() }
        };

    public static MultiSessionHistoricalSessionProjection ProjectSession(
        StructuralSessionSummary summary,
        MultiSessionHistoricalSessionProgress? progress = null)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var compactPivots = summary.CompactPivots;
        return new MultiSessionHistoricalSessionProjection(
            summary.SessionId,
            summary.PreviousSessionId,
            summary.StartUtc,
            summary.EndUtc,
            summary.Completeness,
            summary.DeclaresCompleteCoverage,
            summary.HasKnownGaps,
            summary.High,
            summary.Low,
            summary.EvidenceKnownAtUtc,
            summary.HistoricalProvider,
            summary.HistoricalFeed,
            summary.HistoricalSourceKind,
            progress?.PivotsProduced
                ?? (summary.Completeness == StructuralSessionCompleteness.Available
                    ? compactPivots?.Pivots.Count ?? summary.ConfirmablePivots.Count
                    : null),
            progress?.CompactPivotEstimatedBytes
                ?? (summary.Completeness == StructuralSessionCompleteness.Available
                    ? compactPivots?.EstimatedBytes
                    : null),
            progress?.Relationship,
            progress?.Stage,
            progress?.LastCompletedStage,
            progress?.TerminalStatus,
            progress?.TerminalReason,
            progress?.PagesProcessed,
            progress?.RecordsProcessed,
            progress?.DuplicateRecordsIgnored,
            progress?.ElapsedMilliseconds,
            progress?.CompletedSummaryExists
                ?? (summary.Completeness == StructuralSessionCompleteness.Available
                    && summary.DeclaresCompleteCoverage
                    && !summary.HasKnownGaps));
    }

    public static StructuralContextReadModel From(
        MultiSessionStructuralWarmupResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var outcome = result.Outcome;
        var assessment = result.Assessment;
        var completedAt = outcome.Status == MultiSessionHistoricalReconstructionStatus.Pending
            ? (DateTimeOffset?)null
            : outcome.CompletedAtUtc;
        var availableAt = outcome.Status == MultiSessionHistoricalReconstructionStatus.Available
            ? outcome.CompletedAtUtc
            : (DateTimeOffset?)null;
        var historicalSessions = HistoricalSessions(result);
        var trend = assessment?.Trend;
        var trendState = trend?.State ?? MultiSessionStructuralTrendState.Insufficient;
        var mapped = new StructuralContextReadModel(
            outcome.Scope.Symbol,
            outcome.Scope.CurrentSessionId,
            outcome.Status,
            outcome.Reason,
            assessment?.Id,
            outcome.Scope.DefinitionVersion,
            outcome.Scope.ScannerConfigurationVersion,
            assessment?.AssessmentAsOfUtc,
            assessment?.EvidenceKnownAtUtc,
            outcome.StartedAtUtc,
            completedAt,
            availableAt,
            Completeness(assessment, historicalSessions, outcome.Reason),
            historicalSessions,
            Trend(trendState, trend),
            assessment?.SupportZones.Select(ToReadModel).ToArray()
                ?? [],
            assessment?.ResistanceZones.Select(ToReadModel).ToArray()
                ?? [],
            assessment?.OmittedSupportZoneCount ?? 0,
            assessment?.OmittedResistanceZoneCount ?? 0,
            new StructuralContextProvenanceReadModel(
                outcome.Scope.LiveProvider,
                outcome.Scope.LiveFeed,
                outcome.Scope.HistoricalProvider,
                outcome.Scope.HistoricalFeed,
                outcome.Scope.HistoricalSourceKind,
                outcome.CalendarId),
            Progress(outcome));
        return EnsureBounded(mapped);
    }

    public static StructuralContextSummaryReadModel Summary(
        MultiSessionStructuralWarmupResult result)
    {
        var readModel = From(result);
        return new StructuralContextSummaryReadModel(
            readModel.Symbol,
            readModel.CurrentSessionId,
            readModel.Status,
            readModel.Reason,
            readModel.AssessmentId,
            readModel.Trend.State,
            readModel.Trend.Explanation,
            readModel.EvidenceKnownAtUtc,
            readModel.AvailableAtUtc,
            readModel.HistoricalSessions.Count,
            readModel.SupportZones.Count,
            readModel.ResistanceZones.Count,
            readModel.OmittedSupportZoneCount,
            readModel.OmittedResistanceZoneCount,
            readModel.DefinitionVersion,
            readModel.ScannerConfigurationVersion);
    }

    public static int SerializedBytes(StructuralContextReadModel readModel) =>
        Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(readModel, JsonOptions));

    public static string ExplainTrend(MultiSessionStructuralTrendState state) =>
        state switch
        {
            MultiSessionStructuralTrendState.Bullish =>
                "The completed historical sessions show higher highs and higher lows across both session-to-session comparisons.",
            MultiSessionStructuralTrendState.Bearish =>
                "The completed historical sessions show lower highs and lower lows across both session-to-session comparisons.",
            MultiSessionStructuralTrendState.Range =>
                "Historical session highs and lows remain within the configured structural equality tolerance across both comparisons.",
            MultiSessionStructuralTrendState.Conflicting =>
                "Historical highs and lows do not form a consistent directional structure.",
            MultiSessionStructuralTrendState.Transitioning =>
                "The most recent completed-session relationship differs from the preceding completed-session relationship.",
            _ =>
                "Three complete contiguous historical sessions are not available for multi-session trend analysis."
        };

    public static string ExplainEligibility(StructuralEligibilityReason reason) =>
        reason switch
        {
            StructuralEligibilityReason.CompleteSessionExtreme =>
                "A complete-session extreme contributes exact high or low structural evidence.",
            StructuralEligibilityReason.RecurringConfirmedSwingAcrossDistinctSessions =>
                "Confirmed structural observations recur across multiple distinct complete sessions.",
            _ => "The structural observation meets an approved multi-session eligibility rule."
        };

    private static StructuralHistoricalSessionReadModel[] HistoricalSessions(
        MultiSessionStructuralWarmupResult result)
    {
        if (result.Outcome.HistoricalSessions is { Count: > 0 } sessions)
        {
            return sessions
                .OrderBy(item => item.StartUtc)
                .ThenBy(item => item.EndUtc)
                .ThenBy(item => item.SessionId, StringComparer.Ordinal)
                .Select(item => new StructuralHistoricalSessionReadModel(
                    item.SessionId,
                    item.PreviousSessionId,
                    item.StartUtc,
                    item.EndUtc,
                    item.Completeness,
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
                    item.Stage,
                    item.LastCompletedStage,
                    item.TerminalStatus,
                    item.TerminalReason,
                    item.PagesProcessed,
                    item.RecordsProcessed,
                    item.DuplicateRecordsIgnored,
                    item.ElapsedMilliseconds,
                    item.CompletedSummaryExists))
                .ToArray();
        }

        return result.Outcome.HistoricalSessionIds
            .Select((sessionId, index) => new StructuralHistoricalSessionReadModel(
                sessionId,
                index == 0 ? null : result.Outcome.HistoricalSessionIds[index - 1],
                null,
                null,
                StructuralSessionCompleteness.Insufficient,
                false,
                false,
                null,
                null,
                null,
                result.Outcome.Scope.HistoricalProvider,
                result.Outcome.Scope.HistoricalFeed,
                result.Outcome.Scope.HistoricalSourceKind,
                null,
                null,
                $"D-{result.Outcome.HistoricalSessionIds.Count - index}",
                MultiSessionHistoricalReconstructionStage.AwaitingSession,
                null,
                MultiSessionHistoricalReconstructionStatus.Pending,
                null,
                null,
                null,
                null,
                null,
                false))
            .ToArray();
    }

    private static StructuralReconstructionProgressReadModel Progress(
        MultiSessionStructuralWarmupOutcome outcome)
    {
        var progress = outcome.Progress
            ?? new MultiSessionHistoricalReconstructionProgress(
                outcome.Status == MultiSessionHistoricalReconstructionStatus.Pending
                    ? MultiSessionHistoricalReconstructionStage.Pending
                    : MultiSessionHistoricalReconstructionStage.Completed,
                null,
                null,
                null,
                outcome.HistoricalSessions?.Count(item =>
                        item.Completeness == StructuralSessionCompleteness.Available)
                    ?? 0,
                outcome.Status == MultiSessionHistoricalReconstructionStatus.Available,
                outcome.Status == MultiSessionHistoricalReconstructionStatus.Available,
                false,
                false);
        return new StructuralReconstructionProgressReadModel(
            progress.CurrentStage,
            progress.LastCompletedStage,
            progress.CurrentSessionRelationship,
            progress.CurrentSessionId,
            progress.CompletedSessionCount,
            progress.CrossSessionEvaluationStarted,
            progress.AssessmentProduced,
            progress.PersistenceStarted,
            progress.PersistenceCompleted,
            progress.PersistenceFailureCode);
    }

    private static StructuralCompletenessReadModel Completeness(
        MultiSessionStructuralAssessment? assessment,
        IReadOnlyList<StructuralHistoricalSessionReadModel> sessions,
        string reason)
    {
        var completeness = assessment?.Completeness;
        var required = completeness?.RequiredSessionIds
            ?? sessions.Select(item => item.SessionId).ToArray();
        return new StructuralCompletenessReadModel(
            completeness?.Status,
            completeness?.IsContiguous ?? false,
            completeness?.HasUniformProvenance ?? false,
            sessions.Count(item =>
                item.Completeness == StructuralSessionCompleteness.Available
                && item.DeclaresCompleteCoverage
                && !item.HasKnownGaps),
            3,
            required,
            completeness?.Reason ?? reason);
    }

    private static StructuralTrendReadModel Trend(
        MultiSessionStructuralTrendState state,
        MultiSessionStructuralTrend? trend) =>
        new(
            state,
            ExplainTrend(state),
            trend?.EvidenceKnownAtUtc,
            trend?.Intervals.Select(item => new StructuralTrendIntervalReadModel(
                    item.EarlierSessionId,
                    item.LaterSessionId,
                    item.State,
                    item.EarlierHigh,
                    item.LaterHigh,
                    item.EarlierLow,
                    item.LaterLow))
                .ToArray()
            ?? []);

    private static StructuralZoneReadModel ToReadModel(StructuralZone zone) =>
        new(
            zone.Id,
            zone.Role,
            zone.LowerBound,
            zone.UpperBound,
            zone.SourceSessionIds,
            zone.DistinctSessionCount,
            zone.TotalObservationCount,
            zone.OmittedObservationCount,
            zone.EligibilityReasons
                .Distinct()
                .OrderBy(item => item)
                .Select(reason => new StructuralEligibilityReasonReadModel(
                    reason,
                    ExplainEligibility(reason)))
                .ToArray(),
            zone.RepresentativeObservations.Select(ToReadModel).ToArray(),
            zone.EvidenceKnownAtUtc,
            zone.DefinitionVersion);

    private static StructuralObservationReadModel ToReadModel(
        StructuralObservation observation) =>
        new(
            observation.Id,
            observation.SourceSessionId,
            observation.Role,
            observation.Kind,
            observation.EligibilityReason,
            observation.Price,
            observation.SourceSwingId,
            observation.OriginEventIdentity,
            observation.ConfirmationEventIdentity,
            observation.CandidateEventTimeUtc,
            observation.ConfirmedAtEventTimeUtc,
            observation.EvidenceKnownAtUtc,
            observation.HistoricalProvider,
            observation.HistoricalFeed,
            observation.HistoricalSourceKind);

    private static StructuralContextReadModel EnsureBounded(
        StructuralContextReadModel readModel)
    {
        var bytes = SerializedBytes(readModel);
        if (bytes <= MaximumSerializedBytes)
        {
            return readModel;
        }

        var supportZones = readModel.SupportZones.ToArray();
        var resistanceZones = readModel.ResistanceZones.ToArray();
        var omittedSupportZoneCount = readModel.OmittedSupportZoneCount;
        var omittedResistanceZoneCount = readModel.OmittedResistanceZoneCount;
        var bounded = readModel;

        while (bytes > MaximumSerializedBytes)
        {
            var removableRepresentative = supportZones
                .Select((zone, index) => (zone, index, Role: StructuralRole.Support))
                .Concat(resistanceZones.Select((zone, index) =>
                    (zone, index, Role: StructuralRole.Resistance)))
                .Where(item => item.zone.RepresentativeObservations.Count > 0)
                .OrderByDescending(item => item.zone.RepresentativeObservations.Count)
                .ThenBy(item => item.Role)
                .ThenBy(item => item.index)
                .FirstOrDefault();
            if (removableRepresentative.zone is not null)
            {
                var shortenedZone = removableRepresentative.zone with
                {
                    RepresentativeObservations = removableRepresentative.zone
                        .RepresentativeObservations
                        .Take(removableRepresentative.zone.RepresentativeObservations.Count - 1)
                        .ToArray(),
                    OmittedObservationCount =
                        removableRepresentative.zone.OmittedObservationCount + 1
                };
                if (removableRepresentative.Role == StructuralRole.Support)
                {
                    supportZones[removableRepresentative.index] = shortenedZone;
                }
                else
                {
                    resistanceZones[removableRepresentative.index] = shortenedZone;
                }
            }
            else if (supportZones.Length > 0 || resistanceZones.Length > 0)
            {
                if (supportZones.Length >= resistanceZones.Length)
                {
                    supportZones = supportZones[..^1];
                    omittedSupportZoneCount++;
                }
                else
                {
                    resistanceZones = resistanceZones[..^1];
                    omittedResistanceZoneCount++;
                }
            }
            else
            {
                throw new InvalidOperationException(
                    $"Structural context read model is {bytes} bytes; the operational limit is " +
                    $"{MaximumSerializedBytes} bytes.");
            }

            bounded = readModel with
            {
                SupportZones = supportZones,
                ResistanceZones = resistanceZones,
                OmittedSupportZoneCount = omittedSupportZoneCount,
                OmittedResistanceZoneCount = omittedResistanceZoneCount
            };
            bytes = SerializedBytes(bounded);
        }

        return bounded;
    }
}
