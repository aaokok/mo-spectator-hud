using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

internal static class Setup
{
    private static string root;
    private static Label label;
    private static void Status(string text)
    {
        if (label == null) return;
        label.Text = text;
        Application.DoEvents();
    }
    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        bool quiet = args.Length == 2 && args[0] == "--install";
        try
        {
            root = Path.GetFullPath(quiet ? args[1] : Common.Base);
            if (!quiet && !File.Exists(Path.Combine(root, "MentalOmegaClient.exe")))
            {
                using (var dialog = new OpenFileDialog { Title = "选择心灵终结 3.3.6 目录中的 MentalOmegaClient.exe", Filter = "心灵终结启动器|MentalOmegaClient.exe" })
                {
                    if (dialog.ShowDialog() != DialogResult.OK) return 2;
                    root = Path.GetDirectoryName(dialog.FileName);
                }
            }
            bool owner;
            using (var gate = new Mutex(true, @"Local\MO336_Dual_Start", out owner))
            using (var progress = new Form { Text = Common.Title, Width = 480, Height = 142, StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog, ControlBox = false })
            {
                if (!owner || Common.IsBusy(true)) throw new Exception("请先退出游戏、官方启动器和托盘里的 HUD，再安装。");
                if (!quiet)
                {
                    label = new Label { Left = 26, Top = 20, Width = 420, Height = 28 };
                    progress.Controls.Add(label);
                    progress.Controls.Add(new ProgressBar { Left = 26, Top = 55, Width = 410, Height = 12, Style = ProgressBarStyle.Marquee });
                    progress.Show();
                }
                Install();
            }
            if (!quiet) MessageBox.Show("安装完成。请在游戏目录双击「心灵终结（原版）」或「心灵终结（Rust）」。\n\nRust 仅用于本地遭遇战和观战。切换前请关闭启动器，HUD 会在托盘自动跟随。\n\n" + root, Common.Title);
            return 0;
        }
        catch (Exception ex)
        {
            if (quiet) Console.Error.WriteLine(ex.Message);
            else MessageBox.Show(ex.Message, Common.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }

    private static void CopyTree(string src, string dest)
    {
        if ((File.GetAttributes(src) & FileAttributes.ReparsePoint) != 0) throw new IOException("请使用普通游戏目录，检测到链接 " + src);
        Directory.CreateDirectory(dest);
        foreach (var file in Directory.GetFiles(src)) File.Copy(file, Path.Combine(dest, Path.GetFileName(file)));
        foreach (var child in Directory.GetDirectories(src)) CopyTree(child, Path.Combine(dest, Path.GetFileName(child)));
        Application.DoEvents();
    }
    private static void ConfigureRust(string dir)
    {
        var client = new Ini(Path.Combine(dir, @"Resources\ClientDefinitions.ini"));
        client.Set("Settings", "GameExecutableNames", "MOBridge.exe");
        client.Set("Settings", "GameLauncherExecutableName", null);
        client.Set("Settings", "ExtraCommandLineParams", null);
        client.Save();
        var settings = new Ini(Path.Combine(dir, "RA2MO.ini"));
        settings.Set("Options", "WriteInstallationPathToRegistry", "False");
        settings.Set("Options", "CheckforUpdates", "False");
        settings.Set("MultiPlayer", "AutomaticCnCNetLogin", "False");
        settings.Set("MultiPlayer", "CnCNet_Autologin", "False");
        settings.Set("Compatibility", "Renderer", "CnC_DDraw");
        settings.Set("Video", "Video.Windowed", "False");
        settings.Set("Video", "Windowed", "False");
        if (settings.Get("Video", "ScreenWidth") == "") settings.Set("Video", "ScreenWidth", "1920");
        if (settings.Get("Video", "ScreenHeight") == "") settings.Set("Video", "ScreenHeight", "1080");
        settings.Save();
        // Keep the client's windowed/borderless checkboxes but avoid legacy QRes.
        File.WriteAllText(Path.Combine(dir, @"Resources\Renderers.ini"),
            "[Renderers]\r\n0=CnC_DDraw\r\n[DefaultRenderer]\r\nUNKNOWN=CnC_DDraw\r\nWINXP=CnC_DDraw\r\nWINVISTA=CnC_DDraw\r\nWIN7=CnC_DDraw\r\nWIN810=CnC_DDraw\r\nUNIX=CnC_DDraw\r\n" +
            "[CnC_DDraw]\r\nUIName=VERA20K (Rust)\r\nDLLName=cnc-ddraw.dll\r\nConfigFileName=ddraw.ini\r\nResConfigFileName=cnc-ddraw.ini\r\nWindowedModeSection=ddraw\r\nWindowedModeKey=windowed\r\nBorderlessWindowedModeKey=border\r\nIsBorderlessWindowedModeKeyReversed=true\r\nUseQres=false\r\n");
        File.Copy(Path.Combine(dir, @"Resources\cnc-ddraw.ini"), Path.Combine(dir, "ddraw.ini"));
        var draw = new Ini(Path.Combine(dir, "ddraw.ini"));
        draw.Set("ddraw", "windowed", "True");
        draw.Set("ddraw", "border", "False");
        draw.Save();
    }

    private static void Install()
    {
        Status("正在检查游戏版本和空间…");
        foreach (string file in new[] { "MentalOmegaClient.exe", "gamemd.exe", "Syringe.exe", "BINKW32.dll", "Blowfish.dll", "ra2.mix", "ra2md.mix", "langmd.mix", "language.mix", "expandmo97.mix", "version", @"Resources\ClientDefinitions.ini", @"Resources\cnc-ddraw.ini" })
            if (!File.Exists(Path.Combine(root, file))) throw new Exception("请选择完整的心灵终结 3.3.6 根目录。缺少 " + file);
        if (new Ini(Path.Combine(root, "version")).Get("DTA", "Version") != "3.3.6") throw new Exception("此安装包仅适用于 3.3.6。");
        var cfg = new Ini(Path.Combine(root, @"Resources\ClientDefinitions.ini"));
        if (!cfg.Get("Settings", "GameExecutableNames").Equals("gamemd.exe", StringComparison.OrdinalIgnoreCase)
            || !cfg.Get("Settings", "GameLauncherExecutableName").Equals("Syringe.exe", StringComparison.OrdinalIgnoreCase))
            throw new Exception("启动器已经过修改。请使用保留原版启动设置的 3.3.6 游戏目录。");
        string target = Path.Combine(root, "MODual");
        if (Directory.Exists(target) || File.Exists(target)) throw new Exception("已存在 MODual。重新安装前请将旧目录及两个快捷方式移走备份。");
        foreach (var name in Common.Links)
            if (File.Exists(Path.Combine(root, name))) throw new Exception("为保留已有快捷方式，请先将同名文件移走：" + name);
        if (!Environment.Is64BitOperatingSystem || new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace < 2700000000L)
            throw new Exception("需要 64 位 Windows，并建议至少预留 3 GB 可用空间。");
        string stage = Path.Combine(root, ".MODual-" + Guid.NewGuid().ToString("N").Substring(0, 10));
        var links = new List<string>();
        bool installed = false;
        Directory.CreateDirectory(stage);
        try
        {
            string rust = Path.Combine(stage, "Rust");
            Directory.CreateDirectory(rust);
            Status("正在从本机复制地图和游戏资源…");
            foreach (string folder in new[] { "Resources", "MapsMO", "Maps", "INI", "Map Renderer" })
                if (Directory.Exists(Path.Combine(root, folder))) CopyTree(Path.Combine(root, folder), Path.Combine(rust, folder));
            foreach (string file in Directory.GetFiles(root, "*.mix"))
            {
                File.Copy(file, Path.Combine(rust, Path.GetFileName(file)));
                Application.DoEvents();
            }
            foreach (string file in new[] { "MentalOmegaClient.exe", "gamemd.exe", "Syringe.exe", "BINKW32.dll", "Blowfish.dll", "Ares.dll", "Ares.dll.inj", "cncnet5.dll", "cncnet5mo.dll", "clientupdt.dat", "version", "RA2MO.ini", "KeyboardMD.ini", "readmeMO.txt", @"Client\SkirmishSettings.ini" })
            {
                string dest = Path.Combine(rust, file);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                if (File.Exists(Path.Combine(root, file))) File.Copy(Path.Combine(root, file), dest);
            }
            if (!File.Exists(Path.Combine(rust, "RA2MO.ini"))) File.WriteAllText(Path.Combine(rust, "RA2MO.ini"), "");
            ConfigureRust(rust);
            Status("正在安装 Rust 引擎和双引擎 HUD…");
            using (var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload"))
            using (var archive = new ZipArchive(payload, ZipArchiveMode.Read))
            {
                foreach (var entry in archive.Entries)
                {
                    var dest = Path.GetFullPath(Path.Combine(stage, entry.FullName));
                    if (!dest.StartsWith(stage + "\\", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
                    if (entry.Name == "") continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using (var input = entry.Open())
                    using (var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write)) input.CopyTo(output);
                    Application.DoEvents();
                }
            }
            foreach (var file in new[] { "MOStart.exe", @"Rust\MOBridge.exe", @"Rust\vera20k.exe", @"Rust\config.toml", @"HUD\MoHud.Desktop.exe", @"HUD\assets\data\unit_catalog.json", @"HUD\wwwroot\control\index.html", @"HUD\wwwroot\overlay\index.html" })
                if (!File.Exists(Path.Combine(stage, file))) throw new Exception("安装包不完整，缺少 " + file);
            Status("正在创建两个游戏目录快捷方式…");
            Directory.Move(stage, target);
            installed = true;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            for (int i = 0; i < 2; i++)
            {
                string path = Path.Combine(root, Common.Links[i]);
                string temp = Path.Combine(target, Common.Links[i]);
                dynamic shortcut = shell.CreateShortcut(temp);
                shortcut.TargetPath = Path.Combine(target, "MOStart.exe");
                shortcut.Arguments = i == 0 ? "original" : "rust";
                shortcut.WorkingDirectory = root;
                shortcut.IconLocation = Path.Combine(root, i == 0 ? "MentalOmegaClient.exe" : @"MODual\Rust\vera20k.exe") + ",0";
                shortcut.Description = i == 0 ? "原版官方启动器 + 自动 HUD" : "Rust 本地遭遇战与观战 + 自动 HUD";
                shortcut.Save();
                File.Move(temp, path);
                links.Add(path);
            }
        }
        catch
        {
            foreach (var path in links) File.Delete(path);
            if (installed) Directory.Move(target, stage);
            // Only roll back this invocation's unique staging directory.
            if (Directory.Exists(stage) && Path.GetDirectoryName(stage) == new DirectoryInfo(root).FullName.TrimEnd('\\')
                && Path.GetFileName(stage).StartsWith(".MODual-")) Directory.Delete(stage, true);
            throw;
        }
    }
}
