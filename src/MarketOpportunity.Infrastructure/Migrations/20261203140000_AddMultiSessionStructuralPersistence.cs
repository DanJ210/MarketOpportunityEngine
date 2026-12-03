using MarketOpportunity.Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MarketOpportunity.Infrastructure.Migrations;

[DbContext(typeof(MarketOpportunityDbContext))]
[Migration("20261203140000_AddMultiSessionStructuralPersistence")]
public sealed class AddMultiSessionStructuralPersistence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.multi_session_structural_assessment', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.multi_session_structural_assessment
                (
                    Id uniqueidentifier NOT NULL
                        CONSTRAINT PK_multi_session_structural_assessment PRIMARY KEY,
                    Symbol nvarchar(32) NOT NULL,
                    CurrentSessionId nvarchar(64) NOT NULL,
                    AsOfUtc datetimeoffset NOT NULL,
                    EvidenceKnownAtUtc datetimeoffset NULL,
                    Status nvarchar(32) NOT NULL,
                    TrendState nvarchar(32) NOT NULL,
                    DefinitionVersion nvarchar(64) NOT NULL,
                    ConfigurationVersion nvarchar(64) NOT NULL,
                    HistoricalProvider nvarchar(64) NOT NULL,
                    HistoricalFeed nvarchar(64) NOT NULL,
                    HistoricalSourceKind nvarchar(128) NOT NULL,
                    CalendarId nvarchar(128) NULL,
                    HistoricalSessionIdsJson nvarchar(max) NOT NULL,
                    SupportZoneCount int NOT NULL,
                    ResistanceZoneCount int NOT NULL,
                    OmittedSupportZoneCount int NOT NULL,
                    OmittedResistanceZoneCount int NOT NULL,
                    AssessmentJson nvarchar(max) NOT NULL,
                    AssessmentMaterialDigest char(64)
                        COLLATE Latin1_General_100_BIN2 NOT NULL
                );
            END;
            IF NOT EXISTS
            (
                SELECT 1 FROM sys.indexes
                WHERE object_id = OBJECT_ID(N'dbo.multi_session_structural_assessment')
                  AND name = N'IX_multi_session_structural_assessment_Symbol_CurrentSessionId_AsOfUtc'
            )
                CREATE INDEX IX_multi_session_structural_assessment_Symbol_CurrentSessionId_AsOfUtc
                    ON dbo.multi_session_structural_assessment (Symbol, CurrentSessionId, AsOfUtc);
            IF NOT EXISTS
            (
                SELECT 1 FROM sys.indexes
                WHERE object_id = OBJECT_ID(N'dbo.multi_session_structural_assessment')
                  AND name = N'IX_multi_session_structural_assessment_AssessmentMaterialDigest'
            )
                CREATE INDEX IX_multi_session_structural_assessment_AssessmentMaterialDigest
                    ON dbo.multi_session_structural_assessment (AssessmentMaterialDigest);
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.multi_session_structural_assessment', N'U') IS NOT NULL
                DROP TABLE dbo.multi_session_structural_assessment;
            """);
}
