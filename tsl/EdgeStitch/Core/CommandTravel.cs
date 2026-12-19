using Microsoft.Xna.Framework;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Servers;

namespace EdgeStitch.Core;

public sealed partial class EdgeTransferManager
{
    public string? Label(ServerContext world) => !_stopped && Config.Survival && Config.Enabled
        ? Config.Index(world.Name) switch { 0 => "西", 1 => "中", 2 => "东", _ => null }
        : null;

    public bool Start(TSPlayer mover, ServerContext target, Func<Vector2?> resolve, Action arrived, Action failed)
    {
        if (Label(mover.GetCurrentServer()) == null || Label(target) == null) return false;
        return Travel(mover, target, (world, actor) =>
            resolve() is Vector2 point ? SafePoint(world, actor, point) : null, _ => arrived(), 1, failed);
    }

    private static Vector2? SafePoint(ServerContext world, TSPlayer actor, Vector2 point) =>
        WorldTravel.Safe(world, actor.TPlayer, point) ? point : WorldTravel.Nearby(world, actor.TPlayer, point, 16);

    // Only command travel has a rollback. Edges keep their same-height fallback;
    // private worlds retain their own durable return record.
    private void FailLanding(ServerContext current, int who, PendingTransfer p)
    {
        if (!Remove(who, p) || !Owns(who, p, current)) return;
        if (p.Failed == null)
        {
            if (p.Resolve != null) p.OwnerTS.SendInfoMessage("目标位置暂时不可用，已保留当前落点。");
            else Warn(current.Name + who + ":arrival", "接缝握手未确认，已结束本次换乘保护。");
            return;
        }
        var actor = p.OwnerTS;
        if (_stopped || !actor.IsLoggedIn || !ReferenceEquals(actor.Account, p.Account)) return;
        if (!p.Returning && p.Source != current && p.Source.IsRunning && Label(p.Source) != null &&
            p.Source.CheckPlayerCanJoinIn(p.Owner, UnifiedServerCoordinator.globalClients[who], out _) &&
            Travel(actor, p.Source, (world, ts) => SafePoint(world, ts, p.Origin),
                ts => { ts.SendInfoMessage("未能到达目标，已返回原图。"); p.Failed(); }, 1, p.Failed, returning: true))
            return;

        if (!Owns(who, p, current)) return;
        var spawn = new Vector2(current.Main.spawnTileX * 16f - p.Owner.width / 2f,
            current.Main.spawnTileY * 16f - p.Owner.height);
        if (WorldTravel.Nearby(current, p.Owner, spawn, 32) is Vector2 safe)
        {
            actor.Teleport(safe.X, safe.Y);
            actor.SendInfoMessage("原位置不可用，已安置在本图出生点附近。");
        }
        else
        {
            actor.TeleportToWorldSpawn();
            actor.SendInfoMessage("未能完成传送，已使用本图出生点。");
            Warn(current.Name + ":spawn", "出生点附近未找到可站立位置，已使用原版出生点。");
        }
        p.Failed();
    }
}
