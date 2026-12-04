using MoHud.Contracts;

namespace MoHud.Server.Diagnostics;

/// <summary>
/// 诊断目录配额与轮转管理器：严格限制文件数量、总容量上限与保留天数，防止日志与快照目录无限膨胀。
/// </summary>
public sealed class DiagnosticRetentionManager
{
    public string DiagnosticsDir { get; }
    public string MatchesDir { get; }
    public string CapturesDir { get; }
    public string ReplaysDir { get; }

    public DiagnosticRetentionManager(string dataDir)
    {
        DiagnosticsDir = Path.Combine(dataDir, "diagnostics");
        MatchesDir = Path.Combine(DiagnosticsDir, "matches");
        CapturesDir = Path.Combine(DiagnosticsDir, "captures");
        ReplaysDir = Path.Combine(dataDir, "replays");

        Directory.CreateDirectory(MatchesDir);
        Directory.CreateDirectory(CapturesDir);
        Directory.CreateDirectory(ReplaysDir);
    }

    public int Enforce(DiagnosticsConfig config, string? activeFilePath = null, DateTime? utcNow = null)
    {
        DateTime now = utcNow ?? DateTime.UtcNow;
        DateTime cutoff = now.AddDays(-Math.Max(1, config.RetentionDays));
        string? normalizedActive = string.IsNullOrEmpty(activeFilePath) ? null : Path.GetFullPath(activeFilePath);
        int deleted = 0;

        // 1. 按子目录独立执行过期天数与文件数上限裁剪
        deleted += PruneDirectory(MatchesDir, "*.jsonl", config.MaxMatchFiles, cutoff, normalizedActive);
        deleted += PruneDirectory(CapturesDir, "*.jsonl", config.MaxCaptureFiles, cutoff, normalizedActive);
        deleted += PruneDirectory(ReplaysDir, "capture_*.json", config.MaxCaptureFiles, cutoff, normalizedActive);

        // 2. 全局总字节数硬上限（覆盖 matches + captures + 自动导出的 capture_*.json）
        long maxBytes = Math.Max(1L, config.MaxTotalMb) * 1024L * 1024L;
        var allFiles = EnumerateManagedFiles()
            .Where(f => !IsSamePath(f.FullName, normalizedActive))
            .OrderBy(f => f.LastWriteTimeUtc)
            .ToList();

        long totalBytes = EnumerateManagedFiles().Sum(f => f.Length);
        foreach (var file in allFiles)
        {
            if (totalBytes <= maxBytes) break;
            long len = file.Length;
            if (TryDeleteRegularFile(file.FullName))
            {
                totalBytes -= len;
                deleted++;
            }
        }

        return deleted;
    }

    public (int TotalFiles, long TotalBytes, IReadOnlyList<DiagnosticSessionInfo> Sessions) Inspect(int maxList = 20)
    {
        var files = new List<(FileInfo Info, string Kind)>();
        CollectFiles(MatchesDir, "*.jsonl", "match", files);
        CollectFiles(CapturesDir, "*.jsonl", "capture", files);
        CollectFiles(ReplaysDir, "capture_*.json", "replay", files);

        long totalBytes = 0;
        foreach (var (info, _) in files) totalBytes += info.Length;

        var sessions = files
            .OrderByDescending(x => x.Info.LastWriteTimeUtc)
            .Take(Math.Max(1, maxList))
            .Select(x => new DiagnosticSessionInfo(
                x.Info.Name,
                x.Kind,
                x.Info.Length,
                x.Info.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss")))
            .ToList();

        return (files.Count, totalBytes, sessions);
    }

    private IEnumerable<FileInfo> EnumerateManagedFiles()
    {
        foreach (var f in SafeEnumerate(MatchesDir, "*.jsonl")) yield return f;
        foreach (var f in SafeEnumerate(CapturesDir, "*.jsonl")) yield return f;
        foreach (var f in SafeEnumerate(ReplaysDir, "capture_*.json")) yield return f;
    }

    private static int PruneDirectory(string dir, string pattern, int maxFiles, DateTime cutoffUtc, string? activePath)
    {
        var files = SafeEnumerate(dir, pattern)
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ToList();

        int deleted = 0;
        int kept = 0;
        foreach (var file in files)
        {
            if (IsSamePath(file.FullName, activePath))
            {
                kept++;
                continue;
            }
            bool expired = file.LastWriteTimeUtc < cutoffUtc;
            bool overLimit = kept >= Math.Max(1, maxFiles);
            if (expired || overLimit)
            {
                if (TryDeleteRegularFile(file.FullName)) deleted++;
            }
            else
            {
                kept++;
            }
        }
        return deleted;
    }

    private static void CollectFiles(string dir, string pattern, string kind, List<(FileInfo Info, string Kind)> dest)
    {
        foreach (var f in SafeEnumerate(dir, pattern))
            dest.Add((f, kind));
    }

    private static IEnumerable<FileInfo> SafeEnumerate(string dir, string pattern)
    {
        if (!Directory.Exists(dir) || IsReparsePoint(dir)) yield break;
        string[] paths;
        try { paths = Directory.GetFiles(dir, pattern, SearchOption.TopDirectoryOnly); }
        catch { yield break; }

        foreach (string p in paths)
        {
            FileInfo info;
            try
            {
                if (IsReparsePoint(p)) continue;
                info = new FileInfo(p);
                if (!info.Exists) continue;
            }
            catch { continue; }
            yield return info;
        }
    }

    private static bool TryDeleteRegularFile(string path)
    {
        try
        {
            if (IsReparsePoint(path)) return false;
            File.Delete(path);
            return true;
        }
        catch { return false; }
    }

    private static bool IsReparsePoint(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch { return true; }
    }

    private static bool IsSamePath(string a, string? b) =>
        b is not null && string.Equals(Path.GetFullPath(a), b, StringComparison.OrdinalIgnoreCase);
}
