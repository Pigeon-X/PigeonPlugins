using System.Globalization;

namespace EdgeStitch.Core;

// A snapshot of earned unlocks. Never substitute it for Terraria's per-map hardMode flag.
internal sealed class SeasonProgress
{
    private readonly string path;
    public ulong Flags { get; private set; }

    public SeasonProgress(string directory, Guid[] worlds)
    {
        if (worlds.Length != 3 || worlds.Contains(Guid.Empty) || worlds.Distinct().Count() != 3)
            throw new InvalidDataException("三图必须有独立且有效的地图标识。");
        Directory.CreateDirectory(directory);
        path = Path.Combine(directory, string.Join("-", worlds.Select(id => id.ToString("N"))) + ".flags");
        if (!File.Exists(path)) return;
        if (!ulong.TryParse(File.ReadAllText(path), NumberStyles.None, CultureInfo.InvariantCulture, out var flags)
            || flags >= (1UL << (SurvivalPolicy.Eclipse + 1)))
            throw new InvalidDataException("生存进度记录异常，已保留原文件。");
        Flags = flags;
    }

    public void Add(ulong earned)
    {
        ulong next = Flags | earned;
        if (next == Flags) return;
        using (var stream = new FileStream(path + ".new", FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(System.Text.Encoding.ASCII.GetBytes(next.ToString(CultureInfo.InvariantCulture)));
            stream.Flush(true);
        }
        File.Move(path + ".new", path, overwrite: true);
        Flags = next;
    }
}
