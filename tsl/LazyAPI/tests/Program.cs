using System.Reflection;
using Rests;
using LazyAPI.Attributes;
using LazyAPI;
using LazyAPI.Database;
using LazyAPI.Enums;
using LazyAPI.Extensions;
using LazyAPI.Utility;
using LinqToDB;
using LinqToDB.Data;
using Terraria;
using TShockAPI;
using TShockAPI.Hooks;
using UnifierTSL;
using UnifierTSL.Logging;
using UnifierTSL.Servers;

var scratch = Directory.CreateTempSubdirectory("LazyAPI-").FullName;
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

var city = new ServerContext("city", new FixtureWorld("city"), new Logger());
var survival = new ServerContext("survival", new FixtureWorld("survival"), new Logger());
var ts = new TestPlayer(slot) { Group = new Group("test"), FinishedHandshake = true };
TShock.Players[slot] = ts;
void Route(ServerContext world)
{
    UnifiedServerCoordinator.players[slot] = world.Main.player[slot];
    typeof(UnifiedServerCoordinator).GetMethod("SetClientCurrentlyServer", BindingFlags.Static | BindingFlags.NonPublic)!
        .Invoke(null, [slot, world]);
}
city.Main.player[slot] = new Player { whoAmI = slot, active = true, name = "test" };
survival.Main.player[slot] = new Player { whoAmI = slot, active = true, name = "test", ZoneJungle = true };
Route(city);
city.NPC.downedBoss1 = false;
survival.NPC.downedBoss1 = true;
survival.Main.moonPhase = 4;
survival.Main.moonType = 0;
var types = Enum.GetValues<ProgressType>();
Check("complete map", GameProgress.DefaultProgressTypes.Count == types.Length);
foreach (var type in types)
    _ = GameProgress.GetStatus(city, type, ts.TPlayer);
Check("enum zero cannot bypass", !ts.ProgressComplete([ProgressType.EyeOfCthulhu]) && ts.ProgressComplete([ProgressType.NoLimit]));
Check("conditions", ts.ProgressComplete(["!克眼", "丛林|无限制"]) && !ts.ProgressComplete(["!missing"]));
var previous = ts.TPlayer;
typeof(UnifiedServerCoordinator).GetMethod("SetClientCurrentlyServer", BindingFlags.Static | BindingFlags.NonPublic)!
    .Invoke(null, [slot, null]);
Check("no inverted success during transfer", !ts.ProgressComplete(["!克眼"]));
Route(survival);
Check("world change", ts.ProgressComplete(["克眼", "丛林", "新月", "!满月"]) && !ts.ProgressComplete(["!克眼"]));
Check("stale player", !GameProgress.GetStatus(survival, ProgressType.EyeOfCthulhu, previous));
Check("explicit eval", LazyAPI.Utility.Utils.Eval<bool>(survival, "Terraria.NPC.downedBoss1")()
    && !LazyAPI.Utility.Utils.Eval<bool>(city, "Terraria.NPC.downedBoss1")());
Console.WriteLine($"PROGRESS {types.Length} / {ts.GetProgress().Count} aliases");

var plugin = new ProgressBag.Plugin();
await plugin.InitializeAsync(registrar, []);
var path = Path.Combine(scratch, "ProgressBag.zh-CN.json");
Check("Chinese config", File.ReadAllText(path).Contains("礼包名称"));
Check("bag registration", Commands.ChatCommands.Count(c => c.Names.Contains("礼包")) == 1);
var config = ProgressBag.Config.Instance;
File.WriteAllText(path, "{");
GeneralHooks.OnReloadEvent(ts);
Check("failed reload keeps config", ReferenceEquals(config, ProgressBag.Config.Instance) && ts.Errors == 1);
ProgressBag.Config.Save();
GeneralHooks.OnReloadEvent(ts);
Check("reload", !ReferenceEquals(config, ProgressBag.Config.Instance) && ts.Success == 1);
var bag = ProgressBag.Config.Instance.Bag.First(b => b.Limit.SequenceEqual(["克眼"]));
Route(city);
Check("bag blocked in city", !plugin.ReceiveBag(ts, bag, false) && ts.Awards == 0);
Route(survival);
// Synthetic player only. The production flag is read-only and bound to the login.
if (typeof(TSPlayer).GetProperty("UsesPersonalCharacter") is { } personal)
{
    var session = typeof(TSPlayer).GetField("Ssc", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(ts)!;
    var source = session.GetType().GetProperty("Source", BindingFlags.NonPublic | BindingFlags.Instance)!;
    var prior = source.GetValue(session);
    var original = File.ReadAllBytes(path);
    try
    {
        source.SetValue(session, Enum.Parse(source.PropertyType, "Personal"));
        Check("personal fixture", personal.GetValue(ts) is true);
        Check("personal cannot consume bag or grant items", !plugin.ReceiveBag(ts, bag, false) &&
            ts.Awards == 0 && !bag.Receive.Contains(ts.Name) && File.ReadAllBytes(path).SequenceEqual(original));
    }
    finally { source.SetValue(session, prior); }
}
Check("bag allowed in survival", plugin.ReceiveBag(ts, bag, false) && ts.Awards == 1);
Check("bag no double grant", !plugin.ReceiveBag(ts, bag, false) && ts.Awards == 1);
const string bagKey = "Pigeon.EdgeStitch.BagProgress.v1";
var late = ProgressBag.Config.Instance.Bag.First(b => b.Limit.SequenceEqual(["月总"]));
var wall = ProgressBag.Config.Instance.Bag.First(b => b.Limit.SequenceEqual(["血肉墙"]));
Route(city);
AppDomain.CurrentDomain.SetData(bagKey, (Func<int, string, bool?>)((_, key) => key switch
{
    "" or "月总" or "血肉墙" => true,
    _ => null
}));
Check("shared bag without converting current map", plugin.ReceiveBag(ts, wall, false) && !city.Main.hardMode);
Check("shared late boss without native flags", plugin.ReceiveBag(ts, late, false) && !city.NPC.downedMoonlord);
Check("ordinary predicates remain local", !ts.ProgressComplete(["血肉墙"]) && !ts.ProgressComplete(["月总"]));
Route(survival);
Check("cross-map claim not repeated", !plugin.ReceiveBag(ts, late, false) && ts.Awards == 3);
var biomeBag = ProgressBag.Config.Instance.Bag.First(b => b.Limit.SequenceEqual(["丛林"]));
AppDomain.CurrentDomain.SetData(bagKey, (Func<int, string, bool?>)((_, _) => false));
Check("outside chain cannot claim", !plugin.ReceiveBag(ts, biomeBag, false));
AppDomain.CurrentDomain.SetData(bagKey, null);
Check("independent conditions after detach", plugin.ReceiveBag(ts, biomeBag, false));
await plugin.ShutdownAsync();
await plugin.DisposeAsync();
GeneralHooks.OnReloadEvent(ts);
Check("bag cleanup", ts.Success == 1 && !Commands.ChatCommands.Any(c => c.Names.Contains("bag")));
await plugin.InitializeAsync(registrar, []);
await plugin.ShutdownAsync();

SQLitePCL.Batteries_V2.Init();
using var db = new DataConnection(new DataOptions().UseConnectionString(ProviderName.SQLiteMS,
    $"Data Source={Path.Combine(scratch, "fixture.db")};Pooling=false"));
TShock.DB = db;
using (var first = Db.PlayerContext<Score>("first_scores"))
{
    Check("new record", first.Get("test").Single().Points == 0);
    first.Records.Where(x => x.Name == "test").Set(x => x.Points, 9).Update();
}
using (var second = Db.PlayerContext<Score>("second_scores"))
    Check("table isolation", second.Get("test").Single().Points == 0);
using (var saved = Db.Get<Score>("test", "first_scores"))
    Check("persistence", saved.Single().Points == 9);
using var rest = new SecureRest(System.Net.IPAddress.Loopback, 0);
TShock.RestApi = rest; // No listener is started.
var routes = (List<RestCommand>)typeof(Rest).GetField("commands", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(rest)!;
int baseline = routes.Count;
var fixture = new Fixture();
await fixture.InitializeAsync(registrar, []);
var command = Commands.ChatCommands.Single(c => c.Names.Contains("lazytest"));
var executor = new CommandExecutor(survival, slot);
command.CommandDelegate(new CommandArgs("lazytest add 7", executor, ["add", "7"]));
Check("permission guard", TestCommands.Value == 0 && ts.LastError.Contains("没有权限"));
ts.Group.AddPermission("lazy.test");
command.CommandDelegate(new CommandArgs("lazytest add 7", executor, ["add", "7"]));
Check("command parser", TestCommands.Value == 7);
Check("secure REST", routes.Last() is SecureRestCommand { RequiresToken: true } endpoint
    && endpoint.UriTemplate == "/lazytest/ping" && endpoint.Permissions.SequenceEqual(["lazy.test"]));
await fixture.DisposeAsync();
Check("registration cleanup", routes.Count == baseline && !Commands.ChatCommands.Contains(command));
fixture.Fail = true;
try { await fixture.InitializeAsync(registrar, []); throw new Exception("missing initialization failure"); }
catch (InvalidOperationException error) when (error.Message == "fixture") { }
Check("rollback", routes.Count == baseline && !Commands.ChatCommands.Any(c => c.Names.Contains("lazytest")));
Commands.ChatCommands.Add(command);
try { await fixture.InitializeAsync(registrar, []); throw new Exception("missing duplicate failure"); }
catch (InvalidOperationException error) when (error.Message.Contains("/lazytest")) { }
Check("conflicting command preserved", routes.Count == baseline && Commands.ChatCommands.Single() == command);
Commands.ChatCommands.Remove(command);

var placeholders = PlaceholderAPI.PlaceholderAPI.Instance.placeholderManager;
placeholders.Register("{test}");
void Fill(PlaceholderAPI.Hooks.GetTextArgs args) => args.List["{test}"] = "active";
PlaceholderAPI.Hooks.PreGetText += Fill;
Check("legacy placeholders", placeholders.GetText("{player}:{test}", ts) == "test:active");
PlaceholderAPI.Hooks.PreGetText -= Fill;
placeholders.Deregister("{test}");
Check("placeholder removal", placeholders.GetText("{test}", ts) == "{test}");

var tick = typeof(TimingUtils).GetMethod("Advance", BindingFlags.Static | BindingFlags.NonPublic)!
    .CreateDelegate<Action<Action<Exception>>>();
var clock = new TimingPlugin();
await clock.InitializeAsync(registrar, []);
int runs = 0, failures = 0, local = 0;
TimingUtils.Schedule(1, () => runs++);
TimingUtils.Delayed(1, () => throw new InvalidOperationException("fixture"));
typeof(ServerContext).GetProperty("IsRunning")!.SetValue(survival, true);
typeof(ServerContext).GetProperty("RunningThread")!.SetValue(survival, Thread.CurrentThread);
TimingUtils.Delayed(survival, 2, () => local++);
TimingUtils.Delayed(city, 1, () => local += 10);
using var cancel = new CancellationTokenSource();
TimingUtils.Schedule(survival, 1, () => local += 100, cancel.Token);
cancel.Cancel();
tick(_ => failures++);
tick(_ => failures++);
Check("clock, world and cancellation", runs == 2 && failures == 1 && local == 1);
typeof(ServerContext).GetProperty("RunningThread")!.SetValue(survival, null);
typeof(ServerContext).GetProperty("IsRunning")!.SetValue(survival, false);
await clock.ShutdownAsync();
tick(_ => failures++);
Check("timer queue drained", runs == 2);
await clock.DisposeAsync();
Console.WriteLine($"TOTAL {passed} PASS");

internal sealed class Fixture : LazyPlugin
{
    public bool Fail;
    public override void Initialize()
    {
        if (Fail) throw new InvalidOperationException("fixture");
    }
}

[LazyAPI.Attributes.Command("lazytest")]
internal static class TestCommands
{
    internal static int Value;
    [LazyAPI.Attributes.Permissions("lazy.test")]
    public static void Add(CommandArgs args, int value) => Value += value;
}

[LazyAPI.Attributes.Rest("lazytest")]
internal static class TestRest
{
    [RestPath("ping"), LazyAPI.Attributes.Permissions("lazy.test")]
    public static RestObject Ping(RestRequestArgs args) => new RestObject("200");
}

public class Score : PlayerRecordBase<Score>
{
    [LinqToDB.Mapping.Column]
    public int Points { get; set; }
}

internal sealed class TestPlayer(int index) : TSPlayer(index)
{
    public int Errors, Success, Awards;
    public override void GiveItem(int type, int stack, int prefix = 0) => Awards++;
    public string LastError = "";
    public override void SendErrorMessage(string msg) { LastError = msg; Errors++; }
    public override void SendSuccessMessage(string msg) => Success++;
    public override void SendInfoMessage(string msg) { }
}
