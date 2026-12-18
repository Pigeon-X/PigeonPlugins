using EdgeStitch.Core;

const float y = 1600 - 42;
int checks = 0;
void Expect((int, float) actual, int inset, float height)
{
    if (actual != (inset, height)) throw new Exception($"Expected ({inset},{height}), got {actual}");
    checks++;
}
foreach (int inset in new[]{1, 2})
{
    for (int offset = -21; offset <= 21; offset++)
    {
        float floor = y + 16 * offset;
        var point = LandingSearch.Choose(y, 42, inset, true, 20, (_, _) => true, (_, py) => py == floor);
        Expect(point, inset, Math.Abs(offset) <= 20 ? floor : y);
    }
    Expect(LandingSearch.Choose(y, 42, inset, true, 10, (_, _) => true, (_, py) => py == y + 176), inset, y);
    Expect(LandingSearch.Choose(y, 42, inset, true, 20, (_, _) => false, (_, _) => true), inset, y);
    Expect(LandingSearch.Choose(y, 42, inset, true, 20, (x, _) => x != inset, (_, _) => true), 3 - inset, y);
    Expect(LandingSearch.Choose(y, 42, inset, false, 20, (_, _) => true, (_, _) => throw new Exception()), inset, y);
    Expect(LandingSearch.Choose(y, 42, inset, true, 20, (_, _) => true, (_, py) => py == y + 32 || py == y - 48), inset, y + 32);
    Expect(LandingSearch.Choose(y, 42, inset, true, 20, (_, _) => true, (_, py) => py == y + 16 || py == y - 16), inset, y - 16);
}
// Reproduction from live: player feet between rows, both leading columns buried below sand at tile 472.
foreach (bool grounded in new[]{false,true})
    Expect(LandingSearch.Choose(475.88f * 16, 42, 1, grounded, 20,
        (_, py) => py + 42 <= 472 * 16, (_, py) => py + 42 == 472 * 16), 1, 472 * 16 - 42);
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
