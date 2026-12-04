using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MoHud.Desktop.Win32;

public readonly record struct PhysicalRect(int X, int Y, int Width, int Height);

/// <summary>
/// Win32 窗口样式（透明点击穿透/置顶）、游戏主窗客户区矩形定位、DPI 与光标读取封装。
/// </summary>
public static class WindowInterop
{
    private const int GwlExStyle = -20;
    private const nint WsExTransparent = 0x00000020;
    private const nint WsExLayered = 0x00080000;
    private const nint WsExToolWindow = 0x00000080;
    private const nint WsExNoActivate = 0x08000000;

    private static readonly nint HwndTopMost = new(-1);
    private static readonly nint HwndNoTopMost = new(-2);
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpShowWindow = 0x0040;

    public static void ApplyClickThroughOverlayStyle(nint hwnd)
    {
        if (hwnd == 0) return;
        nint exStyle = GetWindowLongPtr(hwnd, GwlExStyle);
        exStyle |= WsExLayered | WsExTransparent | WsExToolWindow | WsExNoActivate;
        SetWindowLongPtr(hwnd, GwlExStyle, exStyle);
    }

    public static bool SetOverlayBounds(nint hwnd, PhysicalRect rect) =>
        hwnd != 0 && rect.Width > 0 && rect.Height > 0 && SetWindowPos(
            hwnd, 0, rect.X, rect.Y, rect.Width, rect.Height, SwpNoActivate | SwpNoZOrder);

    public static void SetTopMost(nint hwnd, bool topmost)
    {
        if (hwnd == 0) return;
        SetWindowPos(
            hwnd,
            topmost ? HwndTopMost : HwndNoTopMost,
            0, 0, 0, 0,
            SwpNoActivate | SwpNoMove | SwpNoSize);
    }

    public static void ShowNoActivate(nint hwnd, bool topmost)
    {
        if (hwnd == 0) return;
        SetWindowPos(
            hwnd,
            topmost ? HwndTopMost : HwndNoTopMost,
            0, 0, 0, 0,
            SwpNoActivate | SwpNoMove | SwpNoSize | SwpShowWindow);
    }

    public static (int Pid, nint Hwnd, PhysicalRect Rect)? FindGameClientWindow(int? preferredPid)
    {
        if (preferredPid.HasValue)
        {
            int pid = preferredPid.Value;
            var match = pid > 0 ? FindLargestVisibleWindow(pid) : null;
            return match is { } window ? (pid, window.Hwnd, window.Rect) : null;
        }
        foreach (string procName in new[] { "gamemd", "gamemd-spawn" })
        {
            var procs = Process.GetProcessesByName(procName);
            foreach (var p in procs)
            {
                using (p)
                {
                    var found = FindLargestVisibleWindow(p.Id);
                    if (found is not null)
                        return (p.Id, found.Value.Hwnd, found.Value.Rect);
                }
            }
        }
        return null;
    }

    public static bool IsWindowOfProcess(nint hwnd, int expectedPid) => hwnd != 0 && expectedPid > 0 &&
        IsWindow(hwnd) && GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid == (uint)expectedPid;

    public static PhysicalRect? TryGetClientScreenRect(nint hwnd, int expectedPid)
    {
        if (!IsWindowOfProcess(hwnd, expectedPid) || !IsWindowVisible(hwnd)) return null;
        if (!GetClientRect(hwnd, out Rect cr)) return null;
        int w = cr.Right - cr.Left;
        int h = cr.Bottom - cr.Top;
        if (w < 320 || h < 200) return null;
        var pt = new Point { X = 0, Y = 0 };
        if (!ClientToScreen(hwnd, ref pt)) return null;
        return new PhysicalRect(pt.X, pt.Y, w, h);
    }

    public static bool IsWindowMinimized(nint hwnd) => hwnd != 0 && IsIconic(hwnd);

    public static bool IsForegroundOfSameProcess(nint targetHwnd)
    {
        nint fg = GetForegroundWindow();
        if (fg == 0 || targetHwnd == 0) return false;
        GetWindowThreadProcessId(fg, out uint fgPid);
        GetWindowThreadProcessId(targetHwnd, out uint targetPid);
        return fgPid != 0 && fgPid == targetPid;
    }

    public static (int X, int Y)? GetCursorPosition()
        => GetCursorPos(out Point pt) ? (pt.X, pt.Y) : null;

    public static (int X, int Y)? GetClientOrigin(nint hwnd)
    {
        if (hwnd == 0) return null;
        var pt = new Point { X = 0, Y = 0 };
        return ClientToScreen(hwnd, ref pt) ? (pt.X, pt.Y) : null;
    }

    public static double GetDpiScale(nint hwnd)
    {
        uint dpi = hwnd != 0 ? GetDpiForWindow(hwnd) : 96u;
        return dpi == 0 ? 1.0 : dpi / 96.0;
    }

    private static (nint Hwnd, PhysicalRect Rect)? FindLargestVisibleWindow(int pid)
    {
        nint bestHwnd = 0;
        PhysicalRect bestRect = default;
        long bestArea = 0;

        EnumWindows((hwnd, _) =>
        {
            var rect = TryGetClientScreenRect(hwnd, pid);
            if (rect is not null)
            {
                long area = (long)rect.Value.Width * rect.Value.Height;
                if (area > bestArea)
                {
                    bestArea = area;
                    bestHwnd = hwnd;
                    bestRect = rect.Value;
                }
            }
            return true;
        }, 0);

        return bestHwnd != 0 ? (bestHwnd, bestRect) : null;
    }

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hWnd, int nIndex);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hWnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hWnd, out Rect lpRect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint hWnd, ref Point lpPoint);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point lpPoint);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hWnd);
}
