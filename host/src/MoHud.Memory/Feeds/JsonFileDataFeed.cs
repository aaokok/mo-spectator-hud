using System.Text.Json;
using MoHud.Contracts;

namespace MoHud.Memory.Feeds;

/// <summary>
/// 外部 JSON 文件回放源（限定读取回放目录内受控 schema 2 文件，坏帧自动保留上次有效快照并等待恢复）。
/// </summary>
public sealed class JsonFileDataFeed : IGameDataFeed
{
    private const int MaxReplayBytes = 8 * 1024 * 1024;
    private readonly string _folder;
    private readonly string _filePath;
    private readonly Action<string>? _log;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private DateTime _lastWriteUtc;
    private HudSnapshot _cached;
    private bool _failed;

    public string Mode => "file";
    public int SampleIntervalMs { get; set; } = 100;
    public event Action<HudSnapshot>? SnapshotProduced;

    private JsonFileDataFeed(string folder, string path, DateTime lastWriteUtc, HudSnapshot initial, Action<string>? log)
    {
        _folder = folder;
        _filePath = path;
        _lastWriteUtc = lastWriteUtc;
        _cached = initial;
        _log = log;
    }

    public static async Task<JsonFileDataFeed> OpenReplayAsync(string directory, string? name, Action<string>? log = null)
    {
        if (string.IsNullOrWhiteSpace(name) ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(name) != name)
            throw new ArgumentException("回放文件必须是 data/replays 内的 JSON 文件名");

        string folder = Path.GetFullPath(directory);
        string path = Path.Combine(folder, name);
        try
        {
            DateTime stamp = File.GetLastWriteTimeUtc(path);
            var snap = await ReadSnapshotAsync(folder, path, CancellationToken.None).ConfigureAwait(false);
            return new JsonFileDataFeed(folder, path, stamp, snap, log);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new InvalidDataException("无法读取回放文件或回放格式无效", ex);
        }
    }

    public Task StartAsync(CancellationToken ct)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _cts = source;
        _loopTask = Task.Run(() => RunAsync(source.Token), source.Token);
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        var source = _cts;
        if (source is null) return;
        _cts = null;
        try
        {
            await source.CancelAsync().ConfigureAwait(false);
            if (_loopTask is not null) await _loopTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        finally { source.Dispose(); }
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    private async Task RunAsync(CancellationToken ct)
    {
        long lastSent = long.MinValue;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                DateTime stamp = File.GetLastWriteTimeUtc(_filePath);
                if (stamp != _lastWriteUtc || _failed)
                {
                    _cached = await ReadSnapshotAsync(_folder, _filePath, ct).ConfigureAwait(false);
                    _lastWriteUtc = stamp;
                    lastSent = long.MinValue;
                }
                _failed = false;
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (lastSent == long.MinValue || now - lastSent >= 500)
                {
                    lastSent = now;
                    SnapshotProduced?.Invoke(_cached with { TimestampMs = now });
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                if (!_failed) _log?.Invoke($"回放更新失败: {ex.Message}");
                _failed = true;
            }
            await Task.Delay(Math.Clamp(SampleIntervalMs, 50, 1000), ct).ConfigureAwait(false);
        }
    }

    private static async Task<HudSnapshot> ReadSnapshotAsync(string folder, string path, CancellationToken ct)
    {
        if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0 ||
            (File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new InvalidDataException("回放文件及目录必须是普通文件系统项");

        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            4096,
            useAsync: true);
        if (stream.Length is <= 0 or > MaxReplayBytes)
            throw new InvalidDataException("回放文件大小超出限制");

        var bytes = new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes, ct).ConfigureAwait(false);
        var snap = JsonSerializer.Deserialize<HudSnapshot>(
            bytes.AsSpan(bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) ? 3 : 0));
        if (snap is null || snap.Schema != 2 || snap.Map is null || snap.Phase is null || snap.Players is null ||
            snap.Menu is null || snap.Options is null || snap.Observer is null || snap.NodeNames is null ||
            snap.Screen is not
            {
                ViewRect.Length: 4, SidebarRect.Length: 4, WindowRect.Length: 4,
                SidebarSurface.Length: 2, RadarRect.Length: 4, RadarViewRect.Length: 4
            } ||
            !double.IsFinite(snap.Screen.RadarScale) ||
            snap.Players.Any(p => p is null ||
                p.Color is not { Length: 3 } || p.Power is not { Length: 3 } || p.Infiltration is null || p.Flags is null ||
                p.Name is null || p.UiName is null || p.Country is null || p.Faction is null ||
                p.UnitTypes is null || p.UnitTypes.Any(u => u is null || string.IsNullOrEmpty(u.Id)) ||
                p.Supers is null || p.Supers.Any(sw => sw is null || string.IsNullOrEmpty(sw.Id)) ||
                p.Queues is null || p.Queues.Values.Any(q => q is null || q.Id is null || q.Next is null || q.Next.Any(x => x is null))))
            throw new InvalidDataException("回放不符合 HUD schema 2");

        return snap;
    }
}
