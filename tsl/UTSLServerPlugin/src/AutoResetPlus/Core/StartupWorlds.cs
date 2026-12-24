using System.Globalization;
using System.Text.Json.Nodes;
using UnifierTSL.Plugins;

namespace AutoResetPlus.Core;

internal static class StartupWorlds
{
    private static string ConfigPath(string work)
    {
        if (string.IsNullOrWhiteSpace(work)) throw new InvalidDataException("请先配置服务器工作目录。");
        return Path.Combine(work, "config", "config.json");
    }

    private static JsonObject Decode(string text)
    {
        var node = JsonNode.Parse(ChineseJson.Read("launcher", text));
        if (node is not JsonObject root || root["launcher"] is not JsonObject launcher)
            throw new InvalidDataException("缺少启动设置，已取消修改。");
        if (launcher.TryGetPropertyValue("autoStartServers", out var servers) && servers is not JsonArray)
            throw new InvalidDataException("自动启动世界应为列表，已取消修改。");
        return root;
    }

    public static void Validate(string work) => Decode(File.ReadAllText(ConfigPath(work)));

    public static void WriteSource(string work, string name, int width, string seed) =>
        Save(work, new JsonArray(Entry(name, width, seed)));

    public static void WriteChain(string work, IReadOnlyList<string> names, int width)
    {
        if (names.Count == 0 || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
            throw new InvalidDataException("世界链为空或世界名称重复。");

        // 首个世界用于默认加入。其余世界保持原顺序，片宽必须与切片文件一致。
        var ordered = names.ToList();
        if (ordered.Count >= 3)
        {
            int middle = ordered.Count / 2;
            string first = ordered[middle];
            ordered.RemoveAt(middle);
            ordered.Insert(0, first);
        }
        var worlds = new JsonArray();
        for (int i = 0; i < ordered.Count; i++)
            worlds.Add(Entry(ordered[i], width, (1000 + i).ToString(CultureInfo.InvariantCulture)));
        Save(work, worlds);
    }

    private static JsonObject Entry(string name, int width, string seed)
    {
        if (string.IsNullOrWhiteSpace(name) || width < 1000)
            throw new InvalidDataException("世界名称为空或自定义宽度无效。");
        return new JsonObject {
            ["name"] = name, ["worldName"] = name, ["seed"] = seed,
            ["difficulty"] = "0", ["size"] = width.ToString(CultureInfo.InvariantCulture), ["evil"] = "0"
        };
    }

    private static void Save(string work, JsonArray worlds)
    {
        string path = ConfigPath(work);
        string original = File.ReadAllText(path);
        var root = Decode(original);
        root["launcher"]!["autoStartServers"] = worlds;
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, ChineseJson.Write("launcher", root.ToJsonString()));
            Verify(temp);
            if (File.ReadAllText(path) != original)
                throw new IOException("启动配置已被其他操作修改，已取消写入。");
            File.Move(temp, path, overwrite: true);
            Verify(path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }

        void Verify(string file)
        {
            if (!JsonNode.DeepEquals(root, Decode(File.ReadAllText(file))))
                throw new InvalidDataException("启动配置回读不一致，已停止重置。");
        }
    }
}
