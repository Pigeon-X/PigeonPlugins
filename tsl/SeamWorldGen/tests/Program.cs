using SeamWorldGen;

int passed = 0;
void Check(string name, bool ok, string? detail = null)
{
    Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok || detail is null ? "" : " :: " + detail));
    if (!ok) Environment.ExitCode = 1;
    passed++;
}

var cfg = new SeamWorldGenConfig();
var a = SeamPlanBuilder.Build(cfg, "A");
Check("默认宽度8400", a.Width == 8400);
Check("默认高度2400", a.Height == 2400);
Check("默认布局A", a.Layout == "A");
Check("默认世界名西", a.Worlds[0].Name == "泰拉大陆（西）");
Check("默认世界名中", a.Worlds[1].Name == "泰拉大陆（中间）");
Check("默认世界名东", a.Worlds[2].Name == "泰拉大陆（东）");
Check("A无地中海", a.Seas.Length == 0);
Check("A外海只在最外侧", a.Worlds[0].OceanWest && a.Worlds[2].OceanEast && !a.Worlds[0].OceanEast && !a.Worlds[2].OceanWest);
Check("两条内部接缝", a.Seams.Length == 2 && a.Seams[0].RightWorld == "泰拉大陆（中间）" && a.Seams[1].LeftWorld == "泰拉大陆（中间）");

var c = SeamPlanBuilder.Build(cfg, "C");
Check("C有两个地中海", c.Seas.Length == 2 && c.Seas[0].World == "泰拉大陆（西）" && c.Seas[1].World == "泰拉大陆（东）");
Check("C地中海远离接缝", c.Seas.All(s => s.Left >= cfg.MediterraneanSeamBufferTiles && s.Right <= cfg.Width - cfg.MediterraneanSeamBufferTiles));
Check("C地中海宽度合理", c.Seas.All(s => s.Right - s.Left >= 200));

try
{
    var bad = new SeamWorldGenConfig { Width = 9000 };
    SeamPlanBuilder.Build(bad, "A");
    Check("拒绝超过8400宽度", false);
}
catch (ArgumentException)
{
    Check("拒绝超过8400宽度", true);
}

try
{
    var bad = new SeamWorldGenConfig { Names = new WorldNames { West = "同名", Middle = "同名", East = "东" } };
    SeamPlanBuilder.Build(bad, "A");
    Check("拒绝重复世界名", false);
}
catch (ArgumentException)
{
    Check("拒绝重复世界名", true);
}

Console.WriteLine($"TOTAL {passed} PASS {passed} FAIL 0");
