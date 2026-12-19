using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.Json;
using EdgeStitch;
using EdgeStitch.Core;
using Microsoft.Xna.Framework;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Plugins;
using UnifierTSL.Servers;

namespace MyPotWorld.Survival;

// A survival build of MyPotWorld. Use only operator-designated same-size maps.
// Never generate, clear or copy a player's inventory or a running world.
[PluginMetadata("MyPotWorld", "0.8.0", "Pigeon-X / 星梦", "生存里世界与原位返程")]
public sealed class SurvivalPlugin : BasePlugin
{
    private sealed record Slot(string Map, Guid Identity, int? OwnerId, string? OwnerName)
    {
        public bool Allows(TSPlayer p) => OwnerId == null ? OwnerName == null :
            p.Account.ID == OwnerId && p.Account.Name == OwnerName;
    }
    private sealed record Passage(TSPlayer Actor, ServerContext Source, ServerContext Target, int Account);
    private readonly ConcurrentDictionary<int, Passage> moving = new();
    private Slot[] slots = [];
    private ReturnBook returns = null!;
    private Command enter = null!, leave = null!;
    private volatile bool running;
    public override int InitializationOrder => TShock.Order + 4;

    public override async Task InitializeAsync(IPluginConfigRegistrar registrar,
        ImmutableArray<PluginInitInfo> priorInitializations, CancellationToken cancellationToken = default)
    {
        foreach (var init in priorInitializations)
            if (init.Plugin.Name is "TShock" or "EdgeStitch") await init.InitializationTask;
        string path = Path.Combine(registrar.Directory, "survival.json");
        if (!File.Exists(path)) { TShock.Log.Warning("[MyPotWorld] 未指定里世界，入口已关闭。"); return; }
        slots = JsonSerializer.Deserialize<Slot[]>(File.ReadAllBytes(path)) ?? [];
        if (slots.Length == 0 || slots.Any(s => string.IsNullOrWhiteSpace(s.Map) || s.Identity == Guid.Empty ||
            s.OwnerId is <= 0 || (s.OwnerId == null) != (s.OwnerName == null)) ||
            slots.DistinctBy(s => s.Map, StringComparer.OrdinalIgnoreCase).Count() != slots.Length ||
            slots.DistinctBy(s => s.Identity).Count() != slots.Length || slots.DistinctBy(s => s.OwnerId).Count() != slots.Length)
            throw new InvalidDataException("每张里世界地图须唯一，每名角色至多一张私人图，公共图至多一张。");
        returns = new(Path.Combine(TShock.SavePath, "MyPotWorld", "returns"));
        enter = new Command(Handle, "里世界") { AllowServer = false, HelpText = "进入本服里世界" };
        leave = new Command(Exit, "离开") { AllowServer = false, HelpText = "返回进入里世界前的位置" };
        Commands.ChatCommands.Add(enter);
        Commands.ChatCommands.Add(leave);
        UnifierApi.EventHub.Coordinator.PreServerTransfer.Register(Guard, HandlerPriority.Highest);
        UnifierApi.EventHub.Coordinator.ServerCheckPlayerCanJoinIn.Register(Join, HandlerPriority.Highest);
        running = true;
    }

    private static Guid Id(ServerContext w) => w.Main.ActiveWorldFileData.UniqueId;
    private bool Reserved(ServerContext w) => slots.Any(s => s.Map.Equals(w.Name, StringComparison.OrdinalIgnoreCase));
    private void Join(ref ValueEventNoCancelArgs<ServerCheckPlayerCanJoinIn> e)
    {
        if (Reserved(e.Content.Server)) e.Content.CanJoin = false;
    }
    private void Guard(ref ReadonlyEventArgs<PreServerTransferEvent> args)
    {
        var e = args.Content;
        if (!Reserved(e.Server) && !Reserved(e.Target)) return;
        var p = TShock.Players[e.Who];
        if (running && moving.TryGetValue(e.Who, out var route) && route.Actor == p && p.IsLoggedIn &&
            route.Account == p.Account.ID && route.Source == e.Server && route.Target == e.Target) return;
        args.Handled = args.StopPropagation = true;
        p?.SendInfoMessage(Reserved(e.Server) ? "请用 /离开 返回原位置。" : "请使用 /里世界 进入。");
    }

    private void Handle(CommandArgs args) => Dispatch(args, false);
    private void Exit(CommandArgs args) => Dispatch(args, true);
    private void Dispatch(CommandArgs args, bool exit)
    {
        if (!running || args.Player is not { RealPlayer: true } p || p.GetCurrentServer() is not { } source) return;
        string? option = args.Parameters.FirstOrDefault();
        void Run()
        {
            if (!running || TShock.Players[p.Index] != p || p.GetCurrentServer() != source || !p.Active) return;
            if (!p.IsLoggedIn || p.Account?.ID is not > 0 || p.TPlayer.dead || !source.Main.ServerSideCharacter)
            { p.SendInfoMessage("请先登录生存角色并复活。"); return; }
            try
            {
                if (exit) Return(p, source);
                else Enter(p, source, option);
            }
            catch (Exception ex)
            {
                TShock.Log.Error("[MyPotWorld] " + ex);
                p.SendErrorMessage("暂时无法处理返程记录，请联系管理员。");
            }
        }
        if (source.Dispatcher.CheckAccess()) Run(); else source.Dispatcher.Post(Run);
    }

    private void Enter(TSPlayer player, ServerContext source, string? option)
    {
        if (!WorldTravel.Mainland(source) || Reserved(source) || returns.Read(player.Account.ID) != null)
        { player.SendInfoMessage("已有返程记录，请先用 /离开 返回。"); return; }
        var available = slots.Where(s => s.Allows(player)).OrderByDescending(s => s.OwnerId.HasValue);
        var slot = option switch {
            null => available.FirstOrDefault(),
            "公共" => available.FirstOrDefault(s => !s.OwnerId.HasValue),
            "私人" => available.FirstOrDefault(s => s.OwnerId.HasValue),
            _ => null
        };
        var target = slot == null ? null : UnifiedServerCoordinator.Servers.FirstOrDefault(w => w.IsRunning &&
            w.Name == slot.Map && Id(w) == slot.Identity && !WorldTravel.Mainland(w) && w.Main.ServerSideCharacter);
        if (target == null) { player.SendInfoMessage("该里世界未开放。"); return; }
        var trip = new ReturnPoint(player.Account.ID, player.Account.Name, Id(source), source.Name,
            Id(target), player.X, player.Y, Guid.NewGuid());
        if (!returns.Issue(trip)) { player.SendInfoMessage("已有返程记录，请使用 /离开。"); return; }
        bool accepted = false;
        try
        {
            accepted = Travel(player, source, target, (w, p) => running && Id(w) == trip.Inside && slot!.Allows(p)
                ? WorldTravel.Nearby(w, p.TPlayer, new(w.Main.spawnTileX * 16 + 8 - p.TPlayer.width / 2,
                    w.Main.spawnTileY * 16 - p.TPlayer.height), 20) : null,
                p => { if (running) p.SendInfoMessage("已进入里世界，使用 /离开 返回原位置。"); });
        }
        finally
        {
            if (!accepted && player.GetCurrentServer() == source)
            {
                returns.Complete(trip);
                player.SendInfoMessage("里世界暂时无法进入。");
            }
        }
    }

    private void Return(TSPlayer player, ServerContext source)
    {
        var trip = returns.Read(player.Account.ID);
        if (trip == null || player.Account.Name != trip.Character ||
            (Reserved(source) ? Id(source) != trip.Inside : !WorldTravel.Mainland(source)))
        { player.SendInfoMessage("没有匹配此角色的返程记录。"); return; }
        var target = UnifiedServerCoordinator.Servers.FirstOrDefault(w => w.IsRunning && WorldTravel.Mainland(w)
            && w.Name == trip.Map && Id(w) == trip.Source && w.Main.ServerSideCharacter);
        if (target == null || !Travel(player, source, target, (w,p) => {
            if (!running || p.Account.ID != trip.Account || Id(w) != trip.Source) return null;
            Vector2 pos = new(trip.X, trip.Y);
            if (WorldTravel.Safe(w, p.TPlayer, pos)) return pos;
            return WorldTravel.Nearby(w, p.TPlayer, pos, 20);
        }, p => {
            if (!running || p.Account.ID != trip.Account || p.Account.Name != trip.Character) return;
            returns.Complete(trip);
            p.SendSuccessMessage("已返回 " + trip.Map + "。");
        })) player.SendInfoMessage("原地图未就绪，已保留返程记录。");
    }

    private bool Travel(TSPlayer p, ServerContext source, ServerContext target,
        Func<ServerContext, TSPlayer, Vector2?> resolve, Action<TSPlayer> arrived)
    {
        if (!moving.TryAdd(p.Index, new(p, source, target, p.Account.ID))) return false;
        try { return WorldTravel.Go(p, target, resolve, arrived); }
        finally { moving.TryRemove(p.Index, out _); }
    }

    public override ValueTask DisposeAsync(bool disposing)
    {
        if (running && disposing)
        {
            running = false;
            Commands.ChatCommands.Remove(enter);
            Commands.ChatCommands.Remove(leave);
            UnifierApi.EventHub.Coordinator.PreServerTransfer.UnRegister(Guard);
            UnifierApi.EventHub.Coordinator.ServerCheckPlayerCanJoinIn.UnRegister(Join);
            moving.Clear();
        }
        return ValueTask.CompletedTask;
    }
}
