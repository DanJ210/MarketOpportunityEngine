using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MarketOpportunity.Analytics;
using MarketOpportunity.Application;
using MarketOpportunity.Domain;
using Microsoft.EntityFrameworkCore;

namespace MarketOpportunity.Infrastructure;

public sealed class EfMultiSessionStructureStore(MarketOpportunityDbContext dbContext)
    : IMultiSessionStructureStore
{
    public async Task PersistAsync(
        MultiSessionStructuralWarmupResult result,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        var assessment = result.Assessment
            ?? throw new ArgumentException(
                "Only completed non-null A.2.6 assessments can be persisted.",
                nameof(result));
        Validate(result, assessment);
        var assessmentJson =
            MultiSessionStructurePersistenceSerializer.Serialize(assessment);
        var digest = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(
                MultiSessionStructurePersistenceSerializer.SerializeMaterial(assessment))));
        var historicalSessionIdsJson = JsonSerializer.Serialize(
            assessment.HistoricalSessionIds,
            JsonSerializerOptions.Web);
        var existing = await dbContext.MultiSessionStructuralAssessments
            .SingleOrDefaultAsync(item => item.Id == assessment.Id, cancellationToken);
        if (existing is not null)
        {
            if (!string.Equals(
                    existing.AssessmentJson,
                    assessmentJson,
                    StringComparison.Ordinal)
                || !string.Equals(
                    existing.AssessmentMaterialDigest,
                    digest,
                    StringComparison.Ordinal)
                || !string.Equals(
                    existing.HistoricalSessionIdsJson,
                    historicalSessionIdsJson,
                    StringComparison.Ordinal)
                || !string.Equals(
                    existing.HistoricalProvider,
                    result.Outcome.Scope.HistoricalProvider,
                    StringComparison.Ordinal)
                || !string.Equals(
                    existing.HistoricalFeed,
                    result.Outcome.Scope.HistoricalFeed,
                    StringComparison.Ordinal)
                || !string.Equals(
                    existing.HistoricalSourceKind,
                    result.Outcome.Scope.HistoricalSourceKind,
                    StringComparison.Ordinal)
                || !string.Equals(
                    existing.CalendarId,
                    result.Outcome.CalendarId,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Multi-session structural assessment '{assessment.Id}' is immutable and already has different values.");
            }

            return;
        }

        dbContext.MultiSessionStructuralAssessments.Add(
            new MultiSessionStructuralAssessmentEntity
            {
                Id = assessment.Id,
                Symbol = assessment.Symbol,
                CurrentSessionId = assessment.CurrentSessionId,
                AsOfUtc = assessment.AssessmentAsOfUtc,
                EvidenceKnownAtUtc = assessment.EvidenceKnownAtUtc,
                Status = assessment.Completeness.Status.ToString(),
                TrendState = assessment.Trend.State.ToString(),
                DefinitionVersion = assessment.DefinitionVersion,
                ConfigurationVersion = assessment.ConfigurationVersion,
                HistoricalProvider = result.Outcome.Scope.HistoricalProvider,
                HistoricalFeed = result.Outcome.Scope.HistoricalFeed,
                HistoricalSourceKind = result.Outcome.Scope.HistoricalSourceKind,
                CalendarId = result.Outcome.CalendarId,
                HistoricalSessionIdsJson = historicalSessionIdsJson,
                SupportZoneCount = assessment.SupportZones.Count,
                ResistanceZoneCount = assessment.ResistanceZones.Count,
                OmittedSupportZoneCount = assessment.OmittedSupportZoneCount,
                OmittedResistanceZoneCount = assessment.OmittedResistanceZoneCount,
                AssessmentJson = assessmentJson,
                AssessmentMaterialDigest = digest
            });
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    private static void Validate(
        MultiSessionStructuralWarmupResult result,
        MultiSessionStructuralAssessment assessment)
    {
        if (!assessment.Symbol.Equals(
                result.Outcome.Scope.Symbol,
                StringComparison.OrdinalIgnoreCase)
            || !assessment.CurrentSessionId.Equals(
                result.Outcome.Scope.CurrentSessionId,
                StringComparison.Ordinal)
            || assessment.DefinitionVersion != MultiSessionStructuralEvaluator.DefinitionVersion
            || !assessment.ConfigurationVersion.Equals(
                result.Outcome.Scope.ScannerConfigurationVersion,
                StringComparison.Ordinal)
            || !assessment.HistoricalSessionIds.SequenceEqual(
                result.Outcome.HistoricalSessionIds,
                StringComparer.Ordinal)
            || string.IsNullOrWhiteSpace(result.Outcome.Scope.HistoricalProvider)
            || string.IsNullOrWhiteSpace(result.Outcome.Scope.HistoricalFeed)
            || string.IsNullOrWhiteSpace(result.Outcome.Scope.HistoricalSourceKind))
        {
            throw new InvalidOperationException(
                "The multi-session structural assessment does not match its production warm-up scope.");
        }
    }
}

public static class MultiSessionStructurePersistenceSerializer
{
    public const int MaximumAssessmentBytes = 16 * 1024;
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    public static string Serialize(MultiSessionStructuralAssessment assessment)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        var bounded = assessment;
        var supportZones = assessment.SupportZones.ToArray();
        var resistanceZones = assessment.ResistanceZones.ToArray();
        var json = SerializeMaterial(bounded);
        var bytes = Encoding.UTF8.GetByteCount(json);

        while (bytes > MaximumAssessmentBytes)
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
            if (removableRepresentative.zone is null)
            {
                throw new InvalidOperationException(
                    $"Multi-session assessment '{assessment.Id}' remains {bytes} bytes without " +
                    $"representative observations; the persistence limit is " +
                    $"{MaximumAssessmentBytes} bytes.");
            }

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

            bounded = assessment with
            {
                SupportZones = supportZones,
                ResistanceZones = resistanceZones
            };
            json = SerializeMaterial(bounded);
            bytes = Encoding.UTF8.GetByteCount(json);
        }

        return json;
    }

    internal static string SerializeMaterial(MultiSessionStructuralAssessment assessment) =>
        JsonSerializer.Serialize(assessment, JsonOptions);
}
