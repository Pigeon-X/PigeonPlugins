using Microsoft.Data.Sqlite;
using TShockAPI;

namespace PlayerReward;

// Reuse the TShock database for all three worlds. Never create a second database.
internal sealed class SponsorStore
{
    private readonly string connectionString;
    internal SponsorStore(string file)
    {
        connectionString = new SqliteConnectionStringBuilder {
            DataSource = file, Mode = SqliteOpenMode.ReadWrite, DefaultTimeout = 2, Pooling = false
        }.ToString();
        using var db = Open();
        using var schema = db.CreateCommand();
        schema.CommandText = """
            CREATE TABLE IF NOT EXISTS PlayerRewardClaim (
              PlayerName VARCHAR(200) NOT NULL,
              PackType VARCHAR(32) NOT NULL,
              PackName VARCHAR(200) NOT NULL,
              ClaimedAt DATETIME NOT NULL,
              PRIMARY KEY(PlayerName,PackType,PackName)
            )
            """;
        schema.ExecuteNonQuery();
        schema.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='PlayerReward' COLLATE NOCASE";
        legacy = (long)schema.ExecuteScalar()! != 0;
        // Check the legacy layout now. A read error must never be treated as an empty claim history.
        if (legacy) {
            schema.CommandText = "SELECT Name,obtained_sponsor_packs FROM PlayerReward LIMIT 0";
            using var probe = schema.ExecuteReader();
        }
    }

    private readonly bool legacy;
    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        try { db.Open(); return db; }
        catch { db.Dispose(); throw; }
    }

    internal HashSet<string> Read(string name)
    {
        using var db=Open();
        return Read(db,null,name);
    }

    private HashSet<string> Read(SqliteConnection db, SqliteTransaction? tx, string name)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var cmd=db.CreateCommand();
        cmd.Transaction=tx;
        cmd.Parameters.AddWithValue("$name",name);
        cmd.CommandText="SELECT PackName FROM PlayerRewardClaim WHERE PlayerName=$name COLLATE NOCASE AND PackType='Sponsor'";
        using (var rd=cmd.ExecuteReader()) while(rd.Read()) result.Add(rd.GetString(0));
        if(legacy) {
            cmd.CommandText="SELECT obtained_sponsor_packs FROM PlayerReward WHERE Name=$name COLLATE NOCASE";
            using var rd=cmd.ExecuteReader();
            while(rd.Read()) if(!rd.IsDBNull(0))
                result.UnionWith(rd.GetString(0).Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries));
        }
        return result;
    }

    internal bool TryClaim(string name,string pack)
    {
        using var db=Open();
        using var tx=db.BeginTransaction(deferred:false);
        if(Read(db,tx,name).Contains(pack)) return false;
        using var cmd=db.CreateCommand();
        cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO PlayerRewardClaim (PlayerName,PackType,PackName,ClaimedAt) VALUES ($name,'Sponsor',$pack,datetime('now','localtime'))";
        cmd.Parameters.AddWithValue("$name",name);
        cmd.Parameters.AddWithValue("$pack",pack);
        if(cmd.ExecuteNonQuery()!=1) return false;
        tx.Commit();
        return true;
    }
}
