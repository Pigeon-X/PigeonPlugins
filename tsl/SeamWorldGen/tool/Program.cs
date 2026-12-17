using System.Text;

if (args.Length == 0)
{
    Console.WriteLine("用法: SeamWorldGen.Tool info <world.wld>");
    Console.WriteLine("      SeamWorldGen.Tool validate <a.wld> <b.wld> <c.wld>");
    return 2;
}

try
{
    switch (args[0].ToLowerInvariant())
    {
        case "info":
            if (args.Length < 2) throw new ArgumentException("info 需要 .wld 路径");
            Print(ReadHeader(args[1]));
            return 0;
        case "validate":
            if (args.Length < 4) throw new ArgumentException("validate 需要三张 .wld");
            var worlds = args.Skip(1).Take(3).Select(ReadHeader).ToArray();
            foreach (var world in worlds) Print(world);
            if (worlds.Any(w => w.Width != worlds[0].Width || w.Height != worlds[0].Height))
                throw new InvalidOperationException("三张世界尺寸不一致。");
            if (worlds.Select(w => w.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
                throw new InvalidOperationException("三张世界名重复。");
            Console.WriteLine($"OK 三张世界均为 {worlds[0].Width}×{worlds[0].Height}");
            return 0;
        default:
            Console.WriteLine("未知命令: " + args[0]);
            return 2;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine("ERROR " + ex.Message);
    return 1;
}

static WorldHeader ReadHeader(string path)
{
    using var stream = File.OpenRead(path);
    using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: false);
    int version = reader.ReadInt32();
    if (version < 88) throw new InvalidDataException($"世界版本过旧: {version}");
    if (version >= 135)
    {
        _ = reader.ReadUInt64(); // FileMetadata magic
        _ = reader.ReadUInt32(); // revision
        _ = reader.ReadUInt64(); // favorite flags
    }
    _ = reader.ReadInt16();
    int nameOffset = reader.ReadInt32();
    stream.Position = nameOffset;
    string name = reader.ReadString();
    if (version >= 179)
    {
        _ = reader.ReadString(); // seed
        _ = reader.ReadUInt64(); // generator version
    }
    if (version >= 181) _ = reader.ReadBytes(16); // guid
    _ = reader.ReadInt32(); // world id
    _ = reader.ReadInt32(); // left
    _ = reader.ReadInt32(); // right
    _ = reader.ReadInt32(); // top
    _ = reader.ReadInt32(); // bottom
    int height = reader.ReadInt32();
    int width = reader.ReadInt32();
    return new WorldHeader(path, version, name, width, height);
}

static void Print(WorldHeader world)
        => Console.WriteLine($"{Path.GetFileName(world.Path)} | version={world.Version} | name={world.Name} | {world.Width}×{world.Height}");

internal sealed record WorldHeader(string Path, int Version, string Name, int Width, int Height);
