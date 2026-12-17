using System;
using TShockAPI;
using Terraria;

namespace TileHelper;

internal static class CommandRunner
{
	public static void Run(TSPlayer player, string text)
	{
		if (player != null)
		{
			string text2 = Normalize(text);
			if (text2.Length != 0)
			{
#if UTSL
				ServerContext world = TileWorlds.ForPlayer(player);
				if (world == null || player.Index < 0 || player.Index >= byte.MaxValue)
				{
					return;
				}
				Commands.HandleCommand(
					new CommandExecutor(world, (byte)player.Index),
					ApplyPlaceholders(text2, player));
#else
				Commands.HandleCommand(player, ApplyPlaceholders(text2, player));
#endif
			}
		}
	}

	public static string Normalize(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return "";
		}
		string text2 = text.Trim();
		string specifier = Commands.Specifier;
		string silentSpecifier = Commands.SilentSpecifier;
		if (!string.IsNullOrEmpty(specifier) && text2.StartsWith(specifier, StringComparison.Ordinal))
		{
			return text2;
		}
		if (!string.IsNullOrEmpty(silentSpecifier) && text2.StartsWith(silentSpecifier, StringComparison.Ordinal))
		{
			return text2;
		}
		return specifier + text2;
	}

	private static string ApplyPlaceholders(string text, TSPlayer player)
	{
		if (text.IndexOf('%') < 0)
		{
			return text;
		}
		string newValue = player.Name ?? "";
		string newValue2 = TileWorlds.Key(TileWorlds.ForPlayer(player)) ?? "";
		return text.Replace("%player%", newValue).Replace("%name%", newValue).Replace("%world%", newValue2);
	}
}
