using System.Text;
using System.Text.Json;
using MarketOpportunity.Application;
using MarketOpportunity.Domain;

namespace MarketOpportunity.UnitTests;

public sealed class StructuralDecisionContextReadModelTests
{
    [Fact]
    public void Configured_symbol_without_opportunity_has_an_explicit_waiting_context()
    {
        var scanner = Scanner(
            Status(MarketDataHealthStatus.Live, "Alpaca"));

        var context = Assert.Single(
            StructuralDecisionContextReadModelFactory.From(scanner, ["aapl"]));

        Assert.Equal("AAPL", context.Symbol);
        Assert.Null(context.CurrentSessionId);
        Assert.Equal("WAITING FOR ANALYSIS", context.PrimaryStatus);
        Assert.Equal(
            "No eligible candidate plan is pinned for tracking.",
            context.SecondaryStatus);
        Assert.Null(context.Opportunity);
        Assert.Null(context.Candidate);
        Assert.Equal("Current", context.DataHealth.Status);
    }

    [Fact]
    public void Pending_exact_scope_warmups_are_bounded_and_secondary_to_current_health()
    {
        var prior = PriorOutcome(PriorSessionWarmupStatus.Pending);
        var structural = StructuralOutcome(
            MultiSessionHistoricalReconstructionStatus.Pending);
        var scanner = Scanner(
            Status(MarketDataHealthStatus.Live, "Alpaca"),
            priorWarmups: [prior],
            structuralContexts: [structural]);

        var context = Assert.Single(
            StructuralDecisionContextReadModelFactory.From(scanner));

        Assert.Equal("WARMING STRUCTURAL CONTEXT", context.PrimaryStatus);
        Assert.Equal(prior.Scope.CurrentSessionId, context.CurrentSessionId);
        Assert.Equal(PriorSessionWarmupStatus.Pending, context.PriorContext!.Status);
        Assert.Equal(
            MultiSessionHistoricalReconstructionStatus.Pending,
            context.MultiSessionStructure!.Status);
        Assert.InRange(
            StructuralDecisionContextReadModelFactory.SerializedBytes(context),
            1,
            StructuralDecisionContextReadModelFactory.MaximumSerializedBytes);
    }

    [Fact]
    public void Available_multi_session_structure_is_primary_without_an_opportunity()
    {
        var structural = MultiSessionStructureReadModelTests.CreateResult(
            MultiSessionStructuralTrendState.Bullish,
            MultiSessionHistoricalReconstructionStatus.Available);
        var scanner = Scanner(
            Status(MarketDataHealthStatus.Live, "Alpaca"),
            structuralContexts: [structural]);

        var context = Assert.Single(
            StructuralDecisionContextReadModelFactory.From(scanner));

        Assert.Equal("BULLISH · 3 COMPLETE SESSIONS", context.PrimaryStatus);
        Assert.Equal(
            MultiSessionHistoricalReconstructionStatus.Available,
            context.MultiSessionStructure!.Status);
        Assert.Null(context.Opportunity);
        Assert.Null(context.Candidate);
    }

    [Fact]
    public void Unhealthy_data_takes_precedence_over_available_structure()
    {
        var structural = MultiSessionStructureReadModelTests.CreateResult(
            MultiSessionStructuralTrendState.Bullish,
            MultiSessionHistoricalReconstructionStatus.Available);
        var scanner = Scanner(
            Status(
                MarketDataHealthStatus.Stale,
                "Alpaca",
                hasUnresolvedDataGap: true),
            structuralContexts: [structural]);

        var context = Assert.Single(
            StructuralDecisionContextReadModelFactory.From(scanner));

        Assert.Equal("SUSPENDED", context.PrimaryStatus);
        Assert.True(context.DataHealth.HasUnresolvedDataGap);
        Assert.Equal(
            MultiSessionStructuralTrendState.Bullish,
            context.MultiSessionStructure!.TrendState);
    }

    [Fact]
    public void Exact_session_scope_does_not_pair_another_warmup_session()
    {
        var prior = PriorOutcome(
            PriorSessionWarmupStatus.CompleteUsable,
            "session-2");
        var scanner = Scanner(
            Status(MarketDataHealthStatus.Live, "Alpaca"),
            priorWarmups: [prior]);

        var context = StructuralDecisionContextReadModelFactory.FromScope(
            scanner,
            "AAPL",
            "session-1");

        Assert.Equal("session-1", context.CurrentSessionId);
        Assert.Null(context.PriorContext);
        Assert.Null(context.MultiSessionStructure);
        Assert.Equal("WAITING FOR ANALYSIS", context.PrimaryStatus);
    }

    [Fact]
    public void Projection_is_deterministic_and_bounded()
    {
        var structural = MultiSessionStructureReadModelTests.CreateResult(
            MultiSessionStructuralTrendState.Bullish,
            MultiSessionHistoricalReconstructionStatus.Available,
            pivotCount: 6_000);
        var scanner = Scanner(
            Status(MarketDataHealthStatus.Live, "Alpaca"),
            structuralContexts: [structural]);

        var first = Assert.Single(
            StructuralDecisionContextReadModelFactory.From(scanner));
        var second = Assert.Single(
            StructuralDecisionContextReadModelFactory.From(scanner));
        var firstJson = JsonSerializer.Serialize(first, JsonSerializerOptions.Web);
        var secondJson = JsonSerializer.Serialize(second, JsonSerializerOptions.Web);

        Assert.Equal(firstJson, secondJson);
        Assert.InRange(
            Encoding.UTF8.GetByteCount(firstJson),
            1,
            StructuralDecisionContextReadModelFactory.MaximumSerializedBytes);
        Assert.DoesNotContain("compactPivots", firstJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("candidateSet", firstJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("BUY", firstJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SELL", firstJson, StringComparison.OrdinalIgnoreCase);
    }

    private static ScannerReadModel Scanner(
        ScannerStatus status,
        IReadOnlyList<PriorSessionWarmupOutcome>? priorWarmups = null,
        IReadOnlyList<MultiSessionStructuralWarmupResult>? structuralContexts = null) =>
        new(status, [], priorWarmups, structuralContexts);

    private static ScannerStatus Status(
        MarketDataHealthStatus health,
        string source,
        bool hasUnresolvedDataGap = false) =>
        new(
            health,
            source,
            42,
            new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero),
            null,
            new DateTimeOffset(2026, 12, 14, 16, 0, 1, TimeSpan.Zero),
            TimeSpan.Zero,
            new MarketDataCapabilities(
                source,
                "iex",
                MarketDataCoverage.Limited,
                true,
                true,
                true),
            hasUnresolvedDataGap);

    private static PriorSessionWarmupOutcome PriorOutcome(
        PriorSessionWarmupStatus status,
        string? sessionId = "session-1") =>
        new(
            new PriorSessionWarmupScope(
                "AAPL",
                sessionId!,
                "Alpaca",
                "iex",
                "prior-session",
                "Alpaca",
                "sip",
                "historical-rest",
                "prior-session-context-v1",
                "features-v16",
                "scanner-config-v20"),
            status,
            status.ToString(),
            new DateOnly(2026, 12, 11),
            ContextCompleteness: status == PriorSessionWarmupStatus.CompleteUsable
                ? PriorSessionContextStatus.Available
                : null);

    private static MultiSessionStructuralWarmupResult StructuralOutcome(
        MultiSessionHistoricalReconstructionStatus status)
    {
        var timestamp = new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);
        return new(
            null,
            new MultiSessionStructuralWarmupOutcome(
                new MultiSessionStructuralWarmupScope(
                    "AAPL",
                    "session-1",
                    "Alpaca",
                    "iex",
                    "Alpaca",
                    "sip",
                    "historical-rest",
                    "multi-session-structure-v1",
                    "scanner-config-v20"),
                status,
                status.ToString(),
                "alpaca-us-equity-calendar-v2",
                ["D3", "D2", "D1"],
                null,
                timestamp,
                timestamp));
    }
}
