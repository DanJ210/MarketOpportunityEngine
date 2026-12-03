using System.Text.Json;
using MarketOpportunity.Domain;
using MarketOpportunity.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MarketOpportunity.IntegrationTests;

public sealed class ExplicitSessionMigrationTests
{
    private const string MigrationId = "20261023190000_AddExplicitSessionIdentity";
    private const string ProvenanceMigrationId = "20261024232400_AddOpportunityMarketDataProvenance";
    private const string TradePlansMigrationId = "20261030210000_AddImmutableTradePlans";
    private const string TrackedReadinessMigrationId = "20261101120000_AddTrackedOpportunityReadiness";
    private const string MarketSituationMigrationId = "20261105120000_AddMarketSituationHistory";
    private const string MarketReactionMigrationId = "20261106120000_AddLevelInteractionReactionPersistence";
    private const string MarketReactionResearchContextMigrationId = "20261106150000_AddMarketReactionResearchContext";
    private const string NormalizedMarketSituationMigrationId =
        "20261127170000_AddNormalizedMarketSituationPersistence";
    private const string MultiSessionStructuralMigrationId =
        "20261203140000_AddMultiSessionStructuralPersistence";

    [Fact]
    public async Task Clean_schema_accepts_explicit_session_migration()
    {
        var database = await CreateIsolatedDatabaseAsync(GetTestConnectionString());
        try
        {
            await using (var context = CreateContext(database.ConnectionString))
            {
                Assert.True(await context.Database.EnsureCreatedAsync());
                await context.Database.MigrateAsync();

                Assert.Contains(MigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(ProvenanceMigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(TradePlansMigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(TrackedReadinessMigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(MarketSituationMigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(MarketReactionMigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(MarketReactionResearchContextMigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(
                    NormalizedMarketSituationMigrationId,
                    await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(
                    MultiSessionStructuralMigrationId,
                    await context.Database.GetAppliedMigrationsAsync());
                await context.Database.MigrateAsync();
            }

            await RemoveMigrationHistoryEntryAsync(database.ConnectionString, MarketReactionResearchContextMigrationId);
            await RemoveMigrationHistoryEntryAsync(database.ConnectionString, MarketReactionMigrationId);
            await RemoveMigrationHistoryEntryAsync(
                database.ConnectionString,
                NormalizedMarketSituationMigrationId);
            await RemoveMigrationHistoryEntryAsync(
                database.ConnectionString,
                MultiSessionStructuralMigrationId);
            await using (var context = CreateContext(database.ConnectionString))
            {
                await context.Database.MigrateAsync();
                Assert.Contains(MarketReactionMigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(MarketReactionResearchContextMigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(
                    NormalizedMarketSituationMigrationId,
                    await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(
                    MultiSessionStructuralMigrationId,
                    await context.Database.GetAppliedMigrationsAsync());
            }

            await AssertSessionColumnsAndIndexesAsync(database.ConnectionString);
            await AssertTradePlanSchemaAsync(database.ConnectionString);
            await AssertTrackedReadinessSchemaAsync(database.ConnectionString);
            await AssertMarketSituationSchemaAsync(database.ConnectionString);
            await AssertMarketReactionSchemaAsync(database.ConnectionString);
            await AssertMarketReactionResearchContextSchemaAsync(database.ConnectionString);
            await AssertMultiSessionStructuralSchemaAsync(database.ConnectionString);
        }
        finally
        {
            await DropIsolatedDatabaseAsync(database);
        }
    }

    [Fact]
    public async Task Legacy_schema_migration_labels_existing_rows_without_rewriting_analysis()
    {
        var database = await CreateIsolatedDatabaseAsync(GetTestConnectionString());
        var eventId = Guid.NewGuid();
        var featureId = Guid.NewGuid();
        var opportunityId = Guid.NewGuid();
        var eventTime = new DateTimeOffset(2026, 10, 22, 14, 30, 0, TimeSpan.Zero);
        var receivedTime = eventTime.AddMilliseconds(125);
        var featureTime = eventTime.AddMinutes(1);
        var validUntil = featureTime.AddMinutes(5);
        const string symbol = "LEGACY";
        const string snapshotJson = """{"featureSetVersion":"features-v1","value":42}""";
        var legacyAssessment = new MarketSituationAssessment(
            Guid.NewGuid(),
            featureId,
            null,
            symbol,
            "legacy-unknown",
            featureTime,
            featureTime.AddSeconds(1),
            123.45m,
            MarketSituationStatus.NoEligibleLevels,
            "No eligible levels in the legacy fixture.",
            MarketSituationContextMode.CurrentSessionOnly,
            null,
            null,
            null,
            null,
            null,
            [],
            0.10m,
            0.25m,
            "market-situation-v1",
            "features-v1",
            "config-v1",
            MarketDataCapabilities.Unknown,
            DataQualityStatus.Good,
            MarketStructureStatus.Insufficient,
            false);
        var legacyAssessmentJson = JsonSerializer.Serialize(
            legacyAssessment,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        try
        {
            await CreateLegacySchemaAndRowsAsync(
                database.ConnectionString,
                eventId,
                featureId,
                opportunityId,
                eventTime,
                receivedTime,
                featureTime,
                validUntil,
                symbol,
                snapshotJson,
                legacyAssessment,
                legacyAssessmentJson);

            await using (var context = CreateContext(database.ConnectionString))
            {
                Assert.False(await context.Database.EnsureCreatedAsync());
                await context.Database.MigrateAsync();

                Assert.Contains(MigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(TradePlansMigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(TrackedReadinessMigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(MarketSituationMigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(MarketReactionMigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(MarketReactionResearchContextMigrationId, await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(
                    NormalizedMarketSituationMigrationId,
                    await context.Database.GetAppliedMigrationsAsync());
                Assert.Contains(
                    MultiSessionStructuralMigrationId,
                    await context.Database.GetAppliedMigrationsAsync());

                var marketEvent = await context.MarketEvents.AsNoTracking().SingleAsync(item => item.Id == eventId);
                Assert.Equal("legacy-unknown", marketEvent.SessionId);
                Assert.Equal(symbol, marketEvent.Symbol);
                Assert.Equal("Trade", marketEvent.EventType);
                Assert.Equal(eventTime, marketEvent.EventTimeUtc);
                Assert.Equal(receivedTime, marketEvent.ReceivedTimeUtc);
                Assert.Equal("LegacyFixture", marketEvent.Provider);
                Assert.Equal("legacy-sequence-1", marketEvent.SequenceId);
                Assert.Equal("legacy-identity-1", marketEvent.EventIdentity);
                Assert.Equal(123.45m, marketEvent.TradePrice);
                Assert.Equal(250L, marketEvent.TradeSize);
                Assert.Null(marketEvent.BidPrice);
                Assert.Null(marketEvent.AskPrice);
                Assert.Null(marketEvent.BidSize);
                Assert.Null(marketEvent.AskSize);

                var featureSnapshot = await context.FeatureSnapshots.AsNoTracking()
                    .SingleAsync(item => item.Id == featureId);
                Assert.Equal("legacy-unknown", featureSnapshot.SessionId);
                Assert.Equal(symbol, featureSnapshot.Symbol);
                Assert.Equal(featureTime, featureSnapshot.AsOfUtc);
                Assert.Equal("features-v1", featureSnapshot.FeatureSetVersion);
                Assert.Equal(snapshotJson, featureSnapshot.SnapshotJson);

                var opportunity = await context.Opportunities.AsNoTracking()
                    .SingleAsync(item => item.Id == opportunityId);
                Assert.Equal("legacy-unknown", opportunity.SessionId);
                Assert.Equal(symbol, opportunity.Symbol);
                Assert.Equal(featureTime, opportunity.AsOfUtc);
                Assert.Equal(validUntil, opportunity.ValidUntilUtc);
                Assert.Equal("MomentumContinuation", opportunity.SetupType);
                Assert.Equal("Long", opportunity.Bias);
                Assert.Equal("Watch", opportunity.Classification);
                Assert.Equal(73, opportunity.QualityScore);
                Assert.Equal(123.45m, opportunity.ReferencePrice);
                Assert.Equal("features-v1", opportunity.FeatureSetVersion);
                Assert.Equal("setup-v1", opportunity.SetupDefinitionVersion);
                Assert.Equal("config-v1", opportunity.ConfigurationVersion);

                var legacyRow = await context.MarketSituationAssessments.AsNoTracking()
                    .SingleAsync(item => item.Id == legacyAssessment.Id);
                Assert.Equal(legacyAssessmentJson, legacyRow.AssessmentJson);
                var legacyRead = await new EfMarketSituationStore(context).ReadAsync(
                    legacyAssessment.Id,
                    CancellationToken.None);
                Assert.NotNull(legacyRead);
                Assert.Equal("market-situation-persistence-v1", legacyRead.PersistenceVersion);
                Assert.Equal(
                    legacyAssessmentJson,
                    JsonSerializer.Serialize(
                        legacyRead.LegacyAssessment,
                        new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            }

            await AssertSessionColumnsAndIndexesAsync(database.ConnectionString);
            await AssertTradePlanSchemaAsync(database.ConnectionString);
            await AssertTrackedReadinessSchemaAsync(database.ConnectionString);
            await AssertMarketSituationSchemaAsync(database.ConnectionString);
            await AssertMarketReactionSchemaAsync(database.ConnectionString);
            await AssertMarketReactionResearchContextSchemaAsync(database.ConnectionString);
            await AssertMultiSessionStructuralSchemaAsync(database.ConnectionString);
        }
        finally
        {
            await DropIsolatedDatabaseAsync(database);
        }
    }

    private static string GetTestConnectionString()
    {
        return IntegrationTestConfiguration.GetSqlTestConnectionString();
    }

    private static async Task<IsolatedDatabase> CreateIsolatedDatabaseAsync(string connectionString)
    {
        var databaseName = $"MarketOpportunityEngine_MigrationTest_{Guid.NewGuid():N}";
        var masterBuilder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = "master",
            Pooling = false
        };

        await using (var connection = new SqlConnection(masterBuilder.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE [{databaseName}]";
            await command.ExecuteNonQueryAsync();
        }

        var databaseBuilder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = databaseName,
            Pooling = false
        };
        return new IsolatedDatabase(databaseName, databaseBuilder.ConnectionString);
    }

    private static async Task DropIsolatedDatabaseAsync(IsolatedDatabase database)
    {
        var masterBuilder = new SqlConnectionStringBuilder(database.ConnectionString)
        {
            InitialCatalog = "master",
            Pooling = false
        };

        await using var connection = new SqlConnection(masterBuilder.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE [{database.Name}]";
        await command.ExecuteNonQueryAsync();
    }

    private static MarketOpportunityDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<MarketOpportunityDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new MarketOpportunityDbContext(options);
    }

    private static async Task CreateLegacySchemaAndRowsAsync(
        string connectionString,
        Guid eventId,
        Guid featureId,
        Guid opportunityId,
        DateTimeOffset eventTime,
        DateTimeOffset receivedTime,
        DateTimeOffset featureTime,
        DateTimeOffset validUntil,
        string symbol,
        string snapshotJson,
        MarketSituationAssessment legacyAssessment,
        string legacyAssessmentJson)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE dbo.market_event (
                Id uniqueidentifier NOT NULL PRIMARY KEY,
                Symbol nvarchar(32) NOT NULL,
                EventType nvarchar(16) NOT NULL,
                EventTimeUtc datetimeoffset NOT NULL,
                ReceivedTimeUtc datetimeoffset NOT NULL,
                Provider nvarchar(64) NOT NULL,
                SequenceId nvarchar(128) NULL,
                EventIdentity nvarchar(64) NOT NULL,
                TradePrice decimal(18, 2) NULL,
                TradeSize bigint NULL,
                BidPrice decimal(18, 2) NULL,
                AskPrice decimal(18, 2) NULL,
                BidSize bigint NULL,
                AskSize bigint NULL
            );
            CREATE TABLE dbo.feature_snapshot (
                Id uniqueidentifier NOT NULL PRIMARY KEY,
                Symbol nvarchar(32) NOT NULL,
                AsOfUtc datetimeoffset NOT NULL,
                FeatureSetVersion nvarchar(64) NOT NULL,
                SnapshotJson nvarchar(max) NOT NULL
            );
            CREATE TABLE dbo.opportunity (
                Id uniqueidentifier NOT NULL PRIMARY KEY,
                Symbol nvarchar(32) NOT NULL,
                AsOfUtc datetimeoffset NOT NULL,
                ValidUntilUtc datetimeoffset NOT NULL,
                SetupType nvarchar(128) NOT NULL,
                Bias nvarchar(16) NOT NULL,
                Classification nvarchar(32) NOT NULL,
                QualityScore int NOT NULL,
                ReferencePrice decimal(18, 2) NULL,
                FeatureSetVersion nvarchar(64) NOT NULL,
                SetupDefinitionVersion nvarchar(64) NOT NULL,
                ConfigurationVersion nvarchar(64) NOT NULL
            );
            CREATE TABLE dbo.market_situation_assessment (
                Id uniqueidentifier NOT NULL PRIMARY KEY,
                FeatureSnapshotId uniqueidentifier NOT NULL,
                PriorSessionContextId uniqueidentifier NULL,
                Symbol nvarchar(32) NOT NULL,
                SessionId nvarchar(64) NOT NULL,
                AsOfUtc datetimeoffset NOT NULL,
                EvaluatedAtUtc datetimeoffset NOT NULL,
                Status nvarchar(32) NOT NULL,
                ContextMode nvarchar(32) NOT NULL,
                PrimarySituationType nvarchar(32) NULL,
                SupportSituationType nvarchar(32) NULL,
                ResistanceSituationType nvarchar(32) NULL,
                SupportLevelSource nvarchar(32) NULL,
                ResistanceLevelSource nvarchar(32) NULL,
                DefinitionVersion nvarchar(64) NOT NULL,
                ConfigurationVersion nvarchar(64) NOT NULL,
                AssessmentJson nvarchar(max) NOT NULL
            );
            INSERT INTO dbo.market_event
                (Id, Symbol, EventType, EventTimeUtc, ReceivedTimeUtc, Provider, SequenceId,
                 EventIdentity, TradePrice, TradeSize, BidPrice, AskPrice, BidSize, AskSize)
            VALUES
                (@eventId, @symbol, N'Trade', @eventTime, @receivedTime, N'LegacyFixture',
                 N'legacy-sequence-1', N'legacy-identity-1', 123.45, 250, NULL, NULL, NULL, NULL);
            INSERT INTO dbo.feature_snapshot
                (Id, Symbol, AsOfUtc, FeatureSetVersion, SnapshotJson)
            VALUES
                (@featureId, @symbol, @featureTime, N'features-v1', @snapshotJson);
            INSERT INTO dbo.opportunity
                (Id, Symbol, AsOfUtc, ValidUntilUtc, SetupType, Bias, Classification,
                 QualityScore, ReferencePrice, FeatureSetVersion, SetupDefinitionVersion, ConfigurationVersion)
            VALUES
                (@opportunityId, @symbol, @featureTime, @validUntil, N'MomentumContinuation',
                 N'Long', N'Watch', 73, 123.45, N'features-v1', N'setup-v1', N'config-v1');
            INSERT INTO dbo.market_situation_assessment
                (Id, FeatureSnapshotId, PriorSessionContextId, Symbol, SessionId, AsOfUtc,
                 EvaluatedAtUtc, Status, ContextMode, PrimarySituationType, SupportSituationType,
                 ResistanceSituationType, SupportLevelSource, ResistanceLevelSource,
                 DefinitionVersion, ConfigurationVersion, AssessmentJson)
            VALUES
                (@legacyAssessmentId, @featureId, NULL, @symbol, N'legacy-unknown', @featureTime,
                 @legacyEvaluatedAt, N'NoEligibleLevels', N'CurrentSessionOnly', NULL, NULL,
                 NULL, NULL, NULL, N'market-situation-v1', N'config-v1', @legacyAssessmentJson);
            """;
        command.Parameters.AddWithValue("@eventId", eventId);
        command.Parameters.AddWithValue("@featureId", featureId);
        command.Parameters.AddWithValue("@opportunityId", opportunityId);
        command.Parameters.AddWithValue("@symbol", symbol);
        command.Parameters.AddWithValue("@eventTime", eventTime);
        command.Parameters.AddWithValue("@receivedTime", receivedTime);
        command.Parameters.AddWithValue("@featureTime", featureTime);
        command.Parameters.AddWithValue("@validUntil", validUntil);
        command.Parameters.AddWithValue("@snapshotJson", snapshotJson);
        command.Parameters.AddWithValue("@legacyAssessmentId", legacyAssessment.Id);
        command.Parameters.AddWithValue("@legacyEvaluatedAt", legacyAssessment.EvaluatedAtUtc);
        command.Parameters.AddWithValue("@legacyAssessmentJson", legacyAssessmentJson);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task AssertSessionColumnsAndIndexesAsync(string connectionString)
    {
        var expectedIndexColumns = new[]
        {
            ("feature_snapshot", "IX_feature_snapshot_Symbol_SessionId_AsOfUtc", "Symbol"),
            ("feature_snapshot", "IX_feature_snapshot_Symbol_SessionId_AsOfUtc", "SessionId"),
            ("feature_snapshot", "IX_feature_snapshot_Symbol_SessionId_AsOfUtc", "AsOfUtc"),
            ("market_event", "IX_market_event_Symbol_SessionId_EventTimeUtc", "Symbol"),
            ("market_event", "IX_market_event_Symbol_SessionId_EventTimeUtc", "SessionId"),
            ("market_event", "IX_market_event_Symbol_SessionId_EventTimeUtc", "EventTimeUtc"),
            ("opportunity", "IX_opportunity_Symbol_SessionId_AsOfUtc", "Symbol"),
            ("opportunity", "IX_opportunity_Symbol_SessionId_AsOfUtc", "SessionId"),
            ("opportunity", "IX_opportunity_Symbol_SessionId_AsOfUtc", "AsOfUtc"),
            ("trade_plan", "IX_trade_plan_OpportunityId", "OpportunityId"),
            ("trade_plan", "IX_trade_plan_Symbol_SessionId_AsOfUtc", "Symbol"),
            ("trade_plan", "IX_trade_plan_Symbol_SessionId_AsOfUtc", "SessionId"),
            ("trade_plan", "IX_trade_plan_Symbol_SessionId_AsOfUtc", "AsOfUtc")
        };
        var actualIndexColumns = new List<(string Table, string Index, string Column)>();
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        await using (var columnsCommand = connection.CreateCommand())
        {
            columnsCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.columns AS c
                INNER JOIN sys.tables AS t ON c.object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND t.name IN (N'market_event', N'feature_snapshot', N'opportunity')
                  AND c.name = N'SessionId'
                  AND c.is_nullable = 0;
                """;
            Assert.Equal(3, Convert.ToInt32(await columnsCommand.ExecuteScalarAsync()));
        }

        await using (var provenanceCommand = connection.CreateCommand())
        {
            provenanceCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.columns AS c
                INNER JOIN sys.tables AS t ON c.object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND t.name = N'opportunity'
                  AND c.name IN (
                    N'DataProvider', N'DataFeed', N'DataCoverage',
                    N'IsRealTimeData', N'SupportsTrades', N'SupportsQuotes')
                  AND c.is_nullable = 0;
                """;
            Assert.Equal(6, Convert.ToInt32(await provenanceCommand.ExecuteScalarAsync()));
        }

        await using (var indexesCommand = connection.CreateCommand())
        {
            indexesCommand.CommandText =
                """
                SELECT t.name, i.name, c.name
                FROM sys.indexes AS i
                INNER JOIN sys.tables AS t ON i.object_id = t.object_id
                INNER JOIN sys.index_columns AS ic
                    ON i.object_id = ic.object_id AND i.index_id = ic.index_id
                INNER JOIN sys.columns AS c
                    ON ic.object_id = c.object_id AND ic.column_id = c.column_id
                WHERE i.name IN (
                    N'IX_market_event_Symbol_SessionId_EventTimeUtc',
                    N'IX_feature_snapshot_Symbol_SessionId_AsOfUtc',
                    N'IX_opportunity_Symbol_SessionId_AsOfUtc',
                    N'IX_trade_plan_Symbol_SessionId_AsOfUtc',
                    N'IX_trade_plan_OpportunityId')
                  AND ic.key_ordinal > 0
                ORDER BY t.name, i.name, ic.key_ordinal;
                """;
            await using var reader = await indexesCommand.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                actualIndexColumns.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2)));
            }
        }

        Assert.Equal(expectedIndexColumns, actualIndexColumns);
    }

    private static async Task AssertTradePlanSchemaAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT COUNT(*)
            FROM sys.columns AS c
            INNER JOIN sys.tables AS t ON c.object_id = t.object_id
            WHERE t.schema_id = SCHEMA_ID(N'dbo')
              AND t.name = N'trade_plan'
              AND c.name IN (
                N'Id', N'Symbol', N'SessionId', N'AsOfUtc', N'OpportunityId',
                N'PlanDefinitionVersion', N'TradePlanJson');
            """;
        Assert.Equal(7, Convert.ToInt32(await command.ExecuteScalarAsync()));
    }

    private static async Task AssertTrackedReadinessSchemaAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using (var trackedCommand = connection.CreateCommand())
        {
            trackedCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.columns AS c
                INNER JOIN sys.tables AS t ON c.object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND t.name = N'tracked_opportunity'
                  AND c.name IN (
                    N'Id', N'PlanId', N'OpportunityId', N'Symbol', N'SessionId', N'Direction',
                    N'SelectedAtUtc', N'PlanAsOfUtc', N'SelectionDefinitionVersion', N'Status',
                    N'SelectionReasonCode', N'SelectionReason', N'HasEstablishedEntryReady',
                    N'TerminalAtUtc', N'TerminalReasonCode', N'TerminalReason');
                """;
            Assert.Equal(16, Convert.ToInt32(await trackedCommand.ExecuteScalarAsync()));
        }

        await using (var assessmentCommand = connection.CreateCommand())
        {
            assessmentCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.columns AS c
                INNER JOIN sys.tables AS t ON c.object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND t.name = N'pre_trade_readiness_assessment'
                  AND c.name IN (
                    N'Id', N'TrackedOpportunityId', N'PlanId', N'OpportunityId', N'Symbol',
                    N'SessionId', N'AsOfUtc', N'EvaluatedAtUtc', N'State', N'Reason',
                    N'ContextMode', N'ReadinessDefinitionVersion', N'AssessmentJson');
                """;
            Assert.Equal(13, Convert.ToInt32(await assessmentCommand.ExecuteScalarAsync()));
        }

        await using (var indexCommand = connection.CreateCommand())
        {
            indexCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.indexes
                WHERE name IN (
                    N'IX_tracked_opportunity_Symbol_SessionId_Status',
                    N'IX_tracked_opportunity_Symbol_SessionId_PlanAsOfUtc',
                    N'IX_tracked_opportunity_PlanId',
                    N'IX_pre_trade_readiness_assessment_Symbol_SessionId_AsOfUtc',
                    N'IX_pre_trade_readiness_assessment_TrackedOpportunityId',
                    N'IX_pre_trade_readiness_assessment_PlanId');
                """;
            Assert.Equal(6, Convert.ToInt32(await indexCommand.ExecuteScalarAsync()));
        }
    }

    private static async Task AssertMarketSituationSchemaAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using (var columnsCommand = connection.CreateCommand())
        {
            columnsCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.columns AS c
                INNER JOIN sys.tables AS t ON c.object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND t.name = N'market_situation_assessment'
                  AND c.name IN (
                    N'Id', N'FeatureSnapshotId', N'PriorSessionContextId', N'Symbol', N'SessionId',
                    N'AsOfUtc', N'EvaluatedAtUtc', N'Status', N'ContextMode', N'PrimarySituationType',
                    N'SupportSituationType', N'ResistanceSituationType', N'SupportLevelSource',
                    N'ResistanceLevelSource', N'DefinitionVersion', N'ConfigurationVersion', N'AssessmentJson');
                """;
            Assert.Equal(17, Convert.ToInt32(await columnsCommand.ExecuteScalarAsync()));
        }

        await using (var normalizedColumnsCommand = connection.CreateCommand())
        {
            normalizedColumnsCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.columns AS c
                INNER JOIN sys.tables AS t ON c.object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND ((t.name = N'market_situation_assessment'
                        AND c.name IN (
                            N'PersistenceVersion', N'CandidateSetId', N'AssessmentMaterialDigest',
                            N'SupportLevelId', N'ResistanceLevelId'))
                    OR (t.name = N'market_situation_candidate_set' AND c.name IN (
                            N'Id', N'CanonicalizationVersion', N'CandidateMaterialDigest',
                            N'MaterialDigest', N'IsComplete', N'TotalCandidateCount'))
                    OR (t.name = N'market_situation_candidate_source' AND c.name IN (
                            N'Id', N'MaterialDigest', N'SourceKind', N'SourceCompleteness'))
                    OR (t.name = N'market_situation_candidate_member' AND c.name IN (
                            N'CandidateSetId', N'Ordinal', N'LevelId', N'CandidateSourceId',
                            N'Role', N'Price', N'PriceCanonical')));
                """;
            Assert.Equal(22, Convert.ToInt32(await normalizedColumnsCommand.ExecuteScalarAsync()));
        }

        await using (var keyCommand = connection.CreateCommand())
        {
            keyCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.foreign_keys AS fk
                INNER JOIN sys.tables AS parent ON fk.parent_object_id = parent.object_id
                INNER JOIN sys.tables AS referenced ON fk.referenced_object_id = referenced.object_id
                WHERE (parent.name = N'market_situation_assessment'
                       AND referenced.name = N'market_situation_candidate_set')
                   OR (parent.name = N'market_situation_candidate_member'
                       AND referenced.name IN (
                           N'market_situation_candidate_set',
                           N'market_situation_candidate_source'));
                """;
            Assert.Equal(3, Convert.ToInt32(await keyCommand.ExecuteScalarAsync()));
        }

        await using (var primaryKeyCommand = connection.CreateCommand())
        {
            primaryKeyCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.key_constraints AS constraint_row
                INNER JOIN sys.tables AS table_row
                    ON constraint_row.parent_object_id = table_row.object_id
                WHERE constraint_row.type = N'PK'
                  AND table_row.name IN (
                    N'market_situation_candidate_set',
                    N'market_situation_candidate_source',
                    N'market_situation_candidate_member');
                """;
            Assert.Equal(3, Convert.ToInt32(await primaryKeyCommand.ExecuteScalarAsync()));
        }

        await using (var checkConstraintCommand = connection.CreateCommand())
        {
            checkConstraintCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.check_constraints
                WHERE name IN (
                    N'CK_market_situation_assessment_PersistenceEnvelope',
                    N'CK_market_situation_candidate_set_Counts',
                    N'CK_market_situation_candidate_set_Completion');
                """;
            Assert.Equal(3, Convert.ToInt32(await checkConstraintCommand.ExecuteScalarAsync()));
        }

        await using (var precisionCommand = connection.CreateCommand())
        {
            precisionCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.columns AS column_row
                INNER JOIN sys.tables AS table_row
                    ON column_row.object_id = table_row.object_id
                INNER JOIN sys.types AS type_row
                    ON column_row.user_type_id = type_row.user_type_id
                WHERE (table_row.name = N'market_situation_candidate_member'
                       AND column_row.name = N'Price'
                       AND type_row.name = N'decimal'
                       AND column_row.precision = 38
                       AND column_row.scale = 18)
                   OR (table_row.name IN (
                            N'market_situation_candidate_set',
                            N'market_situation_candidate_source',
                            N'market_situation_candidate_member',
                            N'market_situation_assessment')
                       AND column_row.name IN (
                            N'AsOfUtc', N'SourceEventTimeUtc', N'ConfirmedAtEventTimeUtc',
                            N'SourceCoverageStartUtc', N'SourceCoverageEndUtc',
                            N'CreatedAtUtc', N'CompletedAtUtc')
                       AND type_row.name = N'datetimeoffset'
                       AND column_row.scale = 7);
                """;
            Assert.True(Convert.ToInt32(await precisionCommand.ExecuteScalarAsync()) >= 8);
        }

        await using var indexesCommand = connection.CreateCommand();
        indexesCommand.CommandText =
            """
            SELECT COUNT(*)
            FROM sys.indexes
            WHERE name IN (
                N'IX_market_situation_assessment_Symbol_SessionId_AsOfUtc',
                N'IX_market_situation_assessment_SupportSituationType_SupportLevelSource_AsOfUtc',
                N'IX_market_situation_assessment_ResistanceSituationType_ResistanceLevelSource_AsOfUtc',
                N'IX_market_situation_assessment_PrimarySituationType_AsOfUtc',
                N'IX_market_situation_assessment_CandidateSetId',
                N'IX_market_situation_candidate_set_Symbol_SessionId_AsOfUtc',
                N'IX_market_situation_candidate_set_MaterialDigest',
                N'IX_market_situation_candidate_source_MaterialDigest',
                N'UX_market_situation_candidate_member_Set_LevelId',
                N'IX_market_situation_candidate_member_CandidateSourceId');
            """;
        Assert.Equal(10, Convert.ToInt32(await indexesCommand.ExecuteScalarAsync()));
    }

    private static async Task AssertMarketReactionSchemaAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using (var columnsCommand = connection.CreateCommand())
        {
            columnsCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.columns AS c
                INNER JOIN sys.tables AS t ON c.object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND ((t.name = N'level_interaction_episode'
                        AND c.name IN (N'Id', N'LevelId', N'Symbol', N'SessionId',
                            N'StartedAtUtc', N'LatestAsOfUtc', N'Status', N'EpisodeJson'))
                    OR (t.name = N'market_reaction_assessment'
                        AND c.name IN (N'Id', N'EpisodeId', N'LevelId', N'Symbol',
                            N'SessionId', N'AsOfUtc', N'ReactionType', N'AssessmentJson')));
                """;
            Assert.Equal(16, Convert.ToInt32(await columnsCommand.ExecuteScalarAsync()));
        }

        await using (var nullabilityCommand = connection.CreateCommand())
        {
            nullabilityCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.columns AS c
                INNER JOIN sys.tables AS t ON c.object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND ((t.name = N'market_reaction_assessment' AND c.name = N'ReactionType' AND c.is_nullable = 1)
                    OR (t.name = N'level_interaction_episode' AND c.is_nullable = 0)
                    OR (t.name = N'market_reaction_assessment' AND c.name <> N'ReactionType' AND c.is_nullable = 0));
                """;
            Assert.Equal(16, Convert.ToInt32(await nullabilityCommand.ExecuteScalarAsync()));
        }

        await using (var keysCommand = connection.CreateCommand())
        {
            keysCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.key_constraints AS k
                INNER JOIN sys.tables AS t ON k.parent_object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND t.name IN (N'level_interaction_episode', N'market_reaction_assessment')
                  AND k.type = N'PK';
                """;
            Assert.Equal(2, Convert.ToInt32(await keysCommand.ExecuteScalarAsync()));
        }

        await using (var foreignKeyCommand = connection.CreateCommand())
        {
            foreignKeyCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.foreign_keys AS fk
                INNER JOIN sys.tables AS t ON fk.parent_object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND t.name = N'market_reaction_assessment'
                  AND fk.name = N'FK_market_reaction_assessment_level_interaction_episode_EpisodeId';
                """;
            Assert.Equal(1, Convert.ToInt32(await foreignKeyCommand.ExecuteScalarAsync()));
        }

        await using (var indexesCommand = connection.CreateCommand())
        {
            indexesCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.indexes AS i
                INNER JOIN sys.tables AS t ON i.object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND i.name IN (
                    N'IX_level_interaction_episode_Symbol_SessionId_Status',
                    N'IX_level_interaction_episode_LevelId',
                    N'IX_level_interaction_episode_StartedAtUtc',
                    N'IX_market_reaction_assessment_Symbol_SessionId_AsOfUtc',
                    N'IX_market_reaction_assessment_EpisodeId',
                    N'UX_market_reaction_assessment_EpisodeId_Confirmed',
                    N'IX_market_reaction_assessment_LevelId',
                    N'IX_market_reaction_assessment_ReactionType');
                """;
            Assert.Equal(8, Convert.ToInt32(await indexesCommand.ExecuteScalarAsync()));
        }
    }

    private static async Task AssertMarketReactionResearchContextSchemaAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using (var columnsCommand = connection.CreateCommand())
        {
            columnsCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.columns AS c
                INNER JOIN sys.tables AS t ON c.object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND t.name = N'market_reaction_research_context'
                  AND c.name IN (N'AssessmentId', N'EpisodeId', N'Symbol', N'SessionId', N'AsOfUtc', N'ContextJson');
                """;
            Assert.Equal(6, Convert.ToInt32(await columnsCommand.ExecuteScalarAsync()));
        }

        await using (var constraintsCommand = connection.CreateCommand())
        {
            constraintsCommand.CommandText =
                """
                SELECT
                    (SELECT COUNT(*) FROM sys.key_constraints AS k
                     INNER JOIN sys.tables AS t ON k.parent_object_id = t.object_id
                     WHERE t.schema_id = SCHEMA_ID(N'dbo')
                       AND t.name = N'market_reaction_research_context' AND k.type = N'PK')
                  + (SELECT COUNT(*) FROM sys.foreign_keys AS fk
                     INNER JOIN sys.tables AS t ON fk.parent_object_id = t.object_id
                     WHERE t.schema_id = SCHEMA_ID(N'dbo')
                       AND t.name = N'market_reaction_research_context'
                       AND fk.name = N'FK_market_reaction_research_context_market_reaction_assessment_AssessmentId');
                """;
            Assert.Equal(2, Convert.ToInt32(await constraintsCommand.ExecuteScalarAsync()));
        }

        await using (var indexesCommand = connection.CreateCommand())
        {
            indexesCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.indexes AS i
                INNER JOIN sys.tables AS t ON i.object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND t.name = N'market_reaction_research_context'
                  AND i.name IN (
                    N'IX_market_reaction_research_context_Symbol_SessionId_AsOfUtc',
                    N'IX_market_reaction_research_context_EpisodeId');
                """;
            Assert.Equal(2, Convert.ToInt32(await indexesCommand.ExecuteScalarAsync()));
        }
    }

    private static async Task AssertMultiSessionStructuralSchemaAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using (var columnsCommand = connection.CreateCommand())
        {
            columnsCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.columns AS c
                INNER JOIN sys.tables AS t ON c.object_id = t.object_id
                WHERE t.schema_id = SCHEMA_ID(N'dbo')
                  AND t.name = N'multi_session_structural_assessment'
                  AND c.name IN (
                    N'Id', N'Symbol', N'CurrentSessionId', N'AsOfUtc',
                    N'EvidenceKnownAtUtc', N'Status', N'TrendState',
                    N'DefinitionVersion', N'ConfigurationVersion',
                    N'HistoricalProvider', N'HistoricalFeed',
                    N'HistoricalSourceKind', N'CalendarId',
                    N'HistoricalSessionIdsJson', N'SupportZoneCount',
                    N'ResistanceZoneCount', N'OmittedSupportZoneCount',
                    N'OmittedResistanceZoneCount', N'AssessmentJson',
                    N'AssessmentMaterialDigest');
                """;
            Assert.Equal(20, Convert.ToInt32(await columnsCommand.ExecuteScalarAsync()));
        }

        await using (var indexesCommand = connection.CreateCommand())
        {
            indexesCommand.CommandText =
                """
                SELECT COUNT(*)
                FROM sys.indexes
                WHERE object_id = OBJECT_ID(N'dbo.multi_session_structural_assessment')
                  AND name IN (
                    N'IX_multi_session_structural_assessment_Symbol_CurrentSessionId_AsOfUtc',
                    N'IX_multi_session_structural_assessment_AssessmentMaterialDigest');
                """;
            Assert.Equal(2, Convert.ToInt32(await indexesCommand.ExecuteScalarAsync()));
        }
    }

    private static async Task RemoveMigrationHistoryEntryAsync(string connectionString, string migrationId)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM dbo.__EFMigrationsHistory WHERE MigrationId = @migrationId;";
        command.Parameters.AddWithValue("@migrationId", migrationId);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    private sealed record IsolatedDatabase(string Name, string ConnectionString);
}
