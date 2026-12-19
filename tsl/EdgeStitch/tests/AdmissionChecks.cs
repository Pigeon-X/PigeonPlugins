using EdgeStitch.Config;
using EdgeStitch.Core;

internal static class AdmissionChecks
{
    private static int checks;
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        checks++;
    }

    public static void Run()
    {
        var directory = Directory.CreateTempSubdirectory("edge-rpg-");
        try
        {
            Config(Path.Combine(directory.FullName, "EdgeStitch.json"));
            Progress(directory.FullName);
            Provider();
            Edges();
        }
        finally { directory.Delete(true); }
        Console.WriteLine($"{checks} RPG 准入检查通过");
    }

    private static void Config(string file)
    {
        const string enabled = """{"世界链":["西","中","东"],"生存模式":"分区生存","RPG准入必需":true}""";
        File.WriteAllText(file, enabled);
        var cfg = EdgeStitchConfig.Load(file);
        Require(cfg.RequireRpgAdmission && cfg.Split && cfg.ReferenceWorld == "中" &&
            cfg.SyncProgress && cfg.SyncHardmode, "必需模式应启用三图同步");
        Require(EdgeStitchConfig.Load(file, cfg).RequireRpgAdmission, "同模式可重载");
        void Refuse(string text, EdgeStitchConfig? running = null)
        {
            File.WriteAllText(file, text);
            try { EdgeStitchConfig.Load(file, running); throw new Exception($"错误接受配置 {text}"); }
            catch (InvalidDataException) { Require(File.ReadAllText(file) == text, "错误配置应原样保存"); }
        }
        foreach (string mode in new[] { "兼容", "独立世界", "统一生存" })
            Refuse(enabled.Replace("分区生存", mode));
        Refuse(enabled.Replace("true", "\"true\""));
        Refuse(enabled.Replace("true", "false"), cfg);
        Refuse(enabled.Replace("中", "西"));
        Refuse(enabled, new() { WorldChain = cfg.WorldChain, Mode = cfg.Mode });
    }

    private static void Progress(string dir)
    {
        foreach (int i in new[] { -1, 0, 1, 2, 3 })
        {
            Require(AdmissionPolicy.CanJoinInitially(i) == (i == 1), "直连只进中图");
            Require(SurvivalPolicy.CountsWall(true, i) == (i == 1), "必需模式只收中图击杀");
            Require(SurvivalPolicy.CountsWall(false, i) == (i is >= 0 and <= 2), "普通分区保留三图击杀");
        }
        Require(!SurvivalPolicy.InferWall(true, true) && SurvivalPolicy.InferWall(false, true),
            "原生困难标记不能替代中图首杀");
        Guid[] ids = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var ordinary = new SeasonProgress(dir, ids);
        ordinary.Add(SeasonProgress.WallBit);
        SeasonProgress Load() => new(dir, ids, true);
        var ledger = Load();
        Require(ledger.Flags == 0, "不能沿用来源不明的旧肉山位");
        foreach (int index in new[] { 0, 2 })
        {
            Require(!ledger.CanStart(index, false), "首杀前禁止转化");
            Require(ledger.SideDenial(index, true) != null, "旧困难图不开放");
        }
        ledger.Add(SeasonProgress.WallBit);
        Require(!ledger.CanStart(1, false) && !ledger.CanStart(0, true), "不转中图，不重转旧困难图");
        Require(ledger.CanStart(0, false) && ledger.CanStart(2, false), "首杀后两侧可分别转化");
        ledger.Begin(0);
        Require(ledger.SideDenial(0, true) != null, "原版刚置困难标记仍拒绝");
        var interrupted = Load();
        Require(!interrupted.CanStart(0, false) && interrupted.SideDenial(0, true) != null,
            "重启不能放行或重复转化未确认图");
        Require(interrupted.CanStart(2, false), "故障隔离至受影响的一侧");
        ledger.Complete(0);
        ledger.Begin(2);
        Require(ledger.SideDenial(0, true) == null && ledger.SideDenial(2, true) != null, "仅放行完成图");
        ledger.Complete(2);
        ledger.Add(SeasonProgress.WallBit);
        ledger = Load();
        foreach (int side in new[] { 0, 2 })
        {
            Require(ledger.SideDenial(side, true) == null, "重启核对通过");
            Require(ledger.SideDenial(side, false) != null && !ledger.CanStart(side, false), "地图回档需人工核对");
        }
        Require(new SeasonProgress(dir, ids).Flags == SeasonProgress.WallBit, "未覆盖普通服记录");
        Require(new SeasonProgress(dir, [ids[2], ids[1], ids[0]], true).Flags == 0, "链顺序隔离");
        string file = Directory.GetFiles(dir, "*.rpg.flags").Single();
        File.WriteAllText(file, (1UL << 40).ToString());
        try { Load(); throw new Exception("损坏记录错误放行"); }
        catch (InvalidDataException) { checks++; }
    }

    private static void Provider()
    {
        const string key = "Pigeon.Rpg.Admission.v1";
        var domain = AppDomain.CurrentDomain;
        var saved = domain.GetData(key);
        int warnings = 0;
        string? Check(bool required = true, Func<int, string, string?>? legacy = null) =>
            AdmissionPolicy.Check(7, "东", required, legacy, _ => warnings++);
        void Register(Func<int, string, string?>? provider) => domain.SetData(key, provider);
        try
        {
            Register(null);
            Require(Check(legacy: (_, _) => null) != null, "旧委托不能代替必需服务");
            domain.SetData(key, "类型不符");
            Require(Check() != null, "错误委托类型");
            Register((_, _) => throw new InvalidOperationException());
            Require(Check() != null && warnings == 3, "异常关闭且记录故障");
            Require(Check(false) == null && warnings == 3, "普通服不触发 RPG");
            Require(Check(false, (_, _) => "旧门槛") == "旧门槛", "保留可选接口");
            Register((_, _) => "");
            Require(!string.IsNullOrEmpty(Check()), "仅 null 放行");
            Register((who, target) => who == 7 && target == "东" ? "需要突破" : null);
            Require(Check() == "需要突破", "传递角色、目标和拒绝原因");
            Register((_, _) => null);
            Require(Check() == null && Check(legacy: (_, _) => "旧门槛") == "旧门槛", "取两项检查交集");
            Register(null);
            Require(Check() != null, "卸载后不可缓存放行");
        }
        finally { domain.SetData(key, saved); }
    }

    private static void Edges()
    {
        foreach (bool east in new[] { false, true })
        {
            bool Hold(int tiles, bool pushing) =>
                AdmissionPolicy.HoldEdge(east, 100, east ? 1580 - 16 * tiles : 1600 + 16 * tiles, 20, pushing);
            Require(Hold(0, false) && Hold(0, true), "持续接触不能刷屏");
            Require(Hold(5, true) && !Hold(5, false), "内退后松键才恢复触发");
            Require(!Hold(16, true), "主动离开边界可再次触发");
        }
    }
}
