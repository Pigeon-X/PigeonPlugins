using System.Collections;
using System.Reflection;
using TShockAPI;

namespace PlayerReward;

internal static class SponsorGroups
{
    // Only exact assignments count. Do not infer a purchase from a chat title, permission or parent.
    internal static HashSet<string> Active(TSPlayer player)
    {
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var account=player.Account!;
        if (!string.IsNullOrWhiteSpace(account.Group)) names.Add(account.Group);
        var helpers=AppDomain.CurrentDomain.GetAssemblies()
            .Where(a=>a.GetName().Name=="CustomPlayer")
            .Select(a=>a.GetType("CustomPlayer.CustomPlayerPluginHelpers"))
            .FirstOrDefault(t=>t!=null && t.GetField("Players")?.GetValue(null) is Array arr
                && player.Index<arr.Length && arr.GetValue(player.Index) is {} entry
                && ReferenceEquals(Field(entry,"Player"),player));
        if (helpers is null) return names;
        var slots=(Array)helpers.GetField("Players")!.GetValue(null)!;
        var cp=slots.GetValue(player.Index);
        if (cp is null || !ReferenceEquals(Field(cp,"Player"),player)
            || !string.Equals(Field(cp,"Name") as string,account.Name,StringComparison.Ordinal)
            || Field(cp,"HaveGroupNames") is not IEnumerable<string> assigned
            || helpers.GetField("TimeOutList")?.GetValue(null) is not IEnumerable active) return names;
        var present=new HashSet<string>(assigned,StringComparer.OrdinalIgnoreCase);
        var now=DateTime.Now;
        foreach(var info in active)
        {
            if(info==null || Field(info,"Type") as string!="Group" || Field(info,"Name") as string!=account.Name
                || Field(info,"Value") is not string group || !present.Contains(group)
                || Field(info,"TimeOuted") is not false || Field(info,"StartTime") is not DateTime start || start>now) continue;
            if(Field(info,"DurationText") as string=="-1" || Field(info,"EndTime") is DateTime end && end>now) names.Add(group);
        }
        return names;
    }

    private static object? Field(object obj,string key) =>
        obj.GetType().GetField(key,BindingFlags.Instance|BindingFlags.Public)?.GetValue(obj);
}
