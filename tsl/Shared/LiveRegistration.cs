using Newtonsoft.Json.Linq;
using UnifierTSL.Plugins;

#if MAPTP_LIVE
namespace MapTeleport;
public sealed partial class MapTeleport : IHotReloadPlugin
#else
namespace UserCheck;
public partial class HelpPlus : IHotReloadPlugin
#endif
{
    // Only runtime registrations move. Config and game state stay with the current server.
    public ValueTask<HotReloadExportResult> ExportHotReloadStateAsync(HotReloadExportContext context,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(context.SchemaVersion == 1
            ? HotReloadExportResult.Success(new JObject())
            : HotReloadExportResult.Reject(HotReloadReasonCode.UnsupportedSchema));

    public Task<HotReloadPrepareResult> PrepareHotReloadAsync(HotReloadPrepareContext context,
        CancellationToken cancellationToken = default)
    {
        if (context.Envelope.SchemaVersion != 1)
            return Task.FromResult(HotReloadPrepareResult.Reject(HotReloadReasonCode.UnsupportedSchema));
#if !MAPTP_LIVE
        Config.Read();
#endif
        return Task.FromResult(HotReloadPrepareResult.Success());
    }

    public Task<HotReloadActivateResult> ActivateHotReloadAsync(HotReloadActivateContext context,
        CancellationToken cancellationToken = default)
    {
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
