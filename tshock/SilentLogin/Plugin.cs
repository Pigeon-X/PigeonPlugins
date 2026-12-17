using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using Terraria;
using Terraria.Net.Sockets;
using TerrariaApi.Server;
using TShockAPI;

namespace Pigeon.SilentLogin;

/// <summary>Keep the official runtime and its coordinates; change only its two login recovery call sites.</summary>
[ApiVersion(2, 1)]
public sealed class Plugin(Main game) : TerrariaPlugin(game)
{
    public override string Name => "SilentLogin.TShock";
    public override string Author => "流光-Pigeon-X";
    public override string Description => "登录出生校正与记忆位置恢复静默落位，普通传送不变";
    public override Version Version => new(1, 0, 0);
    private readonly Command statusCommand = new("tshock.admin", Status, "silentlogin");
    private LoginRestoreHooks? hooks;

    public override void Initialize()
    {
        hooks = new LoginRestoreHooks();
        try
        {
            hooks.Install();
            Commands.ChatCommands.Add(statusCommand);
            TShock.Log.ConsoleInfo("[SilentLogin] 两处登录恢复已挂接 style6；官方核心、SSC、坐标及普通传送默认style1保持。");
        }
        catch
        {
            hooks.Dispose();
            hooks = null;
            throw;
        }
    }

    private static void Status(CommandArgs args) => args.Player.SendInfoMessage(
        $"SilentLogin installed={LoginRestoreHooks.Installed} spawnSites={LoginRestoreHooks.SpawnSites} rememberedSites={LoginRestoreHooks.RememberedSites} nativeSHA={LoginRestoreHooks.ExpectedNativeSha} loadedMVID={typeof(Plugin).Assembly.ManifestModule.ModuleVersionId:D} ordinaryStyle=1 loginStyle=6 scope=native-login-recovery-including-direct-login");

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Commands.ChatCommands.Remove(statusCommand);
            hooks?.Dispose();
            hooks = null;
        }
        base.Dispose(disposing);
    }
}

public sealed class LoginRestoreHooks : IDisposable
{
    public const string ExpectedNativeSha = "004FC0DB6140D40E2E01BB683E04F094E4384893A22BB5622D97425034E04264";
    private static readonly object Gate = new();
    private static LoginRestoreHooks? installedOwner;
    private ILHook? secondUpdate;
    private Hook? teleport;
    [ThreadStatic] private static RecoveryOwner? scopedSpawn;
    public static bool Installed => Volatile.Read(ref installedOwner) is not null;
    public static int SpawnSites { get; private set; }
    public static int RememberedSites { get; private set; }

    private sealed class RecoveryOwner(TSPlayer player)
    {
        internal readonly TSPlayer Player = player;
        private readonly Player native = player.TPlayer;
        private readonly RemoteClient client = Netplay.Clients[player.Index];
        private readonly ISocket socket = Netplay.Clients[player.Index].Socket;
        internal bool IsCurrent => Player.Index >= 0 && Player.Index < TShock.Players.Length
            && ReferenceEquals(TShock.Players[Player.Index], Player)
            && ReferenceEquals(Main.player[Player.Index], native)
            && ReferenceEquals(Player.TPlayer, native)
            && ReferenceEquals(Netplay.Clients[Player.Index], client)
            && ReferenceEquals(client.Socket, socket)
            && Player.Active && Player.ConnectionAlive && client.State >= 3 && socket.IsConnected();
    }

    public void Install()
    {
        lock (Gate)
        {
            if (installedOwner is not null) throw new InvalidOperationException("SilentLogin already installed.");
            var target = typeof(TShock).GetMethod("OnSecondUpdate", BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new MissingMethodException("TShock.OnSecondUpdate");
            var tp = typeof(TSPlayer).GetMethod(nameof(TSPlayer.Teleport), [typeof(float), typeof(float), typeof(byte)])
                ?? throw new MissingMethodException("TSPlayer.Teleport(float,float,byte)");
            ValidateNative(target, tp);
            try
            {
                // The scope only covers the original spawnpoint resolver; no copied bed/team logic.
                teleport = new Hook(tp, (Func<Func<TSPlayer, float, float, byte, bool>, TSPlayer, float, float, byte, bool>)Teleport);
                secondUpdate = new ILHook(target, PatchLoginCalls);
                installedOwner = this;
            }
            catch
            {
                secondUpdate?.Dispose(); secondUpdate = null;
                teleport?.Dispose(); teleport = null;
                SpawnSites = RememberedSites = 0;
                throw;
            }
        }
    }

    // ServerApi/HotReload can load plugins from bytes, leaving Assembly.Location empty.
    // A disk hash alone is insufficient: bind the loaded MVID and relevant method bodies too.
    private static void ValidateNative(MethodInfo target, MethodInfo teleport)
    {
        var assembly = typeof(TShock).Assembly;
        if (assembly.ManifestModule.ModuleVersionId != new Guid("6eba11c6-6c04-4db6-b7cc-281510da5663"))
            throw new InvalidOperationException("SilentLogin: unknown loaded native MVID; no hooks installed.");
        var paths = new[] { assembly.Location,
            Path.Combine(AppContext.BaseDirectory, "ServerPlugins", "TShockAPI.dll"),
            Path.Combine(Environment.CurrentDirectory, "ServerPlugins", "TShockAPI.dll") };
        var bytes = paths.Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p))
            .Distinct(StringComparer.OrdinalIgnoreCase).Select(File.ReadAllBytes)
            .FirstOrDefault(b => Convert.ToHexString(SHA256.HashData(b)) == ExpectedNativeSha)
            ?? throw new InvalidOperationException("SilentLogin: exact native disk build not found; no hooks installed.");
        using var stream = new MemoryStream(bytes, writable: false);
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();
        if (metadata.GetGuid(metadata.GetModuleDefinition().Mvid) != assembly.ManifestModule.ModuleVersionId)
            throw new InvalidOperationException("SilentLogin: disk/loaded native MVID mismatch.");
        foreach (var method in new[] { target, teleport, typeof(TSPlayer).GetMethod(nameof(TSPlayer.TeleportSpawnpoint))! })
        {
            var handle = System.Reflection.Metadata.Ecma335.MetadataTokens.MethodDefinitionHandle(method.MetadataToken & 0x00ffffff);
            var body = pe.GetMethodBody(metadata.GetMethodDefinition(handle).RelativeVirtualAddress).GetILBytes();
            if (body is null || method.GetMethodBody()?.GetILAsByteArray() is not { } loaded || !loaded.AsSpan().SequenceEqual(body))
                throw new InvalidOperationException($"SilentLogin: loaded native IL mismatch: {method.Name}.");
        }
    }

    public static void PatchLoginCalls(ILContext il)
    {
        var spawns = il.Body.Instructions.Where(i => i.Operand is MethodReference m
            && m.DeclaringType.FullName == "TShockAPI.TSPlayer" && m.Name == "TeleportSpawnpoint" && m.Parameters.Count == 0).ToArray();
        var remembered = il.Body.Instructions.Where(i => i.Operand is MethodReference m
            && m.DeclaringType.FullName == "TShockAPI.TSPlayer" && m.Name == "Teleport"
            && m.Parameters.Count == 3 && m.Parameters[0].ParameterType.FullName == "System.Single").ToArray();
        if (spawns.Length != 1 || remembered.Length != 1)
            throw new InvalidOperationException($"SilentLogin: native login call layout mismatch ({spawns.Length}/{remembered.Length}).");
        var spawnMethod = typeof(LoginRestoreHooks).GetMethod(nameof(RestoreSpawn))!;
        var rememberedMethod = typeof(LoginRestoreHooks).GetMethod(nameof(RestoreRemembered))!;
        spawns[0].OpCode = OpCodes.Call;
        spawns[0].Operand = il.Import(spawnMethod);
        remembered[0].OpCode = OpCodes.Call;
        remembered[0].Operand = il.Import(rememberedMethod);
        SpawnSites = spawns.Length;
        RememberedSites = remembered.Length;
    }

    private static RecoveryOwner? Capture(TSPlayer player)
    {
        if (player is null || player.Index < 0 || player.Index >= TShock.Players.Length
            || player.Index >= Netplay.Clients.Length || player.Index >= Main.player.Length
            || Netplay.Clients[player.Index]?.Socket is null) return null;
        var owner = new RecoveryOwner(player);
        return owner.IsCurrent ? owner : null;
    }

    public static bool RestoreSpawn(TSPlayer player)
    {
        var owner = Capture(player);
        if (owner is null) return false;
        var previous = scopedSpawn;
        scopedSpawn = owner;
        try { return player.TeleportSpawnpoint(); }
        finally { scopedSpawn = previous; }
    }

    public static bool RestoreRemembered(TSPlayer player, float x, float y, byte originalStyle)
    {
        var owner = Capture(player);
        return owner is not null && owner.IsCurrent && player.Teleport(x, y, 6);
    }

    private static bool Teleport(Func<TSPlayer, float, float, byte, bool> original, TSPlayer player, float x, float y, byte style)
    {
        var scope = scopedSpawn;
        if (scope is null || !ReferenceEquals(scope.Player, player)) return original(player, x, y, style);
        return scope.IsCurrent && original(player, x, y, 6);
    }

    public void Dispose()
    {
        lock (Gate)
        {
            secondUpdate?.Dispose(); secondUpdate = null;
            teleport?.Dispose(); teleport = null;
            if (ReferenceEquals(installedOwner, this))
            {
                installedOwner = null;
                SpawnSites = RememberedSites = 0;
            }
        }
    }
}
