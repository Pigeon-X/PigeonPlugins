using Newtonsoft.Json;

namespace SeamWorldGen;

public sealed class WorldNames
{
    [JsonProperty("西")] public string West { get; set; } = "泰拉大陆（西）";
    [JsonProperty("中")] public string Middle { get; set; } = "泰拉大陆（中间）";
    [JsonProperty("东")] public string East { get; set; } = "泰拉大陆（东）";
}

public sealed class SeamWorldGenConfig
{
    [JsonProperty("世界宽度")] public int Width { get; set; } = 8400;
    [JsonProperty("世界高度")] public int Height { get; set; } = 2400;

    /// <summary>A=外海三图；C=外海+左右地中海。</summary>
    [JsonProperty("布局")] public string Layout { get; set; } = "A";

    [JsonProperty("世界名")] public WorldNames Names { get; set; } = new();
    [JsonProperty("接缝带宽度_格")] public int SeamBandTiles { get; set; } = 64;
    [JsonProperty("接缝基准Y")] public int SeamY { get; set; }

    [JsonProperty("外海宽度_格")] public int OceanWidthTiles { get; set; } = 600;
    [JsonProperty("地中海宽度_格")] public int MediterraneanWidthTiles { get; set; } = 1200;
    [JsonProperty("地中海离接缝缓冲_格")] public int MediterraneanSeamBufferTiles { get; set; } = 300;

    [JsonProperty("输入目录")] public string InputDirectory { get; set; } = "worlds";
    [JsonProperty("输出目录")] public string OutputDirectory { get; set; } = "worlds-seam";
}
