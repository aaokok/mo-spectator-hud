using MoHud.Contracts;

namespace MoHud.Memory.Rules;

public enum UnitCountPolicy
{
    Normal,
    ExcludeLoaded,
    ExcludeAll
}

/// <summary>
/// 特殊单位计数规则（unit_count_rules.ini 热重载）与形态单位归并映射。
/// </summary>
public sealed class UnitFilterRules
{
    private static readonly Dictionary<string, UnitCountPolicy> BuiltinDefaults = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DRACOD"] = UnitCountPolicy.ExcludeLoaded,
        ["SALA_1"] = UnitCountPolicy.ExcludeAll,
        ["SALA_2"] = UnitCountPolicy.ExcludeAll,
        ["SUNB_1"] = UnitCountPolicy.ExcludeAll,
        ["MAGNET_1"] = UnitCountPolicy.ExcludeAll,
        ["MAGNET_2"] = UnitCountPolicy.ExcludeAll,
        ["CYCL_1"] = UnitCountPolicy.ExcludeAll,
        ["F_KSNAK"] = UnitCountPolicy.ExcludeAll
    };

    private readonly string? _iniPath;
    private readonly string? _defaultIniPath;
    private readonly Action<string>? _log;
    private (string Path, DateTime Modified, long Size)? _loaded;
    private readonly Dictionary<string, string> _warnings = [];
    private Dictionary<string, UnitCountPolicy> _policies = BuiltinDefaults;

    public UnitFilterRules(string? iniPath = null, Action<string>? log = null, string? defaultIniPath = null)
    {
        _iniPath = iniPath;
        _defaultIniPath = defaultIniPath;
        _log = log;
        ReloadIfChanged();
    }

    public string NormalizeMorphId(string unitId) => UnitIdentity.Default.Canonicalize(unitId);

    public UnitCountPolicy GetPolicy(string unitId)
    {
        // 即使显式指定 normal 也要优先于主形态，不能把“未配置”和 normal 混为一谈。
        if (_policies.TryGetValue(unitId, out var policy)) return policy;
        string canonical = NormalizeMorphId(unitId);
        return canonical != unitId && _policies.TryGetValue(canonical, out policy) ? policy : UnitCountPolicy.Normal;
    }

    public bool ShouldExclude(string unitId, bool inLimbo, bool hasTransporter)
    {
        var policy = GetPolicy(unitId);
        return policy switch
        {
            UnitCountPolicy.ExcludeAll => true,
            UnitCountPolicy.ExcludeLoaded => inLimbo && hasTransporter,
            _ => false
        };
    }

    public void ReloadIfChanged(bool force = false)
    {
        // 有效文件整表替换。已生效的文件暂时损坏时继续使用旧内容，删除才切换来源。
        if (TryLoad(_iniPath, force) || TryLoad(_defaultIniPath, force)) return;
        _loaded = null;
        _policies = BuiltinDefaults;
    }

    private bool TryLoad(string? path, bool force)
    {
        if (string.IsNullOrEmpty(path)) return false;
        try
        {
            // 不用 File.Exists：权限/IO 错误不等同于用户删除了文件。
            var file = new FileInfo(path);
            if ((File.GetAttributes(path) & FileAttributes.Directory) != 0)
                throw new InvalidDataException("计数规则路径不是文件");
            var stamp = (path, file.LastWriteTimeUtc, file.Length);
            if (!force && _loaded == stamp) return true;
            var parsed = ParseIni(File.ReadAllText(path)) ?? throw new InvalidDataException("计数规则格式无效");
            _policies = parsed;
            _loaded = stamp;
            _warnings.Remove(path);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            _warnings.Remove(path);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            bool retain = _loaded?.Path == path;
            string message = $"{Path.GetFileName(path)}: {ex.Message}，{(retain ? "保留上次有效规则" : "使用后备规则")}";
            if (_warnings.GetValueOrDefault(path) != message) _log?.Invoke(message);
            _warnings[path] = message;
            return retain;
        }
    }

    public static Dictionary<string, UnitCountPolicy>? ParseIni(string content)
    {
        var result = new Dictionary<string, UnitCountPolicy>(StringComparer.OrdinalIgnoreCase);
        string section = "";
        bool versionSeen = false;
        bool unitsSeen = false;

        foreach (string rawLine in content.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#')) continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1].Trim().ToLowerInvariant();
                if (section is not ("meta" or "units")) return null;
                if (section == "units") unitsSeen = true;
                continue;
            }
            int eq = line.IndexOf('=');
            if (eq <= 0) return null;
            string key = line[..eq].Trim();
            string val = line[(eq + 1)..].Trim().ToLowerInvariant();

            if (section == "meta" && key.Equals("version", StringComparison.OrdinalIgnoreCase))
            {
                if (val != "1") return null;
                versionSeen = true;
            }
            else if (section == "units")
            {
                if (!IsValidUnitId(key)) return null;
                UnitCountPolicy? policy = val switch
                {
                    "normal" => UnitCountPolicy.Normal,
                    "exclude_loaded" => UnitCountPolicy.ExcludeLoaded,
                    "exclude_all" => UnitCountPolicy.ExcludeAll,
                    _ => null
                };
                if (policy is null) return null;
                result[key] = policy.Value;
            }
            else return null;
        }
        return versionSeen && unitsSeen ? result : null;
    }

    private static bool IsValidUnitId(string id)
    {
        if (id.Length is < 1 or > 31) return false;
        foreach (char c in id)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_')) return false;
        }
        return true;
    }
}
