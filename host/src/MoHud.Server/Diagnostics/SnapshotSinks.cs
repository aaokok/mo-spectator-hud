using System.Text;
using System.Text.Json;
using MoHud.Contracts;
using MoHud.Server.State;

namespace MoHud.Server.Diagnostics;

public readonly record struct SnapshotSinkItem(
    SnapshotRecord Record,
    RecordDecision Decision,
    DiagnosticsConfig Config,
    string? Note = null);

/// <summary>
/// 快照输出通道抽象：各 Sink 职责单一、彼此隔离，新增输出格式无需修改录制协调器。
/// </summary>
public interface ISnapshotSink : IAsyncDisposable
{
    Task WriteAsync(SnapshotSinkItem item, CancellationToken ct);
    Task FlushAsync(CancellationToken ct);
}

/// <summary>
/// 按对局切分的 JSONL 落盘通道：复用已序列化快照 JSON，强制单文件大小上限并在切文件时触发配额轮转。
/// </summary>
public sealed class JsonlMatchSink : ISnapshotSink
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly DiagnosticRetentionManager _retention;
    private readonly AppLogStore _logs;

    private StreamWriter? _writer;
    private string? _activePath;
    private string? _activeMatchKey;
    private long _activeBytes;
    private int _partIndex;
    private bool _ioFailed;

    public string ActiveFileName => string.IsNullOrEmpty(_activePath) ? "" : Path.GetFileName(_activePath);
    public string? ActiveFilePath => _activePath;

    public JsonlMatchSink(DiagnosticRetentionManager retention, AppLogStore logs)
    {
        _retention = retention;
        _logs = logs;
    }

    public async Task WriteAsync(SnapshotSinkItem item, CancellationToken ct)
    {
        if (!item.Decision.ShouldPersist) return;

        var snap = item.Record.Snapshot;
        long maxFileBytes = Math.Max(1L, item.Config.MaxMatchFileMb) * 1024L * 1024L;
        string matchKey = BuildSessionKey(snap);

        try
        {
            bool needRoll =
                _writer is null ||
                item.Decision.IsNewMatchSession ||
                (snap.Ok && !string.Equals(matchKey, _activeMatchKey, StringComparison.Ordinal)) ||
                _activeBytes >= maxFileBytes;

            if (needRoll)
            {
                bool isContinuation = _writer is not null && !item.Decision.IsNewMatchSession &&
                                      string.Equals(matchKey, _activeMatchKey, StringComparison.Ordinal);
                _partIndex = isContinuation ? _partIndex + 1 : 0;
                await RotateFileAsync(snap, matchKey, item.Config, ct).ConfigureAwait(false);
            }

            if (_writer is null) return;

            string line = FormatJsonLine(item.Record, item.Decision.Reasons, item.Note);
            await _writer.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
            _activeBytes += Utf8NoBom.GetByteCount(line) + Environment.NewLine.Length;

            // 关键事件立即刷盘，保证强退不丢首帧与异动帧
            if (item.Decision.IsNewMatchSession ||
                item.Decision.Reasons.Contains("roster_change") ||
                item.Decision.Reasons.Contains("anomaly"))
            {
                await _writer.FlushAsync(ct).ConfigureAwait(false);
            }

            _ioFailed = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!_ioFailed)
            {
                _ioFailed = true;
                _logs.Add($"快照诊断文件写入失败（已自动降级跳过）: {ex.Message}", "WARN");
            }
            await CloseWriterAsync().ConfigureAwait(false);
        }
    }

    public async Task FlushAsync(CancellationToken ct)
    {
        if (_writer is null) return;
        try { await _writer.FlushAsync(ct).ConfigureAwait(false); }
        catch { }
    }

    public async ValueTask DisposeAsync()
    {
        await CloseWriterAsync().ConfigureAwait(false);
    }

    public static string FormatJsonLine(in SnapshotRecord record, IReadOnlyList<string> reasons, string? note = null)
    {
        string reasonsJson = JsonSerializer.Serialize(reasons);
        string noteJson = JsonSerializer.Serialize(note ?? "");
        return $"{{\"ts\":{record.ReceivedAtMs},\"seq\":{record.Seq},\"reasons\":{reasonsJson},\"note\":{noteJson},\"state\":{record.Json}}}";
    }

    private async Task RotateFileAsync(HudSnapshot snap, string matchKey, DiagnosticsConfig config, CancellationToken ct)
    {
        await CloseWriterAsync().ConfigureAwait(false);
        Directory.CreateDirectory(_retention.MatchesDir);

        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string mapSlug = SanitizeSlug(
            !string.IsNullOrWhiteSpace(snap.Map) ? snap.Map :
            !string.IsNullOrWhiteSpace(snap.MapFile) ? snap.MapFile : "idle",
            28);
        string partSuffix = _partIndex > 0 ? $"_p{_partIndex + 1}" : "";
        string fileName = $"{stamp}_pid{snap.Pid}_{mapSlug}{partSuffix}.jsonl";
        string fullPath = Path.Combine(_retention.MatchesDir, fileName);

        // 防止同秒切局重名冲突
        if (File.Exists(fullPath))
            fullPath = Path.Combine(_retention.MatchesDir, $"{stamp}_{Guid.NewGuid().ToString("N")[..6]}_pid{snap.Pid}_{mapSlug}.jsonl");

        var stream = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.Read, 8192, useAsync: true);
        _writer = new StreamWriter(stream, Utf8NoBom);
        _activePath = fullPath;
        _activeMatchKey = matchKey;
        _activeBytes = 0;

        _retention.Enforce(config, _activePath);
        await Task.CompletedTask;
    }

    private async Task CloseWriterAsync()
    {
        var w = _writer;
        _writer = null;
        if (w is null) return;
        try { await w.FlushAsync().ConfigureAwait(false); } catch { }
        try { await w.DisposeAsync().ConfigureAwait(false); } catch { }
    }

    private static string BuildSessionKey(HudSnapshot snap) =>
        !string.IsNullOrWhiteSpace(snap.MatchId) ? snap.MatchId! : $"{snap.Pid}:{snap.MapFile}:{snap.Map}";

    public static string SanitizeSlug(string raw, int maxLen)
    {
        var sb = new StringBuilder(Math.Min(raw.Length, maxLen));
        foreach (char c in raw)
        {
            if (sb.Length >= maxLen) break;
            if (char.IsLetterOrDigit(c) || c is '_' or '-') sb.Append(c);
            else if (c is ' ' or '.') sb.Append('_');
        }
        string slug = sb.ToString().Trim('_');
        return string.IsNullOrEmpty(slug) ? "match" : slug;
    }
}

/// <summary>
/// 精简诊断摘要通道：将开局首帧、阵营/国旗变化与异常告警写入 mo_hud.log，便于一眼排障。
/// </summary>
public sealed class SummaryLogSink : ISnapshotSink
{
    private readonly AppLogStore _logs;

    public SummaryLogSink(AppLogStore logs)
    {
        _logs = logs;
    }

    public Task WriteAsync(SnapshotSinkItem item, CancellationToken ct)
    {
        if (!item.Decision.ShouldLogSummary) return Task.CompletedTask;

        var snap = item.Record.Snapshot;
        string tags = string.Join(",", item.Decision.Reasons);
        string mapName = !string.IsNullOrWhiteSpace(snap.MapUiName) ? snap.MapUiName :
                         !string.IsNullOrWhiteSpace(snap.Map) ? snap.Map : snap.MapFile;

        var playerSummaries = new List<string>(snap.Players.Count);
        foreach (var p in snap.Players.OrderBy(x => x.Index))
        {
            string display = !string.IsNullOrWhiteSpace(p.UiName) ? p.UiName : p.Name;
            string obs = p.IsObserverHouse ? " OBS" : "";
            string def = p.Flags.Defeated != 0 ? " DEF" : "";
            playerSummaries.Add(
                $"#{p.Index} {display} country={p.Country} faction={p.Faction} side={p.Side} spawn={p.Spawn} allies=0x{p.AlliesMask:X}{obs}{def}");
        }

        string level = item.Decision.Reasons.Contains("anomaly") || item.Decision.Reasons.Contains("out_of_sync")
            ? "WARN"
            : "INFO";
        _logs.Add(
            $"[DIAG:{tags}] map=\"{mapName}\" pid={snap.Pid} frame={snap.Frame} match={snap.MatchId} players=[{string.Join("; ", playerSummaries)}]",
            level);
        return Task.CompletedTask;
    }

    public Task FlushAsync(CancellationToken ct) => Task.CompletedTask;
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
