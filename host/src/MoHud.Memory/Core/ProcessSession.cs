using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using MoHud.Contracts;

namespace MoHud.Memory.Core;

/// <summary>
/// 进程定位、YR 1.001 PE 预检、对局阶段状态机与多人局 Esc 菜单探测。
/// </summary>
public sealed class ProcessSession
{
    private static readonly string[] GameNames = ["gamemd", "gamemd-spawn"];
    private static readonly string[] ClientNames = ["clientdx", "clientogl", "clientxna"];

    private bool _hadMatch;
    private long _matchEndedAtMs;

    public string? GameInstallDir { get; private set; }

    /// <summary>
    /// 尝试定位符合 YR 1.001 PE 时间戳特征的 MO 游戏进程。
    /// </summary>
    public (int Pid, string ExeDir)? LocateGameProcess()
    {
        string? regInstall = ReadMoInstallPath();
        (int Pid, string ExeDir)? fallback = null;

        foreach (string name in GameNames)
        {
            foreach (var proc in Process.GetProcessesByName(name))
            {
                using (proc)
                {
                    string? path = TryGetMainModulePath(proc);
                    if (string.IsNullOrEmpty(path) || !VerifyYrPeHeader(path)) continue;
                    string dir = Path.GetDirectoryName(path) ?? "";
                    if (!string.IsNullOrEmpty(regInstall) &&
                        dir.StartsWith(regInstall, StringComparison.OrdinalIgnoreCase))
                    {
                        GameInstallDir = dir;
                        return (proc.Id, dir);
                    }
                    fallback ??= (proc.Id, dir);
                }
            }
        }

        if (fallback is not null) GameInstallDir = fallback.Value.ExeDir;
        return fallback;
    }

    public bool IsMoClientRunning()
    {
        foreach (string name in ClientNames)
        {
            var procs = Process.GetProcessesByName(name);
            bool any = procs.Length > 0;
            foreach (var p in procs) p.Dispose();
            if (any) return true;
        }
        return false;
    }

    /// <summary>
    /// 推进并计算当前 phase 状态机（no_client / lobby / loading / match / post_match）。
    /// </summary>
    public string ComputePhase(bool attached, bool matchReady, bool clientRunning, long nowMs)
    {
        if (attached && matchReady)
        {
            _hadMatch = true;
            _matchEndedAtMs = 0;
            return "match";
        }
        if (attached)
        {
            return "loading";
        }
        if (_hadMatch)
        {
            if (_matchEndedAtMs == 0) _matchEndedAtMs = nowMs;
            if (nowMs - _matchEndedAtMs < 2000) return "post_match";
            _hadMatch = false;
            _matchEndedAtMs = 0;
        }
        return clientRunning ? "lobby" : "no_client";
    }

    /// <summary>
    /// Esc / 选项菜单双信号探测：可见 #32770 对话框 + OwnerDraw 栈深度。
    /// </summary>
    public static (bool Open, MenuSignals Signals) DetectMenu(IMemoryReader reader, int pid)
    {
        int dialogs = pid > 0 ? CountVisibleDialogs(pid) : 0;
        int ownerDraw = 0;
        if (reader.TryReadInt32(YrOffsets.OwnerDrawDlgDepth, out int raw) && raw is >= 1 and <= 4)
            ownerDraw = raw;
        return (dialogs > 0 || ownerDraw > 0, new MenuSignals(dialogs, ownerDraw));
    }

    public static bool VerifyYrPeHeader(string exePath)
    {
        try
        {
            using var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var br = new BinaryReader(fs);
            if (fs.Length < 0x100) return false;
            if (br.ReadUInt16() != 0x5A4D) return false;
            fs.Seek(0x3C, SeekOrigin.Begin);
            int peOffset = br.ReadInt32();
            if (peOffset <= 0 || peOffset + 24 > fs.Length) return false;
            fs.Seek(peOffset, SeekOrigin.Begin);
            if (br.ReadUInt32() != 0x00004550u) return false;
            ushort machine = br.ReadUInt16();
            br.ReadUInt16(); // NumberOfSections
            uint timeDateStamp = br.ReadUInt32();
            return machine == YrOffsets.ExpectMachine && timeDateStamp == YrOffsets.ExpectTimeDateStamp;
        }
        catch
        {
            return false;
        }
    }

    private static string? ReadMoInstallPath()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Westwood\Mental Omega");
            return key?.GetValue("InstallPath") as string;
        }
        catch
        {
            return null;
        }
    }

    private static string? TryGetMainModulePath(Process proc)
    {
        try { return proc.MainModule?.FileName; }
        catch { return null; }
    }

    private static int CountVisibleDialogs(int pid)
    {
        int count = 0;
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out uint wpid);
            if (wpid == (uint)pid)
            {
                if (IsVisibleDialog(hwnd)) count++;
                EnumChildWindows(hwnd, (child, _) =>
                {
                    if (IsVisibleDialog(child)) count++;
                    return true;
                }, 0);
            }
            return true;
        }, 0);
        return count;
    }

    private static bool IsVisibleDialog(nint hwnd)
    {
        if (!IsWindowVisible(hwnd)) return false;
        var sb = new StringBuilder(32);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString() == "#32770";
    }

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint hWndParent, EnumWindowsProc lpEnumFunc, nint lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint hWnd, StringBuilder lpClassName, int nMaxCount);
}
