using System.Text.Json;
using MarketOpportunity.Analytics;
using MarketOpportunity.Application;
using MarketOpportunity.Domain;
using MarketOpportunity.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MarketOpportunity.IntegrationTests;

public sealed class MultiSessionStructurePersistenceTests
{
    [Fact]
    public async Task Multi_session_assessment_is_bounded_immutable_and_idempotent()
    {
        var connectionString = IntegrationTestConfiguration.GetSqlTestConnectionString();
        var symbol = $"MS{Guid.NewGuid():N}"[..8];
        var schemaReady = false;
        try
        {
            await EnsureSchemaAsync(connectionString);
            schemaReady = true;
            var result = CreateResult(symbol);

            await PersistAsync(connectionString, result);
            await PersistAsync(connectionString, result);

            await using var verification = CreateContext(connectionString);
            var stored = await verification.MultiSessionStructuralAssessments
                .AsNoTracking()
                .SingleAsync(item => item.Id == result.Assessment!.Id);
            var roundTrip = JsonSerializer.Deserialize<MultiSessionStructuralAssessment>(
                stored.AssessmentJson,
                JsonSerializerOptions.Web);
            Assert.Equal(
                stored.AssessmentJson,
                JsonSerializer.Serialize(roundTrip, JsonSerializerOptions.Web));
            Assert.Equal(result.Assessment!.Id, roundTrip!.Id);
            Assert.Equal(result.Assessment.HistoricalSessionIds, roundTrip.HistoricalSessionIds);
            var roundTripZone = Assert.Single(roundTrip.SupportZones);
            var originalZone = Assert.Single(result.Assessment.SupportZones);
            Assert.Equal(originalZone.Id, roundTripZone.Id);
            Assert.Equal(originalZone.LowerBound, roundTripZone.LowerBound);
            Assert.Equal(originalZone.UpperBound, roundTripZone.UpperBound);
            Assert.Equal("Alpaca", stored.HistoricalProvider);
            Assert.Equal("sip", stored.HistoricalFeed);
            Assert.Equal("historical-rest", stored.HistoricalSourceKind);
            Assert.True(stored.AssessmentJson.Length < 16 * 1024);
            Assert.DoesNotContain("compactPivots", stored.AssessmentJson, StringComparison.Ordinal);
            Assert.DoesNotContain("raw", stored.AssessmentJson, StringComparison.OrdinalIgnoreCase);

            var conflicting = result with
            {
                Assessment = result.Assessment! with
                {
                    Completeness = result.Assessment.Completeness with
                    {
                        Reason = "Conflicting immutable material."
                    }
                }
            };
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => PersistAsync(connectionString, conflicting));
            Assert.Equal(
                1,
                await verification.MultiSessionStructuralAssessments
                    .AsNoTracking()
                    .CountAsync(item => item.Id == result.Assessment.Id));

            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync();
            await using var forbiddenTables = connection.CreateCommand();
            forbiddenTables.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.tables
                WHERE name IN (
                    N'multi_session_raw_history',
                    N'multi_session_pivot',
                    N'multi_session_structural_pivot');
                """;
            Assert.Equal(0, Convert.ToInt32(await forbiddenTables.ExecuteScalarAsync()));
            await using var indexes = connection.CreateCommand();
            indexes.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.indexes
                WHERE object_id = OBJECT_ID(N'dbo.multi_session_structural_assessment')
                  AND name IN (
                    N'IX_multi_session_structural_assessment_Symbol_CurrentSessionId_AsOfUtc',
                    N'IX_multi_session_structural_assessment_AssessmentMaterialDigest');
                """;
            Assert.Equal(2, Convert.ToInt32(await indexes.ExecuteScalarAsync()));
        }
        finally
        {
            if (schemaReady)
            {
                await CleanupAsync(connectionString, symbol);
            }
        }
    }

    private static async Task EnsureSchemaAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString);
        if (!await context.Database.EnsureCreatedAsync())
        {
            await context.Database.MigrateAsync();
        }
    }

    private static async Task PersistAsync(
        string connectionString,
        MultiSessionStructuralWarmupResult result)
    {
        await using var context = CreateContext(connectionString);
        await new EfMultiSessionStructureStore(context)
            .PersistAsync(result, CancellationToken.None);
    }

    private static MultiSessionStructuralWarmupResult CreateResult(string symbol)
    {
        var asOfUtc = new DateTimeOffset(
            2026, 12, 3, 14, 31, 0, TimeSpan.Zero);
        var sessionIds = new[] { "D3", "D2", "D1" };
        var observation = new StructuralObservation(
            Guid.NewGuid(),
            symbol,
            "D3",
            StructuralRole.Support,
            StructuralObservationKind.CompleteSessionLow,
            StructuralEligibilityReason.CompleteSessionExtreme,
            101.234567890123456789m,
            null,
            "source-event",
            null,
            asOfUtc.AddDays(-3),
            null,
            asOfUtc.AddDays(-3).AddHours(6.5),
            "Alpaca",
            "sip",
            "historical-rest",
            null,
            null);
        var zone = new StructuralZone(
            Guid.NewGuid(),
            StructuralRole.Support,
            101.234567890123456789m,
            101.234567890123456789m,
            observation.EvidenceKnownAtUtc,
            ["D3"],
            [observation],
            [StructuralEligibilityReason.CompleteSessionExtreme],
            1,
            1,
            0,
            MultiSessionStructuralEvaluator.DefinitionVersion,
            "scanner-config-v20");
        var assessment = new MultiSessionStructuralAssessment(
            Guid.NewGuid(),
            symbol,
            "current",
            "D1",
            asOfUtc,
            observation.EvidenceKnownAtUtc,
            MultiSessionStructuralEvaluator.DefinitionVersion,
            "scanner-config-v20",
            sessionIds,
            new MultiSessionStructuralCompleteness(
                StructuralAssessmentCompleteness.Available,
                true,
                true,
                sessionIds,
                "Complete contiguous horizon."),
            new MultiSessionStructuralTrend(
                MultiSessionStructuralTrendState.Bullish,
                [],
                observation.EvidenceKnownAtUtc),
            [zone],
            [],
            0,
            0);
        return new MultiSessionStructuralWarmupResult(
            assessment,
            new MultiSessionStructuralWarmupOutcome(
                new MultiSessionStructuralWarmupScope(
                    symbol,
                    "current",
                    "Alpaca",
                    "iex",
                    "Alpaca",
                    "sip",
                    "historical-rest",
                    MultiSessionStructuralEvaluator.DefinitionVersion,
                    "scanner-config-v20"),
                MultiSessionHistoricalReconstructionStatus.Available,
                "Complete contiguous horizon.",
                "calendar-v1",
                sessionIds,
                null,
                asOfUtc.AddSeconds(-2),
                asOfUtc));
    }

    private static MarketOpportunityDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<MarketOpportunityDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new MarketOpportunityDbContext(options);
    }

    private static async Task CleanupAsync(string connectionString, string symbol)
    {
        await using var context = CreateContext(connectionString);
        await context.MultiSessionStructuralAssessments
            .Where(item => item.Symbol == symbol)
            .ExecuteDeleteAsync();
    }
}
