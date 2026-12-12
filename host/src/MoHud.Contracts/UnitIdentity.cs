using System.Text.Json;

namespace MoHud.Contracts;

/// <summary>与 Web 构建共用单位身份表；仅配置键和统计 ID 使用主形态，资源名不参与转换。</summary>
public sealed class UnitIdentity
{
    public static UnitIdentity Default { get; } = LoadEmbedded();
    private readonly Dictionary<string, (string Canonical, int Priority)> _ids = new(StringComparer.OrdinalIgnoreCase);

    private static UnitIdentity LoadEmbedded()
    {
        using var stream = typeof(UnitIdentity).Assembly.GetManifestResourceStream("MoHud.UnitAliases.json")
            ?? throw new InvalidDataException("缺少单位形态映射表");
        return new UnitIdentity(stream);
    }

    public UnitIdentity(Stream source)
    {
        using var doc = JsonDocument.Parse(source);
        var root = doc.RootElement;
        if (root.GetProperty("version").GetInt32() != 1) throw new InvalidDataException("未知的单位形态表版本");
        int priority = 0;
        foreach (var entry in root.GetProperty("aliases").EnumerateArray())
        {
            string id = ReadId(entry, "id");
            string canonical = ReadId(entry, "canonical");
            if (!_ids.TryAdd(id, (canonical, ++priority))) throw new InvalidDataException($"重复的单位形态：{id}");
        }
        // 只允许一步直达主形态。主形态也加入索引，使大小写无关的查找返回一致的 ID。
        foreach (string target in _ids.Values.Select(item => item.Canonical).Distinct().ToArray())
            if (!_ids.TryAdd(target, (target, 0))) throw new InvalidDataException($"形态目标不能是别名：{target}");
    }

    private static string ReadId(JsonElement entry, string key)
    {
        string? id = entry.GetProperty(key).GetString();
        if (id is not { Length: >= 1 and <= 31 } || id.Any(c => !(char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_')))
            throw new InvalidDataException($"无效的单位 ID：{id}");
        return id;
    }

    public string Canonicalize(string id) => _ids.TryGetValue(id, out var entry) ? entry.Canonical : id;

    // 同一主形态的图标配置冲突时，主形态优先，其次按表中声明顺序，与配置文件键的顺序无关。
    public int Priority(string id) => _ids.TryGetValue(id, out var entry) ? entry.Priority : 0;
}
