using System.Collections.Concurrent;
using System.Text.Json;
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
    private readonly object _lock = new();

    private ControlState _current;

    public event Action<ControlState>? Changed;

    public ControlStore(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _filePath = Path.Combine(dataDir, "control.json");
        _current = LoadFromDisk(_filePath);
    }

    public ControlState Get()
    {
        lock (_lock) return _current;
    }

    public ControlState Replace(ControlState next)
    {
        ControlState sanitized = Sanitize(next);
        string json;
        lock (_lock)
        {
            _current = sanitized;
            json = JsonSerializer.Serialize(_current, JsonOpts);
            SaveAtomically(_filePath, json);
        }

        string compact = JsonSerializer.Serialize(sanitized);
        foreach (var ch in _subs.Values)
            ch.Writer.TryWrite(compact);
        Changed?.Invoke(sanitized);
        return sanitized;
    }

    public ControlState Patch(JsonElement patchObj)
    {
        if (patchObj.ValueKind != JsonValueKind.Object) return Get();
        ControlState current = Get();
        var merged = MergePatch(current, patchObj);
        return Replace(merged);
    }

    public (Guid Id, ChannelReader<string> Reader) Subscribe()
    {
        var id = Guid.NewGuid();
        var ch = Channel.CreateBounded<string>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });
        _subs[id] = ch;
        ch.Writer.TryWrite(JsonSerializer.Serialize(Get()));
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
            baseNode[prop.Name] = System.Text.Json.Nodes.JsonNode.Parse(prop.Value.GetRawText());
        }
        return baseNode.Deserialize<ControlState>() ?? baseState;
    }

    private static ControlState Sanitize(ControlState s)
    {
        string countMode = s.HiddenCountMode is "keep" or "drop" ? s.HiddenCountMode : "keep";
        var validPrio = (s.UnitPriority ?? [])
            .Where(x => x is "hero" or "one" or "cnt")
            .Distinct()
            .ToList();
        if (validPrio.Count == 0) validPrio = ["hero", "one", "cnt"];
        else if (!validPrio.Contains("cnt")) validPrio.Add("cnt");

        var pinned = (s.PinnedUnits ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return s with
        {
            ScoreLeft = Math.Clamp(s.ScoreLeft, 0, 99),
            ScoreRight = Math.Clamp(s.ScoreRight, 0, 99),
            HiddenCountMode = countMode,
            UnitPriority = validPrio,
            PinnedUnits = pinned,
            LayoutId = string.IsNullOrWhiteSpace(s.LayoutId) ? "esports-default" : s.LayoutId.Trim()
        };
    }

    private static ControlState LoadFromDisk(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var parsed = JsonSerializer.Deserialize<ControlState>(File.ReadAllText(path));
                if (parsed is not null) return Sanitize(parsed);
            }
        }
        catch { }
        return new ControlState();
    }

    private static void SaveAtomically(string path, string content)
    {
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, content);
        File.Move(tmp, path, overwrite: true);
    }
}
