using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Rests;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.PluginService;
using UnifierTSL.Plugins;
using UnifierTSL.Servers;

namespace WorldSwitchRouter;

[PluginMetadata("WorldSwitchRouter", "0.4.2", "15-UTSL", "默认落地世界 + 代理链路下的断开重连式世界切换（方案B-2 · 14 契约）")]
public sealed class WorldSwitchRouterPlugin : BasePlugin
{
	internal sealed record Pending(string WorldName, DateTime ExpireUtc);

	internal sealed class Settings
	{
		[JsonPropertyName("启用")]
		public bool Enabled { get; set; } = true;

		[JsonPropertyName("默认世界")]
		public string DefaultWorld { get; set; } = "流光城";

		[JsonPropertyName("切换模式")]
		public string SwitchMode { get; set; } = "signal-only";

		[JsonPropertyName("代理链路改用断开重连")]
		public bool? RedirectOnProxyLink { get; set; }

		[JsonPropertyName("仅对回环IP生效")]
		public bool LoopbackOnly { get; set; } = true;

		[JsonPropertyName("发世界切换帧")]
		public bool SendWorldSwitchFrame { get; set; } = true;

		[JsonPropertyName("断开前等待毫秒")]
		public int WaitBeforeDisconnectMs { get; set; } = 400;

		[JsonPropertyName("切换提示")]
		public string SwitchMessage { get; set; } = "正在切换到「{世界}」，请稍候…";

		[JsonPropertyName("待定目标有效期秒")]
		public int PendingTtlSeconds { get; set; } = 120;

		[JsonPropertyName("打点")]
		public bool TraceTimeline { get; set; }
	}

	private const string FileName = "settings.json";

	private static string configPath = "";

	private static Settings settings = new Settings();

	private static readonly ConcurrentDictionary<string, Pending> pending = new ConcurrentDictionary<string, Pending>(StringComparer.OrdinalIgnoreCase);

	private static object? dimensionPlugin;

	public override int InitializationOrder => 4;

	public override void BeforeGlobalInitialize(ImmutableArray<IPluginContainer> plugins)
	{
		try
		{
			foreach (IPluginContainer item in plugins)
			{
				if (item.Plugin != null && item.Plugin.GetType().GetField("chatClient", BindingFlags.Instance | BindingFlags.NonPublic) != null)
				{
					dimensionPlugin = item.Plugin;
					break;
				}
			}
		}
		catch
		{
			dimensionPlugin = null;
		}
	}

	public override async Task InitializeAsync(IPluginConfigRegistrar configRegistrar, ImmutableArray<PluginInitInfo> priorInitializations, CancellationToken cancellationToken = default(CancellationToken))
	{
		foreach (PluginInitInfo item in priorInitializations)
		{
			if (item.Plugin.Name == "TShock")
			{
				await item.InitializationTask;
			}
		}
		try
		{
			configPath = Path.Combine(configRegistrar.Directory, "settings.json");
		}
		catch
		{
			configPath = "";
		}
		LoadSettings(createIfMissing: true);
		UnifierApi.EventHub.Coordinator.SwitchJoinServer.Register(OnSwitchJoinServer, HandlerPriority.Lowest);
		UnifierApi.EventHub.Coordinator.PreServerTransfer.Register(OnPreServerTransfer, HandlerPriority.Normal);
		UnifierApi.EventHub.Coordinator.PostServerTransfer.Register(OnPostServerTransfer, HandlerPriority.Normal);
		try
		{
			TShock.RestApi.Register(new SecureRestCommand("/wsr/worldswitch-selftest", SelfTest, "tshock.rest.useapi"));
			TShock.Log.Info("[WorldSwitchRouter] 已注册自测端点 /wsr/worldswitch-selftest（?player=&from=&to=）", null, null, 0, "WorldSwitchRouterPlugin.cs", "InitializeAsync", 101);
		}
		catch (Exception ex)
		{
			TShock.Log.Warning("[WorldSwitchRouter] 注册自测端点失败: " + ex.Message, null, null, 0, "WorldSwitchRouterPlugin.cs", "InitializeAsync", 104);
		}
		TShock.Log.Info($"[WorldSwitchRouter] 已加载 v0.4.2+trace（默认世界=「{settings.DefaultWorld}」，切换模式={(IsDropMode() ? "drop-and-reconnect(B-2回退)" : "signal-only(B-1:只发帧不干预)")}，发帧={(settings.SendWorldSwitchFrame ? "开" : "关")}，等待={settings.WaitBeforeDisconnectMs}ms，打点={(settings.TraceTimeline ? "开" : "关")}）", null, null, 0, "WorldSwitchRouterPlugin.cs", "InitializeAsync", 107);
		TShock.Log.Info((dimensionPlugin != null) ? "[WorldSwitchRouter] 已定位维度子插件（持有 chatClient）—— 世界切换帧走它的聊天链路" : "★ [WorldSwitchRouter] 未找到持有 chatClient 的维度子插件：世界切换帧发不出去，代理级换世界不可用（请确认 Dimensions.UnifierTSL 是新版）", null, null, 0, "WorldSwitchRouterPlugin.cs", "InitializeAsync", 108);
	}

	private static void LoadSettings(bool createIfMissing)
	{
		try
		{
			if (!string.IsNullOrEmpty(configPath) && File.Exists(configPath))
			{
				Settings? settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(configPath));
				if (settings != null)
				{
					WorldSwitchRouterPlugin.settings = settings;
					return;
				}
			}
		}
		catch (Exception ex)
		{
			try
			{
				TShock.Log.Warning("[WorldSwitchRouter] 配置解析失败，沿用上一次的值: " + ex.Message, null, null, 0, "WorldSwitchRouterPlugin.cs", "LoadSettings", 123);
				return;
			}
			catch
			{
				return;
			}
		}
		if (!createIfMissing)
		{
			return;
		}
		try
		{
			if (!string.IsNullOrEmpty(configPath))
			{
				string? directoryName = Path.GetDirectoryName(configPath);
				if (!string.IsNullOrEmpty(directoryName))
				{
					Directory.CreateDirectory(directoryName);
				}
				File.WriteAllText(configPath, JsonSerializer.Serialize(WorldSwitchRouterPlugin.settings, new JsonSerializerOptions
				{
					WriteIndented = true
				}));
			}
		}
		catch
		{
		}
	}

	private static void OnSwitchJoinServer(ref ValueEventNoCancelArgs<SwitchJoinServerEvent> arg)
	{
		LoadSettings(createIfMissing: false);
		if (!settings.Enabled)
		{
			return;
		}
		ImmutableArray<ServerContext> servers = arg.Content.Servers;
		if (servers.Length == 0)
		{
			return;
		}
		string text = "";
		try
		{
			text = arg.Content.Client?.ClientUUID ?? "";
		}
		catch
		{
		}
		ServerContext? serverContext = null;
		if (!string.IsNullOrWhiteSpace(text) && pending.TryRemove(text, out Pending? value) && value != null)
		{
			if (IsDropMode() && value.ExpireUtc > DateTime.UtcNow)
			{
				serverContext = Find(servers, value.WorldName);
				if (serverContext != null)
				{
					TShock.Log.Info($"[WorldSwitchRouter] 玩家 {text.Substring(0, Math.Min(8, text.Length))}… 重连：按待定目标路由到「{serverContext.Name}」", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnSwitchJoinServer", 158);
				}
			}
			else if (IsDropMode())
			{
				TShock.Log.Info("[WorldSwitchRouter] 待定目标已过期，改用默认世界", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnSwitchJoinServer", 162);
			}
		}
		if (serverContext == null)
		{
			serverContext = Find(servers, settings.DefaultWorld);
		}
		if (serverContext != null)
		{
			arg.Content.JoinServer = serverContext;
		}
	}

	private static bool IsDropMode()
	{
		bool flag;
		switch ((settings.SwitchMode ?? "signal-only").Trim().ToLowerInvariant())
		{
		case "drop":
		case "drop-and-reconnect":
		case "b2":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		bool result = flag;
		if (settings.RedirectOnProxyLink == false)
		{
			result = false;
		}
		return result;
	}

	private static ServerContext? Find(ImmutableArray<ServerContext> servers, string token)
	{
		if (string.IsNullOrWhiteSpace(token))
		{
			return null;
		}
		for (int i = 0; i < servers.Length; i++)
		{
			if (string.Equals(servers[i].Name, token, StringComparison.OrdinalIgnoreCase))
			{
				return servers[i];
			}
		}
		if (int.TryParse(token, out var result) && result >= 1 && result <= servers.Length)
		{
			return servers[result - 1];
		}
		return null;
	}

	private static void OnPreServerTransfer(ref ReadonlyEventArgs<PreServerTransferEvent> args)
	{
		LoadSettings(createIfMissing: false);
		if (!settings.Enabled)
		{
			return;
		}
		int who = args.Content.Who;
		ServerContext server = args.Content.Server;
		ServerContext target = args.Content.Target;
		if (target == null)
		{
			return;
		}
		TSPlayer? tSPlayer = null;
		try
		{
			tSPlayer = TShock.Players[who];
		}
		catch
		{
		}
		if (tSPlayer == null || !tSPlayer.RealPlayer)
		{
			return;
		}
		if (!IsDropMode())
		{
			if (!settings.SendWorldSwitchFrame)
			{
				return;
			}
			string pName = tSPlayer.Name ?? "";
			string fName = server?.Name ?? "";
			string tName = target.Name;
			TShock.Log.Info($"[WorldSwitchRouter] 切换信号（signal-only，不干预）：{pName} 「{fName}」→「{tName}」", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnPreServerTransfer", 215);
			if (settings.TraceTimeline)
			{
				TShock.Log.Info($"[WorldSwitchRouter] [打点] PreServerTransfer t={DateTime.Now:HH:mm:ss.fff} who={who} {fName}->{tName} ip={tSPlayer.IP}", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnPreServerTransfer", 216);
			}
			Task.Run(async () =>
			{
				Stopwatch sw = Stopwatch.StartNew();
				bool flag = await SendWorldSwitchFrameAsync(pName, fName, tName).ConfigureAwait(continueOnCapturedContext: false);
				sw.Stop();
				if (settings.TraceTimeline)
				{
					TShock.Log.Info($"[WorldSwitchRouter] [打点] 信号帧发出 t={DateTime.Now:HH:mm:ss.fff} ok={flag} 用时={sw.ElapsedMilliseconds}ms {fName}->{tName}", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnPreServerTransfer", 221);
				}
				if (!flag)
				{
					try
					{
						TShock.Log.Warning($"[WorldSwitchRouter] 信号帧发送失败（不影响原生转移）：{pName} 「{fName}」→「{tName}」", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnPreServerTransfer", 223);
					}
					catch
					{
					}
				}
			});
		}
		else
		{
			if (settings.LoopbackOnly && !IsLoopback(tSPlayer.IP))
			{
				return;
			}
			string text = tSPlayer.UUID;
			if (string.IsNullOrWhiteSpace(text))
			{
				text = tSPlayer.Name;
			}
			if (string.IsNullOrWhiteSpace(text))
			{
				return;
			}
			pending[text] = new Pending(target.Name, DateTime.UtcNow.AddSeconds(Math.Max(5, settings.PendingTtlSeconds)));
			args.Handled = true;
			args.StopPropagation = true;
			TSPlayer p = tSPlayer;
			string playerName = tSPlayer.Name ?? "";
			string fromName = server?.Name ?? "";
			string targetName = target.Name;
			string message = settings.SwitchMessage.Replace("{世界}", targetName);
			int waitMs = Math.Max(300, settings.WaitBeforeDisconnectMs);
			bool sendFrame = settings.SendWorldSwitchFrame;
			TShock.Log.Info($"[WorldSwitchRouter] 拦截内部转移：{playerName}({tSPlayer.IP}) 「{fromName}」→「{targetName}」，按 B-2 走断开重连（待定目标已记录）", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnPreServerTransfer", 250);
			Task.Run(async () =>
			{
				_ = 1;
				try
				{
					if (sendFrame && !(await SendWorldSwitchFrameAsync(playerName, fromName, targetName).ConfigureAwait(continueOnCapturedContext: false)))
					{
						try
						{
							p.SendErrorMessage("世界切换暂时不可用（维度链路未就绪），请稍后再试。");
						}
						catch
						{
						}
						TShock.Log.Warning("[WorldSwitchRouter] 世界切换帧发送失败：" + playerName + " 的换世界已取消（未断开，玩家留在原世界）", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnPreServerTransfer", 259);
					}
					else
					{
						try
						{
							p.SendInfoMessage(message);
						}
						catch
						{
						}
						await Task.Delay(waitMs).ConfigureAwait(continueOnCapturedContext: false);
						HardDrop(p, playerName, targetName);
					}
				}
				catch (Exception ex)
				{
					try
					{
						TShock.Log.Warning("[WorldSwitchRouter] 断开玩家失败: " + ex.Message, null, null, 0, "WorldSwitchRouterPlugin.cs", "OnPreServerTransfer", 270);
					}
					catch
					{
					}
				}
			});
		}
	}

	private static void OnPostServerTransfer(ref ReadonlyNoCancelEventArgs<PostServerTransferEvent> args)
	{
		if (!settings.TraceTimeline)
		{
			return;
		}
		try
		{
			string value = "";
			try
			{
				value = TShock.Players[args.Content.Who]?.Name ?? "";
			}
			catch
			{
			}
			TShock.Log.Info($"[WorldSwitchRouter] [打点] PostServerTransfer(完成) t={DateTime.Now:HH:mm:ss.fff} who={args.Content.Who} {args.Content.From?.Name}->{args.Content.Server?.Name} player={value}", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnPostServerTransfer", 281);
		}
		catch
		{
		}
	}

	private static async Task<bool> SendWorldSwitchFrameAsync(string player, string from, string to)
	{
		_ = 1;
		try
		{
			object? obj = dimensionPlugin;
			if (obj == null)
			{
				return false;
			}
			object? obj2 = obj.GetType().GetField("chatClient", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(obj);
			if (obj2 == null)
			{
				return false;
			}
			MethodInfo? method = obj2.GetType().GetMethod("SendWorldSwitchAsync", BindingFlags.Instance | BindingFlags.Public, null, new Type[3]
			{
				typeof(string),
				typeof(string),
				typeof(string)
			}, null);
			if (method == null)
			{
				TShock.Log.Warning("[WorldSwitchRouter] 维度子插件里找不到 SendWorldSwitchAsync（Dimensions.UnifierTSL 版本过旧？）", null, null, 0, "WorldSwitchRouterPlugin.cs", "SendWorldSwitchFrameAsync", 308);
				return false;
			}
			object? obj3 = method.Invoke(obj2, new object[3] { player, from, to });
			if (obj3 is Task<bool> task)
			{
				return await task.ConfigureAwait(continueOnCapturedContext: false);
			}
			if (obj3 is Task task2)
			{
				await task2.ConfigureAwait(continueOnCapturedContext: false);
				return true;
			}
			return false;
		}
		catch (Exception ex)
		{
			try
			{
				TShock.Log.Warning("[WorldSwitchRouter] 发送世界切换帧异常: " + ex.Message, null, null, 0, "WorldSwitchRouterPlugin.cs", "SendWorldSwitchFrameAsync", 318);
			}
			catch
			{
			}
			return false;
		}
	}

	private static void HardDrop(TSPlayer player, string playerName, string worldName)
	{
		bool flag = false;
		try
		{
			player.Client.Socket.Close(player.GetCurrentServer());
			flag = true;
		}
		catch (Exception ex)
		{
			try
			{
				TShock.Log.Warning("[WorldSwitchRouter] 关闭玩家 TCP 失败: " + ex.Message, null, null, 0, "WorldSwitchRouterPlugin.cs", "HardDrop", 332);
			}
			catch
			{
			}
		}
		try
		{
			TShock.Log.Info(flag ? $"[WorldSwitchRouter] 已断开 {playerName} 与代理的 TCP（目标世界=「{worldName}」），等待代理送回后按其重连路由" : $"[WorldSwitchRouter] 未能断开 {playerName} 的 TCP（目标世界=「{worldName}」）", null, null, 0, "WorldSwitchRouterPlugin.cs", "HardDrop", 336);
		}
		catch
		{
		}
	}

	private static object SelfTest(RestRequestArgs args)
	{
		string param = GetParam(args, "player");
		string param2 = GetParam(args, "from");
		string param3 = GetParam(args, "to");
		if (string.IsNullOrWhiteSpace(param) || string.IsNullOrWhiteSpace(param3))
		{
			return new Dictionary<string, object>
			{
				["status"] = "400",
				["error"] = "需要 player 与 to 参数（from 可空）"
			};
		}
		bool result = SendWorldSwitchFrameAsync(param, param2, param3).GetAwaiter().GetResult();
		TShock.Log.Info($"[WorldSwitchRouter] 自测发帧：player={param} from={param2} to={param3} → sent={result}（bridgeLocated={dimensionPlugin != null}）", null, null, 0, "WorldSwitchRouterPlugin.cs", "SelfTest", 354);
		return new Dictionary<string, object>
		{
			["status"] = "200",
			["sent"] = result,
			["player"] = param,
			["from"] = param2,
			["to"] = param3,
			["bridgeLocated"] = dimensionPlugin != null
		};
	}

	private static string GetParam(RestRequestArgs args, string key)
	{
		try
		{
			return args.Parameters[key] ?? string.Empty;
		}
		catch
		{
			return string.Empty;
		}
	}

	private static bool IsLoopback(string? ip)
	{
		if (string.IsNullOrWhiteSpace(ip))
		{
			return false;
		}
		if (IPAddress.TryParse(ip.Trim(), out IPAddress? address))
		{
			return IPAddress.IsLoopback(address);
		}
		return false;
	}
}
