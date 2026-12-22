using Microsoft.Xna.Framework;
using On.OTAPI;
using System.Collections.Immutable;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Terraria;
using TerrariaApi.Server;
using TShockAPI;
using TShockAPI.Hooks;
using UnifierTSL.Commanding;
using UnifierTSL.Commanding.Composition;
using UnifierTSL.Commanding.Endpoints;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.PluginService;
using UnifierTSL.Plugins;
using UnifierTSL.Surface.Hosting;

[assembly: System.Reflection.AssemblyVersion("2026.12.22.1")]

namespace UserCheck;

[ApiVersion(2, 1)]
[PluginMetadata("HelpPlus", "2026.12.22.1", "Cai, 羽学", "更好的Help / UTSL 指令目录")]
public partial class HelpPlus : TerrariaPlugin
{
    private readonly Command _command = new(Help, "帮助", "helpplus", "?") { HelpText = "按权限查看完整指令目录" };

    // UTSL 的插件发现器要求公开无参构造函数；宿主用 Activator.CreateInstance(type) 创建实例。
    public HelpPlus()
        : base(null!)
    {
    }

    public HelpPlus(Main game)
        : base(game)
    {
    }

    public override string Author => "Cai, 羽学";
    public override string Description => GetString("更好的Help");
    public override string Name => System.Reflection.Assembly.GetExecutingAssembly().GetName().Name!;
    public override Version Version => new(2026, 12, 22, 1);

    private static string GetString(string text) => text;
    private static string GetString(string text, params object[] args) => string.Format(text, args);
    private static CommandExecutor ToExecutor(TSPlayer player) => new(player?.GetCurrentServer(), (byte)(player?.Index ?? 0));

    public override void Initialize()
    {
        Config.Read();
        Attach();
    }

    private int attached;
    private void Attach()
    {
        if (Interlocked.Exchange(ref attached, 1) != 0) return;
        Volatile.Write(ref _checked, 0);
        GeneralHooks.ReloadEvent += GeneralHooks_ReloadEvent;
        PublishHelpCommand(true);
        UnifierTSL.UnifierApi.EventHub.Chat.MessageEvent.Register(OnHelpMessage, HandlerPriority.Higher);
        TShock.Log.Info("[HelpPlus] UTSL 2026.12.22.1 统一指令目录已启用（legacy + declarative + endpoint）");

        UnifierTSL.UnifierApi.EventHub.Game.PostUpdate.Register(FirstUpdate, HandlerPriority.Lowest);
        UnifierTSL.UnifierApi.EventHub.Game.IdleUpdate.Register(FirstUpdate, HandlerPriority.Lowest);
    }

    private int _checked;
    private void FirstUpdate(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
    {
        if (Interlocked.Exchange(ref _checked, 1) != 0) return;
        UnifierTSL.UnifierApi.EventHub.Game.PostUpdate.UnRegister(FirstUpdate);
        UnifierTSL.UnifierApi.EventHub.Game.IdleUpdate.UnRegister(FirstUpdate);
        SelfCheck();
    }

    private static void SelfCheck()
    {
        try
        {
            var spy = new CapturingPlayer();
            var lines = RenderCommandListLines(spy, 1, out var pages, out var total, out var invalidPage);

            TShock.Log.Info($"[HelpPlus] 自检: 可用指令根 {total} 个，共 {pages} 页，第 1 页 {lines.Count} 行，非法页码={invalidPage}。");

            foreach (var line in lines)
            {
                if (line.Length > 0)
                {
                    spy.SendMessage(line, 255, 244, 150);
                }
            }

            var messages = spy.Messages;
            var withNewline = messages.Count(m => m.Contains('\n') || m.Contains('\r'));
            TShock.Log.Info($"[HelpPlus] 自检: 玩家侧实际发出 {messages.Count} 条聊天消息，其中含换行的 {withNewline} 条（必须为 0）。");
        }
        catch (Exception ex)
        {
            TShock.Log.Error($"[HelpPlus] 自检异常: {ex}");
        }
    }

    private sealed class CapturingPlayer : TSPlayer
    {
        public List<string> Messages { get; } = new();

        public CapturingPlayer() : base(0) { }

        public override void SendMessage(string msg, byte red, byte green, byte blue)
        {
            Messages.Add(msg);
        }

        public override void SendMessage(string msg, Microsoft.Xna.Framework.Color color)
        {
            Messages.Add(msg);
        }
    }

    private sealed class HelpEntry
    {
        public string Name = string.Empty;
        public List<string> Names = new();
        public List<string> Permissions = new();
        public string HelpText = string.Empty;
        public string[]? HelpDesc;
        public string Summary = string.Empty;
        public string Source = string.Empty;
        public bool IsLegacy;
        public bool AllowServer = true;
        public bool DoLog = true;
        public Command? LegacyCommand;
        public CommandRootDefinition? Root;
        public List<string> EndpointTargets = new();

        public bool Matches(string name)
        {
            return Names.Any(candidate => candidate.Equals(name, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// 渲染某一页命令列表。数据源不是 ChatCommands，而是 TShock 的已注册命令
    /// 与 UTSL CommandSystem 目录合并后的统一视图。
    /// </summary>
    private static List<string> RenderCommandListLines(TSPlayer? player, int page, out int pages, out int total, out bool invalidPage)
    {
        return RenderCommandListLinesCore(
            player,
            page,
            Config.Settings.PageSize,
            Config.Settings.WithSize,
            Config.Settings.OrderByLetter,
            Config.Settings.DisPlayShort,
            Config.Settings.ShortCommands,
            TShock.Config.GlobalSettings.CommandSpecifier,
            out pages,
            out total,
            out invalidPage);
    }

    // 独立渲染核心：测试夹具可以显式注入配置，不依赖宿主静态初始化。
    private static List<string> RenderCommandListLinesCore(
        TSPlayer? player,
        int page,
        int pageSize,
        int withSize,
        bool orderByLetter,
        bool displayShort,
        Dictionary<string, string> shortCommands,
        string specifier,
        out int pages,
        out int total,
        out bool invalidPage)
    {
        var isConsole = player == null || player.Index < 0;
        var executor = player != null ? ToExecutor(player) : new CommandExecutor(null, byte.MaxValue);
        var entries = BuildCommandEntries(executor, !isConsole);
        return RenderCommandListLinesFromEntries(
            entries,
            isConsole,
            page,
            pageSize,
            withSize,
            orderByLetter,
            displayShort,
            shortCommands,
            specifier,
            out pages,
            out total,
            out invalidPage);
    }

    private static List<string> RenderCommandListLinesFromEntries(
        List<HelpEntry> entries,
        bool isConsole,
        int page,
        int pageSize,
        int withSize,
        bool orderByLetter,
        bool displayShort,
        Dictionary<string, string> shortCommands,
        string specifier,
        out int pages,
        out int total,
        out bool invalidPage)
    {
        if (orderByLetter)
        {
            entries = entries.OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        total = entries.Count;
        invalidPage = false;

        if (page < 1)
        {
            invalidPage = true;
            pages = 1;
            return new List<string>();
        }

        var rendered = entries
            .Select(entry =>
            {
                var shortText = GetShort(entry, displayShort, shortCommands);
                return $"[c/4CB5DE:{specifier}][c/F1D06C:{entry.Name}]" + shortText;
            })
            .ToList();

        // 色码不占显示宽度。按中英文实际字宽和条数折行，防止手机端二次折行。
        int limit = isConsole ? Math.Max(40, withSize) : Math.Clamp(withSize, 20, 46);
        var allLines = new List<string>();
        int width = 0, count = 0;
        var current = new StringBuilder();
        foreach (var command in rendered)
        {
            int size = StripTags(command).Sum(c => c < 128 ? 1 : 2);
            if (count > 0 && (width + 2 + size > limit || (!isConsole && count >= 3)))
            {
                allLines.Add(current.ToString());
                current.Clear();
                width = count = 0;
            }
            if (count++ != 0) { current.Append("  "); width += 2; }
            current.Append(command);
            width += size;
        }
        if (count > 0) allLines.Add(current.ToString());

        var configuredPageSize = Math.Max(1, pageSize);
        var linesPerPage = isConsole ? configuredPageSize : Math.Min(8, configuredPageSize);
        var linePages = Math.Max(1, (int)Math.Ceiling(allLines.Count / (double)linesPerPage));
        pages = linePages;

        if (page > linePages)
        {
            invalidPage = true;
            return new List<string>();
        }

        var take = Math.Min(linesPerPage, Math.Max(0, allLines.Count - ((page - 1) * linesPerPage)));
        var lineStart = (page - 1) * linesPerPage;

        var result = new List<string>
        {
            isConsole ? $"命令列表 ({page}/{linePages})" : $"[c/59E5CD:全部指令] [c/8ACBFF:{page}/{linePages}] [c/9BB8D0:共{total}项]",
        };

        result.AddRange(allLines.Skip(lineStart).Take(take));

        if (page < linePages)
        {
            result.Add(GetString($"[c/68A7E8:{specifier}帮助 {page + 1}] 下一页"));
        }

        if (entries.Count == 0)
        {
            result.Add(GetString("[c/FE727D:没有可显示的命令。]"));
        }

        return result;
    }

    private static void GeneralHooks_ReloadEvent(ReloadEventArgs e)
    {
        Config.Read();
        e.Player.SendSuccessMessage(GetString("[HelpPlus]插件配置已重载！"));
    }

    // UTSL 已将原生 Help 和 Say 还原为指令文本。只处理玩家帮助，其他命令仍由原分发器执行。
    private void OnHelpMessage(ref ReadonlyEventArgs<MessageEvent> args)
    {
        if (args.Handled || !args.Content.Sender.IsClient) return;
        string text = args.Content.Text.Trim();
        string prefix = text.StartsWith(Commands.Specifier, StringComparison.Ordinal) ? Commands.Specifier :
            text.StartsWith(Commands.SilentSpecifier, StringComparison.Ordinal) ? Commands.SilentSpecifier : "";
        if (prefix.Length == 0 || text.Length <= prefix.Length || text.Length > 250) return;
        var body = text[prefix.Length..];
        int end = body.IndexOfAny([' ', '\t']);
        string root = (end < 0 ? body : body[..end]).ToLowerInvariant();
        // 其他别名仍走已注册命令的正常权限检查和分发。
        if (root != "help") return;
        var player = TShock.Players[args.Content.Sender.UserId];
        if (player == null || !player.FinishedHandshake || player.IsDisabledPendingTrashRemoval ||
            player.GetCurrentServer() != args.Content.Sender.SourceServer) return;
        args.Handled = true;
        args.StopPropagation = true;
        try
        {
            var values = body.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Skip(1).ToList();
            var request = new CommandArgs(body, ToExecutor(player), values);
            if (values.Count == 0 || int.TryParse(values[0], out _))
            {
                if (values.Count > 1 || values.Count == 1 && values[0] != "1")
                {
                    SendWarning(request, "常用指令只有一页。输入 /帮助 查看完整目录。");
                    return;
                }
                var entries = BuildCommandEntries(request.Executor, true);
                foreach (var line in QuickLines(entries, Commands.Specifier))
                    player.SendMessage(line, 255, 244, 150);
                return;
            }
            Help(request);
        }
        catch (Exception ex)
        {
            TShock.Log.Error("[HelpPlus] 帮助渲染失败 " + ex.GetType().Name);
            player.SendErrorMessage("帮助暂不可用，请联系管理员。");
        }
    }

    private static readonly (string Group, string[] Names)[] QuickGroups =
    [
        ("常用", ["help", "bear", "motd"]),
        ("在线", ["名单", "playing"]),
        ("跨服", ["go", "warp"]),
        ("传送", ["tpa", "tpahere"]),
        ("回应", ["接受tp", "拒绝tp"]),
        ("服务", ["进度", "验证"])
    ];

    private static IEnumerable<string> QuickLines(List<HelpEntry> entries, string specifier)
    {
        yield return "[c/59E5CD:常用指令] [c/9BB8D0:· 按本服权限显示]";
        foreach (var group in QuickGroups)
        {
            var names = group.Names.Where(name => entries.Any(e => e.Matches(name)))
                .Select(name => $"[c/FFDB83:{specifier}{name}]").ToArray();
            if (names.Length > 0)
                yield return $"[c/8ACBFF:{group.Group}]  " + string.Join("  ", names);
        }
        yield return $"[c/59E5CD:{specifier}帮助] 完整目录  [c/FFDB83:{specifier}help 指令名] 用法";
    }

    private static void Help(CommandArgs args)
    {
        var specifier = TShock.Config.GlobalSettings.CommandSpecifier;
        if (string.IsNullOrEmpty(specifier)) specifier = "/";

        if (args.Parameters.Count == 0 || int.TryParse(args.Parameters[0], out _))
        {
            if (args.Parameters.Count > 1)
            {
                SendError(args, GetString("无效用法。正确用法: {0}help <命令/页码>", specifier));
                return;
            }

            var page = 1;
            if (args.Parameters.Count == 1 && !int.TryParse(args.Parameters[0], out page))
            {
                SendError(args, GetString("页码必须是正整数。"));
                return;
            }

            if (page < 1)
            {
                SendError(args, GetString("页码必须是正整数。"));
                return;
            }

            var lines = RenderCommandListLines(args.Player, page, out var pages, out var total, out var invalidPage);
            if (invalidPage)
            {
                SendError(args, GetString("页码超出范围。当前共 {0} 页。", pages));
                return;
            }

            if (lines.Count == 0)
            {
                SendError(args, GetString("/help 没有可显示的内容"));
                return;
            }

            if (args.Player == null || args.Player.Index < 0)
            {
                foreach (var line in lines)
                {
                    SendNonPlayer(args, line, MessageKind.Info);
                }
            }
            else
            {
                foreach (var line in lines)
                {
                    if (line.Length > 0)
                    {
                        args.Player.SendMessage(line, 255, 244, 150);
                    }
                }
            }

            if (Config.Settings.DebugLog)
            {
                try
                {
                    TShock.Log.Info($"[HelpPlus] /help 调用：玩家={args.Player?.Name ?? "(console)"} 参数={args.Parameters.Count} 请求页={page} 可用根={total} 总页={pages}");
                }
                catch { }
            }
            return;
        }

        var executor = args.Player != null ? ToExecutor(args.Player) : args.Executor;
        var playerView = args.Player != null && args.Player.Index >= 0;
        var entries = BuildCommandEntries(executor, playerView);
        var commandName = NormalizeCommandName(args.Parameters[0], specifier);
        var entry = entries.FirstOrDefault(candidate => candidate.Matches(commandName));

        if (entry == null)
        {
            SendError(args, GetString("指令不存在。"));
            return;
        }

        if (!IsEntryAvailable(entry, executor, playerView))
        {
            SendError(args, GetString("你没有权限查询此指令，或该指令不支持当前执行端。"));
            return;
        }

        var subPath = args.Parameters.Skip(1).Select(NormalizeToken).Where(token => token.Length > 0).ToArray();
        ShowCommandDetails(args, entry, subPath, specifier, playerView);
    }

    private static void ShowCommandDetails(CommandArgs args, HelpEntry entry, string[] subPath, string specifier, bool playerView)
    {
        SendInfo(args, GetString("{0}{1} 的帮助:", specifier, entry.Name));
        if (!string.IsNullOrWhiteSpace(entry.Summary))
        {
            SendInfo(args, entry.Summary);
        }

        if (entry.IsLegacy)
        {
            if (entry.HelpDesc is { Length: > 0 })
            {
                foreach (var line in entry.HelpDesc.Distinct().Where(line => line != entry.Summary))
                {
                    SendInfo(args, line);
                }
            }
            else if (entry.HelpText != entry.Summary && !string.IsNullOrWhiteSpace(entry.HelpText))
            {
                SendInfo(args, entry.HelpText);
            }
        }
        else
        {
            var actions = GetVisibleActions(entry, playerView).ToList();
            if (subPath.Length == 0)
            {
                if (entry.Root != null && entry.Root.Actions.Length > 0)
                {
                    foreach (var action in actions)
                    {
                        var actionPath = FormatActionPath(entry.Name, action.PathSegments);
                        var summary = string.IsNullOrWhiteSpace(action.Summary) ? GetString("(无说明)") : action.Summary;
                        SendInfo(args, GetString("  {0}{1} - {2}", specifier, actionPath, summary));
                    }
                }
                else if (entry.HelpText != entry.Summary && !string.IsNullOrWhiteSpace(entry.HelpText))
                {
                    SendInfo(args, entry.HelpText);
                }
            }
            else
            {
                var action = FindAction(actions, subPath);
                if (action == null)
                {
                    SendError(args, GetString("子指令不存在。"));
                    return;
                }

                ShowActionDetails(args, entry, action, specifier);
                return;
            }
        }

        if (entry.Names.Count > 1)
        {
            SendInfo(args, GetString("别名: [c/00ffff:{0}]", string.Join(",", entry.Names.Where(name => !name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase)))));
        }

        SendInfo(args, GetString("权限: {0}", FormatPermissions(entry.Permissions)));
        SendInfo(args, GetString("来源插件: [c/8500ff:{0}]", string.IsNullOrWhiteSpace(entry.Source) ? "?" : entry.Source));

        if (!entry.AllowServer && playerView)
        {
            SendInfo(args, GetString("*此指令只能在游戏内执行"));
        }
        if (!entry.DoLog)
        {
            SendInfo(args, GetString("*此指令不记录命令参数"));
        }
        SendInfo(args, GetString("*本插件只查询主命令和已公开的 UTSL 子指令说明。"));
    }

    private static void ShowActionDetails(CommandArgs args, HelpEntry entry, CommandActionDefinition action, string specifier)
    {
        SendInfo(args, GetString("用法: [c/00ffff:{0}]", BuildActionUsage(entry.Name, action, specifier)));
        if (!string.IsNullOrWhiteSpace(action.Summary))
        {
            SendInfo(args, action.Summary);
        }

        if (action.Parameters.Length > 0)
        {
            SendInfo(args, GetString("参数:"));
            foreach (var parameter in action.Parameters)
            {
                var optional = parameter.Optional ? GetString("可选") : GetString("必填");
                var suffix = parameter.Variadic || parameter.ConsumesRemainingTokens ? GetString("（可接收剩余文本）") : string.Empty;
                SendInfo(args, GetString("  {0} [{1}]{2}", parameter.Name, optional, suffix));
            }
        }

        if (action.FlagsParameter != null)
        {
            SendInfo(args, GetString("选项: {0}", action.FlagsParameter.Name));
        }

        if (entry.Names.Count > 1)
        {
            SendInfo(args, GetString("根别名: [c/00ffff:{0}]", string.Join(",", entry.Names.Where(name => !name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase)))));
        }
        SendInfo(args, GetString("来源插件: [c/8500ff:{0}]", string.IsNullOrWhiteSpace(entry.Source) ? "?" : entry.Source));
    }

    private static List<HelpEntry> BuildCommandEntries(CommandExecutor executor, bool playerView)
    {
        return BuildCommandEntriesCore(
            command => command.CanRun(executor),
            permission => executor.HasPermission(permission),
            playerView);
    }

    private static List<HelpEntry> BuildCommandEntriesCore(
        Func<Command, bool> canRun,
        Func<string, bool> hasPermission,
        bool playerView)
    {
        var result = new List<HelpEntry>();
        var legacy = SafeGetLegacyCommands();
        foreach (var command in legacy)
        {
            result.Add(CreateLegacyEntry(command));
        }

        var registered = SafeGetRegisteredCommands();
        var catalog = SafeGetCatalog();
        var endpoints = SafeGetEndpointCatalog();

        foreach (var command in registered)
        {
            if (legacy.Any(legacyCommand => ReferenceEquals(legacyCommand, command)))
            {
                continue;
            }

            var root = FindRoot(command, catalog);
            var entry = CreateDeclarativeEntry(command, root, endpoints);
            if (!result.Any(existing => existing.Names.Any(name => entry.Matches(name))))
            {
                result.Add(entry);
            }
        }

        // 原始 UTSL 根没有 TShock 的授权元数据，只用于补充已注册命令的说明。
        return result.Where(entry => IsEntryAvailable(entry, canRun, hasPermission, playerView))
            .Where(entry => !playerView || !entry.Matches("aurarchitect") && !entry.Matches("aurconfirm"))
            .DistinctBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static HelpEntry CreateLegacyEntry(Command command)
    {
        var names = command.Names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new HelpEntry
        {
            Name = command.Name,
            Names = names,
            Permissions = command.Permissions?.ToList() ?? new List<string>(),
            HelpText = command.HelpText ?? string.Empty,
            HelpDesc = command.HelpDesc,
            Summary = command.HelpText ?? string.Empty,
            Source = command.CommandDelegate?.Method?.DeclaringType?.Assembly?.GetName()?.Name ?? "?",
            IsLegacy = true,
            AllowServer = command.AllowServer,
            DoLog = command.DoLog,
            LegacyCommand = command,
        };
    }

    private static HelpEntry CreateDeclarativeEntry(Command command, CommandRootDefinition? root, CommandEndpointCatalog endpoints)
    {
        var names = command.Names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new HelpEntry
        {
            Name = command.Name,
            Names = names,
            Permissions = command.Permissions?.ToList() ?? new List<string>(),
            HelpText = command.HelpText ?? string.Empty,
            HelpDesc = command.HelpDesc,
            Summary = root?.Summary ?? command.HelpText ?? string.Empty,
            Source = root?.SourceName ?? command.CommandDelegate?.Method?.DeclaringType?.Assembly?.GetName()?.Name ?? "?",
            IsLegacy = false,
            AllowServer = command.AllowServer,
            DoLog = command.DoLog,
            Root = root,
            EndpointTargets = GetEndpointTargets(root, endpoints),
        };
    }

    private static CommandRootDefinition? FindRoot(Command command, CommandCatalog catalog)
    {
        return catalog.Roots.FirstOrDefault(root =>
            command.Names.Any(name => root.RootName.Equals(name, StringComparison.OrdinalIgnoreCase)
                || root.Aliases.Any(alias => alias.Equals(name, StringComparison.OrdinalIgnoreCase))));
    }

    private static List<string> GetEndpointTargets(CommandRootDefinition? root, CommandEndpointCatalog endpoints)
    {
        var targets = new List<string>();
        if (root == null)
        {
            return targets;
        }

        foreach (var binding in endpoints.Roots.Where(binding => SameRoot(binding.Root, root)))
        {
            foreach (var action in binding.Actions)
            {
                foreach (var target in action.Availability.AllowedTargets)
                {
                    if (!string.IsNullOrWhiteSpace(target.Value) && !targets.Contains(target.Value, StringComparer.OrdinalIgnoreCase))
                    {
                        targets.Add(target.Value);
                    }
                }
            }
        }

        return targets;
    }

    private static bool SameRoot(CommandRootDefinition left, CommandRootDefinition right)
    {
        return ReferenceEquals(left, right)
            || (left.RootName.Equals(right.RootName, StringComparison.OrdinalIgnoreCase)
                && left.SourceName.Equals(right.SourceName, StringComparison.OrdinalIgnoreCase)
                && left.ControllerType == right.ControllerType);
    }

    private static bool IsEntryAvailable(HelpEntry entry, CommandExecutor executor, bool playerView)
    {
        return IsEntryAvailable(
            entry,
            command => command.CanRun(executor),
            permission => executor.HasPermission(permission),
            playerView);
    }

    private static bool IsEntryAvailable(
        HelpEntry entry,
        Func<Command, bool> canRun,
        Func<string, bool> hasPermission,
        bool playerView)
    {
        if (entry.IsLegacy)
        {
            if (entry.LegacyCommand == null || !canRun(entry.LegacyCommand))
            {
                return false;
            }
            return playerView || entry.LegacyCommand.AllowServer;
        }

        if ((!playerView && !entry.AllowServer) || (entry.Permissions.Count > 0 && !entry.Permissions.Any(hasPermission)))
        {
            return false;
        }

        if (entry.EndpointTargets.Count > 0)
        {
            var target = playerView ? "player" : "server-console";
            if (!entry.EndpointTargets.Contains(target, StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static List<CommandActionDefinition> GetVisibleActions(HelpEntry entry, bool playerView)
    {
        if (entry.Root == null)
        {
            return new List<CommandActionDefinition>();
        }

        var endpoints = SafeGetEndpointCatalog();
        var target = playerView ? "player" : "server-console";
        var bindings = endpoints.Roots
            .Where(binding => SameRoot(binding.Root, entry.Root))
            .SelectMany(binding => binding.Actions)
            .Where(binding => binding.Availability.AllowedTargets.Any(allowed => allowed.Value.Equals(target, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (bindings.Count == 0)
        {
            return entry.Root.Actions.ToList();
        }

        return entry.Root.Actions
            .Where(action => bindings.Any(binding => binding.Action.Method == action.Method))
            .ToList();
    }

    private static CommandActionDefinition? FindAction(IEnumerable<CommandActionDefinition> actions, string[] subPath)
    {
        return actions.FirstOrDefault(action =>
        {
            if (action.PathSegments.SequenceEqual(subPath, StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }

            return action.PathAliases.Any(alias => alias.SequenceEqual(subPath, StringComparer.OrdinalIgnoreCase));
        });
    }

    private static string BuildActionUsage(string rootName, CommandActionDefinition action, string specifier)
    {
        var parts = new List<string> { specifier + rootName };
        parts.AddRange(action.PathSegments);
        foreach (var parameter in action.Parameters)
        {
            var name = parameter.Optional ? $"[{parameter.Name}]" : $"<{parameter.Name}>";
            if (parameter.Variadic || parameter.ConsumesRemainingTokens)
            {
                name += "...";
            }
            parts.Add(name);
        }
        if (action.FlagsParameter != null)
        {
            parts.Add($"[{action.FlagsParameter.Name}]");
        }
        return string.Join(" ", parts);
    }

    private static string FormatActionPath(string rootName, ImmutableArray<string> pathSegments)
    {
        return string.Join(" ", new[] { rootName }.Concat(pathSegments));
    }

    private static string FormatPermissions(List<string> permissions)
    {
        var effective = permissions.Where(permission => !string.IsNullOrWhiteSpace(permission)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return effective.Count == 0
            ? GetString("[c/c2ff39:无权限限制]")
            : "[c/bf0705:" + string.Join(",", effective) + "]";
    }

    private static string NormalizeCommandName(string value, string specifier)
    {
        var name = value.Trim();
        if (name.StartsWith(specifier))
        {
            name = name[specifier.Length..];
        }
        if (name.StartsWith("/"))
        {
            name = name[1..];
        }
        return name.Trim();
    }

    private static string NormalizeToken(string value) => value.Trim();

    private static List<Command> SafeGetLegacyCommands()
    {
        try
        {
            return Commands.GetRegisteredLegacyCommands().ToList();
        }
        catch (Exception ex)
        {
            try { TShock.Log.Error("[HelpPlus] legacy catalog failed: " + ex); } catch { }
            return new List<Command>();
        }
    }

    private static List<Command> SafeGetRegisteredCommands()
    {
        try
        {
            return Commands.GetRegisteredCommands().ToList();
        }
        catch (Exception ex)
        {
            try { TShock.Log.Error("[HelpPlus] registered catalog failed: " + ex); } catch { }
            return new List<Command>();
        }
    }

    private static CommandCatalog SafeGetCatalog()
    {
        try
        {
            return CommandSystem.GetCatalog();
        }
        catch (Exception ex)
        {
            try { TShock.Log.Error("[HelpPlus] UTSL catalog failed: " + ex); } catch { }
            return new CommandCatalog();
        }
    }

    private static CommandEndpointCatalog SafeGetEndpointCatalog()
    {
        try
        {
            return CommandSystem.GetEndpointCatalog();
        }
        catch (Exception ex)
        {
            try { TShock.Log.Error("[HelpPlus] UTSL endpoint catalog failed: " + ex); } catch { }
            return new CommandEndpointCatalog();
        }
    }

    private enum MessageKind
    {
        Info,
        Warning,
        Error,
        Success,
    }

    private static void SendInfo(CommandArgs args, string message) => Send(args, message, MessageKind.Info);
    private static void SendWarning(CommandArgs args, string message) => Send(args, message, MessageKind.Warning);
    private static void SendError(CommandArgs args, string message) => Send(args, message, MessageKind.Error);
    private static void SendSuccess(CommandArgs args, string message) => Send(args, message, MessageKind.Success);

    private static void Send(CommandArgs args, string message, MessageKind kind)
    {
        if (string.IsNullOrEmpty(message))
        {
            return;
        }

        if (args.Player != null && args.Player.Index >= 0)
        {
            switch (kind)
            {
                case MessageKind.Warning:
                    args.Player.SendWarningMessage(message);
                    break;
                case MessageKind.Error:
                    args.Player.SendErrorMessage(message);
                    break;
                case MessageKind.Success:
                    args.Player.SendSuccessMessage(message);
                    break;
                default:
                    args.Player.SendInfoMessage(message);
                    break;
            }
            return;
        }

        SendNonPlayer(args, message, kind);
    }

    private static void SendNonPlayer(CommandArgs args, string message, MessageKind kind)
    {
        var color = kind switch
        {
            MessageKind.Warning => new Color(255, 204, 0),
            MessageKind.Error => new Color(255, 0, 0),
            MessageKind.Success => new Color(0, 255, 0),
            _ => new Color(255, 244, 150),
        };

        if (args.Executor.IsRest)
        {
            args.Executor.SendMessage(StripTags(message), color);
        }
        else
        {
            string ansi = ToAnsiColor(message) + Environment.NewLine;
            if (args.Executor.SourceServer is { } server)
            {
                server.Console.WriteAnsi(ansi);
            }
            else
            {
                Console.WriteAnsi(ansi);
            }
        }
    }

    private static string StripTags(string text)
    {
        var converted = System.Text.RegularExpressions.Regex.Replace(
            text.Replace("\r", string.Empty).Replace("\n", " "),
            @"\[c/[0-9A-Fa-f]{6}:([^\]]*)\]",
            "$1");
        return System.Text.RegularExpressions.Regex.Replace(converted, @"\[[a-zA-Z]+:[^\]]*\]", "");
    }

    private static string ToAnsiColor(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        const string AnsiReset = "\u001b[0m";
        var converted = System.Text.RegularExpressions.Regex.Replace(
            text.Replace("\r", string.Empty).Replace("\n", " "),
            @"\[c/([0-9A-Fa-f]{6}):([^\]]*)\]",
            match => AnsiColor(match.Groups[1].Value) + match.Groups[2].Value + AnsiReset);

        converted = System.Text.RegularExpressions.Regex.Replace(converted, @"\[[a-zA-Z]+:[^\]]*\]", "");
        return converted + AnsiReset;
    }

    private static string AnsiColor(string hex)
    {
        switch (hex.ToUpperInvariant())
        {
            case "4CB5DE":
            case "00FFFF":
                return "\u001b[96m";
            case "F1D06C":
                return "\u001b[93m";
            case "508DC8":
            case "68A7E8":
                return "\u001b[94m";
            case "FE727D":
            case "EC6AC9":
            case "8500FF":
                return "\u001b[95m";
            case "C2FF39":
            case "66FF94":
            case "00FF00":
                return "\u001b[92m";
            case "BF0705":
            case "FF0000":
                return "\u001b[91m";
            case "FFD700":
            case "FFCC00":
                return "\u001b[93m";
            default:
            {
                var r = Convert.ToInt32(hex.Substring(0, 2), 16);
                var g = Convert.ToInt32(hex.Substring(2, 2), 16);
                var b = Convert.ToInt32(hex.Substring(4, 2), 16);
                if (r > 170 && g > 170 && b < 120) return "\u001b[93m";
                if (g >= r && g >= b) return "\u001b[92m";
                if (b >= r && b >= g) return "\u001b[94m";
                if (r >= g && r >= b) return "\u001b[91m";
                return "\u001b[97m";
            }
        }
    }

    private static string GetShort(HelpEntry entry, bool displayShort, Dictionary<string, string> shortCommands)
    {
        if (!displayShort)
        {
            return "";
        }

        if (shortCommands == null || !shortCommands.TryGetValue(entry.Name, out var value) || string.IsNullOrWhiteSpace(value))
        {
            value = !string.IsNullOrWhiteSpace(entry.Summary) ? entry.Summary : entry.HelpText;
        }

        value = StripTags(value ?? "").Replace('[', '（').Replace(']', '）').Trim();
        if (value.Equals("No help available.", StringComparison.OrdinalIgnoreCase)) return "";
        if (value.Length == 0)
        {
            return "";
        }
        if (value.Length > 18)
        {
            value = value[..(char.IsHighSurrogate(value[17]) ? 17 : 18)] + "…";
        }

        return $"[c/508DC8:（{value}）]";
    }

    // Readers can be enumerating the previous command list in another world.
    private void PublishHelpCommand(bool add)
    {
        while (true)
        {
            var old = Volatile.Read(ref Commands.ChatCommands);
            var updated = old.Where(command => !ReferenceEquals(command, _command)).ToList();
            if (add) updated.Add(_command);
            if (ReferenceEquals(Interlocked.CompareExchange(ref Commands.ChatCommands, updated, old), old)) return;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref attached, 0) != 0)
        {
            Interlocked.Exchange(ref _checked, 1);
            UnifierTSL.UnifierApi.EventHub.Game.PostUpdate.UnRegister(FirstUpdate);
            UnifierTSL.UnifierApi.EventHub.Game.IdleUpdate.UnRegister(FirstUpdate);
            PublishHelpCommand(false);
            GeneralHooks.ReloadEvent -= GeneralHooks_ReloadEvent;
            UnifierTSL.UnifierApi.EventHub.Chat.MessageEvent.UnRegister(OnHelpMessage);
        }

        base.Dispose(disposing);
    }
}
