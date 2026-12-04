using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using MoHud.Contracts;

namespace MoHud.Server.State;

public readonly record struct SnapshotRecord(
    HudSnapshot Snapshot,
    string Json,
    long Seq,
    long ReceivedAtMs);

/// <summary>
/// 快照发布旁路观察者接口：实现必须非阻塞、不抛出未捕获异常，以免影响采集与 SSE 主链路。
/// </summary>
public interface ISnapshotObserver
{
    void OnSnapshot(in SnapshotRecord record);
}

/// <summary>
/// 实时快照中心与内存日志中心：慢订阅者自动丢旧保新，保证零内存积压与毫秒级推送。
/// </summary>
public sealed class SnapshotHub
{
    private readonly ConcurrentDictionary<Guid, Channel<string>> _snapshotSubs = new();
    private readonly ConcurrentDictionary<Guid, Channel<string>> _cursorSubs = new();
    private readonly ConcurrentDictionary<Guid, ISnapshotObserver> _observers = new();
    private readonly object _lock = new();

    private HudSnapshot _latest = new();
    private string _latestJson = JsonSerializer.Serialize(new HudSnapshot());
    private long _seq;
    private long _updatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public Guid RegisterObserver(ISnapshotObserver observer)
    {
        var id = Guid.NewGuid();
        _observers[id] = observer;
        return id;
    }

    public void UnregisterObserver(Guid id) => _observers.TryRemove(id, out _);

    public (HudSnapshot Snapshot, string Json, long Seq, long AgeMs) GetLatest()
    {
        lock (_lock)
        {
            long age = Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - _updatedAtMs);
            return (_latest, _latestJson, _seq, age);
        }
    }

    public int CursorSubscriberCount => _cursorSubs.Count;

    public void PublishSnapshot(HudSnapshot snapshot)
    {
        string payload = JsonSerializer.Serialize(snapshot);
        SnapshotRecord record;
        lock (_lock)
        {
            _latest = snapshot;
            _latestJson = payload;
            _seq++;
            _updatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string envelope = $"{{\"seq\":{_seq},\"age_ms\":0,\"state\":{payload}}}";
            foreach (var ch in _snapshotSubs.Values) ch.Writer.TryWrite(envelope);
            record = new SnapshotRecord(snapshot, payload, _seq, _updatedAtMs);
        }

        if (_observers.IsEmpty) return;
        foreach (var observer in _observers.Values)
        {
            try { observer.OnSnapshot(in record); }
            catch { }
        }
    }

    public void PublishCursor(CursorPoint point)
    {
        if (_cursorSubs.IsEmpty) return;
        string json = JsonSerializer.Serialize(point);
        foreach (var ch in _cursorSubs.Values)
            ch.Writer.TryWrite(json);
    }

    public (Guid Id, ChannelReader<string> Reader) SubscribeSnapshots()
    {
        var id = Guid.NewGuid();
        var ch = Channel.CreateBounded<string>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });
        lock (_lock)
        {
            _snapshotSubs[id] = ch;
            var (_, json, seq, age) = GetLatest();
            ch.Writer.TryWrite($"{{\"seq\":{seq},\"age_ms\":{age},\"state\":{json}}}");
        }
        return (id, ch.Reader);
    }

    public void UnsubscribeSnapshots(Guid id)
    {
        if (_snapshotSubs.TryRemove(id, out var ch)) ch.Writer.TryComplete();
    }

    public (Guid Id, ChannelReader<string> Reader) SubscribeCursor()
    {
        var id = Guid.NewGuid();
        var ch = Channel.CreateBounded<string>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });
        _cursorSubs[id] = ch;
        return (id, ch.Reader);
    }

    public void UnsubscribeCursor(Guid id)
    {
        if (_cursorSubs.TryRemove(id, out var ch)) ch.Writer.TryComplete();
    }
}

public sealed class AppLogStore
{
    private const int MaxEntries = 500;
    private readonly LinkedList<LogEntry> _entries = new();
    private readonly object _lock = new();
    private readonly string? _logFile;
    private readonly object _fileLock = new();
    private bool _fileFailed;

    public AppLogStore(string? logDir = null)
    {
        if (!string.IsNullOrEmpty(logDir))
        {
            Directory.CreateDirectory(logDir);
            _logFile = Path.Combine(logDir, "mo_hud.log");
        }
    }

    public void Add(string message, string level = "INFO")
    {
        var entry = new LogEntry(DateTime.Now.ToString("HH:mm:ss.fff"), level, message);
        lock (_lock)
        {
            _entries.AddLast(entry);
            while (_entries.Count > MaxEntries) _entries.RemoveFirst();
        }
        if (_logFile is null) return;
        lock (_fileLock)
        {
            try
            {
                if (File.Exists(_logFile) && new FileInfo(_logFile).Length > 2 * 1024 * 1024)
                    File.Move(_logFile, _logFile + ".1", overwrite: true);
                File.AppendAllText(_logFile, $"[{entry.Timestamp}] [{entry.Level}] {entry.Message}{Environment.NewLine}");
                _fileFailed = false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (_fileFailed) return;
                _fileFailed = true;
                lock (_lock)
                {
                    _entries.AddLast(new LogEntry(entry.Timestamp, "WARN", $"日志文件写入失败: {ex.Message}"));
                    while (_entries.Count > MaxEntries) _entries.RemoveFirst();
                }
            }
        }
    }

    public IReadOnlyList<LogEntry> GetAll()
    {
        lock (_lock) return _entries.ToList();
    }
}
