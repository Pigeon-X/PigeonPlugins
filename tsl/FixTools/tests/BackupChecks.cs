static class BackupChecks
{
    public static void Run(string scratch, Action<string, bool> check)
    {
        var id = Guid.NewGuid();
        var root = Path.Combine(scratch, "backups");
        string dir = Path.Combine(root, id.ToString("N"));
        var wld = Path.Combine(scratch, "west.wld");
        var now = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc);
        using (var writer = new BinaryWriter(File.Create(wld)))
        {
            writer.Write(329);
            writer.Write("relogic"u8);
            writer.Write((byte)2);
            writer.BaseStream.Position = 24;
            writer.Write((short)5);
            foreach(int at in new[]{100,200,220,240,260}) writer.Write(at);
            writer.BaseStream.Position = 100;
            writer.Write("西");
            writer.Write("seed");
            writer.Write(123UL);
            writer.Write(id.ToByteArray());
            writer.Write(101);
            writer.BaseStream.Position = 260;
            writer.Write(true);
            writer.Write("西");
            writer.Write(101);
        }
        var first = new FixTools.WorldArchive(root,id);
        check("disabled interval never archives", !first.Due(now,0,4320));
        check("first valid world gets baseline", first.Due(now,1440,4320));
        first.Capture(wld,now);
        var original = Directory.GetFiles(dir).Single();
        check("exact archive contents", File.ReadAllBytes(original).SequenceEqual(File.ReadAllBytes(wld)));
        var restart = new FixTools.WorldArchive(root,id);
        check("restart respects previous snapshot", !restart.Due(now.AddMinutes(1439),1440,4320));
        check("24 hours for live and RPG", restart.Due(now.AddDays(1),1440,4320));
        check("city waits 30 hours", !restart.Due(now.AddDays(1),1800,4320) && restart.Due(now.AddHours(30),1800,4320));
        check("48h not due at minute 2879", !restart.Due(now.AddMinutes(2879),2880,10080));
        check("48h due at minute 2880", restart.Due(now.AddMinutes(2880),2880,10080));
        var other = new FixTools.WorldArchive(root,Guid.NewGuid());
        try { other.Capture(wld,now); check("reject wrong world", false); }
        catch(InvalidDataException) { check("reject wrong world", true); }
        File.WriteAllText(Path.Combine(dir,"manual.wld"),"manual");
        File.WriteAllText(Path.Combine(dir,"utsl-other.wld"),"manual");
        check("keep last copy until replacement succeeds", restart.Due(now.AddDays(4),1440,4320) && File.Exists(original));
        restart.Capture(wld,now.AddDays(4));
        restart.Due(now.AddDays(4),1440,4320);
        check("prune expired managed copies only", !File.Exists(original) && Directory.GetFiles(dir).Length==3 &&
            File.Exists(Path.Combine(dir,"manual.wld")) && File.Exists(Path.Combine(dir,"utsl-other.wld")));
        restart.Capture(wld,now.AddDays(6));
        restart.Capture(wld,now.AddDays(8));
        restart.Capture(wld,now.AddDays(10));
        restart.Due(now.AddDays(10),2880,10080);
        check("keep four snapshots at 48h",Directory.GetFiles(dir,"utsl-2*.wld").Length==4);
        restart.Due(now.AddDays(11),2880,10080);
        check("expire after seven days",Directory.GetFiles(dir,"utsl-2*.wld").Length==3);
        using(var stream=File.OpenWrite(wld))stream.SetLength(252);
        try { restart.Capture(wld,now.AddDays(5)); check("reject truncated file", false); }
        catch(InvalidDataException) { check("reject truncated file", Directory.GetFiles(dir).Length==5); }
    }
}
