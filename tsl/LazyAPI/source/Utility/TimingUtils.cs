namespace LazyAPI.Utility;

public static class TimingUtils
{
    private static readonly object gate = new();
    private static readonly PriorityQueue<Action, long> scheduled = new();
    private static long timer;
    public static long Timer => System.Threading.Interlocked.Read(ref timer);

    public static void Schedule(int interval, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        int repeatDelay = Math.Max(1, interval);
        void Wrapper()
        {
            action();
            Delayed(repeatDelay, Wrapper);
        }

        Delayed(repeatDelay, Wrapper);
    }

    public static void Delayed(int delay, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (gate)
        {
            scheduled.Enqueue(action, delay + timer);
        }
    }

    internal static void Advance(Action<Exception> onError)
    {
        List<Action>? due = null;
        lock (gate)
        {
            long tick = System.Threading.Interlocked.Increment(ref timer);
            while (scheduled.TryPeek(out var action, out var time) && time <= tick)
            {
                (due ??= new()).Add(action);
                scheduled.Dequeue();
            }
        }

        if (due is null)
        {
            return;
        }

        foreach (Action action in due)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                onError(exception);
            }
        }
    }
}
