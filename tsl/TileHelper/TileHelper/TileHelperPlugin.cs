using System;
using TrProtocol.NetPackets;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using TShockAPI;
using TShockAPI.DB;
using TShockAPI.Hooks;
using Terraria;
using TerrariaApi.Server;
#if UTSL
using UnifierTSL.Plugins;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
#endif

namespace TileHelper;

#if UTSL
[PluginMetadata("TileHelper", "1.3.0.0", "棱镜（原版）/ 扩展版", ".sec3 多世界定向建筑存取与区域触发")]
#endif
[ApiVersion(2, 1)]
public class TileHelperPlugin : TerrariaPlugin
{
	private Config _cfg;

	private PluginState _state;

	private OffsetManager _offset;

	private CooldownTracker _cd;

	private AutoBuildService _auto;

	private SwitchManager _switch;

	private RegionTriggerService _region;

	private readonly Dictionary<ServerContext, Guid> _readyWorlds = new();
	private readonly Dictionary<ServerContext, long> _poll = new();
	private readonly object _readyGate = new object();
	private readonly Dictionary<ServerContext, long> _readyRetry = new();
	private volatile bool _stopped;

	public override string Name => "TileHelper";

	public override string Author => "棱镜（原版）/ 扩展版";

	public override string Description => ".sec3 建筑存取 + 多世界定向自动粘贴 + 偏移坐标 + 拉杆开关 + 区域触发";

	public override Version Version => new Version(1, 3, 0);

	public TileHelperPlugin(Main game)
		: base(game)
	{
	}

#if UTSL
	public TileHelperPlugin() : this(null!) { }
#endif

	public override void Initialize()
	{
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Expected Obj, but got Unknown
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Expected Obj, but got Unknown
		//IL_00d9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e3: Expected Obj, but got Unknown
		ReloadAll();
		Commands.ChatCommands.Add(new Command("tilehelper.command", (CommandDelegate)OnThCommand, new string[2] { "th", "tile" })
		{
			HelpText = "/th reload | build [now] [世界名] | worlds | origin [世界名] | offset set <x> <y> | save <区域名> <文件名> | load <文件名> <x> <y> | loadspawn <文件名> <x> <y> <出生X> <出生Y>"
		});
		NetPacketHandler.Register<HitSwitch>(OnSwitch, HandlerPriority.Highest);
		UnifierApi.EventHub.Game.PostUpdate.Register(OnUpdate, HandlerPriority.Lowest);
		ServerApi.Hooks.ServerJoin.Register((TerrariaPlugin)(object)this, (HookHandler<JoinEventArgs>)OnServerJoin);
		ServerApi.Hooks.ServerLeave.Register((TerrariaPlugin)(object)this, (HookHandler<LeaveEventArgs>)OnServerLeave);
		GeneralHooks.ReloadEvent += OnReload;
		if (!Directory.Exists(_cfg.BuildingFolder))
		{
			Directory.CreateDirectory(_cfg.BuildingFolder);
		}
#if UTSL
		_stopped = false;
		UnifierApi.EventHub.Game.IdleUpdate.Register(OnIdle, HandlerPriority.Lowest);
#endif
	}

	protected override void Dispose(bool disposing)
	{
		//IL_009c: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a6: Expected Obj, but got Unknown
		if (disposing)
		{
			_stopped = true;
			CommandRunner.Invalidate();
			Commands.ChatCommands.RemoveAll(command => command.CommandDelegate == OnThCommand);
			UnifierApi.EventHub.Game.IdleUpdate.UnRegister(OnIdle);
			NetPacketHandler.UnRegister<HitSwitch>(OnSwitch);
			UnifierApi.EventHub.Game.PostUpdate.UnRegister(OnUpdate);
			ServerApi.Hooks.ServerJoin.Deregister((TerrariaPlugin)(object)this, (HookHandler<JoinEventArgs>)OnServerJoin);
			ServerApi.Hooks.ServerLeave.Deregister((TerrariaPlugin)(object)this, (HookHandler<LeaveEventArgs>)OnServerLeave);
			GeneralHooks.ReloadEvent -= OnReload;
		}
		base.Dispose(disposing);
	}

	private void ReloadAll()
	{
		_cfg = Config.Load();
		_state = PluginState.Load();
		if (_cd == null)
		{
			_cd = new CooldownTracker();
		}
		_offset = new OffsetManager(_cfg, _state);
		_auto = new AutoBuildService(_cfg, _state, _offset);
		_switch = new SwitchManager(_cfg, _offset, _cd);
		_region = new RegionTriggerService(_cfg, _offset, _cd);
	}

	private static TSPlayer? PlayerAt(int who)
	{
		if (who < 0 || who >= TShock.Players.Length)
		{
			return null;
		}
		return TShock.Players[who];
	}

	private void OnIdle(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
	{
		if (!_stopped && _cfg.Enable) EnsureWorldReady(args.Content.Server);
	}

	private bool Ready(ServerContext world) => _readyWorlds.TryGetValue(world, out var identity)
		&& identity == world.Main.ActiveWorldFileData.UniqueId;

	private void EnsureWorldReady(ServerContext world)
	{
		lock (_readyGate)
		{
			if (_stopped || !TileWorlds.IsReady(world) || Ready(world)) return;
			long now = Environment.TickCount64;
			if (now < _readyRetry.GetValueOrDefault(world)) return;
			_readyRetry[world] = now + 10000;
			try
			{
				_auto.PasteIfNeeded(world, force: false);
				RebuildRuntimeTables();
				_readyWorlds[world] = world.Main.ActiveWorldFileData.UniqueId;
				_readyRetry.Remove(world);
			}
			catch (Exception ex) { TShock.Log.ConsoleError($"[TileHelper] {world.Name} 初始化失败：{ex.Message}"); }
		}
	}

	private string SafeWorldList() => string.Join(" | ", TileWorlds.RunningWorlds().Select(TileWorlds.DisplayName));
	private void RebuildRuntimeTables()
	{
		_switch.RebuildAbsoluteTable();
		_region.RebuildAbsoluteRects();
	}

	private void OnReload(ReloadEventArgs e)
	{
		lock (_readyGate)
		{
			CommandRunner.Invalidate();
			ReloadAll();
			_readyWorlds.Clear(); _readyRetry.Clear();
			_poll.Clear();
		}
		TSPlayer player = e.Player;
		if (player != null)
		{
			player.SendSuccessMessage("[TileHelper] 配置已重载");
		}
	}

	private void OnServerJoin(JoinEventArgs e)
	{
		lock (_readyGate) _region.OnJoin(e.Who);
	}
	private void OnServerLeave(LeaveEventArgs e)
	{
		TSPlayer val = PlayerAt(e.Who);
		lock (_readyGate) _region.OnLeave(e.Who, ((val != null) ? val.Name : null) ?? "");
	}

	private static TSPlayer? Actor(ServerContext world, int slot)
	{
		var player = PlayerAt(slot);
		if (player == null || !player.Active || !player.IsLoggedIn || TileWorlds.ForPlayer(player) != world ||
			slot >= world.Main.player.Length || !ReferenceEquals(world.Main.player[slot], player.TPlayer) ||
			!player.TPlayer.active || player.TPlayer.dead) return null;
		return player;
	}

	private void OnSwitch(ref ReceivePacketEvent<HitSwitch> args)
	{
		var world = args.Server;
		var player = Actor(world, args.Who);
		if (_stopped || player == null || !_cfg.Enable) return;
		int x = args.Packet.Position.X, y = args.Packet.Position.Y;
		if (!world.WorldGen.InWorld(x, y, 2) || Math.Abs(player.TileX - x) > 16 || Math.Abs(player.TileY - y) > 16) return;
		var tile = world.Main.tile[x, y];
		if (!tile.active()) return;
		if (tile.type == 132)
		{
			if (tile.frameX % 36 == 0) x++;
			if (tile.frameY == 0) y++;
		}
		else if (tile.type != 135 && tile.type != 136) return;
		lock (_readyGate)
			if (Ready(world)) _switch.HandleHitSwitch(player, world, x, y);
	}

	private void OnUpdate(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
	{
		var world = args.Content.Server;
		if (_stopped || !_cfg.Enable || !TileWorlds.IsReady(world)) return;
		EnsureWorldReady(world);
		lock (_readyGate)
		{
			long now = Environment.TickCount64;
			if (now < _poll.GetValueOrDefault(world) || TileWorlds.RuleFor(_cfg, world) == null) return;
			_poll[world] = now + 100;
			for (int i = 0; i < world.Main.player.Length && i < TShock.Players.Length; i++)
				if (Actor(world, i) is { } player) _region.HandlePlayerUpdate(player, world);
		}
	}
	private bool DeferToWorld(CommandArgs args, ServerContext world)
	{
		if (world.Dispatcher.CheckAccess()) return false;
		var actor = args.Player;
		var source = actor?.GetCurrentServer();
		var identity = world.Main.ActiveWorldFileData.UniqueId;
		world.Dispatcher.Post(() =>
		{
			if (_stopped || !TileWorlds.IsReady(world) || identity != world.Main.ActiveWorldFileData.UniqueId) return;
			if (actor != null && (!ReferenceEquals(PlayerAt(actor.Index), actor) || !actor.ConnectionAlive ||
				!ReferenceEquals(actor.GetCurrentServer(), source) || !actor.HasPermission("tilehelper.command"))) return;
			OnThCommand(args);
		});
		return true;
	}

	private void OnThCommand(CommandArgs args)
	{
		if (_stopped) return;
		//IL_012a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0134: Expected Obj, but got Unknown
		switch ((args.Parameters.Count > 0) ? args.Parameters[0].ToLower() : "")
		{
		case "reload":
			OnReload(new ReloadEventArgs(CommandActor(args)));
			break;
		case "build":
		{
			bool force = args.Parameters.Skip(1).Any(p => string.Equals(p, "now", StringComparison.OrdinalIgnoreCase));
			string? requestedWorld = args.Parameters
				.Skip(1)
				.FirstOrDefault(p => !string.Equals(p, "now", StringComparison.OrdinalIgnoreCase));
			ServerContext? world = ResolveCommandWorld(args, requestedWorld);
			if (world == null)
			{
				CommandActor(args).SendErrorMessage($"[TileHelper] 未指定有效世界；可用世界: {SafeWorldList()}");
				break;
			}
			if (DeferToWorld(args, world)) break;
			WorldBuildState state = _state.GetWorld(TileWorlds.Key(world));
			if (_auto.PasteIfNeeded(world, force))
			{
				CommandActor(args).SendSuccessMessage(
					$"[TileHelper] 已粘贴到世界={TileWorlds.DisplayName(world)} 原点=({state.ActualOriginX},{state.ActualOriginY})");
			}
			else
			{
				CommandActor(args).SendInfoMessage(
					$"[TileHelper] 跳过世界={TileWorlds.DisplayName(world)}；已贴过、无匹配规则或没找到文件。强制重贴: /th build now [世界名]");
			}
			RebuildRuntimeTables();
			break;
		}
		case "offset":
		{
			if (args.Parameters.Count >= 4 && args.Parameters[1].ToLower() == "set" && int.TryParse(args.Parameters[2], out var result) && int.TryParse(args.Parameters[3], out var result2))
			{
				_cfg.GlobalOffset.X = result;
				_cfg.GlobalOffset.Y = result2;
				_cfg.Save();
				RebuildRuntimeTables();
				CommandActor(args).SendSuccessMessage($"[TileHelper] GlobalOffset = ({result},{result2})，坐标表已重建");
			}
			else
			{
				CommandActor(args).SendErrorMessage("用法: /th offset set <x> <y>");
			}
			break;
		}
		case "origin":
		{
			string? requestedWorld = args.Parameters.Count > 1 ? args.Parameters[1] : null;
			ServerContext? world = ResolveCommandWorld(args, requestedWorld);
			if (world == null)
			{
				CommandActor(args).SendErrorMessage($"[TileHelper] 未指定有效世界；可用世界: {SafeWorldList()}");
				break;
			}
			WorldBuildState state = _state.GetWorld(TileWorlds.Key(world));
			AutoBuildConfig? rule = TileWorlds.RuleFor(_cfg, world);
			CommandActor(args).SendInfoMessage(
				$"[TileHelper] targetWorld={TileWorlds.DisplayName(world)} worldId={TileWorlds.Identity(world)} " +
				$"origin=({state.ActualOriginX},{state.ActualOriginY}) done={state.AutoBuildDone} " +
				$"result={state.LastResult} rule={(rule == null ? "<none>" : rule.WorldName)}");
			break;
		}
		case "worlds":
			CommandActor(args).SendInfoMessage($"[TileHelper] running worlds: {SafeWorldList()}");
			foreach (ServerContext world in TileWorlds.RunningWorlds())
			{
				WorldBuildState state = _state.GetWorld(TileWorlds.Key(world));
				AutoBuildConfig? rule = TileWorlds.RuleFor(_cfg, world);
				CommandActor(args).SendInfoMessage(
					$"- {TileWorlds.DisplayName(world)} origin=({state.ActualOriginX},{state.ActualOriginY}) " +
					$"done={state.AutoBuildDone} rule={(rule == null ? "<none>" : rule.WorldName)}");
			}
			break;
		case "load":
			if (args.Parameters.Count < 4)
			{
				CommandActor(args).SendErrorMessage("用法: /th load <文件名> <x> <y>");
			}
			else
			{
				LoadSection(args, args.Parameters[1], args.Parameters[2], args.Parameters[3], moveSpawn: false);
			}
			break;
		case "loadspawn":
			if (args.Parameters.Count < 6)
			{
				CommandActor(args).SendErrorMessage("用法: /th loadspawn <文件名> <x> <y> <出生X> <出生Y>");
			}
			else
			{
				LoadSection(args, args.Parameters[1], args.Parameters[2], args.Parameters[3], moveSpawn: true, args.Parameters[4], args.Parameters[5]);
			}
			break;
		case "save":
			if (args.Parameters.Count < 3)
			{
				CommandActor(args).SendErrorMessage("用法: /th save <区域名> <文件名>");
			}
			else
			{
				SaveSection(args, args.Parameters[1], args.Parameters[2]);
			}
			break;
		default:
			CommandActor(args).SendInfoMessage(
				"/th reload | build [now] [世界名] | worlds | origin [世界名] | offset set <x> <y>\n" +
				"/th save <区域名> <文件名> | load <文件名> <x> <y> | loadspawn <文件名> <x> <y> <出生X> <出生Y>");
			break;
		}
	}

	private static TSPlayer CommandActor(CommandArgs args)
	{
#if UTSL
		// UTSL keeps Player null for console/REST; preserve the real executor.
		return args.Player ?? args.Executor.Player;
#else
		return args.Player;
#endif
	}

	private ServerContext? ResolveCommandWorld(CommandArgs args, string? requestedWorld)
	{
		if (!string.IsNullOrWhiteSpace(requestedWorld))
		{
			return TileWorlds.Find(requestedWorld);
		}
		ServerContext? playerWorld = TileWorlds.ForPlayer(args.Player);
		if (playerWorld != null)
		{
			return playerWorld;
		}
#if UTSL
		// A per-world console has an explicit source even without a player.
		if (args.Server != null)
		{
			return TileWorlds.IsReady(args.Server) ? args.Server : null;
		}
#endif
		List<ServerContext> worlds = TileWorlds.RunningWorlds();
		return worlds.Count == 1 ? worlds[0] : null;
	}

	private void LoadSection(CommandArgs args, string name, string sx, string sy, bool moveSpawn, string spawnX = "", string spawnY = "")
	{
		if (!int.TryParse(sx, out var result) || !int.TryParse(sy, out var result2))
		{
			CommandActor(args).SendErrorMessage("坐标必须是整数");
			return;
		}
		int parsedSpawnX = 0;
		int parsedSpawnY = 0;
		if (moveSpawn && (!int.TryParse(spawnX, out parsedSpawnX) || !int.TryParse(spawnY, out parsedSpawnY)))
		{
			CommandActor(args).SendErrorMessage("出生点坐标必须是整数");
			return;
		}
		string text = (Path.HasExtension(name) ? Path.Combine(_cfg.BuildingFolder, name) : Path.Combine(_cfg.BuildingFolder, name + ".sec3"));
		if (!File.Exists(text))
		{
			CommandActor(args).SendErrorMessage("找不到文件: " + text);
			return;
		}
		ServerContext? world = ResolveCommandWorld(args, null);
		if (world == null)
		{
			CommandActor(args).SendErrorMessage($"[TileHelper] 未指定有效世界；可用世界: {SafeWorldList()}");
			return;
		}
		if (DeferToWorld(args, world)) return;
		if (moveSpawn && !world.WorldGen.InWorld(parsedSpawnX, parsedSpawnY, 0))
		{
			CommandActor(args).SendErrorMessage("出生点坐标必须位于目标世界内");
			return;
		}
		Sec3Buffer sec3Buffer = Sec3Loader.Load(text);
		Sec3Paster.Paste(world, sec3Buffer, result, result2, overwrite: true);
		TShock.Regions.AddRegion(result, result2, sec3Buffer.Width, sec3Buffer.Height, name, CommandActor(args).Name, world.Main.worldID.ToString(), 0);
		if (moveSpawn)
		{
			world.Main.spawnTileX = parsedSpawnX;
			world.Main.spawnTileY = parsedSpawnY;
#if UTSL
			world.NetMessage.SendData(7);
#else
			TSPlayer.All.SendData((PacketTypes)7, "", 0, 0f, 0f, 0f, 0);
#endif
		}
		CommandActor(args).SendSuccessMessage(
			$"[TileHelper] 已粘贴 {name} ({sec3Buffer.Width}x{sec3Buffer.Height}) 到世界={TileWorlds.DisplayName(world)} ({result},{result2})");
	}

	private void SaveSection(CommandArgs args, string regionName, string fileName)
	{
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Unknown result type (might be due to invalid IL or missing references)
		//IL_005c: Unknown result type (might be due to invalid IL or missing references)
		//IL_008f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		ServerContext? world = ResolveCommandWorld(args, null);
		if (world == null)
		{
			CommandActor(args).SendErrorMessage($"[TileHelper] 未指定有效世界；可用世界: {SafeWorldList()}");
			return;
		}
		if (DeferToWorld(args, world)) return;
		Region regionByName = TShock.Regions.GetRegionByName(regionName, world.Main.worldID.ToString());
		if (regionByName == null)
		{
			CommandActor(args).SendErrorMessage("找不到区域: " + regionName);
			return;
		}
		Rectangle area = regionByName.Area;
		Rectangle val = Sec3Saver.Save(world, area.X, area.Y, area.Right - 1, area.Bottom - 1, fileName, _cfg.BuildingFolder);
		CommandActor(args).SendSuccessMessage($"[TileHelper] 已保存 {fileName}.sec3 ({val.Width}x{val.Height})");
	}
}
