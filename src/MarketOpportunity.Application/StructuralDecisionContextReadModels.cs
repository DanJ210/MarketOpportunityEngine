using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MarketOpportunity.Domain;

namespace MarketOpportunity.Application;

public sealed record StructuralDecisionDataHealthReadModel(
    MarketDataHealthStatus FeedStatus,
    string Source,
    MarketDataCoverage Coverage,
    string? Feed,
    bool HasUnresolvedDataGap,
    DateTimeOffset? LatestEventTimeUtc,
    DateTimeOffset? LatestReceivedTimeUtc,
    TimeSpan? ReceiveAge,
    bool? HasRequiredData,
    bool? IsQuoteValid,
    bool? IsPriceDataValid,
    bool? HasCompleteSessionData,
    TimeSpan? QuoteAge,
    DataQualityStatus? DataQuality,
    string Status,
    string Explanation);

public sealed record StructuralDecisionPriorContextReadModel(
    PriorSessionWarmupStatus Status,
    string Reason,
    string? PriorSessionId,
    DateOnly? PriorSessionTradingDate,
    PriorSessionContextStatus? Completeness,
    bool? PaginationExhausted,
    string HistoricalProvider,
    string HistoricalFeed,
    string HistoricalSourceKind,
    string DefinitionVersion);

public sealed record StructuralDecisionStructureReadModel(
    MultiSessionHistoricalReconstructionStatus Status,
    string Reason,
    MultiSessionStructuralTrendState TrendState,
    string TrendExplanation,
    int HistoricalSessionCount,
    int SupportZoneCount,
    int ResistanceZoneCount,
    int OmittedSupportZoneCount,
    int OmittedResistanceZoneCount,
    DateTimeOffset? EvidenceKnownAtUtc,
    DateTimeOffset? AvailableAtUtc,
    string DefinitionVersion,
    string ScannerConfigurationVersion);

public sealed record StructuralDecisionSituationReadModel(
    Guid AssessmentId,
    MarketSituationStatus Status,
    string? Reason,
    MarketSituationContextMode ContextMode,
    MarketSituationType? PrimarySituationType,
    Guid? PrimaryLevelId,
    decimal? PrimaryLevelPrice,
    decimal? CurrentReferencePrice,
    DateTimeOffset AsOfUtc,
    string DefinitionVersion,
    string ConfigurationVersion);

public sealed record StructuralDecisionReactionReadModel(
    Guid AssessmentId,
    MarketReactionStatus Status,
    MarketReactionType? Reaction,
    ImportantPriceLevelRole Role,
    Guid LevelId,
    decimal LevelPrice,
    DateTimeOffset AsOfUtc,
    string DefinitionVersion);

public sealed record StructuralDecisionOpportunityReadModel(
    Guid OpportunityId,
    string SetupType,
    SetupBias Bias,
    OpportunityClassification Classification,
    int QualityScore,
    OpportunityLifecycleState PublicationState,
    string PublicationReasonCode,
    DateTimeOffset AsOfUtc,
    DateTimeOffset ValidUntilUtc,
    string SetupDefinitionVersion,
    string ConfigurationVersion);

public sealed record StructuralDecisionCandidateReadModel(
    Guid TrackedOpportunityId,
    Guid PlanId,
    TrackedOpportunityStatus TrackedStatus,
    PreTradeReadinessState State,
    PreTradeReadinessReason Reason,
    TradeDirection Direction,
    PriceZone? EntryZone,
    decimal? CurrentPrice,
    decimal? DistanceToEntry,
    decimal? DistanceToEntryRiskMultiple,
    decimal? InvalidationPrice,
    decimal? Target1Price,
    decimal? RewardRiskRatioTarget1,
    DateTimeOffset AsOfUtc,
    string ReadinessDefinitionVersion);

public sealed record StructuralDecisionContextReadModel(
    string DefinitionVersion,
    string Symbol,
    string? CurrentSessionId,
    string PrimaryStatus,
    string SecondaryStatus,
    StructuralDecisionDataHealthReadModel DataHealth,
    StructuralDecisionPriorContextReadModel? PriorContext,
    StructuralDecisionStructureReadModel? MultiSessionStructure,
    StructuralDecisionSituationReadModel? MarketSituation,
    IReadOnlyList<StructuralDecisionReactionReadModel> MarketReactions,
    StructuralDecisionOpportunityReadModel? Opportunity,
    StructuralDecisionCandidateReadModel? Candidate,
    DateTimeOffset? AsOfUtc,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<string> ProvenanceSummary);

public static class StructuralDecisionContextReadModelFactory
{
    public const string DefinitionVersion = "structural-decision-context-v1";
    public const int MaximumSerializedBytes = 32 * 1024;
    public const int MaximumReactionSummaries = 4;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() }
        };

    public static IReadOnlyList<StructuralDecisionContextReadModel> From(
        ScannerReadModel scanner,
        IEnumerable<string>? configuredSymbols = null)
    {
        ArgumentNullException.ThrowIfNull(scanner);

        var latestResults = scanner.Results
            .GroupBy(item => (
                Symbol: item.Features.Symbol,
                SessionId: item.Features.SessionId))
            .Select(group => group.OrderByDescending(item => item.Features.AsOfUtc).First())
            .ToArray();
        var scopes = latestResults
            .Select(item => (item.Features.Symbol, SessionId: (string?)item.Features.SessionId))
            .Concat((scanner.PriorSessionWarmups ?? [])
                .Select(item => (item.Scope.Symbol, SessionId: (string?)item.Scope.CurrentSessionId)))
            .Concat((scanner.StructuralContexts ?? [])
                .Select(item => (
                    item.Outcome.Scope.Symbol,
                    SessionId: (string?)item.Outcome.Scope.CurrentSessionId)))
            .GroupBy(item => item.Symbol, StringComparer.OrdinalIgnoreCase)
            .SelectMany(group => group
                .GroupBy(item => item.SessionId, StringComparer.Ordinal)
                .Select(scope => (Symbol: group.Key, SessionId: scope.Key)))
            .ToDictionary(
                item => CreateScopeKey(item.Symbol, item.SessionId),
                item => item,
                StringComparer.Ordinal);

        foreach (var symbol in configuredSymbols ?? [])
        {
            if (string.IsNullOrWhiteSpace(symbol))
            {
                continue;
            }

            var normalized = symbol.Trim().ToUpperInvariant();
            if (!scopes.Values.Any(item =>
                    item.Symbol.Equals(normalized, StringComparison.OrdinalIgnoreCase)))
            {
                scopes.Add(CreateScopeKey(normalized, null), (normalized, null));
            }
        }

        return scopes.Values
            .Select(scope => FromScope(scanner, scope.Symbol, scope.SessionId))
            .OrderBy(item => item.Symbol, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.CurrentSessionId, StringComparer.Ordinal)
            .ToArray();
    }

    public static StructuralDecisionContextReadModel FromScope(
        ScannerReadModel scanner,
        string symbol,
        string? currentSessionId)
    {
        ArgumentNullException.ThrowIfNull(scanner);
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);

        var result = scanner.Results
            .Where(item => item.Features.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase))
            .Where(item => currentSessionId is null
                || item.Features.SessionId.Equals(currentSessionId, StringComparison.Ordinal))
            .OrderByDescending(item => item.Features.AsOfUtc)
            .FirstOrDefault();
        var prior = (scanner.PriorSessionWarmups ?? [])
            .Where(item => item.Scope.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase))
            .Where(item => currentSessionId is null
                || item.Scope.CurrentSessionId.Equals(currentSessionId, StringComparison.Ordinal))
            .OrderByDescending(item => item.ContextCompleteness == PriorSessionContextStatus.Available)
            .ThenBy(item => item.Scope.CurrentSessionId, StringComparer.Ordinal)
            .LastOrDefault();
        var structural = (scanner.StructuralContexts ?? [])
            .Where(item => item.Outcome.Scope.Symbol.Equals(
                symbol,
                StringComparison.OrdinalIgnoreCase))
            .Where(item => currentSessionId is null
                || item.Outcome.Scope.CurrentSessionId.Equals(
                    currentSessionId,
                    StringComparison.Ordinal))
            .OrderBy(item => item.Outcome.CompletedAtUtc)
            .LastOrDefault();

        var exactSessionId = currentSessionId
            ?? result?.Features.SessionId
            ?? prior?.Scope.CurrentSessionId
            ?? structural?.Outcome.Scope.CurrentSessionId;
        if (result is not null
            && exactSessionId is not null
            && !result.Features.SessionId.Equals(exactSessionId, StringComparison.Ordinal))
        {
            result = null;
        }
        if (prior is not null
            && exactSessionId is not null
            && !prior.Scope.CurrentSessionId.Equals(exactSessionId, StringComparison.Ordinal))
        {
            prior = null;
        }
        if (structural is not null
            && exactSessionId is not null
            && !structural.Outcome.Scope.CurrentSessionId.Equals(
                exactSessionId,
                StringComparison.Ordinal))
        {
            structural = null;
        }

        var structuralSummary = structural is null
            ? null
            : StructuralContextReadModelFactory.Summary(structural);
        var reactions = ProjectReactions(result);
        var dataHealth = ProjectDataHealth(scanner.Status, result);
        var primaryStatus = PrimaryStatus(dataHealth, result, structuralSummary, prior);
        var secondaryStatus = SecondaryStatus(result, structuralSummary, reactions);
        var updatedAtUtc = Latest(
            result?.Features.AsOfUtc,
            result?.Publication.EvaluatedAtUtc,
            structural?.Outcome.CompletedAtUtc,
            structuralSummary?.AvailableAtUtc,
            scanner.Status.LatestReceivedTimeUtc,
            scanner.Status.LatestEventTimeUtc)
            ?? DateTimeOffset.UnixEpoch;
        var context = new StructuralDecisionContextReadModel(
            DefinitionVersion,
            symbol.ToUpperInvariant(),
            exactSessionId,
            primaryStatus,
            secondaryStatus,
            dataHealth,
            ProjectPriorContext(prior),
            ProjectStructure(structuralSummary),
            ProjectSituation(result?.MarketSituation),
            reactions,
            ProjectOpportunity(result),
            ProjectCandidate(result),
            result?.Features.AsOfUtc ?? structuralSummary?.EvidenceKnownAtUtc,
            updatedAtUtc,
            ProjectProvenance(scanner.Status, prior, structural));
        EnsureBounded(context);
        return context;
    }

    public static int SerializedBytes(StructuralDecisionContextReadModel readModel) =>
        Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(readModel, JsonOptions));

    private static StructuralDecisionDataHealthReadModel ProjectDataHealth(
        ScannerStatus status,
        ScannerAnalysisResult? result)
    {
        var unhealthy = status.HasUnresolvedDataGap
            || status.FeedStatus is MarketDataHealthStatus.Stale
                or MarketDataHealthStatus.Offline
                or MarketDataHealthStatus.Error
                or MarketDataHealthStatus.Connecting;
        var (state, explanation) = unhealthy
            ? ("Suspended", status.HasUnresolvedDataGap
                ? "An unresolved market-data gap prevents current presentation."
                : $"Market-data health is {status.FeedStatus}.")
            : result is not null
                && (!result.Features.HasRequiredData
                    || !result.Features.IsQuoteValid
                    || !result.Features.IsPriceDataValid
                    || result.Features.DataQuality != DataQualityStatus.Good)
                ? ("Incomplete", "The latest exact-scope analysis has incomplete or invalid data.")
                : ("Current", status.FeedStatus == MarketDataHealthStatus.Recorded
                    ? "Recorded fixture analysis is available."
                    : "Current live market-data health is available.");
        return new(
            status.FeedStatus,
            status.Source,
            status.Capabilities?.Coverage ?? MarketDataCoverage.ProviderDefined,
            status.Capabilities?.Feed,
            status.HasUnresolvedDataGap,
            status.LatestEventTimeUtc,
            status.LatestReceivedTimeUtc,
            status.ReceiveAge,
            result?.Features.HasRequiredData,
            result?.Features.IsQuoteValid,
            result?.Features.IsPriceDataValid,
            result?.Features.HasCompleteSessionData,
            result?.Features.QuoteAge,
            result?.Features.DataQuality,
            state,
            explanation);
    }

    private static StructuralDecisionPriorContextReadModel? ProjectPriorContext(
        PriorSessionWarmupOutcome? prior) =>
        prior is null
            ? null
            : new(
                prior.Status,
                prior.Reason,
                prior.Scope.PriorSessionId,
                prior.PriorSessionTradingDate,
                prior.ContextCompleteness,
                prior.PaginationExhausted,
                prior.Scope.HistoricalProvider,
                prior.Scope.HistoricalFeed,
                prior.Scope.HistoricalSourceKind,
                prior.Scope.PriorContextDefinitionVersion);

    private static StructuralDecisionStructureReadModel? ProjectStructure(
        StructuralContextSummaryReadModel? summary) =>
        summary is null
            ? null
            : new(
                summary.Status,
                summary.Reason,
                summary.TrendState,
                summary.TrendExplanation,
                summary.HistoricalSessionCount,
                summary.SupportZoneCount,
                summary.ResistanceZoneCount,
                summary.OmittedSupportZoneCount,
                summary.OmittedResistanceZoneCount,
                summary.EvidenceKnownAtUtc,
                summary.AvailableAtUtc,
                summary.DefinitionVersion,
                summary.ScannerConfigurationVersion);

    private static StructuralDecisionSituationReadModel? ProjectSituation(
        MarketSituationReadModel? situation)
    {
        if (situation is null)
        {
            return null;
        }

        var primary = situation.PrimarySituation;
        var level = primary?.Side switch
        {
            MarketSituationSide.Support => situation.NearestSupportLevel,
            MarketSituationSide.Resistance => situation.NearestResistanceLevel,
            _ => null
        };
        return new(
            situation.Id,
            situation.Status,
            situation.UnavailableReason,
            situation.ContextMode,
            primary?.SituationType,
            primary?.LevelId,
            level?.Price,
            situation.CurrentReferencePrice,
            situation.AsOfUtc,
            situation.DefinitionVersion,
            situation.ConfigurationVersion);
    }

    private static IReadOnlyList<StructuralDecisionReactionReadModel> ProjectReactions(
        ScannerAnalysisResult? result) =>
        (result?.MarketReactions ?? [])
            .OrderByDescending(item => item.Assessment.AsOfUtc)
            .Take(MaximumReactionSummaries)
            .Select(item => new StructuralDecisionReactionReadModel(
                item.Assessment.Id,
                item.Assessment.Status,
                item.Assessment.Reaction,
                item.Episode.Role,
                item.Episode.LevelId,
                item.Episode.LevelPrice,
                item.Assessment.AsOfUtc,
                item.Assessment.DefinitionVersion))
            .ToArray();

    private static StructuralDecisionOpportunityReadModel? ProjectOpportunity(
        ScannerAnalysisResult? result) =>
        result is null
            ? null
            : new(
                result.Opportunity.Id,
                result.Opportunity.SetupType,
                result.Opportunity.Bias,
                result.Opportunity.Classification,
                result.Opportunity.QualityScore,
                result.Publication.State,
                result.Publication.ReasonCode,
                result.Opportunity.AsOfUtc,
                result.Opportunity.ValidUntilUtc,
                result.Opportunity.SetupDefinitionVersion,
                result.Opportunity.ConfigurationVersion);

    private static StructuralDecisionCandidateReadModel? ProjectCandidate(
        ScannerAnalysisResult? result)
    {
        if (result?.Readiness is not { } readiness)
        {
            return null;
        }

        var projection = PreTradeReadinessReadModel.From(result)!;
        return new(
            projection.TrackedOpportunityId,
            projection.PlanId,
            projection.TrackedStatus,
            projection.State,
            projection.Reason,
            projection.Direction,
            projection.EntryZone,
            projection.CurrentPrice,
            projection.DistanceToEntry,
            projection.DistanceToEntryRiskMultiple,
            projection.InvalidationPrice,
            projection.Target1Price,
            projection.RewardRiskRatioTarget1,
            projection.AsOfUtc,
            projection.ReadinessDefinitionVersion);
    }

    private static string PrimaryStatus(
        StructuralDecisionDataHealthReadModel health,
        ScannerAnalysisResult? result,
        StructuralContextSummaryReadModel? structural,
        PriorSessionWarmupOutcome? prior)
    {
        if (health.Status != "Current")
        {
            return health.Status.ToUpperInvariant();
        }

        if (structural?.Status == MultiSessionHistoricalReconstructionStatus.Available)
        {
            return $"{structural.TrendState.ToString().ToUpperInvariant()} · 3 COMPLETE SESSIONS";
        }

        if (result?.MarketSituation?.PrimarySituation is { } situation)
        {
            return FormatSituation(situation.SituationType);
        }

        if (result is null
            && structural?.Status == MultiSessionHistoricalReconstructionStatus.Pending)
        {
            return "WARMING STRUCTURAL CONTEXT";
        }

        if (result is null && prior?.Status == PriorSessionWarmupStatus.Pending)
        {
            return "WARMING PRIOR-SESSION CONTEXT";
        }

        return result is null
            ? "WAITING FOR ANALYSIS"
            : "CURRENT-SESSION ANALYSIS";
    }

    private static string SecondaryStatus(
        ScannerAnalysisResult? result,
        StructuralContextSummaryReadModel? structural,
        IReadOnlyList<StructuralDecisionReactionReadModel> reactions)
    {
        var latestConfirmed = reactions.FirstOrDefault(item =>
            item.Status == MarketReactionStatus.Confirmed && item.Reaction is not null);
        if (latestConfirmed is not null)
        {
            return FormatName(latestConfirmed.Reaction!.Value.ToString());
        }

        if (result?.MarketSituation?.PrimarySituation is { } primary
            && structural?.Status == MultiSessionHistoricalReconstructionStatus.Available)
        {
            return FormatSituation(primary.SituationType);
        }

        if (result?.Readiness is { } readiness)
        {
            return FormatName(readiness.Assessment.State.ToString());
        }

        if (structural?.Status == MultiSessionHistoricalReconstructionStatus.Pending)
        {
            return "Structural context is warming.";
        }

        return "No eligible candidate plan is pinned for tracking.";
    }

    private static IReadOnlyList<string> ProjectProvenance(
        ScannerStatus status,
        PriorSessionWarmupOutcome? prior,
        MultiSessionStructuralWarmupResult? structural)
    {
        var provenance = new List<string>
        {
            $"Live provider: {status.Source}",
            $"Live feed: {status.Capabilities?.Feed ?? "Unknown"}"
        };
        if (prior is not null)
        {
            provenance.Add(
                $"Prior source: {prior.Scope.HistoricalProvider}/{prior.Scope.HistoricalFeed}");
        }
        if (structural is not null)
        {
            provenance.Add(
                $"Structural source: {structural.Outcome.Scope.HistoricalProvider}/" +
                $"{structural.Outcome.Scope.HistoricalFeed}");
        }
        return provenance;
    }

    private static void EnsureBounded(StructuralDecisionContextReadModel readModel)
    {
        var bytes = SerializedBytes(readModel);
        if (bytes > MaximumSerializedBytes)
        {
            throw new InvalidOperationException(
                $"Structural decision context is {bytes} bytes; the operational limit is " +
                $"{MaximumSerializedBytes} bytes.");
        }
    }

    private static string CreateScopeKey(string symbol, string? sessionId) =>
        $"{symbol.ToUpperInvariant()}\u001f{sessionId ?? string.Empty}";

    private static DateTimeOffset? Latest(params DateTimeOffset?[] values) =>
        values.Where(value => value.HasValue).Max();

    private static string FormatSituation(MarketSituationType situation) =>
        FormatName(situation.ToString());

    private static string FormatName(string value)
    {
        var builder = new StringBuilder(value.Length + 8);
        for (var index = 0; index < value.Length; index++)
        {
            if (index > 0 && char.IsUpper(value[index]))
            {
                builder.Append(' ');
            }
            builder.Append(index == 0 ? char.ToUpperInvariant(value[index]) : value[index]);
        }
        return builder.ToString();
    }
}
