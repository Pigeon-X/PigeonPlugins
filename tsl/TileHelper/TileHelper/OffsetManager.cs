using Terraria;

namespace TileHelper;

public class OffsetManager
{
	private readonly Config _cfg;

	private readonly PluginState _state;

	public OffsetManager(Config cfg, PluginState state)
	{
		_cfg = cfg;
		_state = state;
	}

	public int ResolveX(ServerContext world, int relX, int localOffX = 0)
	{
		WorldBuildState state = _state.GetWorld(TileWorlds.Key(world));
		return relX + state.ActualOriginX + _cfg.GlobalOffset.X + localOffX;
	}

	public int ResolveY(ServerContext world, int relY, int localOffY = 0)
	{
		WorldBuildState state = _state.GetWorld(TileWorlds.Key(world));
		return relY + state.ActualOriginY + _cfg.GlobalOffset.Y + localOffY;
	}

	public WorldBuildState ComputeOrigin(ServerContext world, AutoBuildConfig rule)
	{
		WorldBuildState state = _state.GetWorld(TileWorlds.Key(world));
		string identity = TileWorlds.Identity(world);
		if (!string.IsNullOrWhiteSpace(identity) &&
			!string.IsNullOrWhiteSpace(state.WorldIdentity) &&
			!string.Equals(identity, state.WorldIdentity, StringComparison.Ordinal))
		{
			// The same configured world name now points at a replaced/regenerated
			// world.  Never reuse an old paste origin across world identities.
			state.ActualOriginX = 0;
			state.ActualOriginY = 0;
			state.AutoBuildDone = false;
		}
		state.WorldName = TileWorlds.Key(world);
		state.WorldIdentity = identity;

		int num;
		int num2;
		if (string.Equals(rule.Anchor, "Fixed", StringComparison.OrdinalIgnoreCase))
		{
			num = rule.FixedX;
			num2 = rule.FixedY;
		}
		else
		{
			num = world.Main.spawnTileX;
			num2 = world.Main.spawnTileY;
		}
		state.ActualOriginX = num + rule.OffsetX;
		state.ActualOriginY = num2 + rule.OffsetY;
		return state;
	}

	public WorldBuildState EnsureOrigin(ServerContext world, AutoBuildConfig rule)
	{
		WorldBuildState state = _state.GetWorld(TileWorlds.Key(world));
		string identity = TileWorlds.Identity(world);
		bool identityChanged = !string.IsNullOrWhiteSpace(identity) &&
			!string.IsNullOrWhiteSpace(state.WorldIdentity) &&
			!string.Equals(identity, state.WorldIdentity, StringComparison.Ordinal);
		// (0,0) is a valid offset origin. Once its world identity is known,
		// rebuilding trigger tables must not re-anchor it to a temporary spawn.
		bool originUnknown = state.ActualOriginX == 0 && state.ActualOriginY == 0 &&
			string.IsNullOrWhiteSpace(state.WorldIdentity);
		if (originUnknown || identityChanged)
		{
			return ComputeOrigin(world, rule);
		}
		return state;
	}
}
