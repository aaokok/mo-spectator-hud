using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using MoHud.Contracts;
using MoHud.Memory.Core;

namespace MoHud.Memory.Collectors;

public sealed record MatchMetaResult(
    uint Frame,
    int ElapsedSec,
    bool Paused,
    int GameMode,
    int PlayersInSession,
    int PlayersMax,
    bool OutOfSync,
    string Map,
    string MapUiName,
    string MapFile,
    string SessionFile,
    MatchOptions Options,
    ObserverInfo Observer,
    ScreenLayout Screen,
    IReadOnlyList<string> NodeNames,
    uint CurrentPlayerPtr,
    uint ObserverPtr,
    IReadOnlyList<int>? ScenarioHouseIndices = null);

/// <summary>
/// 采集对局全局信息（帧/时长/地图/选项/观察者/联机昵称）与游戏屏幕像素几何（screen）。
/// </summary>
public sealed class MatchAndScreenCollector
{
    private string? _cachedInstallDir;
    private DateTime _spawnIniWriteUtc;
    private string _spawnUiMapName = "";
    private bool _spawnStolenTech = true;

    public MatchMetaResult Collect(IMemoryReader reader, string? gameInstallDir, Func<uint>? clockMs = null)
    {
        reader.TryReadUInt32(YrOffsets.CurrentFrame, out uint frame);
        reader.TryReadUInt32(YrOffsets.CurrentPlayer, out uint curPlayer);
        reader.TryReadUInt32(YrOffsets.Observer, out uint obsPtr);
        reader.TryReadByte(YrOffsets.ObserverMode, out byte obsMode);

        // SessionClass (内联对象)
        reader.TryReadInt32(YrOffsets.Session + YrOffsets.SessionGameMode, out int gameMode);
        reader.TryReadInt32(YrOffsets.Session + YrOffsets.SessionMPlayerCount, out int mpCount);
        reader.TryReadInt32(YrOffsets.Session + YrOffsets.SessionMaxPlayers, out int mpMax);
        reader.TryReadByte(YrOffsets.Session + YrOffsets.SessionOutOfSync, out byte oos);
        string sessionFile = reader.ReadAsciiString(YrOffsets.Session + YrOffsets.SessionFileName, 260);

        // ScenarioClass*
        bool paused = false;
        int elapsedSec = 0;
        string mapFile = "";
        string mapName = "";
        string mapUiName = "";
        int[]? scenarioHouseIndices = null;
        if (reader.TryReadUInt32(YrOffsets.Scenario, out uint scen) &&
            MemoryReaderExtensions.IsPointerRange(scen, YrOffsets.ScenarioUiName + 32))
        {
            mapFile = reader.ReadAsciiString(scen + YrOffsets.ScenarioFileName, 260);
            mapName = reader.ReadUtf16String(scen + YrOffsets.ScenarioName, 45);
            mapUiName = reader.ReadAsciiString(scen + YrOffsets.ScenarioUiName, 32);
            if (reader.TryReadByte(scen + YrOffsets.ScenarioIsPaused, out byte p)) paused = p != 0;

            if (reader.TryReadInt32(scen + YrOffsets.ScenarioElapsedStart, out int start) &&
                reader.TryReadInt32(scen + YrOffsets.ScenarioElapsedLeft, out int left))
            {
                paused |= start == -1;
                elapsedSec = ResolveElapsedSeconds((clockMs ?? timeGetTime)(), start, left);
            }

            Span<byte> spawnBuf = stackalloc byte[32];
            if (reader.TryReadBytes(scen + YrOffsets.ScenarioHouseIndices, spawnBuf))
            {
                scenarioHouseIndices = new int[8];
                for (int i = 0; i < 8; i++)
                    scenarioHouseIndices[i] = BinaryPrimitives.ReadInt32LittleEndian(spawnBuf[(i * 4)..]);
            }
        }

        // spawn.ini 兜底（MO 局内 map_uiname 为空时取 UIMapName，同时读 StolenTech 开关）
        RefreshSpawnIni(gameInstallDir);
        if (string.IsNullOrWhiteSpace(mapUiName) && !string.IsNullOrWhiteSpace(_spawnUiMapName))
            mapUiName = _spawnUiMapName;

        // GameModeOptionsClass (内联对象，ShortGame 为 1B bool)
        reader.TryReadInt32(YrOffsets.GameModeOptions + YrOffsets.GmoMoney, out int money);
        reader.TryReadInt32(YrOffsets.GameModeOptions + YrOffsets.GmoSpeed, out int speed);
        reader.TryReadInt32(YrOffsets.GameModeOptions + YrOffsets.GmoAiPlayers, out int ai);
        reader.TryReadInt32(YrOffsets.GameModeOptions + YrOffsets.GmoAiDiff, out int aiDiff);
        reader.TryReadByte(YrOffsets.GameModeOptions + YrOffsets.GmoShortGame, out byte shortGame);

        var options = new MatchOptions
        {
            Money = money,
            Speed = speed,
            AiPlayers = ai,
            AiDiff = aiDiff,
            ShortGame = shortGame != 0 ? 1 : 0,
            StolenTech = _spawnStolenTech
        };

        bool isObserver = (obsPtr != 0 && curPlayer == obsPtr) || obsMode != 0;
        var observer = new ObserverInfo(isObserver, obsMode);
        var screen = CollectScreen(reader);
        var nodeNames = CollectNodeNames(reader);

        return new MatchMetaResult(
            frame, elapsedSec, paused, gameMode, mpCount, mpMax, oos != 0,
            mapName, mapUiName, mapFile, sessionFile, options, observer, screen,
            nodeNames, curPlayer, obsPtr, scenarioHouseIndices);
    }

    public static int ResolveElapsedSeconds(uint nowMs, int start, int accumulatedTicks)
    {
        if (accumulatedTicks < 0) return 0;
        const uint tickMask = uint.MaxValue >> 4;
        if (start < -1 || start > tickMask) return 0;
        uint elapsed = start == -1 ? 0 : unchecked((nowMs >> 4) - (uint)start) & tickMask;
        if (elapsed > tickMask / 2) return 0;
        return (int)((accumulatedTicks + (long)elapsed) * 16 / 1000);
    }

    public void ResetSpawnMetadata()
    {
        _cachedInstallDir = null;
        _spawnIniWriteUtc = default;
        _spawnUiMapName = "";
        _spawnStolenTech = true;
    }

    [DllImport("winmm.dll")] private static extern uint timeGetTime();

    private static ScreenLayout CollectScreen(IMemoryReader reader)
    {
        int pw = 0, ph = 0, sw = 0, sh = 0;
        if (reader.TryReadUInt32(YrOffsets.PrimarySurface, out uint prim) && prim != 0)
        {
            reader.TryReadInt32(prim + YrOffsets.SurfWidth, out pw);
            reader.TryReadInt32(prim + YrOffsets.SurfHeight, out ph);
        }
        if (reader.TryReadUInt32(YrOffsets.SidebarSurface, out uint ssurf) && ssurf != 0)
        {
            reader.TryReadInt32(ssurf + YrOffsets.SurfWidth, out sw);
            reader.TryReadInt32(ssurf + YrOffsets.SurfHeight, out sh);
        }

        reader.TryReadByte(YrOffsets.WindowedMode, out byte windowed);
        reader.TryReadByte(YrOffsets.GameOptions + YrOffsets.GoSidebarMode, out byte sidebarSide);
        reader.TryReadRect(YrOffsets.ViewBounds, out var viewRect);
        reader.TryReadRect(YrOffsets.SidebarBounds, out var sidebarRect);
        reader.TryReadRect(YrOffsets.WindowBounds, out var windowRect);
        reader.TryReadRect(YrOffsets.MapInstance + YrOffsets.RadarRect, out var radarRect);
        reader.TryReadRect(YrOffsets.MapInstance + YrOffsets.RadarViewRect, out var radarViewRect);
        reader.TryReadSingle(YrOffsets.MapInstance + YrOffsets.RadarScale, out float radarScale);

        var (w, h) = ResolveCanvasSize(pw, ph, sh, viewRect, sidebarRect, windowRect);
        bool valid = w >= 640 && h >= 480 && w <= 8192 && h <= 8192;

        return new ScreenLayout
        {
            Valid = valid,
            CanvasVerified = valid,
            Width = w,
            Height = h,
            Windowed = windowed != 0,
            SidebarSide = sidebarSide,
            ViewRect = viewRect,
            SidebarRect = sidebarRect,
            WindowRect = windowRect,
            SidebarSurface = [sw, sh],
            RadarRect = radarRect,
            RadarViewRect = radarViewRect,
            RadarScale = float.IsFinite(radarScale) ? Math.Round(radarScale, 3) : 0
        };
    }

    /// <summary>
    /// 解析游戏真实渲染画布宽高：
    /// 窗口化下 DSurface::Primary（或部分驱动下的 WindowBounds）可能报成整个物理桌面尺寸（例如 2K 桌面上跑 1K 窗口时为 2560x1440），
    /// 而 view_rect / sidebar_rect 位于游戏画布坐标系（1920x1080）。
    /// 必须用双向容差（|win - layout| <= 8）确认 WindowBounds 与实际 UI 外包框一致，避免误把 2K 桌面当成 1K 窗口画布。
    /// </summary>
    public static (int Width, int Height) ResolveCanvasSize(
        int primaryW,
        int primaryH,
        int sidebarSurfH,
        int[] viewRect,
        int[] sidebarRect,
        int[] windowRect)
    {
        static bool ValidDim(int width, int height) =>
            width >= 640 && height >= 480 && width <= 8192 && height <= 8192;

        static long Right(int[] rect) => rect.Length >= 4 && rect[2] > 0 ? (long)rect[0] + rect[2] : 0;
        static long Bottom(int[] rect) => rect.Length >= 4 && rect[3] > 0 ? (long)rect[1] + rect[3] : 0;

        long right = Math.Max(Right(viewRect), Right(sidebarRect));
        long rectBottom = Math.Max(Bottom(viewRect), Bottom(sidebarRect));
        long layoutH = rectBottom >= 480 && rectBottom <= 8192
            ? rectBottom
            : (sidebarSurfH >= 480 && sidebarSurfH <= 8192 ? sidebarSurfH : 0);

        int winW = windowRect.Length >= 4 ? windowRect[2] : 0;
        int winH = windowRect.Length >= 4 ? windowRect[3] : 0;

        // 1. 有实际 UI 几何（view + sidebar）时，优先采用与之双向匹配的 WindowBounds，否则直接采用真实 UI 外包框
        if (right is >= 640 and <= 8192 && layoutH is >= 480 and <= 8192)
        {
            int lw = (int)right;
            int lh = (int)layoutH;
            if (ValidDim(winW, winH) && Math.Abs(winW - lw) <= 8 && Math.Abs(winH - lh) <= 8)
                return (winW, winH);
            if (!ValidDim(primaryW, primaryH) || Math.Abs(primaryW - lw) > 8 || Math.Abs(primaryH - lh) > 8)
                return (lw, lh);
            return (primaryW, primaryH);
        }

        // 2. 次选 WindowBounds（YR 引擎当前渲染画布矩形）
        if (ValidDim(winW, winH))
            return (winW, winH);

        // 3. 兜底回退 PrimarySurface
        return ValidDim(primaryW, primaryH) ? (primaryW, primaryH) : (0, 0);
    }

    private static IReadOnlyList<string> CollectNodeNames(IMemoryReader reader)
    {
        if (!reader.TryReadPointerVector(YrOffsets.NodeNameArray, 32, out var pointers))
            return [];

        var names = new List<string>(pointers.Length);
        foreach (uint nodePtr in pointers)
        {
            if (nodePtr == 0) continue;
            // NodeNameType::Name 严格 20 wchar_t，绝不多读越界
            string name = reader.ReadUtf16String(nodePtr, 20);
            if (!string.IsNullOrEmpty(name)) names.Add(name);
        }
        return names;
    }

    private void RefreshSpawnIni(string? gameInstallDir)
    {
        if (string.IsNullOrEmpty(gameInstallDir)) { ResetSpawnMetadata(); return; }
        string path = Path.Combine(gameInstallDir, "spawn.ini");
        if (!File.Exists(path)) { ResetSpawnMetadata(); return; }
        if (_cachedInstallDir != gameInstallDir) ResetSpawnMetadata();
        try
        {
            DateTime writeUtc = File.GetLastWriteTimeUtc(path);
            if (_cachedInstallDir == gameInstallDir && writeUtc == _spawnIniWriteUtc) return;
            byte[] bytes = File.ReadAllBytes(path);
            string text = DecodeUtf8OrDefault(bytes);
            string uiMap = "";
            bool stolen = true;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("UIMapName=", StringComparison.OrdinalIgnoreCase))
                    uiMap = line["UIMapName=".Length..].Trim();
                else if (line.StartsWith("StolenTech=", StringComparison.OrdinalIgnoreCase))
                {
                    string v = line["StolenTech=".Length..].Trim().ToLowerInvariant();
                    stolen = v is "yes" or "true" or "1";
                }
            }
            _cachedInstallDir = gameInstallDir;
            _spawnIniWriteUtc = writeUtc;
            _spawnUiMapName = uiMap;
            _spawnStolenTech = stolen;
        }
        catch { }
    }

    private static string DecodeUtf8OrDefault(byte[] bytes)
    {
        try
        {
            var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            return strictUtf8.GetString(bytes);
        }
        catch
        {
            return Encoding.Default.GetString(bytes);
        }
    }
}
