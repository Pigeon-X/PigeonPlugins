using System.Collections.Immutable;
using System.Diagnostics;
using LazyAPI.Utility;
using UnifierTSL;
using UnifierTSL.Plugins;

namespace LazyAPI;

[PluginMetadata("LazyAPI", "1.1.0", "cc004 & members of UnrealMultiple, Pigeon-X", "LazyAPI for UTSL")]
public sealed class TimingPlugin : BasePlugin
{
    public override int InitializationOrder => 4;
    private CancellationTokenSource? lifetime;
    private Task clock = Task.CompletedTask;

    public override Task InitializeAsync(IPluginConfigRegistrar registrar,
        ImmutableArray<PluginInitInfo> previous, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (lifetime is not null) throw new InvalidOperationException("LazyAPI is already running.");
        lifetime = new CancellationTokenSource();
        clock = RunClockAsync(lifetime.Token);
        return Task.CompletedTask;
    }

    private static async Task RunClockAsync(CancellationToken token)
    {
        // UTSL drains dispatcher queues even when an idle world skips Main.Update.
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(16));
        var elapsed = Stopwatch.StartNew();
        long previousTick = 0;
        void Advance()
        {
            long currentTick = (long)(elapsed.Elapsed.TotalSeconds * 60);
            // Allow for dispatcher latency without replaying a long stall.
            long due = Math.Min(4, currentTick - previousTick);
            previousTick = currentTick;
            for (long i = 0; i < due && !token.IsCancellationRequested; i++)
                TimingUtils.Advance(error => UnifierApi.Logger.Error($"LazyAPI scheduled action failed: {error}"));
        }
        try
        {
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                var server = UnifiedServerCoordinator.Servers.FirstOrDefault(s => s.IsRunning && !s.Netplay.Disconnect);
                if (server is null)
                {
                    previousTick = (long)(elapsed.Elapsed.TotalSeconds * 60);
                    continue;
                }
                try
                {
                    await server.Dispatcher.InvokeAsync(Advance, token).WaitAsync(token).ConfigureAwait(false);
                }
                catch (ObjectDisposedException) { /* The next tick selects a remaining world. */ }
                catch (InvalidOperationException) when (!server.IsRunning || server.Netplay.Disconnect) { }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public override async Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        if (lifetime is null) return;
        lifetime.Cancel();
        try { await clock.ConfigureAwait(false); }
        finally
        {
            TimingUtils.Clear();
            lifetime.Dispose();
            lifetime = null;
        }
    }

    public override ValueTask DisposeAsync(bool isDisposing)
    {
        return isDisposing ? new ValueTask(ShutdownAsync()) : ValueTask.CompletedTask;
    }
}
