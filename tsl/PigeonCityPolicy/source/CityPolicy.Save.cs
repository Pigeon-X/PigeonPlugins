using Terraria;
using Terraria.IO;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Servers;

namespace PigeonCityPolicy;

public sealed partial class CityPolicy
{
    // The native save call is synchronous. Authority must not flow into queued saves.
    [ThreadStatic] private static WorldFileSystemContext? authorizedSave;

    private void GateSave(On.Terraria.IO.WorldFileSystemContext.orig_SaveWorld orig,
        WorldFileSystemContext self, bool resetTime, bool useTemps, bool canBeSkipped)
    {
        if (!IsCity(self.root) || ReferenceEquals(authorizedSave, self))
            orig(self, resetTime, useTemps, canBeSkipped);
    }

    private void GateInternalSave(On.Terraria.IO.WorldFileSystemContext.orig_InternalSaveWorld orig,
        WorldFileSystemContext self, bool useCloudSaving, bool resetTime, bool useTemps)
    {
        if (!IsCity(self.root))
        {
            orig(self, useCloudSaving, resetTime, useTemps);
            return;
        }

        if (ReferenceEquals(authorizedSave, self))
        {
            orig(self, useCloudSaving, resetTime, useTemps);
        }
    }

    private void SkipAutoSave(On.Terraria.MainSystemContext.orig_DoUpdate_AutoSave orig, MainSystemContext self)
    {
        if (!IsCity(self.root)) orig(self);
    }

    private void StartServer(On.Terraria.NetplaySystemContext.orig_StartServer orig, NetplaySystemContext self)
    {
        orig(self);
        if (!IsCity(self.root)) return;
        self.SaveOnServerExit = false;
        SetClearDay(self.root);
    }

    private ServerContext? RunningDefaultCity() => UnifiedServerCoordinator.Servers
        .SingleOrDefault(server => server.IsRunning && string.Equals(server.Name, world, StringComparison.Ordinal));

    private void SaveFromCommand(CommandArgs args)
    {
        var server = args.Server ?? RunningDefaultCity();
        if (args.Executor.IsRest || args.Parameters.Count != 0 || server is null || !server.IsRunning || !IsCity(server))
        {
            args.Executor.SendErrorMessage("请在流光城或启动器控制台使用 citysave。");
            return;
        }

        // Queue onto the target world's update thread. Never hold a save authorization across an await.
        _ = SaveOnUpdateThreadAsync(server, args.Executor, lifetime?.Token ?? new CancellationToken(true));
    }

    private async Task SaveOnUpdateThreadAsync(ServerContext server, CommandExecutor executor, CancellationToken ct)
    {
        try
        {
            await server.Dispatcher.InvokeAsync(() =>
            {
                var path = server.Main.worldPathName;
                if (!server.IsRunning || server.Netplay.Disconnect || string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    throw new InvalidOperationException("主城未处于可保存状态，或正式地图文件不存在。");

                // Check again after dispatch in case the player changed worlds or lost the permission.
                if (executor.IsClient && (TShock.Players[executor.UserId] is not { } actor ||
                    actor.GetCurrentServer() != server || !actor.HasPermission(Permissions.worldsave)))
                    throw new InvalidOperationException("玩家已离开主城或不再具有地图保存权限。");

                SetClearDay(server);
                var previous = authorizedSave;
                authorizedSave = server.WorldFile;
                try { server.WorldFile.SaveWorld(); }
                finally { authorizedSave = previous; }

                server.Log.Info($"[PigeonCityPolicy] citysave finished for {Path.GetFileName(path)} ({executor.Name}).");
            }, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            server.Log.Error($"[PigeonCityPolicy] citysave failed: {ex.Message}");
        }
    }
}
