using System.Text.Json;
using MoHud.Contracts;

namespace MoHud.Server.Diagnostics;

/// <summary>
/// 诊断配置持久化仓库（data/diagnostics/diagnostics.json），对所有轮转上限做安全边界钳制。
/// </summary>
public sealed class DiagnosticsConfigStore
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly object _lock = new();
    private readonly string _filePath;
    private DiagnosticsConfig _current;

    public DiagnosticsConfigStore(string diagnosticsDir)
    {
        Directory.CreateDirectory(diagnosticsDir);
        _filePath = Path.Combine(diagnosticsDir, "diagnostics.json");
        _current = Clamp(LoadOrDefault(_filePath));
    }

    public DiagnosticsConfig Get()
    {
        lock (_lock) return _current;
    }

    public DiagnosticsConfig Patch(DiagnosticsConfigPatch patch)
    {
        lock (_lock)
        {
            var next = Clamp(_current with
            {
                Mode = patch.Mode is not null ? DefaultSnapshotTriggerPolicy.NormalizeMode(patch.Mode) : _current.Mode,
                PeriodicIntervalSec = patch.PeriodicIntervalSec ?? _current.PeriodicIntervalSec,
                FullIntervalMs = patch.FullIntervalMs ?? _current.FullIntervalMs,
                RingBufferFrames = patch.RingBufferFrames ?? _current.RingBufferFrames,
                MaxMatchFiles = patch.MaxMatchFiles ?? _current.MaxMatchFiles,
                MaxCaptureFiles = patch.MaxCaptureFiles ?? _current.MaxCaptureFiles,
                MaxTotalMb = patch.MaxTotalMb ?? _current.MaxTotalMb,
                MaxMatchFileMb = patch.MaxMatchFileMb ?? _current.MaxMatchFileMb,
                RetentionDays = patch.RetentionDays ?? _current.RetentionDays,
                LogMatchSummary = patch.LogMatchSummary ?? _current.LogMatchSummary
            });
            _current = next;
            SaveLocked(next);
            return next;
        }
    }

    public static DiagnosticsConfig Clamp(DiagnosticsConfig cfg) => cfg with
    {
        Mode = DefaultSnapshotTriggerPolicy.NormalizeMode(cfg.Mode),
        PeriodicIntervalSec = Math.Clamp(cfg.PeriodicIntervalSec, 1, 300),
        FullIntervalMs = Math.Clamp(cfg.FullIntervalMs, 100, 5000),
        RingBufferFrames = Math.Clamp(cfg.RingBufferFrames, 10, 240),
        MaxMatchFiles = Math.Clamp(cfg.MaxMatchFiles, 1, 200),
        MaxCaptureFiles = Math.Clamp(cfg.MaxCaptureFiles, 1, 200),
        MaxTotalMb = Math.Clamp(cfg.MaxTotalMb, 5, 500),
        MaxMatchFileMb = Math.Clamp(cfg.MaxMatchFileMb, 1, 50),
        RetentionDays = Math.Clamp(cfg.RetentionDays, 1, 90)
    };

    private static DiagnosticsConfig LoadOrDefault(string path)
    {
        try
        {
            if (!File.Exists(path)) return new DiagnosticsConfig();
            return JsonSerializer.Deserialize<DiagnosticsConfig>(File.ReadAllText(path)) ?? new DiagnosticsConfig();
        }
        catch
        {
            return new DiagnosticsConfig();
        }
    }

    private void SaveLocked(DiagnosticsConfig cfg)
    {
        try
        {
            string tmp = $"{_filePath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(cfg, JsonOpts));
            File.Move(tmp, _filePath, overwrite: true);
        }
        catch { }
    }
}
