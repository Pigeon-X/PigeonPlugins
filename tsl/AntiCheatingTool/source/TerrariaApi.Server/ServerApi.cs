using System;
using AntiCheatingTool;
using TShockAPI.Hooks;
using TrProtocol;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;

namespace TerrariaApi.Server;

public static class ServerApi
{
	public static class Hooks
	{
		public static readonly HookManager<JoinEventArgs> ServerJoin = new HookManager<JoinEventArgs>();

		public static readonly HookManager<LeaveEventArgs> ServerLeave = new HookManager<LeaveEventArgs>();

		public static readonly HookManager<GetDataEventArgs> NetGetData = new HookManager<GetDataEventArgs>();

		public static readonly HookManager<NpcStrikeEventArgs> NpcStrike = new HookManager<NpcStrikeEventArgs>();

		public static readonly HookManager<ProjectileAiUpdateEventArgs> ProjectileAIUpdate = new HookManager<ProjectileAiUpdateEventArgs>();

		public static readonly HookManager<ServerEvent> GamePostInitialize = new HookManager<ServerEvent>();

		public static readonly HookManager<ServerChatEventArgs> ServerChat = new HookManager<ServerChatEventArgs>();

		public static readonly HookManager<GreetPlayerEventArgs> NetGreetPlayer = new HookManager<GreetPlayerEventArgs>();
	}

	static ServerApi()
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Expected Obj, but got Unknown
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_002c: Expected Obj, but got Unknown
		PlayerHooks.PlayerPostLogin += (PlayerPostLoginEventArgs args) =>
		{
			if (((args != null) ? args.Player : null) != null)
			{
				Hooks.ServerJoin.Invoke(new JoinEventArgs
				{
					Who = args.Player.Index
				});
			}
		};
		PlayerHooks.PlayerLogout += (PlayerLogoutEventArgs args) =>
		{
			if (((args != null) ? args.Player : null) != null)
			{
				Hooks.ServerLeave.Invoke(new LeaveEventArgs
				{
					Who = args.Player.Index
				});
			}
		};
		NetPacketHandler.ProcessPacketEvent.Register((ReadonlyEventDelegate<ProcessPacketEvent>)OnRawPacket, (HandlerPriority)0, (FilterEventOption)1);
		UnifierApi.EventHub.Game.GamePostInitialize.Register((ReadonlyEventNoCancelDelegate<ServerEvent>)OnGamePostInitialize, (HandlerPriority)50);
	}

	private static void OnGamePostInitialize(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		Hooks.GamePostInitialize.Invoke(args.Content);
	}

	private static void OnRawPacket(ref ReadonlyEventArgs<ProcessPacketEvent> args)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Invalid comparison between Unknown and I4
		ProcessPacketEvent content = args.Content;
		if ((int)content.EventType != 1)
		{
			return;
		}
		ReadOnlySpan<byte> rawData = content.RawData;
		if (rawData.Length >= 3)
		{
			CompatMessageBuffer msg = new CompatMessageBuffer
			{
				readBuffer = rawData.ToArray(),
				whoAmI = content.Who
			};
			GetDataEventArgs e = new GetDataEventArgs
			{
				Msg = msg,
				MsgID = (MessageID)rawData[0],
				Index = 1,
				Length = rawData.Length - 1
			};
			bool itemDropHandled = CompatGetDataHandlers.TryInvokeFromPacket(msg.readBuffer, content.Who);
			Hooks.NetGetData.Invoke(e);
			if (itemDropHandled || e.Handled)
			{
				args.Handled = true;
			}
		}
	}
}
