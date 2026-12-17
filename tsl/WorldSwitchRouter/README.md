# WorldSwitchRouter 0.4.2

15-UTSL 维护的同服世界路由。默认设置为 signal-only，使用命名的默认世界。跨服务器传送和回城命令由维度代理负责。

## 源码来源

原维护目录缺失，使用 ILSpy 从已有 15-UTSL 发布件恢复 C#。源 DLL 大小为 26624 字节，SHA256 为 `C9E11D8DB24DE9559D5C98BEE800702F698982AC1E0116D0895AB5A222BABB17`。保留插件元数据版本 0.4.2 和程序集版本 0.1.0。移除旧编译机器路径，按 Terraria 1.4.6.2 的 OTAPI 接口在 Close 时传入玩家所在世界。

## 验证范围

设置 `UTSL_RUNTIME_DIR` 后运行 `dotnet run --project tests/RouterChecks.csproj -c Release`。可在命令尾部加 `-- <原发布件路径>` 复核原件。测试覆盖 21 种模式与配置组合和 5 种回环判定。

编译和策略测试不覆盖重连、游戏握手或角色落点。恢复源码不代表与旧二进制逐字节相同。
