using Newtonsoft.Json;

namespace SeamWorldGen;

public sealed class WorldPlan
{
    [JsonProperty("角色")] public string Role { get; set; } = "";
    [JsonProperty("世界名")] public string Name { get; set; } = "";
    [JsonProperty("宽度")] public int Width { get; set; }
    [JsonProperty("高度")] public int Height { get; set; }
    [JsonProperty("西接缝X")] public int SeamWest { get; set; }
    [JsonProperty("东接缝X")] public int SeamEast { get; set; }
    [JsonProperty("西侧海洋")] public bool OceanWest { get; set; }
    [JsonProperty("东侧海洋")] public bool OceanEast { get; set; }
}

public sealed class SeamPlanEdge
{
    [JsonProperty("左世界")] public string LeftWorld { get; set; } = "";
    [JsonProperty("右世界")] public string RightWorld { get; set; } = "";
    [JsonProperty("左接缝X")] public int LeftX { get; set; }
    [JsonProperty("右接缝X")] public int RightX { get; set; }
    [JsonProperty("干燥带半宽_格")] public int DryHalfWidth { get; set; }
    [JsonProperty("基准Y")] public int SeamY { get; set; }
    [JsonProperty("基准Y说明")] public string SeamYNote { get; set; } = "";
}

public sealed class MediterraneanPlan
{
    [JsonProperty("世界名")] public string World { get; set; } = "";
    [JsonProperty("左X")] public int Left { get; set; }
    [JsonProperty("右X")] public int Right { get; set; }
    [JsonProperty("离接缝缓冲_格")] public int SeamBuffer { get; set; }
}

public sealed class SeamPlan
{
    [JsonProperty("配置版本")] public int Version { get; set; } = 1;
    [JsonProperty("布局")] public string Layout { get; set; } = "A";
    [JsonProperty("生成时间")] public string CreatedAt { get; set; } = "";
    [JsonProperty("世界宽度")] public int Width { get; set; }
    [JsonProperty("世界高度")] public int Height { get; set; }
    [JsonProperty("世界")] public WorldPlan[] Worlds { get; set; } = [];
    [JsonProperty("接缝")] public SeamPlanEdge[] Seams { get; set; } = [];
    [JsonProperty("地中海")] public MediterraneanPlan[] Seas { get; set; } = [];
    [JsonProperty("说明")] public string[] Notes { get; set; } = [];
}

internal static class SeamPlanBuilder
{
    internal static SeamPlan Build(SeamWorldGenConfig config, string layout)
    {
        if (config.Width < 4200 || config.Height < 1200)
            throw new ArgumentException("世界尺寸至少 4200×1200。");
        if (config.Width > 8400)
            throw new ArgumentException("Terraria 单世界宽度不能超过 8400。");
        int seamBand = Math.Clamp(config.SeamBandTiles, 8, 400);
        int half = Math.Max(1, seamBand / 2);
        int ocean = Math.Clamp(config.OceanWidthTiles, 100, config.Width / 4);
        int seaWidth = Math.Clamp(config.MediterraneanWidthTiles, 200, config.Width - 2 * ocean - 2 * seamBand);
        int seaBuffer = Math.Clamp(config.MediterraneanSeamBufferTiles, 100, config.Width / 4);
        int width = config.Width, height = config.Height;
        string west = config.Names.West.Trim();
        string middle = config.Names.Middle.Trim();
        string east = config.Names.East.Trim();
        if (west.Length == 0 || middle.Length == 0 || east.Length == 0)
            throw new ArgumentException("西/中/东世界名不能为空。");
        if (new[] { west, middle, east }.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
            throw new ArgumentException("西/中/东世界名不能重复。");

        var worlds = new[]
        {
            new WorldPlan { Role = "西", Name = west, Width = width, Height = height, SeamWest = -1, SeamEast = width - 1, OceanWest = true },
            new WorldPlan { Role = "中", Name = middle, Width = width, Height = height, SeamWest = 0, SeamEast = width - 1 },
            new WorldPlan { Role = "东", Name = east, Width = width, Height = height, SeamWest = 0, SeamEast = -1, OceanEast = true }
        };

        var seams = new[]
        {
            new SeamPlanEdge
            {
                LeftWorld = west, RightWorld = middle, LeftX = width - 1, RightX = 0,
                DryHalfWidth = half,
                SeamY = config.SeamY,
                SeamYNote = config.SeamY > 0 ? "固定值" : "自动：取中世界出生点附近地表"
            },
            new SeamPlanEdge
            {
                LeftWorld = middle, RightWorld = east, LeftX = width - 1, RightX = 0,
                DryHalfWidth = half,
                SeamY = config.SeamY,
                SeamYNote = config.SeamY > 0 ? "固定值" : "自动：取中世界出生点附近地表"
            }
        };

        var seas = new List<MediterraneanPlan>();
        if (layout.Equals("C", StringComparison.OrdinalIgnoreCase))
        {
            int center = width / 2;
            int left = Math.Max(ocean + seaBuffer, center - seaWidth / 2);
            int right = Math.Min(width - ocean - seaBuffer, center + seaWidth / 2);
            if (right - left < 200)
                throw new ArgumentException("地中海宽度不足，无法避开外海和接缝缓冲。");
            seas.Add(new MediterraneanPlan { World = west, Left = left, Right = right, SeamBuffer = seaBuffer });
            seas.Add(new MediterraneanPlan { World = east, Left = left, Right = right, SeamBuffer = seaBuffer });
        }

        var notes = new List<string>
        {
            "正常 Terraria 生成后，内部接缝两侧各 " + half + " 格必须拉平、抽干、清空障碍。",
            "内部接缝禁止海洋；海洋只允许出现在最外侧。",
            "中世界出生点应位于中心地表；接缝基准Y为0时由修补器按中世界出生点自动取值。",
            "三张世界必须同为 " + width + "×" + height + "，否则 UTSL 拒绝原生切图。"
        };
        return new SeamPlan
        {
            Layout = layout.ToUpperInvariant(),
            CreatedAt = DateTimeOffset.Now.ToString("O"),
            Width = width,
            Height = height,
            Worlds = worlds,
            Seams = seams,
            Seas = [.. seas],
            Notes = [.. notes]
        };
    }
}
