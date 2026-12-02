using System.Text.Json;
using MoHud.Contracts;

namespace MoHud.Memory.Feeds;

/// <summary>
/// 外部 JSON 文件回放源（支持加载旧版 hud_bridge.exe 输出或脱敏对局帧用于回归验证）。
/// </summary>
public sealed class JsonFileDataFeed : IGameDataFeed
{
    private readonly string _filePath;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private DateTime _lastWriteUtc;
    private HudSnapshot? _cached;

    public string Mode => "file";
    public int SampleIntervalMs { get; set; } = 100;
    public event Action<HudSnapshot>? SnapshotProduced;

    public JsonFileDataFeed(string filePath) => _filePath = filePath;

    public Task StartAsync(CancellationToken ct)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loopTask = Task.Run(() => RunAsync(_cts.Token), _cts.Token);
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        if (_cts is not null)
        {
            await _cts.CancelAsync().ConfigureAwait(false);
            if (_loopTask is not null)
            {
                try { await _loopTask.ConfigureAwait(false); } catch (OperationCanceledException) { }
            }
            _cts.Dispose();
            _cts = null;
        }
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (File.Exists(_filePath))
                {
                    DateTime writeUtc = File.GetLastWriteTimeUtc(_filePath);
                    if (_cached is null || writeUtc != _lastWriteUtc)
                    {
                        string json = await File.ReadAllTextAsync(_filePath, ct);
                        var parsed = JsonSerializer.Deserialize<HudSnapshot>(json);
                        if (parsed is not null)
                        {
                            _cached = parsed;
                            _lastWriteUtc = writeUtc;
                            SnapshotProduced?.Invoke(parsed with { TimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
                        }
                    }
                }
            }
            catch { }

            await Task.Delay(Math.Clamp(SampleIntervalMs, 50, 1000), ct);
        }
    }
}
