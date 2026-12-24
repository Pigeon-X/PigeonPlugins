using System.Text.Json.Nodes;
using AutoResetPlus.Core;
using LazyAPI.ConfigFiles;
using Newtonsoft.Json;
using PlayerReward;
using ProgressBag;

int passed = 0, failed = 0;
void Check(string name, Action test)
{
    try { test(); passed++; Console.WriteLine("PASS " + name); }
    catch (Exception error) { failed++; Console.WriteLine($"FAIL {name} {error.Message}"); }
}

static void Require(bool ok, string reason)
{
    if (!ok) throw new InvalidDataException(reason);
}

static void Invalid(Action read)
{
    try { read(); }
    catch (InvalidDataException) { return; }
    throw new Exception("无效配置被接受");
}

const string reward = """
    {"SponsorPacks":[{"Name":"First","Groups":["流银"],"Items":["8*50*1"]}]}
    """;
var file = Path.Combine(AppContext.BaseDirectory, "fixture-" + Guid.NewGuid().ToString("N") + ".json");
try
{
    foreach (var (name, json) in new[] {
        ("旧英文", reward),
        ("行注释", "// 原配置\n" + reward),
        ("块注释", reward.Insert(1, "/* 原配置 */")),
        ("尾逗号", reward.Replace("]}", "],}")),
        ("混排", reward.Replace("SponsorPacks", "sPONSORpacks").Replace("Items", "物品列表").Replace("Name", "name"))
    })
    {
        Check("PlayerReward " + name + "读取、中文保存、重读", () =>
        {
            File.WriteAllText(file, json);
            var loaded = RewardCatalog.Load(file);
            var pack = loaded.SponsorPacks.Single();
            Require(pack.Name == "First" && pack.Groups.SetEquals(["流银"]) &&
                pack.Items.Single() == new RewardItem(8, 50, 1), "旧配置内容变化");
            RewardCatalog.Save(loaded.Config, file);
            var saved = JsonNode.Parse(File.ReadAllText(file))!["赞助礼包"]![0]!;
            Require(saved["礼包名称"]!.GetValue<string>() == "First" &&
                saved["物品列表"]![0]!.GetValue<string>() == "8*50*1", "中文键或物品错误");
            Require(RewardCatalog.Load(file).SponsorPacks.Single().Items.Single() == new RewardItem(8, 50, 1),
                "重读物品变化");
        });
    }

    Check("PlayerReward 拒绝冲突且不覆盖文件", () =>
    {
        var conflict = reward.Replace("\"Name\"", "\"NAME\":\"旧\",\"礼包名称\"");
        File.WriteAllText(file, conflict);
        Invalid(() => RewardCatalog.Load(file));
        Require(File.ReadAllText(file) == conflict, "加载失败时覆盖了配置");
    });
}
finally { File.Delete(file); }

const string item = """{"netID":8,"stack":50,"prefix":1}""";
foreach (var (name, json) in new[] {
    ("旧字段", item),
    ("旧大写", """{"NetID":8,"Stack":50,"Prefix":1}"""),
    ("混排", """{"NETid":8,"数量":50,"PREFIX":1}"""),
    ("中文", """{"物品编号":8,"数量":50,"前缀编号":1}""")
})
{
    Check("ProgressBag " + name + "读取、保存、重读", () =>
    {
        var award = JsonConvert.DeserializeObject<Award>(json)!;
        Require(award is { netID: 8, stack: 50, prefix: 1 }, $"错误奖励 {award.netID}/{award.stack}/{award.prefix}");
        var saved = JsonConvert.SerializeObject(award);
        Require(JsonNode.DeepEquals(JsonNode.Parse(saved), JsonNode.Parse("""{"物品编号":8,"数量":50,"前缀编号":1}""")), saved);
        Require(JsonConvert.DeserializeObject<Award>(saved) is { netID: 8, stack: 50, prefix: 1 }, "重读奖励错误");
    });
}

foreach (var json in new[] { """{"NetID":8,"Stack":50}""", """{"物品编号":8,"数量":50}""" })
{
    Check("ProgressBag 省略前缀时保留无前缀奖励 " + json, () =>
    {
        var award = JsonConvert.DeserializeObject<Award>(json);
        Require(award is { netID: 8, stack: 50, prefix: 0 }, "旧奖励未保留无前缀语义");
        var saved = JsonConvert.SerializeObject(award);
        Require(JsonNode.Parse(saved)!["前缀编号"]!.GetValue<int>() == 0, "未回写无前缀");
    });
}
var chineseSettings = new JsonSerializerSettings {
    ContractResolver = new CultureContractResolver(System.Globalization.CultureInfo.GetCultureInfo("zh-CN"))
};
Check("ProgressBag 真实礼包和动态文本读写", () =>
{
    const string input = """
        {"礼包名称":"Prefix","礼包奖励":[{"NetID":8,"Stack":50,"Prefix":1},{"物品编号":9,"数量":3,"前缀编号":0}],
        "已领取玩家":["示例甲","Stack"],"执行命令":["/say NetID"],"可领取组":["netID"]}
        """;
    var bag = JsonConvert.DeserializeObject<Bag>(input, chineseSettings)!;
    var saved = JsonConvert.SerializeObject(bag, chineseSettings);
    var current = JsonConvert.DeserializeObject<Bag>(saved, chineseSettings)!;
    Require(current.Award is [{ netID: 8, stack: 50, prefix: 1 }, { netID: 9, stack: 3, prefix: 0 }] &&
        current.Receive.SequenceEqual(["示例甲", "Stack"]) && current.Command.Single() == "/say NetID" &&
        current.Group.Single() == "netID" && current.Name == "Prefix", saved);
});

foreach (var (name, bad) in new[] {
    ("中英冲突", """{"NetID":8,"物品编号":9,"Stack":50,"Prefix":1}"""),
    ("大小写冲突", """{"物品编号":8,"Stack":50,"stack":51,"Prefix":1}"""),
    ("反序冲突", """{"前缀编号":1,"pReFiX":2,"stack":50,"netID":8}"""),
    ("原键重复", """{"netID":8,"netID":9,"stack":50,"prefix":1}"""),
    ("拼写错误", """{"Netld":8,"Stack":50,"Prefix":1}"""),
    ("缺物品", """{"数量":50,"前缀编号":1}"""),
    ("缺数量", """{"物品编号":8,"前缀编号":1}"""),
    ("空奖励", "null"),
    ("零数量", """{"物品编号":8,"数量":0,"前缀编号":1}"""),
    ("前缀越界", """{"物品编号":8,"数量":50,"前缀编号":256}"""),
    ("错误前缀", """{"物品编号":8,"数量":50,"Preffix":1}"""),
    ("超大整数", """{"物品编号":8,"数量":999999999999999999999999,"前缀编号":1}"""),
    ("小数", """{"物品编号":8,"数量":1.5,"前缀编号":1}""")
})
{
    Check("ProgressBag 拒绝并定位 " + name, () =>
    {
        var json = "{\"礼包\":[{}, {\"礼包奖励\":[" + item + "," + bad + "]}]}";
        try { JsonConvert.DeserializeObject<Dictionary<string,List<Bag>>>(json, chineseSettings); }
        catch (InvalidDataException error)
        {
            Require(error.Message.Contains("礼包[1].礼包奖励[1]", StringComparison.Ordinal), "未定位条目 " + error.Message);
            return;
        }
        throw new InvalidDataException("无效奖励被接受");
    });
}

var work = Path.Combine(AppContext.BaseDirectory, "reset-" + Guid.NewGuid().ToString("N"));
var directory = Directory.CreateDirectory(Path.Combine(work, "config"));
var path = Path.Combine(directory.FullName, "config.json");
try
{
    const string chinese = """
        {"启动设置":{"监听端口":2081,"自动启动世界":[{"世界名称":"旧地图"}],"加入世界方式":"首个世界","扩展":{"name":"Name"}}}
        """;
    const string english = """
        {"Launcher":{"ListenPort":2081,"AutoStartServers":[{"Name":"旧地图"}],"JoinServer":"First","扩展":{"name":"Name"}}}
        """;
    Check("AutoResetPlus 拒绝空工作目录，防止操作当前目录", () =>
    {
        Invalid(() => StartupWorlds.Validate(""));
    });
    Check("AutoResetPlus 切换和恢复后仍保留有效配置", () =>
    {
        File.WriteAllText(path, english);
        StartupWorlds.Validate(work);
        Require(File.ReadAllText(path) == english, "预检改写原文件");
        StartupWorlds.WriteSource(work, "源地图", 12800, "First");
        var source = File.ReadAllText(path);
        Invalid(() => StartupWorlds.WriteChain(work, ["West", "East", "west"], 4200));
        Require(File.ReadAllText(path) == source, "冲突时未保留源地图配置");
        StartupWorlds.WriteChain(work, ["西", "主", "东"], 4200);
        var settings = JsonNode.Parse(File.ReadAllText(path))!["启动设置"]!;
        Require(settings["监听端口"]!.GetValue<int>() == 2081 &&
            settings["自动启动世界"]!.AsArray().Count == 3, "端口或世界数不符");
    });
    foreach (var (label, initial) in new[] { ("中文", chinese), ("旧英文", english) })
    {
        Check("AutoResetPlus " + label + "源地图写入和回读", () =>
        {
            File.WriteAllText(path, initial);
            StartupWorlds.WriteSource(work, "源地图", 12800, "First");
            var settings = JsonNode.Parse(File.ReadAllText(path))!["启动设置"]!;
            var worlds = settings["自动启动世界"]!.AsArray();
            Require(worlds.Count == 1 && worlds[0]!["世界名称"]!.GetValue<string>() == "源地图",
                "未切换为源地图");
            Require(worlds[0]!["地图文件名"]!.GetValue<string>() == "源地图" &&
                worlds[0]!["地图种子"]!.GetValue<string>() == "First" &&
                worlds[0]!["地图大小"]!.GetValue<string>() == "12800", "源地图设置错误");
            Require(settings["监听端口"]!.GetValue<int>() == 2081 &&
                settings["扩展"]!["name"]!.GetValue<string>() == "Name", "改写了无关字段");
        });
        Check("AutoResetPlus " + label + "恢复世界链", () =>
        {
            File.WriteAllText(path, initial);
            StartupWorlds.WriteChain(work, ["西", "主", "东"], 4200);
            var settings = JsonNode.Parse(File.ReadAllText(path))!["启动设置"]!;
            var worlds = settings["自动启动世界"]!.AsArray();
            Require(worlds.Select(w => w!["世界名称"]!.GetValue<string>()).SequenceEqual(["主", "西", "东"]),
                "启动世界顺序错误");
            Require(worlds.All(w => w!["地图大小"]!.GetValue<string>() == "4200") &&
                settings["加入世界方式"]!.GetValue<string>() == "首个世界", "地图尺寸或加入方式错误");
        });
    }
    foreach (var (name, initial) in new[] {
        ("缺启动设置", """{"logging":{"mode":"txt"}}"""),
        ("配置重名", """{"launcher":{"ListenPort":2081,"监听端口":2082}}"""),
        ("列表类型错误", """{"启动设置":{"自动启动世界":{}}}""")
    })
    {
        Check("AutoResetPlus " + name + "拒绝并保留原文件", () =>
        {
            File.WriteAllText(path, initial);
            try { StartupWorlds.WriteSource(work, "源地图", 12800, "abc"); }
            catch (Exception error) when (error is InvalidDataException or System.Text.Json.JsonException)
            {
                Require(File.ReadAllText(path) == initial, "原配置被覆盖");
                return;
            }
            throw new InvalidDataException("错误未上报");
        });
    }
}
finally
{
    File.Delete(path);
    directory.Delete();
    Directory.Delete(work);
}

Console.WriteLine($"PASS {passed}, FAIL {failed}");
return failed == 0 ? 0 : 1;
