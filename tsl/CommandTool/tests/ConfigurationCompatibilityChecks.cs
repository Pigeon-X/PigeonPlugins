using System.Security.Cryptography;
using CommandTool;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class ConfigurationCompatibilityChecks
{
    internal static int Run()
    {
        int passed=0,failed=0;
        void Check(string name,bool success)
        {
            if(success){passed++;Console.WriteLine("PASS "+name);}
            else{failed++;Console.Error.WriteLine("FAIL "+name);}
        }
        string directory=Path.Combine(Environment.GetEnvironmentVariable("COMMANDTOOL_TEST_ARTIFACT_DIR")??Path.GetTempPath(),
            "CommandTool.Compatibility-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path=Path.Combine(directory,"CommandTool.v2.json");
        void Reject(string name,string json)
        {
            File.WriteAllText(path,json);
            try{ToolConfigStore.Read(path);Check(name,false);}
            catch(Exception ex) when(ex is ArgumentException or JsonException)
            {Check(name,File.ReadAllText(path)==json);Console.WriteLine("DIAGNOSTIC "+ex.Message);}
        }
        try
        {
            var assemblies = new[]
            {
                (Assembly: typeof(ToolConfig).Assembly, Name: "CommandTool", Bytes: 96768L, Hash: "9825C87E56CA34F973DABB2BC46A6CEF347C068D5DE0C12F8AC86BD735257855"),
                (Assembly: typeof(UnifierTSL.UnifierApi).Assembly, Name: "UnifierTSL", Bytes: 1526784L, Hash: "9E1E08F1DF4050828D3A058FADC91309DC2C4A6A89A6767DE2D2D6D4BFF4E48B"),
                (Assembly: typeof(TShockAPI.Commands).Assembly, Name: "TShockAPI", Bytes: 1300992L, Hash: "045B13ED39F4F7D0D8E891E1EDC523E09AD58E43DEB4E15BD476FB552A8A030E")
            };
            var assemblyAudit = assemblies.Select(item =>
            {
                byte[] bytes = File.ReadAllBytes(item.Assembly.Location);
                string hash = Convert.ToHexString(SHA256.HashData(bytes));
                bool matches = bytes.LongLength == item.Bytes && hash == item.Hash;
                Console.WriteLine($"LOADED_ASSEMBLY {item.Name} / {item.Assembly.Location} / {bytes.Length}B / {hash}");
                Check("实际加载程序集字节匹配现役：" + item.Name, matches);
                return new { item.Name, Path = item.Assembly.Location, Bytes = bytes.LongLength, SHA256 = hash, Matches = matches };
            }).ToArray();
            Reject("缺版本：旧模式不自动当作v2","{\"Enable\":true,\"SwitchCommandList\":{}}");
            Reject("缺版本：空对象仍拒绝","{}");
            Reject("缺版本：仅一类数组不足以识别v2","{\"开关\":[]}");
            Reject("缺版本：错误数组类型不推断v2","{\"标牌\":[],\"开关\":{},\"区域\":[]}");
            foreach(string version in new[]{"1","3","null","\"2\""})
                Reject("显式错误版本不覆盖 ["+version+"]","{\"配置版本\":"+version+",\"标牌\":[],\"开关\":[],\"区域\":[]}");
            Reject("缺版本：完整三类v2数组也不得自动推断版本","{\"标牌\":[],\"开关\":[],\"区域\":[]}");
            foreach(string json in new[]{"{\"配置版本\":2,\"标牌\":[],\"开关\":[],\"区域\":[]}","{\"配置版本\":2}"})
            {
                File.WriteAllText(path,json);
                var empty=ToolConfigStore.Read(path);
                Check("明确或完整v2空配置正常读取且不改写",empty.Version==2&&empty.Signs.Count+empty.Switches.Count+empty.Regions.Count==0
                    &&File.ReadAllText(path)==json);
            }
            Reject("兼容模式仍拒绝重复属性","{\"标牌\":[],\"开关\":[],\"区域\":[],\"启用\":true,\"启用\":false}");

            string? actual=Environment.GetEnvironmentVariable("COMMANDTOOL_ACTUAL_CONFIG");
            if(string.IsNullOrWhiteSpace(actual))throw new ArgumentException("请用 COMMANDTOOL_ACTUAL_CONFIG 指向只读生产配置副本。");
            byte[] before=File.ReadAllBytes(actual);
            var original=JObject.Parse(System.Text.Encoding.UTF8.GetString(before));
            string beforeHash=Convert.ToHexString(SHA256.HashData(before));
            Console.WriteLine("ACTUAL_CONFIG "+actual+" / "+before.Length+"B / "+beforeHash);
            Check("实际配置：原始字节匹配fresh生产SHA256",beforeHash=="C15975416724A5D5A437778B3865405EEB6246FF9653D76C27141DCAC70DE550");
            bool rejected=false;
            try{ToolConfigStore.Read(actual);}
            catch(ArgumentException ex)
            {
                rejected=ex.Message.Contains("统一配置必须显式包含 配置版本:2",StringComparison.Ordinal);
                Console.WriteLine("ACTUAL_REPRODUCTION "+ex.Message);
            }
            Check("实际配置：缺版本严格拒载且异常与生产日志一致",original.Property("配置版本") is null&&rejected);
            string? repaired=Environment.GetEnvironmentVariable("COMMANDTOOL_REPAIRED_CONFIG");
            if(string.IsNullOrWhiteSpace(repaired))throw new ArgumentException("请用 COMMANDTOOL_REPAIRED_CONFIG 指向显式补版本的候选副本。");
            byte[] repairedBefore=File.ReadAllBytes(repaired);
            var candidate=JObject.Parse(System.Text.Encoding.UTF8.GetString(repairedBefore));
            Check("配置候选：仅增加整数版本2",candidate["配置版本"]?.Type==JTokenType.Integer&&candidate.Value<int>("配置版本")==2);
            var withoutVersion=(JObject)candidate.DeepClone();
            withoutVersion.Remove("配置版本");
            Check("配置候选：除版本外JSON与生产原件完全一致",JToken.DeepEquals(original,withoutVersion));
            var loaded=ToolConfigStore.Read(repaired);
            Check("配置候选：显式版本修复后通过现有严格读取器",loaded.Version==2);
            Check("实际配置：0标牌20开关8区域不增不减",loaded.Signs.Count==0&&loaded.Switches.Count==20&&loaded.Regions.Count==8);
            var all=loaded.Signs.Cast<ToolBinding>().Concat(loaded.Switches).Concat(loaded.Regions).ToArray();
            Check("实际配置：29条用户现存动作全部保留",all.Sum(x=>x.Actions.Count)==29);
            var expected=original.ToObject<ToolConfig>()!;
            Check("实际配置：所有业务字段与直接反序列化结果一致",JToken.DeepEquals(JToken.FromObject(expected),JToken.FromObject(loaded)));
            Check("实际配置：已删除标牌没有恢复",loaded.Signs.Count==0);
            Check("实际配置：所有现存绑定ID和动作顺序保持一致",JToken.DeepEquals(original["开关"],JToken.FromObject(loaded.Switches))
                &&JToken.DeepEquals(original["区域"],JToken.FromObject(loaded.Regions)));
            Check("实际配置：原始文件字节和SHA256保持一致",before.AsSpan().SequenceEqual(File.ReadAllBytes(actual)));
            Check("配置候选：读取不改写候选字节",repairedBefore.AsSpan().SequenceEqual(File.ReadAllBytes(repaired)));
            Check("实际配置：每条现存动作通过词法和非管理校验",all.SelectMany(x=>x.Actions)
                .All(x=>ToolText.TryParse(x.Command,out var root,out _)&&!ToolText.IsManagement(root)));

            // A local snapshot copy proves that compatibility does not weaken action validation.
            var invalid=(JObject)candidate.DeepClone();
            invalid["开关"]![0]!["动作"]![0]!["指令"]="";
            Reject("实际配置副本：空指令仍严格拒绝且不覆盖输入",invalid.ToString());
            Check("实际配置：无额外迁移记录或默认绑定注入",loaded.MigrationNotes.SequenceEqual(expected.MigrationNotes));
            var bindingAudit = new List<object>();
            foreach (var (kind, bindings) in new[]
            {
                ("标牌", loaded.Signs.Cast<ToolBinding>().ToArray()),
                ("开关", loaded.Switches.Cast<ToolBinding>().ToArray()),
                ("区域", loaded.Regions.Cast<ToolBinding>().ToArray())
            })
            {
                var source = original[kind] as JArray ?? new JArray();
                for (int index = 0; index < bindings.Length; index++)
                {
                    var binding = bindings[index];
                    JToken runtime = JToken.FromObject(binding);
                    var actions = binding.Actions.Select((action, actionIndex) => new
                    {
                        Index = actionIndex, Source = source[index]!["动作"]![actionIndex],
                        Read = JToken.FromObject(action),
                        Equal = JToken.DeepEquals(source[index]!["动作"]![actionIndex], JToken.FromObject(action))
                    }).ToArray();
                    bindingAudit.Add(new { Kind = kind, Index = index, binding.Id, binding.World,
                        Equal = JToken.DeepEquals(source[index], runtime), Source = source[index], Read = runtime, Actions = actions });
                }
            }
            string auditPath = Path.Combine(Path.GetDirectoryName(directory)!, "exact-9825-config-audit.json");
            File.WriteAllText(auditPath, JsonConvert.SerializeObject(new
            {
                Assemblies = assemblyAudit, OriginalPath = actual, OriginalSHA256 = beforeHash,
                RepairedPath = repaired, RepairedSHA256 = Convert.ToHexString(SHA256.HashData(repairedBefore)),
                Counts = new { Signs = loaded.Signs.Count, Switches = loaded.Switches.Count, Regions = loaded.Regions.Count, Actions = all.Sum(x => x.Actions.Count) },
                Bindings = bindingAudit
            }, Formatting.Indented));
            Console.WriteLine("CONFIG_AUDIT " + auditPath);
        }
        catch(Exception ex){Check("配置兼容与实际配置回归组",false);Console.Error.WriteLine(ex);}
        Console.WriteLine($"TOTAL {passed+failed} / PASS {passed} / FAIL {failed}");
        return failed==0?0:1;
    }
}
