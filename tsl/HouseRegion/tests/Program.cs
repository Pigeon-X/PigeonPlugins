using HouseRegion;
int count = 0;
void Check(bool ok, string test) {
    if (!ok) throw new Exception(test);
    count++;
}
var west = Guid.NewGuid();
var east = Guid.NewGuid();
var owner = 101;
var area = Plot.From(219, 219, 100, 100);
Check(area.Valid && area.Width == 120 && area.Height == 120, "inclusive 120");
Check(!Plot.From(100, 100, 220, 109).Valid && !Plot.From(100, 100, 109, 220).Valid, "121 either side");
Check(!Plot.From(1, 1, 10, 9).Valid && Plot.From(1, 1, 10, 10).Valid, "10 minimum");
Check(area.Contains(219, 219) && !area.Contains(220, 219), "border");
Check(area.Intersects(new(219, 219, 300, 300)) && !area.Intersects(new(220, 219, 300, 300)), "adjacent");
var dir = Path.Combine(Path.GetTempPath(), "house-checks-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dir);
try {
    string file = Path.Combine(dir, "houses.json");
    var b = new Book(file);
    House home = new("西家", west, "西", area, owner);
    Check(b.Add(home) == null, "first");
    Check(b.Add(home with { Name = "重叠" }) != null, "overlap");
    Check(b.Add(home with { World = east }) != null, "unique across worlds");
    Check(b.Add(home with { World = east, Name = "东家" }) == null, "same xy distinct worlds");
    Check(b.At(west, 219, 219) == home && b.At(east, 219, 219)?.Name == "东家", "world isolation");
    foreach (int n in new[] { 100, 127, 128, 219 })
        Check(b.At(west, n, 219) == home && b.At(west, 219, n) == home, "cell boundaries");
    Check(b.AnyDenied(west, new(90, 90, 110, 110), h => h.Allows(110)), "foreign corner");
    Check(!b.AnyDenied(west, new(120, 120, 150, 150), h => h.Allows(owner)), "owner spans cells");
    Check(!b.AnyDenied(west, new(1, 1, 99, 99), _ => false), "same cell but outside");
    Check(b.Add(home with { Name = "末家", Area = new(220, 100, 240, 120) }) == null, "third");
    Check(b.Add(home with { Name = "四家", Area = new(250, 100, 270, 120) }) != null, "limit shared");
    var shared = home with { Managers = [102], Users = [103] };
    Check(b.Replace(home, shared) && !b.Replace(home, null), "stale edit rejected");
    Check(shared.Manages(102) && shared.Allows(103) && !shared.Manages(103) && !shared.Allows(104), "roles");
    var stale = new Book(file);
    Check(stale.MatchesDisk() && b.MatchesDisk(), "handoff reads same book");
    Check(new Book(file).Find("西家")!.Allows(103), "durable membership");
    Check(b.Replace(shared, null) && new Book(file).Find("西家") == null, "delete");
    Check(!stale.MatchesDisk() && b.MatchesDisk(), "old snapshot not reusable");
    Check(!Book.ValidName("[c:abc]") && !Book.ValidName("1") && Book.ValidName("小屋2"), "names");
    File.WriteAllText(file, "bad");
    try { _ = new Book(file); throw new Exception("corrupt book loaded"); }
    catch (System.Text.Json.JsonException) { Check(File.ReadAllText(file) == "bad", "no reset"); }
} finally { Directory.Delete(dir, true); }
Console.WriteLine($"{count} house checks passed");
