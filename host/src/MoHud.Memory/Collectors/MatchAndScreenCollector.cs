using System.Buffers.Binary;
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
    uint ObserverPtr);

/// <summary>
/// 采集对局全局信息（帧/时长/地图/选项/观察者/联机昵称）与游戏屏幕像素几何（screen）。
/// </summary>
public sealed class MatchAndScreenCollector
{
    private string? _cachedInstallDir;
    private DateTime _spawnIniWriteUtc;
    private string _spawnUiMapName = "";
    private bool _spawnStolenTech = true;

    public MatchMetaResult Collect(IMemoryReader reader, string? gameInstallDir)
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
        string sessionFile = reader.ReadAsciiString(YrOffsets.Session + YrOffsets.SessionFileName, 128);

        // ScenarioClass*
        bool paused = false;
        int elapsedSec = (int)(frame / 15u);
        string mapFile = "";
        string mapName = "";
        string mapUiName = "";
        if (reader.TryReadUInt32(YrOffsets.Scenario, out uint scen) && scen != 0)
        {
            mapFile = reader.ReadAsciiString(scen + YrOffsets.ScenarioFileName, 128);
            mapName = reader.ReadAsciiString(scen + YrOffsets.ScenarioName, 64);
            mapUiName = reader.ReadUtf16String(scen + YrOffsets.ScenarioUiName, 44);
            if (reader.TryReadByte(scen + YrOffsets.ScenarioIsPaused, out byte p)) paused = p != 0;

            if (reader.TryReadInt32(scen + YrOffsets.ScenarioElapsedStart, out int start) &&
                reader.TryReadInt32(scen + YrOffsets.ScenarioElapsedLeft, out int left))
            {
                int totalFrames = start >= 0 ? Math.Max(0, (int)frame - start + left) : Math.Max(0, left);
                if (totalFrames > 0) elapsedSec = totalFrames / 15;
            }
        }

        // spawn.ini 兜底（MO 局内 map_uiname 为空时取 UIMapName，同时读 StolenTech 开关）
        RefreshSpawnIni(gameInstallDir);
        if (string.IsNullOrWhiteSpace(mapUiName) && !string.IsNullOrWhiteSpace(_spawnUiMapName))
            mapUiName = _spawnUiMapName;

        // GameModeOptionsClass
        reader.TryReadInt32(YrOffsets.GameModeOptions + YrOffsets.GmoMoney, out int money);
        reader.TryReadInt32(YrOffsets.GameModeOptions + YrOffsets.GmoSpeed, out int speed);
        reader.TryReadInt32(YrOffsets.GameModeOptions + YrOffsets.GmoAiPlayers, out int ai);
        reader.TryReadInt32(YrOffsets.GameModeOptions + YrOffsets.GmoAiDiff, out int aiDiff);
        reader.TryReadInt32(YrOffsets.GameModeOptions + YrOffsets.GmoShortGame, out int shortGame);

        var options = new MatchOptions
        {
            Money = money,
            Speed = speed,
            AiPlayers = ai,
            AiDiff = aiDiff,
            ShortGame = shortGame,
            StolenTech = _spawnStolenTech
        };

        bool isObserver = (obsPtr != 0 && curPlayer == obsPtr) || obsMode != 0;
        var observer = new ObserverInfo(isObserver, obsMode);
        var screen = CollectScreen(reader);
        var nodeNames = CollectNodeNames(reader);

        return new MatchMetaResult(
            frame, elapsedSec, paused, gameMode, mpCount, mpMax, oos != 0,
            mapName, mapUiName, mapFile, sessionFile, options, observer, screen,
            nodeNames, curPlayer, obsPtr);
    }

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
            RadarScale = Math.Round(radarScale, 3)
        };
    }

    /// <summary>
    /// 解析游戏真实渲染画布宽高：
    /// 窗口化下 DSurface::Primary 是整个物理桌面尺寸（例如 2K 桌面上跑 1K 窗口时 Primary=2560x1440），
    /// 而 view_rect / sidebar_rect 位于游戏画布坐标系（1920x1080）。
    /// 优先取与 view_rect + sidebar_rect 一致的画布尺寸（WindowBounds / 布局外包框），避免窗口化错位。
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

        int layoutW = 0;
        if (sidebarRect.Length >= 4 && sidebarRect[2] > 0)
        {
            int rightEdge = Math.Max(
                viewRect.Length >= 4 ? viewRect[0] + viewRect[2] : 0,
                sidebarRect[0] + sidebarRect[2]);
            int sumW = (viewRect.Length >= 4 ? viewRect[2] : 0) + sidebarRect[2];
            layoutW = rightEdge > 0 ? rightEdge : sumW;
        }

        int layoutH = 0;
        if (sidebarSurfH >= 480 && sidebarSurfH <= 8192)
            layoutH = sidebarSurfH;
        else if (sidebarRect.Length >= 4 && sidebarRect[3] > 0)
            layoutH = sidebarRect[1] + sidebarRect[3];

        int winW = windowRect.Length >= 4 ? windowRect[2] : 0;
        int winH = windowRect.Length >= 4 ? windowRect[3] : 0;

        // 1. 若实际 UI 外包框（view + sidebar）与 Primary 不一致（典型窗口化场景），直接以 UI 真实画布为准
        if (ValidDim(layoutW, layoutH))
        {
            if (ValidDim(winW, winH) && Math.Abs(winW - layoutW) <= 8 && Math.Abs(winH - layoutH) <= 8)
                return (winW, winH);
            if (!ValidDim(primaryW, primaryH) || Math.Abs(primaryW - layoutW) > 8 || Math.Abs(primaryH - layoutH) > 8)
                return (layoutW, layoutH);
        }

        // 2. 次选 WindowBounds（YR 引擎当前渲染画布矩形）
        if (ValidDim(winW, winH))
            return (winW, winH);

        // 3. 兜底回退 PrimarySurface
        return (primaryW, primaryH);
    }

    private static IReadOnlyList<string> CollectNodeNames(IMemoryReader reader)
    {
        if (!reader.TryReadUInt32(YrOffsets.NodeNameArray + YrOffsets.VecItems, out uint items) || items == 0)
            return [];
        if (!reader.TryReadInt32(YrOffsets.NodeNameArray + YrOffsets.VecCount, out int count) || count <= 0 || count > 32)
            return [];

        var ptrBuf = new byte[count * 4];
        if (!reader.TryReadBytes(items, ptrBuf)) return [];

        var names = new List<string>(count);
        for (int i = 0; i < count; i++)
        {
            uint nodePtr = BinaryPrimitives.ReadUInt32LittleEndian(ptrBuf.AsSpan(i * 4, 4));
            if (nodePtr == 0) continue;
            // NodeNameType::Name 严格 20 wchar_t，绝不多读越界
            string name = reader.ReadUtf16String(nodePtr, 20);
            if (!string.IsNullOrEmpty(name)) names.Add(name);
        }
        return names;
    }

    private void RefreshSpawnIni(string? gameInstallDir)
    {
        if (string.IsNullOrEmpty(gameInstallDir)) return;
        string path = Path.Combine(gameInstallDir, "spawn.ini");
        if (!File.Exists(path)) return;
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
