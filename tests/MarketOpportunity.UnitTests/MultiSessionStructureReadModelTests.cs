using System.Text;
using System.Text.Json;
using MarketOpportunity.Application;
using MarketOpportunity.Domain;
using MarketOpportunity.Infrastructure;

namespace MarketOpportunity.UnitTests;

public sealed class MultiSessionStructureReadModelTests
{
    [Theory]
    [InlineData(MultiSessionStructuralTrendState.Bullish, "higher highs and higher lows")]
    [InlineData(MultiSessionStructuralTrendState.Bearish, "lower highs and lower lows")]
    [InlineData(MultiSessionStructuralTrendState.Range, "structural equality tolerance")]
    [InlineData(MultiSessionStructuralTrendState.Conflicting, "consistent directional structure")]
    [InlineData(MultiSessionStructuralTrendState.Transitioning, "differs from the preceding")]
    [InlineData(MultiSessionStructuralTrendState.Insufficient, "Three complete contiguous")]
    public void Trend_explanations_match_the_implemented_descriptive_semantics(
        MultiSessionStructuralTrendState state,
        string expected)
    {
        var explanation = StructuralContextReadModelFactory.ExplainTrend(state);

        Assert.Contains(expected, explanation, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("confidence", explanation, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("profit", explanation, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("likely", explanation, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Available_result_projects_bounded_chronological_sessions_and_exact_evidence()
    {
        var result = CreateResult(
            MultiSessionStructuralTrendState.Bullish,
            MultiSessionHistoricalReconstructionStatus.Available);

        var readModel = StructuralContextReadModelFactory.From(result);

        Assert.Equal(result.Assessment!.Id, readModel.AssessmentId);
        Assert.Equal(
            ["D3", "D2", "D1"],
            readModel.HistoricalSessions.Select(item => item.SessionId));
        Assert.Equal(
            101.234567890123456789m,
            Assert.Single(readModel.SupportZones).LowerBound);
        Assert.Equal(
            result.Outcome.CompletedAtUtc,
            readModel.AvailableAtUtc);
        Assert.NotEqual(readModel.AvailableAtUtc, readModel.EvidenceKnownAtUtc);
        Assert.Equal("Alpaca", readModel.Provenance.HistoricalProvider);
        Assert.Equal("sip", readModel.Provenance.HistoricalFeed);
        Assert.Equal("historical-rest", readModel.Provenance.HistoricalSourceKind);
        Assert.Equal("iex", readModel.Provenance.LiveFeed);
        Assert.Equal(3, readModel.Completeness.AvailableSessionCount);
        var zone = Assert.Single(readModel.SupportZones);
        Assert.Equal(2, zone.DistinctSourceSessionCount);
        Assert.Contains(
            "multiple distinct complete sessions",
            zone.EligibilityReasons[0].Explanation,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal(
            readModel.AssessmentId,
            StructuralContextReadModelFactory.Summary(result).AssessmentId);
    }

    [Theory]
    [InlineData(MultiSessionHistoricalReconstructionStatus.Pending)]
    [InlineData(MultiSessionHistoricalReconstructionStatus.Unavailable)]
    [InlineData(MultiSessionHistoricalReconstructionStatus.Insufficient)]
    [InlineData(MultiSessionHistoricalReconstructionStatus.Partial)]
    [InlineData(MultiSessionHistoricalReconstructionStatus.Invalid)]
    [InlineData(MultiSessionHistoricalReconstructionStatus.Cancelled)]
    [InlineData(MultiSessionHistoricalReconstructionStatus.AuthenticationFailure)]
    [InlineData(MultiSessionHistoricalReconstructionStatus.EntitlementFailure)]
    [InlineData(MultiSessionHistoricalReconstructionStatus.LimitExceeded)]
    [InlineData(MultiSessionHistoricalReconstructionStatus.TimedOut)]
    [InlineData(MultiSessionHistoricalReconstructionStatus.ProviderFailure)]
    [InlineData(MultiSessionHistoricalReconstructionStatus.ReconstructionFailure)]
    public void Non_available_lifecycle_preserves_honest_status_and_completion_timing(
        MultiSessionHistoricalReconstructionStatus status)
    {
        var result = CreateResult(
            MultiSessionStructuralTrendState.Insufficient,
            status,
            availableAssessment: false);

        var readModel = StructuralContextReadModelFactory.From(result);

        Assert.Equal(status, readModel.Status);
        Assert.Null(readModel.AssessmentId);
        Assert.Null(readModel.AvailableAtUtc);
        if (status == MultiSessionHistoricalReconstructionStatus.Pending)
        {
            Assert.Null(readModel.WarmupCompletedAtUtc);
        }
        else
        {
            Assert.Equal(result.Outcome.CompletedAtUtc, readModel.WarmupCompletedAtUtc);
        }
        Assert.Equal(MultiSessionStructuralTrendState.Insufficient, readModel.Trend.State);
    }

    [Fact]
    public void Timed_out_projection_preserves_completed_sessions_and_unknown_unfinished_accounting()
    {
        var source = CreateResult(
            MultiSessionStructuralTrendState.Insufficient,
            MultiSessionHistoricalReconstructionStatus.TimedOut,
            availableAssessment: false);
        var sessions = source.Outcome.HistoricalSessions!
            .Select((session, index) =>
                index < 2
                    ? session with
                    {
                        Relationship = $"D-{3 - index}",
                        Stage = MultiSessionHistoricalReconstructionStage.Completed,
                        LastCompletedStage =
                            MultiSessionHistoricalReconstructionStage.SessionCompactReduction,
                        TerminalStatus =
                            MultiSessionHistoricalReconstructionStatus.Available,
                        Completeness = StructuralSessionCompleteness.Available,
                        DeclaresCompleteCoverage = true,
                        HasKnownGaps = false,
                        PagesProcessed = 2,
                        RecordsProcessed = 13,
                        DuplicateRecordsIgnored = 2,
                        CompletedSummaryExists = true
                    }
                    : session with
                    {
                        Relationship = "D-1",
                        Stage = MultiSessionHistoricalReconstructionStage.HistoricalRetrieval,
                        LastCompletedStage =
                            MultiSessionHistoricalReconstructionStage.SessionCompactReduction,
                        TerminalStatus =
                            MultiSessionHistoricalReconstructionStatus.TimedOut,
                        TerminalReason = "D-1 retrieval timed out.",
                        PivotCount = null,
                        CompactPivotEstimatedBytes = null,
                        PagesProcessed = null,
                        RecordsProcessed = null,
                        DuplicateRecordsIgnored = null,
                        CompletedSummaryExists = false
                    })
            .ToArray();
        var result = source with
        {
            Outcome = source.Outcome with
            {
                HistoricalSessions = sessions,
                Progress = new MultiSessionHistoricalReconstructionProgress(
                    MultiSessionHistoricalReconstructionStage.HistoricalRetrieval,
                    MultiSessionHistoricalReconstructionStage.SessionCompactReduction,
                    "D-1",
                    "D1",
                    2,
                    false,
                    false,
                    false,
                    false)
            }
        };

        var readModel = StructuralContextReadModelFactory.From(result);

        Assert.Equal(MultiSessionHistoricalReconstructionStatus.TimedOut, readModel.Status);
        Assert.Equal(
            MultiSessionHistoricalReconstructionStage.HistoricalRetrieval,
            readModel.Progress.CurrentStage);
        Assert.Equal(2, readModel.Progress.CompletedSessionCount);
        Assert.Equal(["D3", "D2", "D1"], readModel.HistoricalSessions.Select(item => item.SessionId));
        Assert.Equal(13, readModel.HistoricalSessions[0].RecordsProcessed);
        Assert.Null(readModel.HistoricalSessions[^1].RecordsProcessed);
        Assert.Null(readModel.HistoricalSessions[^1].PivotCount);
        Assert.Null(readModel.HistoricalSessions[^1].CompactPivotEstimatedBytes);
        Assert.False(readModel.HistoricalSessions[^1].CompletedSummaryExists);
        Assert.Empty(readModel.SupportZones);
        Assert.Empty(readModel.ResistanceZones);
        Assert.Equal(MultiSessionStructuralTrendState.Insufficient, readModel.Trend.State);
    }

    [Fact]
    public void One_hundred_thousand_internal_pivots_do_not_change_the_bounded_read_model_shape()
    {
        var compact = new CompactStructuralPivotSet(
            Enumerable.Range(0, 100_000)
                .Select(index => new CompactStructuralPivotCandidate(
                    Guid.NewGuid(),
                    StructuralRole.Support,
                    100m,
                    new DateTimeOffset(2026, 11, 30, 14, 30, 0, TimeSpan.Zero).AddTicks(index),
                    null,
                    $"origin-{index}",
                    null,
                    0,
                    0))
                .ToArray(),
            ["features-v16"],
            ["session-swing-fractal-v1"]);
        var small = CreateResult(
            MultiSessionStructuralTrendState.Bullish,
            MultiSessionHistoricalReconstructionStatus.Available,
            pivotCount: 3);
        var large = CreateResult(
            MultiSessionStructuralTrendState.Bullish,
            MultiSessionHistoricalReconstructionStatus.Available,
            pivotCount: compact.Pivots.Count,
            compactBytes: compact.EstimatedBytes);

        var smallRead = StructuralContextReadModelFactory.From(small);
        var largeRead = StructuralContextReadModelFactory.From(large);
        var smallJson = JsonSerializer.Serialize(smallRead, JsonSerializerOptions.Web);
        var largeJson = JsonSerializer.Serialize(largeRead, JsonSerializerOptions.Web);
        var smallBytes = Encoding.UTF8.GetByteCount(smallJson);
        var largeBytes = Encoding.UTF8.GetByteCount(largeJson);

        Assert.Equal(100_000, compact.Pivots.Count);
        Assert.Equal(smallRead.SupportZones.Count, largeRead.SupportZones.Count);
        Assert.Equal(
            smallRead.SupportZones.Sum(zone => zone.RepresentativeObservations.Count),
            largeRead.SupportZones.Sum(zone => zone.RepresentativeObservations.Count));
        Assert.InRange(smallBytes, 1, StructuralContextReadModelFactory.MaximumSerializedBytes);
        Assert.InRange(largeBytes, 1, StructuralContextReadModelFactory.MaximumSerializedBytes);
        Assert.InRange(largeBytes - smallBytes, 0, 128);
        Console.WriteLine(
            $"Structural read model bytes: small={smallBytes}, large100k={largeBytes}, " +
            $"budget={StructuralContextReadModelFactory.MaximumSerializedBytes}.");
        Assert.DoesNotContain("compactPivots", largeJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("confirmablePivots", largeJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("origin-99999", largeJson, StringComparison.Ordinal);
    }

    [Fact]
    public void Oversized_representative_projection_is_reduced_deterministically()
    {
        var result = CreateResult(
            MultiSessionStructuralTrendState.Bullish,
            MultiSessionHistoricalReconstructionStatus.Available);
        var assessment = result.Assessment!;
        var sourceZone = Assert.Single(assessment.SupportZones);
        var supportZones = Enumerable.Range(0, 3)
            .Select(index => CreateOversizedZone(
                sourceZone,
                StructuralRole.Support,
                90m + index,
                index))
            .ToArray();
        var resistanceZones = Enumerable.Range(0, 3)
            .Select(index => CreateOversizedZone(
                sourceZone,
                StructuralRole.Resistance,
                110m + index,
                index + 10))
            .ToArray();
        var oversized = result with
        {
            Assessment = assessment with
            {
                SupportZones = supportZones,
                ResistanceZones = resistanceZones
            }
        };

        var first = StructuralContextReadModelFactory.From(oversized);
        var second = StructuralContextReadModelFactory.From(oversized);
        var projectedZones = first.SupportZones.Concat(first.ResistanceZones).ToArray();
        var originalObservations = supportZones.Concat(resistanceZones)
            .SelectMany(item => item.RepresentativeObservations)
            .ToDictionary(item => item.Id);

        Assert.Equal(
            StructuralContextReadModelFactory.SerializedBytes(first),
            StructuralContextReadModelFactory.SerializedBytes(second));
        Assert.True(
            StructuralContextReadModelFactory.SerializedBytes(first)
            <= StructuralContextReadModelFactory.MaximumSerializedBytes);
        Assert.True(
            projectedZones.Sum(item => item.RepresentativeObservations.Count) < 54);
        Assert.All(projectedZones, zone =>
        {
            Assert.Equal(
                zone.TotalObservationCount,
                zone.RepresentativeObservations.Count + zone.OmittedObservationCount);
            Assert.All(zone.RepresentativeObservations, projected =>
            {
                var original = originalObservations[projected.ObservationId];
                Assert.Equal(original.OriginEventIdentity, projected.OriginEventIdentity);
                Assert.Equal(original.ConfirmationEventIdentity,
                    projected.ConfirmationEventIdentity);
            });
        });
    }

    [Fact]
    public void Persistence_projection_stays_bounded_without_removing_zones()
    {
        var result = CreateResult(
            MultiSessionStructuralTrendState.Bullish,
            MultiSessionHistoricalReconstructionStatus.Available);
        var sourceZone = Assert.Single(result.Assessment!.SupportZones);
        var assessment = result.Assessment with
        {
            SupportZones = Enumerable.Range(0, 3)
                .Select(index => CreateOversizedZone(
                    sourceZone,
                    StructuralRole.Support,
                    90m + index,
                    index))
                .ToArray(),
            ResistanceZones = Enumerable.Range(0, 3)
                .Select(index => CreateOversizedZone(
                    sourceZone,
                    StructuralRole.Resistance,
                    110m + index,
                    index + 10))
                .ToArray()
        };
        var fullJson = JsonSerializer.Serialize(assessment, JsonSerializerOptions.Web);

        var firstJson =
            MultiSessionStructurePersistenceSerializer.Serialize(assessment);
        var secondJson =
            MultiSessionStructurePersistenceSerializer.Serialize(assessment);
        var persisted = JsonSerializer.Deserialize<MultiSessionStructuralAssessment>(
            firstJson,
            JsonSerializerOptions.Web)!;
        var persistedZones = persisted.SupportZones.Concat(persisted.ResistanceZones).ToArray();

        Assert.True(
            Encoding.UTF8.GetByteCount(fullJson)
            > MultiSessionStructurePersistenceSerializer.MaximumAssessmentBytes);
        Assert.True(
            Encoding.UTF8.GetByteCount(firstJson)
            <= MultiSessionStructurePersistenceSerializer.MaximumAssessmentBytes);
        Assert.Equal(firstJson, secondJson);
        Assert.Equal(assessment.SupportZones.Select(item => item.Id),
            persisted.SupportZones.Select(item => item.Id));
        Assert.Equal(assessment.ResistanceZones.Select(item => item.Id),
            persisted.ResistanceZones.Select(item => item.Id));
        Assert.True(
            persistedZones.Sum(item => item.RepresentativeObservations.Count) < 54);
        Assert.All(persistedZones, zone =>
            Assert.Equal(
                zone.TotalObservationCount,
                zone.RepresentativeObservations.Count + zone.OmittedObservationCount));
    }

    internal static MultiSessionStructuralWarmupResult CreateResult(
        MultiSessionStructuralTrendState trendState,
        MultiSessionHistoricalReconstructionStatus status,
        bool availableAssessment = true,
        int pivotCount = 3,
        long compactBytes = 1024)
    {
        var asOfUtc = new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);
        var sessions = new[]
        {
            SessionProjection("D3", 27, pivotCount, compactBytes),
            SessionProjection("D2", 28, pivotCount, compactBytes),
            SessionProjection("D1", 29, pivotCount, compactBytes)
        };
        if (status == MultiSessionHistoricalReconstructionStatus.Available)
        {
            sessions = sessions.Select(item => item with
            {
                Completeness = StructuralSessionCompleteness.Available,
                DeclaresCompleteCoverage = true
            }).ToArray();
        }
        MultiSessionStructuralAssessment? assessment = null;
        if (availableAssessment)
        {
            var observation = new StructuralObservation(
                Guid.NewGuid(),
                "AAPL",
                "D3",
                StructuralRole.Support,
                StructuralObservationKind.CompleteSessionLow,
                StructuralEligibilityReason.RecurringConfirmedSwingAcrossDistinctSessions,
                101.234567890123456789m,
                Guid.NewGuid(),
                "origin-a",
                "confirmation-a",
                asOfUtc.AddDays(-4),
                asOfUtc.AddDays(-4).AddMinutes(2),
                asOfUtc.AddDays(-1),
                "Alpaca",
                "sip",
                "historical-rest",
                "features-v16",
                "session-swing-fractal-v1");
            var zone = new StructuralZone(
                Guid.NewGuid(),
                StructuralRole.Support,
                101.234567890123456789m,
                101.250000000000000000m,
                observation.EvidenceKnownAtUtc,
                ["D3", "D2"],
                [observation],
                [StructuralEligibilityReason.RecurringConfirmedSwingAcrossDistinctSessions],
                2,
                2,
                1,
                "multi-session-structure-v1",
                "scanner-config-v20");
            assessment = new MultiSessionStructuralAssessment(
                Guid.NewGuid(),
                "AAPL",
                "current-session",
                "D1",
                asOfUtc,
                observation.EvidenceKnownAtUtc,
                "multi-session-structure-v1",
                "scanner-config-v20",
                ["D3", "D2", "D1"],
                new MultiSessionStructuralCompleteness(
                    StructuralAssessmentCompleteness.Available,
                    true,
                    true,
                    ["D3", "D2", "D1"],
                    "Three complete contiguous historical sessions are available."),
                new MultiSessionStructuralTrend(
                    trendState,
                    trendState == MultiSessionStructuralTrendState.Bullish
                        ?
                        [
                            Interval("D3", "D2", StructuralIntervalTrend.Bullish),
                            Interval("D2", "D1", StructuralIntervalTrend.Bullish)
                        ]
                        : [],
                    observation.EvidenceKnownAtUtc),
                [zone],
                [],
                2,
                1);
        }

        return new MultiSessionStructuralWarmupResult(
            assessment,
            new MultiSessionStructuralWarmupOutcome(
                new MultiSessionStructuralWarmupScope(
                    "AAPL",
                    "current-session",
                    "Alpaca",
                    "iex",
                    "Alpaca",
                    "sip",
                    "historical-rest",
                    "multi-session-structure-v1",
                    "scanner-config-v20"),
                status,
                status == MultiSessionHistoricalReconstructionStatus.Available
                    ? "Three complete contiguous historical sessions are available."
                    : "Synthetic structural lifecycle result.",
                "calendar-v1",
                ["D3", "D2", "D1"],
                null,
                asOfUtc.AddSeconds(-5),
                asOfUtc,
                sessions));
    }

    private static MultiSessionHistoricalSessionProjection SessionProjection(
        string sessionId,
        int day,
        int pivotCount,
        long compactBytes)
    {
        var start = new DateTimeOffset(2026, 11, day, 14, 30, 0, TimeSpan.Zero);
        var end = start.AddHours(6.5);
        return new MultiSessionHistoricalSessionProjection(
            sessionId,
            sessionId switch
            {
                "D2" => "D3",
                "D1" => "D2",
                _ => null
            },
            start,
            end,
            StructuralSessionCompleteness.Insufficient,
            false,
            false,
            110m,
            100m,
            end,
            "Alpaca",
            "sip",
            "historical-rest",
            pivotCount,
            compactBytes);
    }

    private static StructuralTrendInterval Interval(
        string earlier,
        string later,
        StructuralIntervalTrend state) =>
        new(
            earlier,
            later,
            state,
            100m,
            101m,
            90m,
            91m);

    private static StructuralZone CreateOversizedZone(
        StructuralZone source,
        StructuralRole role,
        decimal lowerBound,
        int identityPrefix)
    {
        var observations = Enumerable.Range(0, 9)
            .Select(index =>
            {
                var original = source.RepresentativeObservations[0];
                return original with
                {
                    Id = Guid.NewGuid(),
                    Role = role,
                    Kind = role == StructuralRole.Support
                        ? StructuralObservationKind.RecurringConfirmedSwingLow
                        : StructuralObservationKind.RecurringConfirmedSwingHigh,
                    SourceSessionId = $"D{3 - index / 3}",
                    Price = lowerBound + index * 0.0001m,
                    SourceSwingId = Guid.NewGuid(),
                    OriginEventIdentity =
                        $"{identityPrefix}-{index}-" + new string('o', 1_200),
                    ConfirmationEventIdentity =
                        $"{identityPrefix}-{index}-" + new string('c', 1_200)
                };
            })
            .ToArray();
        return source with
        {
            Id = Guid.NewGuid(),
            Role = role,
            LowerBound = lowerBound,
            UpperBound = lowerBound + 0.001m,
            SourceSessionIds = ["D3", "D2", "D1"],
            RepresentativeObservations = observations,
            DistinctSessionCount = 3,
            TotalObservationCount = observations.Length,
            OmittedObservationCount = 0
        };
    }
}
