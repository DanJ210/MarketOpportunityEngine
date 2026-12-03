using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using MarketOpportunity.Application;
using MarketOpportunity.Domain;

namespace MarketOpportunity.Web;

public sealed class MarketSituationPersistenceDispatcher(
    IServiceScopeFactory scopeFactory,
    ApplicationTerminalOutcomeTracker terminalOutcome,
    IHostApplicationLifetime lifetime,
    ILogger<MarketSituationPersistenceDispatcher> logger,
    TimeProvider timeProvider,
    LiveValidationDiagnostics? diagnostics = null)
    : IMarketSituationPersistenceDispatcher, IAsyncDisposable
{
    private const int Capacity = 4;
    private const int WorkerCount = 1;
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);
    private readonly Channel<MarketSituationEvaluation> _channel =
        Channel.CreateBounded<MarketSituationEvaluation>(new BoundedChannelOptions(Capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = false,
            SingleWriter = true
        });
    private readonly object _sync = new();
    private readonly CancellationTokenSource _workerCancellation = new();
    private Task? _workers;

    public async Task EnqueueAsync(
        MarketSituationEvaluation evaluation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        StartWorkers();
        try
        {
            await _channel.Writer.WriteAsync(evaluation, cancellationToken);
        }
        catch (ChannelClosedException)
        {
            if (_workers is not null)
            {
                await _workers;
            }
            throw;
        }
    }

    public async Task CompleteAsync(CancellationToken cancellationToken)
    {
        Task? workers;
        lock (_sync)
        {
            _channel.Writer.TryComplete();
            workers = _workers;
        }

        if (workers is null)
        {
            return;
        }

        using var cancellationRegistration = cancellationToken.Register(
            () => _workerCancellation.Cancel());
        await workers;
    }

    private void StartWorkers()
    {
        lock (_sync)
        {
            if (_workers is not null)
            {
                return;
            }

            _workers = Task.WhenAll(
                Enumerable.Range(0, WorkerCount).Select(_ => WorkerAsync()));
        }
    }

    private async Task WorkerAsync()
    {
        try
        {
            await foreach (var evaluation in _channel.Reader.ReadAllAsync(
                               _workerCancellation.Token))
            {
                var started = timeProvider.GetTimestamp();
                try
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var store = scope.ServiceProvider.GetRequiredService<IMarketSituationStore>();
                    var metrics = await store.PersistWithMetricsAsync(
                        evaluation,
                        _workerCancellation.Token);
                    if (metrics is not null)
                    {
                        diagnostics?.MarketSituationPersistenceCompleted(
                            metrics,
                            timeProvider.GetElapsedTime(started).TotalMilliseconds);
                    }
                }
                catch (OperationCanceledException) when (
                    _workerCancellation.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    RecordFailure(evaluation, started, exception);
                    _channel.Writer.TryComplete(exception);
                    throw new ScannerPersistenceException(
                        "Scanner MarketSituation background persistence failed.",
                        exception);
                }
            }
        }
        catch (ChannelClosedException)
        {
        }
        catch (OperationCanceledException) when (_workerCancellation.IsCancellationRequested)
        {
            while (_channel.Reader.TryRead(out _))
            {
            }
        }
    }

    private void RecordFailure(
        MarketSituationEvaluation evaluation,
        long started,
        Exception exception)
    {
        diagnostics?.MarketSituationPersistenceFailed(
            evaluation.CandidateSet.CandidateSetId,
            evaluation.CandidateSet.TotalCandidateCount,
            Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(
                evaluation.Assessment,
                JsonOptions)),
            timeProvider.GetElapsedTime(started).TotalMilliseconds,
            exception.GetType().Name);
        terminalOutcome.RecordFailure(
            ApplicationTerminalOutcomeCategory.PersistenceTerminalFailure,
            exception.GetType().Name,
            nameof(MarketSituationPersistenceDispatcher));
        logger.LogCritical(
            exception,
            "Background MarketSituation persistence failed for candidate set {CandidateSetId}.",
            evaluation.CandidateSet.CandidateSetId);
        lifetime.StopApplication();
    }

    public async ValueTask DisposeAsync()
    {
        Task? workers;
        lock (_sync)
        {
            _channel.Writer.TryComplete();
            workers = _workers;
        }

        _workerCancellation.Cancel();
        if (workers is not null)
        {
            await workers;
        }

        _workerCancellation.Dispose();
    }
}
