using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Interop;
using MoHud.Contracts;
using MoHud.Desktop.WebView;
using MoHud.Desktop.Windows;
using MoHud.Memory.Feeds;
using MoHud.Memory.Rules;
using MoHud.Server;
using MoHud.Server.State;

namespace MoHud.Desktop.Services;

/// <summary>
/// 聚合强关联的桌面外壳服务：托盘菜单、Win32 全局热键、数据源切换、环境自检与 IOverlayHostController 实现。
/// </summary>
public sealed class ShellIntegrationService : IOverlayHostController, IAsyncDisposable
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
    private volatile IGameDataFeed? _activeFeed;
    private Action<HudSnapshot>? _activeHandler;
    private readonly SemaphoreSlim _feedGate = new(1, 1);
    private readonly object _publishLock = new();
    private long _sourceGeneration;
    private volatile bool _disposed;
    private HotkeyConfig _hotkeyConfig = new();
    private string FeedMode => _activeFeed?.Mode ?? "mock";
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
        string normalized = mode?.Trim().ToLowerInvariant() ?? "";
        if (normalized is not ("real" or "mock" or "file")) throw new ArgumentException("无效的数据源模式");
        await _feedGate.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            int perTeam = Math.Clamp(mockPerTeam ?? _mockPerTeam, 1, 3);
            IGameDataFeed next = normalized switch
            {
                "real" => new AutoGameDataFeed(
                    () => new MemoryGameDataFeed(
                        unitRulesIniPath: Path.Combine(_paths.DataDir, "unit_count_rules.ini"),
                        defaultRulesIniPath: Path.Combine(_paths.AssetsDir, "config", "unit_count_rules.default.ini"),
                        ruleWarning: m => _logs.Add(m, "WARN"), log: m => _logs.Add(m)),
                    dir => new VeraTelemetryFeed(dir, m => _logs.Add(m),
                        new UnitFilterRules(Path.Combine(_paths.DataDir, "unit_count_rules.ini"),
                            m => _logs.Add(m, "WARN"), Path.Combine(_paths.AssetsDir, "config", "unit_count_rules.default.ini"))),
                    m => _logs.Add(m)) { SampleIntervalMs = _sampleIntervalMs },
                "file" => await JsonFileDataFeed.OpenReplayAsync(
                    Path.Combine(_paths.DataDir, "replays"),
                    jsonPath,
                    m => _logs.Add(m, "WARN")).ConfigureAwait(false),
                _ => new MockGameDataFeed { PerTeam = perTeam, SampleIntervalMs = 100 }
            };

            long generation = _sourceGeneration + 1;
            HudSnapshot? pending = null;
            void Publish(HudSnapshot snap)
            {
                lock (_publishLock)
                {
                    if (_disposed) return;
                    if (generation > _sourceGeneration) pending = snap;
                    if (generation == _sourceGeneration) PublishSourceSnapshot(snap, generation);
                }
            }

            next.SnapshotProduced += Publish;
            try
            {
                await next.StartAsync(CancellationToken.None).ConfigureAwait(false);
                ObjectDisposedException.ThrowIf(_disposed, this);
            }
            catch
            {
                await DisposeFeedAsync(next, Publish).ConfigureAwait(false);
                throw;
            }

            var previous = _activeFeed;
            var previousHandler = _activeHandler;
            lock (_publishLock)
            {
                _activeFeed = next;
                _activeHandler = Publish;
                _mockPerTeam = perTeam;
                _sourceGeneration = generation;
                PublishSourceSnapshot(pending ?? new HudSnapshot { Phase = "loading" }, generation);
                pending = null;
            }
            await DisposeFeedAsync(previous, previousHandler).ConfigureAwait(false);
            _logs.Add($"数据源已切换为: {FeedMode}" + (FeedMode == "mock" ? $" ({_mockPerTeam}v{_mockPerTeam})" : ""));
        }
        finally { _feedGate.Release(); }
    }

    private void PublishSourceSnapshot(HudSnapshot snap, long generation) => _hub.PublishSnapshot(snap with
    {
        MatchId = $"{generation}:{snap.MatchId ?? snap.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture)}"
    });

    private async ValueTask DisposeFeedAsync(IGameDataFeed? feed, Action<HudSnapshot>? handler, int timeoutMs = 1500)
    {
        if (feed is null) return;
        if (handler is not null) feed.SnapshotProduced -= handler;
        try { await feed.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromMilliseconds(timeoutMs)).ConfigureAwait(false); }
        catch (Exception ex) { _logs.Add($"采集源 {feed.Mode} 停止超时或失败: {ex.Message}", "WARN"); }
    }

    public int? PreferredGamePid => _activeFeed switch
    {
        AutoGameDataFeed auto => auto.AttachedPid,
        _ => null
    };

    public AppStatus GetStatus()
    {
        int port = _getPort();
        return new AppStatus
        {
            Port = port,
            FeedMode = this.FeedMode,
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
        var dispatcher = System.Windows.Application.Current.Dispatcher;
        if (!dispatcher.CheckAccess()) return dispatcher.Invoke(() => UpdateHotkeys(enabled, toggleVisible, toggleTopmost));
        if (_disposed || _hotkeySink is null) return _hotkeyConfig with { Ok = false, Error = "热键窗口不可用" };

        var previous = _hotkeyConfig;
        _hotkeyConfig = _hotkeyConfig with
        {
            Enabled = enabled ?? _hotkeyConfig.Enabled,
            ToggleVisible = string.IsNullOrWhiteSpace(toggleVisible) ? _hotkeyConfig.ToggleVisible : toggleVisible.Trim(),
            ToggleTopmost = string.IsNullOrWhiteSpace(toggleTopmost) ? _hotkeyConfig.ToggleTopmost : toggleTopmost.Trim()
        };
        ApplyHotkeys();
        if (_hotkeyConfig.Ok) return _hotkeyConfig;

        string error = _hotkeyConfig.Error;
        _hotkeyConfig = previous;
        ApplyHotkeys();
        return _hotkeyConfig with { Ok = false, Error = error };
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

        string[] catalogs = ["unit_catalog.json", "super_catalog.json"];
        var missing = catalogs.Where(file => !File.Exists(Path.Combine(_paths.AssetsDir, "data", file))).ToArray();
        items.Add(new EnvCheckItem("catalog", "元数据词典 (JSON)", missing.Length == 0 ? "ok" : "error",
            missing.Length == 0 ? "unit_catalog.json / super_catalog.json 就绪" : $"缺少 {string.Join("、", missing)}",
            missing.Length == 0 ? "" : "请补齐 assets/data 中的词典并重启 HUD"));

        bool attached = _tracker?.GameAttached ?? false;
        items.Add(new EnvCheckItem("game", FeedMode == "vera" ? "游戏进程 (vera20k.exe)" : "游戏进程 (gamemd.exe / vera20k.exe)", attached ? "ok" : "info",
            attached ? $"已定位游戏窗口 (PID={_tracker!.GamePid})" : "当前未检测到运行中的游戏（可使用 Mock 模式预览）",
            "游戏需设置为窗口化或无边框窗口化（推荐 CnC-DDraw）"));

        items.Add(new EnvCheckItem("server", "本地实时网关", "ok",
            $"监听 http://127.0.0.1:{_getPort()} · OBS 源: /overlay", ""));
        return items;
    }

    public void OpenDiagnosticsFolder()
    {
        try
        {
            string dir = Path.Combine(_paths.DataDir, "diagnostics");
            Directory.CreateDirectory(dir);
            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", dir)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logs.Add($"打开诊断目录失败: {ex.Message}", "WARN");
        }
    }

    public async ValueTask DisposeAsync()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.HasShutdownStarted)
        {
            if (dispatcher.CheckAccess()) CleanupUi();
            else await dispatcher.InvokeAsync(CleanupUi);
        }
        else
        {
            CleanupUi();
        }

        // 带超时获取切源锁，防止退出时因正在切源或采集卡顿而永久挂起
        bool acquired = await _feedGate.WaitAsync(TimeSpan.FromMilliseconds(600)).ConfigureAwait(false);
        try
        {
            var feed = _activeFeed;
            var handler = _activeHandler;
            _activeFeed = null;
            _activeHandler = null;
            await DisposeFeedAsync(feed, handler, timeoutMs: 700).ConfigureAwait(false);
        }
        finally
        {
            if (acquired) _feedGate.Release();
        }
    }

    private void CleanupUi()
    {
        if (_disposed) return;
        _disposed = true;
        try { UnregisterAllHotkeys(); } catch { }
        try { _hotkeySink?.Dispose(); } catch { }
        _hotkeySink = null;
        if (_trayIcon is not null)
        {
            try
            {
                _trayIcon.Visible = false;
                _trayIcon.ContextMenuStrip?.Dispose();
                _trayIcon.Dispose();
            }
            catch { }
            _trayIcon = null;
        }
    }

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
        {
            try { await SwitchFeedModeAsync(FeedMode is "real" or "vera" ? "mock" : "real"); }
            catch (Exception ex) { _logs.Add($"切换数据源失败: {ex.Message}", "WARN"); }
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => _onExit());

        _trayIcon = new NotifyIcon
        {
            Icon = icon,
            Text = "MO Spectator HUD",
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
            errs.Add($"{label}热键({shortcut})注册失败 (Win32 {Marshal.GetLastWin32Error()})");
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
