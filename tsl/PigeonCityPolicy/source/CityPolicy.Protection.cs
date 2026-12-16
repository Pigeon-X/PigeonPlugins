using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using TrProtocol;
using TrProtocol.NetPackets;
using TShockAPI;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifiedServerProcess;

namespace PigeonCityPolicy;

public sealed partial class CityPolicy
{
    private void BindProtection()
    {
        RestrictInteraction<RequestReadSign>();
        RestrictInteraction<ReadSign>();
        RestrictInteraction<HitSwitch>();
        RestrictInteraction<RequestChestOpen>();
        RestrictInteraction<QuickStackChests>();

        Bind(() => NetPacketHandler.Register<ChangeDoor>(ValidateDoor, HandlerPriority.BelowNormal),
             () => NetPacketHandler.UnRegister<ChangeDoor>(ValidateDoor));

        // Stop map effects rather than cancelling normal combat projectiles.
        Bind(() => On.Terraria.Projectile.ExplodeTiles += ExplodeTiles,
             () => On.Terraria.Projectile.ExplodeTiles -= ExplodeTiles);
        Bind(() => On.Terraria.Projectile.ExplodeCrackedTiles += ExplodeCrackedTiles,
             () => On.Terraria.Projectile.ExplodeCrackedTiles -= ExplodeCrackedTiles);
        Bind(() => On.Terraria.Projectile.Kill_DirtAndFluidProjectiles_RunDelegateMethodPushUpForHalfBricks += SpreadMaterial,
             () => On.Terraria.Projectile.Kill_DirtAndFluidProjectiles_RunDelegateMethodPushUpForHalfBricks -= SpreadMaterial);
    }

    private void RestrictInteraction<T>() where T : struct, INetPacket
    {
        Bind(() => NetPacketHandler.Register<T>(CheckInteraction, HandlerPriority.Higher),
             () => NetPacketHandler.UnRegister<T>(CheckInteraction));
    }

    private void CheckInteraction<T>(ref ReceivePacketEvent<T> args) where T : struct, INetPacket
    {
        if (!IsCity(args.Server) || args.HandleMode != PacketHandleMode.None) return;
        var player = TShock.Players[args.Who];
        if (player is { FinishedHandshake: true } && player.GetCurrentServer() == args.Server &&
            player.HasPermission(Permissions.antibuild)) return;

        args.HandleMode = PacketHandleMode.Cancel;
        args.StopPropagation = true;
    }

    private void ValidateDoor(ref ReceivePacketEvent<ChangeDoor> args)
    {
        var server = args.Server;
        if (!IsCity(server) || args.HandleMode != PacketHandleMode.None) return;

        // This TShock build rejects defined ChangeDoor actions. Validate the city action
        // before returning it to native packet processing, including BeforeOriginalProcess.
        var packet = args.Packet;
        var (x, y) = (packet.Position.X, packet.Position.Y);
        var player = TShock.Players[args.Who];
        var valid = args.RawData.Length == 7 && args.RawData[6] <= 1 &&
            x >= 3 && y >= 3 && x < server.Main.maxTilesX - 3 && y < server.Main.maxTilesY - 3 &&
            player is { FinishedHandshake: true, Dead: false } && !player.IsBeingDisabled() &&
            player.GetCurrentServer() == server && player.IsInRange(x, y);

        if (valid)
        {
            if (!player!.HasPermission(Permissions.antibuild) ||
                !player.HasBuildPermission(x, y, shouldWarnPlayer: false))
            {
                args.StopPropagation = true;
                args.HandleMode = PacketHandleMode.Cancel;
                player.SendTileSquareCentered(x, y, 7);
                return;
            }

            var tile = server.Main.tile[x, y];
            valid = tile.active() && ((byte)packet.ChangeType, tile.type) switch
            {
                (0, TileID.ClosedDoor) or (1, TileID.OpenDoor) => true,
                (2, TileID.TrapdoorClosed) or (3, TileID.TrapdoorOpen) => true,
                (4, TileID.TallGateClosed) or (5, TileID.TallGateOpen) => true,
                _ => false
            };
        }

        args.StopPropagation = true;
        if (!valid) args.HandleMode = PacketHandleMode.Cancel;
    }

    private void ExplodeTiles(On.Terraria.Projectile.orig_ExplodeTiles orig, Projectile self, RootContext root,
        Vector2 center, int radius, int minX, int maxX, int minY, int maxY, bool walls, bool hardmodeOres)
    {
        if (!IsCity(root)) orig(self, root, center, radius, minX, maxX, minY, maxY, walls, hardmodeOres);
    }

    private void ExplodeCrackedTiles(On.Terraria.Projectile.orig_ExplodeCrackedTiles orig, Projectile self, RootContext root,
        Vector2 center, int radius, int minX, int maxX, int minY, int maxY)
    {
        if (!IsCity(root)) orig(self, root, center, radius, minX, maxX, minY, maxY);
    }

    private void SpreadMaterial(
        On.Terraria.Projectile.orig_Kill_DirtAndFluidProjectiles_RunDelegateMethodPushUpForHalfBricks orig,
        Projectile self, RootContext root, Point point, float size, Terraria.Utils.TileActionAttempt plot)
    {
        if (!IsCity(root)) orig(self, root, point, size, plot);
    }
}
