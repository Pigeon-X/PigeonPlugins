using MonoMod.RuntimeDetour;
using TrProtocol.Models;
using TrProtocol.NetPackets.Modules;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;

namespace PigeonCityPolicy;

public sealed partial class CityPolicy
{
    private delegate void TransferPlayer(byte slot, ServerContext destination, bool ignoreChecks);

    private void BindTransferNotifications()
    {
        var method = typeof(UnifiedServerCoordinator).GetMethod(nameof(UnifiedServerCoordinator.TransferPlayerToServer),
            [typeof(byte), typeof(ServerContext), typeof(bool)])
            ?? throw new MissingMethodException(nameof(UnifiedServerCoordinator.TransferPlayerToServer));
        var hook = new Hook(method, QuietCityTransfer);
        unsubscribe.Add(hook.Dispose);
        Bind(() => NetPacketHandler.Register<NetCreativePowersModule>(RejectCitySpawnRate, HandlerPriority.Higher),
             () => NetPacketHandler.UnRegister<NetCreativePowersModule>(RejectCitySpawnRate));
    }

    private void QuietCityTransfer(TransferPlayer original, byte slot, ServerContext destination, bool ignoreChecks)
    {
        var player = TShock.Players[slot];
        if (!IsCity(destination) || player is null)
        {
            original(slot, destination, ignoreChecks);
            return;
        }

        var previous = player.SilentJoinInProgress;
        player.SilentJoinInProgress = true;
        try { original(slot, destination, ignoreChecks); }
        finally { player.SilentJoinInProgress = previous; }
    }

    private void RejectCitySpawnRate(ref ReceivePacketEvent<NetCreativePowersModule> args)
    {
        if (!IsCity(args.Server) || args.Packet.CreativePower.PowerType != CreativePowerTypes.SetSpawnRate)
            return;

        var player = TShock.Players[args.Who];
        if (player?.HasPermission(Permissions.journey_setspawnrate) == true)
            return;

        args.HandleMode = PacketHandleMode.Cancel;
        args.StopPropagation = true;
    }
}
