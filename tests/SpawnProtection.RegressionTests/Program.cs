using AntiCheatingTool;

var zone = new Protection { SpawnXRadius = 250, UndergroundDepth = 0, SkyToSurface = true };
const int spawn = 4200, surface = 649;
int checks = 0;
void Expect(int x, int y, bool expected)
{
    if (CompatWorld.ContainsTile(spawn, surface, x, y, zone) != expected)
        throw new Exception($"Unexpected protection at ({x},{y})");
    checks++;
}

foreach (var side in new[] { -1, 1 })
{
    Expect(spawn + side * 250, surface, true);
    Expect(spawn + side * 250, 0, true);
    Expect(spawn + side * 251, surface, false);
    Expect(spawn + side * 250, surface + 1, false);
}
Expect(spawn, surface + 1, false);
Expect(spawn, surface, true);
zone.SkyToSurface = false;
Expect(spawn, surface, false);
zone.UndergroundDepth = 1500;
zone.UndergroundXRadius = 300;
Expect(spawn + 300, surface + 1500, true);
Expect(spawn + 301, surface + 1500, false);
Expect(spawn, surface + 1501, false);
Expect(int.MinValue, surface + 1, false);
Console.WriteLine($"PASS {checks}");
