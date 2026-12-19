using System.Text.Json.Serialization;

namespace MoHud.Contracts;

/// <summary>
/// 顶层 HUD 状态快照（严格兼容 schema 2，供桌面浮层、OBS 与控制台消费）。
/// </summary>
public sealed record HudSnapshot
{
    [JsonPropertyName("schema")] public int Schema { get; init; } = 2;
    [JsonPropertyName("ok")] public bool Ok { get; init; }
    [JsonPropertyName("pid")] public int Pid { get; init; }
    [JsonPropertyName("ts")] public long TimestampMs { get; init; }
    [JsonPropertyName("match_id")] public string? MatchId { get; init; }
    [JsonPropertyName("phase")] public string Phase { get; init; } = "no_client";
    [JsonPropertyName("client_running")] public bool ClientRunning { get; init; }
    [JsonPropertyName("frame")] public uint Frame { get; init; }
    [JsonPropertyName("elapsed_sec")] public int ElapsedSec { get; init; }
    [JsonPropertyName("paused")] public bool Paused { get; init; }
    [JsonPropertyName("menu_open")] public bool MenuOpen { get; init; }
    [JsonPropertyName("menu")] public MenuSignals Menu { get; init; } = new();
    [JsonPropertyName("game_mode")] public int GameMode { get; init; }
    [JsonPropertyName("players_in_session")] public int PlayersInSession { get; init; }
    [JsonPropertyName("players_max")] public int PlayersMax { get; init; }
    [JsonPropertyName("out_of_sync")] public bool OutOfSync { get; init; }
    [JsonPropertyName("map")] public string Map { get; init; } = "";
    [JsonPropertyName("map_uiname")] public string MapUiName { get; init; } = "";
    [JsonPropertyName("map_file")] public string MapFile { get; init; } = "";
    [JsonPropertyName("session_file")] public string SessionFile { get; init; } = "";
    [JsonPropertyName("options")] public MatchOptions Options { get; init; } = new();
    [JsonPropertyName("observer")] public ObserverInfo Observer { get; init; } = new();
    [JsonPropertyName("uagg_dropped")] public int UnitAggDropped { get; init; }
    [JsonPropertyName("uagg_skipped")] public int UnitAggSkipped { get; init; }
    [JsonPropertyName("screen")] public ScreenLayout Screen { get; init; } = new();
    [JsonPropertyName("node_names")] public IReadOnlyList<string> NodeNames { get; init; } = [];
    [JsonPropertyName("players")] public IReadOnlyList<PlayerSnapshot> Players { get; init; } = [];
}

public sealed record MenuSignals(
    [property: JsonPropertyName("dialogs")] int Dialogs = 0,
    [property: JsonPropertyName("owner_draw")] int OwnerDraw = 0);

public sealed record MatchOptions
{
    [JsonPropertyName("money")] public int Money { get; init; }
    [JsonPropertyName("speed")] public int Speed { get; init; }
    [JsonPropertyName("ai")] public int AiPlayers { get; init; }
    [JsonPropertyName("ai_diff")] public int AiDiff { get; init; }
    [JsonPropertyName("shortgame")] public int ShortGame { get; init; }
    [JsonPropertyName("stolen_tech")] public bool StolenTech { get; init; } = true;
}

public sealed record ObserverInfo(
    [property: JsonPropertyName("is_observer")] bool IsObserver = false,
    [property: JsonPropertyName("observer_mode")] int ObserverMode = 0);

public sealed record ScreenLayout
{
    [JsonPropertyName("valid")] public bool Valid { get; init; }
    [JsonPropertyName("width")] public int Width { get; init; }
    [JsonPropertyName("height")] public int Height { get; init; }
    [JsonPropertyName("canvas_verified")] public bool CanvasVerified { get; init; }
    [JsonPropertyName("windowed")] public bool Windowed { get; init; }
    [JsonPropertyName("sidebar_side")] public int SidebarSide { get; init; } = 1;
    [JsonPropertyName("view_rect")] public int[] ViewRect { get; init; } = [0, 0, 0, 0];
    [JsonPropertyName("sidebar_rect")] public int[] SidebarRect { get; init; } = [0, 0, 0, 0];
    [JsonPropertyName("queue_rect"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int[]? QueueRect { get; init; }
    [JsonPropertyName("window_rect")] public int[] WindowRect { get; init; } = [0, 0, 0, 0];
    [JsonPropertyName("sidebar_surface")] public int[] SidebarSurface { get; init; } = [0, 0];
    [JsonPropertyName("radar_rect")] public int[] RadarRect { get; init; } = [0, 0, 0, 0];
    [JsonPropertyName("radar_view_rect")] public int[] RadarViewRect { get; init; } = [0, 0, 0, 0];
    [JsonPropertyName("radar_scale")] public double RadarScale { get; init; }
}

public sealed record PlayerSnapshot
{
    [JsonPropertyName("slot")] public int Slot { get; init; }
    [JsonPropertyName("index")] public int Index { get; init; }
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("uiname")] public string UiName { get; init; } = "";
    [JsonPropertyName("faction")] public string Faction { get; init; } = "";
    [JsonPropertyName("country")] public string Country { get; init; } = "";
    [JsonPropertyName("side")] public int Side { get; init; }
    [JsonPropertyName("ai_diff")] public int AiDiff { get; init; }
    [JsonPropertyName("color")] public int[] Color { get; init; } = [146, 152, 143];
    [JsonPropertyName("team")] public int Team { get; init; }
    [JsonPropertyName("allies_mask")] public uint AlliesMask { get; init; }
    [JsonPropertyName("human")] public bool Human { get; init; }
    [JsonPropertyName("in_control")] public bool InControl { get; init; }
    [JsonPropertyName("is_observer_house")] public bool IsObserverHouse { get; init; }
    [JsonPropertyName("cash")] public int Cash { get; init; }
    [JsonPropertyName("spent")] public int Spent { get; init; }
    [JsonPropertyName("harvested")] public int Harvested { get; init; }
    [JsonPropertyName("stolen")] public int Stolen { get; init; }
    [JsonPropertyName("storage")] public int Storage { get; init; }
    [JsonPropertyName("power")] public int[] Power { get; init; } = [0, 0, 0];
    [JsonPropertyName("kills")] public int Kills { get; init; }
    [JsonPropertyName("kills_units")] public int KillsUnits { get; init; }
    [JsonPropertyName("kills_buildings")] public int KillsBuildings { get; init; }
    [JsonPropertyName("lost")] public int Lost { get; init; }
    [JsonPropertyName("lost_units")] public int LostUnits { get; init; }
    [JsonPropertyName("lost_buildings")] public int LostBuildings { get; init; }
    [JsonPropertyName("score")] public int Score { get; init; }
    [JsonPropertyName("spawn")] public int Spawn { get; init; } = -1;
    [JsonPropertyName("flags")] public PlayerFlags Flags { get; init; } = new();
    [JsonPropertyName("infiltration")] public InfiltrationState Infiltration { get; init; } = new();
    [JsonPropertyName("supers")] public IReadOnlyList<SuperWeaponState> Supers { get; init; } = [];
    [JsonPropertyName("queues")] public IReadOnlyDictionary<string, QueueChannel> Queues { get; init; } = new Dictionary<string, QueueChannel>();
    [JsonPropertyName("unit_types")] public IReadOnlyList<UnitCountItem> UnitTypes { get; init; } = [];
}

public sealed record PlayerFlags
{
    [JsonPropertyName("win")] public int Win { get; init; }
    [JsonPropertyName("lose")] public int Lose { get; init; }
    [JsonPropertyName("defeated")] public int Defeated { get; init; }
    [JsonPropertyName("gameover")] public int GameOver { get; init; }
    [JsonPropertyName("resigned")] public int Resigned { get; init; }
    [JsonPropertyName("gaveup")] public int GaveUp { get; init; }
    [JsonPropertyName("lostconn")] public int LostConn { get; init; }
}

public sealed record InfiltrationState
{
    [JsonPropertyName("side0")] public int Side0 { get; init; }
    [JsonPropertyName("side1")] public int Side1 { get; init; }
    [JsonPropertyName("side2")] public int Side2 { get; init; }
    [JsonPropertyName("barracks")] public int Barracks { get; init; }
    [JsonPropertyName("war_factory")] public int WarFactory { get; init; }
    [JsonPropertyName("stolen_tech")] public uint StolenTech { get; init; }
    [JsonPropertyName("stolen_tech_ok")] public bool StolenTechOk { get; init; }
}

public sealed record QueueChannel
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("pct")] public int Pct { get; init; }
    [JsonPropertyName("suspended")] public bool Suspended { get; init; }
    [JsonPropertyName("next")] public IReadOnlyList<string> Next { get; init; } = [];
}

public sealed record SuperWeaponState
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("pct")] public int Pct { get; init; }
    [JsonPropertyName("ready")] public bool Ready { get; init; }
    [JsonPropertyName("suspended")] public bool Suspended { get; init; }
    [JsonPropertyName("total")] public int Total { get; init; }
    [JsonPropertyName("left")] public int Left { get; init; }
    [JsonPropertyName("remaining_sec")] public int? RemainingSec { get; init; }
    [JsonPropertyName("drain")] public int Drain { get; init; }
    [JsonPropertyName("drain_total")] public int DrainTotal { get; init; }
    [JsonPropertyName("manual")] public bool Manual { get; init; } = true;
    [JsonPropertyName("hidden")] public bool Hidden { get; init; }
}

public sealed record UnitCountItem
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("count")] public int Count { get; init; }
    [JsonPropertyName("hp")] public int Hp { get; init; }
    [JsonPropertyName("maxhp")] public int MaxHp { get; init; }
    [JsonPropertyName("veterancy")] public int Veterancy { get; init; }
}
