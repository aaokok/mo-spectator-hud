using System.Diagnostics;
using MoHud.Contracts;

namespace MoHud.Memory.Feeds;

/// <summary>One live feed at a time. Mock and replay never start this watcher.</summary>
public sealed class AutoGameDataFeed(Func<IGameDataFeed> original, Func<string, IGameDataFeed> vera,
    Action<string>? log = null) : IGameDataFeed
{
    private CancellationTokenSource? _stop;
    private Task? _worker;
    private volatile IGameDataFeed? _current;
    public string Mode => _current?.Mode ?? "real";
    public int SampleIntervalMs { get; set; } = 50;
    public int AttachedPid => _current switch
    {
        MemoryGameDataFeed m => m.AttachedPid,
        VeraTelemetryFeed v => v.AttachedPid,
        _ => 0
    };
    public event Action<HudSnapshot>? SnapshotProduced;
    internal Func<string?> DetectVera { get; init; } = FindVera;

    private static string? FindVera()
    {
        string? directory = null;
        foreach (var process in Process.GetProcessesByName("vera20k"))
        {
            using (process)
            {
                try
                {
                    var path = process.MainModule?.FileName;
                    if (path is null || !Path.GetFileName(path).Equals("vera20k.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    directory ??= Path.GetDirectoryName(path);
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        return directory;
    }

    public Task StartAsync(CancellationToken ct)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _stop = source;
        _worker = Task.Run(() => WatchAsync(source.Token));
        return Task.CompletedTask;
    }

    private async Task WatchAsync(CancellationToken ct)
    {
        string? directory = null;
        void Forward(HudSnapshot snap) => SnapshotProduced?.Invoke(snap);
        async Task Detach()
        {
            if (_current is not { } old) return;
            _current = null;
            old.SnapshotProduced -= Forward;
            await old.DisposeAsync().ConfigureAwait(false);
        }
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    // Keep a running original match attached until that process exits.
                    var found = _current is MemoryGameDataFeed { AttachedPid: > 0 } ? null : DetectVera();
                    if (_current is null || !string.Equals(directory, found, StringComparison.OrdinalIgnoreCase))
                    {
                        await Detach();
                        ct.ThrowIfCancellationRequested();
                        Forward(new HudSnapshot { Phase = "loading" });
                        directory = found;
                        var next = found == null ? original() : vera(found);
                        if (found == null) next.SampleIntervalMs = SampleIntervalMs;
                        _current = next;
                        next.SnapshotProduced += Forward;
                        await next.StartAsync(ct);
                        log?.Invoke(found == null ? "自动识别：等待原版或 Rust 对局" : "自动识别：Rust 遥测");
                    }
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    await Detach();
                    log?.Invoke($"等待重新检测引擎 ({ex.GetType().Name})");
                }
                await Task.Delay(500, ct);
            }
        }
        finally { await Detach(); }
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
}
