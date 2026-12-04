using System.Text;
using MoHud.Contracts;
using MoHud.Server.State;

namespace MoHud.Server.Diagnostics;

public readonly record struct RecordDecision(
    bool ShouldPersist,
    bool ShouldLogSummary,
    IReadOnlyList<string> Reasons,
    bool IsNewMatchSession);

/// <summary>
/// 快照触发判定策略（纯内存状态机，零磁盘 I/O，便于独立单测与替换）。
/// </summary>
public interface ISnapshotTriggerPolicy
{
    RecordDecision Evaluate(in SnapshotRecord record, DiagnosticsConfig config);
    void Reset();
}

/// <summary>
/// 默认事件驱动 + 低频心跳触发策略：
/// 自动捕获开局首帧、玩家/阵营/国旗/分队变化、阶段/画布几何切换、异常阵营，以及可配置的周期关键帧。
/// </summary>
public sealed class DefaultSnapshotTriggerPolicy : ISnapshotTriggerPolicy
{
    private static readonly HashSet<string> KnownFactions = new(StringComparer.Ordinal)
    {
        "UnitedStates", "Europeans", "Pacific",
        "USSR", "Latin", "Chinese",
        "PsiCorps", "ScorpionCell", "Headquaters",
        "Guild1", "Guild2", "Guild3"
    };

    private string? _lastMatchKey;
    private bool _lastOk;
    private string? _lastPhase;
    private string? _lastGeomSig;
    private string? _lastRosterSig;
    private bool _lastOutOfSync;
    private string? _lastAnomalySig;
    private uint _lastFrame;
    private long _lastPeriodicAtMs;
    private long _lastFullAtMs;

    public void Reset()
    {
        _lastMatchKey = null;
        _lastOk = false;
        _lastPhase = null;
        _lastGeomSig = null;
        _lastRosterSig = null;
        _lastOutOfSync = false;
        _lastAnomalySig = null;
        _lastFrame = 0;
        _lastPeriodicAtMs = 0;
        _lastFullAtMs = 0;
    }

    public RecordDecision Evaluate(in SnapshotRecord record, DiagnosticsConfig config)
    {
        var snap = record.Snapshot;
        long nowMs = record.ReceivedAtMs;
        string mode = NormalizeMode(config.Mode);
        string matchKey = BuildMatchKey(snap);

        bool isNewMatch = snap.Ok && (!_lastOk || !string.Equals(matchKey, _lastMatchKey, StringComparison.Ordinal));
        string rosterSig = BuildRosterSignature(snap);
        string geomSig = BuildGeometrySignature(snap);
        string anomalySig = BuildAnomalySignature(snap);

        var reasons = new List<string>(4);
        bool logSummary = false;

        if (isNewMatch)
        {
            reasons.Add("match_start");
            logSummary = true;
            _lastPeriodicAtMs = nowMs;
            _lastFullAtMs = nowMs;
        }
        else if (snap.Ok && !string.Equals(rosterSig, _lastRosterSig, StringComparison.Ordinal))
        {
            reasons.Add("roster_change");
            logSummary = true;
        }

        if (!string.Equals(snap.Phase, _lastPhase, StringComparison.Ordinal))
        {
            // 仅在已有前态或进入对局态时记录阶段切换，避免空启动噪点
            if (_lastPhase is not null || snap.Ok)
                reasons.Add("phase_change");
        }

        if (snap.Ok && !string.Equals(geomSig, _lastGeomSig, StringComparison.Ordinal) && _lastGeomSig is not null)
        {
            reasons.Add("geometry_change");
        }

        if (snap.Ok && !string.IsNullOrEmpty(anomalySig) && !string.Equals(anomalySig, _lastAnomalySig, StringComparison.Ordinal))
        {
            reasons.Add("anomaly");
            logSummary = true;
        }
        else if (snap.Ok && snap.OutOfSync && !_lastOutOfSync)
        {
            reasons.Add("out_of_sync");
            logSummary = true;
        }

        if (snap.Ok && reasons.Count == 0)
        {
            if (mode == "full")
            {
                if (snap.Frame != _lastFrame && nowMs - _lastFullAtMs >= config.FullIntervalMs)
                {
                    reasons.Add("full_sample");
                    _lastFullAtMs = nowMs;
                }
            }
            else if (mode == "events")
            {
                long intervalMs = Math.Max(1, config.PeriodicIntervalSec) * 1000L;
                if (nowMs - _lastPeriodicAtMs >= intervalMs)
                {
                    reasons.Add("periodic");
                    _lastPeriodicAtMs = nowMs;
                }
            }
        }

        if (snap.Ok && isNewMatch) _lastMatchKey = matchKey;
        else if (!snap.Ok) _lastMatchKey = null;

        _lastOk = snap.Ok;
        _lastPhase = snap.Phase;
        _lastGeomSig = snap.Ok ? geomSig : null;
        _lastRosterSig = snap.Ok ? rosterSig : null;
        _lastOutOfSync = snap.Ok && snap.OutOfSync;
        _lastAnomalySig = snap.Ok ? anomalySig : null;
        _lastFrame = snap.Frame;

        bool shouldPersist = mode != "off" && reasons.Count > 0 && (snap.Ok || reasons.Contains("phase_change"));
        bool shouldLog = config.LogMatchSummary && logSummary;
        return new RecordDecision(shouldPersist, shouldLog, reasons, isNewMatch);
    }

    public static string NormalizeMode(string? mode) => mode?.Trim().ToLowerInvariant() switch
    {
        "off" => "off",
        "full" => "full",
        _ => "events"
    };

    private static string BuildMatchKey(HudSnapshot snap) =>
        !string.IsNullOrWhiteSpace(snap.MatchId)
            ? snap.MatchId!
            : $"{snap.Pid}:{snap.MapFile}:{snap.Map}";

    private static string BuildRosterSignature(HudSnapshot snap)
    {
        if (snap.Players.Count == 0) return "";
        var sb = new StringBuilder(snap.Players.Count * 64);
        foreach (var p in snap.Players.OrderBy(x => x.Index))
        {
            sb.Append(p.Index).Append('|')
              .Append(p.Name).Append('|')
              .Append(p.UiName).Append('|')
              .Append(p.Country).Append('|')
              .Append(p.Faction).Append('|')
              .Append(p.Side).Append('|')
              .Append(p.Spawn).Append('|')
              .Append(p.AlliesMask).Append('|')
              .Append(p.IsObserverHouse ? '1' : '0')
              .Append(p.Flags.Defeated).Append(p.Flags.GameOver).Append(';');
        }
        return sb.ToString();
    }

    private static string BuildGeometrySignature(HudSnapshot snap)
    {
        var sc = snap.Screen;
        return $"{sc.Valid}|{sc.Width}x{sc.Height}|{(sc.Windowed ? 1 : 0)}|{sc.CanvasVerified}";
    }

    private static string BuildAnomalySignature(HudSnapshot snap)
    {
        if (!snap.Ok) return "";
        var issues = new List<string>();
        foreach (var p in snap.Players)
        {
            if (p.IsObserverHouse) continue;
            bool countryKnown = !string.IsNullOrEmpty(p.Country) && KnownFactions.Contains(p.Country);
            bool factionKnown = !string.IsNullOrEmpty(p.Faction) && KnownFactions.Contains(p.Faction);
            if (!countryKnown && !factionKnown)
                issues.Add($"unknown_faction:#{p.Index}:{p.Country}/{p.Faction}");
        }
        return issues.Count == 0 ? "" : string.Join(",", issues);
    }
}
