using System.Text.Json;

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

    private static readonly Dictionary<string, string> DefaultMorphToCanonical = new(StringComparer.OrdinalIgnoreCase)
    {
        // 部署变形次形态（Convert.Deploy）
        ["DEVOD"] = "DEVO",
        ["ETNK2"] = "ETNK",
        ["BASS2"] = "BASS",
        ["AERO2"] = "AERO",
        ["CHRTNK2"] = "CHRTNK",
        ["DRON2"] = "DRON",
        ["BURA2"] = "BURA",
        ["SUB2"] = "SUB",
        ["TRIKE2"] = "TRIKE",
        ["SHADOWF"] = "SHADOW",
        ["ROADR2"] = "ROADR",
        ["ARCH2"] = "ARCH",
        ["AHVYBOT2B"] = "AHVYBOT2",
        ["SIREN2"] = "SIREN",

        // 两栖水陆转换态（Ares Convert.Water / Convert.Land）
        ["BOREKW"] = "BOREK",
        ["ARMAW"] = "ARMA",
        ["GHTNKW"] = "GHTNK",
        ["ROBOW"] = "ROBO",
        ["REAPL"] = "REAP",
        ["UMINW"] = "UMIN",
        ["MARAW"] = "MARA",
        ["COYOW"] = "COYO",
        ["MSAW"] = "MSA",
        ["ARCHW"] = "ARCH"
    };

    private readonly string? _iniPath;
    private DateTime _lastWriteUtc;
    private Dictionary<string, UnitCountPolicy> _policies = new(BuiltinDefaults, StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _morphMap = new(DefaultMorphToCanonical, StringComparer.OrdinalIgnoreCase);

    public UnitFilterRules(string? iniPath = null, string? morphJsonPath = null)
    {
        _iniPath = iniPath;
        ReloadIfChanged(force: true);
        LoadMorphMap(morphJsonPath);
    }

    public UnitCountPolicy GetPolicy(string unitId)
        => _policies.TryGetValue(unitId, out var p) ? p : UnitCountPolicy.Normal;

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

    public string NormalizeMorphId(string unitId)
        => _morphMap.TryGetValue(unitId, out var canonical) ? canonical : unitId;

    public void ReloadIfChanged(bool force = false)
    {
        if (string.IsNullOrEmpty(_iniPath) || !File.Exists(_iniPath))
        {
            if (force) _policies = new(BuiltinDefaults, StringComparer.OrdinalIgnoreCase);
            return;
        }
        try
        {
            DateTime writeUtc = File.GetLastWriteTimeUtc(_iniPath);
            if (!force && writeUtc == _lastWriteUtc) return;
            var parsed = ParseIni(File.ReadAllText(_iniPath));
            if (parsed is not null)
            {
                _policies = parsed;
                _lastWriteUtc = writeUtc;
            }
        }
        catch
        {
            // 文件读写冲突或损坏时保留上一份有效规则
        }
    }

    public static Dictionary<string, UnitCountPolicy>? ParseIni(string content)
    {
        var result = new Dictionary<string, UnitCountPolicy>(StringComparer.OrdinalIgnoreCase);
        string section = "";
        bool versionSeen = false;

        foreach (string rawLine in content.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#')) continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1].Trim().ToLowerInvariant();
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
        }
        return versionSeen ? result : null;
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

    private void LoadMorphMap(string? jsonPath)
    {
        if (string.IsNullOrEmpty(jsonPath) || !File.Exists(jsonPath)) return;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
            var map = new Dictionary<string, string>(DefaultMorphToCanonical, StringComparer.OrdinalIgnoreCase);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.TryGetProperty("to", out var toEl) && toEl.GetString() is { Length: > 0 } target)
                {
                    // 只把次形态（通常带 2/D/F/B 后缀且字典序较大）归并到较短主形态
                    if (prop.Name.Length > target.Length)
                        map[prop.Name] = target;
                }
            }
            _morphMap = map;
        }
        catch { }
    }
}
