namespace MoHud.Contracts;

/// <summary>
/// 统一游戏数据采集源（Real 实机内存 / Mock 模拟 / File 回放）。
/// </summary>
public interface IGameDataFeed : IAsyncDisposable
{
    string Mode { get; }
    int SampleIntervalMs { get; set; }
    event Action<HudSnapshot>? SnapshotProduced;
    Task StartAsync(CancellationToken ct);
    Task StopAsync();
}

/// <summary>
/// Server 层回调桌面壳（WPF）控制窗口、热键、数据源切换与自检的解耦边界。
/// </summary>
public interface IOverlayHostController
{
    AppStatus GetStatus();
    Task SwitchFeedModeAsync(string mode, int? mockPerTeam = null, string? jsonPath = null);
    void SetOverlayState(bool? visible, bool? topmost);
    HotkeyConfig UpdateHotkeys(bool? enabled, string? toggleVisible, string? toggleTopmost);
    void UpdateCursorRegions(IReadOnlyList<UiRect> regions);
    IReadOnlyList<EnvCheckItem> RunEnvCheck();
    void OpenDiagnosticsFolder() { }
}
