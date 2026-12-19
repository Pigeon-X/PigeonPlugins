using EdgeStitch.Core;

const float y = 1600 - 42;
int checks = 0;
void Expect((int, float) actual, int inset, float height)
{
    if (actual != (inset, height)) throw new Exception($"Expected ({inset},{height}), got {actual}");
    checks++;
}
foreach (int inset in new[]{1, 0})
{
    for (int offset = -21; offset <= 21; offset++)
    {
        float floor = y + 16 * offset;
        var point = LandingSearch.Choose(y, 42, inset, true, 20, (_, _) => true, (_, py) => py == floor);
        Expect(point, inset, Math.Abs(offset) <= 20 ? floor : y);
    }
    Expect(LandingSearch.Choose(y, 42, inset, true, 10, (_, _) => true, (_, py) => py == y + 176), inset, y);
    Expect(LandingSearch.Choose(y, 42, inset, true, 20, (_, _) => false, (_, _) => true), inset, y);
    Expect(LandingSearch.Choose(y, 42, inset, true, 20, (x, _) => x != inset, (_, _) => true), 1 - inset, y);
    Expect(LandingSearch.Choose(y, 42, inset, false, 20, (_, _) => true, (_, _) => throw new Exception()), inset, y);
    Expect(LandingSearch.Choose(y, 42, inset, true, 20, (_, _) => true, (_, py) => py == y + 32 || py == y - 48), inset, y + 32);
    Expect(LandingSearch.Choose(y, 42, inset, true, 20, (_, _) => true, (_, py) => py == y + 16 || py == y - 16), inset, y - 16);
}
// Reproduction from live: player feet between rows, both leading columns buried below sand at tile 472.
foreach (bool grounded in new[]{false,true})
    Expect(LandingSearch.Choose(475.88f * 16, 42, 1, grounded, 20,
        (_, py) => py + 42 <= 472 * 16, (_, py) => py + 42 == 472 * 16), 1, 472 * 16 - 42);
Expect(LandingSearch.Choose(y, 42, 2, false, 20, (_, _) => true, (_, _) => false), 1, y);
Expect(LandingSearch.Choose(y, 42, 1, false, 20, (x, _) => x == 0, (_, _) => false), 0, y);
Console.WriteLine($"{checks} landing checks passed");
for (int mask = 0; mask < 8; ++mask)
{
    int actual = ClockPolicy.Source(mask & 1, mask & 2, mask & 4);
    int expected = new[] { 1, 0, 1, 1, 2, 0, 1, 1 }[mask];
    if (actual != expected) throw new Exception($"Clock source {mask} -> {actual}");
}
foreach (bool day in new[] { true, false })
{
    int end = day ? 54000 : 32400;
    if (ClockPolicy.ShouldCorrect(day, end - 5, !day, 4)
        || ClockPolicy.ShouldCorrect(!day, 4, day, end - 5)
        || !ClockPolicy.ShouldCorrect(day, end - 120, !day, 4)
        || !ClockPolicy.ShouldCorrect(day, 1, day, 55))
        throw new Exception("Transition guard");
}
Console.WriteLine("16 clock checks passed");
if (!LandingSearch.ArrivalMatches(0, 0, 0, 0)
    || !LandingSearch.ArrivalMatches(72, 0, 6, 240)
    || !LandingSearch.ArrivalMatches(0, 60, 0, 400)
    || LandingSearch.ArrivalMatches(72, 0, 0, 0)
    || LandingSearch.ArrivalMatches(145, 0, 32, 500)
    || LandingSearch.ArrivalMatches(80000, 0, 1, 2500)
    || LandingSearch.ArrivalMatches(float.NaN, 1, 1, 100))
    throw new Exception("Arrival confirmation bounds");
Console.WriteLine("7 arrival checks passed");

foreach (var (world, x, side) in new[] {
    (0, 10f, 2), (0, 8390f, 2), (1, 4199.99f, 2), (1, 4200f, 0),
    (2, 10f, 0), (2, 8390f, 0), (-1, 200f, -1), (3, 200f, -1),
    (1, float.NaN, -1), (1, -1f, -1), (1, 8400f, -1) })
    if (Continent.OppositeOcean(world, x * 16, 8400) != side)
        throw new Exception($"Wrong ocean {world} {x}");
Console.WriteLine("11 ocean checks passed");

int survivalChecks = 0;
void Require(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    survivalChecks++;
}
foreach (bool split in new[] { false, true })
foreach (int world in new[] { -1, 0, 1, 2, 3 })
{
    var rules = new SurvivalPolicy(split);
    bool member = world is >= 0 and <= 2;
    bool protectedMiddle = split && world == 1;
    Require(rules.AllowConversion(world) == (member && !protectedMiddle), "hardmode propagation");
    Require(rules.NativeProgress(world, 1UL << 16) == (member && !protectedMiddle ? 1UL << 16 : 0), "moon lord isolation");
    Require(rules.NativeProgress(world, 1UL << 3) == (member ? 1UL << 3 : 0), "slime king isolation");
    Require(rules.NativeProgress(world, 1UL << 36) == 0, "wall milestone must not be written to native flags");
    Require(!rules.BlockBoss(world, 113), "wall of flesh must stay available");
    foreach (var boss in new[] { 125, 134, 262, 370, 398, 517, 636, 657 })
        Require(rules.BlockBoss(world, boss) == protectedMiddle, $"boss {boss} in {world}");
}
foreach (bool cancelled in new[] { true, false })
foreach (bool ssc in new[] { true, false })
foreach (bool observed in new[] { true, false })
    Require(LandingSearch.SpawnAccepted(cancelled, ssc, observed) ==
        (!cancelled || (ssc && observed)), "only an actual SSC spawn can consume the confirmation");
var empty = SurvivalPolicy.Query(1UL << 1);
Require(empty.Bosses.Length == 0 && empty.Events.Length == 0, "shared native downedBoss2 is ambiguous");
var selected = SurvivalPolicy.Query((1UL << 16) | (1UL << 34) | (1UL << 36) | (1UL << 19));
Require(selected.Bosses.Order().SequenceEqual(new[] { 13, 113, 398 }), "query keeps opposite evil boss distinct");
Require(selected.Events.SequenceEqual(new[] { 8 }), "query only reports completed events");
var completed = SurvivalPolicy.Query(ulong.MaxValue);
Require(completed.Bosses.Distinct().Count() == 18 && completed.Events.Distinct().Count() == 6, "all plan display rows");
var path = Path.Combine(Path.GetTempPath(), $"edge-{Guid.NewGuid():N}.json");
try
{
    foreach (string mode in new[] { "兼容", "独立世界", "统一生存", "分区生存", "错误模式" })
    {
        string config = """{"世界链":["西","中","东"],"同步天气":true, "生存模式":"MODE"}""".Replace("MODE", mode);
        File.WriteAllText(path, config);
        try
        {
            var c = EdgeStitch.Config.EdgeStitchConfig.Load(path);
            Require(mode != "错误模式", "unknown mode accepted");
            Require(c.SyncProgress == (mode is "统一生存" or "分区生存"), "preset controls world progress");
            Require(c.SyncWeather == (mode != "独立世界"), "independent disables weather");
            Require(c.Split == (mode == "分区生存"), "split is opt-in");
            Require(!c.RequireRpgAdmission, "旧配置默认不启用 RPG 准入");
        }
        catch (InvalidDataException) when (mode == "错误模式") { Require(File.ReadAllText(path) == config, "invalid config retained"); }
    }
}
finally { File.Delete(path); }
var seasonDir = Directory.CreateTempSubdirectory("edge-ledger-");
try
{
    Guid west = Guid.NewGuid(), middle = Guid.NewGuid(), east = Guid.NewGuid();
    var season = new SeasonProgress(seasonDir.FullName, [west, middle, east]);
    Require(season.Flags == 0, "new worlds have no boss record");
    season.Add(1UL << SurvivalPolicy.Wall);
    season.Add(1UL << 16);
    season.Add(1UL << SurvivalPolicy.Wall);
    Require(new SeasonProgress(seasonDir.FullName, [west, middle, east]).Flags == ((1UL << 36) | (1UL << 16)), "repeated wall kill and restart");
    Directory.CreateDirectory(Directory.GetFiles(seasonDir.FullName, "*.flags").Single() + ".new");
    try { season.Add(1UL << 10); throw new Exception("write failure missing"); }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Require((season.Flags & (1UL << 10)) == 0, "failed writes cannot unlock query or bag");
    }
    Require(new SeasonProgress(seasonDir.FullName, [west, Guid.NewGuid(), east]).Flags == 0, "new map does not inherit milestones");
    Require(new SeasonProgress(seasonDir.FullName, [east, middle, west]).Flags == 0, "order matters");
    try { _ = new SeasonProgress(seasonDir.FullName, [west, west, east]); throw new Exception("duplicate map identity"); }
    catch (InvalidDataException) { survivalChecks++; }
}
finally { seasonDir.Delete(true); }
Console.WriteLine($"{survivalChecks} survival checks passed");
AdmissionChecks.Run();
