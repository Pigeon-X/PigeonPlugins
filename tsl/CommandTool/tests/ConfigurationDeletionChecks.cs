using System.Reflection;
using CommandTool;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TShockAPI;
using UnifierTSL.Plugins;

// These are synthetic investigation fixtures, never replacement production configuration.
internal static class ConfigurationDeletionChecks
{
    internal static async Task Run(Action<string, bool> check)
    {
        string directory = Path.Combine(Environment.GetEnvironmentVariable("COMMANDTOOL_TEST_ARTIFACT_DIR") ?? Path.GetTempPath(),
            "CommandTool.DeletionChecks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "CommandTool.v2.json");
        ToolConfig Read(string json)
        {
            File.WriteAllText(path, json);
            return ToolConfigStore.Read(path);
        }
        void Reject(string name, string json)
        {
            try { Read(json); check(name, false); }
            catch (Exception ex) when (ex is ArgumentException or JsonException)
            {
                check(name, File.ReadAllText(path) == json);
                Console.WriteLine("DIAGNOSTIC " + name + ": " + ex.GetType().Name + ": " + ex.Message);
            }
        }
        JObject Valid() => JObject.FromObject(new ToolConfig
        {
            Signs = [new() { Id = "kept-sign", World = "fixture-world", X = 10, Y = 20, Actions = [new() { Command = "home" }] }],
            Switches = [new() { Id = "edited-switch", World = "fixture-world", X = 30, Y = 40, Actions = [new() { Command = "fixture-deleted-plugin" }] }]
        });
        static bool Kept(ToolConfig config) => config.Signs.Count == 1 && config.Signs[0].Id == "kept-sign"
            && config.Signs[0].Actions.Single().Command == "home";

        try
        {
            var empty = Read("{\"配置版本\":2,\"标牌\":[],\"开关\":[],\"区域\":[]}");
            check("删配复现：三个空数组可加载", empty.Signs.Count + empty.Switches.Count + empty.Regions.Count == 0);
            var missing = Read("{\"配置版本\":2}");
            check("删配复现：三个列表缺失可加载", missing.Signs.Count + missing.Switches.Count + missing.Regions.Count == 0);
            var nullable = Read("{\"配置版本\":2,\"标牌\":null,\"开关\":null,\"区域\":null}");
            check("删配复现：null列表归一为空", nullable.Signs.Count + nullable.Switches.Count + nullable.Regions.Count == 0);

            var json = Valid();
            var knownAndUnknown = Read(json.ToString());
            check("删配复现：已卸载插件的合法指令根不阻断加载", Kept(knownAndUnknown)
                && knownAndUnknown.Switches[0].Actions.Single().Command == "fixture-deleted-plugin");
            json["开关"] = new JArray();
            check("删配复现：删除整个绑定保留其他绑定", Kept(Read(json.ToString())));

            var active = typeof(CommandToolPlugin).GetMethod("Active", BindingFlags.Instance | BindingFlags.NonPublic)!
                .CreateDelegate<Func<ToolBinding, bool>>(new CommandToolPlugin());
            foreach (string mode in new[] { "empty", "missing", "null" })
            {
                json = Valid();
                var binding = (JObject)json["开关"]![0]!;
                if (mode == "missing") binding.Remove("动作");
                else binding["动作"] = mode == "empty" ? new JArray() : JValue.CreateNull();
                var loaded = Read(json.ToString());
                check("删配复现：动作" + mode + "只停用本绑定", Kept(loaded) && !active(loaded.Switches[0]) && active(loaded.Signs[0]));
            }
            json = Valid();
            ((JArray)json["开关"]![0]!["动作"]!).Add(JValue.CreateNull());
            check("删配复现：null动作元素被移除且保留合法动作", Read(json.ToString()).Switches[0].Actions.Count == 1);

            foreach (string command in new[] { "", "warp \"unterminated", "/工具 重载", "home\nwarp fixture" })
            {
                json = Valid();
                json["开关"]![0]!["动作"]![0]!["指令"] = command;
                Reject("删配复现：单条非法指令拒绝整份且不改文件 [" + command.Replace("\n", "\\n") + "]", json.ToString());
            }
            json = Valid();
            ((JObject)json["开关"]![0]!["动作"]![0]!).Remove("指令");
            Reject("删配复现：仅删指令字段留下空动作会拒绝整份", json.ToString());
            json = Valid();
            json["开关"]![0]!["动作"]![0]!["类型"] = "unknown";
            Reject("删配复现：单条未知动作类型拒绝整份", json.ToString());
            json = Valid();
            json["开关"]![0]!["动作"] = "not-an-array";
            Reject("删配复现：单条动作字段类型错误拒绝整份", json.ToString());
            json = Valid();
            json["开关"]![0]!["启用"] = false;
            json["开关"]![0]!["动作"]![0]!["指令"] = "";
            Reject("删配复现：禁用记录中的非法动作仍拒绝整份", json.ToString());
            json = Valid();
            ((JArray)json["开关"]!).Add(JValue.CreateNull());
            Reject("删配复现：null绑定拒绝整份", json.ToString());
            json = Valid();
            json.Remove("配置版本");
            Reject("删配复现：删除版本字段拒绝整份", json.ToString());
            check("入口范围：help和ct不会被识别为工具管理入口", !ToolText.IsManagement("help") && !ToolText.IsManagement("ct"));

            string validJson = Valid().ToString();
            var plugin = new CommandToolPlugin();
            try
            {
                Read(validJson);
                Field(plugin, "_handle").SetValue(plugin, new FixtureConfig<ToolConfig>(path));
                typeof(CommandToolPlugin).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(plugin, [ToolConfigStore.Read(path)]);
                object original = Field(plugin, "_settings").GetValue(plugin)!;
                object generation = Field(plugin, "_generation").GetValue(plugin)!;
                json = Valid();
                json["开关"]![0]!["动作"]![0]!["指令"] = "";
                File.WriteAllText(path, json.ToString());
                typeof(CommandToolPlugin).GetMethod("Reload", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(plugin, null);
                check("重载复现：坏文件保留同一有效快照及配置代数", ReferenceEquals(original, Field(plugin, "_settings").GetValue(plugin))
                    && generation.Equals(Field(plugin, "_generation").GetValue(plugin)));
                File.WriteAllText(path, "{\"配置版本\":2,\"标牌\":[],\"开关\":[],\"区域\":[]}");
                typeof(CommandToolPlugin).GetMethod("Reload", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(plugin, null);
                var reloaded = (ToolConfig)Field(plugin, "_settings").GetValue(plugin)!;
                check("重载复现：有效空数组替换快照且不恢复已删绑定", !ReferenceEquals(original, reloaded)
                    && reloaded.Signs.Count + reloaded.Switches.Count + reloaded.Regions.Count == 0);
            }
            finally { await plugin.ShutdownAsync(); }

            // Use the real plugin lifecycle against an in-memory registrar and synthetic file.
            var catalog = Commands.GetRegisteredLegacyCommands().ToArray();
            var startup = new CommandToolPlugin();
            bool startupRejected = false;
            json = Valid();
            json["开关"]![0]!["动作"]![0]!["指令"] = "";
            File.WriteAllText(path, json.ToString());
            try
            {
                try { await startup.InitializeAsync(new DeletionRegistrar(directory), []); }
                catch (ArgumentException) { startupRejected = true; }
                var runner = (ToolCommandRunner)Field(startup, "_runner").GetValue(startup)!;
                check("首次加载复现：单条非法动作使插件未running且runner未绑定", startupRejected
                    && !(bool)Field(startup, "_running").GetValue(startup)! && !(bool)Field(runner, "_bound").GetValue(runner)!);
            }
            finally { await startup.ShutdownAsync(); await startup.ShutdownAsync(); }
            File.WriteAllText(path, "{\"配置版本\":2}");
            for (int cycle = 1; cycle <= 2; cycle++)
            {
                var instance = new CommandToolPlugin();
                var runner = (ToolCommandRunner)Field(instance, "_runner").GetValue(instance)!;
                try
                {
                    await instance.InitializeAsync(new DeletionRegistrar(directory), []);
                    check("离线生命周期" + cycle + "：空配置仍可初始化且不改Legacy目录", (bool)Field(instance, "_running").GetValue(instance)!
                        && (bool)Field(runner, "_bound").GetValue(runner)! && catalog.SequenceEqual(Commands.GetRegisteredLegacyCommands()));
                }
                finally { await instance.ShutdownAsync(); await instance.ShutdownAsync(); await instance.DisposeAsync(true); }
                check("离线生命周期" + cycle + "：重复Shutdown/Dispose撤销runner及handle", !(bool)Field(instance, "_running").GetValue(instance)!
                    && !(bool)Field(runner, "_bound").GetValue(runner)! && Field(instance, "_handle").GetValue(instance) is null
                    && catalog.SequenceEqual(Commands.GetRegisteredLegacyCommands()));
            }
        }
        catch (Exception ex) { check("删配调查断言组", false); Console.Error.WriteLine(ex); }
        Console.WriteLine("Synthetic deletion investigation files: " + directory);
    }

    private static FieldInfo Field(object instance, string name) => instance.GetType()
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

    private sealed class DeletionRegistrar(string directory) : IPluginConfigRegistrar
    {
        public string Directory => directory;
        public IConfigOption DefaultOption => throw new NotSupportedException();
        public IConfigRegistrationBuilder<T> CreateConfigRegistration<T>(string path) where T : class, new()
            => new FixtureConfig<T>(Path.Combine(directory, path));
        public IConfigRegistrationBuilder<T> CreateConfigRegistration<T>(string path, ConfigFormat format) where T : class, new()
            => CreateConfigRegistration<T>(path);
        public IConfigRegistrationBuilder<T> CreateConfigRegistration<F, T>(string path) where F : IConfigFormatProvider, new() where T : class, new()
            => CreateConfigRegistration<T>(path);
    }
}
