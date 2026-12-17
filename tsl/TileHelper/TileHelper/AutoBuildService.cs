using System;
using System.Collections.Generic;
using System.IO;
using TShockAPI;

namespace TileHelper;

public class AutoBuildService
{
	private readonly Config _cfg;
	private readonly PluginState _state;
	private readonly OffsetManager _offset;
	private readonly object _gate = new object();

	public AutoBuildService(Config cfg, PluginState state, OffsetManager offset)
	{
		_cfg = cfg;
		_state = state;
		_offset = offset;
	}

	public static string CurrentWorldIdentity(ServerContext world)
	{
		return TileWorlds.Identity(world);
	}

	public void RunForRunningWorlds()
	{
		foreach (ServerContext world in TileWorlds.RunningWorlds())
		{
			try
			{
				PasteIfNeeded(world, force: false);
			}
			catch (Exception ex)
			{
				TShock.Log.ConsoleError(
					$"[TileHelper] targetWorld={TileWorlds.DisplayName(world)} build failed: {ex.Message}");
			}
		}
	}

	public bool PasteIfNeeded(ServerContext world, bool force)
	{
		lock (_gate)
		{
			if (world == null || !TileWorlds.IsReady(world))
			{
				return false;
			}

			AutoBuildConfig? rule = TileWorlds.RuleFor(_cfg, world);
			if (rule == null)
			{
				if (_cfg.WorldAutoBuilds != null && _cfg.WorldAutoBuilds.Count > 0)
				{
					TShock.Log.ConsoleInfo(
						$"[TileHelper] targetWorld={TileWorlds.DisplayName(world)} skipped: no matching world rule");
				}
				else if (TileWorlds.RunningWorlds().Count > 1)
				{
					TShock.Log.ConsoleWarn(
						$"[TileHelper] targetWorld={TileWorlds.DisplayName(world)} skipped: legacy AutoBuild has no WorldName; refusing to guess in a multi-world process");
				}
				return false;
			}

			string worldName = TileWorlds.Key(world);
			string identity = TileWorlds.Identity(world);
			WorldBuildState state = _offset.EnsureOrigin(world, rule);
			bool identityChanged = !string.IsNullOrWhiteSpace(identity) &&
				!string.IsNullOrWhiteSpace(state.WorldIdentity) &&
				!string.Equals(identity, state.WorldIdentity, StringComparison.Ordinal);
			bool sameSchematic = string.Equals(
				state.SchematicPath ?? "",
				rule.SchematicPath ?? "",
				StringComparison.OrdinalIgnoreCase);
			state.WorldName = worldName;
			state.WorldIdentity = identity;

			if (!force && !identityChanged && sameSchematic && state.AutoBuildDone)
			{
				return false;
			}

			if (!force &&
				rule.IdempotentCheck &&
				sameSchematic &&
				!identityChanged &&
				world.WorldGen.InWorld(state.ActualOriginX, state.ActualOriginY, 2))
			{
				ITile marker = world.Main.tile[state.ActualOriginX, state.ActualOriginY];
				if (marker.active() && marker.type == rule.MarkerTileType)
				{
					state.AutoBuildDone = true;
					state.LastResult = "marker-present";
					state.LastAttemptUtc = DateTime.UtcNow;
					_state.Save();
					TShock.Log.ConsoleInfo(
						$"[TileHelper] targetWorld={TileWorlds.DisplayName(world)} marker present at ({state.ActualOriginX},{state.ActualOriginY}); paste skipped");
					return false;
				}
			}

			string path = rule.SchematicPath ?? "";
			if (!Path.IsPathRooted(path))
			{
				path = Path.Combine(_cfg.BuildingFolder, path);
			}
			if (!File.Exists(path))
			{
				state.LastResult = "file-missing";
				state.LastAttemptUtc = DateTime.UtcNow;
				_state.Save();
				TShock.Log.ConsoleError(
					$"[TileHelper] targetWorld={TileWorlds.DisplayName(world)} schematic not found: {path}");
				return false;
			}

			Sec3Buffer buffer = Sec3Loader.Load(path);
			Sec3Paster.Paste(world, buffer, state.ActualOriginX, state.ActualOriginY, rule.Overwrite);
			state.AutoBuildDone = true;
			state.SchematicPath = rule.SchematicPath ?? "";
			state.LastResult = "pasted";
			state.LastAttemptUtc = DateTime.UtcNow;
			_state.Save();
			if (rule.SaveAfterPaste)
			{
				TShockAPI.SaveManager.SaveWorld(world, wait: false, resetTime: false, direct: true);
			}
			TShock.Log.ConsoleInfo(
				$"[TileHelper] targetWorld={TileWorlds.DisplayName(world)} pasteWorld={worldName} " +
				$"worldId={identity} origin=({state.ActualOriginX},{state.ActualOriginY}) " +
				$"file={Path.GetFileName(path)} size={buffer.Width}x{buffer.Height} force={force} " +
				$"saveAfterPaste={rule.SaveAfterPaste}");
			return true;
		}
	}

	public IReadOnlyList<ServerContext> RunningWorlds()
	{
		return TileWorlds.RunningWorlds();
	}
}
