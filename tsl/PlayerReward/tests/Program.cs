using Microsoft.Data.Sqlite;
using Terraria;
using PlayerReward;
using UnifierTSL;
using UnifierTSL.Logging;
using UnifierTSL.Servers;
using System.Reflection;

var surface=new FixtureConsole();
typeof(UnifierApi).Assembly.GetType("UnifierTSL.Surface.Hosting.LauncherSurfaceConsole")!
    .GetMethod("Initialize",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)!.Invoke(null,[surface]);
Initializer.Initialize();
// CI/重定向输出无控制台句柄；仅测试中固定终端高度，避免发行版SampleServer构造读取WindowHeight失败。
using var terminalHeight=new MonoMod.RuntimeDetour.Hook(typeof(Console).GetProperty(nameof(Console.WindowHeight))!.GetMethod!,
    (Func<Func<int>,int>)(_=>50));
using var terminalWidth=new MonoMod.RuntimeDetour.Hook(typeof(Console).GetProperty(nameof(Console.WindowWidth))!.GetMethod!,
    (Func<Func<int>,int>)(_=>100));
using var terminalLeft=new MonoMod.RuntimeDetour.Hook(typeof(Console).GetProperty(nameof(Console.WindowLeft))!.GetMethod!,
    (Func<Func<int>,int>)(_=>0));
using var terminalTop=new MonoMod.RuntimeDetour.Hook(typeof(Console).GetProperty(nameof(Console.WindowTop))!.GetMethod!,
    (Func<Func<int>,int>)(_=>0));
typeof(UnifierApi).GetField("<EventHub>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic)!.SetValue(null,new EventHub());
TShockAPI.TShock.Config=new TShockAPI.Configuration.TShockConfig(new FixtureRegistrar(),"test-config");

int passed=0,failed=0;
void Check(string name,bool ok)
{
    if(ok){passed++;Console.WriteLine("PASS "+name);}
    else{failed++;Console.Error.WriteLine("FAIL "+name);}
}
var config=RewardCatalog.Load(Path.Combine(AppContext.BaseDirectory,"PlayerReward.json"));
var world=new ServerContext("测试",new FixtureWorld("测试"),new Logger());
int count=0;
var original=RewardCatalog.Load(Path.Combine(AppContext.BaseDirectory,"original.json"));
foreach(var (name,label) in new[]{("会员","萤火"),("流银","银辉"),("流金","金曜"),("流星","星冕"),("流尊","苍穹")}){
    var groups=new HashSet<string>{name};
    var normal=RewardCatalog.Filter(config.SponsorPacks,groups,false,false);
    var hard=RewardCatalog.Filter(config.SponsorPacks,groups,true,false);
    Check(name+" 普通与困难筛选",normal.Count==1 && normal.Single().Name==label && hard.Count==2 && hard.Last().Name==label+"(困难)");
}
Check("普通组和管理员不会因权限获得赞助资格",RewardCatalog.Filter(config.SponsorPacks,new HashSet<string>{"default","superadmin"},true,false).Count==0);
foreach(var pack in config.SponsorPacks) {
    var orig=original.SponsorPacks.Single(x=>x.Name==SponsorStore.ClaimKey(pack.Name));
    var expected=orig.Items.ToArray();
    if(pack.Name=="银辉"){if(expected[2].Id!=1760)throw new Exception("source");expected[2]=new RewardItem(1762,1,0);}
    Check(pack.Name+" 内容与确认清单一致，无额外命令",pack.Items.SequenceEqual(expected)&&pack.Commands.Count==0&&pack.Groups.SetEquals(orig.Groups));
    foreach(var spec in pack.Items){
        var item=new Item(); item.netDefaults(world,spec.Id);
        if(item.type!=spec.Id || spec.Stack>item.maxStack || spec.Prefix!=0) throw new Exception("物品异常 "+spec.Id);
        count++;
    }
}
Check("61 项物品堆叠有效", count==61);
SQLitePCL.Batteries_V2.Init();string file=Path.Combine(Path.GetTempPath(),"PR-"+Guid.NewGuid().ToString("N")+".sqlite");
using (var db=new SqliteConnection($"Data Source={file};Pooling=False")){
    db.Open();using var cmd=db.CreateCommand();cmd.CommandText="CREATE TABLE PlayerReward(Name TEXT,obtained_sponsor_packs TEXT);INSERT INTO PlayerReward VALUES ('Lab','会员,流银')";cmd.ExecuteNonQuery();
}
var store=new SponsorStore(file);
Check("兼容旧 PlayerReward 表，阻止历史重复领取",!store.TryClaim("lab","会员")&&!store.TryClaim("Lab","流银"));
Check("旧表历史名同时锁定新包名",!store.TryClaim("Lab","萤火")&&!store.TryClaim("Lab","银辉"));
foreach (var pack in config.SponsorPacks)
{
    var oldName=SponsorStore.ClaimKey(pack.Name);
    Check(pack.Name+" 旧记录阻止新包重复领取",store.TryClaim("旧记录",oldName) && !store.TryClaim("旧记录",pack.Name));
    Check(pack.Name+" 新领取兼容旧记录",store.TryClaim("新记录",pack.Name) && !new SponsorStore(file).TryClaim("新记录",oldName));
}
int wins=0;
Parallel.For(0,12,i=>{if(store.TryClaim("Lab", i%2==0?"流金":"金曜"))Interlocked.Increment(ref wins);});
Check("12 次并发仅登记一次",wins==1);
Check("重启后拒绝重复，角色与困难包相互独立",!new SponsorStore(file).TryClaim("LAB","流金") && store.TryClaim("Lab","流金(困难)") && store.TryClaim("Lab2","流金"));
File.Delete(file);
Console.WriteLine($"PASS {passed}, FAIL {failed}");return failed;