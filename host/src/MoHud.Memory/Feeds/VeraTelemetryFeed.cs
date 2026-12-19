using System.Diagnostics;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using MoHud.Contracts;
using MoHud.Memory.Collectors;
using MoHud.Memory.Rules;

namespace MoHud.Memory.Feeds;

/// <summary>Local VERA20K MO skirmishes, telemetry schema 32. Never opens a game memory handle.</summary>
public sealed class VeraTelemetryFeed(string gameDir, Action<string>? log = null,
    UnitFilterRules? rules = null) : IGameDataFeed
{
    private CancellationTokenSource? _stop;
    private Task? _worker;
    private volatile int _pid;
    public int AttachedPid => _pid;
    public string Mode => "vera";
    public int SampleIntervalMs { get; set; } = 100;
    public event Action<HudSnapshot>? SnapshotProduced;

    public Task StartAsync(CancellationToken ct)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _stop = source;
        _worker = Task.Run(() => WatchAsync(source.Token));
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        if (Interlocked.Exchange(ref _stop, null) is not { } source) return;
        using (source)
        {
            await source.CancelAsync();
            try { if (_worker != null) await _worker.ConfigureAwait(false); }
            catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        }
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    private int FindPid()
    {
        int pid = 0;
        foreach (var process in Process.GetProcessesByName("vera20k"))
        {
            using (process)
            {
                try
                {
                    if (string.Equals(process.MainModule?.FileName, Path.Combine(gameDir, "vera20k.exe"),
                        StringComparison.OrdinalIgnoreCase)) pid = process.Id;
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        return pid;
    }

    private async Task WatchAsync(CancellationToken ct)
    {
        string? lastError = null;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                int pid = FindPid();
                if (pid != 0)
                {
                    var path = Path.Combine(gameDir, "logs", "dashboard-url.txt");
                    string bootstrap = (await File.ReadAllTextAsync(path, ct)).Trim();
                    var match = Regex.Match(bootstrap, @"\Ahttp://127\.0\.0\.1:([0-9]{1,5})/#token=([0-9a-fA-F]{64})\z");
                    if (!match.Success || !ushort.TryParse(match.Groups[1].Value, out var port) || port == 0)
                        throw new InvalidDataException();
                    using var socket = new ClientWebSocket();
                    socket.Options.Proxy = null;
                    socket.Options.SetRequestHeader("Origin", $"http://127.0.0.1:{port}");
                    socket.Options.AddSubProtocol("vera-telemetry.v1");
                    socket.Options.AddSubProtocol("vera-auth." + match.Groups[2].Value);
                    await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), ct);
                    if (socket.SubProtocol != "vera-telemetry.v1") throw new InvalidDataException();
                    _pid = pid;
                    lastError = null;
                    log?.Invoke($"VERA20K 遥测已连接 (PID={pid})");
                    await ReceiveAsync(socket, pid, ct);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WebSocketException
                or JsonException or InvalidDataException or InvalidOperationException or KeyNotFoundException or FormatException)
            {
                // Never log URLs, credentials or payloads.
                var error = ex.GetType().Name;
                if (lastError != error) log?.Invoke($"等待 VERA20K 遥测重连 ({error})");
                lastError = error;
            }
            finally
            {
                if (_pid != 0)
                {
                    _pid = 0;
                    SnapshotProduced?.Invoke(new HudSnapshot());
                }
            }
            await Task.Delay(1000, ct);
        }
    }

    private async Task ReceiveAsync(ClientWebSocket socket, int pid, CancellationToken ct)
    {
        var launch = VeraSpawnInfo.Read(Path.Combine(gameDir, "spawn.ini"));
        var buffer = new byte[65536];
        using var frame = new MemoryStream();
        while (!ct.IsCancellationRequested)
        {
            var part = await socket.ReceiveAsync(buffer.AsMemory(), ct);
            if (part.MessageType == WebSocketMessageType.Close) return;
            if (part.MessageType != WebSocketMessageType.Text) continue;
            if (frame.Length + part.Count > 16 * 1024 * 1024) throw new InvalidDataException();
            frame.Write(buffer, 0, part.Count);
            if (!part.EndOfMessage) continue;
            using var doc = JsonDocument.Parse(frame.GetBuffer().AsMemory(0, (int)frame.Length));
            rules?.ReloadIfChanged();
            SnapshotProduced?.Invoke(launch.Apply(ConvertSnapshot(doc.RootElement, pid, rules)));
            frame.SetLength(0);
        }
    }

    public static HudSnapshot ConvertSnapshot(JsonElement root, int pid, UnitFilterRules? rules = null)
    {
        if (root.GetProperty("version").GetInt32() != 32) throw new InvalidDataException();
        var session = root.GetProperty("session");
        var snap = new HudSnapshot
        {
            Pid = pid, ClientRunning = true, Phase = "lobby",
            TimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        };
        if (session.ValueKind != JsonValueKind.Object || !session.GetProperty("live").GetBoolean()
            || session.GetProperty("game_mode").GetString() != "skirmish") return snap;
        string map = session.GetProperty("map_name").GetString() ?? "";
        var houses = root.GetProperty("houses").EnumerateArray();
        bool observer = houses.Any(h => h.GetProperty("passive").GetBoolean()
            && h.TryGetProperty("is_human", out var human) && human.GetBoolean());
        double frameMs = 1000d / 15;
        if (root.TryGetProperty("timing", out var timing) && timing.ValueKind == JsonValueKind.Object)
        {
            if (timing.TryGetProperty("budget_ms", out var budget) && budget.ValueKind == JsonValueKind.Number && budget.GetDouble() > 0)
                frameMs = budget.GetDouble();
            else if (timing.TryGetProperty("tick_hz", out var hz) && hz.GetDouble() > 0)
                frameMs = 1000d / hz.GetDouble();
        }
        var players = houses.Where(h => !h.GetProperty("passive").GetBoolean())
            .Select((h, i) => ReadHouse(h, i, rules, frameMs)).ToArray();
        uint tick = root.GetProperty("tick").GetUInt32();
        return snap with
        {
            Ok = true, Phase = "match", Frame = tick, ElapsedSec = (int)(tick / 15),
            Map = map, MatchId = $"{pid}:{map}", GameMode = 5,
            Observer = new ObserverInfo(observer, observer ? 1 : 0),
            Paused = session.GetProperty("world_paused").GetBoolean() || session.GetProperty("held").GetBoolean(),
            MenuOpen = session.TryGetProperty("menu_open", out var menu) && menu.GetBoolean(),
            Screen = ReadLayout(session),
            Options = new MatchOptions { Speed = session.GetProperty("game_speed").GetInt32(), StolenTech = false },
            Players = players, PlayersInSession = players.Length, PlayersMax = players.Length
        };
    }

    private static ScreenLayout ReadLayout(JsonElement session)
    {
        if (!session.TryGetProperty("hud_layout", out var raw) || raw.ValueKind != JsonValueKind.Object)
            return new();
        ScreenLayout? layout;
        try { layout = raw.Deserialize<ScreenLayout>(); }
        catch (JsonException) { return new(); }
        if (layout is not { Width: >= 640 and <= 8192, Height: >= 480 and <= 8192 }) return new();
        bool Inside(int[]? r) => r is [>= 0, >= 0, > 0, > 0]
            && r[0] <= layout.Width - r[2] && r[1] <= layout.Height - r[3];
        var side = layout.SidebarRect;
        var q = layout.QueueRect;
        var radar = layout.RadarRect;
        if (!Inside(layout.ViewRect) || !Inside(side) || q == null || !Inside(q) || !Inside(radar)
            || q[0] != side[0] || q[2] != side[2] || q[1] < radar[1] + radar[3]
            || q[1] + q[3] > side[1] + side[3]) return new();
        return layout with
        {
            Valid = true, CanvasVerified = true, Windowed = true, SidebarSide = side[0] == 0 ? 0 : 1,
            SidebarSurface = [side[2], side[3]], WindowRect = [0, 0, layout.Width, layout.Height]
        };
    }

    private static PlayerSnapshot ReadHouse(JsonElement house, int index, UnitFilterRules? rules, double frameMs)
    {
        int Number(string key) => house.GetProperty(key).GetInt32();
        string name = house.GetProperty("name").GetString() ?? "";
        int output = Number("power_output"), drain = Number("power_drain");
        var queues = new Dictionary<string, QueueChannel>();
        foreach (var line in house.GetProperty("production").EnumerateArray())
        {
            string? key = line.GetProperty("category").GetString()?.ToLowerInvariant();
            string? id = line.GetProperty("active_type").GetString()
                ?? line.GetProperty("ready_to_place").EnumerateArray().Select(s => s.GetString()).FirstOrDefault();
            if (key == null || string.IsNullOrEmpty(id)) continue;
            queues.TryAdd(key == "ship" ? "navy" : key, new QueueChannel
            {
                Id = id, Pct = Math.Clamp(line.GetProperty("progress").GetInt32(), 0, 54) * 100 / 54,
                Suspended = line.GetProperty("on_hold").GetBoolean() || line.GetProperty("suspended").GetBoolean(),
                Next = line.GetProperty("queue").EnumerateArray().Select(s => s.GetString() ?? "").ToArray()
            });
        }
        bool detailed = house.TryGetProperty("hud", out var hud) && hud.ValueKind == JsonValueKind.Object;
        // An empty detailed roster is authoritative, even if the legacy summary contains factory objects.
        var rows = detailed ? hud.GetProperty("units") : house.GetProperty("roster");
        var units = new List<UnitCountItem>();
        foreach (var row in rows.EnumerateArray())
        {
            if (!detailed && row.GetProperty("category").GetString() == "Structure") continue;
            string id = row.GetProperty(detailed ? "id" : "type_name").GetString()?.ToUpperInvariant() ?? "";
            bool loaded = detailed && row.GetProperty("loaded").GetBoolean();
            if (id.Length == 0 || rules?.ShouldExclude(id, loaded, loaded) == true) continue;
            units.Add(new UnitCountItem
            {
                Id = UnitIdentity.Default.Canonicalize(id), Count = row.GetProperty("count").GetInt32(),
                Hp = detailed ? row.GetProperty("hp").GetInt32() : 0,
                MaxHp = detailed ? row.GetProperty("maxhp").GetInt32() : 0,
                Veterancy = detailed ? row.GetProperty("veterancy").GetInt32() : 0
            });
        }
        var supers = new List<SuperWeaponState>();
        if (detailed)
        {
            foreach (var row in hud.GetProperty("supers").EnumerateArray())
            {
                var sw = row.Deserialize<SuperWeaponState>();
                if (sw == null || string.IsNullOrEmpty(sw.Id)) continue;
                supers.Add(sw with
                {
                    Hidden = ProductionCollector.IsHiddenCameo(sw.Id),
                    RemainingSec = (int)Math.Ceiling(sw.Left * frameMs / 1000)
                });
            }
        }
        return new PlayerSnapshot
        {
            Index = index, Slot = index, Name = name, Country = name, Faction = name,
            Side = Number("side_index"), Human = house.GetProperty("is_human").GetBoolean(),
            Color = house.GetProperty("color").Deserialize<int[]>() is { Length: 3 } rgb ? rgb : [146,152,143],
            Cash = Number("credits"), Spent = Number("spent"), Score = Number("score"),
            Power = [output, drain, output - drain], Queues = queues,
            Flags = new PlayerFlags { Defeated = house.GetProperty("defeated").GetBoolean() ? 1 : 0 },
            Supers = supers,
            UnitTypes = units.GroupBy(u => u.Id)
                .Select(group => new UnitCountItem
                {
                    Id = group.Key, Count = group.Sum(u => u.Count),
                    Hp = (int)Math.Min(int.MaxValue, group.Sum(u => (long)u.Hp)),
                    MaxHp = (int)Math.Min(int.MaxValue, group.Sum(u => (long)u.MaxHp)),
                    Veterancy = group.Max(u => u.Veterancy)
                }).ToArray()
        };
    }
}

/// <summary>Offline MO 3.3.6 single-observer spawn. Telemetry names AI houses Computer1, Computer2 etc.</summary>
public sealed class VeraSpawnInfo
{
    // Selectable country order from the MO 3.3.6 --probe response.
    private static readonly string[] Countries = [
        "UnitedStates", "Europeans", "Pacific", "USSR", "Latin", "Chinese",
        "PsiCorps", "ScorpionCell", "Headquaters", "Guild1", "Guild2", "Guild3"
    ];
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    public static VeraSpawnInfo Read(string path) => File.Exists(path) ? Parse(File.ReadLines(path)) : new();

    public static VeraSpawnInfo Parse(IEnumerable<string> lines)
    {
        var info = new VeraSpawnInfo();
        string section = "";
        foreach (string raw in lines)
        {
            string line = raw.Split(';', 2)[0].Trim();
            int eq = line.IndexOf('=');
            if (line.StartsWith('[') && line.EndsWith(']')) section = line[1..^1];
            else if (eq > 0)
                info._values[section + "/" + line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        return info;
    }

    public HudSnapshot Apply(HudSnapshot snapshot)
    {
        if (!snapshot.Ok || !snapshot.Observer.IsObserver ||
            _values.GetValueOrDefault("Settings/PlayerCount") != "1" ||
            !string.Equals(snapshot.Map, _values.GetValueOrDefault("Settings/Scenario"), StringComparison.OrdinalIgnoreCase))
            return snapshot;
        PlayerSnapshot Resolve(PlayerSnapshot player)
        {
            if (player.Human || !player.Name.StartsWith("Computer", StringComparison.Ordinal) ||
                !int.TryParse(player.Name.AsSpan(8), out int n) || n is < 1 or > 7 ||
                !int.TryParse(_values.GetValueOrDefault($"HouseCountries/Multi{n+1}"), out int id) ||
                id < 0 || id >= Countries.Length || id / 3 != player.Side) return player;
            return player with { Country = Countries[id], Faction = Countries[id], UiName = $"电脑 {n}" };
        }
        return snapshot with
        {
            MapUiName = _values.GetValueOrDefault("Settings/UIMapName") ?? snapshot.Map,
            Players = snapshot.Players.Select(Resolve).ToArray()
        };
    }
}
