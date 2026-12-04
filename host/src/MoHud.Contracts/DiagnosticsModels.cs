using System.Text.Json.Serialization;

namespace MoHud.Contracts;

/// <summary>
/// 快照诊断与录制配置（独立持久化于 data/diagnostics/diagnostics.json，与导播广播配置解耦）。
/// </summary>
public sealed record DiagnosticsConfig
{
    /// <summary>录制模式：off（仅内存缓冲）| events（关键事件+低频心跳，默认）| full（高频精录）</summary>
    [JsonPropertyName("mode")] public string Mode { get; init; } = "events";
    [JsonPropertyName("periodic_interval_sec")] public int PeriodicIntervalSec { get; init; } = 10;
    [JsonPropertyName("full_interval_ms")] public int FullIntervalMs { get; init; } = 500;
    [JsonPropertyName("ring_buffer_frames")] public int RingBufferFrames { get; init; } = 60;
    [JsonPropertyName("max_match_files")] public int MaxMatchFiles { get; init; } = 20;
    [JsonPropertyName("max_capture_files")] public int MaxCaptureFiles { get; init; } = 20;
    [JsonPropertyName("max_total_mb")] public int MaxTotalMb { get; init; } = 50;
    [JsonPropertyName("max_match_file_mb")] public int MaxMatchFileMb { get; init; } = 10;
    [JsonPropertyName("retention_days")] public int RetentionDays { get; init; } = 7;
    [JsonPropertyName("log_match_summary")] public bool LogMatchSummary { get; init; } = true;
}

public sealed record DiagnosticsConfigPatch
{
    [JsonPropertyName("mode")] public string? Mode { get; init; }
    [JsonPropertyName("periodic_interval_sec")] public int? PeriodicIntervalSec { get; init; }
    [JsonPropertyName("full_interval_ms")] public int? FullIntervalMs { get; init; }
    [JsonPropertyName("ring_buffer_frames")] public int? RingBufferFrames { get; init; }
    [JsonPropertyName("max_match_files")] public int? MaxMatchFiles { get; init; }
    [JsonPropertyName("max_capture_files")] public int? MaxCaptureFiles { get; init; }
    [JsonPropertyName("max_total_mb")] public int? MaxTotalMb { get; init; }
    [JsonPropertyName("max_match_file_mb")] public int? MaxMatchFileMb { get; init; }
    [JsonPropertyName("retention_days")] public int? RetentionDays { get; init; }
    [JsonPropertyName("log_match_summary")] public bool? LogMatchSummary { get; init; }
}

public sealed record DiagnosticSessionInfo(
    [property: JsonPropertyName("file_name")] string FileName,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("size_bytes")] long SizeBytes,
    [property: JsonPropertyName("updated_at")] string UpdatedAt);

public sealed record DiagnosticsStatus
{
    [JsonPropertyName("config")] public DiagnosticsConfig Config { get; init; } = new();
    [JsonPropertyName("active_match_file")] public string ActiveMatchFile { get; init; } = "";
    [JsonPropertyName("recorded_frames")] public long RecordedFrames { get; init; }
    [JsonPropertyName("dropped_frames")] public long DroppedFrames { get; init; }
    [JsonPropertyName("ring_buffer_count")] public int RingBufferCount { get; init; }
    [JsonPropertyName("total_files")] public int TotalFiles { get; init; }
    [JsonPropertyName("total_bytes")] public long TotalBytes { get; init; }
    [JsonPropertyName("diagnostics_dir")] public string DiagnosticsDir { get; init; } = "";
    [JsonPropertyName("sessions")] public IReadOnlyList<DiagnosticSessionInfo> Sessions { get; init; } = [];
}

public sealed record DiagnosticCaptureRequest
{
    [JsonPropertyName("note")] public string? Note { get; init; }
    [JsonPropertyName("include_ring_buffer")] public bool IncludeRingBuffer { get; init; } = true;
    [JsonPropertyName("export_replay")] public bool ExportReplay { get; init; } = true;
}

public sealed record DiagnosticCaptureResult(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("capture_file")] string CaptureFile,
    [property: JsonPropertyName("replay_file")] string ReplayFile,
    [property: JsonPropertyName("frame_count")] int FrameCount,
    [property: JsonPropertyName("message")] string Message);
