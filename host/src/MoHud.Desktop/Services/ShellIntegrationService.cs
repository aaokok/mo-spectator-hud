using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Interop;
using MoHud.Contracts;
using MoHud.Desktop.WebView;
using MoHud.Desktop.Windows;
using MoHud.Memory.Feeds;
using MoHud.Server;
using MoHud.Server.State;

namespace MoHud.Desktop.Services;

/// <summary>
/// 聚合强关联的桌面外壳服务：托盘菜单、Win32 全局热键、数据源切换、环境自检与 IOverlayHostController 实现。
/// </summary>
public sealed class ShellIntegrationService : IOverlayHostController, IDisposable, IAsyncDisposable
{
    private const int WmHotKey = 0x0312;
    private const int HotkeyIdVisible = 1001;
    private const int HotkeyIdTopmost = 1002;

    private readonly HudServerPaths _paths;
    private readonly SnapshotHub _hub;
    private readonly AppLogStore _logs;
    private readonly Action _onExit;
    private readonly Func<int> _getPort;

    private GameWindowTracker? _tracker;
    private ControlWindow? _controlWindow;
    private NotifyIcon? _trayIcon;
    private HwndSource? _hotkeySink;
    private IGameDataFeed? _activeFeed;
    private CancellationTokenSource _feedCts = new();
    private HotkeyConfig _hotkeyConfig = new();
    private string _feedMode = "mock";
    private int _mockPerTeam = 1;
    private int _sampleIntervalMs = 50;

    public ShellIntegrationService(
        HudServerPaths paths,
        SnapshotHub hub,
        AppLogStore logs,
        Func<int> getPort,
        Action onExit)
    {
        _paths = paths;
        _hub = hub;
        _logs = logs;
        _getPort = getPort;
        _onExit = onExit;
    }

    public void AttachUi(GameWindowTracker tracker, ControlWindow controlWindow, string iconPath)
    {
        _tracker = tracker;
        _controlWindow = controlWindow;
        SetupTray(iconPath);
        SetupHotkeyMessageWindow();
    }

    public async Task SwitchFeedModeAsync(string mode, int? mockPerTeam = null, string? jsonPath = null)
    {
        string normalized = mode.Trim().ToLowerInvariant();
        if (normalized is not ("real" or "mock" or "file")) normalized = "mock";
        if (mockPerTeam.HasValue) _mockPerTeam = Math.Clamp(mockPerTeam.Value, 1, 3);

        if (_activeFeed is not null)
        {
            _activeFeed.SnapshotProduced -= OnSnapshot;
            await _activeFeed.DisposeAsync();
            _activeFeed = null;
        }
        await _feedCts.CancelAsync();
        _feedCts.Dispose();
        _feedCts = new CancellationTokenSource();

        _feedMode = normalized;
        _activeFeed = normalized switch
        {
            "real" => new MemoryGameDataFeed(
                Path.Combine(_paths.AssetsDir, "config", "unit_count_rules.default.ini"),
                log: m => _logs.Add(m))
            { SampleIntervalMs = _sampleIntervalMs },
            "file" when !string.IsNullOrWhiteSpace(jsonPath) => new JsonFileDataFeed(jsonPath)
            { SampleIntervalMs = 100 },
            _ => new MockGameDataFeed { PerTeam = _mockPerTeam, SampleIntervalMs = 100 }
        };

        _activeFeed.SnapshotProduced += OnSnapshot;
        await _activeFeed.StartAsync(_feedCts.Token);
        _logs.Add($"数据源已切换为: {_feedMode}" + (_feedMode == "mock" ? $" ({_mockPerTeam}v{_mockPerTeam})" : ""));
    }

    public AppStatus GetStatus()
    {
        int port = _getPort();
        return new AppStatus
        {
            Port = port,
            FeedMode = _feedMode,
            MockPerTeam = _mockPerTeam,
            SampleIntervalMs = _sampleIntervalMs,
            OverlayVisible = _tracker?.UserVisible ?? true,
            OverlayTopmost = _tracker?.Topmost ?? true,
            OverlayAutoHidden = _tracker?.AutoHidden ?? false,
            GameAttached = _tracker?.GameAttached ?? false,
            GamePid = _tracker?.GamePid ?? 0,
            Hotkeys = _hotkeyConfig,
            ObsUrl = $"http://127.0.0.1:{port}/overlay"
        };
    }

    public void SetOverlayState(bool? visible, bool? topmost) => _tracker?.SetOverlayState(visible, topmost);

    public void UpdateCursorRegions(IReadOnlyList<UiRect> regions) => _tracker?.UpdateCursorRegions(regions);

    public HotkeyConfig UpdateHotkeys(bool? enabled, string? toggleVisible, string? toggleTopmost)
    {
        _hotkeyConfig = _hotkeyConfig with
        {
            Enabled = enabled ?? _hotkeyConfig.Enabled,
            ToggleVisible = string.IsNullOrWhiteSpace(toggleVisible) ? _hotkeyConfig.ToggleVisible : toggleVisible.Trim(),
            ToggleTopmost = string.IsNullOrWhiteSpace(toggleTopmost) ? _hotkeyConfig.ToggleTopmost : toggleTopmost.Trim()
        };
        ApplyHotkeys();
        return _hotkeyConfig;
    }

    public IReadOnlyList<EnvCheckItem> RunEnvCheck()
    {
        var items = new List<EnvCheckItem>();
        bool wvOk = SharedWebViewHost.IsWebView2RuntimeInstalled(out string wvVer);
        items.Add(new EnvCheckItem("webview2", "WebView2 运行时", wvOk ? "ok" : "error",
            wvOk ? $"已安装 v{wvVer}" : "未检测到 Edge WebView2", wvOk ? "" : "请安装 Microsoft Edge WebView2 Runtime"));

        string iconsDir = Path.Combine(_paths.AssetsDir, "icons", "byid");
        int iconCount = Directory.Exists(iconsDir) ? Directory.GetFiles(iconsDir, "*.png").Length : 0;
        items.Add(new EnvCheckItem("icons", "单位图标资源库", iconCount >= 400 ? "ok" : "warn",
            $"检测到 {iconCount} 张 Cameo 图标", iconCount < 400 ? "请检查 assets/icons/byid 目录完整性" : ""));

        string unitJson = Path.Combine(_paths.AssetsDir, "data", "unit_catalog.json");
        items.Add(new EnvCheckItem("catalog", "元数据词典 (JSON)", File.Exists(unitJson) ? "ok" : "error",
            File.Exists(unitJson) ? "unit_catalog.json / super_catalog.json 就绪" : "缺少静态词典",
            File.Exists(unitJson) ? "" : "请运行 tools/sync_metadata.py"));

        bool attached = _tracker?.GameAttached ?? false;
        items.Add(new EnvCheckItem("game", "游戏进程 (gamemd.exe)", attached ? "ok" : "info",
            attached ? $"已定位游戏窗口 (PID={_tracker!.GamePid})" : "当前未检测到运行中的游戏（可使用 Mock 模式预览）",
            "游戏需设置为窗口化或无边框窗口化（推荐 CnC-DDraw）"));

        items.Add(new EnvCheckItem("server", "本地实时网关", "ok",
            $"监听 http://127.0.0.1:{_getPort()} · OBS 源: /overlay", ""));
        return items;
    }

    private bool _disposed;

    public void Dispose()
    {
        var feed = CleanupUiAndCancelFeed();
        if (feed is not null)
        {
            _ = Task.Run(async () =>
            {
                try { await feed.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromMilliseconds(600)).ConfigureAwait(false); }
                catch { }
            });
        }
    }

    public async ValueTask DisposeAsync()
    {
        var feed = CleanupUiAndCancelFeed();
        if (feed is not null)
        {
            try { await feed.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromMilliseconds(600)).ConfigureAwait(false); }
            catch { }
        }
    }

    private IGameDataFeed? CleanupUiAndCancelFeed()
    {
        if (_disposed) return null;
        _disposed = true;

        try { UnregisterAllHotkeys(); } catch { }
        try { _hotkeySink?.Dispose(); } catch { }
        _hotkeySink = null;

        if (_trayIcon is not null)
        {
            try
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            catch { }
            _trayIcon = null;
        }

        var feed = _activeFeed;
        _activeFeed = null;
        if (feed is not null)
        {
            feed.SnapshotProduced -= OnSnapshot;
        }

        try { _feedCts.Cancel(); } catch { }
        try { _feedCts.Dispose(); } catch { }
        return feed;
    }

    private void OnSnapshot(HudSnapshot snap) => _hub.PublishSnapshot(snap);

    private void SetupTray(string iconPath)
    {
        Icon icon = File.Exists(iconPath) ? new Icon(iconPath) : SystemIcons.Application;
        var menu = new ContextMenuStrip();
        menu.Items.Add("打开导播控制台", null, (_, _) => _controlWindow?.ShowAndFocus());
        menu.Items.Add("显示 / 隐藏覆盖层", null, (_, _) => _tracker?.ToggleVisible());
        menu.Items.Add("切换覆盖层置顶", null, (_, _) => _tracker?.ToggleTopmost());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("复制 OBS 浏览器源地址", null, (_, _) =>
        {
            string url = $"http://127.0.0.1:{_getPort()}/overlay";
            System.Windows.Clipboard.SetText(url);
            _logs.Add($"已复制 OBS 地址: {url}");
        });
        menu.Items.Add("切换实机 / Mock 数据源", null, async (_, _) =>
            await SwitchFeedModeAsync(_feedMode == "real" ? "mock" : "real"));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => _onExit());

        _trayIcon = new NotifyIcon
        {
            Icon = icon,
            Text = "MO Spectator HUD V2",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => _controlWindow?.ShowAndFocus();
    }

    private void SetupHotkeyMessageWindow()
    {
        var p = new HwndSourceParameters("MoHudHotkeySink") { Width = 0, Height = 0, WindowStyle = 0 };
        _hotkeySink = new HwndSource(p);
        _hotkeySink.AddHook(WndProc);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmHotKey)
        {
            int id = wParam.ToInt32();
            if (id == HotkeyIdVisible) _tracker?.ToggleVisible();
            else if (id == HotkeyIdTopmost) _tracker?.ToggleTopmost();
            handled = true;
        }
        return 0;
    }

    private void ApplyHotkeys()
    {
        UnregisterAllHotkeys();
        if (!_hotkeyConfig.Enabled || _hotkeySink is null)
        {
            _hotkeyConfig = _hotkeyConfig with { Ok = true, Error = "" };
            return;
        }

        var errs = new List<string>();
        TryRegister(HotkeyIdVisible, _hotkeyConfig.ToggleVisible, "显隐", errs);
        TryRegister(HotkeyIdTopmost, _hotkeyConfig.ToggleTopmost, "置顶", errs);
        _hotkeyConfig = _hotkeyConfig with { Ok = errs.Count == 0, Error = string.Join("；", errs) };
        _logs.Add(_hotkeyConfig.Ok ? "全局热键已生效" : $"热键注册警告: {_hotkeyConfig.Error}");
    }

    private void TryRegister(int id, string shortcut, string label, List<string> errs)
    {
        if (_hotkeySink is null || !TryParseShortcut(shortcut, out uint mods, out uint vk))
        {
            errs.Add($"{label}热键格式无效({shortcut})");
            return;
        }
        if (!RegisterHotKey(_hotkeySink.Handle, id, mods, vk))
            errs.Add($"{label}热键({shortcut})已被占用");
    }

    private void UnregisterAllHotkeys()
    {
        if (_hotkeySink is null) return;
        UnregisterHotKey(_hotkeySink.Handle, HotkeyIdVisible);
        UnregisterHotKey(_hotkeySink.Handle, HotkeyIdTopmost);
    }

    private static bool TryParseShortcut(string text, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        foreach (string raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string part = raw.ToUpperInvariant();
            if (part is "CTRL" or "CONTROL") modifiers |= 0x0002;
            else if (part == "ALT") modifiers |= 0x0001;
            else if (part == "SHIFT") modifiers |= 0x0004;
            else if (part is "WIN" or "SUPER") modifiers |= 0x0008;
            else if (part.Length == 1 && char.IsAsciiLetterOrDigit(part[0])) vk = part[0];
            else if (part.StartsWith('F') && int.TryParse(part[1..], out int fn) && fn is >= 1 and <= 12) vk = (uint)(0x70 + fn - 1);
            else return false;
        }
        return vk != 0;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(nint hWnd, int id);
}
