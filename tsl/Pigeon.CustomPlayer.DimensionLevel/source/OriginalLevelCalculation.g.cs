// Original models, built-in table and snapshot math from LevelManager.cs 128E5E3A9056A7309E02DDA0D9DE00CDEFC0A6AA6ED3BE24BACECBF9FF0D89F7.
#nullable disable
using System.Text;
using Newtonsoft.Json;
namespace Dimensions.Core;

public sealed class LevelInfo
{
	[JsonProperty("等级")] public int Level { get; set; }
	[JsonProperty("前缀")] public string Prefix { get; set; } = "";
	[JsonProperty("后缀")] public string Suffix { get; set; } = "";
	[JsonProperty("所需积分")] public int RequiredPoints { get; set; }
	[JsonProperty("升级所需积分")] public int StepPoints { get; set; }
}

public sealed class PlayerLevelSnapshot
{
	public string Name { get; set; } = "";
	public int Points { get; set; }
	public int Level { get; set; }
	public string Prefix { get; set; } = "";
	public string Suffix { get; set; } = "";
	public int CurrentLevelPoints { get; set; }
	public int NextLevelPoints { get; set; }
	public int ProgressPoints { get; set; }
	public int NeedPoints { get; set; }
	public double Percent { get; set; }
	public bool MaxLevel { get; set; }
}

internal static class OriginalLevelCalculation
{
	private sealed class TableFile
	{
		[JsonProperty("说明")] public string Note { get; set; }
		[JsonProperty("最高等级")] public int MaxLevel { get; set; }
		[JsonProperty("等级")] public List<LevelInfo> Levels { get; set; } = new List<LevelInfo>();
	}

    internal static LevelInfo[] ParseTable(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        TableFile file = JsonConvert.DeserializeObject<TableFile>(reader.ReadToEnd());
        if (file?.Levels == null) throw new InvalidDataException("Dimension level table missing levels.");
        LevelInfo[] levels = file.Levels.Where(l => l != null && l.Level > 0).OrderBy(l => l.Level).ToArray();
        if (levels.Length == 0) throw new InvalidDataException("Dimension level table has no valid level.");
        return levels;
    }

    internal static LevelInfo[] BuiltIn() => BuildFallbackTable();

	private static LevelInfo[] BuildFallbackTable()
	{
		var list = new List<LevelInfo>();
		int points = 0;
		for (int level = 1; level <= 36; level++)
		{
			int step = level <= 1 ? 0 : level <= 9 ? level switch
			{
				2 => 50,
				3 => 100,
				4 => 150,
				5 => 200,
				6 => 250,
				7 => 300,
				8 => 400,
				9 => 450,
				_ => 50 * level
			} : 50 * level;
			points += step;
			list.Add(new LevelInfo
			{
				Level = level,
				Prefix = "[i:1522]紫晶",
				Suffix = "[i:520]光明",
				RequiredPoints = points,
				StepPoints = step
			});
		}
		return list.ToArray();
	}

    internal static PlayerLevelSnapshot Calculate(string key, int points, LevelInfo[] levels)
    {
		LevelInfo current = levels.Length == 0
			? new LevelInfo { Level = 1, RequiredPoints = 0 }
			: levels[0];
		LevelInfo next = null;
		for (int i = 0; i < levels.Length; i++)
		{
			if (levels[i].RequiredPoints <= points)
			{
				current = levels[i];
				if (i + 1 < levels.Length)
				{
					next = levels[i + 1];
				}
			}
			else
			{
				break;
			}
		}

		int basePoints = current.RequiredPoints;
		int nextPoints = next?.RequiredPoints ?? basePoints;
		int need = nextPoints - basePoints;
		int progress = Math.Max(0, points - basePoints);
		double percent = need <= 0 ? 100.0 : Math.Min(100.0, progress * 100.0 / need);
		return new PlayerLevelSnapshot
		{
			Name = key,
			Points = points,
			Level = current.Level,
			Prefix = current.Prefix ?? "",
			Suffix = current.Suffix ?? "",
			CurrentLevelPoints = basePoints,
			NextLevelPoints = nextPoints,
			ProgressPoints = progress,
			NeedPoints = need,
			Percent = percent,
			MaxLevel = next == null
		};
	}
}
