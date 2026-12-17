using System.Collections.Immutable;
using Microsoft.Xna.Framework;
using Terraria;
using TrProtocol.Models;
using TrProtocol.NetPackets;
using TShockAPI;
using TShockAPI.Extension;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Plugins;
using UnifierTSL.PluginService;
using UnifierTSL.Servers;

namespace VeinMiner;

[PluginMetadata("VeinMiner", "1.6.1.1", "Megghy, YSpoof, Maxthegreat99, 肝帝熙恩, Cai", "连锁挖矿插件")]
public sealed class VeinMiner : BasePlugin
{
    internal static Config Config = new();
    private readonly Command command = new("veinminer", VMCmd, "veinminer", "vm");

    public override Task InitializeAsync(IPluginConfigRegistrar configRegistrar,
        ImmutableArray<PluginInitInfo> priorInitializations, CancellationToken cancellationToken = default)
    {
        Config.Load();
        Commands.ChatCommands.Add(command);
        TShockAPI.Hooks.GeneralHooks.ReloadEvent += Config.Load;
        NetPacketHandler.Register<TileChange>(OnTileEdit, HandlerPriority.Low);
        return Task.CompletedTask;
    }

    public override Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        NetPacketHandler.UnRegister<TileChange>(OnTileEdit);
        TShockAPI.Hooks.GeneralHooks.ReloadEvent -= Config.Load;
        Commands.ChatCommands.Remove(command);
        return Task.CompletedTask;
    }

    private static VMStatus Status(TSPlayer player)
    {
        var state = player.GetData<VMStatus>("VeinMiner");
        if (state == null)
        {
            state = new VMStatus();
            player.SetData("VeinMiner", state);
        }
        return state;
    }

    private static void VMCmd(CommandArgs args)
    {
        if (!args.Player.RealPlayer) return;
        var state = Status(args.Player);
        bool messages = args.Parameters.Count > 0;
        bool enabled = messages ? state.EnableBroadcast = !state.EnableBroadcast : state.Enable = !state.Enable;
        args.Player.SendInfoMessage($"{(messages ? "挖矿消息" : "连锁挖矿")}已{(enabled ? "开启" : "关闭")}。");
    }

    private static void OnTileEdit(ref ReceivePacketEvent<TileChange> args)
    {
        if (!Config.Enable || args.HandleMode != PacketHandleMode.None ||
            args.Packet.ChangeType != TileEditAction.KillTile || args.Packet.TileType != 0) return;
        var player = args.GetTSPlayer();
        var server = args.LocalReceiver.Server;
        int x = args.Packet.Position.X, y = args.Packet.Position.Y;
        if (player == null || !player.HasPermission("veinminer") || !Status(player).Enable ||
            !server.WorldGen.InWorld(x, y, 1) || !player.HasBuildPermission(x, y, false)) return;
        var tile = server.Main.tile[x, y];
        if (!tile.active() || !Config.TargetTile.Contains(tile.type)) return;
        var vein = FindVein(server, player, x, y, tile.type);
        if (vein.Count == 0) return;
        args.HandleMode = PacketHandleMode.Cancel;
        args.StopPropagation = true;
        Mine(server, player, vein, x, y, tile.type);
    }

    private static List<Point> FindVein(ServerContext server, TSPlayer player, int x, int y, int type)
    {
        var result = new List<Point>();
        var seen = new HashSet<Point>();
        var pending = new Stack<Point>();
        pending.Push(new Point(x, y));
        while (pending.TryPop(out var point) && result.Count < 5000)
        {
            if (!seen.Add(point) || !server.WorldGen.InWorld(point.X, point.Y, 1)) continue;
            var tile = server.Main.tile[point.X, point.Y];
            if (!tile.active() || tile.type != type || !player.HasBuildPermission(point.X, point.Y, false) ||
                Config.IgnoreAboveTile.Contains(server.Main.tile[point.X, point.Y - 1].type)) continue;
            result.Add(point);
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (dx != 0 || dy != 0) pending.Push(new Point(point.X + dx, point.Y + dy));
        }
        return result;
    }

    private static void Mine(ServerContext server, TSPlayer player, List<Point> vein, int x, int y, int type)
    {
        server.WorldGen.KillTile_GetItemDrops(x, y, ref server.Main.tile[x, y],
            out var id, out var stack, out _, out _, out _);
        var item = new Item();
        item.SetDefaults(server, id);
        var rewards = Config.Exchange.Where(rule => rule.Type == type && vein.Count >= rule.MinSize).ToArray();
        bool onlyReward = rewards.Any(rule => rule.OnlyGiveItem);
        bool giveOre = !onlyReward && Config.PutIntoInventory && id > 0 && stack > 0;
        if ((giveOre && !player.IsSpaceEnough(item, vein.Count * stack)) ||
            rewards.Sum(rule => rule.Item.Count) > player.GetBlankSlot())
        {
            player.SendInfoMessage("背包空间不足，本次仅挖掘选中的方块。");
            server.WorldGen.KillTile(x, y);
            player.SendTileSquareCentered(x, y, 1);
            return;
        }

        int mined = 0;
        foreach (var p in vein)
        {
            var tile = server.Main.tile[p.X, p.Y];
            if (!tile.active() || tile.type != type) continue;
            server.WorldGen.KillTile(p.X, p.Y, false, false, giveOre || onlyReward);
            if (server.Main.tile[p.X, p.Y].active()) continue;
            mined++;
            server.NetMessage.SendData(17, -1, -1, null, 4, p.X, p.Y);
        }
        if (mined == 0) return;
        if (giveOre) player.GiveItem(id, mined * stack);
        foreach (var rule in rewards.Where(rule => mined >= rule.MinSize))
            foreach (var reward in rule.Item) player.GiveItem(reward.Key, reward.Value);
        if (Status(player).EnableBroadcast && mined > 1)
            player.SendInfoMessage($"已连锁挖掘 {mined} 块{item.Name}。");
    }
}
