# LazyAPI 1.1.0 · UnifierTSL

本目录维护 PigeonPlugins 的 UTSL 共享依赖。一个 `LazyAPI.dll` 提供定时器、占位符、插件生命周期、配置、命令、REST、进度、物品工具和数据库访问。入口为 `TimingPlugin`，由 UTSL 加载一次。原生 TShock 工程仍在 [tshock/LazyAPI](../../tshock/LazyAPI/)。

## 构建和验证

在仓库根目录使用 .NET SDK 9 或更新版本。将 `UTSL_RUNTIME_DIR` 指向已解包且包含 TShockAPI 的目标 UTSL 运行目录。也可使用 MSBuild 参数 `-p:UtslRuntimeDir=...`。

```shell
dotnet build tsl/LazyAPI/LazyAPI.UnifierTSL.csproj -c Release
dotnet build tsl/ProgressBag/ProgressBag.UnifierTSL.csproj -c Release
dotnet run --project tsl/LazyAPI/tests/LazyAPI.Tests.csproj -c Release
```

- [UtslReferences.props](UtslReferences.props) 查找 `lib`、`plugins/TShockAPI` 和 `plugins/TShockAPI/lib`，同时支持 `plugins/TShockAPI.dll` 平铺布局。分开存放时可分别传入 `UtslReferenceDir`、`TShockReferenceDir`、`TShockLibraryDir`。
- [测试工程](tests/Program.cs) 使用 Windows x64 完整发行目录的 SQLite 原生库，在临时目录创建两个世界上下文、测试角色和独立数据库。测试不会连接外部服务或发放真实物品。
- 发布时将库与需要的插件 DLL 各放一份到 UTSL 的 `plugins`。宿主提供 TShockAPI、OTAPI、GetText 和 linq2db 等依赖。不要打包测试目录、上游 TShock 版 LazyAPI 或重复的占位符 DLL。

## 移植已有插件

先查现有插件能否扩展。独立插件及共享库归 [Pigeon-X/PigeonPlugins](https://github.com/Pigeon-X/PigeonPlugins)，PGameAPI 和机器人模块归 [Pigeon-X/PGameAPI](https://github.com/Pigeon-X/PGameAPI)。新增插件先沟通，不另建仓库。

1. 在 `tsl/<插件名>/` 中维护 UTSL 工程。参考 [ProgressBag 工程](../ProgressBag/ProgressBag.UnifierTSL.csproj)，在 SDK 项目中引入 `<Import Project="../LazyAPI/LazyAPI.props" />`。该文件引用本库源码工程并链接通用翻译辅助类。插件已有自己的 I18n 时在导入前设置 `LazyApiIncludeI18n=false`。
2. 用 `[PluginMetadata]` 标记具体插件类型，继承 `LazyPlugin` 并提供无参构造。用 `Initialize()` 和 `Dispose(bool)` 管理业务钩子。手工命令通过 `RegisterCommand` 注册，其他回收操作可用 `OnUnload`。旧版 `[ApiVersion]`、`ServerApi.Hooks` 和静态世界字段需要按 UTSL API 逐项改写。
3. `[Config]` 配合 `JsonConfigBase<T>`，先加载配置再注册 `[Command]` 和 `[Rest]`。一个插件程序集只放一个负责扫描的入口。命令处理器首参用 `CommandArgs`，控制台消息或权限检查使用 `ExecutorActor`。游戏内操作先检查 `args.Player`。REST 处理器首参用 `RestRequestArgs`，通过 SecureRestCommand 保留令牌校验。当前 TShockAPI 没有公开 REST 注销接口，卸载按实例移除，升级宿主时应复测。
4. 配置仍写入 `TShock.SavePath/<文件名>.<语言>.json`，语言优先读 `-culture`，再跟随 TShock。重载失败保留已生效对象。数据库使用 TShock 已解析的连接设置，每个查询或上下文使用 `using` 释放。自定义表名同时用于建表、读取和玩家记录插入。
5. 用 `player.ProgressComplete(["克眼|史王", "!血月"])` 表示两组条件同时成立。枚举列表按具体进度逐个判断。玩家换图时按当前路由与角色对象核对，无法确定世界的条件不可因取反而通过。后台代码用 `GameProgress.GetStatus(world, ProgressType.EyeOfCthulhu)`、`ItemData.ToItem(world)` 或 `LazyAPI.Utility.Utils.Eval<bool>(world, "Terraria.Main.hardMode")`。月相读取 `moonPhase`，世吞和克脑分别查图鉴。
6. 原 `TimingUtils.Delayed` 和 `Schedule` 的间隔单位仍为 60 Hz 的逻辑刻。涉及世界状态时传入目标世界和取消令牌，如 `TimingUtils.Schedule(world, 60, Update, token)`，在插件退出时取消。保留 `PlaceholderAPI.PlaceholderAPI.Instance.placeholderManager` 和 `Hooks.PreGetText`，订阅者负责成对解订阅。

[ProgressBag](../ProgressBag/source/Plugin.cs) 是移植示例。领取命令保留 `bag.use` 与 `bag.admin`，示例按角色名记录。配置中的附加命令以玩家已有权限执行。发放前先保存领取记录，命令失败时提示人工核对，以免重复发放。迁移旧配置时检查依赖管理员权限的命令。

## 来源与修改

2026-12-17 对照 [UnrealMultiple/TShockPlugin 的 LazyAPI](https://github.com/UnrealMultiple/TShockPlugin/tree/f5883aa7603515770af292d821fe987749cfa5b2/src/LazyAPI)、[ProgressBag](https://github.com/UnrealMultiple/TShockPlugin/tree/f5883aa7603515770af292d821fe987749cfa5b2/src/ProgressBag) 和 [Zykor-Club/UTSLServerPlugin](https://github.com/Zykor-Club/UTSLServerPlugin/tree/b34261fc24c303a9020d7990767f81ed366dfc3a/src)。原作者包括 cc004、UnrealMultiple 成员和少司命。上游 GPL 文本见 [LICENSE](LICENSE)，原文件中的单独许可声明保留。

Pigeon-X 在原 UTSL 定时器与占位符基础上合入上游功能，改写插件注册、世界查询、进度映射、配置重载和数据库访问。UTSL 版按枚举元数据一次编译进度判定，不依赖面向 Terraria 静态字段的 TShock 源生成器。库提供源码移植接口，现有 TShock 插件仍需适配事件、数据包和具体业务逻辑后重新编译。
