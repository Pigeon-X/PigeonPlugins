using Pigeon.Rewards;
using Terraria;
using Terraria.ID;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Plugins;

namespace PlayerReward;

[PluginMetadata("PlayerReward","2.0.3","LaoSparrow / Pigeon-X","纯净生存赞助礼包")]
public sealed class PlayerRewardPlugin : RewardPlugin, IHotReloadPlugin
{
    private RewardCatalog catalog=null!;
    private SponsorStore store=null!;
    private readonly object gate=new();

    protected override string ConfigPath => Path.Combine(TShock.SavePath,"PlayerReward.json");
    protected override void ValidateExisting() => Load(create: false);

    private void Load(bool create)
    {
        var cfg=TShock.Config.GlobalSettings;
        if(!string.Equals(cfg.StorageType,"sqlite",StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrWhiteSpace(cfg.SqliteConnectionString))
            throw new InvalidOperationException("请核对 TShock SQLite 存储路径。未启用赞助领取。");
        catalog=RewardCatalog.Load(ConfigPath);
        if(catalog.SponsorPacks.Select(p=>SponsorStore.ClaimKey(p.Name)).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=catalog.SponsorPacks.Count)
            throw new InvalidDataException("同一赞助礼包重复配置，请核对新旧包名。");
        if(catalog.PlayerPacks.Count!=0 || catalog.SponsorPacks.Count==0 ||
            catalog.SponsorPacks.Any(p=>p.Commands.Count!=0 || p.Items.Count is 0 or >50 ||
                p.Items.Any(i=>i.Id>=ItemID.Count || i.Prefix!=0) ||
                p.Groups.Any(g=>g is not ("会员" or "流银" or "流金" or "流星" or "流尊"))))
            throw new InvalidDataException("仅支持五档赞助物品包，禁止普通礼包、前缀和附加命令。");
        store=new SponsorStore(Path.GetFullPath(Path.Combine(TShock.SavePath,cfg.SqliteDBPath)),create);
    }

    public override void Initialize()
    {
        Load(create: !IsHandoff);
        Publish(new Command(Sponsor,"sr","赞助礼包") { AllowServer=false,HelpText="/sr list 查看资格，/sr get [编号] 领取" });
        UnifierApi.Logger.Info($"[PlayerReward] 已启用 {catalog.SponsorPacks.Count} 个赞助包，仅注册 /sr、/赞助礼包。");
    }

    private static bool Current(TSPlayer p) =>
        p.RealPlayer && p.Active && p.IsLoggedIn && p.FinishedHandshake && p.Account!=null &&
        p.Account.Name==p.Name && !string.IsNullOrWhiteSpace(p.Name) &&
        p.Index>=0 && p.Index<TShock.Players.Length && ReferenceEquals(TShock.Players[p.Index],p);

    private void Sponsor(CommandArgs args)
    {
        using var request = BeginRequest();
        if(request == null || args.Player is not {} player) return;
        if(!Current(player)) { player.SendErrorMessage("请先登录当前角色。"); return; }
        var parameters=args.Parameters;
        string verb=parameters.Count==0?"list":parameters[0].ToLowerInvariant();
        if(verb is not ("list" or "get") || parameters.Count>(verb=="list"?1:2))
        {
            player.SendInfoMessage("/sr list 查看资格，/sr get [编号] 领取赞助礼包。");
            return;
        }
        bool recorded=false;
        try
        {
            lock(gate)
            {
                if(!Current(player) || player.GetCurrentServer() is not {} world || !world.IsRunning) return;
                var account=player.Account!.Name;
                var packs=RewardCatalog.Filter(catalog.SponsorPacks,SponsorGroups.Active(player),
                    world.Main.hardMode,catalog.Config.HardModeReplacesNormal);
                if(packs.Count==0)
                {
                    player.SendInfoMessage("当前角色暂无有效赞助资格。普通进度礼包请用 /礼包 list 查看。");
                    return;
                }
                var claimed=store.Read(account);
                if(verb=="list")
                {
                    player.SendInfoMessage("赞助礼包 · /sr get 编号\n"+string.Join("\n",packs.Select((p,i)=>
                        $"{i+1}. {p.Name}　{(claimed.Contains(p.Name)?"已领取":"可领取")}")));
                    return;
                }
                RuntimePack? pack;
                if(parameters.Count==2)
                {
                    if(!int.TryParse(parameters[1],out int id)||id<1||id>packs.Count)
                    { player.SendErrorMessage("编号无效，请使用 /sr list 查看。");return; }
                    pack=packs[id-1];
                }
                else pack=packs.FirstOrDefault(p=>!claimed.Contains(p.Name));
                if(pack is null || claimed.Contains(pack.Name))
                { player.SendInfoMessage("当前赞助礼包已领取，每个角色每份限领一次。");return; }
                var inv=player.TPlayer.inventory;
                var slots=Enumerable.Range(0,50).Where(i=>inv[i].type==0).Take(pack.Items.Count).ToArray();
                if(slots.Length<pack.Items.Count)
                {player.SendErrorMessage($"请先在背包留出 {pack.Items.Count} 个空位。");return;}
                var items=pack.Items.Select(spec=>{
                    var item=new Item();
                    item.netDefaults(world,spec.Id);
                    if(item.type!=spec.Id || item.maxStack<spec.Stack) throw new InvalidDataException("无效物品或堆叠数量");
                    item.stack=spec.Stack;
                    return item;
                }).ToArray();
                if(!Current(player)||player.Account!.Name!=account||player.GetCurrentServer()!=world
                    ||!ReferenceEquals(inv,player.TPlayer.inventory)||slots.Any(i=>inv[i].type!=0)
                    ||!pack.Groups.Overlaps(SponsorGroups.Active(player))) return;
                if(!store.TryClaim(account,pack.Name))
                {player.SendInfoMessage("该赞助礼包已领取。");return;}
                recorded=true;
                for(int i=0;i<slots.Length;i++) inv[slots[i]]=items[i];
                foreach(var slot in slots) world.NetMessage.SendData(MessageID.SyncEquipment,player.Index,-1,null,player.Index,slot);
                player.SendSuccessMessage($"成功领取赞助礼包【{pack.Name}】。");
            }
        }
        catch(Exception ex)
        {
            UnifierApi.Logger.Warning($"[PlayerReward] 赞助领取失败，已登记={recorded}，{ex.GetType().Name}");
            if(Current(player)) player.SendErrorMessage(recorded?"礼包已登记，请联系管理员核对物品。":"暂时无法核对赞助奖励，请稍后再试。");
        }
    }
}
