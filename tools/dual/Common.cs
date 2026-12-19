using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Windows.Forms;

internal static class Common
{
    public const string Title = "心灵终结 3.3.6  ·  双引擎 HUD";
    public static readonly string Base = AppDomain.CurrentDomain.BaseDirectory;
    public static readonly string[] Links = { "心灵终结（原版）.lnk", "心灵终结（Rust）.lnk" };
    public static bool IsBusy(bool includeHud)
    {
        foreach (var name in new[] { "clientdx", "clientogl", "clientxna", "MentalOmegaClient", "vera20k", "gamemd", "gamemd-spawn", "MoHud.Desktop" })
        {
            if (!includeHud && name == "MoHud.Desktop") continue;
            var processes = Process.GetProcessesByName(name);
            foreach (var p in processes) p.Dispose();
            if (processes.Length > 0) return true;
        }
        return false;
    }

    public static ProcessStartInfo StartInfo(string dir, string exe, string arguments)
    {
        return new ProcessStartInfo(Path.Combine(dir, exe), arguments) { WorkingDirectory = dir, UseShellExecute = false };
    }
}

// Preserve comments, original non-ASCII bytes (including legacy codepages) and unrelated player settings.
internal sealed class Ini
{
    private static readonly Encoding Bytes = Encoding.GetEncoding(28591);
    private readonly string path;
    private readonly List<string> lines;
    public Ini(string file)
    {
        path = file;
        lines = new List<string>(Bytes.GetString(File.ReadAllBytes(file)).Replace("\r\n", "\n").Split('\n'));
    }
    private int Locate(string section, string key, out int end)
    {
        bool inside = false;
        end = -1;
        for (int i = 0; i < lines.Count; i++)
        {
            string s = lines[i].Trim();
            if (i == 0 && s.StartsWith("\u00ef\u00bb\u00bf", StringComparison.Ordinal)) s = s.Substring(3);
            if (s.StartsWith("["))
            {
                if (inside) break;
                inside = s.Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase);
            }
            if (!inside) continue;
            end = i + 1;
            int pos = s.IndexOf('=');
            if (pos > 0 && s.Substring(0, pos).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }
    public string Get(string section, string key)
    {
        int end;
        int i = Locate(section, key, out end);
        return i < 0 ? "" : lines[i].Substring(lines[i].IndexOf('=') + 1).Split(';')[0].Trim();
    }
    public bool Flag(string section, string key)
    {
        var s = Get(section, key).ToLowerInvariant();
        return s == "true" || s == "yes" || s == "1";
    }
    public void Set(string section, string key, string value)
    {
        int end;
        int i = Locate(section, key, out end);
        if (i >= 0) lines[i] = value == null ? ";" + lines[i] : key + "=" + value;
        else if (value != null)
        {
            if (end < 0) { lines.Add("[" + section + "]"); end = lines.Count; }
            lines.Insert(end, key + "=" + value);
        }
    }
    public void Save() { File.WriteAllBytes(path, Bytes.GetBytes(string.Join("\r\n", lines))); }
}
