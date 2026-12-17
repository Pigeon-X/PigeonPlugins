# SilentLogin.TShock

流光工作室 · 流光-Pigeon-X

只将官方 TShock 登录阶段的两处位置恢复改为静默 style 6：SSC 初次出生校正、记忆离线位置恢复（RPPending）。沿用原生床位、团队与世界出生点解析、坐标限幅、区块发送和65包。普通传送和非登录出生校正保持原样。作用包含直连登录，不声称仅对代理连接生效。

## 使用

TSM 两服选择 SilentLogin.TShock.dll；管理员用 /silentlogin 查看 installed=True、spawnSites=1、rememberedSites=1、loginStyle=6。无需配置文件，Dispose 撤销挂钩。此 DLL 不适用于 UTSL。

## 兼容保护

仅匹配 TShockAPI.dll 885760B，SHA256 004FC0DB6140D40E2E01BB683E04F094E4384893A22BB5622D97425034E04264。同时核加载 MVID 和三个原生方法 IL，支持官方字节加载的空 Location；未知版本拒绝安装。升级 TShock 时须重新核验。

## 构建与验证

dotnet build SilentLogin.csproj -c Release -p:RuntimeRefs=<实际依赖目录>

指定 RuntimeRefs 或 TSHOCK_REFS。将 TShockAPI、TerrariaServer、OTAPI、Mono.Cecil、MonoMod.RuntimeDetour 和 MonoMod.Utils 的匹配程序集放在同一个引用目录。
