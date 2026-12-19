using System.Text.Json;

namespace MyPotWorld.Survival;

internal sealed record ReturnPoint(int Account, string Character, Guid Source, string Map,
    Guid Inside, float X, float Y, Guid Trip);

internal sealed class ReturnBook(string directory)
{
    private readonly object gate = new();
    private string FileName(int account) => Path.Combine(directory, $"{account}.json");
    public ReturnPoint? Read(int account)
    {
        lock (gate)
        {
            string file = FileName(account);
            if (!File.Exists(file)) return null;
            var result = JsonSerializer.Deserialize<ReturnPoint>(File.ReadAllBytes(file));
            if (result == null || result.Account != account || result.Trip == Guid.Empty ||
                result.Source == Guid.Empty || result.Inside == Guid.Empty || result.Inside == result.Source ||
                !float.IsFinite(result.X) || !float.IsFinite(result.Y))
                throw new InvalidDataException("里世界返程记录无效");
            return result;
        }
    }
    public bool Issue(ReturnPoint trip)
    {
        lock (gate)
        {
            if (trip.Account <= 0 || Read(trip.Account) != null) return false;
            string file = FileName(trip.Account);
            Directory.CreateDirectory(directory);
            using (var stream = File.Create(file + ".new"))
            {
                JsonSerializer.Serialize(stream, trip);
                stream.Flush(true);
            }
            File.Move(file + ".new", file);
            return true;
        }
    }

    public void Complete(ReturnPoint trip)
    {
        lock (gate)
            if (Read(trip.Account) == trip) File.Delete(FileName(trip.Account));
    }
}
