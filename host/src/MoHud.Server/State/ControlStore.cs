using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using MoHud.Contracts;

namespace MoHud.Server.State;

/// <summary>
/// 控制台配置状态存储：校验合法性、原子写盘持久化，并实时 SSE 广播至所有浮层与控制台实例。
/// </summary>
public sealed class ControlStore
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly ConcurrentDictionary<Guid, Channel<string>> _subs = new();
    private readonly string _filePath;
    private readonly AppLogStore? _logs;
    private bool _migrationPending;
    private readonly object _lock = new();

    private ControlState _current;

    public ControlStore(string dataDir, AppLogStore? logs = null)
    {
        Directory.CreateDirectory(dataDir);
        _filePath = Path.Combine(dataDir, "control.json");
        _logs = logs;
        _current = LoadFromDisk();
    }

    public ControlState Get()
    {
        lock (_lock) return _current;
    }

    public ControlState Replace(ControlState next)
    {
        lock (_lock) return Commit(Sanitize(next));
    }

    public ControlState Patch(JsonElement patchObj)
    {
        if (patchObj.ValueKind != JsonValueKind.Object) throw new JsonException("配置补丁必须是 JSON 对象");
        lock (_lock) return Commit(Sanitize(MergePatch(_current, patchObj)));
    }

    private ControlState Commit(ControlState next)
    {
        string compact = JsonSerializer.Serialize(next);
        SaveAtomically(JsonSerializer.Serialize(next, JsonOpts));
        _current = next;
        foreach (var ch in _subs.Values) ch.Writer.TryWrite(compact);
        return next;
    }

    public (Guid Id, ChannelReader<string> Reader) Subscribe()
    {
        var id = Guid.NewGuid();
        var ch = Channel.CreateBounded<string>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });
        lock (_lock)
        {
            _subs[id] = ch;
            ch.Writer.TryWrite(JsonSerializer.Serialize(_current));
        }
        return (id, ch.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        if (_subs.TryRemove(id, out var ch)) ch.Writer.TryComplete();
    }

    private static ControlState MergePatch(ControlState baseState, JsonElement patch)
    {
        var baseNode = JsonSerializer.SerializeToNode(baseState)!.AsObject();
        foreach (var prop in patch.EnumerateObject())
        {
            if (baseNode.ContainsKey(prop.Name) && prop.Value.ValueKind == JsonValueKind.Null)
                throw new JsonException($"{prop.Name} 不接受 null");
            baseNode[prop.Name] = JsonNode.Parse(prop.Value.GetRawText());
        }
        return baseNode.Deserialize<ControlState>() ?? baseState;
    }

    private ControlState Sanitize(ControlState s)
    {
        string countMode = s.HiddenCountMode is "keep" or "drop" ? s.HiddenCountMode : "keep";
        var validPrio = (s.UnitPriority ?? [])
            .Where(x => x is "hero" or "one" or "cnt")
            .Distinct()
            .ToList();
        if (validPrio.Count == 0) validPrio = ["hero", "one", "cnt"];
        else if (!validPrio.Contains("cnt")) validPrio.Add("cnt");

        return s with
        {
            ScoreLeft = Math.Clamp(s.ScoreLeft, 0, 99),
            ScoreRight = Math.Clamp(s.ScoreRight, 0, 99),
            HiddenCountMode = countMode,
            UnitPriority = validPrio,
            PinnedUnits = CleanUnits(s.PinnedUnits),
            MatchName = s.MatchName ?? new ControlState().MatchName,
            ModeLabel = s.ModeLabel ?? "",
            HiddenUnits = CleanUnits(s.HiddenUnits),
            HiddenTags = CleanList(s.HiddenTags),
            HiddenSupers = CleanList(s.HiddenSupers),
            SuperPriority = CleanList(s.SuperPriority),
            UnitIconOverrides = CleanUnitIcons(s.UnitIconOverrides),
            LayoutId = s.LayoutId?.Trim() switch
            {
                null or "" or "esports-default" or "custom-reserved" => new ControlState().LayoutId,
                var layoutId => layoutId
            }
        };
    }

    private static IReadOnlyList<string> CleanList(IReadOnlyList<string>? items) =>
        (items ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();

    private static IReadOnlyList<string> CleanUnits(IReadOnlyList<string>? items) =>
        (items ?? []).Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => UnitIdentity.Default.Canonicalize(id.Trim()))
            .Distinct(StringComparer.Ordinal).ToArray();

    private IReadOnlyDictionary<string, string> CleanUnitIcons(IReadOnlyDictionary<string, string>? icons)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (icons is null) return result;
        var identity = UnitIdentity.Default;
        foreach (var (key, value) in icons
            .Where(p => !string.IsNullOrWhiteSpace(p.Key) && !string.IsNullOrWhiteSpace(p.Value))
            .OrderBy(p => identity.Priority(p.Key.Trim())).ThenBy(p => p.Key, StringComparer.Ordinal))
        {
            // 只转换配置键。值可以是次形态图标 ID，也可以是区分大小写的自定义文件名。
            string id = identity.Canonicalize(key.Trim());
            if (!result.TryAdd(id, value) && result[id] != value)
                _logs?.Add($"单位 {id} 的图标配置冲突，已按主形态和形态表顺序忽略 {key} 的配置", "WARN");
        }
        return result;
    }

    private ControlState LoadFromDisk()
    {
        if (!File.Exists(_filePath)) return new ControlState();
        JsonObject root;
        ControlState parsed;
        try
        {
            root = JsonNode.Parse(File.ReadAllText(_filePath)) as JsonObject ?? throw new JsonException("配置应为对象");
            parsed = root.Deserialize<ControlState>() ?? throw new JsonException("配置为空");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logs?.Add($"读取 control.json 失败：{ex.Message}", "WARN");
            return new ControlState();
        }

        var state = Sanitize(parsed);
        // 迁移只触及发生变化的单位字段，不能用完整默认模型覆盖未识别的字段。
        void Migrate(string key, object value)
        {
            root[key] = JsonSerializer.SerializeToNode(value);
            _migrationPending = true;
        }
        if (!state.PinnedUnits.SequenceEqual(parsed.PinnedUnits ?? []))
            Migrate("pinned_units", state.PinnedUnits);
        if (!state.HiddenUnits.SequenceEqual(parsed.HiddenUnits ?? []))
            Migrate("hidden_units", state.HiddenUnits);
        var icons = parsed.UnitIconOverrides;
        if (icons is not null && (icons.Count != state.UnitIconOverrides.Count ||
            icons.Any(p => !state.UnitIconOverrides.TryGetValue(p.Key, out var value) || value != p.Value)))
            Migrate("unit_icon_overrides", state.UnitIconOverrides);

        if (_migrationPending)
        {
            try { SaveAtomically(root.ToJsonString(JsonOpts)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logs?.Add($"单位配置迁移未写入，保留原文件并在下次保存时重试：{ex.Message}", "WARN");
            }
        }
        return state;
    }

    private void SaveAtomically(string content)
    {
        string tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, content);
        if (_migrationPending)
        {
            string backup = _filePath + ".pre-unit-identity.bak";
            if (File.Exists(backup)) backup = _filePath + $".pre-unit-identity.{Guid.NewGuid():N}.bak";
            File.Replace(tmp, _filePath, backup);
            _migrationPending = false;
            _logs?.Add($"已合并单位形态配置，原配置备份：{Path.GetFileName(backup)}");
        }
        else File.Move(tmp, _filePath, overwrite: true);
    }
}
