using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using TShockAPI;
using TShockAPI.Hooks;
using UnifierTSL.Plugins;
using UnifierTSL.PluginService;

namespace Pigeon.CustomPlayer.DimensionLevel;

[PluginMetadata("Pigeon.CustomPlayer.DimensionLevel", "0.3.2", "Pigeon", "Composes verified Dimension levels in local chat and supplies the status panel.")]
public sealed class DimensionLevelPlugin : BasePlugin
{
    private sealed record Reply(bool Found, LevelData? Data);
    private sealed record LevelData(string Name, int? Points, int? Level, string? Prefix, string? Suffix);
    private sealed record CachedLabel(int Level, string Prefix, string Suffix, long RetrievedAt);
    private sealed record DecorationSettings(
        bool ShowLevelPrefix = true, bool ShowPersonalPrefix = true,
        bool ShowPersonalSuffix = true, bool ShowLevelSuffix = true,
        SqliteLevelOptions? SqliteLevel = null);

    private sealed record EquippedTitleFields(FieldInfo Players, FieldInfo Owner, PropertyInfo Prefix, PropertyInfo Suffix)
    {
        public static EquippedTitleFields? Find()
        {
            var matches = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a.GetName() is { Name: "CustomPlayer", Version: { } version } &&
                    version == new Version(1, 0, 0, 4))
                .ToArray();
            if (matches.Length != 1) return null;
            var players = matches[0].GetType("CustomPlayer.CustomPlayerPluginHelpers")?.GetField("Players");
            var type = players?.FieldType.GetElementType();
            if (players?.IsStatic != true || type?.FullName != "CustomPlayer.CustomPlayer") return null;
            var owner = type.GetField("Player");
            var prefix = type.GetProperty("Prefix");
            var suffix = type.GetProperty("Suffix");
            return owner?.FieldType == typeof(TSPlayer) && prefix?.PropertyType == typeof(string) &&
                suffix?.PropertyType == typeof(string) && prefix.CanRead && suffix.CanRead
                ? new(players, owner, prefix, suffix)
                : null;
        }

        public (string? Prefix, string? Suffix) Read(TSPlayer player)
        {
            if (Players.GetValue(null) is not Array rows || player.Index < 0 || player.Index >= rows.Length ||
                rows.GetValue(player.Index) is not { } row || !ReferenceEquals(Owner.GetValue(row), player))
                return default;
            return ((string?)Prefix.GetValue(row), (string?)Suffix.GetValue(row));
        }
    }

    private sealed class Session(int accountId, string accountName)
    {
        public int AccountId { get; } = accountId;
        public string AccountName { get; } = accountName;
        public CachedLabel? Label;
        public long NextRefresh;
    }

    private readonly ConcurrentDictionary<TSPlayer, Session> sessions = new(ReferenceEqualityComparer.Instance);
    private DecorationSettings settings = new();
    private EquippedTitleFields? equippedTitles;
    private HttpClient? client;
    private SqliteLevelCache? sqliteLevel;

    public override Task InitializeAsync(
        IPluginConfigRegistrar configRegistrar,
        ImmutableArray<PluginInitInfo> priorInitializations,
        CancellationToken cancellationToken = default)
    {
        string config = Path.Combine(configRegistrar.Directory, "chat-decoration.json");
        if (File.Exists(config))
        {
            using var stream = File.OpenRead(config);
            settings = JsonSerializer.Deserialize<DecorationSettings>(stream) ??
                throw new InvalidDataException("chat-decoration.json must contain a settings object.");
        }
        if (settings.SqliteLevel is { } sqlite)
        {
            try { sqliteLevel = new SqliteLevelCache(sqlite); }
            catch (ArgumentException) { Console.WriteLine("[DimensionLevel] SQLite level source configuration is invalid."); }
        }
        else
        {
            ConfigureLevelClient();
        }
        PlayerHooks.PlayerPostLogin += OnLogin;
        PlayerHooks.PlayerLogout += OnLogout;
        PlayerHooks.PlayerChat += OnChat;
        if (sqliteLevel is not null)
            StatusTextManager.Hooks.PlayerLevelFallback += ReadStatusLevel;
        return Task.CompletedTask;
    }

    private void ConfigureLevelClient()
    {
        string? token = Environment.GetEnvironmentVariable("LGD_CITY_LEVEL_READ_TOKEN");
        if (!ushort.TryParse(Environment.GetEnvironmentVariable("LGD_CITY_LEVEL_READ_PORT"),
                NumberStyles.None, CultureInfo.InvariantCulture, out ushort port) ||
            port == 0 || string.IsNullOrWhiteSpace(token) || token.Length > 256 ||
            token.Any(c => c < '!' || c > '~'))
            return;

        client = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            MaxConnectionsPerServer = 4,
            ConnectCallback = (_, token) => ConnectLoopbackAsync(port, token)
        })
        {
            BaseAddress = new UriBuilder("http", "127.0.0.1", port).Uri,
            Timeout = TimeSpan.FromSeconds(2),
            MaxResponseContentBufferSize = 8192
        };
        client.DefaultRequestHeaders.Add("X-Dimension-Level-Token", token);
    }

    private void OnLogin(PlayerPostLoginEventArgs args)
    {
        TSPlayer player = args.Player;
        if (!player.IsLoggedIn || player.Account is not { ID: > 0, Name.Length: > 0 } account)
            return;
        var session = new Session(account.ID, account.Name);
        sessions[player] = session;
        QueueRefresh(session);
    }

    private void OnLogout(PlayerLogoutEventArgs args) => sessions.TryRemove(args.Player, out _);

    private int? ReadStatusLevel(TSPlayer player)
    {
        if (!player.IsLoggedIn || !sessions.TryGetValue(player, out var session) ||
            player.Account is not { } account || account.ID != session.AccountId ||
            !string.Equals(account.Name, session.AccountName, StringComparison.Ordinal))
            return null;
        QueueRefresh(session);
        var label = Volatile.Read(ref session.Label);
        return label is not null && Stopwatch.GetElapsedTime(label.RetrievedAt) < TimeSpan.FromMinutes(2)
            ? label.Level
            : null;
    }

    private void OnChat(PlayerChatEventArgs args)
    {
        TSPlayer player = args.Player;
        if (args.Handled || !player.IsLoggedIn || !sessions.TryGetValue(player, out var session) ||
            player.Account is not { } account || account.ID != session.AccountId ||
            !string.Equals(account.Name, session.AccountName, StringComparison.Ordinal))
            return;
        var label = Volatile.Read(ref session.Label);
        QueueRefresh(session);
        var world = player.GetCurrentServer();
        if (world is null) return;
        var chat = TShock.Config.GetServerSettings(world.Name);
        if (chat.EnableChatAboveHeads) return;

        var group = player.Group;
        string original = string.Format(chat.ChatFormat, group.Name, group.Prefix, player.Name, group.Suffix, args.RawText);
        if (!string.Equals(original, args.TShockFormattedText, StringComparison.Ordinal)) return;

        string? personalPrefix = null, personalSuffix = null;
        if (settings.ShowPersonalPrefix || settings.ShowPersonalSuffix)
        {
            equippedTitles ??= EquippedTitleFields.Find();
            if (equippedTitles is { } titles) (personalPrefix, personalSuffix) = titles.Read(player);
        }
        if (label is not null && Stopwatch.GetElapsedTime(label.RetrievedAt) >= TimeSpan.FromMinutes(2))
            label = null;
        string decoratedName = string.Join(" ", new[] {
            settings.ShowLevelPrefix ? label?.Prefix : null,
            label is null ? null : "Lv." + label.Level.ToString(CultureInfo.InvariantCulture),
            settings.ShowPersonalPrefix ? personalPrefix : null,
            player.Name,
            settings.ShowPersonalSuffix ? personalSuffix : null,
            settings.ShowLevelSuffix ? label?.Suffix : null
        }.Where(part => !string.IsNullOrWhiteSpace(part)));
        args.TShockFormattedText = string.Format(chat.ChatFormat, group.Name, group.Prefix,
            decoratedName, group.Suffix, args.RawText);
    }

    private void QueueRefresh(Session session)
    {
        var sqlite = Volatile.Read(ref sqliteLevel);
        var http = Volatile.Read(ref client);
        if (sqlite is null && http is null) return;
        int interval = sqlite is null ? 30 : SqliteLevelCache.RefreshSeconds;
        long now = Stopwatch.GetTimestamp();
        long previous = Volatile.Read(ref session.NextRefresh);
        if (now < previous || Interlocked.CompareExchange(ref session.NextRefresh,
                now + interval * Stopwatch.Frequency, previous) != previous)
            return;
        if (sqlite is not null)
            _ = RefreshFromSqliteAsync(sqlite, session);
        else if (http is not null)
            _ = Task.Run(() => RefreshAsync(http, session));
    }

    private static async Task RefreshFromSqliteAsync(SqliteLevelCache sqlite, Session session)
    {
        var reading = await sqlite.ReadAsync(session.AccountName).ConfigureAwait(false);
        Volatile.Write(ref session.Label, reading is null ? null :
            new CachedLabel(reading.Level.Level,
                PlainText(reading.Level.Prefix), PlainText(reading.Level.Suffix), reading.RetrievedAt));
    }

    private static async Task RefreshAsync(HttpClient http, Session session)
    {
        try
        {
            string path = "/api/v1/dimension/player-level?name=" + Uri.EscapeDataString(session.AccountName);
            using var response = await http.GetAsync(path).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                Volatile.Write(ref session.Label, null);
                return;
            }
            if (!response.IsSuccessStatusCode) return;
            var payload = await response.Content.ReadFromJsonAsync<Reply>().ConfigureAwait(false);
            if (payload is not { Found: true, Data: { Points: >= 0, Level: >= 0 } data } ||
                !string.Equals(data.Name, session.AccountName, StringComparison.Ordinal))
                return;
            Volatile.Write(ref session.Label, new CachedLabel(data.Level.Value, PlainText(data.Prefix),
                PlainText(data.Suffix), Stopwatch.GetTimestamp()));
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or
            System.Text.Json.JsonException or ObjectDisposedException or IOException)
        {
            // A transient outage leaves the existing label valid until its original expiry.
        }
    }

    private static async ValueTask<Stream> ConnectLoopbackAsync(int port, CancellationToken cancellationToken)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static string PlainText(string? text) => string.IsNullOrWhiteSpace(text)
        ? string.Empty
        : string.Concat(text.Take(24).Where(c => !char.IsControl(c) && c is not '[' and not ']'));

    public override ValueTask DisposeAsync(bool isDisposing)
    {
        if (sqliteLevel is not null)
            StatusTextManager.Hooks.PlayerLevelFallback -= ReadStatusLevel;
        PlayerHooks.PlayerPostLogin -= OnLogin;
        PlayerHooks.PlayerLogout -= OnLogout;
        PlayerHooks.PlayerChat -= OnChat;
        sessions.Clear();
        Interlocked.Exchange(ref sqliteLevel, null);
        Interlocked.Exchange(ref client, null)?.Dispose();
        return ValueTask.CompletedTask;
    }
}
