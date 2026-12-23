using LazyAPI.Attributes;
using LazyAPI.ConfigFiles;
using LazyAPI.Utility;

namespace ProgressBag;

[Newtonsoft.Json.JsonConverter(typeof(AwardConverter))]
public class Award
{
    public int netID = 22;

    public int prefix = 0;

    public int stack = 99;
}

internal sealed class AwardConverter : Newtonsoft.Json.JsonConverter<Award>
{
    public override Award ReadJson(Newtonsoft.Json.JsonReader reader, Type objectType, Award? existingValue,
        bool hasExistingValue, Newtonsoft.Json.JsonSerializer serializer)
    {
        var obj = Newtonsoft.Json.Linq.JObject.Load(reader, new Newtonsoft.Json.Linq.JsonLoadSettings {
            DuplicatePropertyNameHandling = Newtonsoft.Json.Linq.DuplicatePropertyNameHandling.Error
        });
        int Number(string old, string name, int fallback)
        {
            if (obj[old] != null && obj[name] != null) throw new InvalidDataException("重复的礼包字段：" + name);
            var value = obj[name] ?? obj[old];
            return value == null ? fallback : value.Type == Newtonsoft.Json.Linq.JTokenType.Integer
                ? (int)value : throw new InvalidDataException("礼包字段必须是整数：" + name);
        }
        return new Award { netID=Number("netID","物品编号",22), prefix=Number("prefix","前缀编号",0), stack=Number("stack","数量",99) };
    }

    public override void WriteJson(Newtonsoft.Json.JsonWriter writer, Award? item, Newtonsoft.Json.JsonSerializer serializer)
    {
        if (item == null) { writer.WriteNull(); return; }
        writer.WriteStartObject();
        writer.WritePropertyName("物品编号"); writer.WriteValue(item.netID);
        writer.WritePropertyName("前缀编号"); writer.WriteValue(item.prefix);
        writer.WritePropertyName("数量"); writer.WriteValue(item.stack);
        writer.WriteEndObject();
    }
}

public class Bag
{
    [LocalizedPropertyName(CultureType.Chinese, "礼包名称")]
    [LocalizedPropertyName(CultureType.English, "Name")]
    public string Name { get; set; } = "新手礼包";

    [LocalizedPropertyName(CultureType.Chinese, "进度限制")]
    [LocalizedPropertyName(CultureType.English, "ProgressLimit")]
    public List<string> Limit { get; set; } = new();

    [LocalizedPropertyName(CultureType.Chinese, "礼包奖励")]
    [LocalizedPropertyName(CultureType.English, "Award")]
    public List<Award> Award { get; set; } = new();

    [LocalizedPropertyName(CultureType.Chinese, "执行命令")]
    [LocalizedPropertyName(CultureType.English, "Commands")]
    public List<string> Command { get; set; } = new();

    [LocalizedPropertyName(CultureType.Chinese, "已领取玩家")]
    [LocalizedPropertyName(CultureType.English, "ReceivePlayers")]
    public List<string> Receive { get; set; } = new();

    [LocalizedPropertyName(CultureType.Chinese, "可领取组")]
    [LocalizedPropertyName(CultureType.English, "Groups")]
    public List<string> Group { get; set; } = new();
}

[Config]
public class Config : JsonConfigBase<Config>
{
    [LocalizedPropertyName(CultureType.Chinese, "礼包")]
    [LocalizedPropertyName(CultureType.English, "Bags")]
    public List<Bag> Bag = new();

    protected override void SetDefault()
    {
        foreach (var (name, _) in GameProgress.DefaultProgressNames)
        {
            Bag bag = new();
            bag.Limit.Add(name);
            bag.Name = name + "礼包";
            bag.Award.Add(new Award());
            this.Bag.Add(bag);
        }
    }

    internal static bool TryClaim(Bag bag, string name)
    {
        // All world dispatchers share this file. Reserve once before invoking any external command.
        lock (Gate)
        {
            if (!Instance.Bag.Contains(bag) || bag.Receive.Contains(name)) return false;
            bag.Receive.Add(name);
            try { Save(); }
            catch
            {
                bag.Receive.Remove(name);
                throw;
            }
            return true;
        }
    }

    public void Reset()
    {
        lock (Gate)
        {
            foreach (var bag in Instance.Bag) bag.Receive.Clear();
            Save();
        }
    }
}
