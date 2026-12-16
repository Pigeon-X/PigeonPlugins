using System.Collections.Immutable;
using Terraria;
using Terraria.IO;
using TShockAPI;
using UnifiedServerProcess;
using UnifierTSL;
using UnifierTSL.Module;
using UnifierTSL.Plugins;
using UnifierTSL.Servers;

[assembly: CoreModule]

namespace PigeonCityPolicy;

[PluginMetadata("PigeonCityPolicy", "0.1.2", "Pigeon", "Fixed map and world rules for the UTSL city")]
public sealed partial class CityPolicy : BasePlugin
{
    public sealed class Settings
    {
        public string World { get; init; } = "";
        public string[]? Worlds { get; init; }
    }

    private readonly List<Action> unsubscribe = [];
    private readonly HashSet<string> worlds = new(StringComparer.Ordinal);
    private string world = "";
    private CancellationTokenSource? lifetime;

    public override async Task InitializeAsync(IPluginConfigRegistrar registrar,
        ImmutableArray<PluginInitInfo> previous, CancellationToken cancellationToken = default)
    {
        var handle = registrar.CreateConfigRegistration<Settings>("policy.json", ConfigFormat.SystemTextJson)
            .WithDefault(() => new Settings())
            .TriggerReloadOnExternalChange(false)
            .Complete();
        var settings = await handle.RequestAsync(cancellationToken: cancellationToken);
        world = settings?.World ?? "";
        if (string.IsNullOrWhiteSpace(world))
        {
            UnifierApi.Logger.Warning("[PigeonCityPolicy] No World configured. Policy inactive.");
            return;
        }
        worlds.Add(world);
        foreach (var name in settings?.Worlds ?? [])
        {
            if (string.Equals(name, world, StringComparison.Ordinal))
                continue;
            if (world == "流光城" && name is "流光城·西" or "流光城·东")
                worlds.Add(name);
            else
                UnifierApi.Logger.Warning($"[PigeonCityPolicy] Ignoring unsupported additional world '{name}'.");
        }

        try
        {
            Bind(() => On.Terraria.IO.WorldFileSystemContext.SaveWorld += GateSave,
                 () => On.Terraria.IO.WorldFileSystemContext.SaveWorld -= GateSave);
            Bind(() => On.Terraria.IO.WorldFileSystemContext.InternalSaveWorld += GateInternalSave,
                 () => On.Terraria.IO.WorldFileSystemContext.InternalSaveWorld -= GateInternalSave);
            Bind(() => On.Terraria.MainSystemContext.DoUpdate_AutoSave += SkipAutoSave,
                 () => On.Terraria.MainSystemContext.DoUpdate_AutoSave -= SkipAutoSave);
            Bind(() => On.Terraria.NetplaySystemContext.StartServer += StartServer,
                 () => On.Terraria.NetplaySystemContext.StartServer -= StartServer);
            BindEnvironment();
            BindProtection();
            BindTransferNotifications();
            var command = new Command(Permissions.worldsave, SaveFromCommand, "citysave")
            {
                HelpText = "Write the current city map to its official world file."
            };
            Bind(() => Commands.ChatCommands.Add(command), () => Commands.ChatCommands.Remove(command));
            lifetime = new CancellationTokenSource();
            UnifierApi.Logger.Info($"[PigeonCityPolicy] Active for UTSL worlds: {string.Join(", ", worlds)}. Default citysave target: {world}.");
        }
        catch
        {
            Stop();
            throw;
        }
    }

    private bool IsCity(RootContext? root) => root is ServerContext server && worlds.Contains(server.Name);

    private void Bind(Action subscribe, Action remove)
    {
        subscribe();
        unsubscribe.Add(remove);
    }

    private void Stop()
    {
        if (lifetime is { } cancellation)
        {
            lifetime = null;
            cancellation.Cancel();
            cancellation.Dispose();
        }
        for (var i = unsubscribe.Count - 1; i >= 0; i--) unsubscribe[i]();
        unsubscribe.Clear();
    }

    public override Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        Stop();
        return Task.CompletedTask;
    }

    public override async ValueTask DisposeAsync(bool isDisposing)
    {
        Stop();
        await base.DisposeAsync(isDisposing);
    }
}
