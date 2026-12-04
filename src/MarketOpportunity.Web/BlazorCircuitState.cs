using Microsoft.AspNetCore.Components.Server.Circuits;

namespace MarketOpportunity.Web;

public sealed class BlazorCircuitState
{
    private int _connected = 1;

    public bool IsConnected => Volatile.Read(ref _connected) != 0;

    public event Action? Connected;

    public void SetDisconnected()
    {
        Interlocked.Exchange(ref _connected, 0);
    }

    public void SetConnected()
    {
        if (Interlocked.Exchange(ref _connected, 1) == 0)
        {
            Connected?.Invoke();
        }
    }
}

public sealed class DashboardCircuitHandler(BlazorCircuitState state) : CircuitHandler
{
    public override Task OnCircuitOpenedAsync(
        Circuit circuit,
        CancellationToken cancellationToken)
    {
        state.SetConnected();
        return Task.CompletedTask;
    }

    public override Task OnConnectionDownAsync(
        Circuit circuit,
        CancellationToken cancellationToken)
    {
        state.SetDisconnected();
        return Task.CompletedTask;
    }

    public override Task OnConnectionUpAsync(
        Circuit circuit,
        CancellationToken cancellationToken)
    {
        state.SetConnected();
        return Task.CompletedTask;
    }

    public override Task OnCircuitClosedAsync(
        Circuit circuit,
        CancellationToken cancellationToken)
    {
        state.SetDisconnected();
        return Task.CompletedTask;
    }
}
