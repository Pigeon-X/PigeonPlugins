# PigeonPlugins

独立插件按平台分为 [UTSL](tsl/) 和 [TShock](tshock/)。同一功能先检查现有插件。新功能优先并入对应项目，新增插件需先确认。

## 按功能查找

| 用途 | UTSL | TShock |
|---|---|---|
| 公共依赖与占位符 | [LazyAPI](tsl/LazyAPI/) | LazyAPI、PlaceholderAPI、Shared、SourceGen |
| 跨图与传送 | [EdgeStitch 1.3.1](tsl/EdgeStitch/)、[WorldSwitchRouter](tsl/WorldSwitchRouter/)、MapTp、TeleportRequest | MapTp、TeleportRequest、RandRespawn |
| 世界生成与建筑 | SeamWorldGen、TileHelper、CommandTool | CommandTool、SwitchCommands |
| 生存进度与奖励 | FixTools、ProgressBag、PlayerReward、CGive | FixTools、ProgressBag、PlayerReward、CGive、PerPlayerLoot、RandomFishingLoot |
| 主城与显示 | PigeonCityPolicy、Pigeon.CustomPlayer.DimensionLevel、HelpPlus | Chrome.Title、HelpPlus、Chameleon |
| 游戏规则与管理 | PeaceMode、AntiCheatingTool、VeinMiner | PeaceMode、AntiCheatingTool、VeinMiner、PersonalPermission、PlayerSpeed、VotePlus、SilentLogin |
| 增益 | 无 | PermaBuff 或 Permabuffs，二者注册相同指令，只选一个 |

## 源码归属

- [PGameAPI](https://github.com/Pigeon-X/PGameAPI/tree/main/src) 维护 Bot、两服共用的 PGameAPI.UTSL.City、CustomPlayer、维度子服插件和 StatusTextManager。
- [UnifierTSL](https://github.com/Pigeon-X/UnifierTSL/tree/main/src/Plugins) 维护 TShockAPI 和管理器配套的 ManagedLauncherShutdown。
- [UTSLServerPlugin](https://github.com/Pigeon-X/UTSLServerPlugin) 保留上游移植项目。独立插件在本库维护，EdgeStitch 使用这里的自研版。
- [UTSL-Manager](https://github.com/CNS-Team/UTSL-Manager) 固定适配的 UnifierTSL 与 OTAPI 源码提交。

## 构建

UTSL 见 [项目入口与验证](tsl/README.md)。TShock 模板默认通过 NuGet 获取依赖，也可传入 `-p:TShockRoot=<包含 bin 和 ServerPlugins 的目录>`。SilentLogin 使用 `-p:RuntimeRefs=<平铺引用目录>`。引用路径和配置示例应在本地设置，禁止将服务器密钥、世界、数据库或运行目录作为源码提交。

共享代码由项目文件的 `Compile Include` 引用。修改共享文件后，分别构建两个平台。安装时按平台选择对应 DLL。
