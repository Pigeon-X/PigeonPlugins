using System.Collections.Concurrent;
using EdgeStitch.Config;
using UnifierTSL;
using UnifierTSL.Servers;

namespace EdgeStitch.Core;

// Empty UTSL worlds drain their dispatcher but don't raise Game.PostUpdate.
// Queue at most one sample per world. Never wait for one world from another.
internal sealed class SyncPulse : IDisposable
{
    private readonly EdgeTransferManager manager;
    private readonly WorldSync sync;
    private readonly ConcurrentDictionary<ServerContext, byte> pending = new();
    private readonly Timer timer;
    private volatile bool stopped;

    public SyncPulse(EdgeTransferManager manager, WorldSync sync)
    {
        this.manager = manager;
        this.sync = sync;
        timer = new Timer(Pulse, null, 250, 250);
    }

    private void Pulse(object? state)
    {
        var cfg = manager.Config;
        if (stopped || !cfg.Enabled || !cfg.SyncEnabled) return;
        foreach (var server in UnifiedServerCoordinator.Servers)
        {
            if (!server.IsRunning || !cfg.WorldChain.Contains(server.Name, StringComparer.OrdinalIgnoreCase)
                || !pending.TryAdd(server, 0)) continue;
            try
            {
                server.Dispatcher.Post(() =>
                {
                    try
                    {
                        if (!stopped && ReferenceEquals(manager.Config, cfg) && server.IsRunning)
                            sync.Tick(server, cfg);
                    }
                    finally { pending.TryRemove(server, out _); }
                });
            }
            catch (InvalidOperationException) { pending.TryRemove(server, out _); } // Dispatcher closed during shutdown.
        }
    }

    public void Dispose()
    {
        stopped = true;
        timer.Dispose();
    }
}