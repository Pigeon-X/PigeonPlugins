using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Terraria;
using TerrariaApi.Server;
using TShockAPI;
using TrProtocol;
using UnifierTSL.Plugins;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using TShockAPI.Hooks;
using UnifierTSL.PluginService;

namespace TerrariaApi.Server;

[AttributeUsage(AttributeTargets.Class)]
public sealed class ApiVersionAttribute : Attribute
{
    public ApiVersionAttribute(int major, int minor) { }
}

public delegate void HookHandler<T>(T args);

public class HandledEventArgs : EventArgs
{
    public bool Handled { get; set; }
}

public sealed class JoinEventArgs : EventArgs { public int Who { get; set; } }
public sealed class LeaveEventArgs : EventArgs { public int Who { get; set; } }
public sealed class GreetPlayerEventArgs : EventArgs { public int Who { get; set; } }

public sealed class CompatMessageBuffer
{
    public byte[] readBuffer = Array.Empty<byte>();
    public int whoAmI;
}

public sealed class GetDataEventArgs : HandledEventArgs
{
    public CompatMessageBuffer Msg { get; set; }
    public MessageID MsgID { get; set; }
    public int Index { get; set; }
    public int Length { get; set; }
}

public sealed class NpcStrikeEventArgs : HandledEventArgs
{
    public NPC Npc { get; set; }
    public Player Player { get; set; }
    public int Damage { get; set; }
}

public sealed class ProjectileAiUpdateEventArgs : HandledEventArgs
{
    public Projectile Projectile { get; set; }
}

public sealed class ServerChatEventArgs : HandledEventArgs { public int Who { get; set; } public string Text { get; set; } = ""; }

public abstract class TerrariaPlugin : BasePlugin
{
    protected TerrariaPlugin(Main game) { }
    public virtual string Name => GetType().Name;
    public virtual string Author => "Unknown";
    public virtual string Description => "";
    public virtual Version Version => new(1, 0);
    public int Order { get; set; }
    public abstract void Initialize();
    protected virtual void Dispose(bool disposing) { }
    public override Task InitializeAsync(IPluginConfigRegistrar configRegistrar, ImmutableArray<PluginInitInfo> priorInitializations, CancellationToken cancellationToken = default)
    {
        Initialize();
        return Task.CompletedTask;
    }
    public override Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        Dispose(true);
        return Task.CompletedTask;
    }
}

public sealed class HookManager<T>
{
    private readonly List<HookHandler<T>> _handlers = new();
    public void Register(TerrariaPlugin plugin, HookHandler<T> handler) { if (handler != null) _handlers.Add(handler); }
    public void Deregister(TerrariaPlugin plugin, HookHandler<T> handler) { _handlers.Remove(handler); }
    public void Invoke(T args) { foreach (var handler in _handlers.ToArray()) { try { handler(args); } catch (Exception ex) { try { TShock.Log.Error("[CT-DBG] legacy handler ex: " + ex); } catch { } } } }
}

public static class ServerApi
{
    static ServerApi()
    {
        PlayerHooks.PlayerPostLogin += args =>
        {
            if (args?.Player != null) Hooks.ServerJoin.Invoke(new JoinEventArgs { Who = args.Player.Index });
        };
        PlayerHooks.PlayerLogout += args =>
        {
            if (args?.Player != null) Hooks.ServerLeave.Invoke(new LeaveEventArgs { Who = args.Player.Index });
        };
        NetPacketHandler.ProcessPacketEvent.Register(OnRawPacket, HandlerPriority.Highest);
        UnifierApi.EventHub.Game.GamePostInitialize.Register(OnGamePostInitialize, HandlerPriority.Normal);
    }

    private static void OnGamePostInitialize(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
    {
        Hooks.GamePostInitialize.Invoke(args.Content);
    }

    private static void OnRawPacket(ref ReadonlyEventArgs<ProcessPacketEvent> args)
    {
        ProcessPacketEvent evt = args.Content;
        if (evt.EventType != ProcessPacketEventType.BeforeOriginalProcess) return;
        ReadOnlySpan<byte> raw = evt.RawData;
        if (raw.Length < 3) return;
        var data = new CompatMessageBuffer
        {
            readBuffer = raw.ToArray(),
            whoAmI = evt.Who
        };
        var legacy = new GetDataEventArgs
        {
            Msg = data,
            MsgID = (MessageID)raw[0],
            Index = 1,
            Length = raw.Length - 1
        };
        Hooks.NetGetData.Invoke(legacy);
        if (legacy.Handled) args.Handled = true;
    }

    public static class Hooks
    {
        public static readonly HookManager<JoinEventArgs> ServerJoin = new();
        public static readonly HookManager<LeaveEventArgs> ServerLeave = new();
        public static readonly HookManager<GetDataEventArgs> NetGetData = new();
        public static readonly HookManager<NpcStrikeEventArgs> NpcStrike = new();
        public static readonly HookManager<ProjectileAiUpdateEventArgs> ProjectileAIUpdate = new();
        public static readonly HookManager<ServerEvent> GamePostInitialize = new();
        public static readonly HookManager<ServerChatEventArgs> ServerChat = new();
        public static readonly HookManager<GreetPlayerEventArgs> NetGreetPlayer = new();
    }
}
