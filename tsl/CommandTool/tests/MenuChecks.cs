using System.Reflection;
using CommandTool;
using TShockAPI;
using Terraria.DataStructures;
using Terraria.Net;
using TrProtocol.NetPackets;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;

internal static class MenuChecks
{
    private delegate void ChatHandler(ref ReadonlyEventArgs<MessageEvent> args);

    internal static unsafe void Run(ServerContext server, TSPlayer player, List<string> messages, Action<string,bool> check)
    {
        var path = Path.Combine(Path.GetTempPath(), "CommandTool.Menu-" + Guid.NewGuid().ToString("N"), "CommandTool.v2.json");
        var plugin = new CommandToolPlugin();
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(CommandToolPlugin).GetField("_running",flags)!.SetValue(plugin,true);
        typeof(CommandToolPlugin).GetField("_handle",flags)!.SetValue(plugin,new FixtureConfig<ToolConfig>(path));
        var chat = typeof(CommandToolPlugin).GetMethod("OnHidden",flags)!.CreateDelegate<ChatHandler>(plugin);
        string Send(string text)
        {
            messages.Clear();
            var msg = new MessageEvent(new MessageSender(server,(byte)player.Index), text, text);
            var args = new ReadonlyEventArgs<MessageEvent>(in msg);
            chat(ref args);
            if (!args.Handled || !args.StopPropagation) throw new Exception("管理命令未被拦截 " + text);
            return string.Join("\n",messages);
        }

        var hit=typeof(CommandToolPlugin).GetMethod("OnSwitch",flags)!.CreateDelegate<ReceivePacket<HitSwitch>>(plugin);
        var sign=typeof(CommandToolPlugin).GetMethod("OnSignClick",flags)!.CreateDelegate<ReceivePacket<RequestReadSign>>(plugin);
        string Click(bool isSign=false)
        {
            messages.Clear();
            var info=new ReceiveBytesInfo(UnifiedServerCoordinator.clientSenders[player.Index],server.PacketReceiver,null,null);
            if(isSign)
            {
                var packet=new ReceivePacketEvent<RequestReadSign>(in info){Packet=new(){Position=new Point16(110,100)}};
                sign(ref packet);
            }
            else
            {
                var packet=new ReceivePacketEvent<HitSwitch>(in info){Packet=new(){Position=new Point16(101,101)}};
                hit(ref packet);
            }
            return string.Join("\n",messages);
        }
        ToolConfig Read()=>ToolConfigStore.Read(path);
        var group = player.Group;
        try
        {
            check("权限 普通玩家不能查看菜单",Send("/工具").Contains("无权"));
            player.Group = new Group("manager",permissions:"commandtool.admin");
            var menu = Send("/工具");
            check("菜单 总入口列出三类",new[]{"开关","标牌","区域"}.All(k=>menu.Contains("/工具 "+k)));
            foreach (var kind in new[]{"开关","区域","标牌"})
            {
                var sub=Send("/工具 "+kind);
                check("菜单 "+kind+" 分类示例与取消",sub.Contains("/工具 "+kind+" 列表")
                    && sub.Contains(kind=="区域"?"点1":"点击") && sub.Contains("取消"));
            }
            check("菜单 不写配置且不自动选中",!File.Exists(path) && Click()=="" && Click(true)=="");
            check("分类 开关缺少选择提示下一步",Send("/工具 开关 添加 /rules").Contains("/工具 开关 选择"));
            check("分类 开关选中后引导添加",Send("/工具 开关 选择").Contains("拉杆") && Click().Contains("开关 添加"));
            check("分类 标牌不能操作开关草稿", Send("/工具 标牌 添加 /other").Contains("开关"));
            Send("/工具 开关 添加 /rules");
            check("分类 查看所选草稿",Send("/工具 开关 查看").Contains("/rules"));
            Send("/工具 开关 冷却 3");
            Send("/工具 开关 完成");
            if(!File.Exists(path)) throw new Exception("未生成绑定");
            var lever=Read().Switches.Single();
            check("分类 拉杆四格归一保存",lever.X==100 && lever.Y==100 && lever.CooldownMs==3000
                && lever.Actions.Single().Command=="/rules" && !lever.Actions.Single().AsAdmin);
            Send("/工具 标牌 选择");
            check("分类 标牌点击显示下一步",Click(true).Contains("标牌 添加"));
            Send("/工具 标牌 添加 /help"); Send("/工具 标牌 取消");
            check("分类 取消不写入标牌",Read().Signs.Count==0);
            Send("/标牌"); Click(true); Send("/工具 添加 /help"); Send("/工具 完成");
            var notice=Read().Signs.Single();
            check("分类 老别名点击与无分类完成仍生效",notice.Text=="命令标牌" && notice.Actions.Single().Command=="/help");
            var list=Send("/工具 开关 列表");
            check("分类 列表只显示开关和位置",list.Contains(lever.Id) && list.Contains("100,100") && !list.Contains(notice.Id));
            check("分类 查看动作及冷却",Send("/工具 开关 查看 "+lever.Id).Contains("/rules"));
            Send("/工具 标牌 禁用 "+lever.Id); Send("/工具 开关 删除 "+notice.Id);
            check("分类 跨类修改和删除均拒绝",Read().Switches.Single().Enabled && Read().Signs.Count==1);
            Send("/工具 开关 禁用 "+lever.Id);
            check("分类 按ID禁用",!Read().Switches.Single().Enabled);
            Send("/工具 开关 启用 "+lever.Id);
            check("分类 按ID启用",Read().Switches.Single().Enabled);
            check("分类 无效页码有纠正",Send("/工具 开关 列表 9").Contains("列表 1"));
            check("分类 错误操作引导回本类",Send("/工具 区域 中心").Contains("/工具 区域"));
            check("分类 未选首角给出点1",Send("/工具 区域 点2").Contains("点1"));
            var first=Send("/工具 区域 点1");
            check("分类 点1给出对角和取消提示",first.Contains("点2") && first.Contains("取消"));
            check("分类 点2给出建立示例",Send("/工具 区域 点2").Contains("建立"));
            check("分类 建立后提示实际ID",Send("/工具 区域 建立 42 1.5").Contains("指令 42"));
            check("分类 零动作错误可纠正",Send("/工具 区域 删除动作 42 1").Contains("没有") && Read().Regions.Single().Actions.Count==0);
            Send("/工具 区域 指令 42 /rules");
            Send("/工具 区域 添加 42 /help");
            check("分类 区域详情包含序号和停留时间",Send("/工具 区域 查看 42").Contains("2. /help") && Read().Regions.Single().DwellMs==1500);
            check("分类 区域脚下查询",Send("/工具 区域 查看").Contains("42"));
            Send("/工具 区域 删除动作 42 1");
            check("分类 区域删一条保留另一条",Read().Regions.Single().Actions.Select(a=>a.Command).SequenceEqual(["/help"]));
            Send("/工具 区域 禁用 42"); Send("/工具 区域 启用 42");
            check("分类 区域禁止自绑定",Send("/工具 区域 指令 42 /工具 删除 42").Contains("管理") && Read().Regions.Single().Enabled);
            Send("/工具 区域 删除 42");
            check("分类 数字区域ID删除不影响实体",Read().Regions.Count==0 && Read().Signs.Count==1 && Read().Switches.Count==1);
            var foot=Send("/ctregion area1 2x3");
            check("分类 占位模式给出下一步",foot.Contains("占位2") && Send("/ctregion area2").Contains("建立"));
            Send("/工具 区域 取消");
            check("分类 取消区域后无法误建",Send("/工具 区域 建立 无效").Contains("点1") && Read().Regions.Count==0);
            Send("/kg"); Click(); Send("/工具 开关 添加 /help"); Send("/工具 开关 删除 1");
            check("分类 草稿删动作不立即改配置",Read().Switches.Single().Actions.Single().Command=="/rules");
            Send("/工具 开关 取消");
            player.Group=new Group("member");
            var before=File.ReadAllBytes(path);
            foreach(var text in new[]{"/工具 开关 选择","/工具 标牌 列表","/工具 区域 点1","/kg","/sc","/ctregion 点1","/commandtool 删除 "+lever.Id})
                check("权限 普通玩家拒绝 "+text,Send(text).Contains("无权"));
            player.Group=new Group("binder",permissions:"signcommand.bind");
            check("权限 旧标牌权限仅可查看本类列表",Send("/sc list").Contains(notice.Id) && !Send("/sc list").Contains(lever.Id));
            check("权限 旧权限不允许按ID或跨类操作",Send("/sc 删除绑定 "+notice.Id).Contains("兼容权限")
                && Send("/sc 区域 点1").Contains("兼容权限") && Send("/工具 标牌").Contains("无权"));
            check("权限 旧标牌选择后提示可用别名",Send("/sc").Contains("/标牌") && Click(true).Contains("/标牌 添加"));
            Send("/sc 取消");
            player.Group=new Group("switch-binder",permissions:"开关");
            check("权限 旧开关权限仍可选择且不可禁用",Send("/kg").Contains("拉杆") && Click().Contains("/开关 添加")
                && Send("/kg 禁用 "+lever.Id).Contains("兼容权限") && Send("/kg 提权 true").Contains("暂存"));
            Send("/kg 取消");
            check("权限 被拒操作及取消不写配置",before.SequenceEqual(File.ReadAllBytes(path)));
            player.Group=new Group("manager",permissions:"commandtool.admin");
            Send("/工具 开关 删除绑定 "+lever.Id);
            Send("/工具 标牌 选择"); Click(true); Send("/工具 标牌 删除");
            check("分类 按ID删除开关和按选中删除标牌",Read().Switches.Count+Read().Signs.Count==0);

            // 2.5.1 的 v2 动作没有“回复触发玩家”。覆盖保存时保留原有顺序、权限和冷却。
            const string legacy="""
                {"配置版本":2,"管理权限":"fixture.manage","开关":[
                    {"ID":"旧 拉杆","世界":"来源","X":100,"Y":100,"冷却_毫秒":1200,"使用权限":"fixture.use",
                     "动作":[{"指令":"/rules","临时权限":"rules.read","限定用户组":"member"}]},
                    {"ID":"other","世界":"来源","X":105,"Y":100,"启用":false,"动作":[{"指令":"/help"}]}
                ],"迁移记录":["旧记录"]}
                """;
            File.WriteAllText(path,legacy);
            Send("/工具 重载");
            check("权限 自定义管理权限生效",Send("/工具").Contains("无权"));
            player.Group=new Group("custom",permissions:"fixture.manage");
            check("分类 带空格ID兼容旧数据且查看不改写",Send("/commandtool 开关 查看 \"旧 拉杆\"").Contains("/rules")
                && File.ReadAllText(path)==legacy);
            Send("/工具 开关 选择");
            check("分类 点错种类提示重新点击",Click(true).Contains("开关"));
            Click();
            Send("/工具 开关 添加 /help"); Send("/工具 开关 完成");
            var saved=Read();
            var old=saved.Switches.Single(s=>s.Id=="旧 拉杆");
            check("分类 2.5.1 数据编辑保持顺序和权限",saved.Switches[0]==old && saved.MigrationNotes.Single()=="旧记录"
                && old.UsePermission=="fixture.use" && old.CooldownMs==1200 && old.Actions.Count==2
                && old.Actions[0] is {Command:"/rules",GrantPermission:"rules.read",RequireGroup:"member",ReplyToPlayer:false,AsAdmin:false}
                && old.Actions[1] is {Command:"/help",AsAdmin:false} && !saved.Switches.Single(s=>s.Id=="other").Enabled);
            Send("/工具 区域 点1");
            var established=Send("/工具 区域 建立 \"城 门\"");
            check("分类 区域示例正确引用带空格的ID",established.Contains("指令 \"城 门\" /rules"));
            Send("/工具 区域 指令 \"城 门\" /echo \"hello world\"");
            check("分类 多参数指令保留带空格的参数",Read().Regions.Single().Actions.Single().Command=="/echo \"hello world\"");
            Send("/工具 删除 \"城 门\"");
            check("分类 全局删除命令仍可用",Read().Regions.Count==0);
            check("分类 拒绝多余删除参数",Send("/工具 开关 选择").Contains("拉杆") && Click().Contains("开关")
                && Send("/工具 开关 删除 1 2").Contains("序号") && Send("/工具 开关 查看").Contains("/rules"));
            check("分类 删除动作缺序号不能解绑",Send("/工具 开关 删除动作").Contains("序号") && Read().Switches.Count==2);
            Send("/工具 开关 删除动作 1");
            check("分类 统一删除动作语法",!Send("/工具 开关 查看").Contains("/rules") && Read().Switches[0].Actions.Count==2);
            Send("/工具 取消");
            for(int n=1;n<=7;n++)
            {
                Send("/工具 区域 点1");
                Send("/工具 区域 建立 R"+n);
            }
            var pageOne=Send("/工具 区域 列表");
            var pageTwo=Send("/工具 区域 列表 2");
            check("分类 列表下一页不重复不混入其他类",pageOne.Contains("列表 2") && !pageOne.Contains("R7")
                && pageTwo.Contains("R7") && !pageTwo.Contains("R6") && !pageTwo.Contains("旧 拉杆"));
            Send("/工具 区域 点1");
            check("分类 重名后不必重新选点",Send("/工具 区域 建立 R1").Contains("已保留")
                && Send("/工具 区域 建立 改名").Contains("已建立"));
            Send("/工具 开关 禁用 \"旧 拉杆\"");
            Send("/工具 开关 选择"); Click(); Send("/工具 开关 冷却 2"); Send("/工具 开关 完成");
            check("分类 编辑禁用项不复制或启用",Read().Switches.Count==2 && Read().Switches[0] is {Enabled:false,CooldownMs:2000});
        }
        finally
        {
            player.Group=group;
        }
    }
}
