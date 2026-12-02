using System.Windows.Threading;
using MoHud.Contracts;
using MoHud.Desktop.Win32;
using MoHud.Desktop.Windows;
using MoHud.Server.State;

namespace MoHud.Desktop.Services;

/// <summary>
/// 围绕游戏窗口的实时跟踪服务：100ms 客户区贴位 + 失焦自动隐藏 + 15ms 遮挡光标采样。
/// </summary>
public sealed class GameWindowTracker : IDisposable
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
    private volatile bool _userVisible = true;
    private volatile bool _topmost = true;
    private volatile bool _autoHidden;
    private volatile bool _userPinned;
    private volatile int _gamePid;
    private nint _gameHwnd;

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
        Action<string> log)
    {
        _dispatcher = dispatcher;
        _overlay = overlay;
        _hub = hub;
        _controlStore = controlStore;
        _log = log;
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _ = Task.Run(() => FollowLoopAsync(_cts.Token));
        _ = Task.Run(() => CursorLoopAsync(_cts.Token));
    }

    public void SetOverlayState(bool? visible, bool? topmost)
    {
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
        bool currentlyShown = _userVisible && (!_autoHidden || _userPinned);
        SetOverlayState(!currentlyShown, null);
    }

    public void ToggleTopmost() => SetOverlayState(null, !_topmost);

    public void UpdateCursorRegions(IReadOnlyList<UiRect> regions)
    {
        lock (_regionLock)
        {
            _regions = regions;
            _regionsUpdatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
    }

    private void ApplyVisibilityOnUi()
    {
        bool show = _userVisible && (!_autoHidden || _userPinned);
        bool top = _topmost;
        _dispatcher.BeginInvoke(() => _overlay.ApplyVisibility(show, top));
    }

    private async Task FollowLoopAsync(CancellationToken ct)
    {
        PhysicalRect? lastRect = null;
        bool hadGame = false;

        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(hadGame ? 100 : 400, ct);

            (int Pid, nint Hwnd, PhysicalRect Rect)? found = null;
            if (_gameHwnd != 0 && _gamePid > 0)
            {
                var r = WindowInterop.TryGetClientScreenRect(_gameHwnd, _gamePid);
                if (r is not null) found = (_gamePid, _gameHwnd, r.Value);
            }
            found ??= WindowInterop.FindGameClientWindow();

            if (found is not null)
            {
                var (pid, hwnd, rect) = found.Value;
                _gamePid = pid;
                _gameHwnd = hwnd;

                if (!hadGame)
                {
                    hadGame = true;
                    _log($"定位到游戏窗口 (PID={pid})，浮层开始自动贴位跟随");
                }

                bool minimized = WindowInterop.IsWindowMinimized(hwnd);
                bool focused = WindowInterop.IsForegroundOfSameProcess(hwnd);
                if (focused) _userPinned = false;

                bool blurHide = _controlStore.Get().AutoHideOnBlur;
                bool wantHidden = blurHide && !_userPinned && (!focused || minimized);
                if (wantHidden != _autoHidden)
                {
                    _autoHidden = wantHidden;
                    ApplyVisibilityOnUi();
                }

                if (!minimized && lastRect != rect)
                {
                    lastRect = rect;
                    bool top = _topmost;
                    _ = _dispatcher.BeginInvoke(() => _overlay.ApplyPhysicalBounds(rect, top));
                }
            }
            else
            {
                if (hadGame)
                {
                    hadGame = false;
                    _log("游戏窗口已关闭，浮层保持当前状态");
                }
                _gamePid = 0;
                _gameHwnd = 0;
                lastRect = null;
                _userPinned = false;
                if (_autoHidden)
                {
                    _autoHidden = false;
                    ApplyVisibilityOnUi();
                }
            }
        }
    }

    private async Task CursorLoopAsync(CancellationToken ct)
    {
        bool sentOn = false;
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
                else if (!sentOn || last != (x, y))
                {
                    _hub.PublishCursor(new CursorPoint(true, x, y));
                    sentOn = true;
                    last = (x, y);
                }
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
