using Newtonsoft.Json.Linq;
using UnifierTSL.Plugins;
using UnifierTSL;

namespace TeleportRequest;

public sealed partial class TeleportRequestPlugin : IHotReloadPlugin
{
    private const string Busy = "有玩家在线、待处理请求或传送尚未结束。请在空服时重试。";

    private bool CanSwitch()
    {
        lock (_gate)
            return _incoming.Count == 0 && Volatile.Read(ref _inFlight) == 0 &&
                UnifiedServerCoordinator.ActiveConnections == 0 &&
                !UnifiedServerCoordinator.globalClients.Any(client => client.IsActive);
    }

    // No socket, visit or preference can be handed to a new assembly.
    public ValueTask<HotReloadExportResult> ExportHotReloadStateAsync(HotReloadExportContext context,
        CancellationToken cancellationToken = default)
    {
        if (context.SchemaVersion != 1)
            return ValueTask.FromResult(HotReloadExportResult.Reject(HotReloadReasonCode.UnsupportedSchema));
        if (context.RuntimeSnapshot.ActiveConnections != 0 || context.RuntimeSnapshot.Players.Any(p => p.IsActive) || !CanSwitch())
            return ValueTask.FromResult(HotReloadExportResult.Reject(HotReloadReasonCode.RejectedByOld, Busy));
        return ValueTask.FromResult(HotReloadExportResult.Success(new JObject()));
    }

    public Task<HotReloadPrepareResult> PrepareHotReloadAsync(HotReloadPrepareContext context,
        CancellationToken cancellationToken = default)
    {
        if (context.Envelope.SchemaVersion != 1)
            return Task.FromResult(HotReloadPrepareResult.Reject(HotReloadReasonCode.UnsupportedSchema));
        LoadConfig(create: false);
        return Task.FromResult(CanSwitch() ? HotReloadPrepareResult.Success() :
            HotReloadPrepareResult.Reject(HotReloadReasonCode.RejectedByNew, Busy));
    }

    public Task<HotReloadActivateResult> ActivateHotReloadAsync(HotReloadActivateContext context,
        CancellationToken cancellationToken = default)
    {
        if (!CanSwitch())
            return Task.FromResult(HotReloadActivateResult.Reject(HotReloadReasonCode.RejectedByNew, Busy));
        Attach();
        return Task.FromResult(HotReloadActivateResult.Success());
    }

    public Task<HotReloadAbortResult> ResumeAfterHotReloadAbortAsync(HotReloadAbortContext context,
        CancellationToken cancellationToken = default)
    {
        Attach();
        return Task.FromResult(HotReloadAbortResult.Success());
    }
}
