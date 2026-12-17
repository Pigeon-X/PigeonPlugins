using System.Reflection;
using System.Runtime.Loader;

var folder = AppContext.BaseDirectory;
AssemblyLoadContext.Default.Resolving += (_, name) => {
    var file = Path.Combine(folder, name.Name + ".dll");
    return File.Exists(file) ? Assembly.LoadFrom(file) : null;
};
var binary = args.Length == 1 ? Path.GetFullPath(args[0]) : Path.Combine(folder, "WorldSwitchRouter.dll");
var type = Assembly.LoadFrom(binary).GetType("WorldSwitchRouter.WorldSwitchRouterPlugin", true);
const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
var settings = type.GetField("settings", flags).GetValue(null);
var mode = settings.GetType().GetProperty("SwitchMode");
var redirect = settings.GetType().GetProperty("RedirectOnProxyLink");
var drop = type.GetMethod("IsDropMode", flags);
var loopback = type.GetMethod("IsLoopback", flags);
int count = 0;
foreach (var label in new[] { "drop", " DROP-AND-RECONNECT ", "b2", "signal-only", "", "other", null })
foreach (var enabled in new bool?[] { null, false, true })
{
    mode.SetValue(settings, label);
    redirect.SetValue(settings, enabled);
    bool expected = enabled != false && label?.Trim().ToLowerInvariant() is "drop" or "drop-and-reconnect" or "b2";
    if ((bool)drop.Invoke(null, null) != expected) throw new Exception($"mode {label} {enabled}");
    count++;
}
foreach (var (ip, expected) in new[] { ("127.0.0.1", true), ("::1", true), ("192.0.2.1", false), ("", false), (null, false) })
{
    if ((bool)loopback.Invoke(null, new object[] { ip }) != expected) throw new Exception($"address {ip}");
    count++;
}
Console.WriteLine($"{count} routing policy checks passed");
