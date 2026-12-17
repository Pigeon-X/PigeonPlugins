using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using TShockAPI;
using Terraria;
using TerrariaApi.Server;
using TrProtocol;
using UnifierTSL.Logging;
using UnifierTSL.Plugins;

namespace AntiCheatingTool;

[PluginMetadata("AntiCheatingTool", "2.1.0.1", "yu", "出生点保护区拓展版")]
public class AntiCheatingToolPlugin : TerrariaPlugin
{
	private const int MaxPlayers = 256;

	private Config _config = new Config();

	private readonly ViolationTracker _summonViolations = new ViolationTracker();

	private readonly ViolationTracker _floodViolations = new ViolationTracker();

	private readonly ZoneTipService _zoneTips = new ZoneTipService();

	private HashSet<int> _projSet = new HashSet<int>();

	private HashSet<int> _npcSet = new HashSet<int>();

	public override string Name => "AntiCheatingTool";

	public override string Author => "yu";

	public override Version Version => new Version(2, 1, 0, 1);

	public override string Description => "出生点保护区拓展版：弹幕/召唤拦截 + 炸弹恢复掉落物 + 防物品洪水 + 多箱保护";

	public Config CurrentConfig => _config;

	public HashSet<int> CurrentProjSet => _projSet;

	public HashSet<int> CurrentNpcSet => _npcSet;

	public ViolationTracker SummonViolations => _summonViolations;

	public ViolationTracker FloodViolations => _floodViolations;

	public AntiCheatingToolPlugin()
		: this(null)
	{
	}

	public AntiCheatingToolPlugin(Main game)
		: base(game)
	{
	}

	public override void Initialize()
	{
		//IL_00c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e8: Expected Obj, but got Unknown
		//IL_00e3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e9: Expected Obj, but got Unknown
		_config = Config.Load();
		RebuildSets();
		ServerApi.Hooks.ServerJoin.Register(this, OnServerJoin);
		ServerApi.Hooks.ServerLeave.Register(this, OnServerLeave);
		ServerApi.Hooks.NetGetData.Register(this, OnNetGetData);
		ServerApi.Hooks.NpcStrike.Register(this, OnNpcStrike);
		ServerApi.Hooks.ProjectileAIUpdate.Register(this, OnProjectileAIUpdate);
		CompatGetDataHandlers.ItemDrop += OnItemDrop;
		List<Command> chatCommands = Commands.ChatCommands;
		Command val = new Command("ac.admin", (CommandDelegate)OnAcCommand, new string[2] { "ac", "anticheat" });
		val.HelpText = "AntiCheatingTool 管理指令";
		val.HelpDesc = new string[7] { "/ac status —— 看三项开关 + 保护区参数", "/ac reload —— 重载配置（中文配置文件改完不用重启）", "/ac toggle nosummon|antiflood|multichest —— 开关对应功能", "/ac zone test —— 看自己是否在保护区内", "/ac zone radius <格> —— 热改地上和地下半径", "/ac zone depth <格> —— 热改地下深度", "/ac zone sky on|off —— 热改「出生点上空是否全保护」" };
		chatCommands.Add(val);
		LogInfo("已加载 v" + Version?.ToString() + "，" + ProtectionZone.Describe(_config));
		LogInfo("配置文件: " + Config.FilePath);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			ServerApi.Hooks.ServerJoin.Deregister(this, OnServerJoin);
			ServerApi.Hooks.ServerLeave.Deregister(this, OnServerLeave);
			ServerApi.Hooks.NetGetData.Deregister(this, OnNetGetData);
			ServerApi.Hooks.NpcStrike.Deregister(this, OnNpcStrike);
			ServerApi.Hooks.ProjectileAIUpdate.Deregister(this, OnProjectileAIUpdate);
			CompatGetDataHandlers.ItemDrop -= OnItemDrop;
		}
	}

	public void Reload()
	{
		_config = Config.Load();
		RebuildSets();
	}

	private void RebuildSets()
	{
		_projSet = new HashSet<int>(_config.NoSummon.Projs ?? Array.Empty<int>());
		_npcSet = new HashSet<int>(_config.NoSummon.SummonNpcs ?? Array.Empty<int>());
	}

	private void OnServerJoin(JoinEventArgs args)
	{
		int who = args.Who;
		if (who >= 0 && who < 256)
		{
			_summonViolations.Reset(who);
			_floodViolations.Reset(who);
			_zoneTips.Reset(who);
		}
	}

	private void OnServerLeave(LeaveEventArgs args)
	{
		int who = args.Who;
		if (who >= 0 && who < 256)
		{
			_summonViolations.Reset(who);
			_floodViolations.Reset(who);
			_zoneTips.Reset(who);
		}
	}

	private void OnNetGetData(GetDataEventArgs args)
	{
		//IL_006d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0074: Invalid comparison between Unknown and I4
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a0: Invalid comparison between Unknown and I4
		//IL_00a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00aa: Invalid comparison between Unknown and I4
		//IL_00e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ef: Invalid comparison between Unknown and I4
		Config config = _config;
		if (args.Msg == null)
		{
			return;
		}
		int whoAmI = args.Msg.whoAmI;
		if (whoAmI < 0 || whoAmI >= TShock.Players.Length)
		{
			return;
		}
		TSPlayer val = TShock.Players[whoAmI];
		if (val == null || string.IsNullOrEmpty(val.Name))
		{
			return;
		}
		if ((int)args.MsgID == 13)
		{
			HandleZoneTip(config, val);
			return;
		}
		if (config.Features.EnableMultiChestProtect && ((int)args.MsgID == 33 || (int)args.MsgID == 31))
		{
			HandleChestProtection(config, args, val);
			if (((HandledEventArgs)args).Handled)
			{
				return;
			}
		}
		if (config.Features.EnableNoSummon && (int)args.MsgID == 61 && ProtectionZone.ContainsPlayer(val, config))
		{
			((HandledEventArgs)args).Handled = true;
			LogWarn(val.Name + "试图在出生点保护区内召唤");
			AddViolation(_summonViolations, config.NoSummon.Rule, config.NoSummon.KickTip, val.Index);
		}
	}

	private void HandleZoneTip(Config cfg, TSPlayer plr)
	{
		bool inZone = ProtectionZone.ContainsPlayer(plr, cfg);
		if (!_zoneTips.Evaluate(plr.Index, inZone, cfg, out var tipIn))
		{
			return;
		}
		if (tipIn)
		{
			if (cfg.Protection.ShowEnterTip)
			{
				plr.SendInfoMessage(cfg.Protection.EnterTipText);
			}
		}
		else if (cfg.Protection.ShowLeaveTip)
		{
			plr.SendInfoMessage(cfg.Protection.LeaveTipText);
		}
	}

	private static void HandleChestProtection(Config cfg, GetDataEventArgs args, TSPlayer plr)
	{
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0015: Invalid comparison between Unknown and I4
		int maxOpenChests = cfg.MultiChestProtect.MaxOpenChests;
		if ((int)args.MsgID == 33)
		{
			short num;
			try
			{
				using MemoryStream input = new MemoryStream(args.Msg.readBuffer, args.Index, args.Length);
				using BinaryReader binaryReader = new BinaryReader(input);
				num = binaryReader.ReadInt16();
			}
			catch
			{
				return;
			}
			if (num == -1)
			{
				return;
			}
		}
		if (maxOpenChests <= 0 || (maxOpenChests == 1 && plr.ActiveChest != -1))
		{
			plr.ActiveChest = -1;
			plr.SendData((MessageID)33, "", -1, 0f, 0f, 0f, 0);
			((HandledEventArgs)args).Handled = true;
		}
	}

	private void OnNpcStrike(NpcStrikeEventArgs args)
	{
		Config config = _config;
		if (!config.Features.EnableNoSummon || args.Npc == null || !args.Npc.active || !_npcSet.Contains(args.Npc.netID) || args.Player == null)
		{
			return;
		}
		int whoAmI = ((Entity)args.Player).whoAmI;
		if (whoAmI >= 0 && whoAmI < TShock.Players.Length)
		{
			TSPlayer val = TShock.Players[whoAmI];
			if (val != null && !string.IsNullOrEmpty(val.Name) && ProtectionZone.ContainsPlayer(val, config))
			{
				args.Damage = 0;
				((HandledEventArgs)args).Handled = true;
				args.Npc.active = false;
				LogWarn(val.Name + "试图在出生点保护区内召唤");
				AddViolation(_summonViolations, config.NoSummon.Rule, config.NoSummon.KickTip, val.Index);
			}
		}
	}

	private void OnProjectileAIUpdate(ProjectileAiUpdateEventArgs args)
	{
		//IL_0118: Unknown result type (might be due to invalid IL or missing references)
		//IL_012c: Unknown result type (might be due to invalid IL or missing references)
		Config config = _config;
		if (!config.Features.EnableNoSummon)
		{
			return;
		}
		Projectile projectile = args.Projectile;
		if (projectile != null && projectile.active && _projSet.Contains(projectile.type) && ProtectionZone.ContainsProjectile(projectile, config))
		{
			((HandledEventArgs)args).Handled = true;
			int owner = projectile.owner;
			TSPlayer val = ((owner >= 0 && owner < TShock.Players.Length) ? TShock.Players[owner] : null);
			bool flag = val != null && !string.IsNullOrEmpty(val.Name);
			bool flag2 = false;
			if (config.BombHandling.Enabled && string.Equals(config.BombHandling.Mode, "RevertItem", StringComparison.OrdinalIgnoreCase) && BombRevert.TryGetItemId(config, projectile.type, out var itemId))
			{
				BombRevert.RevertToItem(projectile, itemId);
				flag2 = true;
			}
			if (!flag2)
			{
				BombRevert.RemoveSilently(projectile);
			}
			int num = (int)(((Entity)projectile).Center.X / 16f);
			int num2 = (int)(((Entity)projectile).Center.Y / 16f);
			string text = (flag ? val.Name : "未知");
			string text2 = (flag2 ? "已把炸弹恢复成掉落物" : "已拦截该弹幕");
			_003C_003Ey__InlineArray4<object> buffer = default;
			buffer[0] = text;
			buffer[1] = num;
			buffer[2] = num2;
			buffer[3] = text2;
			LogWarn(string.Format("{0} 疑似在保护区内({1},{2})使用炸药，{3}", (ReadOnlySpan<object?>)buffer));
			if (flag)
			{
				AddViolation(_summonViolations, config.NoSummon.Rule, config.NoSummon.KickTip, val.Index);
			}
		}
	}

	private void OnItemDrop(object sender, ItemDropEventArgs e)
	{
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0065: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c8: Unknown result type (might be due to invalid IL or missing references)
		Config config = _config;
		if (!config.Features.EnableAntiItemFlood)
		{
			return;
		}
		TSPlayer player = e.Player;
		if (player != null && !string.IsNullOrEmpty(player.Name))
		{
			Vector2 position = e.Position;
			Player tPlayer = player.TPlayer;
			if (FloodCheck.ShouldFlag(config, e.ID, position, ((Entity)tPlayer).Center, ((Entity)tPlayer).velocity))
			{
				LogWarn($"玩家{player.Name}疑似使用物品洪水攻击,物品为{e.Type},坐标{position}");
				AddViolation(_floodViolations, config.AntiItemFlood.Rule, config.AntiItemFlood.KickTip, player.Index);
				((HandledEventArgs)e).Handled = true;
			}
		}
	}

	private void OnAcCommand(CommandArgs args)
	{
		TSPlayer player = args.Player;
		List<string> parameters = args.Parameters;
		if (parameters.Count == 0)
		{
			ShowHelp(player);
			return;
		}
		switch (parameters[0].ToLowerInvariant())
		{
		case "help":
			ShowHelp(player);
			break;
		case "reload":
			Reload();
			player.SendSuccessMessage("AntiCheatingTool 配置已重载。" + ProtectionZone.Describe(_config, player));
			break;
		case "status":
			ShowStatus(player);
			break;
		case "toggle":
			ToggleFeature(player, (parameters.Count > 1) ? parameters[1].ToLowerInvariant() : "");
			break;
		case "zone":
			ZoneCommand(player, parameters);
			break;
		default:
			ShowHelp(player);
			break;
		}
	}

	private static void ShowHelp(TSPlayer p)
	{
		p.SendInfoMessage("==== AntiCheatingTool（出生点保护区） ====");
		p.SendInfoMessage("/ac status —— 看三项开关 + 保护区参数");
		p.SendInfoMessage("/ac reload —— 重载中文配置");
		p.SendInfoMessage("/ac toggle nosummon|antiflood|multichest —— 开关对应功能");
		p.SendInfoMessage("/ac zone test —— 看自己是否在保护区内");
		p.SendInfoMessage("/ac zone radius <格> —— 热改地上和地下半径");
		p.SendInfoMessage("/ac zone depth <格> —— 热改地下深度");
		p.SendInfoMessage("/ac zone sky on|off —— 出生点上空是否全保护");
	}

	private void ShowStatus(TSPlayer p)
	{
		Config config = _config;
		p.SendInfoMessage("==== AntiCheatingTool 状态 ====");
		p.SendInfoMessage("弹幕召唤拦截: " + OnOff(config.Features.EnableNoSummon) + " | 防物品洪水: " + OnOff(config.Features.EnableAntiItemFlood) + " | 多箱保护: " + OnOff(config.Features.EnableMultiChestProtect));
		p.SendInfoMessage("保护区: " + ProtectionZone.Describe(config, p));
		p.SendInfoMessage("弹幕拦截表: " + _projSet.Count + " 个 | 召唤物拦截表: " + _npcSet.Count + " 个");
		string text;
		if (config.BombHandling.Enabled)
		{
			text = (string.Equals(config.BombHandling.Mode, "RevertItem", StringComparison.OrdinalIgnoreCase) ? "恢复掉落物" : "封印弹幕");
		}
		else
		{
			text = "已关闭";
		}
		p.SendInfoMessage("炸弹处理: " + text);
		p.SendInfoMessage("违规计数: 召唤拦截 " + (config.NoSummon.Rule.Enabled ? (config.NoSummon.Rule.WindowSeconds + "秒内" + config.NoSummon.Rule.Threshold + "次") : "关闭") + " | 物品洪水 " + (config.AntiItemFlood.Rule.Enabled ? (config.AntiItemFlood.Rule.WindowSeconds + "秒内" + config.AntiItemFlood.Rule.Threshold + "次") : "关闭"));
	}

	private void ToggleFeature(TSPlayer p, string name)
	{
		Config config = _config;
		string text;
		switch (name)
		{
		case "nosummon":
			config.Features.EnableNoSummon = !config.Features.EnableNoSummon;
			text = "弹幕召唤拦截";
			break;
		case "antiflood":
			config.Features.EnableAntiItemFlood = !config.Features.EnableAntiItemFlood;
			text = "防物品洪水";
			break;
		case "multichest":
			config.Features.EnableMultiChestProtect = !config.Features.EnableMultiChestProtect;
			text = "多箱保护";
			break;
		default:
			p.SendErrorMessage("用法: /ac toggle nosummon|antiflood|multichest");
			return;
		}
		bool flag;
		if (name == "nosummon")
		{
			flag = config.Features.EnableNoSummon;
		}
		else
		{
			flag = ((name == "antiflood") ? config.Features.EnableAntiItemFlood : config.Features.EnableMultiChestProtect);
		}
		config.Save();
		p.SendSuccessMessage(text + " 已" + (flag ? "开启" : "关闭") + "，并写回配置文件。");
	}

	private void ZoneCommand(TSPlayer p, List<string> parms)
	{
		Config config = _config;
		if (parms.Count < 2)
		{
			p.SendErrorMessage("用法: /ac zone test|radius <格>|depth <格>|sky on|off");
			return;
		}
		string text = parms[1].ToLowerInvariant();
		switch (text)
		{
		case "test":
		{
			bool flag = ProtectionZone.ContainsPlayer(p, config);
			_003C_003Ey__InlineArray4<object> buffer = default;
			buffer[0] = p.TileX;
			buffer[1] = p.TileY;
			buffer[2] = (flag ? "在保护区内" : "在保护区外");
			buffer[3] = ProtectionZone.Describe(config, p);
			p.SendInfoMessage(string.Format("你当前在 ({0},{1})，{2}。{3}", (ReadOnlySpan<object?>)buffer));
			break;
		}
		case "sky":
			if (parms.Count < 3)
			{
				p.SendErrorMessage("用法: /ac zone sky on|off");
				break;
			}
			config.Protection.SkyToSurface = parms[2].ToLowerInvariant() == "on";
			config.Save();
			p.SendSuccessMessage("出生点上空全保护: " + OnOff(config.Protection.SkyToSurface));
			break;
		case "radius":
		case "depth":
		{
			if (parms.Count < 3)
			{
				p.SendErrorMessage("用法: /ac zone " + text + " <格>");
				break;
			}
			if (!int.TryParse(parms[2], out var result) || result < 0)
			{
				p.SendErrorMessage("请输入 0 或正整数（单位：格）");
				break;
			}
			if (text == "radius")
			{
				config.Protection.SpawnXRadius = result;
				config.Protection.UndergroundXRadius = result;
			}
			else
			{
				config.Protection.UndergroundDepth = result;
			}
			config.Save();
			p.SendSuccessMessage("已更新: " + ProtectionZone.Describe(config, p));
			break;
		}
		default:
			p.SendErrorMessage("用法: /ac zone test|radius <格>|depth <格>|sky on|off");
			break;
		}
	}

	private void AddViolation(ViolationTracker tracker, ViolationRule rule, string kickTip, int index)
	{
		if (!rule.Enabled)
		{
			return;
		}
		int num = tracker.Add(index, rule.WindowSeconds);
		if (num < rule.Threshold)
		{
			return;
		}
		tracker.Reset(index);
		if (index < 0 || index >= TShock.Players.Length)
		{
			return;
		}
		TSPlayer val = TShock.Players[index];
		if (val == null || string.IsNullOrEmpty(val.Name))
		{
			return;
		}
		try
		{
			val.Kick(val.Name + kickTip + ",已踢出", true, false, (string)null, false);
			_003C_003Ey__InlineArray4<object> buffer = default;
			buffer[0] = val.Name;
			buffer[1] = kickTip;
			buffer[2] = rule.WindowSeconds;
			buffer[3] = num;
			LogWarn(string.Format("{0} {1}（{2}秒内 {3} 次），已踢出", (ReadOnlySpan<object?>)buffer));
		}
		catch (Exception ex)
		{
			LogWarn("踢人失败: " + ex.Message);
		}
	}

	private static string OnOff(bool b)
	{
		if (!b)
		{
			return "关";
		}
		return "开";
	}

	private static void LogInfo(string msg)
	{
		try
		{
			if (TShock.Log != null)
			{
				LoggerExt.Info<RoleLogger>(TShock.Log, "[AntiCheatingTool] " + msg, (string)null, (Exception)null, 0, "AntiCheatingToolPlugin.cs", "LogInfo", 529);
			}
		}
		catch
		{
		}
	}

	private static void LogWarn(string msg)
	{
		try
		{
			if (TShock.Log != null)
			{
				LoggerExt.Warning<RoleLogger>(TShock.Log, "[AntiCheatingTool] " + msg, (string)null, (Exception)null, 0, "AntiCheatingToolPlugin.cs", "LogWarn", 543);
			}
		}
		catch
		{
		}
	}
}
