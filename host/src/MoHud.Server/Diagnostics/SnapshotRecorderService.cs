using System.Text;
using System.Threading.Channels;
using MoHud.Contracts;
using MoHud.Server.State;

namespace MoHud.Server.Diagnostics;

/// <summary>
/// 快照诊断录制协调器（高内聚、低耦合）：
/// 以只读旁路观察者接入 SnapshotHub，经单消费者有界 Channel 异步执行策略判定、环形黑匣子缓冲、
/// JSONL 对局落盘、mo_hud.log 摘要输出与一键抓拍回放导出，全程零阻塞主采集/SSE 链路。
/// </summary>
public sealed class SnapshotRecorderService : ISnapshotObserver, IAsyncDisposable
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly DiagnosticsConfigStore _configStore;
    private readonly DiagnosticRetentionManager _retention;
    private readonly SnapshotRingBuffer _ringBuffer;
    private readonly ISnapshotTriggerPolicy _policy;
    private readonly JsonlMatchSink _matchSink;
    private readonly IReadOnlyList<ISnapshotSink> _sinks;
    private readonly AppLogStore _logs;
    private readonly Channel<SnapshotRecord> _queue;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _workerTask;

    private long _recordedFrames;
    private long _droppedFrames;
    private volatile bool _disposed;

    public string DiagnosticsDir => _retention.DiagnosticsDir;

    public SnapshotRecorderService(
        string dataDir,
        AppLogStore logs,
        ISnapshotTriggerPolicy? policy = null,
        IEnumerable<ISnapshotSink>? extraSinks = null)
    {
        _logs = logs;
        _retention = new DiagnosticRetentionManager(dataDir);
        _configStore = new DiagnosticsConfigStore(_retention.DiagnosticsDir);
        var initialCfg = _configStore.Get();

        _ringBuffer = new SnapshotRingBuffer(initialCfg.RingBufferFrames);
        _policy = policy ?? new DefaultSnapshotTriggerPolicy();
        _matchSink = new JsonlMatchSink(_retention, logs);

        var sinks = new List<ISnapshotSink> { _matchSink, new SummaryLogSink(logs) };
        if (extraSinks is not null) sinks.AddRange(extraSinks);
        _sinks = sinks;

        // 启动时先执行一次配额清理，防止历史目录超限
        _retention.Enforce(initialCfg);

        _queue = Channel.CreateBounded<SnapshotRecord>(
            new BoundedChannelOptions(64)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            },
            _ => Interlocked.Increment(ref _droppedFrames));
        _workerTask = Task.Run(() => ConsumeLoopAsync(_cts.Token));
    }

    public void OnSnapshot(in SnapshotRecord record)
    {
        if (_disposed) return;
        _ringBuffer.Push(in record);
        if (!_queue.Writer.TryWrite(record))
            Interlocked.Increment(ref _droppedFrames);
    }

    public DiagnosticsConfig GetConfig() => _configStore.Get();

    public DiagnosticsConfig UpdateConfig(DiagnosticsConfigPatch patch)
    {
        var updated = _configStore.Patch(patch);
        _ringBuffer.Resize(updated.RingBufferFrames);
        _retention.Enforce(updated, _matchSink.ActiveFilePath);
        _logs.Add($"快照诊断配置已更新: mode={updated.Mode}, maxFiles={updated.MaxMatchFiles}, maxTotal={updated.MaxTotalMb}MB");
        return updated;
    }

    public DiagnosticsStatus GetStatus()
    {
        var cfg = _configStore.Get();
        var (totalFiles, totalBytes, sessions) = _retention.Inspect(20);
        return new DiagnosticsStatus
        {
            Config = cfg,
            ActiveMatchFile = _matchSink.ActiveFileName,
            RecordedFrames = Interlocked.Read(ref _recordedFrames),
            DroppedFrames = Interlocked.Read(ref _droppedFrames),
            RingBufferCount = _ringBuffer.Count,
            TotalFiles = totalFiles,
            TotalBytes = totalBytes,
            DiagnosticsDir = _retention.DiagnosticsDir,
            Sessions = sessions
        };
    }

    /// <summary>
    /// 手动一键抓拍：将当前帧（及可选最近环形缓冲）写入 data/diagnostics/captures/，
    /// 并可选同步导出单帧 schema 2 JSON 至 data/replays/，供 JsonFileDataFeed 直接离线复现。
    /// </summary>
    public async Task<DiagnosticCaptureResult> CaptureAsync(DiagnosticCaptureRequest req, CancellationToken ct = default)
    {
        var frames = req.IncludeRingBuffer ? _ringBuffer.ToArray() : [];
        if (frames.Length == 0 && _ringBuffer.TryGetLatest(out var latestOnly))
            frames = [latestOnly];

        if (frames.Length == 0)
        {
            return new DiagnosticCaptureResult(false, "", "", 0, "当前暂无可抓拍的快照帧");
        }

        string note = (req.Note ?? "").Trim();
        if (note.Length > 200) note = note[..200];

        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string suffix = Guid.NewGuid().ToString("N")[..4];
        string captureFile = $"{stamp}_{suffix}_manual.jsonl";
        string capturePath = Path.Combine(_retention.CapturesDir, captureFile);

        Directory.CreateDirectory(_retention.CapturesDir);
        await using (var fs = new FileStream(capturePath, FileMode.Create, FileAccess.Write, FileShare.Read, 8192, useAsync: true))
        await using (var sw = new StreamWriter(fs, Utf8NoBom))
        {
            for (int i = 0; i < frames.Length; i++)
            {
                bool isLast = i == frames.Length - 1;
                string[] reasons = isLast ? ["manual_capture"] : ["ring_buffer"];
                string line = JsonlMatchSink.FormatJsonLine(frames[i], reasons, isLast ? note : "");
                await sw.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
            }
            await sw.FlushAsync(ct).ConfigureAwait(false);
        }

        string replayFile = "";
        if (req.ExportReplay)
        {
            var latest = frames[^1];
            replayFile = $"capture_{stamp}_{suffix}.json";
            string replayPath = Path.Combine(_retention.ReplaysDir, replayFile);
            Directory.CreateDirectory(_retention.ReplaysDir);
            await File.WriteAllTextAsync(replayPath, latest.Json, Utf8NoBom, ct).ConfigureAwait(false);
        }

        _retention.Enforce(_configStore.Get(), _matchSink.ActiveFilePath);

        string noteSummary = string.IsNullOrEmpty(note) ? "" : $" ({note})";
        _logs.Add($"已抓拍诊断现场{noteSummary}: {captureFile} ({frames.Length} 帧)" +
                  (string.IsNullOrEmpty(replayFile) ? "" : $"，回放文件: {replayFile}"));

        return new DiagnosticCaptureResult(
            true,
            captureFile,
            replayFile,
            frames.Length,
            $"已保存 {frames.Length} 帧诊断快照");
    }

    public async Task FlushAsync(CancellationToken ct = default)
    {
        foreach (var sink in _sinks)
            await sink.FlushAsync(ct).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _queue.Writer.TryComplete();
        try
        {
            await _workerTask.WaitAsync(TimeSpan.FromMilliseconds(500)).ConfigureAwait(false);
        }
        catch
        {
            try { await _cts.CancelAsync().ConfigureAwait(false); } catch { }
            try { await _workerTask.WaitAsync(TimeSpan.FromMilliseconds(200)).ConfigureAwait(false); } catch { }
        }
        finally
        {
            _cts.Dispose();
        }

        foreach (var sink in _sinks)
        {
            try { await sink.DisposeAsync().ConfigureAwait(false); } catch { }
        }
    }

    private async Task ConsumeLoopAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var record in _queue.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                var cfg = _configStore.Get();
                var decision = _policy.Evaluate(in record, cfg);
                if (!decision.ShouldPersist && !decision.ShouldLogSummary) continue;

                var item = new SnapshotSinkItem(record, decision, cfg);
                foreach (var sink in _sinks)
                {
                    try { await sink.WriteAsync(item, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                    catch { }
                }

                if (decision.ShouldPersist)
                    Interlocked.Increment(ref _recordedFrames);
            }
        }
        catch (OperationCanceledException) { }
    }
}
