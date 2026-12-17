using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using TShockAPI;

namespace TileHelper;

public class PluginState
{
	public Dictionary<string, WorldBuildState> Worlds = new Dictionary<string, WorldBuildState>();

	// Legacy fields are retained only for backward-compatible JSON loading.
	// Runtime code never uses them to choose a world.
	public string WorldSeed = "";

	public int ActualOriginX;

	public int ActualOriginY;

	public bool AutoBuildDone;

	public Dictionary<string, string> SwitchStates = new Dictionary<string, string>();

	public WorldBuildState GetWorld(string worldKey)
	{
		string key = string.IsNullOrWhiteSpace(worldKey) ? "<unknown>" : worldKey.Trim();
		if (!Worlds.TryGetValue(key, out WorldBuildState? state))
		{
			state = new WorldBuildState { WorldName = key };
			Worlds[key] = state;
		}
		return state;
	}

	[JsonIgnore]
	public static string FilePath => Path.Combine(Path.Combine(TShock.SavePath, "TileHelper"), "state.json");

	public static PluginState Load()
	{
		try
		{
			if (!File.Exists(FilePath))
			{
				return new PluginState();
			}
			return JsonConvert.DeserializeObject<PluginState>(File.ReadAllText(FilePath)) ?? new PluginState();
		}
		catch
		{
			return new PluginState();
		}
	}

	public void Save()
	{
		try
		{
			string directoryName = Path.GetDirectoryName(FilePath);
			if (!Directory.Exists(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			File.WriteAllText(FilePath, JsonConvert.SerializeObject((object)this, (Formatting)1));
		}
		catch
		{
		}
	}
}

public class WorldBuildState
{
	public string WorldName = "";

	public string WorldIdentity = "";

	public int ActualOriginX;

	public int ActualOriginY;

	public bool AutoBuildDone;

	public string SchematicPath = "";

	public string LastResult = "";

	public DateTime LastAttemptUtc;
}
