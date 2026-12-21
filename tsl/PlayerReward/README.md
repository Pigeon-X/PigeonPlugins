# PlayerReward 2.0.2 · UTSL 生存服

沿用原版 PlayerReward 的配置模型，礼包名与两字赞助头衔一致，使用 LazyAPI 注册赞助指令。普通新手包和进度奖励由 ProgressBag 处理。请只安装一个 PlayerReward，不要同时加载旧版 TShock DLL。

- `/sr list` 显示当前角色可用的赞助档、礼包编号和领取状态。
- `/sr get` 领取第一份满足条件且未领取的礼包。指定编号用 `/sr get 1`。右外拉杆执行 `/sr get`。
- 仅允许真实在线角色，且已登录账号与角色名一致。直接组取 TShock 账号的组名，以及当前连接下 CustomPlayer 已加载且处于有效期的直接组。父组、头衔、临时管理员身份不产生资格。插件不创建组，不分配资格。
- 萤火、银辉、金曜、星冕、苍穹分别对应原资格组会员、流银、流金、流星、流尊，各有普通和困难包。困难包按角色所在世界的困难模式判定。每个角色每个包限一次，三图共享。
- [配置模板](config/PlayerReward.json) 放入生存服持久目录的 `config/TShockAPI/PlayerReward.json`。只发物品，不执行额外命令。银辉普通包使用 1760、1761、1762 各一件。
- 领取记录在生存服 TShock SQLite 的 `PlayerRewardClaim`，读取兼容旧 `PlayerReward.obtained_sponsor_packs`。不使用 CustomPlayer 的 MySQL 作为领取库。领取表继续以历史名作唯一键，显示名和历史名互认，无须清表。新旧名称不可同时配置。
- 发放前核对背包空位和物品堆叠。先在事务中登记，再写入背包并同步客户端。登记后进程中断或同步失败须人工核对，不会自动重发。
- 构建和测试使用已展开的 UTSL 1.4.6.2 运行目录，其中应有 LazyAPI.dll 和 TShockAPI。测试使用临时 SQLite 文件。

```
dotnet build PlayerReward.UnifierTSL.csproj -c Release -p:UtslRuntimeDir="运行目录"
dotnet run --project tests/SponsorChecks.csproj -c Release -p:UtslRuntimeDir="运行目录"
```
