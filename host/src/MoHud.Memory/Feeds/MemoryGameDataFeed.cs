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
    private long _matchEpoch;
    private uint _scenario;
    private uint _sampleFrame;
    private bool _inScenario;
    private bool _sampleRejected;

    public string Mode => "real";
    public int SampleIntervalMs { get; set; } = 50;
    public int AttachedPid { get; private set; }
    public event Action<HudSnapshot>? SnapshotProduced;

    public MemoryGameDataFeed(string? unitRulesIniPath = null, Action<string>? log = null,
        string? defaultRulesIniPath = null, Action<string>? ruleWarning = null)
    {
        _unitRules = new UnitFilterRules(unitRulesIniPath, ruleWarning ?? log, defaultRulesIniPath);
        _unitCollector = new UnitCollector(_unitRules);
        _log = log;
    }

    public Task StartAsync(CancellationToken ct)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _cts = source;
        _loopTask = Task.Run(() => RunLoopAsync(source.Token), source.Token);
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        var source = _cts;
        _cts = null;
        try
        {
            if (source is null) return;
            await source.CancelAsync().ConfigureAwait(false);
            if (_loopTask is not null) await _loopTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (source?.IsCancellationRequested == true) { }
        finally
        {
            source?.Dispose();
            AttachedPid = 0;
        }
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    /// <summary>
    /// 给定已附加的 IMemoryReader 执行单帧采集（便于离线单元测试复用）。
    /// </summary>
    public HudSnapshot CollectFromReader(IMemoryReader reader, string? gameInstallDir, bool clientRunning)
    {
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (!reader.TryReadUInt32(YrOffsets.Scenario, out uint scenario) ||
            !reader.TryReadUInt32(YrOffsets.CurrentFrame, out uint frame))
            throw new InvalidDataException("Missing match anchor");

        if (scenario == 0)
        {
            if (_inScenario) ResetMatch();
            return new HudSnapshot
            {
                Pid = reader.ProcessId,
                TimestampMs = nowMs,
                ClientRunning = clientRunning,
                Phase = _session.ComputePhase(reader.IsAttached, false, clientRunning, nowMs)
            };
        }

        if (!_inScenario || scenario != _scenario || unchecked((int)(frame - _sampleFrame)) < 0)
        {
            ResetMatch();
            _scenario = scenario;
            _inScenario = true;
            _matchEpoch++;
        }
        _sampleFrame = frame;

        var meta = _matchCollector.Collect(reader, gameInstallDir);
        var houses = _houseCollector.Collect(reader, meta.ObserverPtr, meta.ScenarioHouseIndices);
        bool matchReady = frame > 0 && houses.Any(h => !h.BaseSnapshot.IsObserverHouse);
        var (menuOpen, menuSignals) = ProcessSession.DetectMenu(reader, reader.ProcessId);

        var players = new List<PlayerSnapshot>(houses.Count);
        int skipped = 0;
        if (matchReady)
        {
            var ownerSet = houses.Select(h => h.HousePtr).ToHashSet();
            var units = _unitCollector.Collect(reader, ownerSet);
            if (!reader.TryReadUInt32(YrOffsets.CurrentFrame, out uint productionFrame))
                throw new InvalidDataException("Missing production frame anchor");
            var supers = _prodCollector.CollectSupers(reader, productionFrame, ownerSet);
            skipped = units.SkippedCount;

            foreach (var h in houses)
            {
                var queues = _prodCollector.CollectQueues(reader, h.PrimaryFactories, h.HousePtr);
                units.ByOwner.TryGetValue(h.HousePtr, out var unitList);
                supers.TryGetValue(h.HousePtr, out var superList);

                players.Add(h.BaseSnapshot with
                {
                    Queues = queues,
                    UnitTypes = unitList ?? [],
                    Supers = superList ?? []
                });
            }
        }

        // 仅在 Scenario 切换或帧号回退（读档/切局）时拒帧，避免后期千单位扫描耗时 > 8 帧导致误拒雪崩
        if (!reader.TryReadUInt32(YrOffsets.Scenario, out uint verifyScenario) || verifyScenario != scenario ||
            !reader.TryReadUInt32(YrOffsets.CurrentFrame, out uint verifyFrame) || unchecked((int)(verifyFrame - frame)) < 0)
            throw new InvalidDataException("Match changed during sampling");

        string phase = _session.ComputePhase(reader.IsAttached, matchReady, clientRunning, nowMs);

        return new HudSnapshot
        {
            Ok = matchReady,
            Pid = reader.ProcessId,
            MatchId = $"{reader.ProcessId}:{_matchEpoch}",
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
            UnitAggSkipped = skipped,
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
                ResetMatch();
            }

            if (!reader.IsAttached)
            {
                var located = _session.LocateGameProcess();
                if (located is not null && reader.Attach(located.Value.Pid))
                {
                    AttachedPid = located.Value.Pid;
                    ResetMatch();
                    _log?.Invoke($"已只读附加游戏进程 gamemd.exe (PID={AttachedPid})");
                }
            }

            if (reader.IsAttached)
            {
                reader.TryReadUInt32(YrOffsets.CurrentFrame, out uint frame);
                // 逻辑帧变化或距上次推送超过 500ms（保证暂停/加载态保活）即刻采集推送
                if (frame != _lastFrame || nowMs - _lastEmitMs >= 500)
                {
                    try
                    {
                        var snap = CollectFromReader(reader, _session.GameInstallDir, true);
                        SnapshotProduced?.Invoke(snap);
                        _lastFrame = frame;
                        _lastEmitMs = nowMs;
                        _sampleRejected = false;
                    }
                    catch (Exception ex) when (ex is InvalidDataException or ArgumentException or System.Text.Json.JsonException)
                    {
                        if (!_sampleRejected) _log?.Invoke($"已跳过瞬时撕裂采样: {ex.Message}");
                        _sampleRejected = true;
                    }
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

    private void ResetMatch()
    {
        _inScenario = false;
        _scenario = 0;
        _lastFrame = uint.MaxValue;
        _matchCollector.ResetSpawnMetadata();
        ClearCollectorCaches();
    }

    private void ClearCollectorCaches()
    {
        _houseCollector.ClearCache();
        _unitCollector.ClearCache();
        _prodCollector.ClearCache();
    }
}
