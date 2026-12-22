// FIX 20261016（15-UTSL 对齐批1）：RawData=[type][moduleType:int16][payload] ⇒ moduleType=Slice(1,2)、位置=Slice(3)（旧 +2 偏移致 moduleType 判等恒真、直接 return=“用不了”根因；对照 TShock6.2 HandleLoadNetModule ReadInt16 首读口径）
// FIX 20261017v2：传送静默化 style=6（原版两层特效表对 6 均无分支=无音效/无尘效）——用户令「维度地图传送不需要混沌传送杖效果」；与 tshock 树统一。
using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Plugins;
using UnifierTSL.PluginService;
using TShockAPI;

[assembly: System.Reflection.AssemblyVersion("1.0.6")]

namespace MapTeleport;

[PluginMetadata("MapTp", "1.0.6", "Nova4334 / UnifierTSL port", "允许玩家传送到地图上的选定位置")]
public sealed partial class MapTeleport : BasePlugin
{
    public const string ALLOWED = "maptp.noclip";
    public const string ALLOWEDSOLIDS = "maptp";

    public override Task InitializeAsync(IPluginConfigRegistrar configRegistrar, ImmutableArray<PluginInitInfo> priorInitializations, CancellationToken cancellationToken = default)
    {
        Attach();
        TShock.Log.Info("[MapTp] UnifierTSL 版已加载。");
        return Task.CompletedTask;
    }

    private int attached;

    private void Attach()
    {
        if (Interlocked.Exchange(ref attached, 1) == 0)
            NetPacketHandler.ProcessPacketEvent.Register(OnPacket, HandlerPriority.High);
    }

    public override Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref attached, 0) != 0)
            NetPacketHandler.ProcessPacketEvent.UnRegister(OnPacket);
        return Task.CompletedTask;
    }

    private void OnPacket(ref ReadonlyEventArgs<ProcessPacketEvent> args)
    {
        if (Volatile.Read(ref attached) == 0) return;
        var evt = args.Content;
        if (evt.EventType != ProcessPacketEventType.BeforeOriginalProcess)
            return;

        var raw = evt.RawData;
        if (raw.Length < 7 || raw[0] != 82)
            return;

        short moduleType = BinaryPrimitives.ReadInt16LittleEndian(raw.Slice(1, 2));
        if (moduleType != 2)
            return;

        var player = TShock.Players[evt.Who];
        if (player == null || (!player.HasPermission(ALLOWED) && !player.HasPermission(ALLOWEDSOLIDS)))
            return;

        try
        {
            using var reader = new BinaryReader(new MemoryStream(raw.Slice(3).ToArray()));
            var pos = reader.ReadVector2();
            var server = player.GetCurrentServer();
            var main = ((UnifiedServerProcess.RootContext)server).Main;
            int x = (int)pos.X;
            int y = (int)pos.Y;
            bool solid = x < 0 || y < 0 || x >= main.maxTilesX || y >= main.maxTilesY ||
                         (main.tile[x, y].active() && ((UnifiedServerProcess.RootContext)server).WorldGen.SolidTile(x, y));

            if (!solid || player.HasPermission(ALLOWEDSOLIDS))
                player.Teleport(pos.X * 16f, pos.Y * 16f, 6);
            else
                player.SendErrorMessage("您正在尝试传送到实心方块中。请在地图上选择一个不包含实心方块的地方，然后重试。");
        }
        catch (Exception ex)
        {
            TShock.Log.Error("[MapTp] 处理地图传送包失败：" + ex.Message);
        }
    }
}
