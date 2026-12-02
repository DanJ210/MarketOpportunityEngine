namespace MarketOpportunity.Application;

public sealed record LivePipelineOptions
{
    public const int DefaultGracefulShutdownTimeoutSeconds = 300;
    public const int DefaultMarketSituationRefreshIntervalSeconds = 900;

    public int GracefulShutdownTimeoutSeconds { get; init; } =
        DefaultGracefulShutdownTimeoutSeconds;
    public int MarketSituationRefreshIntervalSeconds { get; init; } =
        DefaultMarketSituationRefreshIntervalSeconds;

    public TimeSpan GracefulShutdownTimeout =>
        TimeSpan.FromSeconds(GracefulShutdownTimeoutSeconds);
    public TimeSpan MarketSituationRefreshInterval =>
        TimeSpan.FromSeconds(MarketSituationRefreshIntervalSeconds);

    public void Validate()
    {
        if (GracefulShutdownTimeoutSeconds is < 1 or > 300)
        {
            throw new InvalidOperationException(
                "Graceful shutdown timeout must be between 1 and 300 seconds.");
        }

        if (MarketSituationRefreshIntervalSeconds is < 1 or > 3_600)
        {
            throw new InvalidOperationException(
                "MarketSituation refresh interval must be between 1 and 3600 seconds.");
        }
    }

    public bool ShouldRefreshMarketSituation(
        DateTimeOffset? lastRefreshedAtUtc,
        DateTimeOffset evaluatedAtUtc) =>
        lastRefreshedAtUtc is null
        || evaluatedAtUtc < lastRefreshedAtUtc.Value
        || evaluatedAtUtc - lastRefreshedAtUtc.Value >= MarketSituationRefreshInterval;
}
