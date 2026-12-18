using Terraria.Net;
using Terraria.Net.Sockets;
using Microsoft.Xna.Framework;
using FixTools;
using System.Reflection;
using Terraria;
using TShockAPI;
using TShockAPI.Hooks;
using UnifierTSL;
using UnifierTSL.Logging;
using UnifierTSL.Servers;

var scratch = Directory.CreateTempSubdirectory("FixTools-").FullName;
Environment.CurrentDirectory = scratch;
Environment.SetEnvironmentVariable("UTSL_SAVE_PATH", scratch);
Environment.SetEnvironmentVariable("TSHOCK_LANGUAGE", "zh-CN");
typeof(UnifierApi).Assembly.GetType("UnifierTSL.Surface.Hosting.LauncherSurfaceConsole")!
    .GetMethod("Initialize", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(null, [new FixtureConsole()]);
Initializer.Initialize();
// Match CommandTool's headless fixtures. Terraria queries console dimensions on world creation.
var consoleHooks = new List<MonoMod.RuntimeDetour.Hook>();
foreach (var (name, value) in new[] { ("WindowHeight", 50), ("WindowWidth", 100), ("WindowLeft", 0), ("WindowTop", 0) })
    consoleHooks.Add(new(typeof(Console).GetProperty(name)!.GetMethod!, (Func<Func<int>, int>)(_ => value)));
typeof(UnifierApi).GetField("<EventHub>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, new EventHub());
var registrar = new FixtureRegistrar();
TShock.Config = new TShockAPI.Configuration.TShockConfig(registrar, "test-config");
typeof(TShock).GetProperty("SavePath")!.SetValue(null, scratch);
const int slot = 4;
int passed = 0;
void Check(string name, bool ok)
{
    if (!ok) throw new Exception("FAIL " + name);
    Console.WriteLine("PASS " + name);
    passed++;
}
var timer = new ProgressControl.Countdown();
timer.Start(10, 1000);
Check("first tick", timer.TryAdvance(1000, out var left) && left == 10);
Check("no duplicate", !timer.TryAdvance(1300, out _));
Check("skip stalled frames", timer.TryAdvance(7140, out left) && left == 4);
timer.Start(5, 7140);
Check("restart", timer.TryAdvance(11000, out left) && left == 2);
Check("one completion", timer.TryAdvance(14100, out left) && left == 0 && !timer.TryAdvance(14101, out _));
timer.Start(4, 15000);
timer.Cancel();
Check("cancel", !timer.TryAdvance(20000, out _));
timer.Start(int.MaxValue, 1);
Check("long plan", timer.TryAdvance(1, out left) && left == int.MaxValue);

int resyncs = 0;
// There is no socket pump in this fixture. Count tile resync packets at the OTAPI boundary.
using var packets = new MonoMod.RuntimeDetour.Hook(typeof(NetMessageSystemContext).GetMethod("SendData")!,
    (SendData)((_, _, _, _, _, _, _, _, _, _, _, _) => resyncs++));
var world = new ServerContext("test", new FixtureWorld("test"), new Logger());
world.Main.maxTilesX = world.Main.maxTilesY = 400;
world.Main.tile = new TileCollection.DefaultTileCollection(400,400);
world.Main.ActiveWorldFileData = new Terraria.IO.WorldFileData { UniqueId = Guid.NewGuid() };
typeof(ServerContext).GetProperty("IsRunning")!.SetValue(world, true);
typeof(ServerContext).GetProperty("RunningThread")!.SetValue(world, Thread.CurrentThread);
UnifiedServerCoordinator.AddServer(world);
var player = new TestPlayer(slot) { Group = new Group("test"), FinishedHandshake = true };
TShock.Players[slot] = player;
world.Main.player[slot] = UnifiedServerCoordinator.players[slot] = new Player { whoAmI = slot, name = "test", active = true };
UnifiedServerCoordinator.globalClients[slot] = new RemoteClient();
UnifiedServerCoordinator.globalClients[slot].Activate(world, new ProbeSocket());
UnifiedServerCoordinator.globalClients[slot].State = 10;
typeof(UnifiedServerCoordinator).GetMethod("SetClientCurrentlyServer", BindingFlags.Static | BindingFlags.NonPublic)!
    .Invoke(null, [slot, world]);
object? Call(string name, params object?[] values) => typeof(WorldTile)
    .GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, values);
void Advance() => Call("Advance", world);
var rect = new Rectangle(50, 50, 19, 31);
var visited = new HashSet<(int, int)>();
world.Main.tile[68, 80].active(true);
world.Main.tile[68, 80].type = 1;
world.Main.tile[68, 80].inActive(true);
world.Main.tile[65, 77].active(true);
world.Main.tile[65, 77].slope(4);
world.Main.tile[66, 77].active(true);
world.Main.tile[66, 77].halfBrick(true);
bool allInactive = true;
void Part(Rectangle part, bool hasInactive)
{
    allInactive &= hasInactive;
    for (int x = part.Left; x < part.Right; x++)
        for (int y = part.Top; y < part.Bottom; y++)
        {
            if (!rect.Contains(x,y) || !visited.Add((x,y))) throw new Exception("bounds or double write");
            world.Main.tile[x,y].inActive(!hasInactive);
            world.Main.tile[x,y].slope(0);
            world.Main.tile[x,y].halfBrick(false);
        }
}
bool Queue(Action<Rectangle,bool> action) => (bool)Call("QueueEdit", world,player,rect,"test",null,action,false,null)!;
Check("queue", Queue(Part));
Check("single writer", !Queue(Part));
Advance();
Check("frame one", visited.Count == 256);
Advance();
Check("frame two", visited.Count == 512);
Advance();
Check("whole selection", visited.Count == 589 && allInactive && !world.Main.tile[68,80].inActive());
WorldTile.UndoCmd(player);
Advance(); Advance(); Advance();
Check("undo", world.Main.tile[68,80].inActive() && WorldTile.PopUndo(world, player.Name) == null);
Check("fourth slope preserved", world.Main.tile[65,77].slope() == 4 && !world.Main.tile[65,77].halfBrick());
Check("half brick preserved", world.Main.tile[66,77].slope() == 0 && world.Main.tile[66,77].halfBrick());
Check("tile resync", resyncs > 0);
Check("failure queued", Queue((part, _) => { world.Main.tile[68,80].inActive(false); throw new IOException("fixture"); }));
Advance();
Check("failure rollback", world.Main.tile[68,80].inActive());
Check("stop queued", Queue((part, _) => world.Main.tile[68,80].inActive(false)));
Advance();
Call("StopEdits");
Check("unload rollback", world.Main.tile[68,80].inActive() && !Queue(Part));
Call("StartEdits");
visited.Clear();
Check("switch queued", Queue(Part));
world.Main.ActiveWorldFileData.UniqueId = Guid.NewGuid();
Advance();
Check("no writes or undo on replacement world", visited.Count == 0 && WorldTile.PopUndo(world,player.Name) == null);
Console.WriteLine($"TOTAL {passed} PASS");

internal delegate void SendData(NetMessageSystemContext ctx, int type, int remote, int ignore,
    Terraria.Localization.NetworkText text, int n, float n2, float n3, float n4, int n5, int n6, int n7);

internal sealed class TestPlayer(int slot) : TSPlayer(slot)
{
    public override void SendMessage(string text, byte r, byte g, byte b) => Console.WriteLine(text);
}

internal sealed class ProbeSocket:ISocket
{
    internal bool Connected=true;
    public void Close(UnifiedServerProcess.RootContext root)=>Connected=false;public bool IsConnected(UnifiedServerProcess.RootContext root)=>Connected;public void Connect(UnifiedServerProcess.RootContext root,RemoteAddress address)=>Connected=true;
    public void AsyncSend(UnifiedServerProcess.RootContext root,byte[] data,int offset,int size,SocketSendCallback callback,object state)=>callback(state);
    public void AsyncSendNoCopy(UnifiedServerProcess.RootContext root,byte[] data,int offset,int size,SocketSendCallback callback,object? state=null)=>callback(state!);
    public void AsyncSend(UnifiedServerProcess.RootContext root,ReadOnlyMemory<byte> data,SocketSendCallback callback,object? state=null)=>callback(state!);
    public void AsyncReceive(UnifiedServerProcess.RootContext root,byte[] data,int offset,int size,SocketReceiveCallback callback,object state){}
    public bool IsDataAvailable(UnifiedServerProcess.RootContext root)=>false;public RemoteAddress GetRemoteAddress()=>new TcpAddress(System.Net.IPAddress.Loopback,7777);
    public bool StartListening(UnifiedServerProcess.RootContext root,SocketConnectionAccepted callback)=>false;public void StopListening(){}
}
