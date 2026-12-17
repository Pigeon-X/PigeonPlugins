using System.Collections.Immutable;
using Newtonsoft.Json;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Plugins;

namespace SeamWorldGen;

[PluginMetadata("SeamWorldGen", "0.1.0", "Pigeon-X", "三张 8400×2400 接缝世界计划器：A 外海 / C 外海+地中海；默认名 泰拉大陆（西/中/东）。")]
public sealed class SeamWorldGenPlugin : BasePlugin
{
    private IPluginConfigHandle<SeamWorldGenConfig>? _config;
    private SeamWorldGenConfig _settings = new();
    private Command? _command;
    private bool _running;

    public override async Task InitializeAsync(IPluginConfigRegistrar registrar,
        ImmutableArray<PluginInitInfo> prior, CancellationToken cancellationToken = default)
    {
        foreach (var item in prior)
            if (item.Plugin.Name == "TShock")
                await item.InitializationTask.ConfigureAwait(false);

        _config = registrar.CreateConfigRegistration<SeamWorldGenConfig>("SeamWorldGen.json", ConfigFormat.NewtonsoftJson)
            .WithDefault(static () => new())
            .OnDeserializationFailure(DeserializationFailureHandling.ReturnNewInstance, false)
            .TriggerReloadOnExternalChange(false)
            .Complete();
        Apply(await _config.RequestAsync(cancellationToken: cancellationToken).ConfigureAwait(false) ?? new());

        _command = new Command("seamworldgen.admin", OnCommand, "接缝世界", "seamworldgen")
        {
            AllowServer = true,
            DoLog = false
        };
        Commands.ChatCommands.Add(_command);
        _running = true;
        UnifierApi.Logger.Info($"[SeamWorldGen] 0.1.0 已加载；默认世界：{_settings.Names.West} / {_settings.Names.Middle} / {_settings.Names.East}；配置：{_config.FilePath}");
    }

    public override Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        _running = false;
        if (_command is not null)
        {
            Commands.ChatCommands.Remove(_command);
            _command = null;
        }
        _config = null;
        return Task.CompletedTask;
    }

    private void OnCommand(CommandArgs args)
    {
        if (!_running) { args.Player?.SendErrorMessage("SeamWorldGen 未运行。"); return; }
        var p = args.Parameters;
        string sub = p.Count == 0 ? "帮助" : p[0].ToLowerInvariant();
        switch (sub)
        {
            case "名称": case "names":
                args.Player?.SendInfoMessage($"西：{_settings.Names.West}");
                args.Player?.SendInfoMessage($"中：{_settings.Names.Middle}");
                args.Player?.SendInfoMessage($"东：{_settings.Names.East}");
                return;
            case "计划": case "plan":
                if (p.Count < 2 || (p[1].ToUpperInvariant() is not ("A" or "C")))
                { args.Player?.SendErrorMessage("用法：/接缝世界 计划 A|C"); return; }
                try
                {
                    var plan = SeamPlanBuilder.Build(_settings, p[1]);
                    string dir = Path.Combine(TShock.SavePath, "SeamWorldGen");
                    Directory.CreateDirectory(dir);
                    string file = Path.Combine(dir, $"plan-{plan.Layout}.json");
                    File.WriteAllText(file, JsonConvert.SerializeObject(plan, Formatting.Indented));
                    args.Player?.SendInfoMessage($"已生成 {plan.Layout} 方案计划：{file}");
                }
                catch (Exception ex)
                {
                    args.Player?.SendErrorMessage("生成计划失败：" + ex.Message);
                }
                return;
            case "重载": case "reload":
                if (_config is null) { args.Player?.SendInfoMessage("配置句柄尚未就绪。"); return; }
                try
                {
                    var cfg = _config.Request(reloadFromIO: true);
                    if (Apply(cfg)) args.Player?.SendInfoMessage("SeamWorldGen 配置已重新加载。");
                    else args.Player?.SendInfoMessage("配置无效，已保留上次有效配置；详情见服务端日志。");
                }
                catch (Exception ex)
                {
                    UnifierApi.Logger.Warning("[SeamWorldGen] 手动重载失败：" + ex.Message);
                    args.Player?.SendErrorMessage("重载失败，已保留旧配置：" + ex.Message);
                }
                return;
            default:
                args.Player?.SendInfoMessage("/接缝世界 名称：查看默认三张世界名");
                args.Player?.SendInfoMessage("/接缝世界 计划 A|C：生成 8400×2400 接缝布局计划");
                args.Player?.SendInfoMessage("/接缝世界 重载：手动重读配置；权限：" + "seamworldgen.admin");
                return;
        }
    }

    private bool Apply(SeamWorldGenConfig config)
    {
        try
        {
            SeamPlanBuilder.Build(config, "A");
            SeamPlanBuilder.Build(config, "C");
            _settings = config;
            return true;
        }
        catch (ArgumentException ex)
        {
            UnifierApi.Logger.Warning("[SeamWorldGen] 配置无效，保留上次有效设置：" + ex.Message);
            return false;
        }
    }
}
