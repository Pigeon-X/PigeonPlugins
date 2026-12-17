# UTSLServerPlugin

从 Pigeon-X/UTSLServerPlugin 的 87eb413f2e8481851bc6ca0f03411dac89883495 整合。原项目 Zykor-Club/UTSLServerPlugin，保留 [GPL-3.0](LICENSE)、作者和各插件说明。后续维护及提交使用 Pigeon-X/PigeonPlugins。原库的仓库管理、发布和部署脚本不参与本库构建。

## 目录

- 跨图与同步有 [EdgeStitch](../EdgeStitch/)、WorldChainSync、WorldCommandChannel。
- 世界与小游戏有 AutoResetPlus、GenerateMap、MiniGameCore、MiniGameCore.Abstractions、VirtualWorldCore、VirtualWorldCore.Abstractions、MyPotWorld、Parkour、BossArena。
- 规则和指令有 AutoAirItem、AutoTeam、BanNpc、BetterBack、BossCommandExecutor、[CGive](../CGive/source/)、ConsoleSql、DeathDrop、DonotFuck、GroupBlacklist、ItemPool。
- 广播与媒体有 AutoBroadcast、CustomDeathMessages、ItemHeldMessage、MidiPlayer、RuYouMusic。
- [src/Shared](src/Shared/) 由项目共享编译。RuYouMusic 的可选客户端、离线自检与网关在插件子目录，未加入服务端解决方案。

## 构建

使用 .NET 10 SDK，目标 net9.0。UTSL-Manager 的 external/UnifierTSL 固定 Pigeon-X/UnifierTSL 提交 0805e0a25480eed2e07b83630e1b7cc41fc9ebfd。将 UTSL_SOURCE 指向该检出目录，UTSL_RUNTIME_DIR 指向含 lib 和 plugins/TShockAPI 的实例引用目录。以下命令在 PigeonPlugins 根目录执行。

~~~powershell
dotnet build tsl/UTSLServerPlugin/Plugin.slnx -c Release "-p:UnifierTSLRepo=$env:UTSL_SOURCE" "-p:UtslRuntimeDir=$env:UTSL_RUNTIME_DIR"
dotnet run --project tsl/EdgeStitch/tests/EdgeStitch.Checks.csproj -c Release
~~~

若运行库已包含公开的 HeadlessServerSurfaceConsole 和 TShockConsoleCommand，可省略 UnifierTSLRepo。26 个迁入项目按项目名分别输出到 out/Release。另两个项目沿用原目录 bin/Release。

## 重复功能

- 解决方案直接引用自研 EdgeStitch 1.3.1 和 CGive 1.0.1.2。每个程序集只装一份。
- CGive 使用独立 SQLite。原移植版的 TShock 数据表与仓库查询不随本次整合启用，不迁移旧数据。
- 插件按服选用。AutoResetPlus 涉及世界重建，ConsoleSql 和 WorldCommandChannel 涉及管理权限，安装前单独核对配置。