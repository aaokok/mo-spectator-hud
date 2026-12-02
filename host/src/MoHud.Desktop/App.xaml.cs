using System.IO;
using System.Windows;
using MoHud.Desktop.Services;
using MoHud.Desktop.WebView;
using MoHud.Desktop.Windows;
using MoHud.Server;
using MoHud.Server.State;

namespace MoHud.Desktop;

/// <summary>
/// 桌面主入口：单实例保护、目录自动解析、组装并启动服务/采集/双窗/托盘。
/// </summary>
public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private HudWebServer? _server;
    private ShellIntegrationService? _shell;
    private GameWindowTracker? _tracker;
    private OverlayWindow? _overlayWindow;
    private ControlWindow? _controlWindow;
    private bool _isExiting;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "Local\\MO_Spectator_HUD_V2_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            System.Windows.MessageBox.Show("MO Spectator HUD V2 已在运行，请检查右下角系统托盘。", "提示");
            Shutdown();
            return;
        }

        var paths = ResolvePaths();
        var logStore = new AppLogStore(Path.Combine(paths.DataDir, "logs"));
        var snapshotHub = new SnapshotHub();
        var controlStore = new ControlStore(paths.DataDir);
        var webViewHost = new SharedWebViewHost(paths.DataDir);

        _server = new HudWebServer();
        _shell = new ShellIntegrationService(paths, snapshotHub, logStore, () => _server.Port, ExitApplication);

        int port = await _server.StartAsync(paths, snapshotHub, controlStore, logStore, _shell);

        string overlayUrl = $"http://127.0.0.1:{port}/overlay?local=1&cursorregions=1";
        string controlUrl = $"http://127.0.0.1:{port}/control";

        _overlayWindow = new OverlayWindow(webViewHost, overlayUrl);
        _controlWindow = new ControlWindow(webViewHost, controlUrl, m => logStore.Add(m));
        _tracker = new GameWindowTracker(Dispatcher, _overlayWindow, snapshotHub, controlStore, m => logStore.Add(m));

        string iconPath = Path.Combine(paths.AssetsDir, "app", "icon.ico");
        _shell.AttachUi(_tracker, _controlWindow, iconPath);

        // 启动时默认按命令行或优先检测实机，带 --mock 直接起模拟对局
        bool startMock = e.Args.Any(a => a.Equals("--mock", StringComparison.OrdinalIgnoreCase));
        await _shell.SwitchFeedModeAsync(startMock ? "mock" : "real");

        _overlayWindow.Show();
        _tracker.Start();
        _controlWindow.ShowAndFocus();
        logStore.Add($"MO Spectator HUD V2 启动完成 (端口 {port})");
    }

    private async void ExitApplication()
    {
        if (_isExiting) return;
        _isExiting = true;

        try
        {
            try { _tracker?.Dispose(); } catch { }
            try { _controlWindow?.ForceClose(); } catch { }
            try { _overlayWindow?.ForceClose(); } catch { }

            if (_shell is not null)
            {
                try { await _shell.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromMilliseconds(800)); } catch { }
            }
            if (_server is not null)
            {
                try { await _server.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromMilliseconds(1000)); } catch { }
            }
        }
        finally
        {
            try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
            try { _singleInstanceMutex?.Dispose(); } catch { }
            _singleInstanceMutex = null;

            try { Shutdown(0); } catch { }
            Environment.Exit(0);
        }
    }

    private static HudServerPaths ResolvePaths()
    {
        string exeDir = AppContext.BaseDirectory;
        // 1. 优先识别发布同级布局（assets/ + wwwroot/overlay + wwwroot/control）
        if (Directory.Exists(Path.Combine(exeDir, "assets", "icons")) &&
            Directory.Exists(Path.Combine(exeDir, "wwwroot", "overlay")))
        {
            return new HudServerPaths(
                Path.Combine(exeDir, "assets"),
                Path.Combine(exeDir, "wwwroot", "overlay"),
                Path.Combine(exeDir, "wwwroot", "control"),
                Path.Combine(exeDir, "data"));
        }

        // 2. 向上定位 MO-HUD-V2 开发根布局
        var dir = new DirectoryInfo(exeDir);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "assets", "icons")) &&
                Directory.Exists(Path.Combine(dir.FullName, "web")))
            {
                return new HudServerPaths(
                    Path.Combine(dir.FullName, "assets"),
                    Path.Combine(dir.FullName, "web", "apps", "overlay", "dist"),
                    Path.Combine(dir.FullName, "web", "apps", "console", "dist"),
                    Path.Combine(dir.FullName, "data"));
            }
            dir = dir.Parent;
        }

        return new HudServerPaths(
            Path.Combine(exeDir, "assets"),
            Path.Combine(exeDir, "wwwroot", "overlay"),
            Path.Combine(exeDir, "wwwroot", "control"),
            Path.Combine(exeDir, "data"));
    }
}
