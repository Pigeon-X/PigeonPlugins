# UTSL 插件

使用 .NET 10 SDK 构建 net9.0，依赖 Terraria 1.4.6.2 对应的 UTSL 运行目录。目录中需要 `lib` 和 `plugins/TShockAPI`。通过 `UtslRuntimeDir` 或环境变量 `UTSL_RUNTIME_DIR` 选择目录。

```powershell
dotnet build tsl/EdgeStitch/EdgeStitch.csproj -c Release "-p:UtslRuntimeDir=$env:UTSL_RUNTIME_DIR"
dotnet run --project tsl/EdgeStitch/tests/EdgeStitch.Checks.csproj -c Release
dotnet build tsl/LazyAPI/LazyAPI.UnifierTSL.csproj -c Release "-p:UtslRuntimeDir=$env:UTSL_RUNTIME_DIR"
```

## 原 UTSLServerPlugin 项目

[分类与构建](UTSLServerPlugin/) 涵盖世界同步、小游戏、工具和管理功能。合集直接链接本目录的 EdgeStitch 和 CGive。

## 依赖与冲突

- [EdgeStitch](EdgeStitch/) 接管相邻世界边缘换图，旧 BoundaryTransfer 已退出。跨服务器传送由维度处理。
- [CommandTool](CommandTool/) 处理标牌、开关和区域。旧 SignCommand 已合并。
- [LazyAPI](LazyAPI/README.md) 提供占位符及公共 API。ProgressBag 按进度发放，PlayerReward 按有效赞助组发放，均需配套 LazyAPI。
- [FixTools](FixTools/) 负责生存进度和游戏规则。账号、白名单与 Bot 查询见 [PGameAPI](https://github.com/Pigeon-X/PGameAPI)。
- [Pigeon.CustomPlayer.DimensionLevel](Pigeon.CustomPlayer.DimensionLevel/) 构建时读取运行目录的 `plugins/StatusTextManager.dll`。维度子服与状态栏源码在 [PigeonDimension](https://github.com/Pigeon-X/PGameAPI/tree/main/src/PigeonDimension)。
- [VeinMiner](VeinMiner/) 使用当前世界的 UTSL 事件与 TShock 建造权限。与 TShock 版共用配置、奖励规则和玩家开关模型。

## 验证

在 EdgeStitch、CommandTool、LazyAPI、PlayerReward、SeamWorldGen 各自的 `tests` 目录执行对应测试项目。游戏服务端完整依赖由本地运行目录提供。插件目录是可选源码集合，具体启用项由管理器按服选择。
