using MarketOpportunity.Web;

namespace MarketOpportunity.IntegrationTests;

public sealed class BlazorCircuitStateTests
{
    [Fact]
    public void Reconnect_notifies_once_and_only_after_a_disconnect()
    {
        var state = new BlazorCircuitState();
        var notifications = 0;
        state.Connected += () => notifications++;

        state.SetConnected();
        Assert.True(state.IsConnected);
        Assert.Equal(0, notifications);

        state.SetDisconnected();
        state.SetDisconnected();
        Assert.False(state.IsConnected);
        Assert.Equal(0, notifications);

        state.SetConnected();
        state.SetConnected();
        Assert.True(state.IsConnected);
        Assert.Equal(1, notifications);
    }
}
