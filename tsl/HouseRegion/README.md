# 生存三图 HouseRegion

本项目沿用旧 TsWeb HouseRegion 的圈地、共有者和使用者指令。实现基于 UTSL 的世界事件、TShockAPI 的建造判定和 EdgeStitch 的落点确认。只在生存服选择此插件。旧版 TShock HouseRegion 不可同时加载。

## 玩家操作

1. 输入 `/h c 1`，敲击第一个角。输入 `/h c 2`，敲击对角。
2. 输入 `/h add 屋名` 或 `/h c 屋名`。宽、高各 10～120 格，包含两端。每个角色三图合计 3 处，屋名跨图唯一。切图后重新选点。
3. 站在屋里输入 `/h 传送点`。在任一生存主图使用 `/h tp 屋名` 回到该图该位置。未设置或原位置被堵时，只在房屋内寻找可站立位置。
4. 输入 `/h list` 查看自己能用的房屋。`/h info 屋名` 查看详情。`/h name` 后敲图块可查询归属。

`/house` 和 `/h` 通用。房主用 `/h addowner 玩家 屋名` 和 `/h delowner 玩家 屋名` 管理共有者。房主及共有者用 `/h adduser 玩家 屋名` 和 `/h deluser 玩家 屋名` 管理成员。共有者可以设传送点，成员可以建造和传送。普通玩家只能管理已授权的房屋。`house.admin` 只供管理人员使用。

房主用 `/h 传送 屋名 1` 公开传送，`0` 关闭。公开传送不授予建造、容器或机关权限。重选两点后可用 `/h redefine 屋名` 重划本人房屋，重划会清空原传送点。`/h delete 屋名 确认` 解除保护，保留建筑。

## 部署与存档

需要配套 EdgeStitch 1.5.0 以及按当前世界过滤建造权限的 UTSL TShockAPI。默认允许已登录的生存角色使用。普通权限继续受 TShock 建造限制、既有区域和出生建筑保护约束。房屋记录以地图 UniqueId 和本服账号 ID 关联。地图原地换季或重置账号前，离线备份并按赛季归档 `config/TShockAPI/HouseRegion/houses.json`，避免旧房屋占用数量或旧账号编号重新分配。

配置世界链顺序为西、中、东。魔法海螺由 EdgeStitch 的 `魔法海螺跨图` 开关单独控制。恶魔海螺、地狱模式和里世界不走三图海岸路由。

```powershell
dotnet build tsl/HouseRegion -c Release "-p:UtslRuntimeDir=$env:UTSL_RUNTIME_DIR"
dotnet run --project tsl/HouseRegion/tests -c Release
```

本版不导入单图旧房屋库，未包含旧版建筑导入导出或全部独立权限开关。
