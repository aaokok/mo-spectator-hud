using MoHud.Contracts;

namespace MoHud.Memory.Feeds;

/// <summary>
/// 内置动态模拟对局源：无需启动游戏即可调试 1v1/2v2/3v3 布局、建造进度条、超武倒计时与单位特效。
/// </summary>
public sealed class MockGameDataFeed : IGameDataFeed
{
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private uint _frame = 11100;
    private int _perTeam = 1;

    public string Mode => "mock";
    public int SampleIntervalMs { get; set; } = 100;
    public int PerTeam
    {
        get => _perTeam;
        set => _perTeam = Math.Clamp(value, 1, 3);
    }

    public event Action<HudSnapshot>? SnapshotProduced;

    public Task StartAsync(CancellationToken ct)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loopTask = Task.Run(() => RunAsync(_cts.Token), _cts.Token);
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        if (_cts is not null)
        {
            await _cts.CancelAsync().ConfigureAwait(false);
            if (_loopTask is not null)
            {
                try { await _loopTask.ConfigureAwait(false); } catch (OperationCanceledException) { }
            }
            _cts.Dispose();
            _cts = null;
        }
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    public HudSnapshot BuildSnapshot(uint frame, int perTeam)
    {
        int n = Math.Clamp(perTeam, 1, 3);
        int tick = (int)(frame / 3);
        var players = new List<PlayerSnapshot>(n * 2);

        // Team A (indices 0..n-1), Team B (indices n..2n-1)
        uint maskA = 0, maskB = 0;
        for (int i = 0; i < n; i++)
        {
            maskA |= 1u << i;
            maskB |= 1u << (n + i);
        }

        var teamATemplates = new[]
        {
            ("赤色黎明", "USSR", "USSR", new[] { 248, 56, 56 }, 1, 14200, 560, 420, (1u << 1) | (1u << 11) | (1u << 4)),
            ("北境之盾", "UnitedStates", "UnitedStates", new[] { 56, 148, 248 }, 0, 9850, 320, 350, (1u << 2)),
            ("欧陆先锋", "Europeans", "Europeans", new[] { 64, 212, 168 }, 0, 11400, 480, 390, 0u)
        };
        var teamBTemplates = new[]
        {
            ("深渊意志", "PsiCorps", "PsiCorps", new[] { 176, 72, 248 }, 2, 15100, 620, 440, (1u << 2) | (1u << 12)),
            ("灰烬协议", "Guild3", "Guild3", new[] { 248, 208, 56 }, 3, 8920, 450, 410, (1u << 3) | (1u << 13)),
            ("天蝎影袭", "ScorpionCell", "ScorpionCell", new[] { 245, 130, 48 }, 2, 10200, 400, 380, 0u)
        };

        for (int i = 0; i < n; i++)
        {
            var t = teamATemplates[i];
            players.Add(CreateMockPlayer(i, t.Item1, t.Item2, t.Item3, t.Item4, t.Item5, maskA, t.Item6 + (tick * 25) % 1800, t.Item7, t.Item8, t.Item9, tick, isTeamA: true));
        }
        for (int i = 0; i < n; i++)
        {
            var t = teamBTemplates[i];
            players.Add(CreateMockPlayer(n + i, t.Item1, t.Item2, t.Item3, t.Item4, t.Item5, maskB, t.Item6 + (tick * 20) % 1600, t.Item7, t.Item8, t.Item9, tick + 17, isTeamA: false));
        }

        return new HudSnapshot
        {
            Ok = true,
            Pid = 99999,
            TimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Phase = "match",
            ClientRunning = true,
            Frame = frame,
            ElapsedSec = (int)(frame / 15u),
            GameMode = 3,
            PlayersInSession = n * 2,
            PlayersMax = n * 2,
            Map = "MO · 铁幕之下 (Mock)",
            MapUiName = "MO · 铁幕之下 (Mock)",
            Options = new MatchOptions { Money = 10000, Speed = 6, StolenTech = true },
            Observer = new ObserverInfo(true, 1),
            Screen = new ScreenLayout
            {
                Valid = true,
                CanvasVerified = true,
                Width = 1920,
                Height = 1080,
                Windowed = true,
                SidebarSide = 1,
                ViewRect = [0, 0, 1752, 1048],
                SidebarRect = [1752, 158, 168, 922],
                WindowRect = [0, 0, 1920, 1080],
                SidebarSurface = [168, 1080],
                RadarRect = [0, 0, 168, 158]
            },
            Players = players
        };
    }

    private static PlayerSnapshot CreateMockPlayer(
        int idx, string name, string country, string faction, int[] rgb, int side,
        uint alliesMask, int cash, int pOut, int pDrain, uint stolenTech, int tick, bool isTeamA)
    {
        int q1 = (tick * 2 + idx * 17) % 100;
        int q2 = (tick * 3 + idx * 29) % 100;
        int q3 = (tick * 4 + idx * 41) % 100;
        int swLeft = Math.Max(0, 2700 - (tick * 15) % 2800);
        int drainLeft = Math.Max(0, 600 - (tick * 10) % 620);
        int bonusTank = (tick / 60) % 2;

        IReadOnlyList<UnitCountItem> units = isTeamA
            ? [
                new() { Id = "VOLKOV", Count = 1, Hp = 500, MaxHp = 500, Veterancy = 2 },
                new() { Id = "APOC", Count = 2 + bonusTank, Hp = 1680, MaxHp = 2000, Veterancy = 2 },
                new() { Id = "HTNK", Count = 7, Hp = 2850, MaxHp = 3500, Veterancy = 1 },
                new() { Id = "SHK", Count = 5, Hp = 420, MaxHp = 500, Veterancy = 0 },
                new() { Id = "DESO", Count = 3, Hp = 300, MaxHp = 360, Veterancy = 1 },
                new() { Id = "ZEP", Count = 2, Hp = 1600, MaxHp = 2000, Veterancy = 1 },
                new() { Id = "SMCV", Count = 1, Hp = 1000, MaxHp = 1000, Veterancy = 0 }
              ]
            : [
                new() { Id = "LIBRA", Count = 1, Hp = 450, MaxHp = 450, Veterancy = 2 },
                new() { Id = "KINGS", Count = 2, Hp = 920, MaxHp = 1000, Veterancy = 1 },
                new() { Id = "DEVO", Count = 4 + bonusTank, Hp = 1900, MaxHp = 2400, Veterancy = 1 },
                new() { Id = "MIND", Count = 2, Hp = 620, MaxHp = 1000, Veterancy = 1 },
                new() { Id = "BRUTE", Count = 6, Hp = 1100, MaxHp = 1500, Veterancy = 0 },
                new() { Id = "DISK", Count = 3, Hp = 980, MaxHp = 1200, Veterancy = 1 },
                new() { Id = "PCV", Count = 1, Hp = 1000, MaxHp = 1000, Veterancy = 0 }
              ];

        IReadOnlyDictionary<string, QueueChannel> queues = isTeamA
            ? new Dictionary<string, QueueChannel>
            {
                ["building"] = new() { Id = "NARADR", Pct = q1, Next = ["NATECH"] },
                ["infantry"] = new() { Id = "SHK", Pct = q2, Next = ["DESO", "SHK"] },
                ["vehicle"] = new() { Id = "APOC", Pct = q3, Next = ["HTNK", "HTNK"] },
                ["aircraft"] = new() { Id = "ZEP", Pct = (q1 + 35) % 100, Next = [] }
            }
            : new Dictionary<string, QueueChannel>
            {
                ["building"] = new() { Id = "YATECH", Pct = q2, Next = ["YABRCK"] },
                ["infantry"] = new() { Id = "BRUTE", Pct = q3, Next = ["MIND"] },
                ["vehicle"] = new() { Id = "DEVO", Pct = q1, Next = ["DEVO", "PCV"] },
                ["defense"] = new() { Id = "YAGGUN", Pct = (q2 + 25) % 100, Next = [] }
            };

        IReadOnlyList<SuperWeaponState> supers = isTeamA
            ? [
                new() { Id = "IronCurtainSpecial", Pct = swLeft == 0 ? 100 : (2700 - swLeft) * 100 / 2700, Ready = swLeft == 0, Total = 2700, Left = swLeft, RemainingSec = (int)Math.Ceiling(swLeft / 15.0) },
                new() { Id = "NukeSpecial", Pct = 76, Ready = false, Total = 9000, Left = 2160, RemainingSec = (int)Math.Ceiling(2160 / 15.0) },
                new() { Id = "ParaDropSpecial", Pct = 100, Ready = true, Total = 3600, Left = 0 },
                new() { Id = "EMPulsSpecial", Pct = 42, Ready = false, Total = 4500, Left = 2610, RemainingSec = (int)Math.Ceiling(2610 / 15.0) }
              ]
            : [
                new() { Id = "PsychicDominatorSpecial", Pct = 88, Ready = false, Total = 9000, Left = 1080, RemainingSec = (int)Math.Ceiling(1080 / 15.0) },
                new() { Id = "BlasticadeSpecial", Pct = drainLeft * 100 / 600, Ready = true, Drain = 2, DrainTotal = 600, Total = 4500, Left = drainLeft, RemainingSec = (int)Math.Ceiling(drainLeft / 15.0) },
                new() { Id = "GeneticMutatorSpecial", Pct = 100, Ready = true, Total = 5400, Left = 0 },
                new() { Id = "NanochargeSpecial", Pct = 64, Ready = false, Total = 3600, Left = 1296, RemainingSec = (int)Math.Ceiling(1296 / 15.0) }
              ];

        return new PlayerSnapshot
        {
            Slot = idx,
            Index = idx,
            Name = name,
            UiName = name,
            Country = country,
            Faction = faction,
            Side = side,
            Color = rgb,
            AlliesMask = alliesMask,
            Human = true,
            InControl = true,
            Cash = cash,
            Power = [pOut, pDrain, pOut - pDrain],
            Kills = 95 + idx * 14,
            Lost = 32 + idx * 8,
            Score = 54000 + idx * 6200,
            Spawn = idx,
            Infiltration = new InfiltrationState
            {
                Barracks = idx == 0 ? 1 : 0,
                WarFactory = idx == 1 ? 1 : 0,
                StolenTech = stolenTech,
                StolenTechOk = true
            },
            Queues = queues,
            Supers = supers,
            UnitTypes = units
        };
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            _frame += 2;
            SnapshotProduced?.Invoke(BuildSnapshot(_frame, _perTeam));
            await Task.Delay(Math.Clamp(SampleIntervalMs, 50, 1000), ct);
        }
    }
}
