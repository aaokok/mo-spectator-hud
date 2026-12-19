using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

internal static class Bridge
{
    private static int Size(Ini settings, string key, int min, int max)
    {
        int value;
        if (!int.TryParse(settings.Get("Video", key), out value) || value < min || value > max)
            throw new Exception("请在官方启动器的设置里选择有效的游戏分辨率，例如 1920 × 1080。");
        return value;
    }
    [STAThread]
    private static int Main(string[] args)
    {
        var dir = Common.Base;
        try
        {
            if (!Array.Exists(args, a => a.Equals("-SPAWN", StringComparison.OrdinalIgnoreCase)))
                throw new Exception("请使用游戏目录的 Rust 快捷方式，在启动器内开始遭遇战。");
            var spawn = new Ini(Path.Combine(dir, "spawn.ini"));
            if (spawn.Get("Settings", "PlayerCount") != "1" || spawn.Get("Other1", "Ip") != ""
                || spawn.Get("Tunnel", "Ip") != "" || spawn.Flag("Settings", "IsSinglePlayer")
                || !spawn.Get("Settings", "Scenario").Equals("spawnmap.ini", StringComparison.OrdinalIgnoreCase)
                || !File.Exists(Path.Combine(dir, "spawnmap.ini")))
                throw new Exception("Rust 入口仅用于本地遭遇战和观战。联机或战役请退出启动器，使用原版快捷方式。");
            var settings = new Ini(Path.Combine(dir, "RA2MO.ini"));
            int width = Size(settings, "ScreenWidth", 800, 7680);
            int height = Size(settings, "ScreenHeight", 600, 4320);
            var ddraw = new Ini(Path.Combine(dir, "ddraw.ini"));
            string mode = !ddraw.Flag("ddraw", "windowed") ? "fullscreen" :
                ddraw.Flag("ddraw", "border") ? "window" : "borderless";
            var launch = Common.StartInfo(dir, "vera20k.exe", "-SPAWN -WIN -" + width + "x" + height);
            launch.EnvironmentVariables["VERA_TELEMETRY_ADDR"] = "127.0.0.1:0";
            launch.EnvironmentVariables["RA2_HOLD_MATCH_START"] = "0";
            launch.EnvironmentVariables["MOHUD_DISPLAY_MODE"] = mode;
            using (var game = Process.Start(launch))
            {
                File.WriteAllText(Path.Combine(dir, "MOBridge.log"), DateTime.Now.ToString("s") + " PID=" + game.Id + " " + mode + " " + launch.Arguments);
                game.WaitForExit();
                if (game.ExitCode != 0) throw new Exception("Rust 引擎异常退出，错误码 " + game.ExitCode + "。请查看 MODual\\Rust\\logs\\ra2.log。");
                return 0;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, Common.Title);
            return 1;
        }
    }
}
