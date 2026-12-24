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
    private bool _backupPending;
    private bool _readFailed;
    private byte[]? _diskBytes;
    private JsonObject _document = new();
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
        lock (_lock)
        {
            var sanitized = Sanitize(next);
            return Commit(sanitized, JsonSerializer.SerializeToNode(sanitized)!.AsObject());
        }
    }

    public ControlState Patch(JsonElement patchObj)
    {
        if (patchObj.ValueKind != JsonValueKind.Object) throw new JsonException("配置补丁必须是 JSON 对象");
        lock (_lock)
        {
            EnsureWritable();
            var document = (JsonObject)_document.DeepClone();
            var known = JsonSerializer.SerializeToNode(_current)!.AsObject();
            foreach (var prop in patchObj.EnumerateObject())
            {
                if (known.ContainsKey(prop.Name) && prop.Value.ValueKind == JsonValueKind.Null)
                    throw new JsonException($"{prop.Name} 不接受 null");
                document[prop.Name] = JsonNode.Parse(prop.Value.GetRawText());
            }
            var next = Sanitize(document.Deserialize<ControlState>() ?? throw new JsonException("配置为空"));
            // 只将本次涉及的已知字段写回规范值。其他字段（包括未知字段、
            // 尚未配置的字段与旧值）继续沿用上次成功解析的文档。
            var sanitized = JsonSerializer.SerializeToNode(next)!.AsObject();
            foreach (var prop in patchObj.EnumerateObject())
            {
                if (sanitized.TryGetPropertyValue(prop.Name, out var value))
                    document[prop.Name] = value?.DeepClone();
            }
            return Commit(next, document);
        }
    }

    private ControlState Commit(ControlState next, JsonObject document)
    {
        string compact = JsonSerializer.Serialize(next);
        SaveAtomically(document);
        _document = document;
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
            },
            EffectSettings = SanitizeEffects(s.EffectSettings),
            CustomLayout = SanitizeCustomLayout(s.CustomLayout)
        };
    }

    private static readonly HashSet<string> AllowedWidgetIds = new(StringComparer.Ordinal)
    {
        "top-scoreboard",
        "match-score-center",
        "cash-left",
        "cash-right",
        "power-left",
        "power-right",
        "unit-rail-left",
        "unit-rail-right",
        "super-bar-left",
        "super-bar-right",
        "build-queue"
    };

    private static readonly HashSet<string> AllowedAnchors = new(StringComparer.Ordinal)
    {
        "top-left", "top-center", "top-right",
        "bottom-left", "bottom-center", "bottom-right",
        "game-sidebar"
    };

    private static double ClampFinite(double value, double min, double max, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    private static HudEffectSettings SanitizeEffects(HudEffectSettings? e)
    {
        var src = e ?? new HudEffectSettings();
        string preset = src.Preset is "off" or "subtle" or "vivid" or "custom" ? src.Preset : "subtle";
        double sheenPeriod = double.IsFinite(src.HeroSheenPeriodSec)
            ? (src.HeroSheenPeriodSec <= 0 ? 0 : Math.Clamp(src.HeroSheenPeriodSec, 2.0, 12.0))
            : 6.5;
        return new HudEffectSettings
        {
            Preset = preset,
            HeroGlowIntensity = ClampFinite(src.HeroGlowIntensity, 0.0, 2.0, 1.0),
            HeroSheenPeriodSec = sheenPeriod,
            HeroKoMs = src.HeroKoMs <= 0 ? 0 : Math.Clamp(src.HeroKoMs, 300, 1500),
            CountDeltaScale = ClampFinite(src.CountDeltaScale, 0.0, 2.0, 1.0),
            CountDeltaMs = Math.Clamp(src.CountDeltaMs, 200, 1000),
            FlipEnabled = src.FlipEnabled,
            FlipDurationMs = Math.Clamp(src.FlipDurationMs, 100, 600),
            EpicGlowIntensity = ClampFinite(src.EpicGlowIntensity, 0.0, 2.0, 1.0),
            QueueFinishEnabled = src.QueueFinishEnabled,
            QueueFinishIntensity = ClampFinite(src.QueueFinishIntensity, 0.0, 2.0, 1.0),
            QueueFinishMs = Math.Clamp(src.QueueFinishMs, 300, 1200)
        };
    }

    private static CustomLayoutConfig SanitizeCustomLayout(CustomLayoutConfig? layout)
    {
        var src = layout ?? new CustomLayoutConfig();
        string baseVariant = src.BaseVariant is "wing" or "floating" or "classic" ? src.BaseVariant : "wing";
        var widgets = new List<CustomWidgetPlacement>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var w in src.Widgets ?? [])
        {
            if (w is null || string.IsNullOrWhiteSpace(w.Id)) continue;
            string id = w.Id.Trim();
            if (!AllowedWidgetIds.Contains(id) || !seen.Add(id)) continue;
            string anchor = w.Anchor is not null && AllowedAnchors.Contains(w.Anchor) ? w.Anchor : "top-left";
            string dock = w.Dock is "free" or "bottom-bar" or "game-sidebar" ? w.Dock : "free";
            if (anchor == "game-sidebar") dock = "game-sidebar";
            string orientation = w.Orientation is "auto" or "vertical" or "horizontal" ? w.Orientation : "auto";
            string variant = w.Variant is "inherit" or "wing" or "floating" or "classic" ? w.Variant : "inherit";
            widgets.Add(new CustomWidgetPlacement
            {
                Id = id,
                Anchor = anchor,
                Dock = dock,
                X = ClampFinite(w.X, -1920, 1920, 0),
                Y = ClampFinite(w.Y, -1080, 1080, 0),
                W = ClampFinite(w.W, 64, 1920, 160),
                H = ClampFinite(w.H, 48, 1080, 240),
                Scale = ClampFinite(w.Scale, 0.6, 1.4, 1.0),
                Orientation = orientation,
                Variant = variant,
                MaxItems = Math.Clamp(w.MaxItems, 0, 36),
                GridCols = Math.Clamp(w.GridCols, 0, 12),
                GridRows = Math.Clamp(w.GridRows, 0, 12),
                ShowOverflow = w.ShowOverflow
            });
        }
        return new CustomLayoutConfig
        {
            SchemaVersion = Math.Max(1, src.SchemaVersion),
            BaseVariant = baseVariant,
            Widgets = widgets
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
        ControlState parsed;
        try
        {
            _diskBytes = File.ReadAllBytes(_filePath);
            var input = _diskBytes.AsMemory();
            if (input.Span.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) input = input[3..];
            using var json = JsonDocument.Parse(input);
            if (json.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("配置应为对象");
            // 与 v1.0.0 强类型读取一致：同名顶层属性保留最后一次出现的值。
            // 不能先构建包含重键的 JsonObject，否则第一次修改会抛 ArgumentException。
            foreach (var prop in json.RootElement.EnumerateObject())
            {
                if (_document.ContainsKey(prop.Name)) _backupPending = true;
                _document[prop.Name] = JsonNode.Parse(prop.Value.GetRawText());
            }
            parsed = _document.Deserialize<ControlState>() ?? throw new JsonException("配置为空");
        }
        catch (FileNotFoundException)
        {
            return new ControlState();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _readFailed = true;
            _logs?.Add($"读取 control.json 失败，保留原文件并暂停写入，修正后请重启：{ex.Message}", "WARN");
            return new ControlState();
        }

        var state = Sanitize(parsed);
        bool migrated = false;
        // 迁移仅更新实际变化的单位字段，不把模型默认值写回其他字段。
        void Migrate(string key, object value)
        {
            _document[key] = JsonSerializer.SerializeToNode(value);
            _backupPending = migrated = true;
        }
        if (!state.PinnedUnits.SequenceEqual(parsed.PinnedUnits ?? []))
            Migrate("pinned_units", state.PinnedUnits);
        if (!state.HiddenUnits.SequenceEqual(parsed.HiddenUnits ?? []))
            Migrate("hidden_units", state.HiddenUnits);
        var icons = parsed.UnitIconOverrides;
        if (icons is not null && (icons.Count != state.UnitIconOverrides.Count ||
            icons.Any(p => !state.UnitIconOverrides.TryGetValue(p.Key, out var value) || value != p.Value)))
            Migrate("unit_icon_overrides", state.UnitIconOverrides);

        if (migrated)
        {
            try { SaveAtomically(_document); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logs?.Add($"单位配置迁移未写入，保留原文件：{ex.Message}", "WARN");
            }
        }
        return state;
    }

    private void EnsureWritable()
    {
        if (_readFailed)
            throw new IOException("control.json 未能读取，已禁止覆盖。请修正原文件后重启。");
    }

    private void CheckDiskUnchanged()
    {
        byte[]? current;
        try { current = File.ReadAllBytes(_filePath); }
        catch (FileNotFoundException) { current = null; }
        if (_diskBytes is null ? current is not null : current is null || !_diskBytes.AsSpan().SequenceEqual(current))
            throw new IOException("control.json 已在外部更改，已保留磁盘内容。请重启后重试。");
    }

    private void SaveAtomically(JsonObject document)
    {
        EnsureWritable();
        CheckDiskUnchanged();
        byte[] nextBytes = JsonSerializer.SerializeToUtf8Bytes(document, JsonOpts);
        string tmp = _filePath + ".tmp";
        File.WriteAllBytes(tmp, nextBytes);
        // 备份先于文档替换发布。备份/替换失败均不提交内存状态，下一次保存仍从旧版本重试。
        string? backup = null;
        if (_backupPending && _diskBytes is not null)
        {
            backup = _filePath + ".pre-unit-identity.bak";
            if (File.Exists(backup)) backup = _filePath + $".pre-unit-identity.{Guid.NewGuid():N}.bak";
            string backupTemp = backup + $".{Guid.NewGuid():N}.tmp";
            try
            {
                using (var stream = new FileStream(backupTemp, FileMode.CreateNew, FileAccess.Write))
                {
                    stream.Write(_diskBytes);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(backupTemp, backup);
            }
            finally
            {
                if (File.Exists(backupTemp)) File.Delete(backupTemp);
            }
        }
        CheckDiskUnchanged();
        File.Move(tmp, _filePath, overwrite: _diskBytes is not null);
        _diskBytes = nextBytes;
        _backupPending = false;
        if (backup is not null)
            _logs?.Add($"已备份并规范化控制台配置：{Path.GetFileName(backup)}");
    }
}
