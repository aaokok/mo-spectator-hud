using System.Reflection;
using System.Text.Json.Serialization;

namespace MoHud.Contracts;

public static class AppVersion
{
    public static string Current { get; } = ResolveVersion();

    private static string ResolveVersion()
    {
        var asm = typeof(AppVersion).Assembly;
        string? info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            int plus = info.IndexOf('+');
            return plus > 0 ? info[..plus] : info;
        }
        var v = asm.GetName().Version;
        return v is not null ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.0.0";
    }
}

/// <summary>
/// 导播控制台持久化状态（强类型 JSON，不再嵌套二次编码字符串）。
/// </summary>
public sealed record ControlState
{
    [JsonPropertyName("show_score")] public bool ShowScore { get; init; } = true;
    [JsonPropertyName("show_units")] public bool ShowUnits { get; init; } = true;
    [JsonPropertyName("show_queues")] public bool ShowQueues { get; init; } = true;
    [JsonPropertyName("show_supers")] public bool ShowSupers { get; init; } = true;
    [JsonPropertyName("observer_gate")] public bool ObserverGate { get; init; } = false;
    [JsonPropertyName("match_name")] public string MatchName { get; init; } = "MO 3.3.6 邀请赛";
    [JsonPropertyName("score_l")] public int ScoreLeft { get; init; } = 0;
    [JsonPropertyName("score_r")] public int ScoreRight { get; init; } = 0;
    [JsonPropertyName("mode_label")] public string ModeLabel { get; init; } = "";
    [JsonPropertyName("layout_id")] public string LayoutId { get; init; } = "esports-wing";
    [JsonPropertyName("yield_top_left")] public bool YieldTopLeft { get; init; } = false;
    [JsonPropertyName("auto_hide_on_blur")] public bool AutoHideOnBlur { get; init; } = true;
    [JsonPropertyName("cursor_indicator")] public bool CursorIndicator { get; init; } = true;
    [JsonPropertyName("cursor_only_when_covered")] public bool CursorOnlyWhenCovered { get; init; } = true;
    [JsonPropertyName("show_wait_hint")] public bool ShowWaitHint { get; init; } = true;
    [JsonPropertyName("hide_queue_on_menu")] public bool HideQueueOnMenu { get; init; } = true;
    [JsonPropertyName("enable_unit_effects")] public bool EnableUnitEffects { get; init; } = true;
    [JsonPropertyName("hidden_count_mode")] public string HiddenCountMode { get; init; } = "keep";
    [JsonPropertyName("unit_priority")] public IReadOnlyList<string> UnitPriority { get; init; } = ["hero", "one", "cnt"];
    [JsonPropertyName("pinned_units")] public IReadOnlyList<string> PinnedUnits { get; init; } = [];
    [JsonPropertyName("hidden_units")] public IReadOnlyList<string> HiddenUnits { get; init; } = [];
    [JsonPropertyName("hidden_tags")] public IReadOnlyList<string> HiddenTags { get; init; } = [];
    [JsonPropertyName("unit_icon_overrides")] public IReadOnlyDictionary<string, string> UnitIconOverrides { get; init; } = new Dictionary<string, string>();
    [JsonPropertyName("super_priority")] public IReadOnlyList<string> SuperPriority { get; init; } = [];
    [JsonPropertyName("hidden_supers")] public IReadOnlyList<string> HiddenSupers { get; init; } = [];
}

public sealed record HotkeyConfig
{
    [JsonPropertyName("enabled")] public bool Enabled { get; init; } = false;
    [JsonPropertyName("toggle_visible")] public string ToggleVisible { get; init; } = "Ctrl+Alt+H";
    [JsonPropertyName("toggle_topmost")] public string ToggleTopmost { get; init; } = "Ctrl+Alt+T";
    [JsonPropertyName("ok")] public bool Ok { get; init; } = true;
    [JsonPropertyName("error")] public string Error { get; init; } = "";
}

public sealed record AppStatus
{
    [JsonPropertyName("version")] public string Version { get; init; } = AppVersion.Current;
    [JsonPropertyName("port")] public int Port { get; init; } = 8770;
    [JsonPropertyName("feed_mode")] public string FeedMode { get; init; } = "real";
    [JsonPropertyName("mock_per_team")] public int MockPerTeam { get; init; } = 1;
    [JsonPropertyName("sample_interval_ms")] public int SampleIntervalMs { get; init; } = 50;
    [JsonPropertyName("overlay_visible")] public bool OverlayVisible { get; init; } = true;
    [JsonPropertyName("overlay_topmost")] public bool OverlayTopmost { get; init; } = true;
    [JsonPropertyName("overlay_auto_hidden")] public bool OverlayAutoHidden { get; init; } = false;
    [JsonPropertyName("game_attached")] public bool GameAttached { get; init; } = false;
    [JsonPropertyName("game_pid")] public int GamePid { get; init; } = 0;
    [JsonPropertyName("hotkeys")] public HotkeyConfig Hotkeys { get; init; } = new();
    [JsonPropertyName("obs_url")] public string ObsUrl { get; init; } = "http://127.0.0.1:8770/overlay";
}

public sealed record EnvCheckItem(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("detail")] string Detail,
    [property: JsonPropertyName("hint")] string Hint = "");

public sealed record LogEntry(
    [property: JsonPropertyName("ts")] string Timestamp,
    [property: JsonPropertyName("level")] string Level,
    [property: JsonPropertyName("message")] string Message);

public sealed record CursorPoint(
    [property: JsonPropertyName("on")] bool On,
    [property: JsonPropertyName("x")] int X = 0,
    [property: JsonPropertyName("y")] int Y = 0);

public sealed record UiRect(
    [property: JsonPropertyName("x")] double X,
    [property: JsonPropertyName("y")] double Y,
    [property: JsonPropertyName("w")] double W,
    [property: JsonPropertyName("h")] double H);

public sealed record UpdateCheckResult(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("current_version")] string CurrentVersion,
    [property: JsonPropertyName("latest_version")] string LatestVersion = "",
    [property: JsonPropertyName("has_update")] bool HasUpdate = false,
    [property: JsonPropertyName("url")] string Url = "",
    [property: JsonPropertyName("published_at")] string PublishedAt = "",
    [property: JsonPropertyName("notes")] string Notes = "",
    [property: JsonPropertyName("prerelease")] bool Prerelease = false,
    [property: JsonPropertyName("cached")] bool Cached = false,
    [property: JsonPropertyName("error")] string Error = "");
