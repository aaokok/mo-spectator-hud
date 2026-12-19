using System.Windows.Threading;
using MoHud.Contracts;
using MoHud.Desktop.Win32;
using MoHud.Desktop.Windows;
using MoHud.Server.State;

namespace MoHud.Desktop.Services;

/// <summary>
/// 围绕游戏窗口的实时跟踪服务：100ms 客户区贴位 + 失焦自动隐藏 + 15ms 遮挡光标采样。
/// </summary>
public sealed class GameWindowTracker : IAsyncDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly OverlayWindow _overlay;
    private readonly SnapshotHub _hub;
    private readonly ControlStore _controlStore;
    private readonly Action<string> _log;

    private readonly object _regionLock = new();
    private IReadOnlyList<UiRect> _regions = [];
    private long _regionsUpdatedAtMs;

    private CancellationTokenSource? _cts;
    private Task? _loops;
    private PhysicalRect? _lastRect;
    private volatile bool _closing;
    private readonly Func<int?> _preferredPid;
    private volatile bool _userVisible = true;
    private volatile bool _topmost = true;
    private volatile bool _autoHidden;
    private volatile bool _userPinned;
    private volatile int _gamePid;
    private volatile nint _gameHwnd;

    public bool UserVisible => _userVisible;
    public bool Topmost => _topmost;
    public bool AutoHidden => _autoHidden;
    public int GamePid => _gamePid;
    public bool GameAttached => _gameHwnd != 0;

    public GameWindowTracker(
        Dispatcher dispatcher,
        OverlayWindow overlay,
        SnapshotHub hub,
        ControlStore controlStore,
        Action<string> log, Func<int?> preferredPid)
    {
        _dispatcher = dispatcher;
        _overlay = overlay;
        _hub = hub;
        _controlStore = controlStore;
        _log = log;
        _preferredPid = preferredPid;
    }

    public void Start()
    {
        var source = new CancellationTokenSource();
        _cts = source;
        _loops = Task.WhenAll(Task.Run(() => FollowLoopAsync(source.Token)), Task.Run(() => CursorLoopAsync(source.Token)));
    }

    public void SetOverlayState(bool? visible, bool? topmost)
    {
        if (!_dispatcher.CheckAccess()) { _dispatcher.Invoke(() => SetOverlayState(visible, topmost)); return; }
        if (_closing) return;
        if (visible.HasValue)
        {
            _userVisible = visible.Value;
            _userPinned = visible.Value;
            if (visible.Value) _autoHidden = false;
        }
        if (topmost.HasValue) _topmost = topmost.Value;
        ApplyVisibilityOnUi();
    }

    public void ToggleVisible()
    {
        if (!_dispatcher.CheckAccess()) { _dispatcher.Invoke(ToggleVisible); return; }
        bool currentlyShown = _userVisible && (!_autoHidden || _userPinned);
        SetOverlayState(!currentlyShown, null);
    }

    public void ToggleTopmost()
    {
        if (!_dispatcher.CheckAccess()) { _dispatcher.Invoke(ToggleTopmost); return; }
        SetOverlayState(null, !_topmost);
    }

    public void UpdateCursorRegions(IReadOnlyList<UiRect> regions)
    {
        if (Environment.GetEnvironmentVariable("MOHUD_VERIFY_BOUNDS") == "1" && regions.Count > 0)
        {
            var handle = _overlay.Hwnd;
            var area = WindowInterop.TryGetClientScreenRect(handle, Environment.ProcessId);
            _log("HUD_BOUNDS " + System.Text.Json.JsonSerializer.Serialize(new { box = regions[^1], area }));
        }
        lock (_regionLock)
        {
            _regions = regions;
            _regionsUpdatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _closing = true;
        var source = _cts;
        _cts = null;
        if (source is null) return;
        try
        {
            await source.CancelAsync();
            if (_loops is not null) await _loops;
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        finally { source.Dispose(); }
    }

    private void ApplyVisibilityOnUi()
    {
        _overlay.ApplyVisibility(_userVisible && !_autoHidden, _topmost);
        _lastRect = null;
    }

    private async Task FollowLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(_gameHwnd != 0 ? 100 : 400, ct);
            int? preferred = _preferredPid();
            var hwnd = _gameHwnd;
            int pid = _gamePid;
            (int Pid, nint Hwnd, PhysicalRect Rect)? found = null;
            bool exists = hwnd != 0 && (!preferred.HasValue || preferred.Value == pid) && WindowInterop.IsWindowOfProcess(hwnd, pid);
            bool minimized = exists && WindowInterop.IsWindowMinimized(hwnd);
            if (exists && !minimized && WindowInterop.TryGetClientScreenRect(hwnd, pid) is { } rect)
                found = (pid, hwnd, rect);
            if (!minimized) found ??= WindowInterop.FindGameClientWindow(preferred);
            if (found is { } window)
            {
                minimized = WindowInterop.IsWindowMinimized(window.Hwnd);
                bool focused = WindowInterop.IsForegroundOfSameProcess(window.Hwnd);
                await _dispatcher.InvokeAsync(() => ApplyObservation(window.Pid, window.Hwnd, window.Rect, focused, minimized),
                    DispatcherPriority.Background, ct);
            }
            else if (minimized)
            {
                await _dispatcher.InvokeAsync(() => ApplyObservation(pid, hwnd, null, false, true), DispatcherPriority.Background, ct);
            }
            else
            {
                await _dispatcher.InvokeAsync(() => ApplyObservation(0, 0, null, false, false), DispatcherPriority.Background, ct);
            }
        }
    }

    private void ApplyObservation(int pid, nint hwnd, PhysicalRect? rect, bool focused, bool minimized)
    {
        if (_closing) return;
        if (pid != _gamePid)
            _log(pid == 0 ? "游戏窗口已关闭" : $"定位到游戏窗口 (PID={pid})，浮层开始自动贴位跟随");
        if (hwnd != _gameHwnd || minimized) _lastRect = null;
        _gamePid = pid;
        _gameHwnd = hwnd;
        if (focused || hwnd == 0) _userPinned = false;
        bool hidden = hwnd != 0 && _controlStore.Get().AutoHideOnBlur && !_userPinned && (!focused || minimized);
        if (_autoHidden != hidden)
        {
            _autoHidden = hidden;
            ApplyVisibilityOnUi();
        }
        if (!minimized && rect is { } bounds && (bounds != _lastRect ||
            (_overlay.IsVisible && WindowInterop.TryGetClientScreenRect(_overlay.Hwnd, Environment.ProcessId) != bounds))
            && _overlay.ApplyPhysicalBounds(bounds))
            _lastRect = bounds;
    }

    private async Task CursorLoopAsync(CancellationToken ct)
    {
        bool sentOn = false;
        long lastSent = 0;
        (int X, int Y) last = (int.MinValue, int.MinValue);

        while (!ct.IsCancellationRequested)
        {
            if (_hub.CursorSubscriberCount == 0)
            {
                sentOn = false;
                await Task.Delay(200, ct);
                continue;
            }

            var ctrl = _controlStore.Get();
            nint gameHwnd = _gameHwnd;
            nint overlayHwnd = _overlay.Hwnd;
            bool active = ctrl.CursorIndicator
                          && gameHwnd != 0
                          && overlayHwnd != 0
                          && _userVisible && !_autoHidden
                          && WindowInterop.IsForegroundOfSameProcess(gameHwnd);

            if (!active)
            {
                if (sentOn)
                {
                    _hub.PublishCursor(new CursorPoint(false));
                    sentOn = false;
                }
                await Task.Delay(150, ct);
                continue;
            }

            var pos = WindowInterop.GetCursorPosition();
            var bounds = WindowInterop.TryGetClientScreenRect(overlayHwnd, Environment.ProcessId);
            if (pos is not null && bounds is not null)
            {
                double scale = WindowInterop.GetDpiScale(overlayHwnd);
                double fx = (pos.Value.X - bounds.Value.X) / scale;
                double fy = (pos.Value.Y - bounds.Value.Y) / scale;
                double maxW = bounds.Value.Width / scale;
                double maxH = bounds.Value.Height / scale;
                bool inside = fx >= 0 && fy >= 0 && fx <= maxW && fy <= maxH;
                int x = (int)Math.Round(fx);
                int y = (int)Math.Round(fy);

                bool covered = inside && (!ctrl.CursorOnlyWhenCovered || IsPointCovered(fx, fy));
                if (!covered)
                {
                    if (sentOn)
                    {
                        _hub.PublishCursor(new CursorPoint(false));
                        sentOn = false;
                    }
                }
                else if (!sentOn || last != (x, y) || Environment.TickCount64 - lastSent >= 500)
                {
                    _hub.PublishCursor(new CursorPoint(true, x, y));
                    sentOn = true;
                    last = (x, y);
                    lastSent = Environment.TickCount64;
                }
            }

            else if (sentOn)
            {
                _hub.PublishCursor(new CursorPoint(false));
                sentOn = false;
            }

            await Task.Delay(15, ct);
        }
    }

    private bool IsPointCovered(double fx, double fy)
    {
        lock (_regionLock)
        {
            long age = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - _regionsUpdatedAtMs;
            if (_regions.Count == 0 || age > 3000) return true;
            foreach (var r in _regions)
            {
                if (fx >= r.X && fx <= r.X + r.W && fy >= r.Y && fy <= r.Y + r.H)
                    return true;
            }
            return false;
        }
    }
}
