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
Console.WriteLine($"{checks} landing checks passed");
