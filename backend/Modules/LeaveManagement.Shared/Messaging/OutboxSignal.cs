namespace LeaveManagement.Shared.Messaging;

/// <summary>Wakes the publisher after a commit, so that events do not wait for its next look at the outbox.</summary>
internal sealed class OutboxSignal
{
    private readonly SemaphoreSlim signal = new(0, 1);

    public void EventsSaved()
    {
        try
        {
            signal.Release();
        }
        catch (SemaphoreFullException)
        {
            // It is already awake
        }
    }

    public Task WaitAsync(TimeSpan atMost, CancellationToken cancellationToken)
    {
        return signal.WaitAsync(atMost, cancellationToken);
    }
}
