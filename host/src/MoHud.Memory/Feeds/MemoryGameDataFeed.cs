using MoHud.Contracts;
using MoHud.Memory.Collectors;
using MoHud.Memory.Core;
using MoHud.Memory.Rules;

namespace MoHud.Memory.Feeds;

/// <summary>
/// 实机只读内存采集源：检测逻辑帧变化后零写盘直推快照，空闲自动退避。
/// </summary>
public sealed class MemoryGameDataFeed : IGameDataFeed
{
    private readonly ProcessSession _session = new();
    private readonly MatchAndScreenCollector _matchCollector = new();
    private readonly HouseCollector _houseCollector = new();
    private readonly UnitFilterRules _unitRules;
    private readonly UnitCollector _unitCollector;
    private readonly ProductionCollector _prodCollector = new();
    private readonly Action<string>? _log;

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private uint _lastFrame = uint.MaxValue;
    private long _lastEmitMs;

    public string Mode => "real";
    public int SampleIntervalMs { get; set; } = 50;
    public int AttachedPid { get; private set; }
    public event Action<HudSnapshot>? SnapshotProduced;

    public MemoryGameDataFeed(string? unitRulesIniPath = null, string? morphJsonPath = null, Action<string>? log = null)
    {
        _unitRules = new UnitFilterRules(unitRulesIniPath, morphJsonPath);
        _unitCollector = new UnitCollector(_unitRules);
        _log = log;
    }

    public Task StartAsync(CancellationToken ct)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loopTask = Task.Run(() => RunLoopAsync(_cts.Token), _cts.Token);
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
        AttachedPid = 0;
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    /// <summary>
    /// 给定已附加的 IMemoryReader 执行单帧采集（便于离线单元测试复用）。
    /// </summary>
    public HudSnapshot CollectFromReader(IMemoryReader reader, string? gameInstallDir, bool clientRunning)
    {
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var meta = _matchCollector.Collect(reader, gameInstallDir);
        var houses = _houseCollector.Collect(reader, meta.ObserverPtr);
        bool matchReady = houses.Count > 0 && (meta.Frame > 0 || meta.Screen.Valid);
        string phase = _session.ComputePhase(reader.IsAttached, matchReady, clientRunning, nowMs);

        var (menuOpen, menuSignals) = ProcessSession.DetectMenu(reader, reader.ProcessId);
        var ownerSet = houses.Select(h => h.HousePtr).ToHashSet();
        var units = _unitCollector.Collect(reader, ownerSet);
        var supers = _prodCollector.CollectSupers(reader, meta.Frame, ownerSet);

        var players = new List<PlayerSnapshot>(houses.Count);
        foreach (var h in houses)
        {
            var queues = _prodCollector.CollectQueues(reader, h.PrimaryFactories);
            units.ByOwner.TryGetValue(h.HousePtr, out var unitList);
            supers.TryGetValue(h.HousePtr, out var superList);

            players.Add(h.BaseSnapshot with
            {
                Queues = queues,
                UnitTypes = unitList ?? [],
                Supers = superList ?? []
            });
        }

        return new HudSnapshot
        {
            Ok = matchReady,
            Pid = reader.ProcessId,
            TimestampMs = nowMs,
            Phase = phase,
            ClientRunning = clientRunning,
            Frame = meta.Frame,
            ElapsedSec = meta.ElapsedSec,
            Paused = meta.Paused,
            MenuOpen = menuOpen,
            Menu = menuSignals,
            GameMode = meta.GameMode,
            PlayersInSession = meta.PlayersInSession,
            PlayersMax = meta.PlayersMax,
            OutOfSync = meta.OutOfSync,
            Map = meta.Map,
            MapUiName = meta.MapUiName,
            MapFile = meta.MapFile,
            SessionFile = meta.SessionFile,
            Options = meta.Options,
            Observer = meta.Observer,
            UnitAggSkipped = units.SkippedCount,
            Screen = meta.Screen,
            NodeNames = meta.NodeNames,
            Players = players
        };
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        using var reader = new Win32MemoryReader();
        long lastRuleCheckMs = 0;

        while (!ct.IsCancellationRequested)
        {
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (nowMs - lastRuleCheckMs >= 1000)
            {
                _unitRules.ReloadIfChanged();
                lastRuleCheckMs = nowMs;
            }

            if (reader.IsAttached && !reader.IsProcessAlive())
            {
                _log?.Invoke($"游戏进程已退出 (PID={reader.ProcessId})，回到等待态");
                reader.Detach();
                AttachedPid = 0;
                ClearAllCaches();
            }

            if (!reader.IsAttached)
            {
                var located = _session.LocateGameProcess();
                if (located is not null && reader.Attach(located.Value.Pid))
                {
                    AttachedPid = located.Value.Pid;
                    ClearAllCaches();
                    _log?.Invoke($"已只读附加游戏进程 gamemd.exe (PID={AttachedPid})");
                }
            }

            if (reader.IsAttached)
            {
                reader.TryReadUInt32(YrOffsets.CurrentFrame, out uint frame);
                // 逻辑帧变化或距上次推送超过 500ms（保证暂停/加载态保活）即刻采集推送
                if (frame != _lastFrame || nowMs - _lastEmitMs >= 500)
                {
                    var snap = CollectFromReader(reader, _session.GameInstallDir, true);
                    _lastFrame = frame;
                    _lastEmitMs = nowMs;
                    SnapshotProduced?.Invoke(snap);
                }
                await Task.Delay(Math.Clamp(SampleIntervalMs, 16, 1000), ct);
            }
            else
            {
                bool clientRunning = _session.IsMoClientRunning();
                string phase = _session.ComputePhase(false, false, clientRunning, nowMs);
                if (nowMs - _lastEmitMs >= 500)
                {
                    _lastEmitMs = nowMs;
                    SnapshotProduced?.Invoke(new HudSnapshot
                    {
                        Ok = false,
                        TimestampMs = nowMs,
                        Phase = phase,
                        ClientRunning = clientRunning
                    });
                }
                await Task.Delay(400, ct);
            }
        }
    }

    private void ClearAllCaches()
    {
        _lastFrame = uint.MaxValue;
        _houseCollector.ClearCache();
        _unitCollector.ClearCache();
        _prodCollector.ClearCache();
    }
}
